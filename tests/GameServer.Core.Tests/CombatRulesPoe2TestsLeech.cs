using System.Reflection;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Leech under the combat rules on a given clock: the same recovery whatever the frames, up to the maximum, from
/// the hit on and not after death; and the instant recovery without the rules.</summary>
public class CombatRulesPoe2TestsLeech
{
    const uint GemId = InstanceGemsPoe2.FirstGemSkillId;
    const int MaximumLife = 5800, MaximumMana = 4800;
    // A strike of 100 physical leeches 400 % of it as life and as mana. A second gives 2 % of a pool: 116 and 96.
    const int LifeLeech = 400, ManaLeech = 400;
    const double LifePerSecond = MaximumLife * Poe2CombatRules.LeechRatePerSecond;
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    static readonly string[] Types = ["Attack", "Melee", "MeleeSingleTarget"];
    static readonly Poe2Items.ItemType Club =
        new("Metadata/Items/Weapons/TestClub", 1, "Test", 1, 2, 3, 1, 1, [], Weapon: new(100, 100, 800, 13, 500), Wieldable: 5);

    static Poe2Gems.Gem Gem(ushort row) => new($"Metadata/Items/Gems/Test{row}", row, "Strike", row, row, row, 1, Poe2Gems.SkillKind, 1, 100, 0, 0,
        new Poe2Gems.Effect(row, "Strike", row, "Strike", "Strike", Types: Types, Sets: [new("Strike", [], new Dictionary<string, int>())]),
        [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [new(0, 0)]))], SkillTypes: Types);

    // The player with the leeching strike beside a monster of much life, which swings for `swing` every 2 s from 1 s on (0: never).
    static InstanceSessionPoe2 InWorld(int life, int mana, bool rules = true, int swing = 0)
    {
        var support = Gem(701) with
        {
            Kind = Poe2Gems.SupportKind, GemType = 1,
            SupportData = new(701, "Support", "Support", 1, 1, ["Attack"], [], [], false, false, [new(1, 100, new Dictionary<string, int>
            {
                ["base_life_leech_from_physical_attack_damage_permyriad"] = LifeLeech * 100,
                ["base_mana_leech_from_physical_attack_damage_permyriad"] = ManaLeech * 100,
            })]),
        };
        var table = new Poe2Gems([Gem(700), support], []);
        int[] gems = [Poe2Gems.Encode(700, 1, 0), Poe2Gems.EncodeSupport(701, 1, 0, 0)];
        var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(Warrior, Club), Poe2StartingSkills.WeaponSetOneSource);
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: MaximumLife, Mana: MaximumMana, ClassRow: 6,
            Skills: [.. Poe2StartingSkills.For(Warrior), .. InstanceGemsPoe2.Skills(table, gems, hand)]);
        const string zombie = "Metadata/Monsters/Zombies/CourtGuardZombieUnarmed";
        var variety = new Poe2Monsters.Variety(zombie, 1736, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000,
            MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var session = new InstanceSessionPoe2(player, monsters: [new Poe2Monster(zombie, 1736, 2, new MonsterObjectPoe2(204, 200, 1_000_000,
                MonsterObjectPoe2.BaseComponents), swing > 0 ? variety : null, new(2, 1_000_000, 10, 10, 0, 0, 0),
                swing > 0 ? new(swing, swing, 2000, 7, 21391, 26777) : null)], random: new Random(1), gems: gems, gemTable: table)
            { CombatRules = rules, CombatRandom = new NoCriticals() };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), swing > 0 ? -InstanceSessionPoe2.ArrivalSeconds : 0);
        SetPools(session, life, mana);
        return session;
    }

    sealed class NoCriticals : Random
    {
        public override double NextDouble() => 0.999;
    }

    static void SetPools(InstanceSessionPoe2 session, int life, int mana)
    {
        void Set(string field, int value) => typeof(InstanceSessionPoe2).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(session, value);
        Set("_playerLife", life);
        Set("_playerMana", mana);
    }

    static void Strike(InstanceSessionPoe2 session, double now)
    {
        session.Handle(Convert.FromHexString("01A500" + GemId.ToString("X8") + "0400FF00" + "00000004" + "00000000"), now);
        session.Handle(Convert.FromHexString("01AC00"), now);
    }

    static int Dealt(InstanceSessionPoe2 session) => 1_000_000 - session.MonsterLife(0);

    // Two strikes whose leech overlaps, on the same frames up to 2 s, then the pools given.
    static InstanceSessionPoe2 Leeching(int life, int mana)
    {
        var session = InWorld(1000, 0);
        Strike(session, 0);
        for (int k = 0; k <= 100; k++)
        {
            if (k == 50) Strike(session, 1);
            session.Tick(k * 0.02);
        }
        Assert.Equal(200, Dealt(session));
        Assert.True(session.LeechLeft.Life > LifeLeech && session.LeechLeft.Mana > ManaLeech, $"{session.LeechLeft}");
        SetPools(session, life, mana);
        return session;
    }

    [Theory]
    [InlineData(100, 0)]                                  // both leeches run on
    [InlineData(MaximumLife - 50, 0)]                     // the life is full on the way
    [InlineData(100, MaximumMana - 50)]                   // the mana is
    [InlineData(MaximumLife, MaximumMana)]                // both are from the start
    public void Small_steps_and_one_long_step_recover_the_same(int life, int mana)
    {
        var small = Leeching(life, mana);
        var one = Leeching(life, mana);
        double left = small.LeechLeft.Life;
        Assert.Equal(small.LeechLeft, one.LeechLeft);

        for (int k = 1; k <= 199; k++)
        {
            small.Tick(2 + k * 0.01);
            Assert.InRange(small.PlayerLife, 0, MaximumLife);
            Assert.InRange(small.PlayerMana, 0, MaximumMana);
        }
        one.Tick(3.99);

        Assert.Equal((small.PlayerLife, small.PlayerMana), (one.PlayerLife, one.PlayerMana));
        Assert.Equal(small.LeechLeft.Life, one.LeechLeft.Life, 6);
        Assert.Equal(small.LeechLeft.Mana, one.LeechLeft.Mana, 6);
        // Nothing is left of a leech whose pool is full, and of one still running all but what the pool got.
        if (life == 100) Assert.Equal(left - one.LeechLeft.Life, one.PlayerLife - life, 1d);
        if (life != 100) Assert.Equal((MaximumLife, 0d), (one.PlayerLife, one.LeechLeft.Life));
        if (mana != 0) Assert.Equal((MaximumMana, 0d), (one.PlayerMana, one.LeechLeft.Mana));
    }

    // The player's hits land between two frames, when they are due (DueTick).
    [Fact]
    public void Leech_runs_from_the_hit_not_from_the_frame_before_it()
    {
        var session = InWorld(100, 0);
        session.Tick(0);
        Strike(session, 0);
        session.Tick(0.01);
        double hit = 0.01;
        while (Dealt(session) == 0) session.DueTick(hit = session.PlayerDueAt(hit)!.Value);
        Assert.True(hit > 0.05, $"{hit}");
        Assert.Equal((100, (double)LifeLeech), (session.PlayerLife, session.LeechLeft.Life));

        session.Tick(hit + 0.5);

        Assert.Equal(100 + (int)(LifePerSecond * 0.5), session.PlayerLife);
        Assert.Equal(LifeLeech - LifePerSecond * 0.5, session.LeechLeft.Life, 6);
    }

    [Fact]
    public void A_full_pool_ends_its_leech_for_good()
    {
        var session = Leeching(MaximumLife - 50, 0);
        session.Tick(3);
        Assert.Equal((MaximumLife, 0d), (session.PlayerLife, session.LeechLeft.Life));

        SetPools(session, 1000, 0);
        session.Tick(4);
        Assert.Equal(1000, session.PlayerLife);
    }

    [Fact]
    public void Pending_leech_does_not_bring_the_dead_back()
    {
        var session = InWorld(1000, 0, swing: 100_000);
        session.Tick(0);
        Strike(session, 0);
        double now = 0;
        while (session.PlayerLife > 0)
        {
            Assert.True(now < 3, "the monster never hit");
            if (Dealt(session) > 0) Assert.True(session.LeechLeft.Life > 0);
            session.Tick(now += 0.02);
        }
        Assert.Equal(100, Dealt(session));                 // the strike landed first
        Assert.True(session.LeechLeft.Life > 0);

        foreach (double later in new[] { 0.02, 0.04, 2 })
        {
            var sent = session.Tick(now + later);
            Assert.Equal((0, (0d, 0d)), (session.PlayerLife, session.LeechLeft));
            Assert.DoesNotContain(sent, m => m.SequenceEqual(InstanceCombatPoe2.LifeUpdate(session.PlayerId, 1)));
        }
    }

    [Theory]
    [InlineData(1000, 1000 + LifeLeech)]
    [InlineData(MaximumLife - 50, MaximumLife)]
    public void Without_the_rules_a_hits_leech_is_paid_once_and_at_once(int life, int after)
    {
        var session = InWorld(life, 0, rules: false);
        Strike(session, 0);
        double now = 0;
        while (Dealt(session) == 0)
        {
            Assert.True(now < 3, "the strike never landed");
            Assert.Equal(life, session.PlayerLife);
            session.Tick(now += 0.02);
        }
        Assert.Equal((after, (0d, 0d)), (session.PlayerLife, session.LeechLeft));

        for (int k = 1; k <= 200; k++) session.Tick(now + k * 0.02);
        Assert.Equal((100, after), (Dealt(session), session.PlayerLife));
    }
}
