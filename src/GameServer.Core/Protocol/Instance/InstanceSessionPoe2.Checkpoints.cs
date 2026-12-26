namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The area's checkpoints (<c>Metadata/MiscellaneousObjects/Checkpoint</c>, CheckpointBase.ot; PORTING-POE2.md, build 26744644,
/// "Checkpoints", and wave 86). The level places them (5 in Clearfell, 6 in the Grelwood); they are created
/// with the other server objects, their StateMachine's <c>checkpoint_state</c> and <c>reveal_minimap</c> at 0.
/// <list type="bullet">
/// <item>Walking within <see cref="CheckpointApproachRange"/> cells of one activates it, the server's decision as for
/// the waypoint (the client sends nothing for an approach; a click is C→S 0x1a5 with the checkpoint as target and walks
/// there first). The server sets both states to 1: the .ot's <c>on_state_checkpoint_state_1</c> plays <c>activate</c>
/// then <c>idle_on</c> and turns the minimap icon to <c>Checkpoint</c>; <c>reveal_minimap_1</c> reveals the minimap
/// within 20.</item>
/// <item>The change goes as a StateMachine component update (S→C 0x2f9, the component's index 4 and the creation
/// blob's StateMachine data, as PoE1's 0x2ba), or, with <see cref="RecreateCheckpoints"/>, as the object removed and
/// created again with the new states (0x2fa, 0x2f7; <c>create_state_checkpoint_state_1</c> shows it lit, without the
/// activation animation).</item>
/// <item>The checkpoint activated or walked by last is the player's current one: S→C 0x6b names it
/// (<see cref="InstanceCheckpointsPoe2.CurrentCheckpoint"/>; the client sets its <c>checkpoint_state</c> to 2 and the
/// previous one's back to 1), on entering and at each change (<see cref="SendCurrentCheckpoint"/>).</item>
/// <item>Resurrect at Checkpoint revives beside the current checkpoint, else at the area's entry point. The lit
/// checkpoints (their order among the area's checkpoints) come from and go to the caller (<c>checkpoints</c>,
/// <c>onCheckpoints</c>), the current one last, so it survives a new session.</item>
/// <item>Travel (<see cref="CheckpointTravel"/>; the client's own mechanism, PORTING-POE2.md wave 86, "The client's
/// checkpoint travel"): the server keeps the client's list of the area's destinations, the activated waypoint (number 0)
/// and each lit checkpoint (its position among the area's checkpoints + 1), S→C wire 0x355
/// (<see cref="InstanceCheckpointsPoe2.List"/>): on entering, when it changes, and when the client asks (C→S wire 0x354).
/// A click on a lit checkpoint walks up to it and opens the area map (S→C 0x98 kind 0x2a,
/// <see cref="InstanceCheckpointsPoe2.OpenMap"/>) with that checkpoint as "You are here"; the map's nodes are the list. A
/// node clicked sends C→S wire 0x356 with its number; standing at a lit checkpoint, the server puts the player beside the
/// destination (S→C 0x1dd) and makes a checkpoint the current one.</item>
/// <item>Each checkpoint blocks the server's walk estimate over its footprint (<see cref="CheckpointFootprint"/>), as the
/// .ot's Positioned (<c>object_size = 2</c>, <c>blocking = true</c>) makes the client's walk stop there.</item>
/// </list>
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>How near (in cells, each axis) the walk estimate must come to a checkpoint to activate it by walking up to
    /// it: the waypoint's range. The interaction distance alone (12) was too short live (2026-12-25). Ours: nothing found
    /// in the client gives the real server's range.</summary>
    public const int CheckpointApproachRange = WaypointActivationReach;

    /// <summary>How near (in cells, each axis) the player must stand to a checkpoint to use it (travel): the .ot's
    /// interaction_distance_override 10 plus its object_size 2.</summary>
    public const int CheckpointActivationReach = 12;

    /// <summary>How far from a checkpoint's centre (in cells) Resurrect at Checkpoint and a travel place the player: past
    /// its footprint (the checkpoint blocks).</summary>
    public const int CheckpointRespawnOffset = 4;

    /// <summary>The checkpoint's footprint on the server's walk estimate: the cells within this many of its cell (each
    /// axis), its .ot object_size. The client's object test blocks a square (Chebyshev distance against the size).</summary>
    public const int CheckpointFootprint = 2;

    /// <summary>Whether the checkpoints' footprints block the walk estimate (env Game_POE2_CHECKPOINT_BLOCK=0 turns it off).</summary>
    public static readonly bool CheckpointsBlockWalk = Environment.GetEnvironmentVariable("Game_POE2_CHECKPOINT_BLOCK") != "0";

    /// <summary>The checkpoint's lit state (CheckpointBase.ot: <c>define_shared_checkpoint_state = "checkpoint_state = 0"</c>).</summary>
    public const string CheckpointState = "checkpoint_state";

    /// <summary>The checkpoint's minimap reveal (<c>on_or_create_state_reveal_minimap_1 = RevealMinimapInRadius(20)</c>).</summary>
    public const string RevealMinimapState = "reveal_minimap";

    // The server object index of each of the area's checkpoints, in the capture's order.
    private int[] _checkpoints = [];
    // The checkpoints activated, as positions in _checkpoints, the current one last.
    private readonly List<int> _activatedCheckpoints = [];
    // The checkpoint the player activated, walked by or travelled to last (a position in _checkpoints), or -1.
    private int _lastCheckpoint = -1;
    private Action<IReadOnlyList<int>>? _onCheckpoints;

    /// <summary>Send a checkpoint's activation as the object removed and created again instead of a StateMachine
    /// update (Gateway: <c>Game_POE2_CHECKPOINT_RECREATE=1</c>).</summary>
    public bool RecreateCheckpoints { get; init; }

    /// <summary>Name the current checkpoint to the client (S→C 0x6b) on entering and at each change (Gateway:
    /// <c>Game_POE2_CHECKPOINT_CURRENT=1</c> turns it on; off there by default until seen live).</summary>
    public bool SendCurrentCheckpoint { get; init; } = true;

    /// <summary>Travel between lit checkpoints on the area map: the destination list (0x355), the map opened by a click on
    /// a lit checkpoint (0x98 kind 0x2a) and the pick (0x356) (Gateway: <c>Game_POE2_CHECKPOINT_TRAVEL=0</c> turns it
    /// off; a click then only activates).</summary>
    public bool CheckpointTravel { get; init; } = true;

    /// <summary>Called with each checkpoint travel decision (the Gateway logs them).</summary>
    public Action<string>? CheckpointLog { get; set; }

    // What the destination list last sent (0x355) held: the lit checkpoints' count and the waypoint, to send it again
    // only when that changes.
    private (int Lit, bool Waypoint)? _sentDestinations;

    /// <summary>The activated checkpoints (positions among the area's checkpoints), the current one last.</summary>
    public IReadOnlyList<int> ActivatedCheckpoints { get { lock (_lock) return [.. _activatedCheckpoints]; } }

    /// <summary>The server object index of the area's k-th checkpoint.</summary>
    public int CheckpointObject(int k) { lock (_lock) return _checkpoints[k]; }

    /// <summary>The checkpoint Resurrect at Checkpoint revives at (a position among the area's checkpoints), or -1.</summary>
    public int LastCheckpoint { get { lock (_lock) return _lastCheckpoint; } }

    /// <summary>Whether the checkpoints lit before (saved) are created unlit and lit by a StateMachine update once the area
    /// is entered, as an activation is (env Game_POE2_CHECKPOINT_RELIGHT=0 creates them lit). Live 2026-11-30: created
    /// lit, they showed unlit after a server restart, while the activation's update shows them lit.</summary>
    public static bool RelightCheckpoints { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_CHECKPOINT_RELIGHT") != "0";

    // The saved lit checkpoints still to light by an update on entering (RelightCheckpoints).
    private readonly List<int> _relight = [];

    private void InitCheckpoints(IEnumerable<int>? activated, Action<IReadOnlyList<int>>? onCheckpoints)
    {
        _onCheckpoints = onCheckpoints;
        _checkpoints = [.. _objects.Select((o, i) => (o, i)).Where(p => p.o.IsCheckpoint).Select(p => p.i)];
        foreach (int k in activated ?? [])
        {
            if (k < 0 || k >= _checkpoints.Length || _activatedCheckpoints.Contains(k)) continue;
            _activatedCheckpoints.Add(k);
            if (RelightCheckpoints) _relight.Add(k);
            else _objects[_checkpoints[k]] = Lit(_objects[_checkpoints[k]]);
            _lastCheckpoint = k;
        }
    }

    private static ServerObjectPoe2 Lit(ServerObjectPoe2 checkpoint) =>
        checkpoint.WithState(CheckpointState, 1).WithState(RevealMinimapState, 1);

    // The walk estimate's walkability: the terrain's, and with CheckpointsBlockWalk not inside a checkpoint's footprint.
    private Func<int, int, bool>? WithCheckpointFootprints(Func<int, int, bool>? walkable)
    {
        if (!CheckpointsBlockWalk || _checkpoints.Length == 0) return walkable;
        var cells = _checkpoints.Select(i => (_objects[i].GridX, _objects[i].GridY)).ToArray();
        return (x, y) =>
        {
            foreach (var (cx, cy) in cells)
                if (Math.Abs(x - cx) <= CheckpointFootprint && Math.Abs(y - cy) <= CheckpointFootprint) return false;
            return walkable is null || walkable(x, y);
        };
    }

    // Entering: the current checkpoint, after the objects (the client also sets it on an object created later).
    private IEnumerable<byte[]> CheckpointMessages()
    {
        // The saved lit ones, created unlit (RelightCheckpoints): lit now, as an activation shows it.
        foreach (int k in _relight)
        {
            int i = _checkpoints[k];
            _objects[i] = Lit(_objects[i]);
            if (_objects[i].ComponentIndex("StateMachine") is int component and >= 0)
                yield return InstanceProgressionPoe2.ComponentUpdate(ServerObjectId(i), (byte)component, _objects[i].StateMachineData());
        }
        _relight.Clear();
        if (SendCurrentCheckpoint && _lastCheckpoint >= 0)
            yield return InstanceCheckpointsPoe2.CurrentCheckpoint(ServerObjectId(_checkpoints[_lastCheckpoint]));
        foreach (var m in DestinationsIfChanged()) yield return m;
    }

    // Walking up to a checkpoint activates it (once) and makes it the current one; walking by a lit one makes it the
    // current one too.
    private IEnumerable<byte[]> CheckpointTick(double now)
    {
        if (_checkpoints.Length == 0) yield break;
        var (x, y) = Walk.Cell(now);
        for (int k = 0; k < _checkpoints.Length; k++)
        {
            var c = _objects[_checkpoints[k]];
            if (Math.Abs(c.GridX - x) > CheckpointApproachRange || Math.Abs(c.GridY - y) > CheckpointApproachRange) continue;
            foreach (var m in ActivateCheckpoint(k)) yield return m;
        }
        // The area's waypoint activated since (it is destination 0).
        foreach (var m in DestinationsIfChanged()) yield return m;
    }

    // Activates the k-th checkpoint: its states lit, the client told (a StateMachine update or the object again), the
    // list handed to the caller; then it is the current one.
    private IEnumerable<byte[]> ActivateCheckpoint(int k)
    {
        if (!_activatedCheckpoints.Contains(k))
        {
            _activatedCheckpoints.Add(k);
            int i = _checkpoints[k];
            _objects[i] = Lit(_objects[i]);
            _onCheckpoints?.Invoke([.. _activatedCheckpoints]);
            if (RecreateCheckpoints)
                foreach (var m in ObjectAgain(i)) yield return m;
            else if (_objects[i].ComponentIndex("StateMachine") is int component and >= 0)
                yield return InstanceProgressionPoe2.ComponentUpdate(ServerObjectId(i), (byte)component, _objects[i].StateMachineData());
            foreach (var m in DestinationsIfChanged()) yield return m;
        }
        foreach (var m in MakeCurrent(k)) yield return m;
    }

    // Makes the lit k-th checkpoint the current one: last in the list (saved when that changes its order) and named to
    // the client (0x6b). Nothing when it is the current one already.
    private IEnumerable<byte[]> MakeCurrent(int k)
    {
        if (_lastCheckpoint == k) yield break;
        _lastCheckpoint = k;
        if (_activatedCheckpoints.Count > 0 && _activatedCheckpoints[^1] != k && _activatedCheckpoints.Remove(k))
        {
            _activatedCheckpoints.Add(k);
            _onCheckpoints?.Invoke([.. _activatedCheckpoints]);
        }
        if (SendCurrentCheckpoint) yield return InstanceCheckpointsPoe2.CurrentCheckpoint(ServerObjectId(_checkpoints[k]));
    }

    // The area's travel destinations as the client lists them (0x355): the waypoint once activated (number 0), then each
    // lit checkpoint by its position among the area's checkpoints + 1 (7 bits), a boss checkpoint with its flag.
    private List<InstanceCheckpointsPoe2.Destination> Destinations()
    {
        var list = new List<InstanceCheckpointsPoe2.Destination>();
        if (WaypointIsDestination)
            list.Add(new(InstanceCheckpointsPoe2.WaypointNumber, false, _objects[_waypointObject].GridX, _objects[_waypointObject].GridY));
        foreach (int k in _activatedCheckpoints.Where(k => k < MaxCheckpointNumber).Order())
        {
            var c = _objects[_checkpoints[k]];
            list.Add(new((byte)(k + 1), c.IsBossCheckpoint, c.GridX, c.GridY));
        }
        return list;
    }

    // The highest number the list's 7 bits carry.
    private const int MaxCheckpointNumber = 0x7f;

    private bool WaypointIsDestination => _waypointObject >= 0 && _area is not null && _waypoints.Contains(_area.Id);

    private byte[] DestinationList()
    {
        _sentDestinations = (_activatedCheckpoints.Count, WaypointIsDestination);
        return InstanceCheckpointsPoe2.List(Destinations());
    }

    // The list again when it changed (a checkpoint lit, the waypoint activated: lit checkpoints only ever add up);
    // nothing before a checkpoint is lit.
    private IEnumerable<byte[]> DestinationsIfChanged()
    {
        if (!CheckpointTravel || _activatedCheckpoints.Count == 0) yield break;
        if ((_activatedCheckpoints.Count, WaypointIsDestination) == _sentDestinations) yield break;
        yield return DestinationList();
    }

    // C→S wire 0x354 (the list asked for) and 0x356 (a node of the area map picked): the answer, or null for any other
    // message.
    private IReadOnlyList<byte[]>? HandleCheckpointMessage(ReadOnlySpan<byte> message, double now)
    {
        if (InstanceCheckpointsPoe2.IsListRequest(message))
            return CheckpointTravel && _checkpoints.Length > 0 ? [DestinationList()] : [];
        if (InstanceCheckpointsPoe2.ReadTravel(message) is byte number) return TravelByMap(number, now);
        return null;
    }

    // A click on a checkpoint, once the player has walked up to it: it is activated (or made current), then, with travel
    // on, the area map opens with it as "You are here".
    private IEnumerable<byte[]> UseCheckpoint(int k)
    {
        foreach (var m in ActivateCheckpoint(k)) yield return m;
        if (!CheckpointTravel || k >= MaxCheckpointNumber) yield break;
        // The list with every opening, not only when it changed: live 2026-11-30 the map opened after a travel with no
        // nodes when no list had come since the last one (the screen builds its nodes from the list's event, +0x1cf0).
        yield return DestinationList();
        yield return InstanceCheckpointsPoe2.OpenMap(ServerObjectId(_checkpoints[k]), (byte)(k + 1));
    }

    // The node picked on the area map (0x356): standing within reach of a lit checkpoint, to another lit one (number
    // k + 1) or to the activated waypoint (number 0). The client checks nothing itself; anything else is refused.
    private IReadOnlyList<byte[]> TravelByMap(byte number, double now)
    {
        if (!CheckpointTravel || !InWorld || _playerLife <= 0) return Refused(number, "travel off, or not in the world");
        var here = Walk.Cell(now);
        if (!_activatedCheckpoints.Any(j => WithinReach(_objects[_checkpoints[j]], here)))
            return Refused(number, $"the player at ({here.X}, {here.Y}) stands at no lit checkpoint");
        if (number == InstanceCheckpointsPoe2.WaypointNumber)
        {
            if (!WaypointIsDestination) return Refused(number, "the area's waypoint is not activated");
            var w = _objects[_waypointObject];
            if (WithinReach(w, here)) return Refused(number, "already at the waypoint");
            CheckpointLog?.Invoke($"checkpoint travel to the waypoint at ({w.GridX}, {w.GridY})");
            return TravelBeside(_waypointObject, now);
        }
        int k = number - 1;
        if (k >= _checkpoints.Length || !_activatedCheckpoints.Contains(k)) return Refused(number, "not a lit checkpoint");
        var c = _objects[_checkpoints[k]];
        if (WithinReach(c, here)) return Refused(number, "already at it");
        CheckpointLog?.Invoke($"checkpoint travel to checkpoint {k} at ({c.GridX}, {c.GridY})");
        return TravelToCheckpoint(k, now);
    }

    private IReadOnlyList<byte[]> Refused(byte number, string why)
    {
        CheckpointLog?.Invoke($"checkpoint travel to number {number} refused: {why}");
        return [];
    }

    private static bool WithinReach(ServerObjectPoe2 checkpoint, (int X, int Y) cell) =>
        Math.Abs(checkpoint.GridX - cell.X) <= CheckpointActivationReach && Math.Abs(checkpoint.GridY - cell.Y) <= CheckpointActivationReach;

    /// <summary>Travels to the area's k-th checkpoint if it is lit: the player's actions end, it is put beside the
    /// checkpoint (S→C 0x1dd) and the checkpoint becomes its current one (0x6b). Empty for an unlit or unknown one.</summary>
    public IReadOnlyList<byte[]> TravelToCheckpoint(int k, double now)
    {
        lock (_lock)
        {
            if (k < 0 || k >= _checkpoints.Length || !_activatedCheckpoints.Contains(k) || !InWorld || _playerLife <= 0) return [];
            var sent = new List<byte[]>(TravelBeside(_checkpoints[k], now));
            sent.AddRange(MakeCurrent(k));
            return sent;
        }
    }

    // The player's actions end and it is put beside the i-th server object (S→C 0x1dd), on the side it came from.
    private IReadOnlyList<byte[]> TravelBeside(int i, double now)
    {
        var stop = EndActionsForTeleport(now);
        _talk = null;
        var (x, y) = Beside(_objects[i], Walk.Cell(now));
        Walk.Place(x, y, now);
        _lift = null;   // a ride leads nowhere from here
        return [.. stop, InstanceMovementPoe2.Teleport(PlayerId, x, y)];
    }

    // Where Resurrect at Checkpoint revives: beside the current checkpoint (BesideCheckpoint), else where the player is
    // placed now (its entry point).
    private (int X, int Y) RespawnCell() =>
        _lastCheckpoint < 0 ? (_player.GridX, _player.GridY) : BesideCheckpoint(_lastCheckpoint, (_player.GridX, _player.GridY));

    // A cell beside the k-th checkpoint on the side facing `toward` (the area's entry point for a revive, the place left
    // for a travel): the nearest walkable cell from CheckpointRespawnOffset cells out to the activation reach, alternating
    // either side. Some stand on a wide pedestal that is not walkable: 10 cells in MapSanctuary and MapOrnateChambers.
    private (int X, int Y) BesideCheckpoint(int k, (int X, int Y) toward) => Beside(_objects[_checkpoints[k]], toward);

    // The same beside any server object (the waypoint for a travel to it).
    private (int X, int Y) Beside(ServerObjectPoe2 c, (int X, int Y) toward)
    {
        double dx = toward.X - c.GridX, dy = toward.Y - c.GridY, length = Math.Sqrt(dx * dx + dy * dy);
        double start = length > 0 ? Math.Atan2(dy, dx) : 0;
        for (int r = CheckpointRespawnOffset; r <= CheckpointActivationReach; r++)
            for (int step = 0; step < 16; step++)
            {
                // Alternate either side of the direction: 0, +22.5°, −22.5°, +45° ...
                double angle = start + (step % 2 == 0 ? 1 : -1) * ((step + 1) / 2) * Math.PI / 8;
                int x = c.GridX + (int)Math.Round(r * Math.Cos(angle)), y = c.GridY + (int)Math.Round(r * Math.Sin(angle));
                if (_walkable is null || _walkable(x, y)) return (x, y);
            }
        return (c.GridX, c.GridY + CheckpointRespawnOffset);
    }
}
