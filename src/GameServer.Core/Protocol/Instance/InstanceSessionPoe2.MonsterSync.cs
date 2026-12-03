using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Keeping the server's monster estimates on what the client animates (PORTING-POE2.md, wave 85). The client walks a
/// monster told a direction (S→C 0x64) with its Move action and pathfinder, round the bodies in its way, so the server
/// routes round the same bodies (<see cref="MonsterCrowd.Walkable"/>), pushes a walking estimate that ended inside one
/// back to its edge (<see cref="MonsterCrowd.Separate"/>) and sends that monster's move again at once from where it now
/// is. Each estimate keeps a bound on how far the client may have drifted (<see cref="MonsterWalk.Drift"/>); with
/// <see cref="MonsterResyncCells"/> set, a monster that stops (to swing, or at its leg's end) with more drift than that
/// is hard set on the estimate with a teleport (S→C 0x1dd). Melee reach can be measured between the bodies' edges
/// (<see cref="MonsterBodyReach"/>).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Monsters route round the bodies near them and a walking estimate is pushed out of another body. Off by
    /// default until seen live (the body radii are not the client's own body test); env Game_POE2_MONSTER_CROWD=1 turns
    /// it on.</summary>
    public bool MonsterCrowdEnabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_CROWD") == "1";

    /// <summary>A monster's melee reach is its MaximumAttackDistance in world units between the two bodies' edges
    /// (<see cref="MonsterCrowd.MeleeReach"/>), not that number in cells from centre to centre plus
    /// <see cref="ReachSlack"/>: a Rotting Guard (size 3, distance 7) swings from 4.6 cells instead of 9. Off by default
    /// until seen live (the unit is the player's weapon range's, which the client takes from the same stat, but the
    /// client's own body test is not mapped on PoE2); env Game_POE2_MONSTER_BODY_REACH=1 turns it on.</summary>
    public bool MonsterBodyReach { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_BODY_REACH") == "1";

    /// <summary>Cells added to a body-edge reach for the estimates' error (<see cref="MonsterBodyReach"/>).</summary>
    public const double BodyReachSlack = 1;

    /// <summary>A monster that stops with at least this much <see cref="MonsterWalk.Drift"/> (cells) is teleported onto
    /// the estimate (S→C 0x1dd), a visible jump. 0 (the default) never does; env Game_POE2_MONSTER_RESYNC sets it.</summary>
    public double MonsterResyncCells { get; set; } =
        double.TryParse(Environment.GetEnvironmentVariable("Game_POE2_MONSTER_RESYNC"), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double cells) && cells > 0 ? cells : 0;

    /// <summary>The most A* expansions of a route round the bodies (a ring of bodies round the player can leave no way
    /// in, and the search then explores everything it may).</summary>
    public const int CrowdRouteNodes = 4000;

    /// <summary>The crowd's key of the player's body; minion k's is <see cref="MinionKeyBase"/> − k.</summary>
    public const int PlayerBodyKey = -1, MinionKeyBase = -2;

    // The monsters displaced this tick: their next move goes out at once.
    private readonly HashSet<int> _displaced = [];

    /// <summary>The server's estimate of how far the i-th monster's client object may be from it (cells).</summary>
    public double MonsterDrift(int i) { lock (_lock) return _monsterStates[i].Walk.Drift; }

    // The i-th monster's body radius (cells).
    private double MonsterRadius(int i) => MonsterCrowd.RadiusOf(_monsters[i].Variety?.ObjectSize ?? 0);

    // The body radius of what a monster goes for: a minion's, else the player's.
    private double TargetRadius(uint? target) =>
        target is uint id && FindMinion(id) is { } m ? MonsterCrowd.RadiusOf(m.Monster.Variety?.ObjectSize ?? 0) : MonsterCrowd.PlayerRadius;

    /// <summary>The i-th monster's melee reach (cells, centre to centre) against <paramref name="target"/> (a minion's
    /// id, null for the player): with <see cref="MonsterClientReach"/> the farthest distance at which the client starts
    /// the swing without walking (<see cref="Poe2ClientReach.Reach"/>); else MaximumAttackDistance +
    /// <see cref="ReachSlack"/> as cells, or with <see cref="MonsterBodyReach"/> the bodies' edges apart by the distance
    /// in world units.</summary>
    private double MonsterReach(int i, uint? target = null)
    {
        int reach = _monsters[i].Attack?.Reach ?? 1;
        if (MonsterBodyReach) return MonsterCrowd.MeleeReach(MonsterRadius(i), TargetRadius(target), reach, BodyReachSlack, UnitsPerCell);
        if (!MonsterClientReach) return reach + ReachSlack;
        var (self, body) = (MonsterBody(i), TargetBody(target));
        return Poe2ClientReach.Reach(Poe2ClientReach.MeleeMaximumDistance(reach, 0, self, body), self, body);
    }

    /// <summary>A monster's melee swing at the player or a minion starts when the client's own range test holds
    /// (<see cref="Poe2ClientReach.InRange"/>, whole cells, the two bodies' sizes, MonsterVarieties
    /// MinimumAttackDistance and MaximumAttackDistance), so a swing the server starts is one the client plays at once
    /// when its view of the monster is the server's (on by default; env Game_POE2_MONSTER_CLIENT_REACH=0 turns it off and
    /// goes back to MaximumAttackDistance + <see cref="ReachSlack"/>). Live 2026-12-01, 280 of 870 swings were walked
    /// into range by the client first (median 230 ms late): with the same rule, those are the client's view drifting from
    /// the estimate (PORTING-POE2.md, "The client's walk-in range test").</summary>
    public bool MonsterClientReach { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_CLIENT_REACH") != "0";

    // The i-th monster's Positioned body on the client.
    private Poe2ClientReach.Body MonsterBody(int i) => Poe2ClientReach.Body.Monster(_monsters[i].Variety?.ObjectSize ?? 0);

    // The body of what a monster swings at: a minion's (a monster variety), else the player's.
    private Poe2ClientReach.Body TargetBody(uint? target) =>
        target is uint id && FindMinion(id) is { } m ? Poe2ClientReach.Body.Monster(m.Monster.Variety?.ObjectSize ?? 0) : Poe2ClientReach.Player;

    // Whether the i-th monster, at the whole cell `at`, starts its melee swing at `foe` now (the client's test, or the
    // reach as before when MonsterClientReach or MonsterBodyReach say so).
    private bool MonsterSwingInRange(int i, (int X, int Y) at, (int X, int Y) foe, uint? target, double now)
    {
        if (MonsterBodyReach || !MonsterClientReach) return DistanceFrom(i, foe, now) <= MonsterReach(i, target);
        var (self, body) = (MonsterBody(i), TargetBody(target));
        int max = Poe2ClientReach.MeleeMaximumDistance(_monsters[i].Attack?.Reach ?? 1, 0, self, body), min = _monsters[i].Variety?.MinimumAttackDistance ?? 0;
        // Too close: the client steps it out to its minimum first, then swings; the server does not walk that step, so it
        // swings from here rather than stand (its chase would not move it away).
        return Poe2ClientReach.InRange(at, foe, min, max, self, body) || Poe2ClientReach.TooClose(at, foe, min, body);
    }

    // The living bodies as the estimates have them at `now`: the monsters (a walking one that is not a boss may be pushed),
    // the player and the minions.
    private MonsterCrowd CrowdAt(double now)
    {
        var bodies = new List<MonsterCrowd.Body>(_monsters.Count + _minions.Count + 1);
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsterLife[i] <= 0) continue;
            var (x, y) = MonsterPosition(i, now);
            bodies.Add(new(i, x, y, MonsterRadius(i), _monsterStates[i].Walk.Walking && !_bosses.ContainsKey(i)));
        }
        if (_playerLife > 0)
        {
            var (px, py) = Walk.Cell(now);
            bodies.Add(new(PlayerBodyKey, px, py, MonsterCrowd.PlayerRadius));
        }
        for (int k = 0; k < _minions.Count; k++)
        {
            var (x, y) = _minions[k].Walk.Position(now);
            bodies.Add(new(MinionKeyBase - k, x, y, MonsterCrowd.RadiusOf(_minions[k].Monster.Variety?.ObjectSize ?? 0)));
        }
        return new MonsterCrowd(bodies);
    }

    // The crowd's key of what a monster goes for.
    private int TargetKey(uint? target)
    {
        if (target is not uint id) return PlayerBodyKey;
        int k = _minions.FindIndex(m => m.Id == id);
        return k < 0 ? PlayerBodyKey : MinionKeyBase - k;
    }

    // Before the monsters decide: every walking estimate (not a boss's) that ends up inside another body is pushed out to
    // its edge, as the client's walk never enters one, and decides again now. Returns the crowd as it is after the pushes.
    private MonsterCrowd? SeparateMonsters(double now)
    {
        _displaced.Clear();
        if (!MonsterCrowdEnabled || _monsters.Count == 0) return null;
        var crowd = CrowdAt(now);
        foreach (var b in crowd.Bodies)
        {
            if (!b.Movable || b.Key < 0) continue;
            if (crowd.Separate(b.Key, b.X, b.Y, b.Radius, _walkable) is not { } to) continue;
            var s = _monsterStates[b.Key];
            s.Walk.Displace(to, now);
            MonsterTrace?.Invoke(FormattableString.Invariant(
                $"push {MonsterId(b.Key)} pos {to.X:0.##},{to.Y:0.##} to {s.Walk.To.X},{s.Walk.To.Y} in {Math.Max(0, s.Walk.Arrive - now):0.###}"));
            s.NextDecision = Math.Min(s.NextDecision, now);
            _displaced.Add(b.Key);
        }
        return _displaced.Count == 0 ? crowd : CrowdAt(now);
    }

    // The next leg of a chase on the walk map: round the walls (keeping the body clear of them) and, with the crowd, round
    // the bodies near it other than the one it goes for.
    private (int X, int Y) ChaseStep(int i, Func<int, int, bool> walkable, (int X, int Y) at, (int X, int Y) goal, double stop,
        uint? target, MonsterCrowd? crowd, double now)
    {
        double body = BodyRadius(_monsters[i].Variety);
        if (crowd is null) return GridPath.Next(walkable, at, goal, stop, body: body);
        var (x, y) = MonsterPosition(i, now);
        var around = crowd.Walkable(walkable, i, x, y, MonsterRadius(i), TargetKey(target));
        if (ReferenceEquals(around, walkable)) return GridPath.Next(walkable, at, goal, stop, body: body);
        var next = GridPath.Next(around, at, goal, stop, maxNodes: CrowdRouteNodes, body: body);
        // Hemmed in (no step round the bodies): straight on as before, and the separation keeps it at their edge.
        return next == at ? GridPath.Next(walkable, at, goal, stop, body: body) : next;
    }

    // The correction interval for the i-th monster's next move: at once after a push.
    private double CorrectionFor(int i) => _displaced.Contains(i) ? 0 : MonsterCorrectionSeconds;

    // A monster that has stopped: the teleport that puts the client's object on the estimate when its drift has reached
    // MonsterResyncCells.
    private IEnumerable<byte[]> ResyncIfDrifted(int i, double now)
    {
        if (MonsterResyncCells <= 0 || _monsterStates[i].Walk is not { Walking: false } walk || walk.Drift < MonsterResyncCells)
            yield break;
        var cell = walk.Cell(now);
        walk.Synced(now);
        MonsterTrace?.Invoke(FormattableString.Invariant($"resync {MonsterId(i)} at {cell.X},{cell.Y}"));
        yield return InstanceMovementPoe2.Teleport(MonsterId(i), cell.X, cell.Y);
    }

    /// <summary>On demand: teleports every living monster that stands with at least <paramref name="minimumDrift"/> cells
    /// of drift onto the server's estimate (S→C 0x1dd) and clears its drift; a walking one is left to its corrections.</summary>
    public IReadOnlyList<byte[]> ResyncMonsters(double now, double minimumDrift = 0)
    {
        lock (_lock)
        {
            var sent = new List<byte[]>();
            for (int i = 0; i < _monsters.Count; i++)
            {
                var walk = _monsterStates[i].Walk;
                if (_monsterLife[i] <= 0 || walk.Walking || walk.Drift < minimumDrift) continue;
                var cell = walk.Cell(now);
                walk.Synced(now);
                sent.Add(InstanceMovementPoe2.Teleport(MonsterId(i), cell.X, cell.Y));
            }
            return sent;
        }
    }

    /// <summary>A skill use on a monster puts the server's estimate of it where the client shows it (on by default; env
    /// Game_POE2_MONSTER_ANCHOR=0 turns it off). See <see cref="MonsterWalk.Anchor"/>.</summary>
    public bool MonsterAnchorEnabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_ANCHOR") != "0";

    /// <summary>
    /// The client's view of a monster, from a C→S 0x1a5 that targets it: its x, y are the object's own grid cell on the
    /// client (<c>[entity +0x98] +0x444</c>, 0x14211ee50 → 0x14211ef20; the interaction 0x2000c266 sends another
    /// component's position instead and is left out). Live 2026-12-01 the server's estimate was off by a median 5.4 cells
    /// at such presses (128 in gateway-session-1201-afternoon.log; scripts/re/poe2/monster_sync.py), because a stop (0, 0)
    /// does not move the client's object and a correction only bends its direction (0x142159271), so a lag along the
    /// line, an idle walk or a detour stays until the next hard set. The estimate takes the client's cell (no message:
    /// the client is already there), the aim of this use with it; a melee swing not yet landed is measured from there.
    /// </summary>
    private void AnchorOnUse(UseSkillPoe2 use, double now)
    {
        if (!MonsterAnchorEnabled || use.TargetId is not uint id || use.SkillId == InstanceNpcsPoe2.InteractSkillId) return;
        if (MonsterIndex(id) is not int i || WaitingToEmerge(i)) return;
        var s = _monsterStates[i];
        var (bx, by) = MonsterPosition(i, now);
        s.Walk.Anchor((use.X, use.Y), now);
        if (s.Hit is not null && !s.Throw) s.SwingFrom = (use.X, use.Y);
        MonsterTrace?.Invoke(FormattableString.Invariant($"anchor {id} pos {bx:0.##},{by:0.##} at {use.X},{use.Y}"));
    }

    /// <summary>A walking monster's estimate is the client's own walk (<see cref="MonsterWalk.ClientPath"/>): its path
    /// search (<see cref="Poe2Pathfinder"/>, 0x141edeb10) from the monster's cell to the Move's aim, re-pathed every
    /// 0.25 s, standing at a short path's end, round the player's and the minions' bodies (not the other monsters':
    /// the client's filter leaves its own team out). Needs <see cref="WalkArea"/>. On by default; env
    /// Game_POE2_MONSTER_CLIENT_PATH=0 turns it off (the straight leg to the server's next corner, as before).</summary>
    public bool MonsterClientPathEnabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_CLIENT_PATH") != "0";

    private Poe2Pathfinder.Area? _walkArea;

    /// <summary>The area's walk grid with its walk values, for the client's path search (the Gateway sets it from the
    /// level's cells). Setting it lets the monsters walk the client's paths (<see cref="MonsterClientPathEnabled"/>).</summary>
    public Poe2Pathfinder.Area? WalkArea
    {
        get => _walkArea;
        set
        {
            lock (_lock)
            {
                _walkArea = value;
                if (value is not null)
                    // Terrain +0x138: at least 3 (0x141d18111), raised by every blocking object to its largest size + 1
                    // (0x141d1ccf0); the player's is 5 (Character.ot: secondary_object_size 4).
                    value.LargestBody = Math.Max(Math.Max(value.LargestBody, Poe2ClientReach.Player.Size + 1),
                        _monsters.Count == 0 ? 0 : _monsters.Max(m => (m.Variety?.ObjectSize ?? 0) + 1));
                for (int i = 0; i < _monsterStates.Length; i++)
                    _monsterStates[i].Walk.ClientPath = value is not null && MonsterClientPathEnabled ? ClientPathOf(i, value) : null;
            }
        }
    }

    // The i-th monster's path as the client computes it: a monster's Move from `from` to `aim` (min/max range 0), its
    // size MonsterVarieties ObjectSize, blocked by the player and the minions where the estimates have them at `t`.
    private Func<double, (int X, int Y), (int X, int Y), IReadOnlyList<(int X, int Y)>> ClientPathOf(int i, Poe2Pathfinder.Area area) =>
        (t, from, aim) =>
        {
            int size = _monsters[i].Variety?.ObjectSize ?? 0;
            var bodies = new List<Poe2Pathfinder.Body>(_minions.Count + 1);
            if (_playerLife > 0)
            {
                var (px, py) = Walk.Cell(t);
                bodies.Add(new(px, py, Poe2ClientReach.Player.Size));
            }
            foreach (var m in _minions)
            {
                var c = m.Walk.Cell(t);
                int ms = m.Monster.Variety?.ObjectSize ?? 0;
                bodies.Add(new(c.X, c.Y, ms));
                if (ms + 1 > area.LargestBody) area.LargestBody = ms + 1;
            }
            // A unique monster's older search may take 1000 expansions (ObjectMagicProperties rarity 3), another's 100.
            int limit = _monsters[i].Object.Rarity == MonsterRarity.Unique ? 1000 : 100;
            var path = Poe2Pathfinder.Find(area, from, aim, size, size, bodies, monster: true,
                fallback: (a, s, g, sz, bs, b, coarse) => Poe2Pathfinder.Older(a, s, g, sz, bs, b, coarse, limit));
            MonsterTrace?.Invoke(FormattableString.Invariant(
                $"path {MonsterId(i)} from {from.X},{from.Y} to {aim.X},{aim.Y} end {path.End(from).X},{path.End(from).Y} n {path.Waypoints.Count} reached {(path.Reached ? 1 : 0)}{(path.Fallback ? " older" : "")}"));
            return path.Waypoints;
        };

    // Centre distance from the i-th monster's estimate (fractional) to a cell.
    private double DistanceFrom(int i, (int X, int Y) to, double now)
    {
        var (x, y) = MonsterPosition(i, now);
        return Math.Sqrt((x - to.X) * (x - to.X) + (y - to.Y) * (y - to.Y));
    }
}
