using System.Text.Json;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The camp's crafting stations (PORTING-POE2.md, wave 106; nothing here seen live, all of it behind
/// <c>Game_POE2_BENCHES=1</c>). Clearfell Encampment (G1_town) places, among its typed room lines:
/// <list type="bullet">
/// <item><see cref="SalvageBenchPath"/> (display text "CraftingBench", the Salvage Bench: Renly's forge once the
/// smithing tools are back, Finding the Forge). Its InteractionAction and client Targetable want the league quest flag
/// <see cref="ToolsUsed"/>; its Transitionable follows the same flag (the tools drawn on it);</item>
/// <item>8 <see cref="DisableRenderingPath"/> and 8 <see cref="EnableRenderingPath"/> helpers: shared state "swap" set
/// to 1 by the per-player league flag <see cref="ToolsUsed"/> (the forge's doodads swap when the tools are back);</item>
/// <item>CraftingBenchVaalHammerAct1Act2 (display text "CraftingBenchThreeToOne", the Reforging Bench), behind the
/// league flag CraftingBenchVaalHammerUsed (Act 3's Vaal hammer). Not served: the flag cannot be earned in Act 1, and the
/// Reforging Bench's confirm message is not decoded (<see cref="InstanceBenchesPoe2"/>).</item>
/// </list>
/// The components are the .ot chains' (scripts/re/ot_components.py: the server sections, Positioned first), the same
/// reader <c>server_objects.py</c> uses; every one is written by <see cref="ServerObjectPoe2"/>.
/// </summary>
public static class Poe2Benches
{
    /// <summary>Whether the benches are served and used (env <c>Game_POE2_BENCHES=1</c>; off by default).</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable("Game_POE2_BENCHES") == "1";

    const string Objects = "Metadata/Terrain/Gallows/Act1/1_town_ExileEncampment/Objects/";

    /// <summary>The Salvage Bench of the camp (CraftingBenchEzomyte.ot).</summary>
    public const string SalvageBenchPath = Objects + "CraftingBenchEzomyte";

    public const string DisableRenderingPath = Objects + "CraftingBench_DisableRendering";
    public const string EnableRenderingPath = Objects + "CraftingBench_EnableRendering";

    /// <summary>The league quest flag the tools' delivery sets (the bench's required_league_quest_flag). It is no
    /// QuestFlags row: the server keeps it with the character's quest flags (saved by Id; Poe2Quests.FlagRows leaves it
    /// out of the client's quest flag set) and sends it in the Player's league quest flag set (<see cref="LeagueBits"/>).</summary>
    public const string ToolsUsed = "CraftingBenchToolsUsed";

    /// <summary>The Reforging Bench's league quest flag (Act 3); kept for <see cref="LeagueBits"/>.</summary>
    public const string VaalHammerUsed = "CraftingBenchVaalHammerUsed";

    /// <summary>
    /// The client's built-in league quest flags (build 26744644: 2146 sorted {UTF-16 name, length, u32 id} entries at
    /// 0x142f5dad0, name → id lookup 0x1425ac260, an unknown name gives 0x12e7). Ids start at 1; the ids PoE1 shares
    /// (UnlockedHideouts 3, HaveHideout 200, UnlockedMapDevice 350) are the same, so the set is taken to hold bit id − 1
    /// as PoE1's (Agents/docs/protocol/21-hideouts.md §1). Not seen live on PoE2.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int> LeagueFlagIds = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [ToolsUsed] = 0xfba,
        [VaalHammerUsed] = 0xfef,
    };

    /// <summary>The bits of the Player's league quest flag set for the character's flags (id − 1 each).</summary>
    public static IReadOnlyCollection<int> LeagueBits(IEnumerable<string>? flags) =>
        [.. (flags ?? []).Select(f => LeagueFlagIds.GetValueOrDefault(f)).Where(id => id > 0).Select(id => id - 1).Distinct().Order()];

    /// <summary>The bench types, as server-objects.json rows would hold them.</summary>
    public static IReadOnlyList<Poe2ServerObjects.ObjectType> Types { get; } =
    [
        new(SalvageBenchPath, ["Positioned", "BaseEvents", "Animated", "InteractionAction", "StateMachine", "Transitionable", "MinimapIcon"],
            "Metadata/Terrain/Doodads/General/CraftingBenches/CraftingBench_Ezomyte01.ao", SharedStates: []),
        Helper(DisableRenderingPath),
        Helper(EnableRenderingPath),
    ];

    static Poe2ServerObjects.ObjectType Helper(string id) =>
        new(id, ["Positioned", "BaseEvents", "Animated", "StateMachine"], null,
            SharedStates: [[Json("swap"), Json(0)]], QuestFlagStates: [[Json("swap"), Json(1), Json(ToolsUsed)]]);

    static JsonElement Json<T>(T value) => JsonSerializer.SerializeToElement(value);

    /// <summary>The Transitionable flag of a bench type (created transitioned with it), or null.</summary>
    public static string? TransitionFlag(string typeId) =>
        string.Equals(typeId, SalvageBenchPath, StringComparison.OrdinalIgnoreCase) ? ToolsUsed : null;

    /// <summary>The placed objects with the benches' transition flag set (Poe2QuestTriggers.TransitionFlags holds the
    /// NPCs'), so the session creates the Salvage Bench transitioned once the tools are back.</summary>
    public static IReadOnlyList<ServerObjectPoe2> WithTransitions(IReadOnlyList<ServerObjectPoe2> placed) =>
        [.. placed.Select(o => TransitionFlag(o.TypePath) is { } flag ? o with { TransitionFlag = flag } : o)];

    /// <summary>The object types with the bench types added (a type the file already has is kept).</summary>
    public static IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> With(IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> types)
    {
        var all = new Dictionary<string, Poe2ServerObjects.ObjectType>(types, StringComparer.OrdinalIgnoreCase);
        foreach (var t in Types) all.TryAdd(t.Id, t);
        return all;
    }

    // ---- The Salvage Bench's rule -------------------------------------------------------------------------------------

    /// <summary>The Artificer's Shard (CurrencyItems: 10 to a stack, 10 make an Artificer's Orb).</summary>
    public const string ArtificersShard = "Metadata/Items/Currency/CurrencyAddEquipmentSocketShard";

    /// <summary>Quality per quality currency salvaged.</summary>
    public const int QualityPerCurrency = 5;

    /// <summary>
    /// What salvaging an item gives (poe2wiki "Salvage Bench"; the client's own check 0x141f36ca0 refuses an item outside
    /// the main inventory, of a class that cannot be salvaged, or with neither quality nor a socket): one quality currency
    /// of the item's kind per 5 % quality, and a chance of one more for the quality between steps (remainder / 5); one
    /// Artificer's Shard per augment socket (what sits in the sockets is lost). Martial weapons give Blacksmith's
    /// Whetstones, wands, staves and sceptres Arcanist's Etchers, armour Armourer's Scraps, flasks and charms
    /// Glassblower's Baubles. Gems are not salvaged. Empty when the item gives nothing (it is then not salvaged).
    /// </summary>
    public static IReadOnlyList<(string Currency, int Count)> Salvage(Item item, Poe2Items.ItemType type, Random rng)
    {
        if (item.Components.Contains("SkillGem")) return [];
        var given = new List<(string, int)>();
        if (item.Quality > 0 && QualityCurrency(item, type) is { } currency)
        {
            int count = item.Quality / QualityPerCurrency;
            if (item.Quality % QualityPerCurrency is int rest && rest > 0 && rng.Next(QualityPerCurrency) < rest) count++;
            if (count > 0) given.Add((currency, count));
        }
        if (item.Sockets.Count > 0) given.Add((ArtificersShard, item.Sockets.Count));
        return given;
    }

    /// <summary>The quality currency of an item's kind (as Poe2Crafting's quality orbs pick their targets), or null.</summary>
    public static string? QualityCurrency(Item item, Poe2Items.ItemType type) =>
        type.Tags is { } tags && (tags.Contains("wand") || tags.Contains("staff") || tags.Contains("sceptre")) ? Poe2Crafting.ArcanistsEtcher
        : item.Components.Contains("Weapon") ? Poe2Crafting.BlacksmithsWhetstone
        : item.Components.Contains("Armour") ? Poe2Crafting.ArmourersScrap
        : item.Components.Contains("Flask") || item.Components.Contains("Charm") ? Poe2Crafting.GlassblowersBauble
        : null;
}
