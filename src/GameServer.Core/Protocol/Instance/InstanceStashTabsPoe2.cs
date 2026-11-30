using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Stash tabs bought in the microtransaction shop (PORTING-POE2.md, wave 57; static, not yet seen live): which shop items
/// are stash tabs, the StashType each one adds, the tabs' sizes, and the tab settings' rename (C→S 0xed) and colour
/// (C→S 0xee). A bought tab is a stash tab like the four free ones: an inventory of manager 0, Inventories row 26
/// (StashInventoryId), id 0x800 + its index, listed after them; the shop's catalogue (the web's) has no StashType, so the
/// products are listed here from the cached catalogue of 2026-11-29.
/// </summary>
public static class InstanceStashTabsPoe2
{
    /// <summary>StashType rows (data/poe2/stash-layouts.json "types", scripts/re/poe2/stash_layouts.py).</summary>
    public const byte NormalStash = 0, PremiumStash = 1, CurrencyStash = 3, QuadStash = 7;

    /// <summary>A shop product that adds stash tabs: <paramref name="Count"/> tabs of StashType <paramref name="Type"/>.</summary>
    public sealed record Product(string Id, byte Type, int Count);

    /// <summary>The stash tab items of the shop's catalogue (%LOCALAPPDATA%/Path of Exile 2/ShopData, 2026-11-29) the
    /// server grants: their catalogue id (the id C→S 0x140 names), the type and the count (a bundle's "items"). The other
    /// tab items (Map, Fragment, Essence, Gem, Flask, Unique, Relic, Augment, the league tabs, the Merchant's tab, the
    /// upgrade to premium, the bundles that also hold cosmetics) are refused: their pages need layouts the server does not
    /// build yet (PORTING-POE2.md, wave 57).</summary>
    public static readonly IReadOnlyList<Product> Products =
    [
        new("StashTab", NormalStash, 1),               // "Extra Stash Tab", 30 points
        new("StashTabBundle", NormalStash, 6),         // 6 × StashTab, 150
        new("PremiumStashTab", PremiumStash, 1),       // 40
        new("PremiumStashTabBundle", PremiumStash, 6), // 6 × PremiumStashTab, 200
        new("CurrencyTab", CurrencyStash, 1),          // 75
        new("PremiumQuadTab", QuadStash, 1),           // "Premium Quad Stash Tab", 150
        new("QuadTabBundle", QuadStash, 4),            // 4 × PremiumQuadTab, 500
    ];

    /// <summary>The stash tab product a shop item id names, or null for any other item.</summary>
    public static Product? Find(string shopId) => Products.FirstOrDefault(p => p.Id == shopId);

    /// <summary>The catalogue's other stash tab items: a purchase of one is answered DoesNotExist, logged as a stash tab.</summary>
    public static readonly IReadOnlySet<string> NotGranted = new HashSet<string>(StringComparer.Ordinal)
    {
        "UpgradeToPremiumStashTab", "TradeStashTab", "TradeStashTabBundle", "MapTab", "FragmentTab", "GemTab", "FlaskTab",
        "UniqueTab", "RelicTab", "SocketableTab", "BreachTab", "ExpeditionTab", "AbyssTab", "DeliriumTab", "RitualTab",
        "EssenceTab", "ExilesStashBundleAncients", "SpeedrunnersMappingBundle", "CurrencyHoardersBundle", "CurrencyCollectorsBundle",
    };

    /// <summary>The most tabs a stash holds (the free ones included): the entry sends every tab's inventory and contents.</summary>
    public const int MaxTabs = 100;

    /// <summary>A tab's inventory size: StashType columns 3 and 4 (Normal and Premium 12 × 12, Quad 24 × 24, Currency
    /// 53 slots × 4: the slots are cells (slot, 0), the crafting slot 25 is 2 × 4).</summary>
    public static (byte Width, byte Height) Size(byte type) => type switch
    {
        QuadStash => (24, 24),
        CurrencyStash => (53, 4),
        _ => (12, 12),
    };

    public static InstanceInventoriesPoe2.Slot Slot(byte type)
    {
        var (w, h) = Size(type);
        return new(InstanceStashPoe2.TabRow, InstanceStashPoe2.TabKind, w, h, false, false);
    }

    /// <summary>Whether the tab settings may rename and recolour a tab of this type: every bought type but the normal one
    /// (record +0x3d bit 0x02, as PoE1's premium tabs).</summary>
    public static bool IsPremium(byte type) => type is not (NormalStash or InstanceStashPoe2.Folder);

    /// <summary>The name a new tab gets: its number for a normal or premium tab (as the free tabs "1" to "4"), the type's
    /// name for the others. The real game's names are not known.</summary>
    public static string DefaultName(byte type, int index) => type switch
    {
        CurrencyStash => "Currency",
        QuadStash => "Quad",
        _ => $"{index + 1}",
    };

    /// <summary>The colour the tab buttons get (the free tabs' brown).</summary>
    public const byte R = 0x7c, G = 0x54, B = 0x36;

    /// <summary>The tab record of bought tab <paramref name="saved"/> at <paramref name="index"/> (after the free tabs):
    /// loaded, as the free ones, its colour u32 (C→S 0xee) as the record's second u32 (+0x2c), which the client keeps
    /// it in.</summary>
    public static InstanceStash.Tab Record(int index, SavedStashTab saved, ushort parent) =>
        new((ushort)index, saved.Name, InstanceStashPoe2.TabInventoryId(index), saved.Type, R, G, B,
            Flags: IsPremium(saved.Type) ? InstanceStash.TabFlags.Premium : InstanceStash.TabFlags.None,
            Position: (ushort)index, Parent: parent, Loaded: true, U2c: saved.Colour);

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
