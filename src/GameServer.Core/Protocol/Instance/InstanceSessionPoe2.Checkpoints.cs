namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The area's checkpoints (<c>Metadata/MiscellaneousObjects/Checkpoint</c>, CheckpointBase.ot; PORTING-POE2.md, build 26744644,
/// "Checkpoints"). The level places them (5 in Clearfell, 6 in the Grelwood); they are created
/// with the other server objects, their StateMachine's <c>checkpoint_state</c> and <c>reveal_minimap</c> at 0.
/// <list type="bullet">
/// <item>Walking within <see cref="CheckpointActivationReach"/> cells of one activates it, the server's decision as for
/// the waypoint (the client sends nothing for an approach; a click is C→S 0x1a5 with the checkpoint as target and walks
/// there first). The server sets both states to 1: the .ot's <c>on_state_checkpoint_state_1</c> plays <c>activate</c>
/// then <c>idle_on</c> and turns the minimap icon to <c>Checkpoint</c>; <c>reveal_minimap_1</c> reveals the minimap
/// within 20.</item>
/// <item>The change goes as a StateMachine component update (S→C 0x2f9, the component's index 4 and the creation
/// blob's StateMachine data, as PoE1's 0x2ba), or, with <see cref="RecreateCheckpoints"/>, as the object removed and
/// created again with the new states (0x2fa, 0x2f7; <c>create_state_checkpoint_state_1</c> shows it lit, without the
/// activation animation). Which one the client takes is to be checked live.</item>
/// <item>Resurrect at Checkpoint revives beside the checkpoint the player activated or passed last, else at the
/// area's entry point. The activated checkpoints (their order among the area's checkpoints) come from and go to the
/// caller (<c>checkpoints</c>, <c>onCheckpoints</c>), the Gateway keeping them per area instance.</item>
/// </list>
/// Travel between checkpoints (a click on a lit one) is not done: its C→S message is not known.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>How near (in cells, each axis) the walk estimate must come to a checkpoint to activate it: the .ot's
    /// interaction_distance_override 10 plus its object_size 2. A guess, to check live.</summary>
    public const int CheckpointActivationReach = 12;

    /// <summary>How far from a checkpoint's centre (in cells) Resurrect at Checkpoint places the player: past its
    /// object_size 2 (the checkpoint blocks).</summary>
    public const int CheckpointRespawnOffset = 4;

    /// <summary>The checkpoint's lit state (CheckpointBase.ot: <c>define_shared_checkpoint_state = "checkpoint_state = 0"</c>).</summary>
    public const string CheckpointState = "checkpoint_state";

    /// <summary>The checkpoint's minimap reveal (<c>on_or_create_state_reveal_minimap_1 = RevealMinimapInRadius(20)</c>).</summary>
    public const string RevealMinimapState = "reveal_minimap";

    // The server object index of each of the area's checkpoints, in the capture's order.
    private int[] _checkpoints = [];
    // The checkpoints activated, as positions in _checkpoints, in activation order.
    private readonly List<int> _activatedCheckpoints = [];
    // The checkpoint the player activated or walked by last (a position in _checkpoints), or -1.
    private int _lastCheckpoint = -1;
    private Action<IReadOnlyList<int>>? _onCheckpoints;

    /// <summary>Send a checkpoint's activation as the object removed and created again instead of a StateMachine
    /// update (Gateway: <c>Game_POE2_CHECKPOINT_RECREATE=1</c>).</summary>
    public bool RecreateCheckpoints { get; init; }

    /// <summary>The activated checkpoints (positions among the area's checkpoints), in activation order.</summary>
    public IReadOnlyList<int> ActivatedCheckpoints { get { lock (_lock) return [.. _activatedCheckpoints]; } }

    /// <summary>The server object index of the area's k-th checkpoint.</summary>
    public int CheckpointObject(int k) { lock (_lock) return _checkpoints[k]; }

    /// <summary>The checkpoint Resurrect at Checkpoint revives at (a position among the area's checkpoints), or -1.</summary>
    public int LastCheckpoint { get { lock (_lock) return _lastCheckpoint; } }

    private void InitCheckpoints(IEnumerable<int>? activated, Action<IReadOnlyList<int>>? onCheckpoints)
    {
        _onCheckpoints = onCheckpoints;
        _checkpoints = [.. _objects.Select((o, i) => (o, i)).Where(p => p.o.IsCheckpoint).Select(p => p.i)];
        foreach (int k in activated ?? [])
        {
            if (k < 0 || k >= _checkpoints.Length || _activatedCheckpoints.Contains(k)) continue;
            _activatedCheckpoints.Add(k);
            _objects[_checkpoints[k]] = Lit(_objects[_checkpoints[k]]);
            _lastCheckpoint = k;
        }
    }

    private static ServerObjectPoe2 Lit(ServerObjectPoe2 checkpoint) =>
        checkpoint.WithState(CheckpointState, 1).WithState(RevealMinimapState, 1);

    // Walking up to a checkpoint activates it (once) and makes it the one to revive at; walking by a lit one makes it
    // that one too.
    private IEnumerable<byte[]> CheckpointTick(double now)
    {
        if (_checkpoints.Length == 0) yield break;
        var (x, y) = Walk.Cell(now);
        for (int k = 0; k < _checkpoints.Length; k++)
        {
            var c = _objects[_checkpoints[k]];
            if (Math.Abs(c.GridX - x) > CheckpointActivationReach || Math.Abs(c.GridY - y) > CheckpointActivationReach) continue;
            foreach (var m in ActivateCheckpoint(k)) yield return m;
        }
    }

    // Activates the k-th checkpoint: its states lit, the client told (a StateMachine update or the object again), the
    // list handed to the caller. Only makes it the last one when it is lit already.
    private IEnumerable<byte[]> ActivateCheckpoint(int k)
    {
        _lastCheckpoint = k;
        if (_activatedCheckpoints.Contains(k)) yield break;
        _activatedCheckpoints.Add(k);
        int i = _checkpoints[k];
        _objects[i] = Lit(_objects[i]);
        _onCheckpoints?.Invoke([.. _activatedCheckpoints]);
        if (RecreateCheckpoints)
        {
            foreach (var m in ObjectAgain(i)) yield return m;
            yield break;
        }
        int component = _objects[i].ComponentIndex("StateMachine");
        if (component < 0) yield break;
        yield return InstanceProgressionPoe2.ComponentUpdate(ServerObjectId(i), (byte)component, _objects[i].StateMachineData());
    }

    // Where Resurrect at Checkpoint revives: beside the last checkpoint, on the side facing the area's entry point
    // (the first walkable cell CheckpointRespawnOffset..+4 cells out), else the entry point itself.
    private (int X, int Y) RespawnCell()
    {
        if (_lastCheckpoint < 0) return (_player.GridX, _player.GridY);
        var c = _objects[_checkpoints[_lastCheckpoint]];
        double dx = _player.GridX - c.GridX, dy = _player.GridY - c.GridY, length = Math.Sqrt(dx * dx + dy * dy);
        double start = length > 0 ? Math.Atan2(dy, dx) : 0;
        for (int r = CheckpointRespawnOffset; r <= CheckpointRespawnOffset + 4; r++)
            for (int step = 0; step < 16; step++)
            {
                // Alternate either side of the direction to the entry point: 0, +22.5°, −22.5°, +45° ...
                double angle = start + (step % 2 == 0 ? 1 : -1) * ((step + 1) / 2) * Math.PI / 8;
                int x = c.GridX + (int)Math.Round(r * Math.Cos(angle)), y = c.GridY + (int)Math.Round(r * Math.Sin(angle));
                if (_walkable is null || _walkable(x, y)) return (x, y);
            }
        return (c.GridX, c.GridY + CheckpointRespawnOffset);
    }
}
