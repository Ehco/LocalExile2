using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The campaign's permanent bonuses (live 2026-12-25: Beira's Head of the Winter Wolf, used in Clearfell, did
/// nothing): using the item gives its stats at once, on the panel and in the defences, and they stay with other gear and in
/// the next area. The quest table is written as quests.py writes it.</summary>
public class QuestRewardStatsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Flasks = 12, RingInventory = 7;
    // (element)_damage_resistance_% and uncapped_(element)_damage_resistance_%, Stats.datc64 row + 1 on 1.0.1.
    const uint Fire = 0x12c, Cold = 0x12b, Chaos = 0x12e;
    static readonly uint UncappedFire = Poe2Build.Stat(0x7dfu), UncappedCold = Poe2Build.Stat(0x7e0u), UncappedChaos = Poe2Build.Stat(0x7e2u);

    const string Q = "Metadata/Items/QuestItems/Gallows/";
    const string Head = Q + "Act1/CroneDrop", Essence = Q + "Act1/ManorGargoyleDrop", Skull = Q + "Act1/SpiritDraught1",
        Stone = Q + "Act3/SnakeLadyPotionConsumable", Clarity = Q + "Act3/SnakeLadyPotionConsumable3", Tattoo = Q + "Act4/Tattoo1";

    const string Table = """
        {"flags":["CroneDropHeld","CroneDropUsed","ManorGargoyleHeld","ManorGargoyleUsed","SpiritDraught1Held","SpiritDraught1Used",
                  "SnakeLadyPotionHeld","SnakeLadyPotionHeld3","SnakeLadyPotionUsedMaster","SnakeLadyPotionUsed1","SnakeLadyPotionUsed3",
                  "Tattoo1Held","Tattoo1UsedMaster","Tattoo1Used","MedallionHyenaActive"],
         "waypoints":[],"areas":{},
         "passiveRewards":{
          "CroneDropUsed":{"points":0,"weaponSet":0,"stats":[["number_of_broken_faces",25205,1],["base_cold_damage_resistance_%",142,10]]},
          "ManorGargoyleUsed":{"points":0,"weaponSet":0,"stats":[["base_maximum_life",118,20]]},
          "SpiritDraught1Used":{"points":0,"weaponSet":0,"stats":[["base_spirit",SPIRIT,30]]},
          "SnakeLadyPotionUsed1":{"points":0,"weaponSet":0,"stats":[["stun_threshold_+%",3310,25]]},
          "SnakeLadyPotionUsed3":{"points":0,"weaponSet":0,"stats":[["mana_regeneration_rate_+%",125,25]]},
          "Tattoo1Used":{"points":0,"weaponSet":0,"stats":[["additional_dexterity",570,5]]},
          "MedallionHyenaActive":{"points":0,"weaponSet":0,"stats":[["charm_duration_+%",19619,30],["num_charm_slots",15678,1]]}},
         "questItems":{
          "Metadata/Items/QuestItems/Gallows/Act1/CroneDrop":{"held":"CroneDropHeld","used":"CroneDropUsed","script":"skill_book"},
          "Metadata/Items/QuestItems/Gallows/Act1/ManorGargoyleDrop":{"held":"ManorGargoyleHeld","used":"ManorGargoyleUsed","script":"skill_book"},
          "Metadata/Items/QuestItems/Gallows/Act1/SpiritDraught1":{"held":"SpiritDraught1Held","used":"SpiritDraught1Used","script":"consume_quest_item_create_item"},
          "Metadata/Items/QuestItems/Gallows/Act3/SnakeLadyPotionConsumable":{"held":"SnakeLadyPotionHeld","used":"SnakeLadyPotionUsedMaster","script":"skill_book","choice":"SnakeLadyPotionUsed1"},
          "Metadata/Items/QuestItems/Gallows/Act3/SnakeLadyPotionConsumable3":{"held":"SnakeLadyPotionHeld3","used":"SnakeLadyPotionUsedMaster","script":"skill_book","choice":"SnakeLadyPotionUsed3"},
          "Metadata/Items/QuestItems/Gallows/Act4/Tattoo1":{"held":"Tattoo1Held","used":"Tattoo1UsedMaster","script":"skill_book","choice":"Tattoo1Used"}},
         "rewardOffers":{}}
        """;

    static readonly Poe2Quests Quests = Load();

    static Poe2Quests Load()
    {
        string path = Path.Combine(Path.GetTempPath(), $"quests-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, Table.Replace("SPIRIT", InstanceSessionPoe2.BaseSpiritKey.ToString()));
            return Poe2Quests.Load(path);
        }
        finally { File.Delete(path); }
    }

    static Poe2Items.ItemType Quest(string id, uint hash) => new(id, (int)hash, id, hash, 1, 1, 1, 44600, ["Base", "Quest", "Usable", "Stack"]);

    static readonly Poe2Items.ItemType Ring = new("Metadata/Items/Rings/FourRing3", 2585, "Sapphire Ring", 0x52525252, 1, 1, 1, 36880,
        ["Base", "LocalStats", "Mods", "Sockets"]);
    static readonly Poe2Items.ItemType Charm = new("Metadata/Items/Flasks/FourCharm1", 1141, "Thawing Charm", 0x1b1b1b1b, 1, 1, 1, 60200,
        ["Base", "Mods", "Quality", "Flask"], Flask: new(Poe2Items.CharmFlaskType, 0, 0, 30, 40, 40), ClassName: "UtilityFlask");

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new[]
    {
        Quest(Head, 0x01000001), Quest(Essence, 0x01000002), Quest(Skull, 0x01000003), Quest(Stone, 0x01000004), Quest(Clarity, 0x01000005),
        Quest(Tattoo, 0x01000006), Ring, Charm,
    }.ToDictionary(t => t.Id);

    static readonly Poe2ModTable Mods = new(
    [
        new("ColdResist1", 700, "of the Seal", Poe2ModTable.Suffix, 1, 0, ["ColdResistance"], [new("base_cold_damage_resistance_%", 6, 6)], [("default", 1)]),
        new("FireResist9", 701, "of the Magma", Poe2ModTable.Suffix, 1, 0, ["FireResistance"], [new("base_fire_damage_resistance_%", 120, 120)], [("default", 1)]),
    ]);

    static SavedItem Carried(string id) => new(Main, 0, 0, Types[id].Hash, 1);
    static SavedItem Worn(ushort mod, int value) => new(RingInventory, 0, 0, Ring.Hash, 1, Rarity: (byte)ItemRarity.Magic, Mods: [new SavedMod(mod, [value])]);

    static InstanceSessionPoe2 InWorld(IEnumerable<string>? flags = null, Poe2Areas.Area? area = null, params SavedItem[] items)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6), itemTypes: Types,
            items: items, questFlags: flags, quests: Quests, area: area ?? Poe2Areas.ById("G1_2"), mods: Mods);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static List<byte[]> Use(InstanceSessionPoe2 session, string id)
    {
        uint hash = Types[id].Hash;
        var m = new byte[11];
        m[1] = 0x70;
        BinaryPrimitives.WriteUInt32BigEndian(m.AsSpan(3), Main);
        BinaryPrimitives.WriteUInt32BigEndian(m.AsSpan(7), session.MainInventory.Single(e => e.Item.TypeHash == hash).Id);
        return [.. session.Handle(m, 1)];
    }

    static int Panel(InstanceSessionPoe2 session, uint key) => session.Sheet.Stats.Where(s => s.Key == key).Sum(s => s.Value);

    // Whether a stats update (0x1d3) holds this key and value next to each other, as InstanceCombatPoe2.StatsUpdate writes them.
    static bool Sends(byte[] m, uint key, int value)
    {
        const int header = 14;
        byte[] one = InstanceCombatPoe2.StatsUpdate(1, [(key, value)]);
        return m.Length > header && m[0] == 0x01 && m[1] == 0xd3 && m.AsSpan(header).IndexOf(one.AsSpan(header + 1)) >= 0;
    }

    [Fact]
    public void The_head_of_the_winter_wolf_gives_cold_resistance_to_the_panel_and_against_hits()
    {
        var session = InWorld(items: [Carried(Head)]);
        Assert.Equal(0, session.PlayerResistance(Poe2DamageType.Cold, 0));

        var sent = Use(session, Head);

        Assert.Empty(session.MainInventory);
        Assert.Contains("CroneDropUsed", session.QuestFlags);
        Assert.Equal(10, session.PlayerResistance(Poe2DamageType.Cold, 1));
        if (!Poe2Build.Is100) return;
        // The base list and both weapon sets' lists.
        Assert.Equal(3, sent.Count(m => Sends(m, Cold, 10) && Sends(m, UncappedCold, 10)));
        Assert.Equal((0, 0), (Panel(session, Fire), Panel(session, Chaos)));
    }

    [Fact]
    public void A_saved_used_flag_gives_the_bonus_in_the_next_area_and_with_any_gear()
    {
        var plain = InWorld(["CroneDropUsed"]);
        var geared = InWorld(["CroneDropUsed"], items: [Worn(700, 6)]);

        Assert.Equal(10, plain.PlayerResistance(Poe2DamageType.Cold, 0));
        Assert.Equal(16, geared.PlayerResistance(Poe2DamageType.Cold, 0));
        if (Poe2Build.Is100) Assert.Equal((10, 16), (Panel(plain, Cold), Panel(geared, Cold)));

        uint ring = geared.Worn.Values.SelectMany(items => items).Single().Id;
        var off = geared.Handle(Convert.FromHexString("003900" + RingInventory.ToString("X8") + ring.ToString("X8") + "00000000" + "FF0000"), 1);

        Assert.Equal(10, geared.PlayerResistance(Poe2DamageType.Cold, 1));
        if (Poe2Build.Is100) Assert.Contains(off, m => Sends(m, Cold, 10) && Sends(m, UncappedCold, 10));
    }

    [Fact]
    public void The_panel_has_the_areas_penalty_and_the_cap()
    {
        if (!Poe2Build.Is100) return;
        var session = InWorld(["CroneDropUsed"], new Poe2Areas.Area("G3_1", 1, 40, []), Worn(701, 120));   // −20 there

        Assert.Equal((75, 100), (Panel(session, Fire), Panel(session, UncappedFire)));
        Assert.Equal((-10, -10), (Panel(session, Cold), Panel(session, UncappedCold)));
        Assert.Equal((0, 0), (Panel(session, Chaos), Panel(session, UncappedChaos)));   // the penalty is elemental only
        Assert.Equal((75, -10), (session.PlayerResistance(Poe2DamageType.Fire, 0), session.PlayerResistance(Poe2DamageType.Cold, 0)));
    }

    [Fact]
    public void A_resistance_that_goes_with_the_gear_is_sent_as_0()
    {
        if (!Poe2Build.Is100) return;
        var session = InWorld(items: [Worn(700, 6)]);
        Assert.Equal(6, Panel(session, Cold));

        uint ring = session.Worn.Values.SelectMany(items => items).Single().Id;
        var off = session.Handle(Convert.FromHexString("003900" + RingInventory.ToString("X8") + ring.ToString("X8") + "00000000" + "FF0000"), 1);

        Assert.Contains(off, m => Sends(m, Cold, 0) && Sends(m, UncappedCold, 0));
    }

    [Fact]
    public void A_reward_of_life_or_spirit_reaches_its_pool_at_once()
    {
        var session = InWorld(items: [Carried(Essence), Carried(Skull) with { X = 1 }]);
        int life = session.Sheet.MaximumLife;

        var sent = Use(session, Essence);

        Assert.Equal(life + 20, session.Sheet.MaximumLife);
        // The pool after the stats: with the stats alone a worn +life reached the maximum only in the next area.
        Assert.Contains(sent, m => m.AsSpan().SequenceEqual(InstanceCombatPoe2.LifeUpdate(session.PlayerId, session.PlayerLife)));

        Assert.Equal(0, session.SpiritMaximum);
        Use(session, Skull);
        Assert.Equal(30, session.SpiritMaximum);
    }

    [Fact]
    public void A_chosen_reward_gives_the_stats_of_the_item_used_and_only_once()
    {
        var session = InWorld(items: [Carried(Clarity)]);

        Use(session, Clarity);

        Assert.Contains("SnakeLadyPotionUsedMaster", session.QuestFlags);
        Assert.Contains("SnakeLadyPotionUsed3", session.QuestFlags);
        Assert.DoesNotContain("SnakeLadyPotionUsed1", session.QuestFlags);
        Assert.Equal(25, session.CombatStats(1).GetValueOrDefault("mana_regeneration_rate_+%"));
        Assert.False(session.CombatStats(1).ContainsKey("stun_threshold_+%"));

        // The choice is made: another draught stays in the inventory.
        var second = InWorld(session.QuestFlags, items: [Carried(Stone)]);
        Assert.Empty(Use(second, Stone));
        Assert.Single(second.MainInventory);
    }

    [Fact]
    public void A_tattoos_attribute_is_the_characters()
    {
        var session = InWorld(items: [Carried(Tattoo)]);
        int dexterity = session.Sheet.Dexterity;

        Use(session, Tattoo);

        Assert.Equal(dexterity + 5, session.Sheet.Dexterity);
    }

    [Fact]
    public void A_clan_relics_charm_slot_opens_a_cell_of_the_flask_bar()
    {
        Assert.False(TakesCharm([]));
        Assert.True(TakesCharm(["MedallionHyenaActive"]));

        static bool TakesCharm(string[] flags)
        {
            var session = InWorld(flags, items: [new SavedItem(Main, 0, 0, Charm.Hash, 1)]);
            uint charm = session.MainInventory.Single().Id;
            session.Handle(Convert.FromHexString("003900" + Main.ToString("X8") + charm.ToString("X8") + "00000000" + "FF0000"), 1);
            session.Handle(Convert.FromHexString("003800" + Flasks.ToString("X8") + 2.ToString("X8") + 0.ToString("X8") + "00FF0000"), 1);
            return session.Flasks.Any(e => e.Item.TypeHash == Charm.Hash);
        }
    }
}
