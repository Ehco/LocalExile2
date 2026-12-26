using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;

namespace GameServer.Core.Tests;

/// <summary>The supports of a summoning skill on its own minions: their life, the damage they deal and the damage they
/// take. Every minion here has 700 life and hits for 60; the zombie it fights hits for 40.</summary>
public class MinionsPoe2TestsSupports
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const string Zombie = "Metadata/Monsters/Zombies/PlayerSummoned/PlayerSummonedZombie_",
        Warrior = "Metadata/Monsters/Skeletons/PlayerSummoned/SkeletonWarriorPlayerSummoned", Hound = "Metadata/Monsters/Hellhound/HellhoundPlayerSummoned";
    const int FeedingFrenzy = 4280, MeatShield = 4099, Loyalty = 4800;

    // supports.json's rows on build 27491293 (level 1), and the skills' types.
    static readonly Poe2Supports Data = new(
    [
        Support(FeedingFrenzy, "Feeding Frenzy I", "SupportFeedingFrenzyPlayer", "CreatesMinion",
            new() { ["feeding_frenzy_minion_damage_taken_+%_final"] = 20, ["feeding_frenzy_minion_damage_+%_final"] = 30 }),
        Support(MeatShield, "Meat Shield I", "SupportMeatShieldPlayer", "CreatesMinion",
            new() { ["support_minion_defensive_stance_minion_damage_taken_+%_final"] = -35, ["support_meat_shield_minion_damage_+%_final"] = -35 }),
        Support(Loyalty, "Loyalty", "SupportLoyaltyPlayer", "Companion",
            new() { ["support_trusty_companion_minion_life_+%_final"] = -30, ["support_loyalty_parent_damage_takes_%_from_companion_life"] = 10 }),
    ],
    [
        new(494, "RaiseZombiePlayer", ["Minion", "CreatesMinion", "Duration", "Physical", "CreatesUndeadMinion"], ["Attack", "Hit", "Melee"], false),
        // No skill the server has is a Companion's on that build: this Raise Zombie takes Loyalty for its life.
        new(495, "RaiseZombiePlayer", ["Minion", "CreatesMinion", "Duration", "Physical", "CreatesUndeadMinion", "Companion"], ["Attack", "Hit", "Melee"], false),
        new(4370, "SummonSkeletalWarriorsPlayer", ["Minion", "CreatesMinion", "Persistent", "CreatesSkeletonMinion"], ["Attack", "Hit", "Melee"], false),
        new(4451, "SummonInfernalHoundPlayer", ["Minion", "CreatesMinion", "Persistent", "Fire"], ["Attack", "Hit", "Melee"], false),
        new(4016, "UnearthPlayer", ["Spell", "Minion", "CreatesMinion", "Duration"], ["Attack", "Hit", "Melee"], false),
    ]);

    static Poe2Supports.Support Support(int row, string name, string effect, string allowed, Dictionary<string, int> stats) =>
        new(row, name, effect, 1, 1, [allowed], [], ["MinionsAreUndamagable"], false, false, [new(1, 100, stats)]);

    static Poe2Gems.Gem Skill(int row, string effect, Poe2Gems.Combat combat) => new($"Metadata/Items/Gem/{row}", row, effect, (uint)row, row, row, 3,
        Poe2Gems.SkillKind, 1, 0, 0, 100, new Poe2Gems.Effect(row, effect, (uint)row, effect, effect, Minion: true), [new Poe2Gems.Level(1, 1, [1], combat)]);

    static readonly Poe2Gems.Combat Raise = new(0, 0, [], MinionLevel: 3, MinionLimit: 1, DurationMs: 6000);
    const int RaiseZombie = 494, RaiseCompanion = 495, Warriors = 4370, SummonHound = 4451, Unearth = 4016, PainOffering = 542, BoneOffering = 541;

    static readonly Poe2Gems Table = Poe2Gems.WithSupports(new(
    [
        Skill(RaiseZombie, "RaiseZombiePlayer", Raise), Skill(RaiseCompanion, "RaiseZombiePlayer", Raise), Skill(Unearth, "UnearthPlayer", Raise),
        Skill(Warriors, "SummonSkeletalWarriorsPlayer", new Poe2Gems.Combat(0, 0, [], MinionLevel: 2)
            { Stats = new Dictionary<string, int> { ["minion_base_resummon_time_ms"] = 1000, ["skill_desired_initial_amount"] = 3 } }),
        Skill(SummonHound, "SummonInfernalHoundPlayer", new Poe2Gems.Combat(0, 0, [], MinionLevel: 2)
            { Stats = new Dictionary<string, int> { ["infernal_familiar_minion_burns_for_%_max_life"] = 20, ["infernal_familiar_minion_burn_radius"] = 25 } }),
        Skill(PainOffering, "PainOfferingPlayer", new Poe2Gems.Combat(0, 0, [])
            { Stats = new Dictionary<string, int> { ["base_skill_effect_duration"] = 60000, ["pain_offering_damage_+%"] = 20 } }),
        Skill(BoneOffering, "BoneOfferingPlayer", new Poe2Gems.Combat(0, 0, [])
            { Stats = new Dictionary<string, int> { ["base_skill_effect_duration"] = 60000, ["bone_offering_damage_taken_+%_final"] = -15 } }),
        .. Data.Supports.Select(s => new Poe2Gems.Gem("Metadata/Items/Gems/SupportGem" + s.Row, s.Row, s.Name, (uint)(0x50000000 + s.Row), s.Row, s.Row, 1,
            Poe2Gems.SupportKind, 1, 100, 0, 0, new Poe2Gems.Effect(s.Row, s.Effect, (uint)s.Row, null, null),
            [new Poe2Gems.Level(1, (uint)s.Row, [(uint)s.Row], new Poe2Gems.Combat(0, 0, []))], GemType: 1)),
    ], []), Data);

    static Poe2Monster Monster(string id, ushort row, int x, int y, uint life, int damage)
    {
        var variety = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 1000, MaximumAttackDistance: 6,
            MovementSpeed: 30, MaxAgroRange: 40);
        return new(id, row, 2, new MonsterObjectPoe2(x, y, life, MonsterObjectPoe2.BaseComponents, Skills: [new(ActorSkillsPoe2.FirstSkillId, 21391, 26777)]),
            variety, null, new Poe2Monsters.Attack(damage, damage, 1000, 6, 21391, 26777));
    }

    static uint Slot(int slot) => InstanceGemsPoe2.FirstGemSkillId + (uint)slot;

    // One definition per variety and level, as the Gateway makes them: the minions of every skill share it.
    readonly Dictionary<(string, byte), Poe2Monster> _definitions = [];

    Poe2Monster Definition(string variety, ushort row, byte level)
    {
        if (!_definitions.TryGetValue((variety, level), out var type)) _definitions[(variety, level)] = type = Monster(variety, row, 0, 0, 700, 60) with { Level = level };
        return type;
    }

    // The player with a gem in each slot and its supports; the zombie to fight 14 cells east, and corpses round it.
    InstanceSessionPoe2 Session((int Gem, int[] Supports)[] slots, int zombieDamage = 40, uint zombieLife = 1_000_000)
    {
        int[] gems = [.. slots.Select((s, slot) => Poe2Gems.Encode(s.Gem, 1, slot)),
            .. slots.SelectMany((s, slot) => s.Supports.Select((row, socket) => Poe2Gems.EncodeSupport(row, 1, slot, socket)))];
        var session = new InstanceSessionPoe2(
            new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100_000, Mana: 200, Skills: [.. InstanceGemsPoe2.Skills(Table, gems)]),
            monsters: [Monster("Metadata/Monsters/Zombies/Live", 1735, 214, 200, zombieLife, zombieDamage),
                .. Enumerable.Range(0, 8).Select(k => Monster("Metadata/Monsters/Zombies/Corpse", 1736, 210 + k % 4, k < 4 ? 197 : 203, 0, 5))],
            gems: gems, gemTable: Table, minionAt: level => Definition(Poe2Monsters.UnearthMinion, 1706, level), random: new Random(1))
        {
            MinionOf = (variety, level) => variety switch
            {
                Zombie => Definition(Zombie, 1661, level), Warrior => Definition(Warrior, 1653, level), Hound => Definition(Hound, 1700, level), _ => null,
            },
        };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static byte[] UseAt(uint skill, uint target) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF08" + target.ToString("X8") + "000000D2" + "000000C8");
    static byte[] UseHere(uint skill) => Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + "00000000" + "00000000");

    static ushort Id(byte[] m) => (ushort)(m[0] << 8 | m[1]);
    static uint Actor(byte[] m) => (uint)(m[2] << 24 | m[3] << 16 | m[4] << 8 | m[5]);

    /// <summary>What each minion dealt with its hits, what its burn dealt, and what the zombie took off each minion (it goes
    /// for the one that hit it last).</summary>
    sealed class Fight
    {
        public readonly SortedDictionary<uint, HashSet<int>> Dealt = [], Taken = [];
        public readonly HashSet<int> Burnt = [];
    }

    // Runs the fight in steps short enough to tell every hit apart.
    static Fight Run(InstanceSessionPoe2 session, double from, double to)
    {
        var fight = new Fight();
        for (int step = (int)Math.Round(from * 100) + 1; step <= (int)Math.Round(to * 100); step++)
        {
            var lives = session.MinionIds.ToDictionary(id => id, id => session.MinionLife(id)!.Value);
            int zombie = session.MonsterLife(0);
            var hits = session.Tick(step / 100.0).Where(m => Id(m) == InstanceSkillsPoe2.ActionHitId).Select(Actor).Where(lives.ContainsKey).ToList();
            int dealt = zombie - session.MonsterLife(0);
            if (hits.Count == 1 && dealt > 0) Add(fight.Dealt, hits[0], dealt);
            else if (hits.Count == 0 && dealt > 0) fight.Burnt.Add(dealt);
            foreach (var (id, life) in lives)
                if (session.MinionLife(id) is int left && left < life) Add(fight.Taken, id, life - left);
        }
        return fight;
        static void Add(SortedDictionary<uint, HashSet<int>> to, uint id, int damage) => (to.TryGetValue(id, out var set) ? set : to[id] = []).Add(damage);
    }

    static void AssertHits(Fight fight, uint minion, int dealt, int taken)
    {
        Assert.Equal([dealt], fight.Dealt[minion]);
        Assert.Equal([taken], fight.Taken[minion]);
    }

    // 60 × 1.3 × 0.65 = 50.7 and 40 × 1.2 × 0.65 = 31.2 with both: each support once.
    [Theory]
    [InlineData(RaiseZombie, new int[0], 700, 60, 40)]
    [InlineData(RaiseZombie, new[] { FeedingFrenzy }, 700, 78, 48)]
    [InlineData(RaiseZombie, new[] { MeatShield }, 700, 39, 26)]
    [InlineData(RaiseZombie, new[] { FeedingFrenzy, MeatShield }, 700, 51, 31)]
    [InlineData(RaiseZombie, new[] { Loyalty }, 700, 60, 40)]                 // for companions only: refused
    [InlineData(RaiseCompanion, new[] { Loyalty }, 490, 60, 40)]
    [InlineData(RaiseCompanion, new[] { Loyalty, FeedingFrenzy }, 490, 78, 48)]
    [InlineData(Unearth, new[] { FeedingFrenzy }, 700, 78, 48)]
    public void A_skills_supports_are_on_its_own_minions_at_every_summoning(int gem, int[] supports, int life, int dealt, int taken)
    {
        // The same species from two skills, only the first of them with supports. Each minion lives 6 s: the first fights
        // alone for 3, then both, then the second alone. Then both are summoned again.
        int other = gem == Unearth ? Unearth : RaiseZombie;
        var session = Session([(gem, supports), (other, [])]);
        for (int round = 0; round < 3; round++)
        {
            double at = round * 10;
            var (supported, created) = Summon(0, 1 + round, at);
            Assert.Equal(life, session.MinionLife(supported));
            // The client gets the same maximum with the object (from the first corpse; Unearth then takes the minions').
            if (round == 0)
                Assert.EndsWith(Convert.ToHexString(new MonsterObjectPoe2(210, 197, (uint)life, MonsterObjectPoe2.BaseComponents, Team: 0,
                    Skills: [new(ActorSkillsPoe2.FirstSkillId, 21391, 26777)]).Blob()), Convert.ToHexString(created));
            var first = Run(session, at + 0.6, at + 3.3);
            var (plain, _) = Summon(1, 5 + round, at + 3.3);   // not in step with the first
            Assert.Equal((700, session.MinionVariety(supported)), (session.MinionLife(plain), session.MinionVariety(plain)));
            var both = Run(session, at + 3.9, at + 9.99);

            AssertHits(first, supported, dealt, taken);
            Assert.Equal([dealt], both.Dealt[supported]);
            AssertHits(both, plain, 60, 40);
            Assert.Empty(session.MinionIds);
        }
        Assert.All(_definitions.Values, d => Assert.Equal((700u, 60), (d.Object.Life, d.Attack!.MaximumDamage)));   // still as they were made

        (uint Minion, byte[] Created) Summon(int slot, int corpse, double at)
        {
            session.Handle(UseAt(Slot(slot), session.MonsterId(corpse)), at);
            var created = Assert.Single(session.Tick(at + 0.6), m => Id(m) == InstanceProtocolPoe2.CreateObjectId);
            return (Assert.Single(session.MinionsOf(Slot(slot))), created);
        }
    }

    [Fact]
    public void An_offering_and_the_supports_count_once_each()
    {
        var session = Session([(RaiseZombie, [FeedingFrenzy]), (Warriors, []), (PainOffering, []), (BoneOffering, [])]);
        Run(session, 0, 1);
        session.Handle(UseHere(Slot(2)), 1);      // each impales a warrior; the third fights on, and they come back
        session.Handle(UseHere(Slot(3)), 1.01);
        HashSet<int> zombiesDealt = [], zombiesTook = [], warriorsDealt = [], warriorsTook = [];
        for (int round = 0; round < 4; round++)
        {
            double at = 1.1 + round * 6.3;
            session.Handle(UseAt(Slot(0), session.MonsterId(1 + round)), at);
            session.Tick(at + 0.6);
            uint zombie = Assert.Single(session.MinionsOf(Slot(0)));
            var fight = Run(session, at + 0.6, at + 6.3);
            foreach (var (id, dealt) in fight.Dealt) (id == zombie ? zombiesDealt : warriorsDealt).UnionWith(dealt);
            foreach (var (id, taken) in fight.Taken) (id == zombie ? zombiesTook : warriorsTook).UnionWith(taken);
        }

        Assert.Equal([94], zombiesDealt);          // 60 × 1.3 × 1.2 = 93.6
        Assert.Equal([41], zombiesTook);           // 40 × 1.2 × 0.85 = 40.8
        Assert.Equal([72], warriorsDealt);         // the offerings alone
        Assert.Equal([34], warriorsTook);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]     // taken out between Unearth's use and its raise: the use's supports count
    public void A_support_taken_out_leaves_with_the_next_summoning(bool raising)
    {
        var session = Session([(raising ? Unearth : RaiseZombie, [FeedingFrenzy])]);
        session.Handle(UseAt(Slot(0), session.MonsterId(1)), 0);
        double removed = raising ? 0.2 : 0.61;
        if (!raising) session.Tick(0.6);
        uint gem = Assert.Single(session.SkillSlots).Id, inventory = InstanceGemsPoe2.SkillSlotsInventoryId;
        string click = inventory.ToString("X8") + gem.ToString("X8") + "00000000";
        Assert.NotEmpty(session.Handle(Convert.FromHexString(GameServer.Core.Protocol.Poe2Build.Is100 ? "003800" + click + "00FF0000" : "003900" + click + "FF0000"), removed));
        Assert.Empty(session.GemModifiers(Slot(0)).Applied);

        var before = Run(session, removed, 6.8);
        session.Handle(UseAt(Slot(0), session.MonsterId(2)), 7);
        var after = Run(session, 7, 13);

        AssertHits(before, Assert.Single(before.Dealt).Key, 78, 48);
        AssertHits(after, Assert.Single(after.Dealt).Key, 60, 40);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 4)]
    public void A_saved_mastery_registers_and_summons_the_raised_warrior_level(bool equipped, int expected)
    {
        var gem = Table.FindRow(Warriors)!;
        var first = gem.Levels[0];
        gem = gem with { Levels = [first, first with { GemLevel = 2, Combat = first.Combat! with { MinionLevel = 4 } }] };
        var mastery = Table.FindRow(FeedingFrenzy)! with
        {
            SupportData = Support(FeedingFrenzy, "Mastery", "Mastery", "Minion", new() { ["supported_minion_skill_gem_level_+"] = 1 })
        };
        var table = new Poe2Gems([gem, mastery], []);
        int[] saved = equipped ? [Poe2Gems.Encode(Warriors, 1, 0), Poe2Gems.EncodeSupport(FeedingFrenzy, 1, 0, 0)]
            : [Poe2Gems.Encode(Warriors, 1, 0)];
        var player = new PlayerObjectPoe2(200, 200, Life: 5000, Mana: 200, Skills: InstanceGemsPoe2.Skills(table, saved));
        var session = new InstanceSessionPoe2(player, gems: saved, gemTable: table)
        {
            MinionOf = (variety, level) => variety == Warrior ? Definition(Warrior, 1653, level) : null,
        };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        for (int step = 0; step <= 100; step++) session.Tick(step / 100.0);
        Assert.Equal(3, session.MinionIds.Count);
        Assert.All(session.MinionIds, id => Assert.Equal(expected, session.MinionLevel(id)));
        Assert.Equal(saved.Order(), session.Gems.Order());
    }

    [Fact]
    public void A_persistent_minion_that_comes_back_has_its_supports_once_again()
    {
        var session = Session([(Warriors, [FeedingFrenzy])], zombieDamage: 300);
        var fight = Run(session, 0, 30);

        Assert.True(fight.Dealt.Count > 6, $"{fight.Dealt.Count} warriors fought, the three and those that came back");
        Assert.All(fight.Dealt.Values, dealt => Assert.Equal([78], dealt));
        Assert.All(fight.Taken.Values, taken => Assert.Equal([360], taken));
    }

    // "Minions from Supported Skills deal X% more Damage", whatever deals it. A twentieth of its 700 life each half second.
    [Theory]
    [InlineData(new int[0], 60, 70)]
    [InlineData(new[] { FeedingFrenzy }, 78, 91)]
    public void An_infernal_hounds_burn_has_its_supports_damage_too(int[] supports, int hit, int burn)
    {
        var session = Session([(SummonHound, supports)]);
        var fight = Run(session, 0, 8);

        Assert.Equal([burn], fight.Burnt);
        Assert.Contains(hit, fight.Dealt[session.MinionsOf(Slot(0)).Single()]);
    }
}
