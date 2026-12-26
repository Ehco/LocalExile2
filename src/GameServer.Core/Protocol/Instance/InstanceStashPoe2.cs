using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The PoE2 stash on build 26744644 (PORTING-POE2.md, wave 47; static, not yet seen live). PoE1's stash
/// (<see cref="InstanceStash"/>, Agents/docs/protocol/18-stash.md) with the ids moved and the route byte:
/// <list type="bullet">
/// <item>the tab list goes in enter area S→C 0x23 (each local player entry's first list; the reader 0x142167d10 calls
/// the list reader 0x1421864c0, whose records 0x141cf0030 are PoE1's 0x68-byte records, field for field);</item>
/// <item>the Stash object's click opens the panel with S→C 0x98 kind 1 (<see cref="OpenStashUi"/>);</item>
/// <item>each tab is an inventory of the player's manager 0, Inventories row 26 (StashInventoryId, kind 17, as PoE1),
/// created with 0xdf and filled with 0xde on entering, and sent with its loaded bit set, so the panel builds the tab's
/// page without asking (0x140b152f3: a loaded tab goes to the page builder 0x140b14200, any other is queued as C→S
/// 0xe7 by 0x142102cd0);</item>
/// <item>items move with the grid's own moves (0x2a / 0x99 / 0x2c) naming the tab's inventory id.</item>
/// </list>
/// </summary>
public static class InstanceStashPoe2
{
    /// <summary>
    /// S→C 0x98 kind 1 (<see cref="InstanceWaypointsPoe2.OpenUi"/>): the personal stash. The local player dispatcher
    /// (0x1421160a0, case 0x98 at 0x14211615f) calls 0x142120660 with the kind and the four u32; kind 1
    /// (0x14212080c) clamps the second u32 to 0x16 and tells the listeners at local player +0xfd0 (0x1404fdb50) with
    /// the first: PoE1's 0x7b kind 1 (the Stash object, an affinity; 0x16 selects no tab). Kind 2 (0x142120852, the
    /// listeners at +0xb48) has the same shape: PoE1's guild stash.
    /// </summary>
    public const byte OpenStashUi = 1;

    /// <summary>The affinity that selects no tab: the panel opens on the tab it had.</summary>
    public const uint NoAffinity = 0x16;

    /// <summary>Inventories row 26, StashInventoryId (InventoryIdKey 17), on this build as on PoE1.</summary>
    public const byte TabRow = 26, TabKind = 17;

    /// <summary>The camp stash's tabs: StashType NormalStash (row 0), 12 × 12 on this build too.</summary>
    public const byte TabWidth = 12, TabHeight = 12, NormalStash = 0;

    /// <summary>How many tabs the stash has: four normal tabs "1" to "4", as a new account in the real game.</summary>
    public const int TabCount = 4;

    /// <summary>The inventory id of tab <paramref name="index"/> in the player's manager 0: 0x800 + index, as the PoE1
    /// Gateway's, far above the rows' ids (row + 1).</summary>
    public static uint TabInventoryId(int index) => 0x800u + (uint)index;

    /// <summary>The tab index of an inventory id, or null for one that is not a tab's (of <paramref name="tabCount"/>
    /// tabs: the free ones and those bought, wave 57).</summary>
    public static int? TabIndex(uint inventoryId, int tabCount = TabCount) =>
        inventoryId >= TabInventoryId(0) && inventoryId < TabInventoryId(tabCount) ? (int)(inventoryId - TabInventoryId(0)) : null;

    public static InstanceInventoriesPoe2.Slot TabSlot => new(TabRow, TabKind, TabWidth, TabHeight, false, false);

    /// <summary>
    /// The inventory id of sub-stash <paramref name="sub"/> of the tab stored at <paramref name="storage"/> (manager 0):
    /// 0x10000 + storage × 0x100 + sub, apart from the tabs' 0x800 + storage and the guild's 0x900 + tab. The grid's moves
    /// (0x2a, 0x2c) carry other bits from bit 21 up (InstanceItemsPoe2.ReadGridPickUp masks them), so every id stays
    /// below 0x200000; a stash holds at most <see cref="InstanceStashTabsPoe2.MaxTabs"/> tabs.
    /// </summary>
    public static uint SubStashInventoryId(int storage, int sub) => 0x10000u + (uint)storage * 0x100 + (uint)sub;

    /// <summary>
    /// The first item id of sub-stash <paramref name="sub"/>: (sub + 1) &lt;&lt; 16. Item ids count per inventory, and
    /// Ctrl + click out of a tab (C→S 0x106) names a tab and an item only: so each sub-stash of a tab counts its items in
    /// its own range, and an item id names one sub-stash of the tab.
    /// </summary>
    public static uint SubStashFirstItemId(int sub) => (uint)(sub + 1) << 16;

    public const ushort TabLoadedId = 0xe8;

    /// <summary>
    /// S→C 0xe8 (reader 0x141f4ea90 → 0x141f5be10; the stash manager's pre-filter 0x1420fd9b0, case 0x1420fda20): PoE1's
    /// tab loaded 0xc8. u8 route, u8 kind (+0x18), u16 BE tab (+0x1a), u32 BE inventory (+0x1c). The handler (kind &lt; 3)
    /// writes the inventory into the record's +0x28, sets its loaded bit (+0x3d word bit 9) and tells the listeners at
    /// stash manager +0x330 (kind, tab): the panel's 0x140b13560, which builds the tab's page, or for a sub-stash record
    /// (flag 0x20) hands it to its parent's page (vtable +0x420). On 1.0.1: wire 0xf5, reader 0x1421737a0, handler
    /// 0x1424e588e, the same fields.
    /// </summary>
    public static byte[] TabLoaded(byte kind, ushort tab, uint inventory) =>
        new LoginWriter().U16(TabLoadedId).U8(0).U8(kind).U16(tab).U32(inventory).ToArray();

    /// <summary>StashType row 16, Folder: a folder's record. The panel (0x140b38d30) leaves such records (and 0x19, and
    /// hidden ones) out of its buttons, groups the other tabs by their parent (+0x3a), and builds one folder button per
    /// parent that has tabs, named and coloured from the parent's record: a folder with no tab is not shown.</summary>
    public const byte Folder = 16;

    /// <summary>The parent of a tab in no folder (+0x3a), and C→S 0xf1's folder for "out of its folder".</summary>
    public const ushort NoFolder = 0xffff;

    /// <summary>The name a new folder gets (the real game's is not known; the tab editor renames it, C→S 0xed).</summary>
    public const string NewFolderName = "Folder";

    /// <summary>The index of folder <paramref name="folder"/> in the tab list: after the <paramref name="tabCount"/> tabs
    /// (the free ones and those bought), so a tab's index (and so its inventory id) never moves; a bought tab moves the
    /// folders up one, which the list sent with it tells the client.</summary>
    public static ushort FolderIndex(int folder, int tabCount = TabCount) => (ushort)(tabCount + folder);

    /// <summary>StashType row 2, TradeStash: a Merchant's tab. It belongs in the trade list (kind <see cref="TradeKind"/>),
    /// never in the personal one: the page factory 0x140cbe5a0 builds no page for type 2 in the personal list, and for
    /// the trade list builds the Merchant's page (wave 57, "The Merchant's tab").</summary>
    public const byte TradeStash = 2;

    /// <summary>The trade list's stash kind (0x14e / 0xe7 / 0xed / 0x101 kind 2): the async trade stash, whose records the
    /// 0x23 entry's second list and 0x14e kind 2 carry (local player stash manager +0x3b10 + kind × 0x18: the entry's
    /// handler 0x1420fd140 copies its first list to +0x3b10, kind 0, and its second to +0x3b40, kind 2).</summary>
    public const byte TradeKind = 2;

    /// <summary>
    /// The storage indices (0 … the free tabs, then the bought ones in order; inventory 0x800 + storage index) of the tabs
    /// a list shows, in list order. The personal list (kind 0) shows the free tabs and every bought tab but the
    /// Merchant's; the trade list (<see cref="TradeKind"/>) only the Merchant's. A list's index is a record's place in
    /// its own list: the index C→S 0xe7, 0xed, 0xee, 0xf1, 0x101 and 0x106 name for that kind.
    /// </summary>
    public static IReadOnlyList<int> ListedTabs(IReadOnlyList<SavedStashTab>? bought, byte kind)
    {
        bought ??= [];
        var ofKind = Enumerable.Range(0, bought.Count).Where(i => (bought[i].Type == TradeStash) == (kind == TradeKind)).Select(i => TabCount + i);
        return kind == TradeKind ? [.. ofKind] : [.. Enumerable.Range(0, TabCount), .. ofKind];
    }

    /// <summary>The tab records the 0x23 entry's first list and S→C 0x14e kind 0 carry: the normal tabs loaded (+0x3e bit
    /// 1), so the panel builds each page on the inventory it already has, each with its folder's index as parent; then the
    /// tabs bought in the shop but the Merchant's (<see cref="InstanceStashTabsPoe2.Record"/>, wave 57); then one Folder
    /// record per folder (no inventory, not loaded: the panel asks no contents for a folder). Positions (+0x38) are the
    /// panel's own numbering (<see cref="InstanceStashSettingsPoe2.Number"/>); a position never moves an index.
    /// Folders and settings name storage indices (<see cref="ListedTabs"/>), which are the list's while no Merchant's tab was
    /// bought.</summary>
    public static IReadOnlyList<InstanceStash.Tab> Tabs(IReadOnlyList<SavedStashFolder>? folders = null,
        IReadOnlyList<SavedStashTab>? bought = null, IReadOnlyList<SubStash>? subStashes = null, IReadOnlyList<SavedStashTabSettings>? settings = null)
    {
        folders ??= [];
        bought ??= [];
        subStashes ??= [];
        List<int> listed = [.. ListedTabs(bought, InstanceStash.Personal)];
        int tabCount = listed.Count;
        var (positions, folderPositions) = InstanceStashSettingsPoe2.Number(folders, bought, settings, InstanceStash.Personal);
        SavedStashTabSettings? SettingsOf(int tab) => settings?.FirstOrDefault(s => s.Tab == tab);
        ushort ParentOf(int tab)
        {
            for (int f = 0; f < folders.Count; f++)
                if (folders[f].Tabs.Contains(tab)) return FolderIndex(f, tabCount);
            return NoFolder;
        }
        return [.. listed.Select((s, i) => s < TabCount
                ? new InstanceStash.Tab((ushort)i, $"{s + 1}", TabInventoryId(s), NormalStash, 0x7c, 0x54, 0x36,
                    Flags: InstanceStashSettingsPoe2.FlagsOf(SettingsOf(s)), Position: positions[s], Parent: ParentOf(s),
                    Affinities: SettingsOf(s)?.Affinities ?? 0, Loaded: true)
                : InstanceStashTabsPoe2.Record(i, s, bought[s - TabCount], ParentOf(s), positions[s], SettingsOf(s))),
            .. folders.Select((f, i) => new InstanceStash.Tab(FolderIndex(i, tabCount), f.Name, 0, Folder, 0x7c, 0x54, 0x36,
                Position: folderPositions[i], U2c: f.Colour)),
            .. SubStashRecords(subStashes, listed, bought, tabCount + folders.Count)];
    }

    /// <summary>A sub-stash of the tab stored at <paramref name="Storage"/>: its index among the tab's sub-stashes
    /// (<paramref name="Sub"/>, its inventory <see cref="SubStashInventoryId"/>), its key, name and colour (record +0x2c).</summary>
    public sealed record SubStash(int Storage, int Sub, ulong Key, string Name, uint Colour);

    /// <summary>
    /// The sub-stash records, after the folders (so neither a tab's nor a folder's index moves): one per sub-stash of a
    /// listed tab, with flag 0x20 and its key (+0x00), its tab's list index as parent (+0x3a: the Map page's init
    /// 0x140cfc110 and the Unique page's 0x140cf2afa take the records whose parent is their tab), its tab's type
    /// (0x140b13560 checks it with StashAvailabilities, 0x140b42290), its own inventory, loaded. The pages' +0x420 builds
    /// a grid on the record's inventory when it is not 0 (0x140cfb067, 0x140cf5665) and takes the name and colour as the
    /// page button's (0x140cf7ec0: renamed / recoloured only when they differ from the page's own).
    /// </summary>
    static IEnumerable<InstanceStash.Tab> SubStashRecords(IReadOnlyList<SubStash> subStashes, List<int> listed,
        IReadOnlyList<SavedStashTab> bought, int first)
    {
        int index = first;
        foreach (var s in subStashes)
        {
            int parent = listed.IndexOf(s.Storage);
            if (parent < 0 || s.Storage < TabCount || s.Storage - TabCount >= bought.Count) continue;
            yield return new InstanceStash.Tab((ushort)index, s.Name, SubStashInventoryId(s.Storage, s.Sub), bought[s.Storage - TabCount].Type,
                InstanceStashTabsPoe2.R, InstanceStashTabsPoe2.G, InstanceStashTabsPoe2.B, Position: (ushort)index, Parent: (ushort)parent,
                Loaded: true, U2c: s.Colour, SubStash: s.Key);
            index++;
        }
    }

    /// <summary>
    /// The trade list's records (the 0x23 entry's second list, S→C 0x14e kind 2): the Merchant's tabs, loaded, each on its
    /// own inventory of manager 0 (a kind-2 page looks its inventory up in local player +0x1b8 as the personal one does,
    /// 0x140c9ee40). On each trade list (0x1420fd140 for the entry, 0x1420fecf0 for 0x14e) the client runs 0x1420fb8c0,
    /// which sets every record's parent to the list's length and appends two records of its own: a Folder (type 16) named
    /// ClientStrings AsyncTradeStashTabName, so the Merchant's tabs show in one folder, and the seller's currency stash
    /// (type 0xcb, inventory 0xffffffff, position 0xfffd, +0x3d |= 1, +0x3e |= 3). The page factory (0x140cbe5a0, kind
    /// 2) builds the seller's currency page 0x140ca8b80 for a record with +0x3e bit 0 and the Merchant's grid page (grid
    /// 0x140c9eb20, vtable 0x1431104f8) for any other: so these records leave bit 0 clear. The panel itself is the async
    /// trade stash (game UI +0x700, container 0x140b182b0 kind 2, title AsyncTradeStashPanelTitle), opened by S→C 0x98
    /// kind 0x49 (local player listeners +0x1050 → 0x140ff1820), the "Manage Shop" talk option's
    /// <c>SendOpenScreen( AsyncTradeStashWindow )</c> (NPCTalk rows 1649 Ange, 1984 Man In The Box).
    /// </summary>
    public static IReadOnlyList<InstanceStash.Tab> TradeTabs(IReadOnlyList<SavedStashTab>? bought, IReadOnlyList<SavedStashTabSettings>? settings = null)
    {
        bought ??= [];
        var positions = InstanceStashSettingsPoe2.Number([], bought, settings, TradeKind).Tabs;
        return [.. ListedTabs(bought, TradeKind).Select((s, i) => InstanceStashTabsPoe2.Record(i, s, bought[s - TabCount], NoFolder, positions[s],
            settings?.FirstOrDefault(t => t.Tab == s)))];
    }

    public const ushort TabListId = 0x14e;

    /// <summary>
    /// S→C 0x14e (factory case 0x142181601, class 0x38 bytes, ctor 0x1421682c0, vtable 0x1435217c8, read 0x142168370):
    /// PoE1's 0x136, one stash list again. u8 route (+0x10), u8 kind (+0x18; 0 personal, 1 guild, 2 trade), then a tab list
    /// (0x1421864c0, the reader the 0x23 entry uses: u16 count, the records). Not a case of the local player dispatcher's
    /// switch: its pre-filter 0x1420fd9b0 (stash manager, local player +0x1b0) takes it (case 0x1420fecf0): kind &lt; 3,
    /// the list of that kind (+0x3b10 + kind × 0x18) replaced by the records, then the listeners at +0x3b0 are told the
    /// kind, among them the panel's rebuild 0x140b38d30 (no u8 listener byte as in PoE1).
    /// </summary>
    public static byte[] TabList(IReadOnlyList<InstanceStash.Tab> tabs, byte kind = InstanceStash.Personal) =>
        InstanceStash.WriteTabs(new LoginWriter().U16(TabListId).U8(0).U8(kind), tabs).ToArray();

    public const ushort MoveTabId = 0xf1;
    public const int MoveTabLength = 8;

    /// <summary>
    /// C→S 0xf1 (8 bytes; builder 0x142102fb0, vtable 0x1434fc108, writer 0x141f4d730): PoE1's 0xd1, a tab into a folder.
    /// u8 route, u8 stash kind (+0x18), u16 BE tab (+0x1a), u16 BE folder (+0x1c): a folder's index, <see cref="NoFolder"/>
    /// (out of its folder), or the tab itself: <b>a new folder holding the tab</b>, which the panel's "Create new folder"
    /// button (0x140b37590) and the tab editor's folder choice (0x1402ad230) send, each after a 0xf1 out of the tab's
    /// folder when it has one. For another folder the builder sets the tab's parent itself and tells the panel; for
    /// the tab itself it changes nothing, and the button stays disabled (+0x480, pending +0x64d) until a new folder
    /// button is built from a tab list (0x140b39f80 re-enables it at 0x140b3aa78). Live 2026-11-29: <c>00F1 00 00 0000
    /// 0000</c>, "Create new folder" on tab 0.
    /// </summary>
    public static (byte Kind, ushort Tab, ushort Folder)? ReadMoveTab(ReadOnlySpan<byte> m) =>
        m.Length == MoveTabLength && BinaryPrimitives.ReadUInt16BigEndian(m) == MoveTabId
            ? (m[3], BinaryPrimitives.ReadUInt16BigEndian(m[4..]), BinaryPrimitives.ReadUInt16BigEndian(m[6..])) : null;

    public const ushort RequestTabId = 0xe7;
    public const int RequestTabLength = 6;

    /// <summary>
    /// C→S 0xe7 (6 bytes; class vtable 0x1434fbf90, writer 0x141f4c920 "2 1 1 2"; sent by the tick 0x1420fd5b0 one per
    /// 0xc8 ms from the deque at local player +0x3e80, newest first): PoE1's tab request 0xc7. u8 route, u8 stash kind
    /// (the deque entry's byte 0, the page's +0x4f0), u16 BE tab index (the entry's u16 at +2): the queue push
    /// 0x142102cd0 stores dl (kind) and r8w (tab) so. Sent for a tab whose loaded bit is clear.
    /// </summary>
    public static (byte Kind, ushort Tab)? ReadRequestTab(ReadOnlySpan<byte> m) =>
        m.Length == RequestTabLength && m[0] == 0 && m[1] == RequestTabId
            ? (m[3], BinaryPrimitives.ReadUInt16BigEndian(m[4..])) : null;

    // Ctrl + click with the stash open (wave 52): the grids' Ctrl + click handler 0x140476f80, with no trade open and the
    // stash panel open (0x1415a44a0), calls 0x14047a0b0, which sends one of the three below. PoE1's 0xe0 / 0xe1 / 0xe3
    // with the route byte; the kind byte carries the flags in its top bits.

    public const ushort QuickDepositId = 0x101, QuickDepositAffinityId = 0x102, QuickWithdrawId = 0x106;
    public const int QuickDepositLength = 20, QuickWithdrawLength = 12;

    /// <summary>
    /// C→S 0x101 (20 bytes; builder 0x142123fe0, vtable 0x1434fc968, writer 0x141f4e300): Ctrl + click on an inventory
    /// item into the tab shown. u8 route, u16 BE tab index (+0x1a), u32 BE item (+0x1c), u8 stash kind | flags &lt;&lt; 6
    /// (+0x18 | (+0x20 | +0x21 &lt;&lt; 1) &lt;&lt; 6), u16 token (raw), u64 (raw). PoE1's 0xe0.
    /// </summary>
    public static (ushort Tab, uint ItemId, byte Flags)? ReadQuickDeposit(ReadOnlySpan<byte> m) =>
        m.Length == QuickDepositLength && BinaryPrimitives.ReadUInt16BigEndian(m) == QuickDepositId
            ? (BinaryPrimitives.ReadUInt16BigEndian(m[3..]), BinaryPrimitives.ReadUInt32BigEndian(m[5..]), (byte)(m[9] >> 6)) : null;

    /// <summary>
    /// C→S 0x102 (11 + 3n bytes; builder 0x142124100, vtable 0x1434fc028, writer 0x141f4e5c0): Ctrl + click on an
    /// inventory item that has an affinity tab. u8 route, u32 BE item, u8 kind | flags &lt;&lt; 6, u8, u8 (the token), u8 n,
    /// n × (u16 BE tab index, u8 affinity). PoE1's 0xe1 (flags bit 1 is Ctrl + right click there: every stack of the type).
    /// </summary>
    public static (uint ItemId, byte Flags, IReadOnlyList<ushort> Tabs)? ReadQuickDepositAffinity(ReadOnlySpan<byte> m)
    {
        if (m.Length < 11 || BinaryPrimitives.ReadUInt16BigEndian(m) != QuickDepositAffinityId
            || QuickDepositAffinityLength(m) != m.Length) return null;
        var tabs = new List<ushort>();
        for (int i = 0; i < m[10]; i++) tabs.Add(BinaryPrimitives.ReadUInt16BigEndian(m[(11 + 3 * i)..]));
        return (BinaryPrimitives.ReadUInt32BigEndian(m[3..]), (byte)(m[7] >> 6), tabs);
    }

    /// <summary>The length of a C→S 0x102 at the start of <paramref name="data"/>, or null until its count arrived.</summary>
    public static int? QuickDepositAffinityLength(ReadOnlySpan<byte> data) => data.Length < 11 ? null : 11 + 3 * data[10];

    /// <summary>
    /// C→S 0x106 (12 bytes; builder 0x142124250, vtable 0x1434fc5a8, writer 0x141f4eb60): Ctrl + click on a tab item, out
    /// to the inventory. u8 route, u16 BE tab index (+0x1a), u32 BE item (+0x1c), u8 stash kind | bulk &lt;&lt; 7 (+0x18 |
    /// +0x20 &lt;&lt; 7), u16 token (raw). PoE1's 0xe3 (bulk 1: Ctrl + right click).
    /// </summary>
    public static (ushort Tab, uint ItemId, bool Bulk)? ReadQuickWithdraw(ReadOnlySpan<byte> m) =>
        m.Length == QuickWithdrawLength && BinaryPrimitives.ReadUInt16BigEndian(m) == QuickWithdrawId
            ? (BinaryPrimitives.ReadUInt16BigEndian(m[3..]), BinaryPrimitives.ReadUInt32BigEndian(m[5..]), (m[9] & 0x80) != 0) : null;
}
