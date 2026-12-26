using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>SKILL-05: the character level and the attributes a skill gem needs (Agents/docs/poe2-gem-requirements.md),
/// and what the server refuses while they are short. Rolling Slam's requirement, types and weapons are gems.json's.</summary>
public class InstanceGemsPoe2TestsRequirements
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Release = Convert.FromHexString("01AC00");
    static readonly byte[] SetOne = [0x00, 0xfe, 0x00, 0], SetTwo = [0x00, 0xfe, 0x00, 1];
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);   // 15 strength, 7 dexterity, 7 intelligence
    const uint Main = 1, Weapon1 = 3, Ring1 = 7, SkillSlots = 63, Slam = InstanceGemsPoe2.FirstGemSkillId;
    const int GemLevel = 5, NeededLevel = 14, NeededStrength = 28;

    // ItemExperiencePerLevel type 0 (and ActorLevel at gem level 1).
    static readonly (int, int)[] Regular = [(1, 1), (2, 3), (3, 6), (4, 10), (5, 14), (6, 18), (7, 22), (8, 26), (9, 31), (10, 36), (11, 41),
        (12, 46), (13, 52), (14, 58), (15, 64), (16, 66), (17, 72), (18, 78), (19, 84), (20, 90)];

    static readonly Poe2Gems.Gem RollingSlam = new("Metadata/Items/Gems/SkillGemRollingSlam", 589, "Rolling Slam", 984173153, 440, 204, 1,
        Poe2Gems.SkillKind, 1, 100, 0, 0, new Poe2Gems.Effect(175, "RollingSlamPlayer", 840600159, "rolling_slam", "Rolling Slam"),
        [.. Enumerable.Range(1, 20).Select(l => new Poe2Gems.Level(l, 6112 + (uint)l, [7796 + (uint)l, 7836 + (uint)l, 7876 + (uint)l],
            new Poe2Gems.Combat(0, 20, [new(-2500, 14, Flags: Poe2Gems.HitFlags.Area), new(5000, 18, Flags: Poe2Gems.HitFlags.Area)], 14)))],
        SkillTypes: ["Attack", "Hit", "Melee", "Slam", "Area", "Totemable"], Weapons: [5, 10]) { RequiredLevels = Regular };
    static readonly Poe2Gems.Gem Herald = new("Metadata/Items/Gems/SkillGemHeraldOfAsh", 542, "Herald of Ash", 77, 1, 1, 1, Poe2Gems.SpiritKind, 1, 100, 0, 0,
        new Poe2Gems.Effect(542, "HeraldOfAshPlayer", 78, "herald_of_ash", "Herald of Ash"),
        [new Poe2Gems.Level(GemLevel, 1, [1], new Poe2Gems.Combat(0, 0, [])
        {
            Spirit = 30,
            Stats = new Dictionary<string, int> { ["base_skill_effect_duration"] = 3000, ["active_skill_base_area_of_effect_radius"] = 12 },
        })]) { RequiredLevels = Regular };
    static readonly Poe2Gems.Gem Brutality = Support(4100, "Brutality I", 1);
    static readonly Poe2Gems.Gem Lineage = Support(4101, "A lineage support", 65);   // 83 supports ask for level 65
    static readonly Poe2Gems.Uncut Uncut = new("Metadata/Items/Gems/SkillGemUncut6", 4907, "Uncut Skill Gem (Level 6)", 66, 6, Poe2Gems.SkillKind);

    static Poe2Gems.Gem Support(int row, string name, int level) => new("Metadata/Items/Gems/SupportGem" + row, row, name, (uint)row, row, row, 1,
        Poe2Gems.SupportKind, 0, 100, 0, 0, new Poe2Gems.Effect(row, name, (uint)row + 1, null, null),
        [new Poe2Gems.Level(1, 19917, [25133], new Poe2Gems.Combat(0, 0, [new(0, 0)], 0, Support: new(120, 25, 0, 0)))]) { RequiredLevels = [(1, level)] };

    static readonly Poe2Gems Table = new([RollingSlam, Herald, Brutality, Lineage], [Uncut]);

    static readonly Poe2Items.ItemType Club = new("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1",
        2040, "Wooden Club", 1886603766, 2, 3, 1, 52869, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Weapon", "Quality", "Sockets"],
        ItemClass: 12, Weapon: new(6, 10, 690, 13, 500), StartingClasses: [6], Attack: new(400, 400), Wieldable: 5, ClassName: "One Hand Mace");
    static readonly Poe2Items.ItemType Ring = new("Metadata/Items/Rings/FourRing1", 2583, "Iron Ring", 3693964635, 1, 1, 1, 36880,
        ["Base", "LocalStats", "Mods", "Sockets"]);
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new[] { Club, Ring,
        new(RollingSlam.Id, RollingSlam.Row, RollingSlam.Name, RollingSlam.Hash, 1, 1, 1, 9450, ["Base", "SkillGem", "Quality", "Sockets"]),
        new Poe2Items.ItemType(Uncut.Id, Uncut.Row, Uncut.Name, Uncut.Hash, 1, 1, 1, 16301, ["Base", "Usable", "Stack"], 1) }.ToDictionary(t => t.Id);

    // The ring's rolled mod: strength, or global_item_attribute_requirements_+%.
    const ushort StrengthMod = 200, CheaperMod = 201;
    static readonly Poe2ModTable Mods = new([Mod(StrengthMod, "additional_strength", 1, 50), Mod(CheaperMod, "global_item_attribute_requirements_+%", -50, 0)]);

    static Poe2ModTable.Mod Mod(ushort hash, string stat, int min, int max) =>
        new(stat, hash, stat, Poe2ModTable.Suffix, 1, 0, [stat], [new Poe2ModTable.ModStat(stat, min, max)], [("ring", 1), ("default", 0)]);

    static SavedItem WornRing(int value, ushort mod = StrengthMod) => new(Ring1, 0, 0, Ring.Hash, 1, Rarity: 1, Mods: [new SavedMod(mod, [value])]);

    // Passives' stats of their own, all allocated.
    const ushort OneNode = 0x0f60;

    sealed class Saves { public readonly List<IReadOnlyCollection<int>> Gems = []; public readonly List<IReadOnlyList<int>> Bar = []; public readonly List<IReadOnlyList<SavedItem>> Items = []; }

    // A Warrior of `level` with a club, `ring` and `gem` at level 5 in slot 0 with `supports` in its sockets, bound to the
    // bar's place 2; a monster of 100000 life at its feet's reach.
    static InstanceSessionPoe2 InWorld(int level = NeededLevel, SavedItem? ring = null, Poe2Gems.Gem? gem = null, Poe2Gems.Gem[]? supports = null,
        Saves? saves = null, (string Id, uint Key, int Value)[]? passive = null, Poe2Gems? table = null, SavedItem[]? items = null,
        IReadOnlyList<ChestObjectPoe2>? chests = null)
    {
        gem ??= RollingSlam;
        table ??= Table;
        var sheet = Poe2CharacterStats.For(Warrior, level);
        int[] gems = [Poe2Gems.Encode(gem.Row, GemLevel, 0), .. (supports ?? []).Select((s, i) => Poe2Gems.EncodeSupport(s.Row, 1, 0, i))];
        var hand = Poe2StartingSkills.For(Warrior, Club);
        var player = new PlayerObjectPoe2(200, 200, (uint)sheet.MaximumLife, Mana: (uint)sheet.MaximumMana, ClassRow: Warrior.Index,
            Experience: (uint)(level - 1) * 100, Stats: [.. sheet.Stats, .. Poe2StartingSkills.MainHandStats(Warrior, Club)],
            Skills: [.. hand, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(hand))]);
        var session = new InstanceSessionPoe2(player, itemTypes: Types, mods: Mods, gems: gems, gemTable: table, random: new Random(1),
            levelStarts: [.. Enumerable.Range(0, 100).Select(i => (uint)i * 100)],
            items: [new SavedItem(Weapon1, 0, 0, Club.Hash, 1), .. ring is null ? Array.Empty<SavedItem>() : [ring], .. items ?? []],
            onItems: saves is null ? null : saves.Items.Add, onGems: saves is null ? null : saves.Gems.Add,
            skillSlots: [2 << 24 | (int)Slam], onSkillSlots: saves is null ? null : saves.Bar.Add,
            passiveNodes: passive is null ? null : new Poe2Passives(new Dictionary<ushort, Poe2Passives.Node> { [OneNode] = new(OneNode, "n", "n", passive) }),
            passives: passive is null ? null : [Poe2Passives.Encode(OneNode, 0)], chests: chests,
            monsters: chests is null ? [new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
                new MonsterObjectPoe2(203, 200, 100000, MonsterObjectPoe2.BaseComponents))] : null);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        Assert.Equal(level, session.Level);
        return session;
    }

    static byte[] UseAt(uint skill, int x = 3, int y = 0) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    static byte[] UseOn(uint skill, uint target, int x = 203, int y = 200) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF08" + target.ToString("X8") + x.ToString("X8") + y.ToString("X8"));

    static byte[] PickUp(uint inventory, uint item) =>
        Convert.FromHexString("003900" + inventory.ToString("X8") + item.ToString("X8") + "00000000" + "FF" + "00" + "00");

    static byte[] Place(uint inventory) => Convert.FromHexString("003800" + inventory.ToString("X8") + "0000000000000000" + "00" + "FF" + "00" + "00");

    static uint RingId(InstanceSessionPoe2 s) => s.Worn[Poe2Equipment.Ring1Row].Single().Id;

    static void TakeOffRing(InstanceSessionPoe2 s, double now) => Assert.NotEmpty(s.Handle(PickUp(Ring1, RingId(s)), now));

    static void PutOnRing(InstanceSessionPoe2 s, double now) => Assert.NotEmpty(s.Handle(Place(Ring1), now));

    static bool Started(IEnumerable<byte[]> sent, uint skill = Slam) => sent.Any(m => m.Length > 2 && (m[0] << 8 | m[1]) == InstanceSkillsPoe2.ActionStartedId
        && Convert.ToHexString(m).Contains(skill == Slam && GameServer.Core.Protocol.Poe2Build.Is100 ? "86000000" : skill.ToString("X8")));

    // Uses the slam at the ground and says whether it started and what it cost.
    static (bool Started, int Mana) Try(InstanceSessionPoe2 s, double now)
    {
        int mana = s.PlayerMana;
        var sent = s.Handle(UseAt(Slam), now);
        s.Handle(Release, now + 0.01);
        return (Started(sent), mana - s.PlayerMana);
    }

    // The published tables of build 27491293's formula: Spark and Rolling Slam (100 %), Explosive Shot (50 % each).
    [Theory]
    [InlineData(3, 9, 0)]
    [InlineData(6, 14, 9)]
    [InlineData(14, 28, 17)]
    [InlineData(18, 35, 20)]    // 30.5 before rounding
    [InlineData(22, 41, 24)]
    [InlineData(26, 48, 28)]
    [InlineData(36, 65, 37)]
    [InlineData(58, 103, 57)]   // 98.5
    [InlineData(64, 113, 62)]
    [InlineData(78, 137, 75)]   // 132.5
    [InlineData(90, 157, 86)]
    public void The_attribute_grows_with_the_level_the_gem_needs(int level, int whole, int half)
    {
        Assert.Equal(whole, Poe2GemRequirements.Attribute(level, 100));
        if (half > 0) Assert.Equal(half, Poe2GemRequirements.Attribute(level, 50));
        Assert.Equal(0, Poe2GemRequirements.Attribute(level, 0));
    }

    [Fact]
    public void Seven_or_less_is_no_requirement()
    {
        Assert.Equal(0, Poe2GemRequirements.Attribute(1, 100));    // 2 + 4
        Assert.Equal(0, Poe2GemRequirements.Attribute(3, 50));     // 3 + 4
        Assert.Equal(8, Poe2GemRequirements.Attribute(3, 80));     // 4 + 4
    }

    [Fact]
    public void A_gem_needs_its_items_level_within_the_levels_its_item_may_have()
    {
        Assert.Equal((1, 14, 90, 90), (RollingSlam.RequiredLevel(1), RollingSlam.RequiredLevel(5), RollingSlam.RequiredLevel(20), RollingSlam.RequiredLevel(26)));
        var castOnMeleeKill = Herald with { RequiredLevels = [(8, 26)] };   // FixedLevel8
        Assert.Equal((26, 26, 26), (castOnMeleeKill.RequiredLevel(1), castOnMeleeKill.RequiredLevel(8), castOnMeleeKill.RequiredLevel(20)));
        Assert.Null((RollingSlam with { RequiredLevels = [] }).RequiredLevel(5));
        Assert.Null(Poe2GemRequirements.Of(RollingSlam with { RequiredLevels = [] }, 5));
        Assert.Equal(new Poe2GemRequirements.Needs(14, 28, 0, 0), Poe2GemRequirements.Of(RollingSlam, 5));
        // 28 × 0.96 = 26.88; × 0.88 = 24.64; nothing left.
        Assert.Equal((27, 25, 0), (Poe2GemRequirements.Of(RollingSlam, 5, -4)!.Value.Strength, Poe2GemRequirements.Of(RollingSlam, 5, -12)!.Value.Strength,
            Poe2GemRequirements.Of(RollingSlam, 5, -100)!.Value.Strength));
    }

    [Theory]
    [InlineData(NeededStrength - 1, false)]
    [InlineData(NeededStrength, true)]
    [InlineData(NeededStrength + 1, true)]
    public void A_gem_is_used_only_with_the_strength_it_needs(int strength, bool used)
    {
        var session = InWorld(ring: WornRing(strength - Warrior.Strength));
        Assert.Equal(strength, session.Sheet.Strength);

        Assert.Equal((used, used ? 14 : 0), Try(session, 1));
        // On a monster too; the mace's own attack needs no gem.
        Assert.Equal(used, Started(session.Handle(UseOn(Slam, session.MonsterId(0)), 5)));
        session.Handle(Release, 5.01);
        uint attack = Poe2StartingSkills.WeaponAttackId;
        Assert.True(Started(session.Handle(UseOn(attack, session.MonsterId(0)), 10), attack));
    }

    [Theory]
    [InlineData(NeededLevel - 1, false)]
    [InlineData(NeededLevel, true)]
    [InlineData(NeededLevel + 1, true)]
    public void A_gem_is_used_only_from_the_level_it_needs(int level, bool used)
    {
        var session = InWorld(level, WornRing(50));

        Assert.Equal((used, used ? 14 : 0), Try(session, 1));
    }

    [Fact]
    public void Taking_the_ring_off_and_putting_it_back_keeps_the_gem_its_supports_and_its_place_on_the_bar()
    {
        var saves = new Saves();
        var session = InWorld(ring: WornRing(NeededStrength - Warrior.Strength), supports: [Brutality], saves: saves);
        var gems = session.Gems.ToList();
        var item = Assert.Single(session.SkillSlots);
        uint cost = 17;                                                                      // 14 × 120 %
        Assert.Equal((true, (int)cost), Try(session, 1));

        TakeOffRing(session, 5);
        Assert.Equal(Warrior.Strength, session.Sheet.Strength);
        Assert.Equal((false, 0), Try(session, 6));
        Assert.Equal(gems, session.Gems);
        Assert.Equal(item, Assert.Single(session.SkillSlots));
        Assert.Equal(Brutality.Hash, item.Item.Sockets![0].Gem!.TypeHash);

        PutOnRing(session, 10);
        Assert.Equal((true, (int)cost), Try(session, 11));
        Assert.Equal(gems, session.Gems);
        Assert.Equal(item, Assert.Single(session.SkillSlots));
        Assert.Empty(saves.Gems);                                                            // never written: the save is the one loaded
        Assert.Empty(saves.Bar);
        Assert.Contains(saves.Items[^1], i => i.InventoryId == Ring1 && i.TypeHash == Ring.Hash);

        // The next area loads what was saved, without the ring: refused there too, and still in its slot.
        var next = InWorld(supports: [Brutality]);
        Assert.Equal(gems, next.Gems);
        Assert.Equal((false, 0), Try(next, 1));
    }

    [Fact]
    public void A_held_skill_stops_when_the_ring_comes_off_and_does_not_go_on_by_itself()
    {
        var session = InWorld(ring: WornRing(NeededStrength - Warrior.Strength));
        Assert.True(Started(session.Handle(UseAt(Slam), 1)));
        int Swings(double from, double to)
        {
            int n = 0;
            for (double t = from; t < to; t += 0.05) if (Started(session.Tick(t))) n++;
            return n;
        }
        Assert.True(Swings(1.05, 6) >= 2, "the hold swings again");

        TakeOffRing(session, 6);
        int mana = session.PlayerMana;
        Assert.Equal(0, Swings(6.05, 12));
        Assert.True(session.PlayerMana >= mana);
        PutOnRing(session, 12);
        Assert.Equal(0, Swings(12.05, 15));
        Assert.True(Started(session.Handle(UseAt(Slam), 15)));
    }

    [Fact]
    public void A_use_waiting_for_the_action_in_progress_is_checked_when_it_starts()
    {
        var session = InWorld(ring: WornRing(NeededStrength - Warrior.Strength));
        Assert.True(Started(session.Handle(UseAt(Slam), 1)));
        session.Handle(Release, 1.05);
        session.Handle(UseAt(Slam, 0, 3), 1.6);
        Assert.Equal(Slam, session.QueuedSkillId);
        int mana = session.PlayerMana;

        TakeOffRing(session, 1.7);
        for (double t = 1.75; t < 5; t += 0.05) Assert.False(Started(session.Tick(t)));

        Assert.Null(session.QueuedSkillId);
        Assert.True(session.PlayerMana >= mana);
    }

    [Theory]
    [InlineData(64, false)]
    [InlineData(65, true)]
    public void A_socketed_support_above_the_characters_level_holds_the_skill_back(int level, bool used)
    {
        var session = InWorld(level, WornRing(50), supports: [Brutality, Lineage]);

        Assert.Equal(used, Try(session, 1).Started);
        Assert.True(Try(InWorld(level, WornRing(50), supports: [Brutality]), 1).Started);
    }

    [Fact]
    public void Cutting_and_upgrading_a_gem_ask_for_nothing()
    {
        var saves = new Saves();
        var session = InWorld(level: 1, saves: saves, items: [new SavedItem(Main, 0, 0, Uncut.Hash, 1), new SavedItem(Main, 1, 0, Uncut.Hash, 1)]);
        var uncut = session.MainInventory.Select(e => e.Id).ToList();

        Assert.NotEmpty(session.Handle(Convert.FromHexString("005F00" + RollingSlam.Row.ToString("X8") + Main.ToString("X8") + uncut[0].ToString("X8")), 1));
        uint first = session.SkillSlots.Single(e => e.X == 0).Id;
        Assert.NotEmpty(session.Handle(Convert.FromHexString("006000" + Main.ToString("X8") + uncut[1].ToString("X8") + SkillSlots.ToString("X8")
            + first.ToString("X8") + "FF"), 2));

        Assert.Equal([Poe2Gems.Encode(RollingSlam.Row, 6, 0), Poe2Gems.Encode(RollingSlam.Row, 6, 1)], session.Gems);
        Assert.Equal(session.Gems, saves.Gems[^1]);
        Assert.Equal((false, 0), Try(session, 5));                                           // needs level 18 and 35 strength
    }

    [Fact]
    public void A_persistent_skill_goes_off_with_the_ring_and_comes_back_with_it()
    {
        var session = InWorld(ring: WornRing(NeededStrength - Warrior.Strength), gem: Herald);
        session.BonusSpirit = 100;
        double t = 0.1;
        void Run(double seconds) { for (double end = t + seconds; t < end; t += 0.05) session.Tick(t); }
        Run(1);
        Assert.Equal([Slam], session.ActivePersistent);
        Assert.Equal(30, session.SpiritReserved);

        TakeOffRing(session, t);
        Run(1);
        Assert.Empty(session.ActivePersistent);
        Assert.Equal(0, session.SpiritReserved);
        Assert.Empty(session.Handle(UseAt(Slam, 0, 0), t));

        PutOnRing(session, t);
        Run(1);
        Assert.Equal([Slam], session.ActivePersistent);
        Assert.Equal(30, session.SpiritReserved);
    }

    [Fact]
    public void The_strength_of_the_weapon_set_in_use_counts()
    {
        // The club gives the strength and set II is empty: the slam goes with the set, not only with its mace.
        var heavy = Club with { Id = "Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/Strong", Hash = 99, Row = 2099 };
        var types = new Dictionary<string, Poe2Items.ItemType>(Types) { [heavy.Id] = heavy };
        var player = new PlayerObjectPoe2(200, 200, 500, Mana: 500, ClassRow: Warrior.Index, Experience: 1300,
            Skills: [.. Poe2StartingSkills.For(Warrior, Club), .. InstanceGemsPoe2.Skills(Table, [Poe2Gems.Encode(RollingSlam.Row, GemLevel, 0)],
                InstanceGemsPoe2.HandOf(Poe2StartingSkills.For(Warrior, Club)))]);
        var session = new InstanceSessionPoe2(player, itemTypes: types, mods: Mods, gems: [Poe2Gems.Encode(RollingSlam.Row, GemLevel, 0)], gemTable: Table,
            levelStarts: [.. Enumerable.Range(0, 100).Select(i => (uint)i * 100)],
            items: [new SavedItem(Weapon1, 0, 0, heavy.Hash, 1, Rarity: 1, Mods: [new SavedMod(StrengthMod, [13])]), new SavedItem(15, 0, 0, Club.Hash, 1)]);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);

        Assert.True(Try(session, 1).Started);
        session.Handle(SetTwo, 5);
        Assert.Equal((false, 0), Try(session, 6));
        session.Handle(SetOne, 10);
        Assert.True(Try(session, 11).Started);
    }

    [Theory]
    [InlineData(-3, 27, true)]     // 28 × 0.97 = 27.16
    [InlineData(-1, 27, false)]    // 27.72
    public void Reduced_attribute_requirements_count(int percent, int strength, bool used)
    {
        var session = InWorld(ring: WornRing(strength - Warrior.Strength), passive: [("global_item_attribute_requirements_+%", 1286, percent)]);
        Assert.Equal(used, Try(session, 1).Started);

        // The same from an item.
        var worn = InWorld(ring: WornRing(percent, CheaperMod), passive: [("base_strength", 0, strength - Warrior.Strength)]);
        Assert.Equal(used, Try(worn, 1).Started);
    }

    [Fact]
    public void Adaptive_Capability_checks_a_gem_against_the_highest_attribute_and_tells_the_client()
    {
        var spark = RollingSlam with { Strength = 0, Intelligence = 100 };
        var table = new Poe2Gems([spark, Brutality], []);
        var ring = WornRing(NeededStrength - Warrior.Strength);
        Assert.False(Try(InWorld(ring: ring, gem: spark, table: table), 1).Started);

        var session = InWorld(ring: ring, gem: spark, table: table, passive: [("gem_requirements_can_be_satisfied_by_highest_attribute", 19489, 1)]);

        Assert.True(Try(session, 1).Started);
        var stats = session.Sheet.Stats;
        int Value(uint key) => stats.Single(s => s.Key == key).Value;
        Assert.Equal((28, 28, 28), (Value(Poe2CharacterStats.StrengthForGemRequirements), Value(Poe2CharacterStats.DexterityForGemRequirements),
            Value(Poe2CharacterStats.IntelligenceForGemRequirements)));
        // An item's requirements keep the attribute itself.
        Assert.Equal((28, 7, 7), (Value(Poe2CharacterStats.StrengthForRequirements), Value(Poe2CharacterStats.DexterityForRequirements),
            Value(Poe2CharacterStats.IntelligenceForRequirements)));
        Assert.Equal(1, Value(19489));
        Assert.Equal((15, 7, 7), Poe2CharacterStats.For(Warrior, 1).ForGems);
    }

    [Fact]
    public void Intelligence_can_stand_in_for_dexterity_only()
    {
        const string InsteadOfDexterity = "can_fulfill_dexterity_requirements_with_intelligence";
        bool Used(Poe2Gems.Gem gem, params (string, uint, int)[] stats) => Try(InWorld(gem: gem, table: new Poe2Gems([gem], []), passive: stats), 1).Started;
        var bow = RollingSlam with { Strength = 0, Dexterity = 100 };

        Assert.True(Used(bow, (InsteadOfDexterity, 27258, 1), ("base_intelligence", 0, 21)));
        Assert.False(Used(bow, (InsteadOfDexterity, 27258, 1), ("base_intelligence", 0, 20)));
        Assert.False(Used(bow, ("base_intelligence", 0, 21)));
        Assert.True(Used(bow, (InsteadOfDexterity, 27258, 1), ("base_dexterity", 0, 21)));
        Assert.False(Used(bow, (InsteadOfDexterity, 27258, 1), ("base_strength", 0, 21)));
        Assert.False(Used(RollingSlam, (InsteadOfDexterity, 27258, 1), ("base_intelligence", 0, 21)));
    }

    [Fact]
    public void A_breakable_is_not_broken_with_a_gem_that_cannot_be_used()
    {
        var boulder = Poe2Chests.Of(new Poe2Chests.ChestType("Metadata/Chests/MossyBoulder1", ["Positioned", "BaseEvents", "Animated", "Chest", "Stats",
            "ObjectMagicProperties", "InteractionAction"], "m.ao", "Boulder", 0, Drops: 0, Breakable: true), 203, 200);
        const uint Chest = 0x1001;

        Assert.Empty(InWorld(chests: [boulder]).Handle(UseOn(Slam, Chest), 1));
        Assert.True(Started(InWorld(ring: WornRing(13), chests: [boulder]).Handle(UseOn(Slam, Chest), 1)));
        // A click opens whatever it opens, with the interaction's own skill.
        Assert.True(Started(InWorld(chests: [boulder]).Handle(UseOn(0x2000C266, Chest), 1), 0x2000C266));
    }

    [Fact]
    public void A_gem_table_without_the_levels_refuses_nothing()
    {
        var old = RollingSlam with { RequiredLevels = [] };

        Assert.True(Try(InWorld(level: 1, gem: old, table: new Poe2Gems([old], [])), 1).Started);
    }

    [Fact]
    public void The_needed_levels_load_from_the_gem_table()
    {
        string path = Path.GetTempFileName();
        try
        {
            string Gem(int row, string more) => "{\"id\":\"g" + row + "\",\"row\":" + row + ",\"name\":\"G\",\"hash\":" + row + ",\"kind\":\"skill\",\"strength\":100,"
                + more + "\"effect\":{\"row\":1,\"id\":\"e\",\"hash\":2},\"levels\":[[1,1,[1]]]}";
            File.WriteAllText(path, "{\"skills\":[" + Gem(1, "\"requiredLevels\":[[1,1],[2,3],[3,6]],") + "," + Gem(2, "") + "],\"uncut\":[],\"starting\":[]}");

            var table = Poe2Gems.Load(path);

            Assert.Equal([(1, 1), (2, 3), (3, 6)], table.FindRow(1)!.RequiredLevels);
            Assert.Equal(6, table.FindRow(1)!.RequiredLevel(3));
            Assert.Empty(table.FindRow(2)!.RequiredLevels);
        }
        finally { File.Delete(path); }
    }
}
