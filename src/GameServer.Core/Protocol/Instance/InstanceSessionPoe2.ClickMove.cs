using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    public const uint ClickMoveSkill = ActorSkillsPoe2.BasicActionFlag | MoveActionId;
    private bool _clickHeld;
    private (int X, int Y) _lastClickEcho;
    private bool _echoReachesWaypoint;
    private Queue<(int X, int Y)>? _clickPath;

    // Ground uses and 0x1a8 give offsets. The other cursor updates name absolute cells.
    // Release ends retargeting, but a short click still walks all the way to the destination.
    private IReadOnlyList<byte[]> ClickMove(int x, int y, double now, bool absoluteCell = false)
    {
        var from = Walk.Cell(now);
        long dx = absoluteCell ? (long)x - from.X : x, dy = absoluteCell ? (long)y - from.Y : y;
        if (Math.Abs(dx) > 512 || Math.Abs(dy) > 512) return [];
        var goal = (X: from.X + (int)dx, Y: from.Y + (int)dy);
        IReadOnlyList<(int X, int Y)> path = [goal];
        if (_walkArea is { } area)
        {
            var ground = _playerWalkable is { } open
                ? new Poe2Pathfinder.Area(area.Width, area.Height, (a, b) => open(a, b) ? area.Walk(a, b) : 0, area.LargestBody)
                : area;
            path = Poe2Pathfinder.Find(ground, from, goal, 0, Poe2ClientReach.Player.Size, monster: false).Waypoints;
        }
        _clickHeld = true;
        var legs = path.SkipWhile(p => p == from);
        if (Walk.Walking && _clickPath is not null && _clickPath.SequenceEqual(legs)) return [];
        PrepareMove((int)dx, (int)dy, now);
        _clickPath = new(legs);
        return [NextClickLeg(now)];
    }

    private byte[] NextClickLeg(double now)
    {
        var from = Walk.Cell(now);
        if (_clickPath is null || !_clickPath.TryPeek(out var next)) return StopClickMove(now);
        Walk.WalkTo(next.X, next.Y, now);
        return ClickEcho(from, next);
    }

    // The client paths to cell + floor(direction * 0.092). A full-length direction
    // overshoots a short leg and can put the client's aim behind a wall at a turn.
    private byte[] ClickEcho((int X, int Y) at, (int X, int Y) next)
    {
        _lastClickEcho = at;
        int dx = next.X - at.X, dy = next.Y - at.Y;
        double length = Math.Sqrt((double)dx * dx + (double)dy * dy);
        int reach = (int)(MonsterWalk.DirectionLength * MonsterWalk.UnitsToCells);
        _echoReachesWaypoint = length <= reach;
        int Component(int delta)
        {
            const double scale = MonsterWalk.UnitsToCells;
            if (_echoReachesWaypoint) return (int)Math.Ceiling(delta / scale);
            // The client floors, so a tiny negative component can aim one cell
            // into a wall. Round the projected cell before encoding the vector.
            double units = delta * MonsterWalk.DirectionLength / length;
            int cell = (int)Math.Round(delta * reach / length);
            int raw = (int)Math.Round(units);
            return Math.Floor(raw * scale) == cell ? raw : (int)Math.Ceiling(cell / scale);
        }
        return InstanceMovementPoe2.DirectionMoveEcho(PlayerId, Component(dx), Component(dy), at.X, at.Y);
    }

    private byte[]? ClickMoveTick(double now)
    {
        if (_playerLife <= 0) return StopClickMove(now);
        var at = Walk.Cell(now);
        if (Walk.Walking)
        {
            // Refresh a long leg before the client's short directional target runs out.
            // Never repeat a stationary order during a pause or a blocked step.
            var next = _clickPath!.Peek();
            int dx = at.X - _lastClickEcho.X, dy = at.Y - _lastClickEcho.Y;
            return !_echoReachesWaypoint && at != next && dx * dx + dy * dy >= 64 ? ClickEcho(at, next) : null;
        }
        // A new obstruction can stop a leg short. Never skip across it to the following leg.
        if (_clickPath!.Dequeue() != at) return StopClickMove(now);
        return NextClickLeg(now);
    }

    private byte[] StopClickMove(double now)
    {
        _clickPath = null;
        var at = Walk.Turn(0, 0, now);
        return InstanceMovementPoe2.DirectionMoveEcho(PlayerId, 0, 0, at.X, at.Y);
    }
}
