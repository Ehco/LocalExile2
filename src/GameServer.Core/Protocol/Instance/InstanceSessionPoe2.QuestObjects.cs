using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Wave 102, Act 1's missing quest pieces (each behind a switch, none seen live):
/// <list type="bullet">
/// <item>The quest objects' uses and the proximity triggers (<see cref="Poe2QuestObjects"/>; the Gateway places them only
/// with Game_POE2_QUEST_OBJECTS=1, and gives <see cref="QuestTriggers"/> with it or Game_POE2_QUEST_KILLS=1).</item>
/// <item>The quest reward window (<see cref="RewardWindow"/>, Game_POE2_REWARD_WINDOW=1): an offer of several items
/// (TheOutcast's three charms) opens S→C 0xa8 on a manager-1 inventory of the choices; the pick (C→S 0xa9 / 0xad on one
/// of them) gives it. Off: the first item is given (wave 97).</item>
/// <item>An NPCTalk script's SendOpenScreen (<see cref="OpenScreens"/>, Game_POE2_OPEN_SCREENS=1): S→C 0x98 with the
/// screen's kind (<see cref="Poe2Screens"/>): the Hooded One's respec opens the passive tree with 1, Finn's currency
/// exchange its window.</item>
/// </list>
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Offers of several items open the reward window (S→C 0xa8) instead of giving the first.</summary>
    public bool RewardWindow { get; init; }

    /// <summary>NPCTalk scripts' SendOpenScreen opens the named screen (S→C 0x98).</summary>
    public bool OpenScreens { get; init; }

    /// <summary>Renly's option 24 takes the tools and transitions the camp's bench (with the quest objects on).</summary>
    public bool QuestObjectsOn { get; init; }

    /// <summary>The area's proximity triggers (the memorial gate, the skipped bosses' spots).</summary>
    public IReadOnlyList<Poe2QuestObjects.Trigger> QuestTriggers { get; init; } = [];

    private readonly HashSet<int> _firedTriggers = [];

    // ---- The quest objects ------------------------------------------------------------------------------------------

    // A click on a quest object, once the player is in reach: an obelisk opens and drops its rune, a stake or the summon
    // point sets its flags.
    private IEnumerable<byte[]> UseQuestObject(int i)
    {
        var o = _objects[i];
        if (string.Equals(o.TypePath, Poe2QuestObjects.Obelisk, StringComparison.OrdinalIgnoreCase))
        {
            int k = Poe2QuestObjects.ObelisksDone(_questFlags);
            if (o.TransitionState == 2 || k >= Poe2QuestObjects.ObeliskFlags.Length) yield break;
            _objects[i] = Poe2QuestObjects.ObeliskUsed(o, k);
            foreach (var m in ObjectAgain(i)) yield return m;
            foreach (var m in DropQuestItemAt(o.GridX, o.GridY, Poe2QuestObjects.Runes[k])) yield return m;
            foreach (var m in SetQuestFlags([Poe2QuestObjects.ObeliskFlags[k]])) yield return m;
            yield break;
        }
        if (Poe2QuestObjects.Uses.GetValueOrDefault(o.TypePath) is not { } use
            || !use.Requires.All(_questFlags.Contains) || use.Excludes.Any(_questFlags.Contains)) yield break;
        foreach (var m in SetQuestFlags(use.Sets)) yield return m;
        foreach (var m in SetQuestFlags(Poe2QuestObjects.AfterUse(_questFlags))) yield return m;
    }

    // A quest item on the ground at a cell, unless the character has had it.
    private IEnumerable<byte[]> DropQuestItemAt(int x, int y, string typeId)
    {
        if (HadQuestItem(typeId) || !_itemTypes.TryGetValue(typeId, out var type)) yield break;
        var ground = new WorldItemObjectPoe2(x, y, Poe2Items.Create(type, 1));
        uint id = _nextItemId++;
        _groundItems[id] = ground;
        yield return InstanceProtocolPoe2.CreateObject(id, InstanceEntities.ObjectTypeHash(WorldItemObjectPoe2.MetadataPath), ground.Blob());
    }

    // Renly's option 24 (globals.craftingbench.DirtyTransition()): the tools leave the inventory with their held flag, and
    // the bench is transitioned (the server's copy of the league flag, Poe2QuestObjects.BenchToolsUsed).
    private IEnumerable<byte[]> DeliverBenchTools(NpcTalk talk)
    {
        if (!QuestObjectsOn || !(talk.Script ?? "").Contains("craftingbench.DirtyTransition", StringComparison.Ordinal)
            || !_questFlags.Contains("CraftingBenchToolsHeld")) yield break;
        if (_itemTypes.TryGetValue(Poe2QuestObjects.BenchTools, out var tools))
            foreach (var entry in _mainInventory.Items.Where(e => e.Item.TypeHash == tools.Hash).ToList())
                if (_mainInventory.Remove(entry.Id) is { } removed) yield return removed;
        ItemsChanged();
        _questFlags.Remove("CraftingBenchToolsHeld");
        foreach (var m in SetQuestFlags([Poe2QuestObjects.BenchToolsUsed])) yield return m;
    }

    // Each trigger once: in reach with its flags, it sets its flags and drops its item there.
    private IEnumerable<byte[]> QuestTriggerTick(double now)
    {
        if (QuestTriggers.Count == 0) yield break;
        var (x, y) = Walk.Cell(now);
        for (int i = 0; i < QuestTriggers.Count; i++)
        {
            var t = QuestTriggers[i];
            if (_firedTriggers.Contains(i) || Math.Abs(t.X - x) > t.Radius || Math.Abs(t.Y - y) > t.Radius) continue;
            if (!t.Requires.All(_questFlags.Contains) || t.Excludes.Any(_questFlags.Contains)) continue;
            _firedTriggers.Add(i);
            if (t.Drop is { } drop) foreach (var m in DropQuestItemAt(t.X, t.Y, drop)) yield return m;
            foreach (var m in SetQuestFlags(t.Sets)) yield return m;
        }
    }

    // ---- The reward window --------------------------------------------------------------------------------------------

    // The open window's choices by item id, and its offer.
    private readonly Dictionary<uint, (Poe2Items.ItemType Type, Item Item)> _rewardChoices = [];
    private (NpcTalk Talk, Poe2Quests.RewardOffer Offer)? _rewardOffer;

    /// <summary>The item ids of the open reward window's choices (empty when none is open).</summary>
    public IReadOnlyCollection<uint> RewardChoices { get { lock (_lock) return [.. _rewardChoices.Keys]; } }

    // A QuestReward option with several items: the choices in the reward inventory (0xdf, 0xde, manager 1), then 0xa8 with
    // the offer's row. Null when the window is off or the offer is a single item (given at once, as before).
    private List<byte[]>? OpenRewardWindow(NpcTalk talk)
    {
        if (!RewardWindow || _quests.Offer(talk.Offer) is not { Rewards.Count: > 1, Row: >= 0 } offer) return null;
        if (offer.Taken is { } taken && _questFlags.Contains(taken)) return null;
        _rewardChoices.Clear();
        uint inventory = InstanceNpcsPoe2.RewardInventoryId;
        var slot = InstanceNpcsPoe2.ShopTabSlot;
        var grid = new Poe2Inventory(inventory, slot.Width, slot.Height, InstanceNpcsPoe2.ShopManager);
        var items = new List<InventoryItem>();
        foreach (var reward in offer.Rewards)
        {
            if (RewardItem(reward) is not var (type, item) || grid.FreeCell(type.Width, type.Height) is not { } cell) continue;
            grid.Restore(item, type.Width, type.Height, cell.X, cell.Y);
            uint id = _nextShopItemId++;
            items.Add(new(id, cell.X, cell.Y, item));
            _rewardChoices[id] = (type, item);
        }
        if (items.Count == 0) return null;
        _rewardOffer = (talk, offer);
        return
        [
            InstanceInventoriesPoe2.AddInventory(inventory, slot, InstanceNpcsPoe2.ShopManager),
            InstanceInventoriesPoe2.InventoryChange(inventory, 1, [], items, InstanceNpcsPoe2.ShopManager),
            InstanceNpcsPoe2.QuestRewardWindow(inventory, (ushort)offer.Row),
        ];
    }

    // C→S 0xa9 / 0xad on a choice: it goes to the main inventory with the offer's gold and taken flags, the window's
    // inventory is emptied (PoE1's window then finishes and closes) and the dialogue ends. Null for any other item id.
    private IReadOnlyList<byte[]>? ClaimReward(uint itemId)
    {
        if (_rewardOffer is not { } open || !_rewardChoices.TryGetValue(itemId, out var choice)) return null;
        if (_mainInventory.Add(choice.Item, choice.Type.Width, choice.Type.Height, choice.Type.MaxStack) is not { } added) return [];
        var sent = new List<byte[]> { added };
        ItemsChanged();
        if (open.Offer.Gold > 0)
        {
            _gold = (uint)Math.Min(uint.MaxValue, (ulong)_gold + (ulong)open.Offer.Gold);
            sent.Add(GoldMessage());
            ProgressChanged();
        }
        sent.Add(InstanceInventoriesPoe2.InventoryChange(InstanceNpcsPoe2.RewardInventoryId, 2, [.. _rewardChoices.Keys], [],
            InstanceNpcsPoe2.ShopManager));
        _rewardChoices.Clear();
        _rewardOffer = null;
        string[] taken = open.Offer.Taken is { } flag ? [flag]
            : [.. (open.Talk.Excludes ?? []).Where(f => f.EndsWith("RewardTaken", StringComparison.Ordinal))];
        var quest = _quests.QuestItemOf(choice.Type.Id);
        sent.AddRange(SetQuestFlags(quest is null ? taken : [.. taken, quest.Held]));
        sent.AddRange(EndDialogue());
        return sent;
    }

    private void CloseRewardWindow()
    {
        _rewardChoices.Clear();
        _rewardOffer = null;
    }

    // ---- SendOpenScreen -----------------------------------------------------------------------------------------------

    private IEnumerable<byte[]> OpenScreen(NpcTalk talk)
    {
        if (OpenScreens && Poe2Screens.Parse(talk.Script) is { } screen)
            yield return InstanceWaypointsPoe2.OpenUi(screen.Kind, screen.Argument);
    }
}
