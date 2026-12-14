using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// NPC barks the server plays (S→C 0x1f2, <see cref="InstanceNpcsPoe2.TextAudio"/>; <see cref="Poe2Barks"/>): the Tree of
/// Souls' Hooded One calls for help when the player comes near him. The gateway turns it on by default
/// (Game_POE2_BARKS=0 turns it off).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The server's proximity barks are sent (<see cref="Poe2Barks.Proximity"/>).</summary>
    public bool Barks { get; init; }

    // The objects (by index) the player is within the bark radius of: a bark plays on entry, not while staying inside.
    private readonly HashSet<int> _insideBark = [];

    private IEnumerable<byte[]> BarkTick(double now)
    {
        if (!Barks) yield break;
        var (x, y) = Walk.Cell(now);
        for (int i = 0; i < _objects.Length; i++)
        {
            var o = _objects[i];
            if (Poe2Barks.Of(o.TypePath) is not { } bark) continue;
            long dx = o.GridX - x, dy = o.GridY - y;
            bool inside = dx * dx + dy * dy <= (long)bark.RadiusCells * bark.RadiusCells
                && o.Present(_questFlags) && (bark.DisableFlag is null || !_questFlags.Contains(bark.DisableFlag));
            if (!inside)
            {
                _insideBark.Remove(i);
                continue;
            }
            if (!_insideBark.Add(i)) continue;
            ushort line = bark.Lines[_random.Next(bark.Lines.Count)];
            yield return InstanceNpcsPoe2.TextAudio(ServerObjectId(i), bark.NpcRow, line);
        }
    }
}
