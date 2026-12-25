using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The client action class that moves a boss's body for a skill (ActiveSkills.ActionType of the skill's
/// ActiveSkills row), as far as the server tracks it (<see cref="BossBodyMovesPoe2"/>).</summary>
public enum BossBodyMoveKind
{
    /// <summary>No body move the server follows (melee, spells, empty actions, and the charges not decoded yet).</summary>
    None,
    /// <summary>ActionTypes DashToTarget / DashAttackToTarget: a leap or dash to a point near the target.</summary>
    DashToTarget,
    /// <summary>ActionTypes Teleport: an instant move to the action's target cell at the clip's first contact.</summary>
    Teleport,
}

/// <summary>
/// How the client moves a boss for its body-move skills (Agents/docs/poe2-act1-bosses.md, "Body moves"), so the server's
/// estimate of the boss stands where the client puts it and the move's hit lands there. Steam build 26744644, static
/// (capstone; scripts/re/poe2/action_registry.py lists the action factories). The client runs these actions itself from
/// the server's S→C 0x1c8 (lockstep: no walk message moves the boss meanwhile).
/// <list type="bullet">
/// <item><b>DashToTarget</b> (registered at 0x1413ebafe, factory 0x1413fc770, vtable 0x1432762a8) and
/// <b>DashAttackToTarget</b> (0x1414793ce, factory 0x141484e90, vtable 0x14321b560, the same slots): the factory keeps
/// <c>walk_emerge_extra_distance</c> as a float (+0x420, 0x1413fc8c0). The animation-event slot (+0x200, 0x141b0d9e0)
/// starts the move on <c>leave_ground</c> (event hash 0xf1d5) and keeps the time to the next <c>hit_ground</c> (0xf2b2)
/// at the clip's rate (+0x424); <c>hit_ground</c> stops it. At <c>leave_ground</c> (+0x800, 0x141b0dfd0) the end cell is
/// worked out (0x141b0e240, <see cref="DashDestination"/>) from the boss's cell and the target object's cell then (else
/// the 0x1c8's target cell), and the boss moves there in a straight line over that time (speed = distance / +0x424).</item>
/// <item><b>Teleport</b> (ActiveSkills teleport and teleport_no_los; registered at 0x1413ea5d9, factory 0x1413f8ea0,
/// vtable 0x1432d8548): the start (+0x1a0, 0x141517c10) keeps the boss's cell and the 0x1c8's target cell (+0x150 →
/// +0x42c); with <c>skill_behaviour_variation</c> 0 or 1 nothing changes it (0x141ae88f0 works out other cells only for
/// the variations 2–7, which no Act 1 boss teleport has). The first contact (+0x7b8, 0x141517420) puts the boss on that
/// cell (Positioned, its centre: (cell + ½) × 250/23 units).</item>
/// </list>
/// The client reads a skill's stats from its Actor record only (<see cref="Poe2SkillRecordStats"/>), so the boss skill
/// records carry the stats these actions read (<see cref="RecordStats"/>) and the server works with the same numbers.
/// Not followed: ShieldCharge (0x141477c1a, vtable 0x143230c68; its speed 0x141a7ee30 is movement speed ×
/// (1 + <c>movement_velocity_+permyriad</c> / 10000)) and TableCharge (0x141477be7), whose stops were measured on a live
/// client (<see cref="ChargeStop"/>), the
/// clips' MoveEvents (an .ao <c>MoveEventType</c>, the .ao reader's kind at 0x141d4ec91) and MinotaurBurrow.
/// </summary>
public static class BossBodyMovesPoe2
{
    /// <summary>Whether bosses' body moves are followed and their records carry the stats the client's action reads (env
    /// <c>Game_POE2_BOSS_BODY_MOVES=0</c> turns both off: the boss stays where the server has it, as before).</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_BOSS_BODY_MOVES") != "0";

    /// <summary>The body-move class of an ActiveSkills Id (ActiveSkills.ActionType: dash_to_target 403 → DashToTarget,
    /// dash_attack_to_target 811 → DashAttackToTarget, teleport 293 and teleport_no_los 294 → Teleport).</summary>
    public static BossBodyMoveKind KindOf(string? active) => active switch
    {
        "dash_to_target" or "dash_attack_to_target" => BossBodyMoveKind.DashToTarget,
        "teleport" or "teleport_no_los" => BossBodyMoveKind.Teleport,
        _ => BossBodyMoveKind.None,
    };

    /// <summary>The stats each body-move class reads from its skill (stat_reads.py over the classes' code):
    /// DashToTarget <c>leap_slam_minimum_distance</c> (0x2a81 at 0x141b0e4ab), <c>skill_maximum_travel_distance</c>
    /// (0x34c5 at 0x141b0e4fb), <c>walk_emerge_extra_distance</c> (0x17e5 at 0x1413fc8c0); Teleport
    /// <c>teleport_additional_distance_between_self_and_target</c> (0x27f7 at 0x141ae8927) and
    /// <c>leap_slam_minimum_distance</c> (0x141ae8a62), used by its variations 2–7 only.</summary>
    public static readonly IReadOnlyDictionary<BossBodyMoveKind, string[]> StatsRead = new Dictionary<BossBodyMoveKind, string[]>
    {
        [BossBodyMoveKind.DashToTarget] = ["leap_slam_minimum_distance", "skill_maximum_travel_distance", "walk_emerge_extra_distance"],
        [BossBodyMoveKind.Teleport] = ["teleport_additional_distance_between_self_and_target", "leap_slam_minimum_distance"],
    };

    /// <summary>The stats a boss skill's Actor record carries for its body move (the constant stats of its set that its
    /// action reads), empty for none or when <see cref="Enabled"/> is off.</summary>
    public static IReadOnlyList<(uint Key, int Value)> RecordStats(string active, IReadOnlyDictionary<string, int>? stats)
    {
        if (!Enabled || stats is null || !StatsRead.TryGetValue(KindOf(active), out var read)) return [];
        var list = new List<(uint Key, int Value)>();
        foreach (string name in read)
            if (stats.TryGetValue(name, out int v) && v != 0 && Poe2SkillStatKeys.ByName.TryGetValue(name, out uint key)) list.Add((key, v));
        return list;
    }

    /// <summary>
    /// Where a DashToTarget action ends (0x141b0e240): the vector from the boss to the target, its length d (0x14016cb50)
    /// raised to <paramref name="minimumDistance"/> (<c>leap_slam_minimum_distance</c>, max 0x1401528b0) and, when
    /// <paramref name="maximumTravel"/> (<c>skill_maximum_travel_distance</c>) is not 0, cut to it (min 0x1401528a0);
    /// then, when <paramref name="extra"/> (<c>walk_emerge_extra_distance</c>) is above 0 or d is above −extra, the vector
    /// scaled to d + extra with the client's half-up rounding (0x14016cc10); otherwise the target itself. All in grid
    /// cells (Positioned +0x444). A boss on its target leaps nowhere (the facing case, 0x141b0e2e3, is not taken). The
    /// result is cut where <paramref name="walkable"/> refuses a cell on the straight line (the line walk 0x141b121c0,
    /// a Bresenham walk from the boss: the last cell it accepts).
    /// </summary>
    public static (int X, int Y) DashDestination((int X, int Y) from, (int X, int Y) target, int minimumDistance, int maximumTravel,
        int extra, Func<int, int, bool>? walkable = null)
    {
        var v = (X: target.X - from.X, Y: target.Y - from.Y);
        if (v.X == 0 && v.Y == 0) return from;
        float length = MathF.Sqrt(v.X * v.X + v.Y * v.Y);
        float d = MathF.Max(length, minimumDistance);
        if (maximumTravel != 0) d = MathF.Min(d, maximumTravel);
        if (extra > 0 || d > -extra) v = GeometryTriggerRun.ScaleTo(v, d + extra);
        var end = (from.X + v.X, from.Y + v.Y);
        return walkable is null ? end : LastWalkable(from, end, walkable);
    }

    /// <summary>The last cell a straight Bresenham walk from <paramref name="from"/> to <paramref name="to"/> reaches before
    /// a cell <paramref name="walkable"/> refuses (the boss's own cell when the first step is refused).</summary>
    public static (int X, int Y) LastWalkable((int X, int Y) from, (int X, int Y) to, Func<int, int, bool> walkable)
    {
        int dx = Math.Abs(to.X - from.X), dy = -Math.Abs(to.Y - from.Y), sx = from.X < to.X ? 1 : -1, sy = from.Y < to.Y ? 1 : -1;
        int err = dx + dy, x = from.X, y = from.Y;
        var last = from;
        while (x != to.X || y != to.Y)
        {
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x += sx; }
            if (e2 <= dx) { err += dx; y += sy; }
            if (!walkable(x, y)) break;
            last = (x, y);
        }
        return last;
    }

    /// <summary>How near the player's cell (centre to centre) the Miller's body stops a charge on contact, for a record
    /// without charge stats (Steam build 27491293: 10.0 to 11.1 cells over six clear charges begun farther off).</summary>
    public const int ChargeContactCells = 11;

    /// <summary>
    /// Where the client stops a ShieldCharge or TableCharge on its straight line to the player, when the skill's record
    /// carries no charge stats, as the server's does not (Agents/docs/poe2-act1-bosses.md, "Live client"; the Miller, Steam
    /// build 27491293). The body needs cells whose clearance is at least its object size, not merely walkable ones: it
    /// stops at the last such cell, or on contact <see cref="ChargeContactCells"/> from the player. The measured stops lie
    /// within a cell and a half of this one. A blocked TableCharge may first step aside, which this does not follow. Measured
    /// rule only: the session's charge hit does not use it.
    /// </summary>
    /// <param name="objectSize">The variety's ObjectSize (the Miller: 5).</param>
    /// <param name="clearance">The walk map's value at a cell (0 blocked, up to 5).</param>
    public static ((int X, int Y) Cell, bool Contact) ChargeStop((int X, int Y) from, (int X, int Y) player, int objectSize,
        Func<int, int, int> clearance)
    {
        int Away(int x, int y) => (x - player.X) * (x - player.X) + (y - player.Y) * (y - player.Y);
        const int reach = ChargeContactCells * ChargeContactCells;
        var end = LastWalkable(from, player, (x, y) => clearance(x, y) >= objectSize);
        return Away(end.X, end.Y) > reach ? (end, false) : (LastWalkable(from, player, (x, y) => Away(x, y) >= reach), true);
    }

    /// <summary>The DashToTarget move's window in its clip (seconds from the action's start, at the clip's own rate): from
    /// the first <c>leave_ground</c> to the next <c>hit_ground</c> (0x141b0d9e0 looks the end up among the events after
    /// the start), or null when the clip lacks either (the client's handler then fails: such a skill is no body move).</summary>
    public static (double Leave, double Land)? DashWindow(IReadOnlyList<double>? leaveSeconds, IReadOnlyList<double>? landSeconds)
    {
        if (leaveSeconds is not [var leave, ..] || landSeconds is null) return null;
        foreach (double land in landSeconds)
            if (land >= leave) return (leave, land);
        return null;
    }

    /// <summary>The event names the body moves time on (their FNV-1 fold, <c>(h &gt;&gt; 16 ^ h) | 0x8000</c>, is the
    /// constant the action compares: <c>leave_ground</c> 0xf1d5, <c>hit_ground</c> 0xf2b2, <c>contact</c> 0x9b8d).</summary>
    public const string LeaveGround = "leave_ground", HitGround = "hit_ground", Contact = "contact";
}
