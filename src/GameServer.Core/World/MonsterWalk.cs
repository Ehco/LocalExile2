namespace GameServer.Core.World;

/// <summary>
/// The server's estimate of a monster (or minion) the client walks from direction moves (S→C 0x64), and the moves that
/// keep the client on it (PORTING-POE2.md, "Monster positions"). The client walks the object (wave 85: as a Move action
/// to a point 16.6 cells ahead, which its pathfinder routes round other bodies and starts again from where it got to,
/// 0x141e5e000) along the last
/// direction at its own speed until a stop; a 0x64 whose cell is under 46 cells from where the client has the object
/// does not put it there but turns it towards a point 180 units (16.6 cells) ahead of that cell on the sent direction
/// (world handler 0x142159271 on Steam build 26744644, with patch_position.py), so a move sent again with the server's
/// current cell pulls a client that drifted off the line back onto it without a snap. So, while walking, the move is sent
/// again every <see cref="CorrectionSeconds"/>, not only when the direction changes, and the estimate keeps a fractional
/// position (each re-plan rounding to whole cells walked it off the client's by up to half a cell).
/// </summary>
public sealed class MonsterWalk
{
    /// <summary>The length of a sent direction (the client's own, wave 12).</summary>
    public const int DirectionLength = 180;

    /// <summary>A walking object's move is sent again at least this often (seconds), to correct the client's.</summary>
    public const double CorrectionSeconds = 0.25;

    /// <summary>A change of direction smaller than this (summed over both axes) is not sent before the correction is due.</summary>
    public const int TurnThreshold = 12;

    /// <summary>A direction move or a stop (0, 0) for the S→C 0x64, from the cell (X, Y).</summary>
    public readonly record struct Order(int Dx, int Dy, int X, int Y)
    {
        public bool IsStop => Dx == 0 && Dy == 0;
    }

    private double _fromX, _fromY;
    private double _lastSent = double.NegativeInfinity;

    public MonsterWalk(int x, int y, double speed)
    {
        (_fromX, _fromY, To, Speed) = (x, y, (x, y), speed);
    }

    /// <summary>Cells per second.</summary>
    public double Speed { get; set; }

    /// <summary>The leg in progress: from the position at Start to To at Arrive.</summary>
    public (int X, int Y) To { get; private set; }
    public double Start { get; private set; }
    public double Arrive { get; private set; }

    /// <summary>Told to walk in a direction, not yet to stop.</summary>
    public bool Walking { get; private set; }
    public (int X, int Y) Direction { get; private set; }

    /// <summary>How the client turns a direction into the Move's aim: Actor own cell + floor(direction × 0.092)
    /// (0x1421a36c0, constant 0x143622a04, floor 0x140168860): 180 units is 16 cells.</summary>
    public const float UnitsToCells = 0.092f;

    /// <summary>The client's re-path timer for an object without a Player component (Actor +0x3dc, set to 0.25 s by
    /// 0x141e50b10, 0x141e50c3a: 0x143622afc): it aims the Move again from where the object got to.</summary>
    public const double RepathSeconds = 0.25;

    /// <summary>
    /// The client's own path search for this object, when set (PORTING-POE2.md, "The client's monster path search"):
    /// given the time, the cell it walks from and the Move's aim, the waypoints the client walks (start first; empty: it
    /// stands). With it, a walking estimate is the client's walk: every direction move the server sends re-paths at
    /// once from the object's cell to cell + the direction (<see cref="UnitsToCells"/>), and again every
    /// <see cref="RepathSeconds"/> from where it got to; between, it walks the path's waypoints at <see cref="Speed"/>
    /// and stands at a path's end (a short path, round a wall or a body). The server's leg (<see cref="To"/>,
    /// <see cref="Arrive"/>) stays its own plan: when the stop goes out the estimate stands where the client's walk got to.
    /// </summary>
    public Func<double, (int X, int Y), (int X, int Y), IReadOnlyList<(int X, int Y)>>? ClientPath { get; set; }

    // The client's walk since the last direction move: each re-path's time, position, path and speed.
    private readonly record struct Plan(double T, double X, double Y, IReadOnlyList<(int X, int Y)> Path, double Speed);
    private readonly List<Plan> _plans = [];

    private bool Simulating => _plans.Count > 0;

    private static (int X, int Y) CellOf(double x, double y) => ((int)Math.Round(x), (int)Math.Round(y));

    // The client's aim from its cell: the direction turned into cells.
    private (int X, int Y) AimFrom((int X, int Y) cell) =>
        (cell.X + (int)MathF.Floor(Direction.X * UnitsToCells), cell.Y + (int)MathF.Floor(Direction.Y * UnitsToCells));

    private Plan PlanAt(double t, double x, double y)
    {
        var cell = CellOf(x, y);
        return new(t, x, y, ClientPath!(t, cell, AimFrom(cell)), Speed);
    }

    // Starts the client's walk again from (x, y) at `now` (a direction move went out, or the object was put elsewhere).
    private void Replan(double x, double y, double now)
    {
        _plans.Clear();
        if (ClientPath is not null && Walking && Direction != (0, 0)) _plans.Add(PlanAt(now, x, y));
    }

    // Where a plan's walk has the object `dt` seconds on: along its waypoints at its speed, standing at the last.
    private static (double X, double Y) Along(Plan plan, double dt)
    {
        double left = Math.Max(0, dt) * plan.Speed, x = plan.X, y = plan.Y;
        for (int k = 1; k < plan.Path.Count; k++)
        {
            var (wx, wy) = plan.Path[k];
            double sx = wx - x, sy = wy - y, seg = Math.Sqrt(sx * sx + sy * sy);
            if (left <= seg) return seg <= 0 ? (x, y) : (x + sx * left / seg, y + sy * left / seg);
            left -= seg;
            (x, y) = (wx, wy);
        }
        return (x, y);
    }

    // The client's walk at `now`: the re-paths due by then are made (lazily, once each), then the last one walked on.
    private (double X, double Y) Simulated(double now)
    {
        while (now >= _plans[^1].T + RepathSeconds)
        {
            var last = _plans[^1];
            double t = last.T + RepathSeconds;
            var (x, y) = Along(last, RepathSeconds);
            _plans.Add(PlanAt(t, x, y));
        }
        for (int k = _plans.Count - 1; k >= 0; k--)
            if (_plans[k].T <= now) return Along(_plans[k], now - _plans[k].T);
        return (_plans[0].X, _plans[0].Y);
    }

    /// <summary>Where the estimate has the object at <paramref name="now"/>, in fractional cells.</summary>
    public (double X, double Y) Position(double now)
    {
        if (Walking && Simulating) return Simulated(now);
        if (now >= Arrive || Arrive <= Start) return (To.X, To.Y);
        double t = Math.Max(0, (now - Start) / (Arrive - Start));
        return (_fromX + (To.X - _fromX) * t, _fromY + (To.Y - _fromY) * t);
    }

    /// <summary>The cell the estimate has the object on at <paramref name="now"/>.</summary>
    public (int X, int Y) Cell(double now)
    {
        var (x, y) = Position(now);
        return ((int)Math.Round(x), (int)Math.Round(y));
    }

    /// <summary>Moves the timers on by <paramref name="seconds"/> (the client was paused).</summary>
    public void Shift(double seconds)
    {
        (Start, Arrive, _lastSent) = (Start + seconds, Arrive + seconds, _lastSent + seconds);
        for (int k = 0; k < _plans.Count; k++) _plans[k] = _plans[k] with { T = _plans[k].T + seconds };
    }

    // Where Drift was last brought up to date.
    private (double X, double Y)? _driftAt;

    /// <summary>How far (cells) the client's object may be from the estimate, as far as the server can tell (wave 85):
    /// a share of every cell walked since the last hard set (<see cref="MonsterCrowd.SpeedTolerance"/>: a correction
    /// bends the client back onto the line but does not fix a lag along it) and every push of the estimate
    /// (<see cref="Displace"/>). <see cref="Synced"/> clears it.</summary>
    public double Drift { get; private set; }

    // Adds the walk since the last update to Drift.
    private void TrackDrift(double now)
    {
        var p = Position(now);
        if (_driftAt is { } last)
            Drift += Math.Sqrt((p.X - last.X) * (p.X - last.X) + (p.Y - last.Y) * (p.Y - last.Y)) * MonsterCrowd.SpeedTolerance;
        _driftAt = p;
    }

    /// <summary>The client was put on the estimate (a teleport, a create): no drift.</summary>
    public void Synced(double now) => (Drift, _driftAt) = (0, Position(now));

    /// <summary>Puts the estimate at <paramref name="position"/> at <paramref name="now"/> without a message (the client's
    /// own collision put the object there), still walking on to the leg's end at the same speed; the push adds to
    /// <see cref="Drift"/>.</summary>
    public void Displace((double X, double Y) position, double now)
    {
        TrackDrift(now);
        var (x, y) = Position(now);
        Drift += Math.Sqrt((position.X - x) * (position.X - x) + (position.Y - y) * (position.Y - y));
        _driftAt = position;
        if (!Walking || now >= Arrive)
        {
            var cell = ((int)Math.Round(position.X), (int)Math.Round(position.Y));
            (_fromX, _fromY, To, Start, Arrive) = (position.X, position.Y, cell, now, now);
            if (Simulating) Replan(position.X, position.Y, now);
            return;
        }
        double dx = To.X - position.X, dy = To.Y - position.Y;
        (_fromX, _fromY, Start, Arrive) = (position.X, position.Y, now, now + Math.Sqrt(dx * dx + dy * dy) / Math.Max(0.1, Speed));
        if (Simulating) Replan(position.X, position.Y, now);
    }

    /// <summary>
    /// Puts the estimate where the client shows the object (<paramref name="cell"/>, from a C→S 0x1a5 that names it as
    /// its target: the builder 0x14211ef20, called from 0x14211ee50, writes the object's own grid cell
    /// <c>[entity +0x98] +0x444</c>), without a message: the client is already there. A walking estimate goes on from
    /// that cell to the leg's end at the same speed, so the next correction is sent from the client's own cell and bends
    /// nothing. The client's own position clears <see cref="Drift"/>.
    /// </summary>
    public void Anchor((int X, int Y) cell, double now)
    {
        var (x, y) = ((double)cell.X, (double)cell.Y);
        if (Walking && now < Arrive)
        {
            double dx = To.X - x, dy = To.Y - y;
            (_fromX, _fromY, Start, Arrive) = (x, y, now, now + Math.Sqrt(dx * dx + dy * dy) / Math.Max(0.1, Speed));
        }
        else (_fromX, _fromY, To, Start, Arrive) = (x, y, cell, now, now);
        if (Simulating) Replan(x, y, now);
        (Drift, _driftAt) = (0, (x, y));
    }

    /// <summary>Moves the estimate in a straight line from where it is at <paramref name="now"/> to <paramref name="cell"/>,
    /// arriving at <paramref name="arrive"/>, walking nowhere (no message: the client's own action moves the object, a
    /// boss's leap: <see cref="Protocol.Instance.BossBodyMovesPoe2"/>).</summary>
    public void Glide((int X, int Y) cell, double now, double arrive)
    {
        TrackDrift(now);
        var (x, y) = Position(now);
        (_fromX, _fromY, To, Start, Arrive, Walking) = (x, y, cell, now, Math.Max(now, arrive), false);
        _plans.Clear();
        _driftAt = (x, y);
    }

    /// <summary>Puts the estimate on <paramref name="cell"/> at once, walking nowhere (no message; the caller sends any).</summary>
    public void Place((int X, int Y) cell, double now)
    {
        TrackDrift(now);
        (_fromX, _fromY, To, Start, Arrive, Walking) = (cell.X, cell.Y, cell, now, now, false);
        _plans.Clear();
        _driftAt = (cell.X, cell.Y);
    }

    /// <summary>Stands where the estimate is at <paramref name="now"/>; the stop to send when it was walking.</summary>
    public Order? Stop(double now)
    {
        var at = Cell(now);
        bool was = Walking;
        Place(at, now);
        return was ? new Order(0, 0, at.X, at.Y) : null;
    }

    /// <summary>The stop at the end of the leg, once it is reached.</summary>
    public Order? Tick(double now)
    {
        if (!Walking || now < Arrive) return null;
        TrackDrift(now);
        if (Simulating)
        {
            // The client stops where its own walk got to (a stop never moves the object).
            var (x, y) = Simulated(now);
            (_fromX, _fromY, To, Start, Arrive) = (x, y, CellOf(x, y), now, now);
            _plans.Clear();
        }
        Walking = false;
        return new Order(0, 0, To.X, To.Y);
    }

    /// <summary>Walks on to <paramref name="target"/> from where the estimate is at <paramref name="now"/>; the move to send
    /// (a new or turned direction, a correction, or a stop when already there), or null. A correction is due every
    /// <paramref name="correction"/> seconds (infinity: only on a turn).</summary>
    public Order? Go((int X, int Y) target, double now, double correction = CorrectionSeconds)
    {
        TrackDrift(now);
        var (x, y) = Position(now);
        var at = ((int)Math.Round(x), (int)Math.Round(y));
        double dx = target.X - x, dy = target.Y - y, length = Math.Sqrt(dx * dx + dy * dy);
        if (target == at || length < 0.5) return Stop(now);
        (_fromX, _fromY, To, Start, Arrive) = (x, y, target, now, now + length / Math.Max(0.1, Speed));
        var direction = ((int)Math.Round(dx * DirectionLength / length), (int)Math.Round(dy * DirectionLength / length));
        bool turned = Math.Abs(direction.Item1 - Direction.X) + Math.Abs(direction.Item2 - Direction.Y) >= TurnThreshold;
        if (Walking && !turned && now - _lastSent < correction - 1e-9) return null;
        (Walking, Direction, _lastSent) = (true, direction, now);
        Replan(x, y, now);
        return new Order(direction.Item1, direction.Item2, at.Item1, at.Item2);
    }
}
