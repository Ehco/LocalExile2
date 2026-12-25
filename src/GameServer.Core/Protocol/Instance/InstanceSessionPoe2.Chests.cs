using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The area's chests and breakable containers (PORTING-POE2.md, wave 68; <see cref="ChestObjectPoe2"/>,
/// <see cref="Poe2Chests"/>). They are created after the other server objects (<see cref="ChestId"/>; dropped items come
/// after them).
/// <list type="bullet">
/// <item><b>A click</b> (C→S 0x1a5 with the interaction skill, or any skill that is no attack, and the chest as target)
/// is echoed (0x1c8) as an NPC's or an item's, the walk estimate goes into reach (<see cref="ChestReach"/> past the
/// object's size), and on arrival the chest opens.</item>
/// <item><b>An attack</b> on a breakable (an attack skill with the urn, boulder or figurine as target) is echoed the same
/// way and breaks it at the swing's contact; an attack at the ground (a slam) breaks every breakable within its area
/// when its hit lands. A click on a breakable opens it too. Chests that are no breakable ignore attacks, as the
/// client's own targeting (Chest.ot's Targetable) keeps them for the interaction.</item>
/// <item><b>The opening</b>: S→C 0x1e4 (<see cref="ChestObjectPoe2.OpenedMessage"/>) with the player as the opener: the
/// client sets the chest opened and plays its open clip (a figurine's shatter, a chest's lid) on the object it has. A
/// StateMachine (its <c>open</c> state at 1) and a Transitionable (2) follow as component updates (0x2f9), so the chest
/// matches the one an area entry creates opened. Then the drops land on the chest's cell (<see cref="RollChestDrops"/>).
/// The object is not created again: a creation with the opened bit shows the clip's end, with no animation (live
/// 2026-12-01, the figurines).</item>
/// <item>The opened chests (their order in the area's list) come from and go to the caller (<c>openedChests</c>,
/// <c>onChests</c>), the Gateway keeping them per area instance: they stay open for the instance.</item>
/// </list>
/// Strongboxes and their monster waves are not done (StrongboxPacks names the packs; no strongbox is placed).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>How near (cells, past the chest's object_size) the player walks before a chest opens: Chest.ot's
    /// InteractionAction has no distance, as the NPCs' <see cref="TalkReach"/> (ours).</summary>
    public const int ChestReach = 3;

    /// <summary>A breakable's (urn, egg, boulder, basket, figurine) chance (percent) of one item, and of a gold pile:
    /// PoE2's mostly give nothing (ours; live 2026-11-29 the earlier Chests.dat-count rule gave far too much loot).</summary>
    public const int BreakableDropPercent = 10, BreakableGoldPercent = 5;

    /// <summary>A chest's gold chance (percent, one pile; ours).</summary>
    public const int ChestGoldPercent = 50;

    private ChestObjectPoe2[] _chests = [];
    private readonly HashSet<int> _openedChests = [];
    private Action<IReadOnlyList<int>>? _onChests;

    // The open or break in progress: the player walks from From (at Start) to Stop (at Arrive); the chest opens at At.
    private sealed record PendingChest(int Chest, (int X, int Y) From, (int X, int Y) Stop, double Start, double Arrive, double At);

    private PendingChest? _chestAction;

    /// <summary>The area's chests as the client has them.</summary>
    public IReadOnlyList<ChestObjectPoe2> Chests { get { lock (_lock) return [.. _chests]; } }

    /// <summary>The opened chests (positions in <see cref="Chests"/>), in order.</summary>
    public IReadOnlyList<int> OpenedChests { get { lock (_lock) return [.. _openedChests.Order()]; } }

    /// <summary>The entity id of the area's i-th chest (after the server objects; the chest keeps it when opened).</summary>
    public uint ChestId(int i) => ServerObjectId(_objects.Length) + (uint)i;

    private void InitChests(IReadOnlyList<ChestObjectPoe2>? chests, IEnumerable<int>? opened, Action<IReadOnlyList<int>>? onChests)
    {
        _onChests = onChests;
        _chests = [.. (chests ?? []).Where(c => ChestObjectPoe2.CanSerialize(c.Components))];
        foreach (int k in opened ?? [])
            if (k >= 0 && k < _chests.Length && _openedChests.Add(k)) _chests[k] = _chests[k].Open();
    }

    // The chests' creations, after the server objects'.
    private IEnumerable<byte[]> ChestMessages() =>
        _chests.Select((c, i) => InstanceProtocolPoe2.CreateObject(ChestId(i), InstanceEntities.ObjectTypeHash(c.TypePath), c.Blob()));

    private int? ChestIndex(uint objectId)
    {
        long i = (long)objectId - ChestId(0);
        return i >= 0 && i < _chests.Length ? (int)i : null;
    }

    // C→S 0x1a5 on a closed chest: an attack on a breakable breaks it at the swing's contact, anything else walks up
    // and opens it. Null when the target is no chest (the other handlers take it); empty for an opened chest.
    private IReadOnlyList<byte[]>? UseOnChest(UseSkillPoe2 use, double now)
    {
        if (use.TargetId is not uint target || ChestIndex(target) is not int i) return null;
        if (_chests[i].Opened || (_chests[i].Breakable && GemUnusable(use.SkillId, now))) return [];
        CancelAttack(now);
        CancelPickup(now);
        CancelTalk(now);
        CancelPortalWalk(now);
        _held = null;
        var chest = _chests[i];
        var from = Walk.Cell(now);
        double dx = chest.GridX - from.X, dy = chest.GridY - from.Y, distance = Math.Sqrt(dx * dx + dy * dy);
        var attack = _player.Skills?.FirstOrDefault(s => s.Id == use.SkillId) is { } skill ? AttackPoe2.Of(skill) : null;
        double reach = attack is not null && chest.Breakable
            ? (attack.Projectile ? attack.Range : attack.Range / UnitsPerCell + ReachSlack) + chest.ObjectSize
            : ChestReach + chest.ObjectSize;
        double walk = Math.Max(0, distance - reach);
        var stop = walk <= 0 ? from : ((int)Math.Round(from.X + dx * walk / distance), (int)Math.Round(from.Y + dy * walk / distance));
        double arrive = now + walk / _walkSpeed, at = arrive;
        if (attack is not null && chest.Breakable)
        {
            // The swing, once the previous one has ended; a projectile then flies.
            double swing = Math.Max(arrive, _attackFreeAt), seconds = attack.AttackMs / 1000.0;
            at = swing + seconds * (attack.Projectile ? SpellReleasePoint : ContactPoint)
                 + (attack.Projectile ? Math.Min(distance, attack.Range) / ProjectileCellsPerSecond : 0);
            _attackFreeAt = swing + seconds;
        }
        _chestAction = new(i, from, stop, now, arrive, at);
        return [InstanceSkillsPoe2.ActionStarted(PlayerId, from.X, from.Y, chest.GridX, chest.GridY, use.SkillId, use.Flags, target)];
    }

    // A move drops the open in progress before it lands, the walk estimate where the approach has brought the player.
    private void CancelChestAction(double now)
    {
        if (_chestAction is not { } p || now >= p.At) return;
        double t = p.Arrive <= p.Start ? 1 : Math.Clamp((now - p.Start) / (p.Arrive - p.Start), 0, 1);
        if (p.Stop != p.From)
            Walk.Place((int)Math.Round(p.From.X + (p.Stop.X - p.From.X) * t), (int)Math.Round(p.From.Y + (p.Stop.Y - p.From.Y) * t), now);
        _chestAction = null;
    }

    private IEnumerable<byte[]> ChestTick(double now)
    {
        if (_chestAction is not { } p || now < p.At) yield break;
        _chestAction = null;
        if (p.Stop != p.From) Walk.Place(p.Stop.X, p.Stop.Y, now);
        foreach (var m in OpenChest(p.Chest)) yield return m;
    }

    // The breakables within an area hit (a slam's, InstanceSessionPoe2.Slams.cs) break.
    private IEnumerable<byte[]> BreakChestsIn((int X, int Y) centre, double radius)
    {
        for (int i = 0; i < _chests.Length; i++)
        {
            var c = _chests[i];
            if (!c.Breakable || c.Opened || Distance((c.GridX, c.GridY), centre) > radius + c.ObjectSize) continue;
            foreach (var m in OpenChest(i)) yield return m;
        }
    }

    // Opens the i-th chest once: 0x1e4 with the player as the opener (the client plays the open clip), its StateMachine
    // and Transitionable as the opened chest's (0x2f9), the list to the caller, then its drops on its cell (0x2f7
    // WorldItems).
    private IEnumerable<byte[]> OpenChest(int i)
    {
        if (_chests[i].Opened || !_openedChests.Add(i)) yield break;
        var closed = _chests[i];
        var chest = _chests[i] = closed.Open();
        _onChests?.Invoke([.. _openedChests.Order()]);
        foreach (var m in ChestOpenedMessages(ChestId(i), closed, chest, PlayerId)) yield return m;
        List<Item> drops = chest.NoLoot ? [] : [.. RollChestDrops(chest)];
        ModsDrops(drops, observationTime);
        // A quest chest's item (wave 102: the Lute Box's Lute), once, and the flags opening it sets.
        if (chest.QuestDrop is { } quest && !HadQuestItem(quest) && _itemTypes.TryGetValue(quest, out var questType))
            drops.Add(Poe2Items.Create(questType, 1));
        foreach (var drop in drops)
        {
            var ground = new WorldItemObjectPoe2(chest.GridX, chest.GridY, drop);
            uint id = _nextItemId++;
            _groundItems[id] = ground;
            yield return InstanceProtocolPoe2.CreateObject(id, InstanceEntities.ObjectTypeHash(WorldItemObjectPoe2.MetadataPath), ground.Blob());
        }
        if (chest.QuestFlags.Count > 0) foreach (var m in SetQuestFlags(chest.QuestFlags)) yield return m;
    }

    /// <summary>The messages that open a chest the client has (<paramref name="closed"/> → <paramref name="opened"/>):
    /// 0x1e4 first, which plays the open clip only while the client's Chest is still closed, then the component updates
    /// (0x2f9) of the StateMachine and the Transitionable when the opening changes them.</summary>
    public static IEnumerable<byte[]> ChestOpenedMessages(uint chestId, ChestObjectPoe2 closed, ChestObjectPoe2 opened, uint openerId)
    {
        yield return ChestObjectPoe2.OpenedMessage(chestId, openerId);
        int machine = opened.ComponentIndex("StateMachine");
        if (machine >= 0 && !opened.States.SequenceEqual(closed.States))
            yield return InstanceProgressionPoe2.ComponentUpdate(chestId, (byte)machine, opened.StateMachineData());
        int transition = opened.ComponentIndex("Transitionable");
        if (transition >= 0 && opened.TransitionState != closed.TransitionState)
            yield return InstanceProgressionPoe2.ComponentUpdate(chestId, (byte)transition, [opened.TransitionState]);
    }

    /// <summary>The level a chest's drops roll at: the area's.</summary>
    private int ChestLevel => _area?.Level ?? (_monsters.Count > 0 ? _monsters[0].Level : 1);

    // A chest's items through the loot tables (Poe2Drops, waves 67/68), at the area level with the chest's rarity (a
    // magic chest guarantees a magic item, a rare one a rare item; 0.2.0g). The count is ours, PoE2-like: Chests.dat's
    // `_6` (urn 1, basket 4, chest 10, strongbox 10-20) read as an item count gave far too much loot (live 2026-11-29), so
    // it is not used for the count. A breakable: one item at BreakableDropPercent, gold at BreakableGoldPercent. A
    // normal chest 1-2 items, a magic one 2-3 (one magic), a rare one 2-4 (one rare); gold at ChestGoldPercent.
    public static int ChestItemCount(ChestObjectPoe2 chest, Random random) =>
        chest.Breakable ? (random.Next(100) < BreakableDropPercent ? 1 : 0)
        : chest.Rarity switch { 1 => random.Next(2, 4), 2 => random.Next(2, 5), _ => random.Next(1, 3) };

    private IEnumerable<Item> RollChestDrops(ChestObjectPoe2 chest)
    {
        var rarity = chest.Breakable ? MonsterRarity.Normal
            : chest.Rarity switch { 1 => MonsterRarity.Magic, 2 => MonsterRarity.Rare, _ => MonsterRarity.Normal };
        var context = new Poe2DropContext(ChestLevel, rarity, Source: Poe2DropSource.Chest);
        int count = ChestItemCount(chest, _random);
        return Poe2Drops.RollItems(new Poe2DropTables(_itemTypes, _gemTable, _modTable), context, count,
            chest.Breakable ? BreakableGoldPercent : ChestGoldPercent, _random);
    }
}
