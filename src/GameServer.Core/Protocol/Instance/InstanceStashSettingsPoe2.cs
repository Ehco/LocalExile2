using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The stash tab settings beside name and colour, as client 1.0.1 (build 27643583) sends them: affinities (C→S 0xf4, wire
/// 0x102), the public flag (0xef, wire 0xfd), a folder deleted (0xf2, wire 0x100) or made with a name and tabs (0xf3, wire
/// 0x101); and the numbering of the tab buttons, which the client sends as 0xec (<see cref="Poe2ClientMessages.StashTabOrderId"/>,
/// wire 0xfa). The settings window's confirm (0x140300cc0) sends, in this order and only what changed: affinities, name
/// (0xed), colour (0xee), public, the folder (0xf1). Static reading; the numbering also matches the live 0xec of
/// 2026-11-29 after "Create new folder".
/// </summary>
public static class InstanceStashSettingsPoe2
{
    public const ushort PublicId = 0xef, DeleteFolderId = 0xf2, NamedFolderId = 0xf3, AffinitiesId = 0xf4;
    public const int PublicLength = 15, DeleteFolderLength = 6;

    /// <summary>The tab index of an affinity change that is of no tab (0x1402f53d0: the global switches 0x16 to 0x18, which
    /// no StashTabAffinities row of PoE2 has).</summary>
    public const ushort NoTab = 0xffff;

    /// <summary>C→S 0xef (15 bytes; builder 0x1424ebb00, which sets or clears its record's +0x3d bit 0x08 itself): u8 route,
    /// u8 stash kind, u16 BE tab, u64 raw (a sub-stash, 0 otherwise), u8 on.</summary>
    public static (byte Kind, ushort Tab, bool On)? ReadPublic(ReadOnlySpan<byte> m) =>
        m.Length == PublicLength && BinaryPrimitives.ReadUInt16BigEndian(m) == PublicId
            ? (m[3], BinaryPrimitives.ReadUInt16BigEndian(m[4..]), m[14] != 0) : null;

    /// <summary>C→S 0xf2 (6 bytes; from a folder's settings window 0x140301b20): u8 route, u8 stash kind, u16 BE folder
    /// index. The client puts the folder's tabs out of it itself, then sends.</summary>
    public static (byte Kind, ushort Folder)? ReadDeleteFolder(ReadOnlySpan<byte> m) =>
        m.Length == DeleteFolderLength && BinaryPrimitives.ReadUInt16BigEndian(m) == DeleteFolderId
            ? (m[3], BinaryPrimitives.ReadUInt16BigEndian(m[4..])) : null;

    /// <summary>C→S 0xf3 (builder 0x1424eb380, from the panel's dialog 0x140c9f2c0; writer 0x142172720): u8 route, u8 stash
    /// kind, wstr name, u16 BE n, n × u16 BE tab index: a new folder of that name with these tabs. The client changes
    /// nothing itself, so the tab list is the answer.</summary>
    public static (byte Kind, string Name, IReadOnlyList<ushort> Tabs)? ReadNamedFolder(ReadOnlySpan<byte> m)
    {
        if (m.Length < 2 || BinaryPrimitives.ReadUInt16BigEndian(m) != NamedFolderId || NamedFolderLength(m) != m.Length) return null;
        var r = new LoginReader(m);
        r.U16(); r.U8();
        byte kind = r.U8();
        string name = r.WStr();
        var tabs = new ushort[r.U16()];
        for (int i = 0; i < tabs.Length; i++) tabs[i] = r.U16();
        return (kind, name, tabs);
    }

    /// <summary>The length of a C→S 0xf3 at the start of <paramref name="data"/>: int.MaxValue until all of it arrived, null
    /// for a name the client would not send.</summary>
    public static int? NamedFolderLength(ReadOnlySpan<byte> data)
    {
        try
        {
            var r = new LoginReader(data);
            r.U16(); r.U8(); r.U8(); r.WStr();
            int tabs = r.U16();
            return r.Short || r.Position + 2 * tabs > data.Length ? int.MaxValue : r.Position + 2 * tabs;
        }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>C→S 0xf4 (7 + 2n bytes; builder 0x1424eb5a0, writer 0x142172970): u8 route, u8 stash kind, u16 BE tab, u8 n,
    /// n × (u8 affinity, u8 on). The client applies each to its own records first, so nothing is answered. For an affinity
    /// another tab has, the settings window first sends "off" for that tab: an affinity has one tab.</summary>
    public static (byte Kind, ushort Tab, IReadOnlyList<(byte Affinity, bool On)> Changes)? ReadAffinities(ReadOnlySpan<byte> m)
    {
        if (m.Length < 7 || BinaryPrimitives.ReadUInt16BigEndian(m) != AffinitiesId || AffinitiesLength(m) != m.Length) return null;
        var changes = new List<(byte, bool)>();
        for (int i = 7; i < m.Length; i += 2) changes.Add((m[i], m[i + 1] != 0));
        return (m[3], BinaryPrimitives.ReadUInt16BigEndian(m[4..]), changes);
    }

    /// <summary>The length of a C→S 0xf4 at the start of <paramref name="data"/>; int.MaxValue until its count arrived.</summary>
    public static int AffinitiesLength(ReadOnlySpan<byte> data) => data.Length < 7 ? int.MaxValue : 7 + 2 * data[6];

    /// <summary>The record flags (+0x3d) of a tab's settings.</summary>
    public static InstanceStash.TabFlags FlagsOf(SavedStashTabSettings? settings) =>
        settings is { Public: true } ? InstanceStash.TabFlags.Bit3 : InstanceStash.TabFlags.None;

    /// <summary>
    /// The positions (record +0x38) of a kind's tabs (by storage index) and folders (by their place in
    /// <paramref name="folders"/>), numbered as the panel numbers its buttons (0x140c9c7d0): one count over the top-level
    /// buttons in order, a folder taking a number before its tabs. A list sent with exactly these numbers is not renumbered
    /// by the client. The order is the saved positions'; a tab without one (new, or nothing saved) comes after them in
    /// storage order, a folder without one stands where its first tab was. A folder without tabs has no button: 0.
    /// The Merchant's list counts from its lowest saved position: the client puts a folder of its own before the tabs.
    /// </summary>
    public static (IReadOnlyDictionary<int, ushort> Tabs, IReadOnlyList<ushort> Folders) Number(IReadOnlyList<SavedStashFolder> folders,
        IReadOnlyList<SavedStashTab> bought, IReadOnlyList<SavedStashTabSettings>? settings, byte kind)
    {
        const int Unplaced = 0x10000;   // after every position a u16 can name
        var saved = new Dictionary<int, int>();
        foreach (var s in settings ?? [])
            if (s.Position is int position) saved.TryAdd(s.Tab, position);
        int Key(int tab) => saved.TryGetValue(tab, out int position) ? position : Unplaced + tab;

        var loose = InstanceStashPoe2.ListedTabs(bought, kind).ToHashSet();
        var buttons = new List<(int Key, int Folder, List<int> Tabs)>();
        for (int f = 0; f < folders.Count; f++)
        {
            List<int> inside = [.. folders[f].Tabs.Where(loose.Remove).OrderBy(Key).ThenBy(t => t)];
            if (inside.Count > 0) buttons.Add((folders[f].Position ?? Key(inside[0]), f, inside));
        }
        buttons.AddRange(loose.Select(t => (Key(t), -1, new List<int> { t })));

        var tabs = new Dictionary<int, ushort>();
        var placed = new ushort[folders.Count];
        int next = kind == InstanceStashPoe2.TradeKind && loose.Where(saved.ContainsKey).Select(Key).DefaultIfEmpty(0).Min() is var first ? first : 0;
        foreach (var button in buttons.OrderBy(b => b.Key).ThenBy(b => b.Folder).ThenBy(b => b.Tabs[0]))
        {
            if (button.Folder >= 0) placed[button.Folder] = (ushort)next++;
            foreach (int tab in button.Tabs) tabs[tab] = (ushort)next++;
        }
        return (tabs, placed);
    }
}
