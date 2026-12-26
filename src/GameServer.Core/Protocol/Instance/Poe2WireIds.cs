using System.Buffers.Binary;
using System.Globalization;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The instance message ids of the client build in use, as shifts from the ids this code is written with: PoE2 0.5.5e's,
/// the ones in PORTING-POE2.md. A game update inserts message ids, which moves every id above them up while the
/// messages themselves keep their layouts (PORTING-POE2.md, wave 36). An entry (From, Delta) says that the ids from
/// <c>From</c> up, until the next entry, are <c>Delta</c> higher on the wire. Applied where bytes leave and arrive, so
/// the rest of the code keeps one numbering.
/// </summary>
public sealed class Poe2WireIds
{
    /// <summary>Wire ids are the code's ids (PoE2 0.5.5e).</summary>
    public static readonly Poe2WireIds Identity = new([]);

    /// <summary>PoE2 0.5.5f: three ids were inserted between 0x2e8 and 0x2f1, so the world group (change area 0x2f1,
    /// the frames 0x2f4 / 0x2f5, create object 0x2f7, ...) and everything above it are 3 higher. Seen live for 0x2f1,
    /// 0x2f4, 0x2f5, 0x2f7, 0x2f9, 0x324 and the client's 0x355 and 0x357; ids up to 0x2e8 did not move. Where exactly
    /// the three sit below 0x2f1 is not known: no id of 0x2e9–0x2f0 is used.</summary>
    public static readonly Poe2WireIds Client055f = new([(0x2f1, 3)]);

    /// <summary>PoE2 1.0.0 (Steam build 27347227): the readers' fingerprints (111 of 116 unchanged), the shape of the
    /// messages sent here (0x5a → 0x65, 0x14a → 0x15c, 0x14e → 0x160, 0x2db → 0x2fc) and what the client
    /// sends on entering (0xbc, 0x13d, 0x14c, 0x17a, 0x23d, 0x357). 0xa3 is 13 higher, seen live.
    /// <para>0xe8 (tab loaded) is 13 higher: in 1.0.1, where nothing below 0x31e moved, wire 0xf5 is the message whose handler
    /// (0x1424e588e) writes a tab's inventory and its loaded bit. Wire 0xf6 has the same fields but another handler, and its
    /// u32 is not big-endian. The client's 0xea is 14 higher (wire 0xf8); 0xe9 is uncertain and not used here.</para>
    /// <para>From 0x10b up the entries were checked against the messages build 27491293 builds and reads: an entry starts at the
    /// first id known to have its shift. The ids just below it that no pair pins are uncertain, and none of them is used here:
    /// 0x10c–0x113, 0x232–0x237, 0x24f–0x258, 0x2bb–0x2c2, 0x347–0x350, 0x358 and 0x36b–0x36d
    /// (Agents/docs/poe2-client-messages.md, "The 1.0 boundaries").</para>
    /// The buy 0xa9 came as 0xb8: two ids were added before
    /// it and the two after 0xaa, 0xab and 0xac, are gone (0xad is 13 higher again). The first of the added two, 0xb6, is
    /// the reward window's pick (<see cref="InstanceNpcsPoe2.RewardPickId"/>).</summary>
    public static readonly Poe2WireIds Client100 = new([(0x0e, 5), (0x55, 11), (0x96, 12), (0xa2, 13), (0xa9, 15), (0xad, 13), (0xe9, 14), (0x114, 18),
        (0x1c9, 19), (0x1d8, 21), (0x1fc, 24), (0x1ff, 25), (0x221, 27), (0x238, 28), (0x23e, 29), (0x248, 30), (0x259, 32), (0x2bb, 33), (0x2f1, 36), (0x30e, 38),
        (0x316, 39), (0x318, 45), (0x351, 47), (0x359, 48), (0x36e, 49)], removed: [0xab, 0xac],
        rewardPickWire: 0xb6);

    /// <summary>PoE2 1.0.1 (client built 2026-12-23): one id was inserted between wire 0x31e (remove object, unmoved) and 0x352
    /// (the weapon records, 0x351 in 1.0.0; the world factory 0x142586090 no longer makes 0x351). Seen live: the client's
    /// 0x351 and 0x357 as 0x381 and 0x387. Where exactly it sits is not known, so 0x31c and 0x31e are uncertain, and
    /// nothing above 0x387 has been checked.</summary>
    public static readonly Poe2WireIds Client101 = new([.. Client100._shifts.Where(s => s.From < 0x324), (0x324, 46),
        .. Client100._shifts.Where(s => s.From > 0x324).Select(s => (s.From, s.Delta + 1))], [.. Client100._removed], Client100._rewardPickWire);

    private readonly (ushort From, int Delta)[] _shifts;

    private readonly ushort[] _removed;

    // This message has no legacy number. Its internal id must never go through the ordinary shifts.
    private readonly ushort? _rewardPickWire;

    public Poe2WireIds(IEnumerable<(ushort From, int Delta)> shifts) : this(shifts, []) { }

    private Poe2WireIds(IEnumerable<(ushort From, int Delta)> shifts, ushort[] removed, ushort? rewardPickWire = null)
    {
        _removed = removed;
        _rewardPickWire = rewardPickWire;
        _shifts = [.. shifts.OrderBy(s => s.From)];
        for (int i = 0; i < _shifts.Length; i++)
        {
            int previous = i == 0 ? 0 : _shifts[i - 1].Delta;
            if ((_shifts[i].Delta < previous && removed.Length == 0) || (i > 0 && _shifts[i].From == _shifts[i - 1].From))
                throw new ArgumentException("id shifts must grow with the id: an update only inserts ids", nameof(shifts));
        }
    }

    /// <summary>Parses "9b:1,2f0:6": hexadecimal first id, decimal shift.</summary>
    public static Poe2WireIds Parse(string text) =>
        new(text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(part =>
        {
            string[] pair = part.Split(':');
            if (pair.Length != 2) throw new FormatException($"id shift '{part}' is not <hex id>:<shift>");
            return (ushort.Parse(pair[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                int.Parse(pair[1], CultureInfo.InvariantCulture));
        }));

    /// <summary>The id the client knows this message by.</summary>
    public ushort ToWire(ushort id)
    {
        if (id == InstanceNpcsPoe2.RewardPickId)
            return _rewardPickWire ?? throw new ArgumentOutOfRangeException(nameof(id), "No reward pick in this profile.");
        if (_removed.AsSpan().Contains(id))
            throw new ArgumentOutOfRangeException(nameof(id), $"Message 0x{id:x} was removed in this build.");
        int delta = 0;
        foreach (var (from, shift) in _shifts)
        {
            if (id < from) break;
            delta = shift;
        }
        return checked((ushort)(id + delta));
    }

    /// <summary>The code's id for a client id; false for an id the update added, which the code has no number for
    /// (unless it is one of the added ids the code handles, such as 1.0's reward pick).</summary>
    public bool TryFromWire(ushort wire, out ushort id)
    {
        if (wire == _rewardPickWire)
        {
            id = InstanceNpcsPoe2.RewardPickId;
            return true;
        }
        int from = 0, delta = 0;
        for (int i = 0; i <= _shifts.Length; i++)
        {
            int end = i < _shifts.Length ? _shifts[i].From : 0x10000;
            if (wire - delta >= from && wire - delta < end && !_removed.AsSpan().Contains((ushort)(wire - delta)))
            {
                if (wire - delta == InstanceNpcsPoe2.RewardPickId) break;
                id = (ushort)(wire - delta);
                return true;
            }
            if (i < _shifts.Length) (from, delta) = _shifts[i];
        }
        id = 0;
        return false;
    }

    /// <summary>A copy of an outgoing buffer with its id as the client knows it. In a buffer of inventories (0xdf, the
    /// entry's) every message's id is rewritten; they are 14 or, for a sub-stash, 22 bytes long.</summary>
    public byte[] ToWire(ReadOnlySpan<byte> message)
    {
        byte[] wire = message.ToArray();
        if (wire.Length < 2) return wire;
        bool inventories = BinaryPrimitives.ReadUInt16BigEndian(wire) == InstanceInventoriesPoe2.AddInventoryId;
        for (int at = 0; at < wire.Length;)
        {
            int length = inventories ? InstanceInventoriesPoe2.FirstAddInventoryLength(wire.AsSpan(at)) : wire.Length;
            BinaryPrimitives.WriteUInt16BigEndian(wire.AsSpan(at), ToWire(BinaryPrimitives.ReadUInt16BigEndian(wire.AsSpan(at))));
            at += length;
        }
        return wire;
    }
}
