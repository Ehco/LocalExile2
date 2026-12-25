using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The "+N to Level of all … Skills" stats in the player's Stats component: the client adds them to the level it
/// shows for a gem ("+1 Level from Global Modifiers"), and the skill's record is made with the same levels.</summary>
public class GemLevelStatsPoe2Tests
{
    const uint Main = 1, Weapon1 = 3, Offhand1 = 4, First = InstanceGemsPoe2.FirstGemSkillId;
    const int Fire = 0, Chaos = 1, Spell = 2, Sword = 3, Strength = 4;             // rows of the GemTags table below
    const uint ChaosSpell = 0x249d, FireSpell = 0x249a, SpellKey = 0x2499, SwordKey = 0x733d;   // 1.0.1's keys
    const ushort ChaosNode = 100, StrengthNode = 101;
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    // Stats rows, the client's keys less one, as in 1.0.1's table.
    static readonly Poe2ClientTables Tables = Load("""
        [{"Id":"fire","LocalLevelStat":9369,"LocalQualityStat":9802},{"Id":"chaos","LocalLevelStat":9372,"LocalQualityStat":9805},
         {"Id":"spell","LocalLevelStat":null,"LocalQualityStat":9368},{"Id":"sword","LocalLevelStat":null,"LocalQualityStat":29500},
         {"Id":"strength","LocalLevelStat":null,"LocalQualityStat":9807}]
        """);

    static Poe2ClientTables Load(string gemTags)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"gem-tags-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(folder, "client-tables"));
        try
        {
            File.WriteAllText(Path.Combine(folder, "client-tables.json"), """{"rows":{"GemTags":5}}""");
            File.WriteAllText(Path.Combine(folder, "client-tables", "GemTags.json"), gemTags);
            var tables = Poe2ClientTables.Load(folder);
            Poe2GemLevelStats.Of(tables);                                          // reads the file, once
            return tables;
        }
        finally { Directory.Delete(folder, true); }
    }

    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        0x11223344, 1, 3, 1, 100, ["Base", "Mods", "Wieldable", "Weapon", "Quality", "Sockets"], ItemClass: 8, Stance: 2, Wieldable: 2,
        ClassName: "Wand", Grants: new(177, "WeaponGrantedChaosboltPlayer", "Chaos Bolt", 750, [[1, 6193, 7957, 50, 90]]));
    static readonly Poe2Items.ItemType Focus = new("Metadata/Items/Armours/Focii/FourFocus1", 2500, "Twig Focus", 0x11223355, 2, 2, 1, 101,
        ["Base", "Mods", "Armour", "Sockets"], ItemClass: 27, Armour: new(0, 0, 10), Wieldable: 12, ClassName: "Focus");
    static readonly Poe2Items.ItemType TwoHandSword = new("Metadata/Items/Weapons/TwoHandWeapons/TwoHandSwords/Sword", 2019, "Sword", 105, 2, 4, 1, 1,
        ["Base", "LocalStats", "Mods", "Wieldable", "Weapon"], ItemClass: 15, Wieldable: 8,
        Weapon: new(6, 10, 690, 13, 500), Attack: new(400, 400), ClassName: "Two Hand Sword");

    static Poe2ModTable.Mod Mod(ushort hash, string stat) => new(stat, hash, stat, Poe2ModTable.Prefix, 1, 0, [stat], [new(stat, 1, 9)], [("default", 1)]);
    static readonly Poe2ModTable Mods = new([Mod(1, "chaos_spell_skill_gem_level_+"), Mod(2, "fire_spell_skill_gem_level_+"),
        Mod(3, "spell_skill_gem_level_+"), Mod(4, "sword_skill_gem_level_+"), Mod(5, "corrupted_skill_gem_level_+")]);

    static readonly Poe2Passives Nodes = new(new Dictionary<ushort, Poe2Passives.Node>
    {
        [ChaosNode] = new(ChaosNode, "chaos1", "Chaos", [("chaos_spell_skill_gem_level_+", ChaosSpell, 1)]),
        [StrengthNode] = new(StrengthNode, "strength1", "Strength", [("strength_skill_gem_level_+", 0x2650, 2)]),
    });

    static readonly Poe2Gems.Gem Contagion = TenLevels(SpellsPoe2Tests.SpellGem("ContagionPlayer", ["Spell", "Area", "Duration", "DamageOverTime", "Chaos"],
        1000, [new("ContagionPlayer", [], new() { ["base_skill_effect_duration"] = 5000 }, new() { ["base_chaos_damage_to_deal_per_minute"] = 117 })]));

    // Level n has the effect row 7000 + n.
    static Poe2Gems.Gem TenLevels(Poe2Gems.Gem gem) => gem with
        { Levels = [.. Enumerable.Range(1, 10).Select(n => gem.Levels[0] with { GemLevel = n, EffectsPerLevelRow = (uint)(7000 + n) })] };

    static SavedItem Item(uint inventory, Poe2Items.ItemType type, params (ushort Hash, int Value)[] mods) =>
        new(inventory, 0, 0, type.Hash, 1, Rarity: mods.Length > 0 ? (byte)1 : (byte)0, Mods: [.. mods.Select(m => new SavedMod(m.Hash, [m.Value]))]);

    sealed class World(InstanceSessionPoe2 session, IReadOnlyList<byte[]> entered)
    {
        public InstanceSessionPoe2 Session => session;
        public IReadOnlyList<byte[]> Entered => entered;
        /// <summary>The gem level the first socketed skill's record is made for.</summary>
        public int RecordLevel => (int)session.PlayerSkills.Single(s => s.Id == First).EffectsPerLevelRow - 7000;
        public int Sheet(uint key) => session.Sheet.Stats.Where(s => s.Key == key).Sum(s => s.Value);
    }

    static World Enter(IReadOnlyList<int> tags, Poe2Gems.Gem? gem = null, IEnumerable<int>? passives = null, bool tables = true, params SavedItem[] items)
    {
        gem ??= Contagion;
        var table = new Poe2Gems([gem], []).WithTags(new Dictionary<int, IReadOnlyList<int>> { [gem.Row] = tags });
        if (tables) table = table.WithClientTables(Tables);
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        var witch = Poe2Classes.Of(CharacterClass.Witch);
        var starting = Poe2StartingSkills.For(witch, Wand);
        var player = new PlayerObjectPoe2(200, 200, 58, Mana: 48, ClassRow: witch.Index,
            Stats: [.. Poe2CharacterStats.For(witch, 1, Nodes.Modifiers((passives ?? []).Select(p => ((ushort)p, (ushort)0)))).Stats],
            Skills: [.. starting, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(starting))]);
        var session = new InstanceSessionPoe2(player, random: new Random(1), gems: gems, gemTable: table, gold: 100_000, passives: passives,
            itemTypes: new[] { Wand, Focus, TwoHandSword }.ToDictionary(t => t.Id), weapon: Wand, items: items, mods: Mods,
            questPassivePoints: 5, passiveNodes: Nodes);
        session.SetUpPassiveRules(null, rules: true);
        return new(session, session.Handle(AreaGenerated, 0));
    }

    static readonly int[] ChaosSpellTags = [Spell, Chaos];

    // The value of a key in the last of these messages that carries it as InstanceCombatPoe2.StatsUpdate and the player object
    // write it, or null when none does.
    static int? Sent(IEnumerable<byte[]> messages, uint key)
    {
        int? last = null;
        foreach (var m in messages)
            for (int value = 0; value < 10; value++)
                if (m.AsSpan().IndexOf(InstanceCombatPoe2.StatsUpdate(1, [(key, value)]).AsSpan(15)) >= 0) last = value;
        return last;
    }

    static IReadOnlyList<byte[]> StatLists(IEnumerable<byte[]> sent) => [.. sent.Where(m => (m[0] << 8 | m[1]) == InstanceCombatPoe2.StatsUpdateId)];

    static IReadOnlyList<byte[]> Move(World w, uint from, uint item, uint to)
    {
        var up = w.Session.Handle(Convert.FromHexString($"003900{from:X8}{item:X8}00000000FF0000"), 1);
        return [.. up, .. w.Session.Handle(Convert.FromHexString($"003800{to:X8}000000000000000000FF0000"), 1)];
    }

    [Fact]
    public void Entering_with_the_wand_worn_sends_its_levels_and_leaves_the_gem_as_it_is()
    {
        var w = Enter(ChaosSpellTags, items: Item(Weapon1, Wand, (1, 1)));
        var plain = Enter(ChaosSpellTags, items: Item(Weapon1, Wand));

        Assert.Equal((1, 1), (w.Sheet(ChaosSpell), Sent(w.Entered, ChaosSpell)));
        Assert.Equal((0, null), (plain.Sheet(ChaosSpell), Sent(plain.Entered, ChaosSpell)));
        Assert.Equal((2, 1), (w.RecordLevel, plain.RecordLevel));
        // The gem item's own level (its experience) and the save's stay.
        Assert.Equal(plain.Session.SkillSlots.Single().Item.GemExperience, w.Session.SkillSlots.Single().Item.GemExperience);
        Assert.Equal([Poe2Gems.Encode(Contagion.Row, 1, 0)], w.Session.Gems);
    }

    [Fact]
    public void Putting_an_item_on_sends_its_levels_and_taking_it_off_sends_0()
    {
        var w = Enter(ChaosSpellTags, items: [Item(Weapon1, Wand, (1, 1)), Item(Main, Focus, (1, 2))]);

        var on = StatLists(Move(w, Main, w.Session.MainInventory.Single().Id, Offhand1));
        Assert.Equal((3, 4), (w.Sheet(ChaosSpell), w.RecordLevel));
        Assert.Equal(3, on.Count);                                                 // the base list and both weapon sets'
        Assert.All(on, m => Assert.Equal(3, Sent([m], ChaosSpell)));

        var off = StatLists(Move(w, Offhand1, w.Session.Worn[Poe2Equipment.Offhand1Row].Single().Id, Main));
        Assert.All(off, m => Assert.Equal(1, Sent([m], ChaosSpell)));

        off = StatLists(Move(w, Weapon1, w.Session.Worn[Poe2Equipment.Weapon1Row].Single().Id, Main));
        Assert.NotEmpty(off);
        Assert.All(off, m => Assert.Equal(0, Sent([m], ChaosSpell)));
        Assert.Equal((0, 1), (w.Sheet(ChaosSpell), w.RecordLevel));
    }

    [Fact]
    public void The_other_weapon_sets_items_count_only_while_it_is_in_use()
    {
        uint weapon2 = Poe2Equipment.Weapon2Row + 1u;
        var w = Enter(ChaosSpellTags, items: [Item(Weapon1, Wand, (1, 1)), Item(weapon2, Wand, (3, 2))]);
        byte[] Swap(byte set) => new LoginWriter().U16(InstanceEquipmentPoe2.SwapWeaponSetId).U8(0).U8(set).ToArray();
        Assert.Equal((1, null), (Sent(w.Entered, ChaosSpell), Sent(w.Entered, SpellKey)));

        var second = StatLists(w.Session.Handle(Swap(1), 1));
        Assert.All(second, m => Assert.Equal((0, 2), (Sent([m], ChaosSpell), Sent([m], SpellKey))));
        Assert.Equal(3, w.RecordLevel);

        var first = StatLists(w.Session.Handle(Swap(0), 2));
        Assert.All(first, m => Assert.Equal((1, 0), (Sent([m], ChaosSpell), Sent([m], SpellKey))));
        Assert.Equal((3, 3, 2), (second.Count, first.Count, w.RecordLevel));
    }

    [Fact]
    public void A_passives_levels_add_to_the_items_once_and_go_with_the_refund()
    {
        var w = Enter(ChaosSpellTags, items: Item(Weapon1, Wand, (1, 1)));

        var allocated = StatLists(w.Session.Handle(new LoginWriter().U16(InstancePassivesPoe2.AllocateId).U8(0).U16(ChaosNode)
            .U8(0).U16(0).U8(0).ToArray(), 1));
        Assert.NotEmpty(allocated);
        Assert.All(allocated, m => Assert.Equal(2, Sent([m], ChaosSpell)));
        Assert.Equal((2, 3), (w.Sheet(ChaosSpell), w.RecordLevel));

        byte[] refund = new LoginWriter().U16(InstancePassivesPoe2.RefundId).U8(0).U16(ChaosNode).U8(0).ToArray();
        var refunded = StatLists(w.Session.Handle(refund, 2));
        Assert.NotEmpty(refunded);
        Assert.All(refunded, m => Assert.Equal(1, Sent([m], ChaosSpell)));
        Assert.Equal(2, w.RecordLevel);
    }

    [Fact]
    public void A_passive_kept_from_the_save_stays_when_the_item_goes()
    {
        var w = Enter(ChaosSpellTags, passives: [ChaosNode], items: Item(Weapon1, Wand, (1, 1)));
        Assert.Equal((2, 3), (Sent(w.Entered, ChaosSpell), w.RecordLevel));

        var off = StatLists(Move(w, Weapon1, w.Session.Worn[Poe2Equipment.Weapon1Row].Single().Id, Main));
        Assert.All(off, m => Assert.Equal(1, Sent([m], ChaosSpell)));
        Assert.Equal((1, 2), (w.Sheet(ChaosSpell), w.RecordLevel));
    }

    [Fact]
    public void The_record_counts_the_levels_by_the_gems_tags_as_the_client_does()
    {
        int Level(int[] tags, params (ushort, int)[] mods) => Enter(tags, items: Item(Weapon1, Wand, mods)).RecordLevel;

        Assert.Equal(1, Level(ChaosSpellTags, (2, 1)));                             // fire spells only
        Assert.Equal(4, Level(ChaosSpellTags, (1, 1), (3, 2)));                     // chaos spells and all spells
        Assert.Equal(1, Level([Chaos], (1, 1), (3, 2)));                            // no spell
        Assert.Equal(1, Level(ChaosSpellTags, (5, 1)));                             // corrupted gems: not counted, and not sent
        // No ActiveSkillType names a strength skill.
        Assert.Equal(3, Enter([Spell, Strength], passives: [StrengthNode], items: Item(Weapon1, Wand)).RecordLevel);
        // Without the tables the skill's types decide, and nothing is sent.
        var typed = Enter([], tables: false, items: Item(Weapon1, Wand, (1, 1)));
        Assert.Equal((2, null), (typed.RecordLevel, Sent(typed.Entered, ChaosSpell)));
    }

    [Fact]
    public void A_swords_levels_are_sent_and_counted_once()
    {
        var slash = Contagion with { Weapons = [8] };
        var w = Enter([Sword], slash, items: Item(Weapon1, TwoHandSword, (4, 3)));

        Assert.Equal((3, 3, 4), (w.Sheet(SwordKey), Sent(w.Entered, SwordKey), w.RecordLevel));
    }

    [Theory]
    [InlineData("chaos_spell_skill_gem_level_+", ChaosSpell)]
    [InlineData("fire_spell_skill_gem_level_+", FireSpell)]
    [InlineData("spell_skill_gem_level_+", SpellKey)]
    [InlineData("sword_skill_gem_level_+", SwordKey)]
    [InlineData("spell_spell_skill_gem_level_+", 0u)]
    [InlineData("corrupted_skill_gem_level_+", 0u)]
    [InlineData("base_cast_speed_+%", 0u)]
    public void The_keys_are_the_tables_stats(string stat, uint key)
    {
        var stats = Poe2GemLevelStats.Of(Tables);
        Assert.Equal((key, key != 0), (stats.Key(stat), stats.IsKey(key)));
    }

    [Fact]
    public void The_stats_for_all_and_elemental_skills_are_known_by_name()
    {
        var stats = Poe2GemLevelStats.Of(Tables);
        if (Poe2Build.Is101) Assert.Equal((0x3770u, 0x4f57u), (stats.Key("all_skill_gem_level_+"), stats.Key("elemental_skill_gem_level_+")));
        Assert.True(stats.Raises("all_skill_gem_level_+", [Sword]));
        Assert.True(stats.Raises("elemental_skill_gem_level_+", [Spell, Fire]));
        Assert.False(stats.Raises("elemental_skill_gem_level_+", [Spell, Chaos]));
        Assert.Null(stats.Raises("all_skill_gem_level_+", []));
        Assert.Null(Poe2GemLevelStats.Of(Poe2ClientTables.Empty).Raises("all_skill_gem_level_+", [Sword]));
        Assert.Equal(0u, Poe2GemLevelStats.Of(Poe2ClientTables.Empty).Key("all_skill_gem_level_+"));
    }
}
