using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A crossbow gem's load of 0.8 s and its shot, with early uses and weapon swaps in between: a use before the load
/// is done starts nothing, costs nothing and takes no bolt, and the loaded bolt is fired and paid for once.</summary>
public class AttackSkillsPoe2TestsCrossbow
{
    const uint Rounds = InstanceGemsPoe2.FirstGemSkillId, Punch = 0x102, Weapon1 = 3, Weapon2 = 15;
    const int Cost = 5, Life = 100_000;
    const double Loaded = 0.8;
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    static readonly byte[] Release = Convert.FromHexString("01AC00");

    static Poe2Items.ItemType Weapon(string name, uint hash, int wieldable, string itemClass, int range, int ms) =>
        new($"Metadata/Items/Weapons/{name}", (int)hash, name, hash, 2, 3, 1, 1, [],
            Weapon: new(100, 100, ms, range, 500), StartingClasses: [6], Wieldable: wieldable, ClassName: itemClass);
    static readonly Poe2Items.ItemType Crossbow = Weapon("Crossbow", 101, Poe2Items.CrossbowWieldable, "Crossbow", 120, 600),
        Club = Weapon("Club", 102, 5, "One Hand Mace", 13, 300);

    static byte[] Use(uint skill, int x) => Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + "00000000");
    static byte[] Swap(byte set) => [0x00, 0xfe, 0x00, set];

    // The crossbow in set I and the club in set II, a monster 5 cells off, one bolt a load.
    sealed class Range
    {
        public readonly InstanceSessionPoe2 Session;
        public double Now;
        public readonly List<double> Starts = [], Debits = [], Hits = [];

        public Range(bool emergency = false, int conserve = 0)
        {
            var gem = new Poe2Gems.Gem("Metadata/Items/Gems/SkillGemRounds", 700, "Rounds", 700, 700, 700, 1, Poe2Gems.SkillKind, 1, 100, 0, 0,
                new Poe2Gems.Effect(700, "Rounds", 700, "Rounds", "Rounds"),
                [new Poe2Gems.Level(1, 1, [1], new(0, 0, [new(0, 0, Flags: Poe2Gems.HitFlags.Hidden)], Cost, Shot: new Poe2Gems.Shot(163, "RoundsPlayer", 1, [1],
                    new(0, 0, [new(0, 0, Projectiles: 1, Flags: Poe2Gems.HitFlags.Projectile)]), Bolts: 1, LoadMs: 800)))],
                SkillTypes: ["CrossbowAmmoSkill", "Attack"], Weapons: [Poe2Items.CrossbowWieldable]);
            var reload = new Poe2Gems.Gem("Metadata/Items/Gems/TestReload", 701, "Reload", 701, 701, 701, 1,
                Poe2Gems.SkillKind, 1, 100, 0, 0, new(701, "EmergencyReloadPlayer", 701, "emergency_reload", "Reload",
                    Sets: [new("Reload", [], new Dictionary<string,int> { ["base_osm_duration"] = 6000, ["emergency_reload_damage_+%_final"] = 12 })]),
                [new(1, 2, [2], new(0, 0, [], 12, CooldownMs: 45000, Uses: 1))], Weapons: [Poe2Items.CrossbowWieldable]);
            var support = SkillSupportRegressionTests.Support(4594, new()
                { ["crossbow_attack_%_chance_to_not_consume_ammo"] = conserve }, ["CrossbowAmmoSkill"]);
            var table = new Poe2Gems(emergency ? [gem, reload] : [gem, support], []);
            int[] gems = emergency ? [Poe2Gems.Encode(700, 1, 0), Poe2Gems.Encode(701, 1, 1)] : [Poe2Gems.Encode(700, 1, 0)];
            if (conserve > 0) gems = [.. gems, Poe2Gems.EncodeSupport(support.Row, 1, 0, 0)];
            var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(Warrior, Crossbow), Poe2StartingSkills.WeaponSetOneSource);
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 1000, ClassRow: 6,
                    Skills: [.. Poe2StartingSkills.For(Warrior, Crossbow), .. InstanceGemsPoe2.Skills(table, gems, hand)]),
                monsters: [new("Metadata/Monsters/Test/Still", 1736, 2, new MonsterObjectPoe2(205, 200, Life, MonsterObjectPoe2.BaseComponents))],
                random: new Random(1), gems: gems, gemTable: table, weapon: Crossbow,
                itemTypes: new[] { Crossbow, Club }.ToDictionary(t => t.Id),
                items: [new(Weapon1, 0, 0, Crossbow.Hash, 1), new(Weapon2, 0, 0, Club.Hash, 1)]);
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        }

        public void Until(double end)
        {
            while (Now < end - 1e-9)
            {
                Now = Math.Round(Now + 0.01, 2);
                int mana = Session.PlayerMana, life = Session.MonsterLife(0);
                Note(Session.Tick(Now), mana);
                if (Session.MonsterLife(0) < life) Hits.Add(Now);
            }
        }

        public IReadOnlyList<byte[]> Send(double at, params byte[][] messages)
        {
            Until(at);
            var all = new List<byte[]>();
            foreach (var message in messages)
            {
                int mana = Session.PlayerMana;
                var answers = Session.Handle(message, Now);
                Note(answers, mana);
                all.AddRange(answers);
            }
            return all;
        }

        void Note(IEnumerable<byte[]> sent, int mana)
        {
            Starts.AddRange(sent.Where(m => m[0] == 0x01 && m[1] == 0xc8
                && BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == Session.PlayerId).Select(_ => Now));
            if (Session.PlayerMana < mana) Debits.Add(Now);
        }

        // The load from 0 to 0.8 s, let go at once.
        public void Load()
        {
            Send(0, Use(Rounds, 5), Release);
            Assert.Equal([0.0], Starts);
            Assert.Equal(1, Session.LoadedBolts(Rounds));
            Starts.Clear(); Debits.Clear();
        }

        public void AssertShots(params double[] at)
        {
            Assert.Equal(at, Starts);
            Assert.Equal(at, Debits);
            Assert.Equal(at.Length, Hits.Count);
            Assert.All(at.Zip(Hits), s => Assert.InRange(s.Second - s.First, 0.05, 0.7));
        }
    }

    [Fact]
    public void Conservation_keeps_the_bolt_but_each_real_shot_pays_and_hits()
    {
        var range = new Range(conserve: 100);
        range.Load();
        range.Send(1, Use(Rounds, 5), Release);
        range.Send(2, Use(Rounds, 5), Release);
        range.Until(3);
        range.AssertShots(1, 2);
        Assert.Equal(1, range.Session.LoadedBolts(Rounds));
    }

    // While the load is the player's action the client's queue holds the next use (400 ms at most).
    [Theory]
    [InlineData(0.3, null)]
    [InlineData(0.5, Loaded)]
    [InlineData(0.79, Loaded)]
    [InlineData(0.8, 0.8)]
    [InlineData(1.2, 1.2)]
    public void A_use_during_the_load_fires_only_when_it_is_done(double pressed, double? fired)
    {
        var range = new Range();
        range.Load();
        range.Send(pressed, Use(Rounds, 5), Release);
        range.Until(3);
        range.AssertShots(fired is double at ? [at] : []);
        Assert.Equal(fired is null ? 1 : 0, range.Session.LoadedBolts(Rounds));
    }

    // A swing of 0.3 s has taken the load's place as the player's action, so nothing holds the early use back but the load.
    [Theory]
    [InlineData(0.2, 0.3, false)]
    [InlineData(0.2, 0.55, false)]
    [InlineData(0.2, 0.79, false)]
    [InlineData(0.2, 0.8, false)]
    [InlineData(0.2, 0.3, true)]
    [InlineData(0.2, 0.55, true)]
    [InlineData(0.2, 0.79, true)]
    [InlineData(0.2, 0.8, true)]
    [InlineData(0.48, 0.79, true)]                                        // the swing ends just before the load
    public void A_use_before_the_deadline_is_refused_after_the_load_was_cut(double cut, double pressed, bool holds)
    {
        var range = new Range();
        range.Load();
        range.Send(cut, Swap(1), Use(Punch, 1), Release);
        Assert.Equal([cut], range.Starts);
        range.Starts.Clear();
        range.Send(pressed, Swap(0));
        var answer = range.Send(pressed, Use(Rounds, 5));
        bool ready = pressed >= Loaded;
        Assert.Equal(ready, answer.Count > 0);
        Assert.Equal(ready ? 0 : 1, range.Session.LoadedBolts(Rounds));
        if (!holds) range.Send(pressed, Release);
        range.Until(Loaded + 0.1);
        if (holds) range.Send(range.Now, Release);
        range.Until(3);
        range.AssertShots(ready || holds ? [Loaded] : []);
        Assert.Equal(ready || holds ? 0 : 1, range.Session.LoadedBolts(Rounds));
    }

    // The club neither fires the bolt nor loses it, before the deadline and after; the crossbow then fires it.
    [Theory]
    [InlineData(0.4)]
    [InlineData(0.8)]
    [InlineData(1.5)]
    public void Another_weapon_does_not_fire_the_loaded_bolt(double tried)
    {
        var range = new Range();
        range.Load();
        range.Send(0.3, Swap(1));
        range.Send(tried, Use(Rounds, 5));
        range.Until(3);
        range.AssertShots();
        Assert.Equal(1, range.Session.LoadedBolts(Rounds));

        range.Send(3, Swap(0));
        range.Until(4);
        range.AssertShots();                                              // the refused use left no hold behind
        range.Send(4, Use(Rounds, 5), Release);
        range.Until(6);
        range.AssertShots(4);
        Assert.Equal(0, range.Session.LoadedBolts(Rounds));
    }

    [Fact]
    public void A_use_refused_for_the_weapon_does_not_wait_for_the_crossbow()
    {
        var range = new Range();
        range.Load();
        range.Send(0.2, Swap(1), Use(Punch, 1), Release);
        range.Starts.Clear();
        Assert.Empty(range.Send(0.55, Use(Rounds, 5)));                   // the swing is over, the load is not
        range.Send(0.6, Swap(0));
        range.Until(3);
        range.AssertShots();
        Assert.Equal(1, range.Session.LoadedBolts(Rounds));
    }

    [Fact]
    public void A_held_load_ends_with_the_swap_and_keeps_its_bolt()
    {
        var range = new Range();
        range.Send(0, Use(Rounds, 5));
        range.Starts.Clear(); range.Debits.Clear();
        range.Send(0.3, Swap(1));
        range.Until(2);
        range.Send(2, Swap(0));
        range.Until(3);
        range.AssertShots();
        Assert.Equal(1, range.Session.LoadedBolts(Rounds));
    }

    [Theory]
    [InlineData(0.2, 112)]
    [InlineData(6.2, 100)]
    public void Emergency_reload_bonus_is_snapshot_at_launch_and_lost_on_normal_reload(double fire, int expected)
    {
        var range = new Range(emergency: true);
        range.Session.CombatRules = false;
        int mana = range.Session.PlayerMana;
        range.Send(0, Use(Rounds + 1, 5), Release);
        Assert.Equal(1, range.Session.LoadedBolts(Rounds));
        Assert.Equal(12, mana - range.Session.PlayerMana);
        range.Send(fire, Use(Rounds, 5), Release);
        range.Until(fire + 1);
        Assert.Equal(expected, Life - range.Session.MonsterLife(0));
        range.Send(fire + 1.1, Use(Rounds + 1, 5), Release);
        Assert.Equal(0, range.Session.LoadedBolts(Rounds)); // cooldown
        range.Send(fire + 1.3, Use(Rounds, 5), Release);
        range.Send(fire + 2.4, Use(Rounds, 5), Release);
        range.Until(fire + 3.5);
        Assert.Equal(expected + 100, Life - range.Session.MonsterLife(0));
    }
}
