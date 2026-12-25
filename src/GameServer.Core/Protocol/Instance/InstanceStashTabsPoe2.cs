using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Stash tabs bought in the microtransaction shop (PORTING-POE2.md, wave 57): which shop items are stash tabs and
/// the StashType each adds (ShopItemToStashId, through <see cref="Poe2StashLayouts"/>), the tabs' sizes (StashType
/// columns 3 and 4), and the tab settings' rename (C→S 0xed) and colour (C→S 0xee). A bought tab is a stash tab like the
/// four free ones: an inventory of manager 0, Inventories row 26 (StashInventoryId), id 0x800 + its index, listed after
/// them. A bundle of tabs (StashTabBundle, QuadTabBundle, the bundles that mix tabs and cosmetics) is a bundle like any
/// other (data/poe2/mtx-bundles.json, InstanceSessionPoe2.Bundles.cs), whose tab parts the session grants.
/// </summary>
public static class InstanceStashTabsPoe2
{
    /// <summary>StashType rows (data/poe2/stash-layouts.json "types", scripts/re/poe2/stash_layouts.py).</summary>
    public const byte NormalStash = Poe2StashLayouts.NormalStash, PremiumStash = Poe2StashLayouts.PremiumStash,
        CurrencyStash = Poe2StashLayouts.CurrencyStash, QuadStash = Poe2StashLayouts.QuadStash, EssenceStash = 8, FragmentStash = 9,
        DeliriumStash = 15, FlaskStash = 17, GemStash = 18, SocketableStash = 19, ExpeditionStash = 20, RitualStash = 21,
        BreachStash = 22, AbyssStash = 23, RelicStash = 24;

    /// <summary>A shop product that adds stash tabs: <paramref name="Count"/> tabs of StashType <paramref name="Type"/>.</summary>
    public sealed record Product(string Id, byte Type, int Count);

    /// <summary>The stash tab a shop item id adds (its ShopItemToStashId row), or null for any other item.</summary>
    public static Product? Find(Poe2StashLayouts layouts, string shopId, int count = 1) =>
        layouts.ShopType(shopId) is byte type ? new(shopId, type, count) : null;

    /// <summary>The most tabs a stash holds (the free ones included): the entry sends every tab's inventory and contents.</summary>
    public const int MaxTabs = 100;

    /// <summary>A tab's inventory size: StashType columns 3 and 4 (Normal and Premium 12 × 12, Quad 24 × 24; the special
    /// tabs count their slots' cells: Currency 53 × 4, Essence 88 × 4, Abyss 12 × 3 ...).</summary>
    public static (byte Width, byte Height) Size(Poe2StashLayouts layouts, byte type) => layouts.Size(type);

    public static InstanceInventoriesPoe2.Slot Slot(Poe2StashLayouts layouts, byte type)
    {
        var (w, h) = Size(layouts, type);
        return new(InstanceStashPoe2.TabRow, layouts.Inventory(type), w, h, false, false);
    }

    /// <summary>The slot of a tab type's sub-stashes: the tab's InventoryType (PoE1, live: with the general one the client
    /// refuses a drop on a page and hides the stack counts), at the sub-stash's own size.</summary>
    public static InstanceInventoriesPoe2.Slot SubStashSlot(Poe2StashLayouts layouts, byte type)
    {
        var (w, h) = layouts.SubStashSize(type);
        return new(InstanceStashPoe2.TabRow, layouts.Inventory(type), w, h, false, false);
    }

    /// <summary>Whether the tab settings may rename and recolour a tab of this type: every bought type but the normal one
    /// (record +0x3d bit 0x02, as PoE1's premium tabs).</summary>
    public static bool IsPremium(byte type) => type is not (NormalStash or InstanceStashPoe2.Folder);

    /// <summary>The name a new tab gets: its number for a normal or premium tab (as the free tabs "1" to "4"), else its
    /// StashType Id without "Stash" ("Currency", "Quad", "Essence" ...). The real game's names are not known.</summary>
    public static string DefaultName(Poe2StashLayouts layouts, byte type, int index) =>
        type == SocketableStash ? "Augment"   // its page's name in the game; the row's Id is the old one
        : type is NormalStash or PremiumStash || layouts.Type(type) is not { Id: { Length: > 0 } id }
            ? type switch { CurrencyStash => "Currency", QuadStash => "Quad", _ => $"{index + 1}" }
            : id.EndsWith("Stash", StringComparison.Ordinal) && id.Length > 5 ? id[..^5] : id;

    /// <summary>The colour the tab buttons get (the free tabs' brown).</summary>
    public const byte R = 0x7c, G = 0x54, B = 0x36;

    /// <summary>The tab record of bought tab <paramref name="saved"/> at <paramref name="index"/> of its list, stored at
    /// <paramref name="storage"/> (its inventory 0x800 + storage; <see cref="InstanceStashPoe2.ListedTabs"/>): loaded, as
    /// the free ones, its colour u32 (C→S 0xee) as the record's second u32 (+0x2c), which the client keeps it in.</summary>
    /// <param name="position">Its place among the tab buttons (+0x38; null: its index).</param>
    /// <param name="settings">Its affinities (+0x3f) and public flag, or null for none.</param>
    public static InstanceStash.Tab Record(int index, int storage, SavedStashTab saved, ushort parent, ushort? position = null,
        SavedStashTabSettings? settings = null) =>
        new((ushort)index, saved.Name, InstanceStashPoe2.TabInventoryId(storage), saved.Type, R, G, B,
            Flags: (IsPremium(saved.Type) ? InstanceStash.TabFlags.Premium : InstanceStash.TabFlags.None) | InstanceStashSettingsPoe2.FlagsOf(settings),
            Position: position ?? (ushort)index, Parent: parent, Affinities: settings?.Affinities ?? 0, Loaded: true, U2c: saved.Colour);

    public const ushort RenameTabId = 0xed, ColourTabId = 0xee;

    /// <summary>The longest name the tab settings send: the builder 0x142103490 sends nothing for more than 0x1f characters.</summary>
    public const int MaxNameLength = 31;

    /// <summary>
    /// C→S 0xed (builder 0x142103490, vtable 0x1434fc048, writer 0x141f4cec0): PoE1's 0xcd, a tab renamed. u8 route, u8
    /// stash kind (+0x18), u16 BE tab (+0x1a), u64 raw (+0x20: a map tab's sub-stash, 0 otherwise), wstr name (+0x28,
    /// 0x141d08330). The builder renames the record itself first (a map sub-stash through 0x142104120), then tells the
    /// panel (local player +0x4b0, 0x1421097e0).
    /// </summary>
    public static int? RenameTabLength(ReadOnlySpan<byte> m)
    {
        var r = new LoginReader(m);
        r.U16(); r.U8(); r.U8(); r.U16(); r.U32(); r.U32();
        r.WStr();
        return r.Short ? null : r.Position;
    }

    public static (byte Kind, ushort Tab, ulong Sub, string Name)? ReadRenameTab(ReadOnlySpan<byte> m)
    {
        if (m.Length < 2 || BinaryPrimitives.ReadUInt16BigEndian(m) != RenameTabId || RenameTabLength(m) != m.Length) return null;
        var r = new LoginReader(m);
        r.U16(); r.U8();
        byte kind = r.U8();
        ushort tab = r.U16();
        ulong sub = BinaryPrimitives.ReadUInt64LittleEndian(m[6..]);
        r.U32(); r.U32();
        return (kind, tab, sub, r.WStr());
    }

    public const int ColourTabLength = 18;

    /// <summary>
    /// C→S 0xee (18 bytes; built inline by the tab settings at 0x1402ac07c, vtable 0x1434fb5c8, writer 0x141f4d2f0):
    /// PoE1's 0xce, a tab's colour. u8 route, u8 stash kind (+0x18), u16 BE tab (+0x1a), u64 raw (+0x20, the sub-stash),
    /// u32 BE colour (+0x28). The settings store the colour in the record's +0x2c (the second u32 of the tab record)
    /// before sending.
    /// </summary>
    public static (byte Kind, ushort Tab, ulong Sub, uint Colour)? ReadColourTab(ReadOnlySpan<byte> m) =>
        m.Length == ColourTabLength && BinaryPrimitives.ReadUInt16BigEndian(m) == ColourTabId
            ? (m[3], BinaryPrimitives.ReadUInt16BigEndian(m[4..]), BinaryPrimitives.ReadUInt64LittleEndian(m[6..]),
                BinaryPrimitives.ReadUInt32BigEndian(m[14..]))
            : null;
}
