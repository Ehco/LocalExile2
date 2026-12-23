using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A support's accuracy changes under the combat rules: the hits of the attack it is in, not the character's rating
/// or another skill. Overreach's counts within two metres of the player only.</summary>
public class CombatRulesPoe2TestsAccuracy
{
    const uint Supported = InstanceGemsPoe2.FirstGemSkillId, Other = Supported + 1;
    const string Always = "support_test_accuracy_rating_+%_final", Close = "support_reach_accuracy_within_2m_+%_final",
        IfEmpowered = "support_discount_accuracy_rating_+%_final_if_empowered";
    // Cells from the player: about 1.1 m and 3.3 m.
    const int Near = 10, Far = 30;
    const int Evasion = 60, Shots = 40;
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    static readonly Poe2Items.ItemType Bow = new("Metadata/Items/Weapons/TestBow", 1, "Test", 1, 2, 3, 1, 1, [],
        Weapon: new(100, 100, 800, 120, 500), Wieldable: Poe2Items.BowWieldable);

    static Poe2Gems.Gem Gem(ushort row) =>
        new($"Metadata/Items/Gems/Test{row}", row, $"Test{row}", row, row, row, 1, Poe2Gems.SkillKind, 1, 100, 0, 0,
            new Poe2Gems.Effect(row, $"Test{row}", row, $"Test{row}", $"Test{row}", Types: ["Attack", "Projectile", "RangedAttack"],
                Sets: [new($"Test{row}", ["base_is_projectile"], new Dictionary<string, int>())]),
            [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [new(0, 0, Projectiles: 1, Flags: Poe2Gems.HitFlags.Projectile)]))],
            SkillTypes: ["Attack", "Projectile", "RangedAttack"]);

    sealed class Archer
    {
        public readonly InstanceSessionPoe2 Session;
        readonly int _distance;
        public double Now;

        // Two bow skills, the first with a support of these stats (none: no support), against a still zombie.
        public Archer(int distance, params (string Id, int Value)[] stats)
        {
            _distance = distance;
            var support = Gem(702) with
            {
                Kind = Poe2Gems.SupportKind, GemType = 1,
                SupportData = new(702, "Support", "Support", 1, 1, ["Attack"], [], [], false, false,
                    [new(1, 100, stats.ToDictionary(s => s.Id, s => s.Value))]),
            };
            var table = new Poe2Gems([Gem(700), Gem(701), support], []);
            int[] gems = [Poe2Gems.Encode(700, 1, 0), Poe2Gems.Encode(701, 1, 1), .. stats.Length > 0 ? new[] { Poe2Gems.EncodeSupport(702, 1, 0, 0) } : []];
            var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(Warrior, Bow), Poe2StartingSkills.WeaponSetOneSource);
            var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5800, Mana: 4800, ClassRow: 6,
                Skills: [.. Poe2StartingSkills.For(Warrior), .. InstanceGemsPoe2.Skills(table, gems, hand)]);
            var zombie = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
                new MonsterObjectPoe2(200 + distance, 200, 1_000_000, MonsterObjectPoe2.BaseComponents),
                LevelStats: new(2, 1_000_000, 10, 10, Accuracy: 0, Evasion: Evasion, Armour: 0));
            Session = new InstanceSessionPoe2(player, monsters: [zombie], random: new Random(1), gems: gems, gemTable: table) { CombatRules = true };
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        }

        // Which of the shots land, one every 1.5 s with the same rolls each time.
        public string Shoot(uint skill)
        {
            Now += 10;   // a new evasion counter
            Session.CombatRandom = new Random(7);
            var landed = new char[Shots];
            for (int k = 0; k < Shots; k++)
            {
                int life = Session.MonsterLife(0);
                Session.Handle(Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + _distance.ToString("X8") + "00000000"), Now);
                Session.Handle(Convert.FromHexString("01AC00"), Now + 0.01);
                for (int t = 1; t <= 75; t++) Session.Tick(Now + t * 0.02);
                Now += 1.5;
                landed[k] = Session.MonsterLife(0) < life ? 'x' : '.';
            }
            return new(landed);
        }

        // The first gem's support out of its socket (GemSupportsPoe2Tests).
        public void TakeSupportOut()
        {
            uint gem = Session.SkillSlots.Single(e => e.X == 0).Id;
            string click = $"{InstanceGemsPoe2.SkillSlotsInventoryId:X8}{gem:X8}00000000";
            Assert.NotEmpty(Session.Handle(Convert.FromHexString(Poe2Build.Is100 ? $"003800{click}00FF0000" : $"003900{click}FF0000"), Now));
            Assert.NotNull(Session.Held);
        }
    }

    static int Hits(string shots) => shots.Count(c => c == 'x');

    [Theory]
    [InlineData(Near, 200, true)]
    [InlineData(Far, 200, true)]
    [InlineData(Near, -80, false)]
    [InlineData(Far, -80, false)]
    public void A_supports_accuracy_changes_its_own_skills_hits_at_any_range(int distance, int percent, bool better)
    {
        var plain = new Archer(distance);
        var archer = new Archer(distance, (Always, percent));
        string before = plain.Shoot(Supported);
        Assert.InRange(Hits(before), 5, Shots - 5);

        string with = archer.Shoot(Supported);

        Assert.True(better ? Hits(with) > Hits(before) + 3 : Hits(with) < Hits(before) - 3, $"{before} / {with}");
        Assert.Equal(before, archer.Shoot(Other));
        Assert.Equal(plain.Session.PlayerAccuracy(0), archer.Session.PlayerAccuracy(archer.Now));

        archer.TakeSupportOut();
        Assert.Equal(before, archer.Shoot(Supported));
    }

    [Fact]
    public void Overreach_loses_accuracy_within_two_metres_only()
    {
        string near = new Archer(Near).Shoot(Supported), far = new Archer(Far).Shoot(Supported);

        var close = new Archer(Near, (Close, -80));
        string with = close.Shoot(Supported);
        Assert.True(Hits(with) < Hits(near) - 3, $"{near} / {with}");
        Assert.Equal(near, close.Shoot(Other));

        Assert.Equal(far, new Archer(Far, (Close, -80)).Shoot(Supported));
    }

    [Fact]
    public void The_multipliers_apply_to_the_rating_before_its_falloff()
    {
        var session = new Archer(Near, (Always, 50), (Close, -80)).Session;
        double rating = session.PlayerAccuracy(0);
        Assert.Equal(6 + 8 * session.Sheet.Dexterity, rating, 6);

        double twoMetres = InstanceSessionPoe2.AreaCells(20);
        Assert.Equal(rating * 1.5 * 0.2, session.PlayerAttackAccuracy(Supported, 0, 0), 6);
        Assert.Equal(rating * 1.5 * 0.2, session.PlayerAttackAccuracy(Supported, twoMetres, 0), 6);
        Assert.Equal(rating * 1.5, session.PlayerAttackAccuracy(Supported, twoMetres + 0.1, 0), 6);
        foreach (uint unlinked in new uint[] { 0, 0x102, Other })
            Assert.Equal(rating, session.PlayerAttackAccuracy(unlinked, 0, 0));
    }

    [Fact]
    public void An_accuracy_stat_with_a_condition_the_server_does_not_judge_changes_nothing()
    {
        var m = new SkillModifiers();
        SupportsPoe2.ApplyStat(m, Close, -80);
        Assert.Equal((1, 0.2), (m.AccuracyMore, Math.Round(m.CloseAccuracyMore, 6)));
        SupportsPoe2.ApplyStat(m, Always, 30);
        SupportsPoe2.ApplyStat(m, IfEmpowered, 30);
        Assert.Equal((1.3, 0.2), (m.AccuracyMore, Math.Round(m.CloseAccuracyMore, 6)));

        var session = new Archer(Near, (IfEmpowered, 30)).Session;
        Assert.Equal(session.PlayerAccuracy(0), session.PlayerAttackAccuracy(Supported, 0, 0));
    }
}
