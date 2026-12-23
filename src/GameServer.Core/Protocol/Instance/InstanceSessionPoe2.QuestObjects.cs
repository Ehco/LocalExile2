using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Wave 102, Act 1 quest interactions:
/// <list type="bullet">
/// <item>The quest objects' uses and the proximity triggers (<see cref="Poe2QuestObjects"/>; the Gateway places them only
/// with Game_POE2_QUEST_OBJECTS=1, and gives <see cref="QuestTriggers"/> with it or Game_POE2_QUEST_KILLS=1).</item>
/// <item>The quest reward window (<see cref="RewardWindow"/>; the Gateway's default since 2026-12-01,
/// Game_POE2_REWARD_WINDOW=0 turns it off): every offer that is not the direct hand-over of one quest item (Renly's
/// single gem, TheOutcast's three charms) opens S→C 0xa8 on a manager-1 inventory of the choices. The client picks
/// one with wire 0xb6 on 1.0 (legacy 0xa9 / 0xad). Off: the first item is given (wave 97).</item>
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

    /// <summary>The quest objects are served (Game_POE2_QUEST_OBJECTS=1): Renly's option 24 then also takes the tools the
    /// Blacksmith's Chest gave (<see cref="DeliverBenchTools"/>, wave 106's hand-in), even without the benches.</summary>
    public bool QuestObjectsOn { get; init; }

    /// <summary>The area's proximity triggers (the memorial gate, the skipped bosses' spots).</summary>
    public IReadOnlyList<Poe2QuestObjects.Trigger> QuestTriggers { get; init; } = [];

    private readonly HashSet<int> _firedTriggers = [];

    // ---- The quest objects ------------------------------------------------------------------------------------------

    // A click on a quest object, once the player is in reach: an obelisk opens and drops its rune, a stake or the summon
    // point sets its flags.
    private IEnumerable<byte[]> UseQuestObject(int i, double now)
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
        if (Poe2QuestObjects.Summons.GetValueOrDefault(o.TypePath) is { } summon)
        {
            // A summon point ("Summon Finn", "Summon Una"): it goes (activated 1, its StateMachine update 0x2f9 runs
            // on_state_activated_1, the portal), its ally is created at its cell coming out of the portal (state 0),
            // shown at the clip's end (state 1, SummonTick), and the point's flag (if any) is set.
            int ally = Poe2QuestObjects.AllyOf(_objects, i);
            if (!Poe2QuestObjects.CanSummon(o, _questFlags) || ally < 0 || !_objects[ally].AwaitsSummon) yield break;
            (_objects[i], _objects[ally]) = Poe2QuestObjects.Summoned(o, _objects[ally].ForFlags(_questFlags), emerging: true);
            if (_objects[i].ComponentIndex("StateMachine") is >= 0 and var component)
                yield return InstanceProgressionPoe2.ComponentUpdate(ServerObjectId(i), (byte)component, _objects[i].StateMachineData());
            if (_objects[ally].Present(_questFlags))
            {
                yield return InstanceProtocolPoe2.CreateObject(ServerObjectId(ally), InstanceEntities.ObjectTypeHash(_objects[ally].CreationPath), _objects[ally].Blob());
                _emerging.Add((ally, summon.State, now + summon.EmergeMs / 1000.0));
            }
            if (summon.Flag is { } flag) foreach (var m in SetQuestFlags([flag])) yield return m;
            yield break;
        }
        if (string.Equals(o.TypePath, Poe2LaterQuests.GoddessBurn, StringComparison.OrdinalIgnoreCase))
        {
            foreach (var m in IgniteGoddess(i, now)) yield return m;
            yield break;
        }
        if (Poe2QuestObjects.Uses.GetValueOrDefault(o.TypePath) is not { } use
            || !use.Requires.All(_questFlags.Contains) || use.Excludes.Any(_questFlags.Contains)) yield break;
        foreach (var m in SetQuestFlags(use.Sets)) yield return m;
        foreach (var m in SetQuestFlags(Poe2QuestObjects.AfterUse(_questFlags))) yield return m;
    }

    // The summoned allies coming out of their portal: the object, its state (emerged / spawned) and when it goes to 1.
    private readonly List<(int Object, string State, double At)> _emerging = [];

    // A summoned ally out of its portal: its state 1 in place (on_or_create_state_*_1: idle, minimap icon, targetable).
    private IEnumerable<byte[]> SummonTick(double now)
    {
        for (int k = 0; k < _emerging.Count; k++)
        {
            var (i, state, at) = _emerging[k];
            if (now < at) continue;
            _emerging.RemoveAt(k--);
            var before = _objects[i];
            _objects[i] = before.WithState(state, 1);
            foreach (var m in InPlaceUpdates(i, before, _objects[i])) yield return m;
        }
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

    /// <summary>Whether a QuestReward option with this offer is taken in the reward window: the window is on and the offer
    /// is not the direct hand-over of a single quest item (<see cref="Poe2Quests.RewardOffer.Direct"/>), however many
    /// items it has (Renly's TheMiller, one gem, opens it on the official server). A direct offer of several quest items
    /// (CleanseTheSnakePit's three Venom Draughts, Act4RescueMedicineWoman's two totems) is a choice too: one of its
    /// QuestRewards rows is taken, as from any offer, so it opens the window as well (not seen live).</summary>
    private bool TakenInWindow(Poe2Quests.RewardOffer? offer) =>
        RewardWindow && offer is { Row: >= 0, Rewards.Count: > 0 } && (!offer.Direct || offer.Rewards.Count > 1);

    // A QuestReward option whose offer is taken in the window: the choices in the reward inventory (0xdf, 0xde, manager 1),
    // then 0xa8 with the offer's row. Empty when the offer was taken already or none of its items is known; null when
    // the offer is not taken in the window (a direct hand-over, or the window off: given at once, as before).
    private List<byte[]>? OpenRewardWindow(NpcTalk talk)
    {
        if (_quests.Offer(talk.Offer) is not { } offer || !TakenInWindow(offer)) return null;
        if (offer.Taken is { } taken && _questFlags.Contains(taken)) return [];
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
        if (items.Count == 0) return [];
        _rewardOffer = (talk, offer);
        return
        [
            InstanceInventoriesPoe2.AddInventory(inventory, slot, InstanceNpcsPoe2.ShopManager),
            InstanceInventoriesPoe2.InventoryChange(inventory, 1, [], items, InstanceNpcsPoe2.ShopManager),
            InstanceNpcsPoe2.QuestRewardWindow(inventory, (ushort)offer.Row),
        ];
    }

    // 1.0 reward pick (wire 0xb6) or legacy 0xa9 / 0xad on a choice: it goes to the main inventory with the offer's gold and taken flags, the window's
    // inventory is emptied (PoE1's window then finishes and closes) and the dialogue ends. Null for any other item id.
    // Legacy handling: the choices sit in a manager-1 grid like a shop tab's. The method that places a held item taken from such
    // a grid (0x14047c3c0, a slot of 24 vtables from 0x142feefa8 on) builds 0xa9 with the held item's id (+0x6f0), the
    // target inventory and cell; the grids' Ctrl + click (0x140476f80) builds 0xad with the item alone. That the reward
    // panel's grid (game UI +0x860, opened by 0x140ddbce0 from the +0x12d0 listener 0x140ff0780) goes through them is
    // PoE1's rule (its 0x88 / 0x8a, seen live there), unverified on 0.5.5. Both placement messages use the chosen cell of
    // the main inventory when that is free, else (and for 0xad) at the first free cell.
    private IReadOnlyList<byte[]>? ClaimReward(uint itemId, uint? inventory = null, byte x = 0, byte y = 0)
    {
        if (_rewardOffer is not { } open || !_rewardChoices.TryGetValue(itemId, out var choice)) return null;
        if (inventory is uint into && into != _mainInventory.InventoryId) return [];
        byte[]? placed = inventory is not null && choice.Type.MaxStack <= 1
            ? _mainInventory.Restore(choice.Item, choice.Type.Width, choice.Type.Height, x, y) : null;
        if ((placed ?? _mainInventory.Add(choice.Item, choice.Type.Width, choice.Type.Height, choice.Type.MaxStack)) is not { } added) return [];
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
