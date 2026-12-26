namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// In-area transitions (PORTING-POE2.md wave 86): Ogham Manor's stairs, AreaTransition objects whose
/// <see cref="AreaTransitionObjectPoe2.InAreaTarget"/> is the partner transition's cell (World.Poe2InAreaExits). Taken as
/// the exits are (the walk estimate within <see cref="ExitReach"/> of one, once the player has been away from all of
/// them), they put the player at the partner instead of changing area: S→C 0x1dd, the teleport Resurrect at Checkpoint
/// uses. The player then stands within reach of the partner, so it must walk off before any transition is taken again.
/// The client sends a click on the stairs as an interaction (the stair's entity id) and leaves the walk and the arrival to
/// the server (live, 1.0.0c).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The in-area transitions the player took, as (from, to) cells, for the log and tests.</summary>
    public IReadOnlyList<((int X, int Y) From, (int X, int Y) To)> InAreaTaken { get { lock (_lock) return [.. _inAreaTaken]; } }

    private readonly List<((int X, int Y), (int X, int Y))> _inAreaTaken = [];

    // Use the server's exit position. An object click is a single walk, never a remote teleport.
    // ExitTick handles proximity and rearming exactly as for walking onto the same stair.
    private IReadOnlyList<byte[]>? UseOnStair(UseSkillPoe2 use, double now)
    {
        if (use.SkillId is not (InstanceNpcsPoe2.InteractSkillId or ClickMoveSkill)
            || use.TargetId is not uint target) return null;
        long i = (long)target - ExitId(0);
        if (i < 0 || i >= _exits.Count || _exits[(int)i] is not { Lift: null, InAreaTarget: not null } stair)
            return null;
        if (LeavingTo is not null) return [];
        var goal = ExitTrigger(stair);
        var orders = ClickMove(goal.X, goal.Y, now, absoluteCell: true);
        _clickHeld = false;
        return orders;
    }

    private (int X, int Y) GroundLanding((int X, int Y) target) =>
        _walkArea?.Landing(target, _playerWalkable) ?? target;

    private (int X, int Y) LandingCell((int X, int Y) target)
    {
        var partner = _exits.FirstOrDefault(e => e.GridX == target.X && e.GridY == target.Y);
        return GroundLanding(partner is null ? target : ExitTrigger(partner));
    }

    // Takes an in-area transition to `target` (the partner's cell): the player at the partner's trigger cell (its own
    // cell, or the nearest walkable one), its actions ended.
    private IReadOnlyList<byte[]> TakeInAreaTransition((int X, int Y) target, double now)
    {
        var from = Walk.Cell(now);
        var stop = EndActionsForTeleport(now);
        var (x, y) = LandingCell(target);
        Walk.Place(x, y, now);
        (_exitsOpen, _arrivedAt, _walkedHere, _stoodHere) = (null, null, false, false);
        _inAreaTaken.Add((from, (x, y)));
        return [.. stop, InstanceMovementPoe2.Teleport(PlayerId, x, y)];
    }

    // The player's actions end before the server puts it elsewhere in the area (0x1dd): what it was walking to, its hold,
    // and a dodge roll, whose next tick would put the walk estimate back on the old floor. Returns the stop (0x64) to send
    // before the 0x1dd when the player is walking: the client keeps its stored direction through the position set and would
    // walk on from the new cell while the server has it standing there (live: off the landing into the manor's stairwell).
    private IReadOnlyList<byte[]> EndActionsForTeleport(double now)
    {
        bool walking = Walk.Walking || _clickPath is not null;
        CancelAttack(now);
        CancelPickup(now);
        CancelTalk(now);
        CancelChestAction(now);
        CancelPortalWalk(now);
        EndRollForSprint(now);
        (_approach, _held) = (null, null);
        (_clickPath, _clickHeld) = (null, false);
        if (!walking) return [];
        var (x, y) = Walk.Turn(0, 0, now);
        return [InstanceMovementPoe2.DirectionMoveEcho(PlayerId, 0, 0, x, y)];
    }
}
