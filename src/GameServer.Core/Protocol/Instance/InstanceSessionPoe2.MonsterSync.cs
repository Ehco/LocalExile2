using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Keeping the server's monster estimates on what the client animates (PORTING-POE2.md, wave 85 and "Monster bodies on
/// the client"). The client walks a monster told a direction (S→C 0x64) with its Move action and its own path search;
/// the estimate walks the same way (<see cref="MonsterWalk.ClientPath"/>). The server does not keep monsters apart: the
/// client draws them overlapping. Each estimate keeps a bound on how far the client may have drifted
/// (<see cref="MonsterWalk.Drift"/>); with <see cref="MonsterResyncCells"/> set, a monster that stops (to swing, or at
/// its leg's end) with more drift than that is hard set on the estimate with a teleport (S→C 0x1dd). Melee reach can be
/// measured between the bodies' edges (<see cref="MonsterBodyReach"/>).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The other monsters are bodies to a monster's client path walk: its path search goes round them and its
    /// walk stops at a step into one (<see cref="Poe2Bodies"/>), the rule the client's code applies to a `blocking`
    /// object (Monster.ot) whose team word has the mover's bit 15. Off by default: the client's own drawing contradicts
    /// it (distinct Rotting Guards on one cell while walking, and replaying the 2026-12-01 log with it puts the estimates
    /// further from the client's cells; PORTING-POE2.md, "Monster bodies on the client"), so something must make the
    /// client skip them. Env Game_POE2_MONSTER_BODIES=1 turns it on for that investigation; it needs the client path walk
    /// (<see cref="MonsterClientPathEnabled"/>). Wave 85's circles, routing and pushes (Game_POE2_MONSTER_CROWD) are
    /// gone: they moved the estimates where the client never put its monsters.</summary>
    public bool MonsterBodiesEnabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_BODIES") == "1";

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

    // The next leg of a chase on the walk map: round the walls, keeping the body clear of them. The bodies are the client
    // walk's (ClientPathOf), not the server's leg's.
    private (int X, int Y) ChaseStep(int i, Func<int, int, bool> walkable, (int X, int Y) at, (int X, int Y) goal, double stop) =>
        GridPath.Next(walkable, at, goal, stop, body: BodyRadius(_monsters[i].Variety));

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
    /// 0.25 s, standing at a short path's end, round the player's and the minions' bodies (and with
    /// <see cref="MonsterBodiesEnabled"/> the other monsters', cut where its walk steps into one). Needs
    /// <see cref="WalkArea"/>. On by default; env Game_POE2_MONSTER_CLIENT_PATH=0 turns it off (the straight leg to the
    /// server's next corner, as before).</summary>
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

    // The i-th monster's path as the client walks it: a monster's Move from `from` to `aim` (min/max range 0), its size
    // MonsterVarieties ObjectSize, round the bodies of the player and the minions where the estimates have them at `t`
    // (with MonsterBodiesEnabled also the other living monsters', the walk cut where it steps into one of them).
    private Func<double, (int X, int Y), (int X, int Y), IReadOnlyList<(int X, int Y)>> ClientPathOf(int i, Poe2Pathfinder.Area area) =>
        (t, from, aim) =>
        {
            int size = _monsters[i].Variety?.ObjectSize ?? 0;
            var bodies = new List<Poe2Pathfinder.Body>(_minions.Count + 1 + (MonsterBodiesEnabled ? _monsters.Count : 0));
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
            if (MonsterBodiesEnabled)
                for (int j = 0; j < _monsters.Count; j++)
                {
                    if (j == i || _monsterLife[j] <= 0 || WaitingToEmerge(j)) continue;
                    // Where the paths it already has put it (a search of its own from here could ask this one back).
                    var c = _monsterStates[j].Walk.KnownCell(t);
                    bodies.Add(new(c.X, c.Y, _monsters[j].Variety?.ObjectSize ?? 0));
                }
            // A unique monster's older search may take 1000 expansions (ObjectMagicProperties rarity 3), another's 100.
            int limit = _monsters[i].Object.Rarity == MonsterRarity.Unique ? 1000 : 100;
            var path = Poe2Pathfinder.Find(area, from, aim, size, size, bodies, monster: true,
                fallback: (a, s, g, sz, bs, b, coarse) => Poe2Pathfinder.Older(a, s, g, sz, bs, b, coarse, limit));
            var walked = MonsterBodiesEnabled ? Poe2Bodies.WalkUntilBlocked(path.Waypoints, size, bodies) : path.Waypoints;
            var end = walked.Count > 0 ? walked[^1] : from;
            MonsterTrace?.Invoke(FormattableString.Invariant(
                $"path {MonsterId(i)} from {from.X},{from.Y} to {aim.X},{aim.Y} end {end.X},{end.Y} n {path.Waypoints.Count} reached {(path.Reached ? 1 : 0)}{(path.Fallback ? " older" : "")}{(ReferenceEquals(walked, path.Waypoints) ? "" : " blocked")}"));
            return walked;
        };

    // Centre distance from the i-th monster's estimate (fractional) to a cell.
    private double DistanceFrom(int i, (int X, int Y) to, double now)
    {
        var (x, y) = MonsterPosition(i, now);
        return Math.Sqrt((x - to.X) * (x - to.X) + (y - to.Y) * (y - to.Y));
    }
}
