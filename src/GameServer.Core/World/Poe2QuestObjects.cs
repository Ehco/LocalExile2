using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The Act 1 quest objects of wave 102 (PORTING-POE2.md; the quest audit of wave 97 found them missing), served only with
/// <c>Game_POE2_QUEST_OBJECTS=1</c>: none of them has been seen live. Their components are the client's .ot chains
/// (data/poe2/quest-objects.json, scripts/re/poe2/quest_objects.py; the quest chests from data/poe2/chests.json), each
/// a list <see cref="ServerObjectPoe2"/> or <see cref="ChestObjectPoe2"/> writes in full.
/// <list type="bullet">
/// <item>The Red Vale's three rust obelisks (1_5 QuestChestBase, room lines of encounter_N.arm): a click activates the
/// next one (activate 1, quest_drop 1 then 2, unclickable 1, Transitionable 2), sets TreeOfSoulsRedValeObeliskSeen /
/// …Two / …Three and drops Runed Artifact 1–3. The real fight (a Rust King out of each obelisk) is the boss framework's.</item>
/// <item>The Tree of Souls' three rune stakes (1_4 TreeOfSoulsNailStake1–3, a tile .tmd's objects): with
/// TreeOfSoulsRunesTakenFromRenly (InteractionAction required_quest_flag) a click sets TreeOfSoulsRuneOne/Two/ThreeSpiked;
/// the third sets TreeOfSoulsMentorReleased (the Spikes item goes, its used flag).</item>
/// <item>The Grim Tangle's summon point (1_6 SummonAlly) and Una there (NPCs row 288, created under that Id with
/// Monsters/NPC/UnaGrimTangleSummon.ot's components, as the Tree's Una: her .ot names the Id in PlayTextAudio; BaseEvents
/// serialisation_start_flag UnaHoodedOneInjuredGoToGrimTangle): the click sets UnaGrimTangleSummonAllySummoned and Una
/// appears (spawned 1); her option 0 sets UnaGrimTangleOpenRoots (her "sing").</item>
/// <item>The Tree of Souls' "Summon Una" point (1_4 SummonAlly, a room line of tree_of_souls.arm; Render display_text
/// ControllerObjectDisplayTextSummonUna, Preload Metadata/NPC/Four_Act1/UnaTreeSummon, MinimapIcon hide_flag
/// UnaSummonAllySummoned) and the Una it summons (NPCs row 286, created under that Id with Monsters/NPC/UnaTreeSummon.ot's
/// components): the click sets UnaSummonAllySummoned, the point goes (activated 1) and Una steps out of its portal
/// (the point's model is player_portal/rig.ao, her spawned 0 plays portal_exit_01) at its cell, spawned 1. She holds the
/// tree's talk: "The Hooded One" (NPCTalk 151, NPCTextAudio 9759 UnaNewTreeQuestGive), "Gather the Runes" … The Hooded
/// One in the tree (NPCs row 300) has no NPCTalk row, no _10 base and no NPCAudios: only the barks HoodedOneHelpWild1–3
/// (NPCTextAudio 7704–7706, "Mortal! Please...!", "Help me...!", "Free me...!"), which no client script plays.</item>
/// <item>Leitis in Ogham Village (NPC/Four_Act1/ExecutionerFemaleNPC, villagearena_02.tmd): released 3 (idle, targetable)
/// once ExecutionerSlain is set; her option 1 (ReturnToClearfell, DirtyTransition) transitions her away.</item>
/// <item>The camp's crafting bench (CraftingBenchEzomyte) is <see cref="Poe2Benches"/>' (wave 106, Game_POE2_BENCHES=1):
/// its object, helpers, transition, window and league flag. With the quest objects on, Renly's option 24 (his tools
/// hand-in, globals.craftingbench.DirtyTransition()) still takes the tools and sets <see cref="BenchToolsUsed"/>.</item>
/// <item>The quest chests (<see cref="Chests"/>): Una's Lute Box (a named point of 1_13_1 feature_una_quest_01.arm) gives
/// the Lute and sets UnaLuteSeenLute; the Blacksmith's Chest (1_13 blacksmith.arm) gives Renly's tools (ours: no table
/// names them).</item>
/// <item>The memorial gate: no object of build 26744644 places it (1_7 GraveyardArenaDoor); the gate's blockers
/// (GraveyardArenaDoorBlocker, Positioned unblock_quest_flag_all GraveyardKeysUsed) mark it, and coming near them with
/// both key pieces sets GraveyardKeysUsed (the keys go, their used flag) and BitterGuyGraveyardGateOpened
/// (<see cref="Trigger"/>).</item>
/// </list>
/// Left out: the ritual altars (Buffs and Life components), Lachlann (a monster-shaped NPC), the altars' rituals.
/// </summary>
public static class Poe2QuestObjects
{
    public const string DefaultPath = "data/poe2/quest-objects.json";

    /// <summary>Whether the Gateway serves them (<c>Game_POE2_QUEST_OBJECTS=1</c>).</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable("Game_POE2_QUEST_OBJECTS") == "1";

    /// <summary>The camp's bench: <see cref="Poe2Benches"/> owns it (wave 106); <see cref="Merge"/> leaves its row out.</summary>
    public const string CraftingBench = Poe2Benches.SalvageBenchPath;
    public const string Obelisk = "Metadata/Terrain/Gallows/Act1/1_5/Objects/QuestChestBase";
    public const string SummonAllyGrimTangle = "Metadata/Terrain/Gallows/Act1/1_6/Objects/SummonAlly";
    public const string UnaGrimTangle = "Metadata/NPC/Four_Act1/UnaGrimTangleSummon";
    public const string SummonAllyTree = "Metadata/Terrain/Gallows/Act1/1_4/Objects/SummonAlly";
    public const string UnaTree = "Metadata/NPC/Four_Act1/UnaTreeSummon";

    /// <summary>The flag the Tree of Souls' summon point sets (its MinimapIcon hide_flag).</summary>
    public const string UnaTreeSummoned = "UnaSummonAllySummoned";
    public const string Leitis = "Metadata/NPC/Four_Act1/ExecutionerFemaleNPC";
    public const string Lutebox = "Metadata/Chests/QuestChests/Una/Lutebox";
    public const string BlacksmithChest = "Metadata/Terrain/Gallows/Act1/1_13_2/Objects/BlacksmithChest";
    public const string GateBlocker = "Metadata/Terrain/Gallows/Act1/1_7/Objects/GraveyardArenaDoorBlocker";
    public const string BenchTools = "Metadata/Items/QuestItems/Gallows/Act1/CraftingBenchTools";

    /// <summary>The league flag the bench's client part needs, kept server-side among the character's flags.</summary>
    public const string BenchToolsUsed = "CraftingBenchToolsUsed";

    public static readonly string[] Stakes =
    [
        "Metadata/Terrain/Gallows/Act1/1_4/Objects/TreeOfSoulsNailStake1",
        "Metadata/Terrain/Gallows/Act1/1_4/Objects/TreeOfSoulsNailStake2",
        "Metadata/Terrain/Gallows/Act1/1_4/Objects/TreeOfSoulsNailStake3",
    ];

    public static readonly string[] SpikedFlags = ["TreeOfSoulsRuneOneSpiked", "TreeOfSoulsRuneTwoSpiked", "TreeOfSoulsRuneThreeSpiked"];
    public static readonly string[] ObeliskFlags = ["TreeOfSoulsRedValeObeliskSeen", "TreeOfSoulsRedValeObeliskSeenTwo", "TreeOfSoulsRedValeObeliskSeenThree"];
    public static readonly string[] Runes =
    [
        "Metadata/Items/QuestItems/Gallows/Act1/RunedArtifact1",
        "Metadata/Items/QuestItems/Gallows/Act1/RunedArtifact2",
        "Metadata/Items/QuestItems/Gallows/Act1/RunedArtifact3",
    ];

    /// <summary>The quest-object types the server-objects table gets.</summary>
    public static IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> Load(string path = DefaultPath)
    {
        var types = Poe2ServerObjects.Load(path);
        // A file written before 2026-12-01 has the Grim Tangle's Una under her .ot path: she is created under her NPCs
        // Id now (the client keys her options on it), with that row's components and talk.
        if (types.TryGetValue(UnaGrimTangleOt, out var old) && !types.ContainsKey(UnaGrimTangle))
            types = new Dictionary<string, Poe2ServerObjects.ObjectType>(types, StringComparer.OrdinalIgnoreCase)
                { [UnaGrimTangle] = old with { Id = UnaGrimTangle, Ot = UnaGrimTangleOt } };
        return types;
    }

    /// <summary>The Grim Tangle's Una's .ot (NPCs row 288's Metadata), the id an older quest-objects.json has her under.</summary>
    public const string UnaGrimTangleOt = "Metadata/Monsters/NPC/UnaGrimTangleSummon";

    /// <summary>The server objects' types with the quest objects' added (the server-objects table wins on a clash). The
    /// camp's bench, which quest-objects.json also holds, is left out: <see cref="Poe2Benches"/> serves it with its
    /// helpers, its transition and its window, only with Game_POE2_BENCHES=1, so one switch decides it.</summary>
    public static IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> Merge(IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> types,
        IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> quest)
    {
        var merged = new Dictionary<string, Poe2ServerObjects.ObjectType>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in quest)
            if (!Poe2Benches.Types.Any(b => string.Equals(b.Id, k, StringComparison.OrdinalIgnoreCase))) merged[k] = v;
        foreach (var (k, v) in types) merged[k] = v;
        return merged;
    }

    /// <summary>The server's own state rules, after the .ot's (a later rule wins): what the real server's scripts set.</summary>
    public static readonly IReadOnlyDictionary<string, (string State, int Value, string Flag)[]> ServerRules =
        new Dictionary<string, (string, int, string)[]>(StringComparer.OrdinalIgnoreCase)
        {
            [Leitis] = [("released", 3, "ExecutionerSlain")],
            [UnaGrimTangle] = [("spawned", 1, "UnaGrimTangleSummonAllySummoned")],
            [SummonAllyGrimTangle] = [("activated", 1, "UnaGrimTangleSummonAllySummoned")],
            // Created with the flag, so straight in spawned 1 (idle, targetable: on_or_create_state_spawned_1). The
            // portal exit (spawned 0) would need the server's own delay before spawned 1, which no data gives.
            [UnaTree] = [("spawned", 1, UnaTreeSummoned)],
            [SummonAllyTree] = [("activated", 1, UnaTreeSummoned)],
            [Stakes[0]] = [("ready", 1, "TreeOfSoulsRunesTakenFromRenly"), ("stabbed", 1, SpikedFlags[0])],
            [Stakes[1]] = [("ready", 1, "TreeOfSoulsRunesTakenFromRenly"), ("stabbed", 1, SpikedFlags[1])],
            [Stakes[2]] = [("ready", 1, "TreeOfSoulsRunesTakenFromRenly"), ("stabbed", 1, SpikedFlags[2])],
        };

    /// <summary>The server rules of a type (none for others).</summary>
    public static IReadOnlyList<(string State, int Value, string Flag)> ServerRulesFor(string type) =>
        ServerRules.GetValueOrDefault(type) ?? [];

    /// <summary>What a click on a quest object does: with every <paramref name="Requires"/> flag and no
    /// <paramref name="Excludes"/> one, <paramref name="Sets"/> are set.</summary>
    public sealed record Use(string[] Requires, string[] Excludes, string[] Sets);

    public static readonly IReadOnlyDictionary<string, Use> Uses = new Dictionary<string, Use>(StringComparer.OrdinalIgnoreCase)
    {
        [Stakes[0]] = new(["TreeOfSoulsRunesTakenFromRenly"], [SpikedFlags[0], "TreeOfSoulsMentorReleased"], [SpikedFlags[0], "TreeOfSoulsRuneSpiked"]),
        [Stakes[1]] = new(["TreeOfSoulsRunesTakenFromRenly"], [SpikedFlags[1], "TreeOfSoulsMentorReleased"], [SpikedFlags[1], "TreeOfSoulsRuneSpiked"]),
        [Stakes[2]] = new(["TreeOfSoulsRunesTakenFromRenly"], [SpikedFlags[2], "TreeOfSoulsMentorReleased"], [SpikedFlags[2], "TreeOfSoulsRuneSpiked"]),
        [SummonAllyGrimTangle] = new(["UnaHoodedOneInjuredGoToGrimTangle"], ["UnaGrimTangleSummonAllySummoned"], ["UnaGrimTangleSummonAllySummoned"]),
        // No required flag: the point shows (visible 1) until TreeOfSoulsMentorReleased.
        [SummonAllyTree] = new([], [UnaTreeSummoned, "TreeOfSoulsMentorReleased"], [UnaTreeSummoned]),
    };

    /// <summary>The objects the server creates only once the character has a flag (an ally summoned by a click), by type:
    /// <see cref="ServerObjectPoe2.AppearFlag"/>. The Tree of Souls' Una has no serialisation_start_flag (the Grim
    /// Tangle's has one and is there from the start) and no room line: the summon point's click brings her.</summary>
    public static readonly IReadOnlyDictionary<string, string> AppearFlags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [UnaTree] = UnaTreeSummoned,
    };

    /// <summary>Whether a click on the type is a quest object's use (not a dialogue).</summary>
    public static bool IsUseObject(string type) =>
        Uses.ContainsKey(type) || string.Equals(type, Obelisk, StringComparison.OrdinalIgnoreCase);

    /// <summary>The flags that follow once a use's flags are set: the third stake releases the Hooded One.</summary>
    public static IReadOnlyList<string> AfterUse(IReadOnlySet<string> flags) =>
        SpikedFlags.All(flags.Contains) && !flags.Contains("TreeOfSoulsMentorReleased") ? ["TreeOfSoulsMentorReleased"] : [];

    /// <summary>How many obelisks the character has activated.</summary>
    public static int ObelisksDone(IReadOnlySet<string> flags) => ObeliskFlags.Count(flags.Contains);

    /// <summary>The k-th obelisk activated (0-based): activate 1, quest_drop 1 (the first) or 2, unclickable 1,
    /// transitioned (QuestChestBase.ot's on_transition opens it).</summary>
    public static ServerObjectPoe2 ObeliskUsed(ServerObjectPoe2 o, int k) =>
        o.WithState("activate", 1).WithState("quest_drop", k == 0 ? 1 : 2).WithState("unclickable", 1) with { TransitionState = 2 };

    /// <summary>The area's objects as created for the character: the first <see cref="ObelisksDone"/> obelisks used.</summary>
    public static ServerObjectPoe2[] Prepare(ServerObjectPoe2[] objects, IReadOnlySet<string> flags)
    {
        int done = ObelisksDone(flags), k = 0;
        for (int i = 0; i < objects.Length && k < done; i++)
            if (string.Equals(objects[i].TypePath, Obelisk, StringComparison.OrdinalIgnoreCase)) objects[i] = ObeliskUsed(objects[i], k++);
        return objects;
    }

    /// <summary>Where Una stands in the Grim Tangle (no level line places her; the summon point's cell, a few cells
    /// off), or null: no summon point, or the character lacks her serialisation_start_flag.</summary>
    public static Poe2Areas.PlacedObject? UnaSummon(IReadOnlyList<Poe2Areas.PlacedObject> objects, IReadOnlySet<string> flags)
    {
        if (!flags.Contains("UnaHoodedOneInjuredGoToGrimTangle")) return null;
        var point = objects.FirstOrDefault(o => string.Equals(o.Type, SummonAllyGrimTangle, StringComparison.OrdinalIgnoreCase));
        return point is null ? null : new Poe2Areas.PlacedObject(UnaGrimTangle, null, null, point.X + 4, point.Y + 4, point.Rotation);
    }

    /// <summary>The Tree of Souls' Una at its summon point's cell and angle (she steps out of the point's portal), or null
    /// without the point. Always placed: she is created only with <see cref="UnaTreeSummoned"/> (<see cref="AppearFlags"/>).</summary>
    public static Poe2Areas.PlacedObject? UnaTreeSummon(IReadOnlyList<Poe2Areas.PlacedObject> objects)
    {
        var point = objects.FirstOrDefault(o => string.Equals(o.Type, SummonAllyTree, StringComparison.OrdinalIgnoreCase));
        return point is null ? null : new Poe2Areas.PlacedObject(UnaTree, null, null, point.X, point.Y, point.Rotation);
    }

    /// <summary>A quest chest: its item, the flags opening it sets, the flags that mean it was opened already, and
    /// whether it gives nothing else (QuestChest.ot drop_slots 0).</summary>
    public sealed record QuestChest(string Drop, string[] Flags, string[] DoneFlags, bool NoLoot);

    public static readonly IReadOnlyDictionary<string, QuestChest> Chests = new Dictionary<string, QuestChest>(StringComparer.OrdinalIgnoreCase)
    {
        [Lutebox] = new("Metadata/Items/QuestItems/Gallows/Act1/Lute", ["UnaLuteSeenLute"],
            ["UnaLuteSeenLute", "UnaLuteQuestHaveLute", "UnaLuteQuestDeliveredLute"], true),
        [BlacksmithChest] = new(BenchTools, [], ["CraftingBenchToolsHeld", BenchToolsUsed], false),
    };

    /// <summary>A quest chest of its chests.json type at a named point, opened when the character is past it.</summary>
    public static ChestObjectPoe2 ChestOf(Poe2Chests.ChestType type, int x, int y, float rotation, IReadOnlySet<string> flags, Random random)
    {
        var q = Chests[type.Id];
        var chest = Poe2Chests.Of(type, x, y, rotation, null, Poe2Chests.RarityOf(type, random)) with
        {
            QuestDrop = q.Drop, QuestFlags = q.Flags, NoLoot = q.NoLoot,
        };
        return q.DoneFlags.Any(flags.Contains) ? chest.Open() : chest;
    }

    /// <summary>A place that sets flags once the player comes within <paramref name="Radius"/> cells holding every
    /// <paramref name="Requires"/> flag and no <paramref name="Excludes"/> one, and drops <paramref name="Drop"/> there
    /// (an item type, unless the character has had it).</summary>
    public sealed record Trigger(int X, int Y, int Radius, string[] Requires, string[] Excludes, string[] Sets, string? Drop = null);

    /// <summary>The memorial gate's trigger at each of its blockers.</summary>
    public static IEnumerable<Trigger> GateTriggers(IReadOnlyList<Poe2Areas.PlacedObject> objects) =>
        objects.Where(o => string.Equals(o.Type, GateBlocker, StringComparison.OrdinalIgnoreCase))
            .Select(o => new Trigger(o.X, o.Y, GateRadius, ["GraveyardKey1Held", "GraveyardKey2Held"], ["GraveyardKeysUsed"],
                ["GraveyardKeysUsed", "BitterGuyGraveyardGateOpened"]));

    public const int GateRadius = 20, BossSkipRadius = 25;

    /// <summary>Without the boss framework (<c>Game_POE2_QUEST_KILLS=1</c>): reaching an Act 1 boss's spot sets its seen and
    /// kill flags and drops its quest item, the fight skipped.</summary>
    public static Trigger? BossSkip(int x, int y, IReadOnlyList<string> killFlags, string? drop) =>
        killFlags.Count == 0 ? null
        : new Trigger(x, y, BossSkipRadius, [], [killFlags[0]], [.. Poe2QuestTriggers.SeenFor(killFlags), .. killFlags], drop);
}

/// <summary>
/// The client's screen table (build 26744644, 84 24-byte entries from <c>0x142f6a750</c>, CharacterPassiveTreeScreen's at
/// <c>0x142f6a900</c>: a UTF-16 name, its length and the S→C 0x98 kind; wave 102, the whole table since 2026-12-01): what an
/// NPCTalk script's <c>SendOpenScreen( Name, n )</c> opens (Alva's HideoutSelectionWindow 0x1e, Doryani's AtlasPassiveTreeScreen 0x0d).
/// </summary>
public static class Poe2Screens
{
    public static readonly IReadOnlyDictionary<string, byte> Kinds = new Dictionary<string, byte>(StringComparer.Ordinal)
    {
        ["AdvanceCraftingBenchWindow"] = 0x2c, ["ArchonOfCorruption"] = 0x53,
        ["AscendancyClassSelectorWindow"] = 0x08, ["AsyncTradeStashWindow"] = 0x49, ["AtlasPassiveTreeScreen"] = 0x0d,
        ["AtlasScreen"] = 0x0f, ["BattlePassWindow"] = 0x36, ["BestiaryAltar"] = 0x13,
        ["BestiaryEncounterScreen"] = 0x12, ["BestiaryScreen"] = 0x11, ["BetrayalChoiceWindow"] = 0x1c,
        ["BetrayalSafehouseBYOCraftingWindow"] = 0x1f, ["BetrayalSafehouseCraftingSpreeWindow"] = 0x20,
        ["BetrayalSafehouseStealItemWindow"] = 0x21, ["BetrayalTraitorsWindow"] = 0x1b, ["BrequelExchange"] = 0x4e,
        ["BrequelSkillTree"] = 0x4d, ["CadiroOfferScreen"] = 0x06, ["CharacterPassiveTreeScreen"] = 0x41,
        ["CheckpointScreen"] = 0x2a, ["CorruptionRewardWindow"] = 0x43, ["CosmeticsEquipScreen"] = 0x3d,
        ["CurrencyExchangeWindow"] = 0x44, ["DarkshrineScreen"] = 0x0c, ["DelveMapScreen"] = 0x18,
        ["DelveUpgradeScreen"] = 0x19, ["DexCraftingBench"] = 0x27, ["DexIntCraftingBench"] = 0x28,
        ["DivinationWindow"] = 0x0a, ["EventsScreen"] = 0x09, ["Expedition2RemnantWindow"] = 0x4c,
        ["ExpeditionMapWindow"] = 0x34, ["ExpeditionStorageWindow"] = 0x35, ["GraphicalItemExchange"] = 0x52,
        ["GuildScreen"] = 0x03, ["GuildStashScreen"] = 0x02, ["HarvestCraftingBench"] = 0x32,
        ["HeistBlueprint"] = 0x2e, ["HeistMission"] = 0x2d, ["HeistNPCInventory"] = 0x2f,
        ["HeistStorageWindow"] = 0x30, ["HideoutItemDisplayCaseWindow"] = 0x3f, ["HideoutMapDeviceScreen"] = 0x23,
        ["HideoutSelectionWindow"] = 0x1e, ["Incursion2DoctorBenchWindow"] = 0x4b,
        ["IncursionCorruptionWindow"] = 0x16, ["IncursionGemWindow"] = 0x17, ["IncursionSacrificeWindow"] = 0x15,
        ["IncursionTempleBlueprintWindow"] = 0x14, ["InstillingWindow"] = 0x22, ["IntCraftingBench"] = 0x29,
        ["InventoryScreen"] = 0x0e, ["KiracMissionUI"] = 0x1a, ["LoreweaveExchange"] = 0x4f,
        ["MapDeviceScreen"] = 0x05, ["MemoryLinesMapDeviceScreen"] = 0x39, ["PVPScreen"] = 0x0b,
        ["PantheonScreen"] = 0x10, ["PublicPartiesScreen"] = 0x04, ["RecipeBenchWindow"] = 0x45,
        ["RecombinatorWindow"] = 0x48, ["RelicAtlar"] = 0x3a, ["RelicCraftingAtlar"] = 0x3e, ["RelicStorage"] = 0x3c,
        ["RitualRewardsDisplay"] = 0x31, ["SalvageWindow"] = 0x47, ["SanctumMapWindow"] = 0x3b,
        ["SentinelSkillsUI"] = 0x37, ["SentinelStorageUI"] = 0x38, ["ShopWishlistScreen"] = 0x4a,
        ["SkillGemCrafting"] = 0x40, ["SkillGemPanel"] = 0x46, ["StashScreen"] = 0x01, ["StrCraftingBench"] = 0x24,
        ["StrDexCraftingBench"] = 0x25, ["StrIntCraftingBench"] = 0x26, ["TalismanWindow"] = 0x07,
        ["UltimatumKeyWindow"] = 0x42, ["UltimatumRewardWindow"] = 0x33, ["UnifiedCraftingBench"] = 0x2b,
        ["UnveilingWindow"] = 0x1d, ["VerisiumCraftingWindow"] = 0x51, ["VerisiumSmithingWindow"] = 0x50,
        ["WaypointScreen"] = 0x00,
    };

    /// <summary>The 0x98 kind and first u32 of a script's <c>SendOpenScreen( CharacterPassiveTreeScreen, 1 )</c> (the
    /// Hooded One's RespecPassivePoints: the tree in refund mode), or null.</summary>
    public static (byte Kind, uint Argument)? Parse(string? script)
    {
        var m = System.Text.RegularExpressions.Regex.Match(script ?? "", @"SendOpenScreen\(\s*(\w+)\s*(?:,\s*(\d+)\s*)?\)");
        if (!m.Success || !Kinds.TryGetValue(m.Groups[1].Value, out byte kind)) return null;
        return (kind, m.Groups[2].Success ? uint.Parse(m.Groups[2].Value) : 0);
    }
}
