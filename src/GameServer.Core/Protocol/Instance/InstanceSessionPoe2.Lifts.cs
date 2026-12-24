namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// In-area lifts (<see cref="InAreaLiftPoe2"/>): Ogham Manor's, the only way to Count Geonor's arena.
/// <list type="bullet">
/// <item>A click (C→S 0x1a5 with the lift as target) is echoed (0x1c8) as an NPC's or a chest's, and the player walks into
/// <see cref="InAreaLiftPoe2.Reach"/>. The client then plays the interaction and moves the lift itself.</item>
/// <item><see cref="InAreaLiftPoe2.RideSeconds"/> after the player gets there, it is put at the other end's telepad
/// (0x1dd), as the stairs do (<see cref="TakeInAreaTransition"/>).</item>
/// <item>Then the player's interaction with the <c>…End</c> object there (0x1c8) plays the walk out of the lift.</item>
/// </list>
/// From the click to the teleport, moves and uses are not answered: the client asks for them but plays the action on, and
/// a lift that went without its teleport leaves the player below the floor (live).
/// Walking near a lift does nothing: <see cref="ExitTick"/> leaves it out.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    // The ride in progress: the player walks to Stop and is at the other end at At.
    private sealed record PendingLift(int Exit, UseSkillPoe2 Use, (int X, int Y) Stop, double At);

    private PendingLift? _lift;

    private bool RidingLift => _lift is not null;

    // The entity id of each lift's exit object, by the lift's place among the exits.
    private readonly Dictionary<int, uint> _liftExitIds = [];

    // After InitLoot, which starts the ids given out from then on.
    private void InitLifts()
    {
        for (int i = 0; i < _exits.Count; i++)
            if (_exits[i].Lift?.Exit is not null) _liftExitIds[i] = NewObjectId();
    }

    private IEnumerable<byte[]> LiftExitMessages() => _liftExitIds.Select(e => (Id: e.Value, Object: _exits[e.Key].Lift!.Exit!))
        .Select(e => InstanceProtocolPoe2.CreateObject(e.Id, InstanceEntities.ObjectTypeHash(e.Object.TypePath), e.Object.Blob()));

    // C→S 0x1a5 on a lift. Null when the target is none (the other handlers take the use).
    private IReadOnlyList<byte[]>? UseOnLift(UseSkillPoe2 use, double now)
    {
        long i = use.TargetId is uint target ? (long)target - ExitId(0) : -1;
        if (i < 0 || i >= _exits.Count || _exits[(int)i] is not { Lift: { } lift, InAreaTarget: not null } exit) return null;
        if (LeavingTo is not null || _playerLife <= 0) return [];
        CancelAttack(now);
        CancelPickup(now);
        CancelTalk(now);
        CancelChestAction(now);
        CancelPortalWalk(now);
        _held = null;
        var from = Walk.Cell(now);
        Walk.Place(from.X, from.Y, now);   // a direction still held walks no further
        double dx = exit.GridX - from.X, dy = exit.GridY - from.Y, distance = Math.Sqrt(dx * dx + dy * dy);
        double walk = Math.Max(0, distance - lift.Reach);
        var stop = walk <= 0 ? from : ((int)Math.Round(from.X + dx * walk / distance), (int)Math.Round(from.Y + dy * walk / distance));
        _lift = new((int)i, use, stop, now + walk / _walkSpeed + lift.RideSeconds);
        return [InstanceSkillsPoe2.ActionStarted(PlayerId, from.X, from.Y, exit.GridX, exit.GridY, use.SkillId, use.Flags, use.TargetId)];
    }

    private IEnumerable<byte[]> LiftTick(double now)
    {
        if (_playerLife <= 0) _lift = null;
        if (_lift is not { } p || now < p.At) yield break;
        _lift = null;
        Walk.Place(p.Stop.X, p.Stop.Y, now);
        foreach (var message in TakeInAreaTransition(_exits[p.Exit].InAreaTarget!.Value, now)) yield return message;
        if (!_liftExitIds.TryGetValue(p.Exit, out uint exitId)) yield break;
        var exit = _exits[p.Exit].Lift!.Exit!;
        var (x, y) = Walk.Cell(now);
        yield return InstanceSkillsPoe2.ActionStarted(PlayerId, x, y, exit.GridX, exit.GridY, p.Use.SkillId, p.Use.Flags, exitId);
    }
}
