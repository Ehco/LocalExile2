using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The player's attacks across Ketzuli's intermissions, with his own script: what is on its way when one begins does
/// nothing, he cannot be made the target of an attack until he returns, and a reset leaves nothing of an old intermission.</summary>
public class BossesAct2And3Poe2TestsKetzuli
{
    const string Ketzuli = "Metadata/Monsters/VaalSunWorshipper/VaalSunWorshipperBoss";
    const uint Punch = 0x102, Strike = InstanceGemsPoe2.FirstGemSkillId, BossId = 0x1001;
    const int Life = 1_000_000, Cost = 5;
    const double Away = 8;
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    static readonly byte[] Release = Convert.FromHexString("01AC00"), Resurrect = Convert.FromHexString("006C0000");
    static readonly Poe2Monsters.LevelStats Level = new(42, 1, 1, 10, 0, 0, 0);

    static readonly Poe2Bosses Bosses = Poe2Bosses.Parse("""
        {"bosses":[{"id":"Metadata/Monsters/VaalSunWorshipper/VaalSunWorshipperBoss","row":1,"name":"Ketzuli","areas":[{"area":"G3_12","level":42}],
          "killFlag":null,"bar":true,"skills":[{"effect":1,"id":"DTTSunWorshipperEnrageDash","active":"melee","castMs":1000,"levels":[[1,500,600]]}]}]}
        """);

    static Poe2Items.ItemType Weapon(int wieldable, int range) =>
        new($"Metadata/Items/Weapons/Test{wieldable}", 1, "Test", 1, 2, 3, 1, 1, [], Weapon: new(100, 100, 800, range, 500), Wieldable: wieldable);

    static Poe2Gems Table(bool bow, string[] flags)
    {
        string[] types = bow ? ["Attack", "Projectile", "RangedAttack"] : ["Attack", "Melee", "MeleeSingleTarget"];
        var hit = bow ? new Poe2Gems.Hit(0, 0, Projectiles: 1, Flags: Poe2Gems.HitFlags.Projectile) : new(0, 0);
        return new([new("Metadata/Items/Gems/Test", 700, "Test", 700, 700, 700, 1, Poe2Gems.SkillKind, 1, 100, 0, 0,
            new Poe2Gems.Effect(700, "Test", 700, "Test", "Test", Types: types, Sets: [new("Test", flags, new Dictionary<string, int>())]),
            [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [hit], Cost))], SkillTypes: types)], []);
    }

    // A bolt of 30 lightning damage, and Freezing Mark.
    static Poe2Gems Spell() => new([new("Metadata/Items/Gems/Test", 700, "Test", 700, 700, 700, 3, Poe2Gems.SkillKind, 1, 0, 0, 100,
        new Poe2Gems.Effect(700, "TestBolt", 700, "Test", "Test", CastMs: 700, Types: ["Spell", "Projectile"],
            Sets: [new("TestBolt", ["base_is_projectile"], new Dictionary<string, int>())]),
        [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [new(0, 0)], Cost,
            Sets: [new(0, new Dictionary<string, int> { ["base_number_of_projectiles"] = 1 },
                new Dictionary<string, (int, int)> { ["lightning"] = (30, 30) }, new Dictionary<string, int>())]))],
        SkillTypes: ["Spell", "Projectile"])], []);

    static Poe2Gems Mark() => new([new("Metadata/Items/Gems/Test", 700, "Test", 700, 700, 700, 3, Poe2Gems.SkillKind, 1, 0, 0, 100,
        new Poe2Gems.Effect(700, "FreezingMarkPlayer", 700, "Test", "Test", CastMs: 500, Types: ["Spell"]),
        [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [], Cost))])], []);

    static byte[] OnHim(uint skill) => Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF08" + BossId.ToString("X8") + "000000CC" + "000000C8");

    sealed class Fight
    {
        public readonly InstanceSessionPoe2 Session;
        public double Now;
        public readonly List<(double At, uint? Target)> Starts = [];
        public readonly List<double> Hits = [], Debits = [];

        // Ketzuli at (204, 200), four cells from the player.
        public Fight(string attack, params string[] flags)
        {
            bool bow = attack == "arrow";
            var weapon = bow ? Weapon(Poe2Items.BowWieldable, 120) : Weapon(5, 13);
            var table = attack switch { "spell" => Spell(), "mark" => Mark(), _ => Table(bow, bow ? ["base_is_projectile", .. flags] : flags) };
            int[] gems = [Poe2Gems.Encode(700, 1, 0)];
            var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(Warrior, weapon), Poe2StartingSkills.WeaponSetOneSource);
            var v = new Poe2Monsters.Variety(Ketzuli, 1, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 1500, MaximumAttackDistance: 6,
                MovementSpeed: 30, ObjectSize: 3, MaxAgroRange: 60, AttackEffect: 1, AttackLevels: [[1, 500, 600]]);
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5_000_000, Mana: 1000, ClassRow: 6,
                    Skills: [.. Poe2StartingSkills.For(Warrior), .. InstanceGemsPoe2.Skills(table, gems, hand)]),
                monsters: [new(Ketzuli, 1, 42, new MonsterObjectPoe2(204, 200, Life, v.Components), v, Level, Poe2Monsters.AttackOf(v, Level))],
                random: new Random(3), gems: gems, gemTable: table) { BossTable = Bosses };
            Assert.Same(InstanceSessionPoe2.BossScripts.Find(Ketzuli), Session.ScriptFor(Ketzuli));
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
            Until(() => Session.BossFighting(0), 5);
        }

        public void Step()
        {
            Now = Math.Round(Now + 0.01, 2);
            int life = Session.MonsterLife(0), mana = Session.PlayerMana;
            Note(Session.Tick(Now), mana);
            if (Session.MonsterLife(0) < life) Hits.Add(Now);
        }

        public void Until(Func<bool> done, double limit)
        {
            double end = Now + limit;
            while (!done()) { Assert.True(Now < end, $"not reached by {Now}"); Step(); }
        }

        public void To(double end) { while (Now < end - 1e-9) Step(); }

        public void Send(params byte[][] messages)
        {
            foreach (var message in messages)
            {
                int mana = Session.PlayerMana;
                Note(Session.Handle(message, Now), mana);
            }
        }

        void Note(IEnumerable<byte[]> sent, int mana)
        {
            foreach (var m in sent)
                if (m[0] == 0x01 && m[1] == 0xc8 && BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == Session.PlayerId)
                    Starts.Add((Now, (m[14] & 0x80) != 0 ? BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(15)) : null));
            if (Session.PlayerMana < mana) Debits.Add(Now);
        }

        public void Clear() { Starts.Clear(); Hits.Clear(); Debits.Clear(); }

        // A blow takes him to the threshold of the next phase, and no further; the time its intermission begins.
        public double Intermission(int phase)
        {
            Session.DamageMonsterQuietly(0, Life, Now).ToList();
            Assert.Equal(phase == 1 ? 660_000 : 330_000, Session.MonsterLife(0));
            Until(() => Session.BossPhase(0) == phase, 12);
            return Now;
        }
    }

    public static TheoryData<string, int> Attacks()
    {
        var data = new TheoryData<string, int>();
        foreach (string attack in new[] { "punch", "strike", "arrow", "spell" }) foreach (int phase in new[] { 1, 2 }) data.Add(attack, phase);
        return data;
    }

    static uint SkillOf(string attack) => attack == "punch" ? Punch : Strike;

    // The fight up to the intermission of `phase`: the time it begins, and the fight just before with a press at `before`.
    static Fight At(string attack, int phase, double lead, out double begins, params string[] flags)
    {
        double Begins(Fight f) { if (phase == 2) { f.Intermission(1); f.To(f.Now + Away); } return f.Intermission(phase); }
        begins = Begins(new Fight(attack, flags));                          // the same fight without the press
        var fight = new Fight(attack, flags);
        if (phase == 2) { fight.Intermission(1); fight.To(fight.Now + Away); }
        fight.Session.DamageMonsterQuietly(0, Life, fight.Now).ToList();
        fight.Clear();
        fight.To(begins - lead);
        return fight;
    }

    [Theory]
    [MemberData(nameof(Attacks))]
    public void A_hit_on_its_way_when_the_intermission_begins_does_nothing_and_the_next_one_lands_once(string attack, int phase)
    {
        uint skill = SkillOf(attack);
        var fight = At(attack, phase, lead: 0.1, out double begins);
        fight.Send(OnHim(skill), Release);
        Assert.Equal(BossId, Assert.Single(fight.Starts).Target);           // still a target
        int floor = fight.Session.MonsterLife(0);
        fight.To(begins);
        Assert.Equal(phase, fight.Session.BossPhase(0));
        fight.To(begins + Away - 0.05);
        Assert.Empty(fight.Hits);
        Assert.Equal(floor, fight.Session.MonsterLife(0));

        fight.To(begins + Away + 0.05);
        fight.Clear();
        fight.Send(OnHim(skill), Release);
        fight.To(fight.Now + 3);
        Assert.Equal(BossId, Assert.Single(fight.Starts).Target);
        Assert.Single(fight.Hits);
        Assert.InRange(floor - fight.Session.MonsterLife(0), 1, 200);
    }

    // An attack made at him while he is away goes at the ground where he is, as a hold does when its target dies.
    [Theory]
    [MemberData(nameof(Attacks))]
    public void He_is_no_target_until_he_returns(string attack, int phase)
    {
        uint skill = SkillOf(attack);
        var fight = At(attack, phase, lead: 0, out double begins);
        fight.To(begins + 3);
        fight.Clear();
        int floor = fight.Session.MonsterLife(0);
        fight.Send(OnHim(skill));
        Assert.Null(Assert.Single(fight.Starts).Target);
        fight.To(begins + Away - 0.05);
        Assert.True(fight.Starts.Count > 2);                                // held on
        Assert.All(fight.Starts, s => Assert.Null(s.Target));
        Assert.Equal(skill == Strike ? fight.Starts.Count : 0, fight.Debits.Count);
        fight.Send(Release);
        Assert.Empty(fight.Hits);
        Assert.Equal(floor, fight.Session.MonsterLife(0));
    }

    [Theory]
    [MemberData(nameof(Attacks))]
    public void A_hold_on_him_goes_on_at_the_ground_and_takes_him_up_again(string attack, int phase)
    {
        uint skill = SkillOf(attack);
        var fight = At(attack, phase, lead: 0.1, out double begins);
        fight.Send(OnHim(skill));
        fight.To(begins + Away + 2.5);
        fight.Send(Release);
        var during = fight.Starts.Where(s => s.At >= begins && s.At < begins + Away).ToList();
        var after = fight.Starts.Where(s => s.At >= begins + Away).ToList();
        Assert.True(during.Count > 4);
        Assert.All(during, s => Assert.Null(s.Target));
        Assert.True(after.Count > 1);
        Assert.All(after, s => Assert.Equal(BossId, s.Target));
        Assert.All(fight.Hits, at => Assert.True(at >= begins + Away));
        Assert.NotEmpty(fight.Hits);
    }

    // A poison laid on him just before he returns would go on hurting him afterwards.
    [Theory]
    [InlineData("strike")]
    [InlineData("arrow")]
    public void A_hit_in_the_intermission_leaves_no_poison_on_him(string attack)
    {
        foreach (bool away in new[] { false, true })
        {
            var fight = At(attack, 1, lead: 0.1, out double begins, "global_poison_on_hit");
            fight.To(begins + Away + (away ? -1 : 0.05));
            fight.Send(OnHim(Strike), Release);
            int before = fight.Session.MonsterLife(0);
            fight.To(begins + Away + 4);
            Assert.Equal(away, fight.Hits.Count == 0);
            if (!away) Assert.True(fight.Hits.Count > 2);                   // the hit, then the poison
            else Assert.Equal(before, fight.Session.MonsterLife(0));
        }
    }

    [Fact]
    public void A_mark_does_not_pick_him_until_he_returns()
    {
        var fight = At("mark", 1, lead: 0, out double begins);
        fight.To(begins + 3);
        fight.Send(OnHim(Strike), Release);
        fight.To(fight.Now + 1);
        Assert.Empty(fight.Session.MonsterDebuffs(0, fight.Now));
        fight.To(begins + Away + 0.05);
        fight.Send(OnHim(Strike), Release);
        fight.To(fight.Now + 1);
        Assert.Equal("FreezingMarkPlayer", Assert.Single(fight.Session.MonsterDebuffs(0, fight.Now)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_reset_in_an_intermission_starts_a_whole_fight_that_the_old_one_does_not_touch(int phase)
    {
        var fight = At("strike", phase, lead: 0, out double begins);
        fight.To(begins + 5);                                               // three seconds before his return
        typeof(InstanceSessionPoe2).GetField("_playerLife", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(fight.Session, 0);
        fight.Step();
        fight.Send(Resurrect);
        Assert.Equal((false, 0, Life), (fight.Session.BossFighting(0), fight.Session.BossPhase(0), fight.Session.MonsterLife(0)));
        fight.Clear();
        fight.Send(OnHim(Strike), Release);                                 // at once: he is there to be hit
        Assert.Equal(BossId, Assert.Single(fight.Starts).Target);
        fight.To(fight.Now + 1);
        Assert.Single(fight.Hits);

        fight.Until(() => fight.Session.BossFighting(0), 5);
        double again = fight.Intermission(1);                               // his first one again, for its own eight seconds
        fight.Clear();
        fight.To(again + Away - 1.5);
        fight.Send(OnHim(Strike), Release);
        fight.To(again + Away - 0.05);
        Assert.Null(Assert.Single(fight.Starts).Target);
        Assert.Empty(fight.Hits);
        Assert.Equal(1, fight.Session.BossPhase(0));
        fight.To(again + Away + 0.05);
        fight.Send(OnHim(Strike), Release);
        fight.To(fight.Now + 1);
        Assert.Single(fight.Hits);
    }
}
