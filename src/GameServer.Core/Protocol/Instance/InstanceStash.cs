using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;


public static class InstanceStash
{
    public const uint NoAffinity = 0x16;

    /// <summary>The 0x136 / 0xc7 / 0xc8 stash kind: the personal stash (0), the guild stash (1), trade tabs (2); instance
    /// +0xc498 / +0xc4b0 / +0xc4c8 (0x14216cf60).</summary>
    public const byte Personal = 0;
    /// <summary>The guild stash: 0x136 / 0xc8 kind 1; S→C 0x7b kind 2 opens its panel (listener 0x140dcd780, tabs at instance +0xc4b0).</summary>
    public const byte Guild = 1, OpenGuildStashUi = 2;

    /// <summary>The guild stash tabs' inventory manager in S→C 0xc0 (instance +0xcb90); the personal stash uses 0.</summary>
    public const byte GuildManager = 2;

    /// <summary>Tab record +0x3d flag bits (read by 0x141d4d1f0; meaning from the panel 0x140a88710 and the tab settings
    /// 0x14025b420).</summary>
    [Flags]
    public enum TabFlags : byte
    {
        None = 0,
        /// <summary>→ panel tab +0x38 bit 3.</summary>
        Bit0 = 0x01,
        /// <summary>A premium tab: the tab settings can rename and recolour it.</summary>
        Premium = 0x02,
        /// <summary>→ panel tab +0x38 bit 6. On PoE2 the settings window's "public" box: C→S 0xef sets and clears it (1.0.1
        /// builder 0x1424ebb00; that it is the public one is inferred from the window's label).</summary>
        Bit3 = 0x08,
        /// <summary>A u8 (+0x3c) follows the record.</summary>
        HasByte = 0x10,
        /// <summary>A u64 (+0x00) follows; such a tab is left out of the panel. On PoE2 the u64 is a sub-stash key (PoE2
        /// reader 0x141cf0030): the record is a sub-stash of the tab its parent (+0x3a) names (<see cref="Tab.SubStash"/>).</summary>
        Hidden = 0x20,
        /// <summary>Four affinity bytes (+0x3f, a bitset of StashTabAffinityId rows) follow.</summary>
        Affinities = 0x40,
    }

    /// <summary>One stash tab (a 0x68-byte record, 0x141d4d1f0). Index: its place in the list, which C→S 0xc7 and S→C 0xc8
    /// name. Inventory: its inventory id in manager 0 (+0x28). Type: a StashType row (+0x34: 0 NormalStash, 1
    /// PremiumStash, 3 CurrencyStash, 7 QuadStash, 16 Folder …). Position: its place among the tab buttons (+0x38; the
    /// panel sends C→S 0xcc when it differs from the button order). Parent: the folder tab's index, 0xffff none (+0x3a).
    /// Loaded (flag bit 9, +0x3e bit 1): the contents are known; S→C 0xc8 sets it. SubStash (PoE2): the record's u64
    /// (+0x00, flag 0x20), a sub-stash key of the tab <paramref name="Parent"/> names (a Map tab's tier and page, a Unique
    /// tab's category); the panel gives it no button (0x140b13c20 skips flag 0x20) and the parent's page takes it
    /// (its vtable +0x420, from its init and from S→C 0xe8).</summary>
    public sealed record Tab(ushort Index, string Name, uint Inventory, byte Type, byte R, byte G, byte B,
        TabFlags Flags = TabFlags.None, ushort Position = 0, ushort Parent = 0xffff, uint Affinities = 0, bool Loaded = false,
        string Id = "", uint U2c = 0, ulong? SubStash = null);

    /// <summary>A tab record (0x141d4d1f0): u32 BE inventory id (+0x28), u32 BE (+0x2c, copied to the panel tab's +0x30),
    /// wstr name (+0x08), str id (+0x48), u16 BE position (+0x38), two flag bytes (+0x3d, +0x3e), u16 BE parent (+0x3a),
    /// u8 R, G, B (+0x30..+0x32), u8 type (+0x34); then by flags: u64 (0x20), u8 (0x10), 4 affinity bytes (0x40).</summary>
    public static LoginWriter WriteTab(LoginWriter w, Tab t)
    {
        var flags = t.Flags & ~(TabFlags.Hidden | TabFlags.HasByte | TabFlags.Affinities);
        if (t.Affinities != 0) flags |= TabFlags.Affinities;
        if (t.SubStash is not null) flags |= TabFlags.Hidden;
        w.U32(t.Inventory).U32(t.U2c).WStr(t.Name);
        StrNarrow(w, t.Id);
        w.U16(t.Position).U8((byte)flags).U8((byte)(t.Loaded ? 0x02 : 0)).U16(t.Parent).U8(t.R).U8(t.G).U8(t.B).U8(t.Type);
        // The u64 is read raw into +0x00 (0x141cf0030), so it goes little-endian.
        if (t.SubStash is ulong key) w.RawU64(key);
        // The affinity bitset is copied raw (memcpy to +0x3f), so it goes little-endian.
        if (t.Affinities != 0) w.U8((byte)t.Affinities).U8((byte)(t.Affinities >> 8)).U8((byte)(t.Affinities >> 16)).U8((byte)(t.Affinities >> 24));
        return w;
    }

    /// <summary>A tab list (0x1421ba150): u16 BE count, then the records.</summary>
    public static LoginWriter WriteTabs(LoginWriter w, IReadOnlyList<Tab> tabs)
    {
        w.U16((ushort)tabs.Count);
        foreach (var t in tabs) WriteTab(w, t);
        return w;
    }

    /// <summary>The narrow string of 0x1408402a0: u16 BE length, then the bytes.</summary>
    static void StrNarrow(LoginWriter w, string s)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(s);
        w.U16((ushort)bytes.Length).Bytes(bytes);
    }
}
