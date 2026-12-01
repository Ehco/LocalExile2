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

    /// <summary>Where the estimate has the object at <paramref name="now"/>, in fractional cells.</summary>
    public (double X, double Y) Position(double now)
    {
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
    public void Shift(double seconds) => (Start, Arrive, _lastSent) = (Start + seconds, Arrive + seconds, _lastSent + seconds);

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
            return;
        }
        double dx = To.X - position.X, dy = To.Y - position.Y;
        (_fromX, _fromY, Start, Arrive) = (position.X, position.Y, now, now + Math.Sqrt(dx * dx + dy * dy) / Math.Max(0.1, Speed));
    }

    /// <summary>Puts the estimate on <paramref name="cell"/> at once, walking nowhere (no message; the caller sends any).</summary>
    public void Place((int X, int Y) cell, double now)
    {
        TrackDrift(now);
        (_fromX, _fromY, To, Start, Arrive, Walking) = (cell.X, cell.Y, cell, now, now, false);
        _driftAt = (cell.X, cell.Y);
    }

    /// <summary>Where the client has walked on to at <paramref name="now"/> past the leg's end: a 0x64 is a direction,
    /// not a destination, so the client keeps walking it at <see cref="Speed"/> after the estimate reached
    /// <see cref="To"/>, until the next move. Null while the leg runs, or when not walking.</summary>
    public (double X, double Y)? Overrun(double now)
    {
        if (!Walking || now <= Arrive || Direction == (0, 0)) return null;
        double length = Math.Sqrt((double)Direction.X * Direction.X + (double)Direction.Y * Direction.Y), d = Speed * (now - Arrive);
        return (To.X + Direction.X / length * d, To.Y + Direction.Y / length * d);
    }

    /// <summary>Puts the estimate where the client walked on to (<see cref="Overrun"/>), still walking the same direction,
    /// so a walk planned again after the leg's end does not lose the time since (no message).</summary>
    public void WalkOn((double X, double Y) position, double now)
    {
        TrackDrift(now);
        (int X, int Y) cell = ((int)Math.Round(position.X), (int)Math.Round(position.Y));
        (_fromX, _fromY, To, Start, Arrive) = (position.X, position.Y, cell, now, now);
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
        return new Order(direction.Item1, direction.Item2, at.Item1, at.Item2);
    }
}
