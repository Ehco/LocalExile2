using System.Diagnostics.CodeAnalysis;
using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The character's passive skill tree (PORTING-POE2.md, wave 28): its allocated nodes, kept per character by
/// the Gateway, sent with 0x3a on entering and after every change, allocated and refunded from the tree screen; their
/// stats go into the player's (<see cref="Poe2CharacterStats"/>). A refund costs gold (0x2db), kept for the session.
/// Wave 101 adds, behind <see cref="SetUpPassiveRules"/>'s switches: the weapon set nodes, the client's point rules and
/// the tree's connections (<see cref="Poe2PassiveTree"/>), the ascendancy (its choice, its points and nodes), and the
/// passives' increased damage in the player's hits.</summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Passive points a level gives, from level 2 on (the client's points from the level are (level âˆ’ 1) Ã— this).</summary>
    public const int PointsPerLevel = 1;

    // node â†’ the chosen attribute node (0 for none).
    private readonly SortedDictionary<ushort, ushort> _passives = [];
    // Wave 101: node â†’ its weapon set byte (1 or 2) for the nodes on a weapon set; the others are the main tree's.
    private readonly Dictionary<ushort, byte> _passiveSets = [];
    private byte _ascendancyClass;
    private Poe2Passives _passiveNodes = Poe2Passives.Empty;
    private Poe2PassiveTree _passiveTree = Poe2PassiveTree.Empty;
    private bool _passiveRules, _ascendancyOn, _passiveDamage;
    private Action<IReadOnlyCollection<int>>? _onPassives;
    private ushort _questPassivePoints;
    private uint _gold;
    // The passive stat keys last sent, so a stat that goes away (a refund, a weapon swap) is sent as 0.
    private readonly HashSet<uint> _sentPassiveKeys = [];

    /// <summary>Lines about the passive messages the server only reads (the Atlas and Genesis trees' requests, an
    /// ascendancy choice refused), for the Gateway's log.</summary>
    public Action<string>? PassiveLog { get; set; }

    /// <summary>The allocations as the character record keeps them (<see cref="Poe2Passives.Encode"/>), with the wave 101
    /// records (<see cref="Poe2Passives.EncodeWeaponSet"/>, <see cref="Poe2Passives.EncodeAscendancy"/>).</summary>
    public IReadOnlyCollection<int> Passives { get { lock (_lock) return SavedPassives(); } }

    private List<int> SavedPassives() =>
    [
        .. _passives.Select(p => Poe2Passives.Encode(p.Key, p.Value)),
        .. _passiveSets.Select(s => Poe2Passives.EncodeWeaponSet(s.Key, s.Value)),
        .. _ascendancyClass != 0 ? new[] { Poe2Passives.EncodeAscendancy(_ascendancyClass) } : [],
    ];

    /// <summary>Points the character may still allocate: (level âˆ’ 1) Ã— <see cref="PointsPerLevel"/>, the quest points
    /// (<see cref="QuestPassivePoints"/>) and the allocated nodes' SkillPointsGranted, less the points spent: the sum
    /// the client shows (0x141eaf940, PORTING-POE2.md waves 28 and 101).</summary>
    public int PassivePointsLeft { get { lock (_lock) return PointsLeft(Allocations()).Passive; } }

    /// <summary>The weapon set points left (wave 101 rules): the quest weapon set points and the nodes'
    /// WeaponPointsGranted, less the larger set's node count (0x141eaf9d0).</summary>
    public int WeaponSetPointsLeft { get { lock (_lock) return PointsLeft(Allocations()).WeaponSet; } }

    /// <summary>The ascendancy points left (wave 101): the trials' (<see cref="AscendancyPoints"/>) less the ascendancy
    /// nodes that cost one.</summary>
    public int AscendancyPointsLeft { get { lock (_lock) return AscendancyPointsTotal() - _passiveTree.Spend(Allocations()).Ascendancy; } }

    /// <summary>The ascendancy points the character's quest flags grant (AscendancyPoints1..4, 2 each).</summary>
    public int AscendancyPoints { get { lock (_lock) return AscendancyPointsTotal(); } }

    /// <summary>The character's ascendancy (its ClassNo, 0 for none).</summary>
    public byte AscendancyClass { get { lock (_lock) return _ascendancyClass; } }

    /// <summary>The weapon set byte of each allocated weapon set node.</summary>
    public IReadOnlyDictionary<ushort, byte> PassiveWeaponSets { get { lock (_lock) return new Dictionary<ushort, byte>(_passiveSets); } }

    /// <summary>The character's gold, as the client shows it.</summary>
    public uint Gold { get { lock (_lock) return _gold; } }

    /// <summary>The gold a refund of one node costs at the current level.</summary>
    public int RefundCost { get { lock (_lock) return _passiveNodes.RefundCost(_level); } }

    /// <summary>The quest passive points sent in 0x3a (+0xa8): those of the character's quest flags
    /// (<see cref="Poe2Quests.PassivePoints"/>, QuestStaticRewards) plus the Gateway's extra points
    /// (Game_POE2_PASSIVE_POINTS).</summary>
    public int QuestPassivePoints { get { lock (_lock) return QuestPoints(); } }

    /// <summary>The weapon set passive points sent in 0x3a (+0xac, both sets), from the character's quest flags.</summary>
    public int WeaponSetPassivePoints { get { lock (_lock) return WeaponSetPoints(); } }

    /// <summary>
    /// Wave 101's switches, all off by default: <paramref name="rules"/> (Game_POE2_PASSIVE_RULES) keeps each node's
    /// weapon set (0x3c's byte 5, echoed in 0x3a), counts the points as the client does (weapon set nodes share their
    /// points, ascendancy nodes cost ascendancy points) and refuses an allocation or refund that leaves a node unconnected;
    /// <paramref name="ascendancy"/> (Game_POE2_ASCENDANCY) takes the ascendancy choice (0x41, or /ascendancy), sends the
    /// ascendancy in 0x3a's class byte with its points and allocates its nodes; <paramref name="damage"/>
    /// (Game_POE2_PASSIVE_DAMAGE) adds the passives' increased damage to the player's hits.
    /// </summary>
    public void SetUpPassiveRules(Poe2PassiveTree? tree, bool rules, bool ascendancy = false, bool damage = false)
    {
        lock (_lock) (_passiveTree, _passiveRules, _ascendancyOn, _passiveDamage) = (tree ?? Poe2PassiveTree.Empty, rules, ascendancy, damage);
    }

    private int WeaponSetPoints() => Math.Min(ushort.MaxValue, _quests.PassivePoints(_questFlags).WeaponSetPoints);

    private int QuestPoints() => Math.Min(ushort.MaxValue, _questPassivePoints + _quests.PassivePoints(_questFlags).Points);

    private int AscendancyPointsTotal() => Math.Min(ushort.MaxValue, _passiveTree.AscendancyPoints(_questFlags));

    private int AscendancyPointsOf(IEnumerable<string> flags) => _ascendancyOn ? _passiveTree.AscendancyPoints(flags) : 0;

    // A node's SkillPointsGranted (passives.json "points") is counted by the client too (+0x2d0).
    private int GrantedPoints(IEnumerable<ushort> nodes) => nodes.Sum(n => _passiveNodes.Find(n)?.Points ?? 0);

    // node â†’ weapon set byte (0: the main tree), as the client keeps its +0x1a8 list.
    private Dictionary<ushort, byte> Allocations() => _passives.Keys.ToDictionary(n => n, n => _passiveSets.GetValueOrDefault(n));

    // The passive and weapon set points these allocations would leave, below 0 when they spend too many.
    private (int Passive, int WeaponSet) PointsLeft(IReadOnlyDictionary<ushort, byte> allocations)
    {
        var spent = _passiveTree.Spend(allocations);
        return ((_level - 1) * PointsPerLevel + QuestPoints() + GrantedPoints(allocations.Keys) - (_passiveRules ? spent.Passive : allocations.Count),
            WeaponSetPoints() + spent.GrantedWeaponSet - spent.WeaponSet);
    }

    private void InitPassives(IEnumerable<int>? passives, ushort questPoints, Poe2Passives? nodes, Action<IReadOnlyCollection<int>>? onPassives, uint gold)
    {
        var (saved, sets, ascendancy) = Poe2Passives.Split(passives);
        foreach (var (node, choice) in saved) _passives[node] = choice;
        foreach (var (node, set) in sets) _passiveSets[node] = set;
        _ascendancyClass = ascendancy;
        (_questPassivePoints, _passiveNodes, _onPassives, _gold) = (questPoints, nodes ?? Poe2Passives.Empty, onPassives, gold);
    }

    private Poe2Classes.Row ClassRow => Poe2Classes.Rows[Math.Min(_player.ClassRow, Poe2Classes.Rows.Count - 1)];

    /// <summary>The class's sheet at the current level with the allocated passives' stats.</summary>
    public Poe2CharacterStats.Sheet Sheet { get { lock (_lock) return CurrentSheet(); } }

    private static readonly Lazy<IReadOnlyList<Poe2Monsters.LevelStats>> SheetMonsters = new(() => Poe2Monsters.LoadLevels());

    // Stats.datc64 (1.0, one-based). The armour shown against physical hits and the
    // estimated reduction are separate from the overall armour rating.
    internal static void ArmourDisplay(Dictionary<uint, int> stats, int armour, double referenceHit)
    {
        stats[Poe2Build.Stat(0x5c12)] = armour;
        stats[Poe2Build.Stat(0x2a80)] = 100;
        stats[0x6e] = Poe2CombatRules.PlayerMaxPhysicalReduction;
        // Estimate against an ordinary same-level hit. Actual hits still use their own damage.
        int percent = referenceHit > 0
            ? (int)Math.Round(100 * Poe2CombatRules.ArmourReduction(armour, referenceHit), MidpointRounding.AwayFromZero) : 0;
        for (uint key = 0x2dd; key <= 0x2e1; key++) stats[key] = percent;
    }

    private Poe2CharacterStats.Sheet CurrentSheet()
    {
        var raw = BaseSheet();
        if (!Poe2Build.Is100) return raw;
        // The sheet must use the same final values as incoming hits. Do not feed them
        // back through the global increases when the next hit rolls.
        var extra = (raw.Extra ?? []).ToDictionary(s => s.Key, s => s.Value);
        int armour = CombatRules ? (int)PlayerArmour(observationTime) : extra.GetValueOrDefault(Poe2CharacterStats.Armour);
        if (armour > 0)
        {
            var level = SheetMonsters.Value.FirstOrDefault(row => row.Level == _level);
            ArmourDisplay(extra, armour, level?.Damage ?? 0);
        }
        if (!CombatRules) return armour > 0 ? raw with { Extra = [.. extra.Select(s => (s.Key, s.Value))] } : raw;
        extra[Poe2CharacterStats.Armour] = armour;
        extra[Poe2CharacterStats.EvasionRating] = (int)PlayerEvasion(observationTime);
        extra[Poe2Build.Stat(299)] = PlayerResistance(Poe2DamageType.Cold, observationTime);
        extra[Poe2Build.Stat(300)] = PlayerResistance(Poe2DamageType.Fire, observationTime);
        extra[Poe2Build.Stat(301)] = PlayerResistance(Poe2DamageType.Lightning, observationTime);
        extra[Poe2Build.Stat(302)] = PlayerResistance(Poe2DamageType.Chaos, observationTime);
        return raw with { Extra = [.. extra.Select(s => (s.Key, s.Value))] };
    }

    private Poe2CharacterStats.Sheet BaseSheet() =>
        Poe2CharacterStats.For(ClassRow, _level, [.. PassiveModifiers(), .. _quests.RewardStats(_questFlags), .. EquipmentModifiers()]);

    // The allocated nodes' stats: a weapon set node's only while its set is the one in use (set byte = weapon set + 1).
    // The sheet, the combat stats (CombatRules.cs) and the charge and flask stats (ChargeSources.cs) all read them here.
    private IEnumerable<(string Id, uint Key, int Value)> PassiveModifiers() =>
        _passiveNodes.Modifiers(_passives.Where(p => !_passiveSets.TryGetValue(p.Key, out byte s) || s == _weaponSet + 1).Select(p => (p.Key, p.Value)));

    private byte[] PassivesMessage() =>
        InstancePassivesPoe2.CharacterPassives((byte)Math.Clamp(_level, 1, 255),
            _ascendancyOn ? InstancePassivesPoe2.ClassByte(_player.ClassRow, _ascendancyClass) : _player.ClassRow,
            // The client's tree check expects the allocated list sorted (PORTING-POE2 wave 28); an unsorted or
            // insertion-ordered list makes it drop the nodes and log in with an empty tree.
            [.. _passives.Keys.Order()],
            _passives.Select(p => (p.Key, p.Value)), questPoints: (ushort)QuestPoints(),
            weaponSetPoints: (ushort)WeaponSetPoints(), ascendancyPoints: _ascendancyOn ? (ushort)AscendancyPointsTotal() : (ushort)0,
            weaponSets: _passiveRules ? _passiveSets : null);

    private byte[] GoldMessage() => InstancePassivesPoe2.Gold(_gold);

    // The player's stats again after a change of the tree: the maximums move with it (life and mana are not refilled;
    // the energy shield gains or loses the change of its maximum). With the wave 101 rules on, a passive stat no longer
    // there goes out as 0.
    private IEnumerable<byte[]> PassiveStatsMessages()
    {
        ForgetCombatStats();   // wave 104
        var sheet = CurrentSheet();
        (_maximumLife, _maximumMana) = (sheet.MaximumLife, sheet.MaximumMana);
        if (_playerLife > _maximumLife) _playerLife = _maximumLife;
        int shield = _playerEnergyShield;
        _playerEnergyShield = Math.Clamp(_playerEnergyShield + sheet.MaximumEnergyShield - _maximumEnergyShield, 0, sheet.MaximumEnergyShield);
        _maximumEnergyShield = sheet.MaximumEnergyShield;
        var stats = sheet.Stats.ToList();
        var now = stats.Select(s => s.Key).ToHashSet();
        if (_passiveRules) stats.AddRange(_sentPassiveKeys.Where(k => !now.Contains(k)).Select(k => (k, 0)));
        _sentPassiveKeys.Clear();
        _sentPassiveKeys.UnionWith(now);
        foreach (var m in InstanceCombatPoe2.PlayerStatsUpdate(PlayerId, WithSlow(stats))) yield return m;
        if (_playerEnergyShield != shield)
            yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerEnergyShield, InstanceCombatPoe2.EnergyShieldPool);
    }

    // The sheet's keys before a change, the first time (the entering stats went out with the player object).
    private void NoteSheetKeys()
    {
        if (_sentPassiveKeys.Count == 0) _sentPassiveKeys.UnionWith(CurrentSheet().Stats.Select(s => s.Key));
    }

    private IReadOnlyList<byte[]> PassivesChanged()
    {
        _onPassives?.Invoke(SavedPassives());
        if (measure is not null) MeasureLoadout();
        return [PassivesMessage(), .. PassiveStatsMessages()];
    }

    // Câ†’S 0x3c: the client checks the node's connection itself; the server checks the points, keeps the node (with the
    // attribute chosen) and sends the tree again (the client undoes the click when the tree comes back without it).
    private IReadOnlyList<byte[]> AllocatePassive(InstancePassivesPoe2.Allocate allocate)
    {
        // A node the server has but the client asks for again (it dropped it as unconnected, live 2026-11-04) costs no
        // point: the allocation is sent back as it is, with the choice the client makes now.
        bool known = _passives.ContainsKey(allocate.Node);
        NoteSheetKeys();
        if (_passiveRules) return AllocateWithRules(allocate);
        if (!known && PointsLeft(Allocations()).Passive <= 0) return [PassivesMessage()];
        _passives[allocate.Node] = allocate.Choice;
        return PassivesChanged();
    }

    // Wave 101: a node of the tree with a choice it offers, on its weapon set, within the client's three pools, connected
    // as the client's check wants it.
    private IReadOnlyList<byte[]> AllocateWithRules(InstancePassivesPoe2.Allocate allocate)
    {
        var node = _passiveTree.Find(allocate.Node);
        if (InvalidAllocation(allocate, node) is { } invalid) return Refused($"node {allocate.Node}: {invalid}");
        bool ascendancyNode = node?.Ascendancy is not null;
        byte set = ascendancyNode ? (byte)0 : allocate.WeaponSet;
        if (ascendancyNode && (!_ascendancyOn || _passiveTree.AscendancyOf(_player.ClassRow, _ascendancyClass)?.Row != node!.Ascendancy))
            return Refused($"node {allocate.Node}: ascendancy {node!.Ascendancy} is not the character's");
        var before = _passiveTree.Spend(Allocations());
        var after = Allocations();
        after[allocate.Node] = set;
        var spent = _passiveTree.Spend(after);
        int passives = (_level - 1) * PointsPerLevel + QuestPoints() + _passives.Keys.Append(allocate.Node).Distinct().Sum(n => _passiveNodes.Find(n)?.Points ?? 0);
        // A pool already over (an old save) may stay so; a new node may only not raise what it overdraws.
        if (spent.Passive > passives && spent.Passive > before.Passive) return Refused($"node {allocate.Node}: no passive point left");
        if (spent.WeaponSet > WeaponSetPoints() + spent.GrantedWeaponSet && spent.WeaponSet > before.WeaponSet)
            return Refused($"node {allocate.Node}: no weapon set point left");
        if (spent.Ascendancy > AscendancyPointsTotal() && spent.Ascendancy > before.Ascendancy)
            return Refused($"node {allocate.Node}: no ascendancy point left");
        if (node is not null && _passiveTree.Unconnected(after, _player.ClassRow, _ascendancyClass).Contains(allocate.Node))
            return Refused($"node {allocate.Node}{(set != 0 ? $" (weapon set {set})" : "")}: not connected");
        _passives[allocate.Node] = allocate.Choice;
        if (set != 0) _passiveSets[allocate.Node] = set; else _passiveSets.Remove(allocate.Node);
        return PassivesChanged();
    }

    // What is wrong with an allocation before its points and connections count, or null: a weapon set there is not, a node
    // that is not in the graph or has no passive skill, or a choice the node does not offer. A node with choices (an
    // attribute node, some ascendancy notables) needs one of them, the client drops it without (0x141eb1120); any other
    // node takes none, a multiple choice node included: its options are nodes of their own. Without the tree only the set
    // is checked, without the passive skills or their choices (an older passives.json) no choice.
    private string? InvalidAllocation(InstancePassivesPoe2.Allocate allocate, Poe2PassiveTree.Node? node)
    {
        if (allocate.WeaponSet > Poe2Equipment.WeaponSets) return $"no weapon set {allocate.WeaponSet}";
        if (_passiveTree.Count == 0) return null;
        if (node is null) return "not in the tree";
        if (_passiveNodes.Count == 0) return null;
        if (_passiveNodes.Find(allocate.Node) is not { } skill) return "no passive skill";
        if (!_passiveNodes.HasChoices) return null;
        bool offered = skill.Choices is { } choices
            ? choices.Contains(allocate.Choice) || (skill.Attribute
                && _passives.Keys.Any(n => _passiveNodes.Find(n)?.AttributeChoices?.Contains(allocate.Choice) == true))
            : allocate.Choice == 0;
        return offered ? null : $"{allocate.Choice} is not one of its choices";
    }

    private IReadOnlyList<byte[]> Refused(string why)
    {
        PassiveLog?.Invoke($"passive refused: {why}");
        return [PassivesMessage()];
    }

    // What the refund of these nodes costs: the level's price each, times the client's factor for the node.
    private long RefundPrice(IEnumerable<ushort> nodes) => (long)_passiveNodes.RefundCost(_level) * nodes.Sum(_passiveTree.RefundFactor);

    // Câ†’S 0x3e: a refund costs the level's gold per node (the client checks the same before it asks, 0x1409ad790);
    // short of gold, the tree and the gold go back unchanged and the client undoes the refund.
    private IReadOnlyList<byte[]> RefundPassive(ushort node) =>
        _passives.ContainsKey(node) ? RefundPassives([node]) : [PassivesMessage()];

    // Câ†’S 0x3f: every node at once, at the same price each.
    private IReadOnlyList<byte[]> RefundAllPassives() =>
        _passives.Count == 0 ? [PassivesMessage()] : RefundPassives([.. _passives.Keys]);

    private IReadOnlyList<byte[]> RefundPassives(IReadOnlyList<ushort> nodes)
    {
        long cost = RefundPrice(nodes);
        if (cost > _gold) return [PassivesMessage(), GoldMessage()];
        NoteSheetKeys();
        var all = Allocations();
        var rest = Allocations();
        foreach (ushort n in nodes) rest.Remove(n);
        if (Overdrawn(PointsLeft(all), PointsLeft(rest)) is { } overdrawn)
            return [.. Refused($"refund of {string.Join(", ", nodes)} would leave {overdrawn} too many spent"), GoldMessage()];
        if (_passiveRules && nodes.Count < _passives.Count)
        {
            // Wave 101: a refund may not cut other nodes off (the client's own check would drop them).
            var cutBefore = _passiveTree.Unconnected(all, _player.ClassRow, _ascendancyClass);
            if (_passiveTree.Unconnected(rest, _player.ClassRow, _ascendancyClass).Except(cutBefore).FirstOrDefault() is var cut and not 0)
                return [.. Refused($"refund of {string.Join(", ", nodes)} would leave node {cut} unconnected"), GoldMessage()];
        }
        _gold -= (uint)cost;
        foreach (ushort node in nodes) { _passives.Remove(node); _passiveSets.Remove(node); }
        var reply = PassivesChanged();
        ProgressChanged();
        return [.. reply, GoldMessage()];
    }

    // The points a refund would overdraw, or null: a refunded node takes the points it grants with it. A pool already over
    // (an old save) may stay so or get better, not worse. The weapon set points count with the wave 101 rules only.
    private string? Overdrawn((int Passive, int WeaponSet) before, (int Passive, int WeaponSet) after) =>
        after.Passive < Math.Min(0, before.Passive) ? $"{-after.Passive} passive points"
        : _passiveRules && after.WeaponSet < Math.Min(0, before.WeaponSet) ? $"{-after.WeaponSet} weapon set points"
        : null;

    // Wave 101: the other trees' choose / confirm (logged), the ascendancy choice (0x41) and /ascendancy; null for any
    // other message.
    private IReadOnlyList<byte[]>? HandlePassiveExtras(ReadOnlySpan<byte> message)
    {
        // The "choose" is an allocate and the "confirm" a refund, on the Atlas or the Genesis tree.
        if (InstancePassivesPoe2.ReadOtherTree(message) is { } other)
        {
            LogOtherTree(other);
            return [];
        }
        if (InstancePassivesPoe2.ReadFirstAscendancyChoice(message) is byte first) return AscendancyPicked(first, change: false);
        if (InstancePassivesPoe2.ReadAscendancyChoice(message) is byte row) return AscendancyPicked(row, change: true);
        if (InstanceShopPoe2.ReadChat(message) is { } text && text.Trim() is var line
            && (line.Equals("/ascendancy", StringComparison.OrdinalIgnoreCase) || line.StartsWith("/ascendancy ", StringComparison.OrdinalIgnoreCase)))
            return AscendancyCommand(line["/ascendancy".Length..].Trim());
        return null;
    }

    // The server keeps no Atlas or Genesis tree: the request is confirmed on the client and lost here. Its node is one of
    // another graph, so it must not reach the character's nodes, points or gold, whatever number it carries.
    private void LogOtherTree(InstancePassivesPoe2.OtherTreeRequest request)
    {
        string what = request.Action switch
        {
            InstancePassivesPoe2.OtherTreeAction.Allocate => $"allocate node {request.Node}",
            InstancePassivesPoe2.OtherTreeAction.Refund => $"refund node {request.Node}",
            _ => "refund all",
        };
        PassiveLog?.Invoke($"{request.Tree} tree: {what} (not kept)"
            + (request.Resolved ? "" : $", option {request.Option} unresolved"));
    }

    // /ascendancy [name | 1-3]: a test aid for the choice the trials' altar would offer (its window is never opened).
    // It asks for no trial and no gold and sets no quest flag, and says so.
    private IReadOnlyList<byte[]> AscendancyCommand(string argument)
    {
        if (!_ascendancyOn) return [InstanceShopPoe2.ChatLine("Ascendancies are off on this server (start the Gateway with Game_POE2_ASCENDANCY=1).")];
        var own = _passiveTree.Ascendancies.Where(a => a.Character == _player.ClassRow && !a.Disabled && a.Base is null).ToList();
        if (argument.Length == 0)
            return [InstanceShopPoe2.ChatLine($"Ascendancy: {(_passiveTree.AscendancyOf(_player.ClassRow, _ascendancyClass)?.Name ?? "none")}; "
                + $"{AscendancyPointsTotal()} points. /ascendancy <{string.Join(" | ", own.Select(a => a.Name))}>")];
        var pick = own.FirstOrDefault(a => a.Name.Equals(argument, StringComparison.OrdinalIgnoreCase) || a.Id.Equals(argument, StringComparison.OrdinalIgnoreCase)
            || (int.TryParse(argument, out int n) && a.ClassNo == n));
        return [.. ChooseAscendancy(pick, $"/ascendancy {argument}"), InstanceShopPoe2.ChatLine(pick is null
            ? $"Ascendancy: no '{argument}' for this class ({string.Join(", ", own.Select(a => a.Name))})."
            : $"Ascendancy: {_passiveTree.AscendancyOf(_player.ClassRow, _ascendancyClass)?.Name ?? "none"} (test command: trial and gold not checked).")];
    }

    // The choice of the ascendancy window (0x40, or 0x41 for a change), which has to be earned: the first by a trial, a
    // change by the flag its NPC options need and the gold the window shows, the refund of the ascendancy's nodes. A
    // refusal leaves the nodes, the ascendancy and the gold as they are. The window sends 0x41 only to a character with
    // an ascendancy; without one it is taken as the first choice, but a 0x40 never replaces one: no price was shown.
    private IReadOnlyList<byte[]> AscendancyPicked(byte row, bool change)
    {
        string what = $"row {row}";
        var pick = _passiveTree.AscendancyAt(row);
        if (!CanBecome(pick) || (_ascendancyClass != 0 && pick.ClassNo == _ascendancyClass)) return ChooseAscendancy(pick, what);
        bool first = _ascendancyClass == 0;
        long cost = first ? 0 : RefundPrice(_passives.Keys.Where(IsAscendancyNode));
        string? why = pick.Base is not null ? "no trial gives it"
            : first ? (_passiveTree.EarnedAscendancy(_questFlags) ? null : "no trial done")
            : !change ? "the character has one"
            : !_questFlags.Contains(Poe2PassiveTree.HaveAscendancyFlag) ? $"no change without {Poe2PassiveTree.HaveAscendancyFlag}"
            : !_questFlags.Contains(Poe2PassiveTree.CanRespecFlag) ? $"no change without {Poe2PassiveTree.CanRespecFlag}"
            : cost > _gold ? $"the change costs {cost} gold"
            : null;
        if (why is not null)
        {
            PassiveLog?.Invoke($"ascendancy choice {what} refused: {why}");
            return [PassivesMessage(), GoldMessage()];
        }
        _gold -= (uint)cost;
        var sent = ChooseAscendancy(pick, what).ToList();
        if (first) sent.AddRange(SetQuestFlags([Poe2PassiveTree.HaveAscendancyFlag]));
        else ProgressChanged();
        return [.. sent, GoldMessage()];
    }

    private bool CanBecome([NotNullWhen(true)] Poe2PassiveTree.Ascendancy? pick) =>
        _ascendancyOn && pick is not null && !pick.Disabled && pick.Character == _player.ClassRow;

    private bool IsAscendancyNode(ushort node) => _passiveTree.Find(node)?.Ascendancy is not null;

    // The character becomes the ascendancy: one of its class's, enabled. Another one before it loses its nodes (PoE2
    // refunds them when the ascendancy changes, the CanRespecAscendancy / ChangedAscendancy flags); the tree goes again.
    private IReadOnlyList<byte[]> ChooseAscendancy(Poe2PassiveTree.Ascendancy? pick, string what)
    {
        if (!_ascendancyOn) { PassiveLog?.Invoke($"ascendancy choice {what} ignored (Game_POE2_ASCENDANCY off)"); return []; }
        if (!CanBecome(pick))
        {
            PassiveLog?.Invoke($"ascendancy choice {what} refused: not one of the class's");
            return [PassivesMessage()];
        }
        byte classNo = (byte)Math.Clamp(pick.ClassNo, 0, 7);
        if (classNo == _ascendancyClass) return [PassivesMessage()];
        NoteSheetKeys();
        foreach (ushort n in _passives.Keys.Where(IsAscendancyNode).ToList()) { _passives.Remove(n); _passiveSets.Remove(n); }
        _ascendancyClass = classNo;
        PassiveLog?.Invoke($"ascendancy by {what}: {pick.Name} (row {pick.Row}, class byte 0x{InstancePassivesPoe2.ClassByte(_player.ClassRow, classNo):x2})");
        return PassivesChanged();
    }

    // Wave 101 (Game_POE2_PASSIVE_DAMAGE): the passives' increased damage on a player hit, by the skill's types.
    private int PassiveDamage(SkillCastPoe2 cast, int damage) => Increased(damage, PassiveIncrease(cast.Is));

    // The same for an attack outside the skill engine, taken as it starts, with the weapon and the weapon set it is made
    // with: a gem's by its skill's types, a basic one's by its weapon (the wand's own bolt is a spell).
    private int AttackPassiveIncrease(uint skillId, AttackPoe2 attack) => GemOf(skillId) is { } g
        ? PassiveIncrease(type => g.Gem.Effect.Is(type) || g.Gem.Is(type))
        : PassiveIncrease(type => type switch
        {
            "Attack" => !attack.Projectile || attack.Ranged,
            "Spell" => attack.Projectile && !attack.Ranged,
            "Melee" => !attack.Projectile,
            "Projectile" => attack.Projectile,
            _ => false,
        });

    // The increase (percent) for a skill of these types; 0 with the switch off.
    private int PassiveIncrease(Func<string, bool> isType)
    {
        if (!_passiveDamage) return 0;
        var stats = PassiveModifiers().GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.Sum(s => s.Value));
        return PassiveDamageIncrease(stats, isType("Attack"), isType("Spell"), isType("Melee"), isType("Projectile"), isType("Area"));
    }

    private static int Increased(int damage, int increase) => damage <= 0 || increase == 0 ? damage
        : Math.Max(0, (int)Math.Round(damage * (100 + increase) / 100.0, MidpointRounding.AwayFromZero));

    /// <summary>The increased damage (percent) the passive stats give a hit of a skill with these types: damage_+%,
    /// attack_damage_+% and physical_damage_+% (the server's attacks are physical) for an attack, spell_damage_+% for a
    /// spell, melee_damage_+%, projectile_damage_+% and area_damage_+% (with attack_area_damage_+% /
    /// spell_area_damage_+%) by type. Conditional ones (with a weapon kind, while shapeshifted ...) are not counted.</summary>
    public static int PassiveDamageIncrease(IReadOnlyDictionary<string, int> stats, bool attack, bool spell, bool melee, bool projectile, bool area)
    {
        int Stat(string id) => stats.GetValueOrDefault(id);
        int increase = Stat("damage_+%");
        if (attack) increase += Stat("attack_damage_+%") + Stat("physical_damage_+%");
        if (spell) increase += Stat("spell_damage_+%");
        if (melee) increase += Stat("melee_damage_+%");
        if (projectile) increase += Stat("projectile_damage_+%");
        if (area) increase += Stat("area_damage_+%") + (attack ? Stat("attack_area_damage_+%") : 0) + (spell ? Stat("spell_area_damage_+%") : 0);
        return increase;
    }

    // Wave 101: the weapon set nodes follow the weapon in use; their stats go again after a swap.
    private IEnumerable<byte[]> WeaponSetPassiveStats() => _passiveRules && _passiveSets.Count > 0 ? PassiveStatsMessages() : [];

    private void NoteWeaponSetPassives()
    {
        if (_passiveRules && _passiveSets.Count > 0) NoteSheetKeys();
    }
}
