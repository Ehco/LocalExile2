using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The dodge roll (PORTING-POE2.md, "Dodge roll"; static RE of Steam build 26744644). In lockstep the client starts no
/// action by itself: the roll plays only from the server's S→C 0x1c8 for the roll's skill (Actor handler 0x142159130 →
/// StartAction 0x141e4d4d0), so the server answers the roll's 0x1a5 with it: the player's cell as the from-cell, the
/// cell the client aimed at (its use's cell, relative to the player) as the target.
/// <list type="bullet">
/// <item>The roll's action (DodgeRoll, vtable 0x14343d450, OnStartAction 0x141ab5b40) takes its length from
/// dodge_roll_travel_distance × √(1 + movement_velocity_+permyriad / 10000) (0x141ab6890, the action's stats through
/// 0x141980e30: the skill record's stats over the player's). Without a travel distance the movement controller logs
/// "Trying to do pathfinding action movement with base travel distance &lt;= 0" and does not move (0x141b9abc4), so the
/// skill record now carries it (<see cref="Poe2StartingSkills"/>).</item>
/// <item>The direction (0x141b9a610): the Actor's direction walk (+0x400/+0x404, the 0x64 echo's) when there is one,
/// else from the player's cell towards the 0x1c8's target cell (action +0x150). The end cell (0x141b9ba60) is the
/// from-cell plus max(distance, 10) cells that way, then the pathfinder's last node (0x141edeb10): a roll against a wall
/// goes round it or along it, so the estimate walks the same path (<see cref="Poe2Pathfinder"/>).</item>
/// <item>The speed (0x141b9bfe0): the distance left over the clip's time left; every roll clip (dodge_*_01,
/// BaseDodgeRoll OneRig.amd) is 1000 ms with 500 units (46 cells) of root motion.</item>
/// <item>Re-aims (0x1a8 while Space is held) change nothing: the action's vtable +0x128 is the no-op 0x14010c9b0.</item>
/// <item>A direction move never cancels it (0x141e5e388) and a Move is refused while it plays (0x141e4d5e7).</item>
/// </list>
/// The walk estimate follows the roll, including turns from directional movement, without adding walking speed.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Stats keys (Stats.datc64 row + 1): dodge_roll_base_travel_distance (row 17788) and
    /// dodge_roll_travel_distance (row 22521), which the client's stat calculator sums from the base, the
    /// "if (not) dodge rolled recently" parts and the "while surrounded" part (0x1423c0870).</summary>
    public static uint DodgeRollBaseTravelDistanceStat => Poe2Build.Is100 ? Poe2Build.Stat(0x444bu) : 0x457du;
    public static uint DodgeRollTravelDistanceStat => Poe2Build.Is100 ? Poe2Build.Stat(0x56ffu) : 0x57fau;

    /// <summary>The roll's base travel distance in grid cells: GrantedEffectStatSets 1634 DodgeRollPlayer, ConstantStats
    /// dodge_roll_base_travel_distance = 46 (the clips' 500 units of root motion).</summary>
    public const int DodgeRollBaseTravelDistance = 46;

    /// <summary>The shortest roll in cells (0x141b9ba60 takes max(distance, 10.0)).</summary>
    public const double DodgeRollMinimumDistance = 10;

    /// <summary>How long the roll moves, in seconds: the clip's length (every dodge_*_01 clip is 1000 ms; GrantedEffects
    /// 25 has action_attack_or_cast_time_uses_animation_length).</summary>
    public const double DodgeRollSeconds = 1.0;

    /// <summary>How long a roll's 0x1c8 may wait in the Actor's queued slot (+0x248) behind the action in progress before
    /// the client drops it: the roll's action_allowed_queue_time_override_ms = 100 (DodgeRollPlayer ConstantStats; read
    /// at 0x141e4efc5).</summary>
    public const double DodgeRollQueueSeconds = 0.1;

    /// <summary>The roll's stats in its skill record: its base and final travel distance.</summary>
    public static IReadOnlyList<(uint Key, int Value)> DodgeRollRecordStats { get; } =
        [(DodgeRollBaseTravelDistanceStat, DodgeRollBaseTravelDistance), (DodgeRollTravelDistanceStat, DodgeRollBaseTravelDistance)];

    // The current segment of the roll. Direction changes can spend only the remaining distance and time.
    // Launch stays fixed so alternating keys cannot turn a roll all the way around.
    private sealed record DodgeRollMove((int X, int Y) From, (int X, int Y) To, double Start, double End,
        double Distance, (double X, double Y)? Launch, IReadOnlyList<(int X, int Y)> Path, double Turn = 0);

    private DodgeRollMove? _roll;

    /// <summary>Whether the player is rolling at <paramref name="now"/>.</summary>
    public bool Rolling(double now) { lock (_lock) return _roll is { } r && now < r.End; }

    /// <summary>Where the roll in progress ends, null when none.</summary>
    public (int X, int Y)? RollEnd { get { lock (_lock) return _roll?.To; } }

    // The client's distance (0x141ab6890): the travel distance × √(1 + movement_velocity_+permyriad / 10000), cut to an
    // int (cvttss2si), with the sprint's increase when the server sent it; at least 10 cells (0x141b9ba60).
    private double RollDistance(int travel)
    {
        int permyriad = MovementPermyriad + (_sprinting ? SprintMovementPercent * 100 : 0);
        int distance = (int)(MathF.Sqrt(Math.Max(0, permyriad / 10000f + 1)) * travel);
        return Math.Max(distance, DodgeRollMinimumDistance);
    }

    // The roll's 0x1a5 (no target object; the cell is relative to the player): its 0x1c8, and the walk estimate follows
    // the roll. Null for any other use.
    private IReadOnlyList<byte[]>? UseDodgeRoll(UseSkillPoe2 use, double now)
    {
        if (use.SkillId != Poe2StartingSkills.DodgeRollId || use.TargetId is not null) return null;
        if (_player.Skills?.Any(s => s.Id == use.SkillId) != true) return null;
        // A roll pressed during a roll would wait in the queued slot and be dropped after 100 ms: only one pressed in the
        // last 100 ms of the roll plays. The client cuts the roll in progress when it reads the 0x1c8 and stands at its
        // from-cell, so the new roll starts now, from where the player is: the first one's end cell made the player jump.
        if (_roll is { } rolling && now < rolling.End - DodgeRollQueueSeconds) return [];
        var from = Walk.Cell(now);
        // The roll replaces the action in progress (a new 0x1c8 restarts the Actor's action, StartAction 0x141e4d4d0).
        CancelAttack(now);
        _approach = null;
        _attackFreeAt = Math.Min(_attackFreeAt, now);
        (int X, int Y) target = (from.X + use.X, from.Y + use.Y);
        // The direction: the direction walk when the player walks one, else towards the aimed cell, else the facing.
        var walk = Walk.Direction;
        (double X, double Y) way = Walk.Walking ? walk
            : (use.X, use.Y) != (0, 0) ? (use.X, use.Y)
            : _actionFacing;
        double length = Math.Sqrt(way.X * way.X + way.Y * way.Y);
        IReadOnlyList<(int X, int Y)> path = [from];
        var (baseTravel, travel) = RollTravel(from, now);
        double distance = RollDistance(travel);
        if (length > 0)
        {
            path = RollPath(from, (way.X / length, way.Y / length), distance);
            _actionFacing = ((int)Math.Round(way.X / length * 100), (int)Math.Round(way.Y / length * 100));
        }
        _lastTravel = now;
        _roll = new DodgeRollMove(from, path[^1], now, now + DodgeRollSeconds, distance,
            Walk.Walking && EightWay(walk.X, walk.Y) ? walk : null, path);
        Walk.SetCell(from.X, from.Y, now);
        Walk.PauseUntil(_roll.End);
        _rolledAt = now;
        return [.. RollRecord(baseTravel, travel), InstanceSkillsPoe2.ActionStarted(PlayerId, from.X, from.Y, target.X, target.Y, use.SkillId, use.Flags)];
    }

    // The way a roll goes: the client's own path search (0x141edeb10) from the player to the cell the distance ends at,
    // followed for at most the distance (0x141b9bfe0 spends the distance, whatever the path's length). Without the area's
    // walk values: the straight line up to the first wall.
    private IReadOnlyList<(int X, int Y)> RollPath((int X, int Y) from, (double X, double Y) unit, double distance)
    {
        (int X, int Y) end = (from.X + (int)Math.Round(unit.X * distance), from.Y + (int)Math.Round(unit.Y * distance));
        if (_walkArea is not { } area) return [from, RollReach(from, unit, distance)];
        if (TraceRoll(from, end) == end) return [from, end];
        // The walk estimate's own obstacles (closed quest gates, checkpoints) are walls here too.
        var ground = _playerWalkable is { } open
            ? new Poe2Pathfinder.Area(area.Width, area.Height, (x, y) => open(x, y) ? area.Walk(x, y) : 0, area.LargestBody) : area;
        var body = Poe2ClientReach.Player;
        var found = Poe2Pathfinder.Find(ground, from, end, 0, body.Size, monster: false,
            fallback: (a, s, g, size, bodySize, bodies, coarse) => Poe2Pathfinder.Older(a, s, g, size, bodySize, bodies, coarse, -1));
        var path = new List<(int X, int Y)> { from };
        double left = distance;
        foreach (var next in found.Waypoints)
        {
            var at = path[^1];
            double step = Length(at, next);
            if (step == 0) continue;
            if (step > left)
            {
                path.Add(Along(at, next, left / step));
                break;
            }
            path.Add(next);
            left -= step;
        }
        return path;
    }

    private static double Length((int X, int Y) a, (int X, int Y) b) =>
        Math.Sqrt((double)(b.X - a.X) * (b.X - a.X) + (double)(b.Y - a.Y) * (b.Y - a.Y));

    private static (int X, int Y) Along((int X, int Y) a, (int X, int Y) b, double t) =>
        ((int)Math.Round(a.X + (b.X - a.X) * t), (int)Math.Round(a.Y + (b.Y - a.Y) * t));

    // Check the actual rounded line used by RollCell, including both sides of a diagonal corner. When a wall
    // shortens it, the new endpoint may change the slope, so check the shorter line too.
    private (int X, int Y) RollReach((int X, int Y) from, (double X, double Y) unit, double distance)
    {
        (int X, int Y) end = (from.X + (int)Math.Round(unit.X * distance), from.Y + (int)Math.Round(unit.Y * distance));
        while (true)
        {
            var reached = TraceRoll(from, end);
            if (reached == end) return end;
            end = reached;
        }
    }

    private (int X, int Y) TraceRoll((int X, int Y) from, (int X, int Y) end)
    {
        if (_playerWalkable is not { } open) return end;
        int dx = end.X - from.X, dy = end.Y - from.Y;
        int sx = Math.Sign(dx), sy = Math.Sign(dy), w = Math.Abs(dx), h = Math.Abs(dy);
        var p = from;
        while (p != end)
        {
            // Compare the next half-cell boundary crossing times without dividing by zero on axis-aligned rolls.
            int tx = (2 * Math.Abs(p.X - from.X) + 1) * h;
            int ty = (2 * Math.Abs(p.Y - from.Y) + 1) * w;
            int x = tx <= ty ? p.X + sx : p.X, y = ty <= tx ? p.Y + sy : p.Y;
            if (!open(x, y) || tx == ty && (!open(x, p.Y) || !open(p.X, y))) break;
            p = (x, y);
        }
        return p;
    }

    private (int X, int Y) RollCell(DodgeRollMove r, double now)
    {
        double t = r.End <= r.Start ? 1 : Math.Clamp((now - r.Start) / (r.End - r.Start), 0, 1);
        double length = 0;
        for (int i = 1; i < r.Path.Count; i++) length += Length(r.Path[i - 1], r.Path[i]);
        // The speed is the distance over the time, so a path a wall cuts short is walked to its end sooner.
        double gone = length >= r.Distance - 1 ? length * t : Math.Min(length, r.Distance * t);
        for (int i = 1; i < r.Path.Count; i++)
        {
            double step = Length(r.Path[i - 1], r.Path[i]);
            if (gone <= step) return step == 0 ? r.Path[i] : Along(r.Path[i - 1], r.Path[i], gone / step);
            gone -= step;
        }
        return r.To;
    }

    // Moves the walk estimate along the roll (first thing in each message and frame); at its end the player stands at its
    // end cell and walks on in the stored direction from then. A dead player's roll stops where it is.
    private void RollTick(double now)
    {
        if (_roll is { } r)
        {
            if (_playerLife <= 0)
            {
                var at = RollCell(r, now);
                Walk.SetCell(at.X, at.Y, now);
                Walk.PauseUntil(now);
                _roll = null;
                return;
            }
            if (now < r.End)
            {
                var cell = RollCell(r, now);
                Walk.SetCell(cell.X, cell.Y, now);
                Walk.PauseUntil(r.End);
                return;
            }
            Walk.SetCell(r.To.X, r.To.Y, r.End);
            _roll = null;
        }
    }

    // A direction move while rolling: the client keeps the roll whatever the direction (0x141e5e388: no cancel for the
    // DodgeRoll action type 0xed4c) and walks the stored direction once it ends.
    private bool RollKeepsMove(double now) => _roll is { } r && now < r.End;

    // Direction packets do not name an input device. Recognise the axis/diagonal directions of WASD; leave a
    // stationary cursor launch, mouse re-aims, releases and reversals alone. The regular direction echo still
    // carries the full input for after the roll. The 30 degree limit is a tuning choice for the server estimate.
    private static bool EightWay(double x, double y) => x == 0 || y == 0 || Math.Abs(x) == Math.Abs(y);

    private void MoveDuringRoll(InstanceMovementPoe2.DirectionMove move, double now)
    {
        if (_roll is not { } r || now < r.Start || now >= r.End) return;
        var here = Walk.Cell(now);
        var from = here;
        // An optional client cell may correct our estimate, but must not skip a wall or a closed gate.
        if ((move.X != 0 || move.Y != 0) && Math.Abs((long)move.X - here.X) <= r.Distance + 1
            && Math.Abs((long)move.Y - here.Y) <= r.Distance + 1 && TraceRoll(here, (move.X, move.Y)) == (move.X, move.Y))
            from = (move.X, move.Y);
        double turn = r.Turn;
        if (r.Launch is { } launch && !move.IsStop && EightWay(move.Dx, move.Dy))
        {
            double dot = launch.X * move.Dx + launch.Y * move.Dy;
            double cross = launch.X * move.Dy - launch.Y * move.Dx;
            if (dot >= 0) turn = Math.Clamp(Math.Atan2(cross, dot), -Math.PI / 6, Math.PI / 6);
        }
        if (turn == r.Turn && from == here) return;
        double dx = from.X - r.From.X, dy = from.Y - r.From.Y;
        double left = Math.Max(0, Math.Min(r.Distance - Math.Sqrt(dx * dx + dy * dy),
            r.Distance * (r.End - now) / (r.End - r.Start)));
        IReadOnlyList<(int X, int Y)> path;
        if (turn != r.Turn && r.Launch is { } direction)
        {
            var (sin, cos) = Math.SinCos(turn);
            path = RollPath(from, (direction.X * cos - direction.Y * sin, direction.Y * cos + direction.X * sin), left);
        }
        else if (TraceRoll(from, r.To) == r.To) path = [from, r.To];
        else return;   // keep the checked path if a correction would cross a wall
        _roll = r with { From = from, To = path[^1], Path = path, Start = now, Turn = turn, Distance = left };
        Walk.SetCell(from.X, from.Y, now);
        Walk.PauseUntil(r.End);
    }

    // The sprint starting at the roll's sprint_start (InstanceSessionPoe2.Sprint.cs): the roll's movement ends there and
    // the walk goes on in the direction at the sprint's speed (our model, see PORTING-POE2.md "Dodge roll").
    private void EndRollForSprint(double now)
    {
        if (_roll is not { } r || now >= r.End) return;
        RollTick(now);
        _roll = null;
        Walk.PauseUntil(now);
    }
}
