using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// The PoE2 quest tables the server needs (PORTING-POE2.md, wave 27), from data/poe2/quests.json
/// (scripts/re/poe2/quests.py): the QuestFlags rows (the client's flag set holds row indices; the server keeps the Ids),
/// the World panel's waypoint areas in the client's bit order (S→C 0x5a), and the flags an area sets when the character
/// enters it (WorldAreas FlagOnEntered: Visited-G1_2 ...), the passive skill points quest flags grant
/// (QuestStaticRewards), the quest items' flags (QuestItems) and the quest rewards' items (QuestRewardOffers; wave 50).
/// </summary>
public sealed class Poe2Quests
{
    public sealed record Stage(int Row, int Order, string[] Present, string[] Missing, string Text, string Message);
    public sealed record Definition(int Row, int Act, string Name, int QuestId, Stage[] States);
    public IReadOnlyDictionary<string, Definition> Definitions { get; private init; } = new Dictionary<string, Definition>();

    // The tracker chooses the lowest matching order. Observing a stage never grants a flag.
    public Stage? CurrentStage(string id, IReadOnlySet<string> flags) =>
        Definitions.TryGetValue(id, out var quest)
            ? quest.States.Where(s => s.Present.All(flags.Contains) && !s.Missing.Any(flags.Contains)).MinBy(s => s.Order)
            : null;

    /// <summary>An area of the waypoint bitset: a WorldAreas row with HasWaypoint of kind 1 (town), 2 (area) or 31.</summary>
    public sealed record WaypointArea(string Id, ushort Hash, int Act, bool Town);

    /// <summary>What a quest flag grants the passive tree (QuestStaticRewards column _1, the row's +0x10: passive skill
    /// points; column _7, +0x5c: weapon set passive skill points). The twelve skill books give 2 and 2 (PoE2's 24 quest
    /// points), G5_6_7_FishCaught 1 and 0. <paramref name="Stats"/>: the row's permanent stats (RewardStats /
    /// RewardStatsValues: base_spirit 30 for a Spirit Draught, base_maximum_life 20 ...) as (Stats Id, client key, value),
    /// like a passive node's. On 1.0 they come from the hidden passives QuestFlagRewardPassive... (quests.py).</summary>
    public sealed record PassiveReward(int Points, int WeaponSetPoints, IReadOnlyList<(string Id, uint Key, int Value)>? Stats = null);

    /// <summary>A quest item (QuestItems; wave 50): the flag the character has while carrying it (TriggeredQuestFlag:
    /// UnaSkillBookHeld) and the flag using it sets (UnaSkillBookUsed, whose QuestStaticRewards row grants the points),
    /// or null for an item that is not used (a key, the lute); <paramref name="Script"/> the row's Script
    /// ("skill_book", "consume_quest_item_create_item" ...). <paramref name="Choice"/>: the item's own flag where several
    /// share one "used" flag (QuestFlagUsed: SnakeLadyPotionUsed2 beside SnakeLadyPotionUsedMaster), set with it: the
    /// chosen reward's stats hang on it.</summary>
    public sealed record QuestItem(string Held, string? Used, string Script = "", string? Choice = null);

    /// <summary>A quest reward (QuestRewardOffers and its QuestRewards rows; wave 50): the flag taking it sets (null when
    /// the offer has none: UnaLute), the items it offers (BaseItemTypes Id, level, stack; in RewardOrder) and its gold
    /// (QuestRewardOffers column _14: MudBurrower 100; wave 97). <paramref name="Row"/>: its QuestRewardOffers row, the order of
    /// quests.json's rewardOffers (quests.py writes every row in order; S→C 0xa8 names it, wave 102), -1 when unknown.
    /// <paramref name="Direct"/>: QuestRewardOffers column _6 (the row's +0x3d), quests.json's "direct". On all 139 rows of
    /// build 26744644 it is set exactly when every reward is a quest item and the offer has no QuestFlag (UnaLute's
    /// Book of Specialisation, TreeOfSouls' Spikes, FindTheSuicideNote ...): a single item is handed over. Every other
    /// offer is taken in the reward window (S→C 0xa8), one item or several: live 2026-12-01 the official client showed the
    /// window for Renly's TheMiller (a single Uncut Skill Gem, _6 false). The client's window code (0x140ddbce0,
    /// 0x140669be0) reads the row's +0x2c, +0x3c, +0x3e and +0x52 but not +0x3d: the choice is the server's.</summary>
    public sealed record RewardOffer(string Id, string? Taken, IReadOnlyList<(string Item, int Level, int Stack)> Rewards, int Gold = 0, int Row = -1,
        bool Direct = false);

    public const string DefaultPath = "data/poe2/quests.json";

    readonly Dictionary<string, int> _flagRows = new(StringComparer.Ordinal);
    readonly Dictionary<ushort, int> _bitOfHash = [];
    readonly Dictionary<string, int> _bitOfId = new(StringComparer.Ordinal);
    readonly IReadOnlyDictionary<string, string[]> _entered, _granted;
    readonly IReadOnlyDictionary<string, PassiveReward> _rewards;
    readonly IReadOnlyDictionary<string, QuestItem> _questItems;
    readonly IReadOnlyDictionary<string, RewardOffer> _offers;
    readonly IReadOnlyDictionary<int, string> _metFlags;

    /// <param name="entered">Per area, the flags entering it sets (WorldAreas FlagOnEntered).</param>
    /// <param name="granted">Per area, the flags the game expects a character there to have (its RequiredFlags, and a
    /// town's the visit flags of the act's first area): Auth drops characters straight into the camp, so entering grants
    /// them too. Without them the World panel hides the camp's pin and the map (MapPins G1_town needs Visited-G1_1).</param>
    public Poe2Quests(IReadOnlyList<string> flags, IReadOnlyList<WaypointArea> waypoints,
        IReadOnlyDictionary<string, string[]>? entered = null, IReadOnlyDictionary<string, string[]>? granted = null,
        IReadOnlyDictionary<string, PassiveReward>? passiveRewards = null,
        IReadOnlyDictionary<string, QuestItem>? questItems = null, IEnumerable<RewardOffer>? offers = null,
        IReadOnlyDictionary<int, string>? metFlags = null)
    {
        _metFlags = metFlags ?? new Dictionary<int, string>();
        _questItems = questItems ?? new Dictionary<string, QuestItem>();
        _offers = (offers ?? []).GroupBy(o => o.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        for (int i = 0; i < flags.Count; i++) _flagRows.TryAdd(flags[i], i);
        Waypoints = waypoints;
        for (int i = 0; i < waypoints.Count; i++)
        {
            _bitOfHash.TryAdd(waypoints[i].Hash, i);
            _bitOfId.TryAdd(waypoints[i].Id, i);
        }
        _entered = entered ?? new Dictionary<string, string[]>();
        _granted = granted ?? new Dictionary<string, string[]>();
        _rewards = passiveRewards ?? new Dictionary<string, PassiveReward>();
    }

    /// <summary>No tables: flags are kept but not sent, no waypoint is known.</summary>
    public static readonly Poe2Quests Empty = new([], []);

    /// <summary>The tables of <paramref name="path"/>, or <see cref="Empty"/> without the file.</summary>
    public static Poe2Quests Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        var flags = root.TryGetProperty("flags", out var f) ? f.EnumerateArray().Select(e => e.GetString() ?? "").ToList() : [];
        var waypoints = root.TryGetProperty("waypoints", out var w)
            ? w.EnumerateArray().Select(e => new WaypointArea(e.GetProperty("id").GetString() ?? "", (ushort)e.GetProperty("hash").GetUInt32(),
                e.TryGetProperty("act", out var act) ? act.GetInt32() : 0, e.TryGetProperty("town", out var town) && town.GetBoolean())).ToList()
            : [];
        var entered = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var granted = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (root.TryGetProperty("areas", out var areas))
            foreach (var area in areas.EnumerateObject())
            {
                if (area.Value.TryGetProperty("entered", out var list))
                    entered[area.Name] = [.. list.EnumerateArray().Select(e => e.GetString() ?? "")];
                if (area.Value.TryGetProperty("granted", out var given))
                    granted[area.Name] = [.. given.EnumerateArray().Select(e => e.GetString() ?? "")];
            }
        var rewards = new Dictionary<string, PassiveReward>(StringComparer.Ordinal);
        if (root.TryGetProperty("passiveRewards", out var passive))
            foreach (var reward in passive.EnumerateObject())
                rewards[reward.Name] = new(reward.Value.TryGetProperty("points", out var p) ? p.GetInt32() : 0,
                    reward.Value.TryGetProperty("weaponSet", out var ws) ? ws.GetInt32() : 0,
                    reward.Value.TryGetProperty("stats", out var st)
                        ? [.. st.EnumerateArray().Select(x => (x[0].GetString() ?? "", x[1].GetUInt32(), x[2].GetInt32()))] : null);
        var questItems = new Dictionary<string, QuestItem>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("questItems", out var items))
            foreach (var item in items.EnumerateObject())
                questItems[item.Name] = new(item.Value.GetProperty("held").GetString() ?? "",
                    item.Value.TryGetProperty("used", out var used) && used.ValueKind == JsonValueKind.String ? used.GetString() : null,
                    item.Value.TryGetProperty("script", out var script) ? script.GetString() ?? "" : "",
                    item.Value.TryGetProperty("choice", out var choice) ? choice.GetString() : null);
        var offers = new List<RewardOffer>();
        if (root.TryGetProperty("rewardOffers", out var offered))
            foreach (var offer in offered.EnumerateObject())
                offers.Add(new(offer.Name,
                    offer.Value.TryGetProperty("taken", out var taken) && taken.ValueKind == JsonValueKind.String ? taken.GetString() : null,
                    offer.Value.TryGetProperty("rewards", out var list)
                        ? [.. list.EnumerateArray().Select(r => (r.GetProperty("item").GetString() ?? "",
                            r.TryGetProperty("level", out var l) ? l.GetInt32() : 1, r.TryGetProperty("stack", out var s) ? s.GetInt32() : 1))]
                        : [],
                    offer.Value.TryGetProperty("gold", out var gold) ? gold.GetInt32() : 0, offers.Count,
                    offer.Value.TryGetProperty("direct", out var direct) && direct.ValueKind == JsonValueKind.True));
        var met = new Dictionary<int, string>();
        if (root.TryGetProperty("npcMetFlags", out var metFlags))
            foreach (var npc in metFlags.EnumerateObject())
                if (int.TryParse(npc.Name, out int row) && npc.Value.GetString() is { Length: > 0 } flag) met[row] = flag;
        var definitions = root.TryGetProperty("definitions", out var journal)
            ? journal.Deserialize<Dictionary<string, Definition>>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            : null;
        return new(flags, waypoints, entered, granted, rewards, questItems, offers, met)
        {
            Definitions = definitions ?? new Dictionary<string, Definition>()
        };
    }

    /// <summary>The quest item of this BaseItemTypes Id (QuestItems), or null for any other item.</summary>
    public QuestItem? QuestItemOf(string itemTypeId) => _questItems.GetValueOrDefault(itemTypeId);

    /// <summary>The flag a dialogue with the NPC of this NPCs row sets (its QuestFlags column: Met-Renly), or null.</summary>
    public string? NpcMetFlag(int? npcRow) => npcRow is int row ? _metFlags.GetValueOrDefault(row) : null;

    /// <summary>The quest items (BaseItemTypes Ids) whose "used" flag is this flag: Una's lute for
    /// UnaLuteQuestDeliveredLute, the three Runed Artifacts for TreeOfSoulsRedValeRunesForged.</summary>
    public IEnumerable<string> QuestItemsUsedBy(string flag) =>
        _questItems.Where(q => q.Value.Used == flag).Select(q => q.Key);

    /// <summary>The quest reward with this QuestRewardOffers Id, or null.</summary>
    public RewardOffer? Offer(string? id) => id is not null ? _offers.GetValueOrDefault(id) : null;

    /// <summary>How many QuestFlags rows the table has (0 without it: nothing to send the client).</summary>
    public int FlagCount => _flagRows.Count;

    /// <summary>The QuestFlags row of a flag Id, or null for an Id the table does not have.</summary>
    public int? FlagRow(string id) => _flagRows.TryGetValue(id, out int row) ? row : null;

    /// <summary>The rows of the Ids the table has, for the client's flag set.</summary>
    public IEnumerable<int> FlagRows(IEnumerable<string> ids) => ids.Select(FlagRow).Where(r => r is not null).Select(r => r!.Value);

    /// <summary>The waypoint areas in bit order (bit i of the 0x5a bitset is the i-th).</summary>
    public IReadOnlyList<WaypointArea> Waypoints { get; }

    /// <summary>The bitset bit of the area with this HASH16, or null when it has no waypoint.</summary>
    public int? WaypointBit(ushort hash) => _bitOfHash.TryGetValue(hash, out int bit) ? bit : null;

    /// <summary>The bitset bit of the area with this WorldAreas Id, or null when it has no waypoint.</summary>
    public int? WaypointBit(string id) => _bitOfId.TryGetValue(id, out int bit) ? bit : null;

    /// <summary>The waypoint area with this HASH16, or null.</summary>
    public WaypointArea? WaypointOf(ushort hash) => WaypointBit(hash) is int bit ? Waypoints[bit] : null;

    /// <summary>The flags entering the area sets (WorldAreas FlagOnEntered); none for an unknown area.</summary>
    public IReadOnlyList<string> EnteredFlags(string areaId) => _entered.GetValueOrDefault(areaId) ?? [];

    /// <summary>The flags a character in the area is expected to have (see the constructor); none for an unknown area.</summary>
    public IReadOnlyList<string> GrantedFlags(string areaId) => _granted.GetValueOrDefault(areaId) ?? [];

    /// <summary>The quest flags that grant passive points, with what each grants.</summary>
    public IReadOnlyDictionary<string, PassiveReward> PassiveRewards => _rewards;

    /// <summary>The passive skill points and weapon set passive skill points these flags grant together (S→C 0x3a
    /// +0xa8 and +0xac); flags without a reward count nothing.</summary>
    public PassiveReward PassivePoints(IEnumerable<string> flags)
    {
        int points = 0, weaponSet = 0;
        foreach (string flag in flags)
            if (_rewards.TryGetValue(flag, out var reward)) (points, weaponSet) = (points + reward.Points, weaponSet + reward.WeaponSetPoints);
        return new(points, weaponSet);
    }

    /// <summary>The permanent stats these flags grant (QuestStaticRewards RewardStats), for the character's sheet.</summary>
    public IEnumerable<(string Id, uint Key, int Value)> RewardStats(IEnumerable<string> flags)
    {
        foreach (string flag in flags)
            if (_rewards.TryGetValue(flag, out var reward) && reward.Stats is { } stats)
                foreach (var stat in stats) yield return stat;
    }
}