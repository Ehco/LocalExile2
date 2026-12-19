using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>PoE2 NPC messages (PORTING-POE2.md, wave 27).</summary>
public static class InstanceNpcsPoe2
{
    /// <summary>The action id of C→S 0x1a5 on an NPC or another interactive object (the client's interact action;
    /// the basic action Interaction, HASH16 49766 with bit 29: <see cref="ActorSkillsPoe2.BasicActionId"/>). Live
    /// 2026-11-04 a click on Una sent <c>01A5 00 2000 C266 0400 FF 08 00001009 ...</c>.</summary>
    public const uint InteractSkillId = ActorSkillsPoe2.BasicActionFlag | 0xc266;

    public const ushort TalkId = 0xa3;

    /// <summary>C→S 0xa1 (4 bytes): u8 route, u8 the chosen option, PoE1's 0x82 (the NPCTalk row's index among the
    /// NPC's rows). Live 2026-11-04 Una's options sent 0x00, 0x01, 0x0d, 0x15 and 0x16.</summary>
    public const ushort ChooseTalkId = 0xa1;

    /// <summary>C→S 0xa4 (3 bytes): u8 route; PoE1's 0x85, the dialogue window was closed (Goodbye).</summary>
    public const ushort CloseTalkId = 0xa4;

    public static byte? ReadChooseTalk(ReadOnlySpan<byte> m) =>
        m.Length == 4 && m[0] == 0 && m[1] == ChooseTalkId ? m[3] : null;

    public static bool IsCloseTalk(ReadOnlySpan<byte> m) => m.Length == 3 && m[0] == 0 && m[1] == CloseTalkId;

    /// <summary>The <see cref="Talk"/> mode that opens the NPC's dialogue window on its option list (PoE1's 0x84 0xff).</summary>
    public const byte OpenDialogue = 0xff;

    /// <summary>
    /// S→C 0xa3 (reader 0x141f6d0d0, class 0x14350c470): PoE1's 0x84 ("talk to the NPC"). The object header
    /// (0x141f4b800: u32 BE NPC object id → +0x10, u32, u8, u16), u8 mode (+0x20), u8 player slot (+0x21, the player's
    /// +0x181, PoE2's route byte). The world handler (0x1421343c0, case 0x1421349ed) finds the player with that slot and
    /// calls 0x1421065a0(player, id, mode), PoE1's 0x84 logic: object id 0 ends the dialogue (state +0x8150 = 0); mode 0xff
    /// opens the NPC's option list (state 1, NPC id at +0x8154).
    /// <para>Not 0x87 (reader 0x142154aa0: u8, u32, u8 and a 17-byte block; live 2026-11-04 it was read and did nothing,
    /// with mode 1 or 0xff).</para>
    /// </summary>
    public static byte[] Talk(uint npcObjectId, byte mode = OpenDialogue, byte playerSlot = 0) =>
        new LoginWriter().U16(TalkId).U32(npcObjectId).U32(0).U8(0).U16(0).U8(mode).U8(playerSlot).ToArray();

    public const ushort TextAudioId = 0x1f2;

    /// <summary>How 0x1f2 queues its line (+0x28, the 6th argument of the instance's text audio slot <c>+0x220</c>). The
    /// client's own GEAL calls pass these values: PlayTextAudio (<c>0x1418d3560</c>) 1, QueueTextAudio (<c>0x1418d2a50</c>)
    /// 2. In the player <c>0x14168d460</c> (slot <c>+0x228</c>) a line with a priority (NPCTextAudio <c>_7</c>, row
    /// +0x3a) waits for the lines playing (<c>0x14168c7a0</c>); with mode 1 (or 3) a line that would have to wait is
    /// dropped instead (<c>0x14168dcf1</c>), with mode 2 it is queued.</summary>
    public enum TextAudioMode : byte { Play = 1, Queue = 2 }

    /// <summary>
    /// S→C <b>0x1f2</b>: an NPC says an NPCTextAudio line (voice, speech bubble and subtitle) at an object, the server's
    /// SendTextAudio. World group (factory <c>0x142197070</c>; vtable <c>0x143522cd8</c>, reader <c>0x1421962c0</c>): the
    /// object header (<c>0x141f5a300</c>: u32 BE object → +0x10, u32, u8, u16), u16 BE NPCs row (+0x20, the speaker),
    /// u16 BE NPCTextAudio row (+0x22), u32 BE delay in ms (+0x24), u8 <see cref="TextAudioMode"/> (+0x28), u8 bool
    /// (+0x2c), u32 BE bone (+0x30).
    /// <para>The world handler <c>0x142143b00</c> (case <c>0x142143bb1</c>: id − 0xa3 − 0xde − 0x71 = 0) looks both rows up
    /// ("Data/Balance/NPCs.dat", row size 0xbf; NPCTextAudio, row size 0x8f at <c>0x142143d07</c>; a row past the table is
    /// read as none) and calls the instance's slot <c>+0x220</c> (<c>0x14168e240</c> in the game's instance vtables
    /// <c>0x1430f7228</c> / <c>0x1433b2608</c>) with (speaker, line, object, delay, mode, 0, the bool, 1, bone). Object 0
    /// plays the line without an object; an object the client does not have yet is kept with the delay ÷ 1000 until it
    /// is created (the handler's list at instance +0x878). The bone is the hash of a bone of the object's
    /// ClientAnimationController (<c>0x14286f260</c>); 0 plays the line at the object itself. The bool is the client's
    /// interrupt (<c>0x14168d765</c> → <c>0x14168ca70</c>: lines of a lower priority playing are faded out); the
    /// client's own PlayTextAudio and QueueTextAudio pass 0. The player (<c>0x14168d460</c>) rolls the row's chance
    /// (<c>_14</c>, +0x7a, percent), drops a line whose Id it keeps from an earlier play (<c>0x14168d5b4</c>, the list at
    /// +0x1328), and keeps the Id for the row's <c>_8</c> ms (+0x3e, <c>0x14168dbb5</c>; the barks' 100000): a repeat
    /// within that time is not played.</para>
    /// </summary>
    public static byte[] TextAudio(uint objectId, ushort npcRow, ushort textAudioRow, uint delayMs = 0,
        TextAudioMode mode = TextAudioMode.Play, bool interrupt = false, uint bone = 0) =>
        new LoginWriter().U16(TextAudioId).U32(objectId).U32(0).U8(0).U16(0)
            .U16(npcRow).U16(textAudioRow).U32(delayMs).U8((byte)mode).U8((byte)(interrupt ? 1 : 0)).U32(bone).ToArray();

    public const ushort VendorDialogueId = 0x2e5;

    /// <summary>The vendor event a vendor line answers: NPCVendorDialogueConditions column <c>_5</c> (build 26744644: 0
    /// the Buy rows, 1 DefaultSell / SellHeadhunter, 2 ShopOpen, 3 ShopClose, 4 ShopCloseNoPurchase, 5 ExpeditionTake*,
    /// 7 BuybackGeneric).</summary>
    public enum VendorEvent : ushort { Buy = 0, Sell = 1, ShopOpen = 2, ShopClose = 3, ShopCloseNoPurchase = 4, ExpeditionTake = 5, Buyback = 7 }

    /// <summary>
    /// S→C <b>0x2e5</b>: a vendor says its line for an event (instance factory case, class 0x20, vtable <c>0x143521528</c>,
    /// reader <c>0x14217aff0</c>): u8 route (+0x10), u16 BE <see cref="VendorEvent"/> (+0x18), u32 BE NPC object (+0x1c).
    /// The per-player dispatcher <c>0x1421160a0</c> (case <c>0x14211a41e</c>) looks the object up (0: the NPC in dialogue,
    /// <c>+0x81d8</c>) and calls the instance's slot <c>+0x230</c> (<c>0x14168e570</c>), which picks the NPC's
    /// NPCVendorDialogue row for the event (<c>0x1416992e0</c>, table loader <c>0x141683d80</c>) and plays its NPCTextAudio
    /// through slot <c>+0x220</c>. The client plays the open (kind 2, the vendor window <c>0x140612f30</c>), close (3/4,
    /// <c>0x140613160</c>) and buy (0, with the item, <c>0x14064f640</c>) lines itself; no client code passes Sell or
    /// Buyback, so those are the server's.
    /// </summary>
    public static byte[] VendorDialogue(uint npcObjectId, VendorEvent kind) =>
        new LoginWriter().U16(VendorDialogueId).U8(0).U16((ushort)kind).U32(npcObjectId).ToArray();

    public const ushort QuestRewardWindowId = 0xa8;

    /// <summary>
    /// S→C 0xa8 (wave 102; main factory case <c>0x142180efa</c>, class vtable <c>0x143520e38</c>, reader <c>0x1421662e0</c>):
    /// the quest reward window, PoE1's 0x87 with the route byte. u8 route (+0x10), u32 BE the reward inventory (+0x18),
    /// u16 BE the QuestRewardOffers row, bit 15 split off into a flag (+0x1e; the row & 0x7fff → +0x1c). The local
    /// player's dispatcher (<c>0x1421160a0</c>, case <c>0x142116d6a</c>) sets the dialogue state +0x81d0 to 2, calls the
    /// listeners at +0x12d0 with the inventory and the row, and plays "FourQuestReward" (UTF-16 at <c>0x14351dbd8</c>).
    /// As PoE1's, the inventory (manager 1) is created first with the choices (0xdf, 0xde); the pick is taken to come back
    /// as PoE1's did, the shop's buy (C→S 0xa9, or 0xad with Ctrl). Not 0xa6 (same layout, shared class
    /// <c>0x1434fb900</c>; its dispatcher case is the default). Not seen live.
    /// </summary>
    public static byte[] QuestRewardWindow(uint inventoryId, ushort offerRow, bool flag = false) =>
        new LoginWriter().U16(QuestRewardWindowId).U8(0).U32(inventoryId).U16((ushort)((offerRow & 0x7fff) | (flag ? 0x8000 : 0))).ToArray();

    /// <summary>The reward window's inventory (manager 1), as PoE1's 0x600, apart from the shop tabs.</summary>
    public const uint RewardInventoryId = 0x600;

    public const ushort ShopWindowId = 0xaf;

    /// <summary>
    /// S→C 0xaf (reader 0x142156ad0; per-player dispatcher 0x142106bb0 case 0x14210793d): the NPC buy window, PoE1's 0x8c
    /// with an extra bool. u8 route, u32 BE NPC object id (+0x30), u16 BE (+0x34, PoE1's NPCShop row, passed to
    /// 0x140850590), u8 (+0x36), u8 bool (+0x37, PoE1's "has tabs"), u16 BE n + n × u32 BE (+0x18, 0x141f4d030),
    /// u16 BE m + m tabs (+0x38, 0x38-byte elements, 0x142175980). The case looks the NPC up (0x141e721b0) and calls the
    /// listeners at +0x13d0 (0x142118780). Live 2026-11-04 the empty one opened an empty buy/sell window on Una. Not 0xda
    /// either: its listener 0x140de08d0 is the trade close (plays Trade_Complete.ogg and erases a trade by id from local
    /// player +0x308); live it crashed the client at 0x140de0a90 on the empty trade list.
    /// </summary>
    public static byte[] ShopWindow(uint npcObjectId) => ShopWindow(npcObjectId, 0, [], []);

    /// <summary>A tab of the buy window (0xaf's 0x38-byte element, reader 0x1426faa40 on build 26744644, list reader
    /// 0x142185990): compact uint colour (0x1408746f0 → +0x34; the window's setup gives it to the tab bar, 0x1428036e0,
    /// with 0 meaning the default 0xff625236), u32 BE ClientStrings row (0xffffffff: none; looked up in
    /// "Data/Balance/ClientStrings.dat" → +0x20/+0x28, the tab's text when the name is empty), the name (wide string,
    /// 0x141d08540 → +0x00), u8 enabled (+0x30). PoE1's 0x8c choice without the ClientStrings row.</summary>
    public sealed record ShopTab(uint Colour, string Name, bool Enabled = true, uint ClientString = NoClientString);

    public const uint NoClientString = 0xffffffff;

    /// <summary>
    /// S→C 0xaf with stock, re-read on build 26744644 (factory 0x142180530, table +0x218320c; class size 0x50, vtable
    /// 0x143520d58, reader 0x142166530): u8 route (+0x10), u32 BE NPC (+0x30), u16 BE NPCShop row (+0x34), u8 named tabs
    /// (+0x36), u8 async trade vendor (+0x37), u16 BE n + n × u32 BE (+0x18, 0x141f5bad0: the window's inventories, one tab
    /// each), u16 BE m + m <see cref="ShopTab"/>s (+0x38). Each inventory must have been created first (S→C 0xdf, manager
    /// <see cref="ShopManager"/>) with its priced items (0xde).
    /// <para>The local player's case (0x142116e2d) hands the lists, +0x36, the NPC, a mode (the NPC component's +0x74, 6
    /// without it) and +0x37 to the game UI (0x140ff0860), which opens NPCBuyWindow (0x1406183d0, setup 0x1406168d0;
    /// BuyWindow 0x140612260 for a "LEGACY" NPC). The setup makes one tab per inventory: tab i &lt; +0x36 takes element i's
    /// name, else its ClientStrings text, else "{i+1}"; every tab from +0x36 on is named ClientStrings VendorTabBuyback
    /// ("Buyback", index 0x1f16 = row 7957 + 1). So +0x36 is the number of stock tabs and the inventories after them are
    /// the buyback grids; +0x36 = 0 named the only stock tab "Buyback". +0x37 set shows AsyncTradeVendorPanelTitle in
    /// place of the mode's title (0x140619600: mode 0 "Buy or Sell", 1 Haggle, 2 Deal, 3 Gamble, 4 Exchange): 0 for a
    /// camp vendor.</para>
    /// </summary>
    public static byte[] ShopWindow(uint npcObjectId, ushort shopRow, IReadOnlyList<uint> tabInventories, IReadOnlyList<ShopTab> tabs,
        bool asyncTrade = false)
    {
        var w = new LoginWriter().U16(ShopWindowId).U8(0).U32(npcObjectId).U16(shopRow)
            .U8((byte)Math.Min(tabs.Count, tabInventories.Count)).U8((byte)(asyncTrade ? 1 : 0));
        w.U16((ushort)tabInventories.Count);
        foreach (uint id in tabInventories) w.U32(id);
        w.U16((ushort)tabs.Count);
        foreach (var t in tabs)
        {
            InstanceProtocol.CompactUInt(w, t.Colour);
            w.U32(t.ClientString).WStr(t.Name).U8((byte)(t.Enabled ? 1 : 0));
        }
        return w.ToArray();
    }

    /// <summary>The buy window's Buyback grid: a manager-1 inventory listed in 0xaf after the stock tabs, below the sell
    /// window's offers (<see cref="SaleMineId"/>).</summary>
    public const uint BuybackTabId = FirstShopTabId + 0x0f;

    /// <summary>The inventory manager of NPC inventories (PoE1's shop tabs, manager 1).</summary>
    public const byte ShopManager = 1;

    /// <summary>Shop tab inventory ids, above the player's (as PoE1's NpcShops.FirstTabId).</summary>
    public const uint FirstShopTabId = 0x400;

    /// <summary>A shop tab's grid: 12 × 11, Inventories.datc64 row 77 (kind 53). The buy window (setup 0x1406168d0) anchors
    /// its tab bar to its bottom (0x1427c4a90 anchor 3, 96 up), and the bar is the tab row plus the grid, so a taller grid
    /// pushes the tabs up: the window is the VendorBuy art (1060 × 1116, inner rect 951 × 876, twelve by eleven cells), and
    /// a twelfth row put the tabs on the "Buy or Sell" title hanging below NPCHeader (live 2026-11-29). Which row the
    /// client wants for a vendor grid is not checked (77 is RelicStorage1).</summary>
    public static readonly InstanceInventoriesPoe2.Slot ShopTabSlot = new(77, 53, 12, 11, false, false);

    /// <summary>Shop item ids, apart from the player's inventories' own (each counts from 1).</summary>
    public const uint FirstShopItemId = 0x10000;

    public const ushort SellHeldId = 0xae;
    public const int SellHeldLength = 3;

    /// <summary>C→S 0xae (3 bytes, the route byte alone; live 2026-11-29): a click on the vendor's grid with an item on the
    /// cursor (picked up from the inventory with 0x2a first): PoE2 sells by dropping the item on the vendor, in the one
    /// buy-and-sell window. Unanswered, the client sent it again at each click and kept the item held.</summary>
    public static bool IsSellHeld(ReadOnlySpan<byte> m) => m.Length == SellHeldLength && m[0] == 0 && m[1] == SellHeldId;

    public const ushort BuyId = 0xa9;

    /// <summary>C→S 0xa9: buy an item of an open shop tab into a cell.</summary>
    public sealed record Buy(uint ItemId, uint InventoryId, byte X, byte Y, byte U8, byte Flags, uint Extra);

    /// <summary>
    /// C→S 0xa9 (build 26744644: built at 0x14047c4ff, vtable 0x1434fc888, writer 0x141f4bba0), PoE1's 0x88 with the route
    /// byte: u8 route (the player's +0x181), u32 BE item (+0x18), u32 BE inventory (+0x1c, the window's +0x6f0), u8 x, u8
    /// y (clamped to 0xff), u8, u8 flags (bit 0, bit 1), compact uint (+0x20, 0x1408752b0). Taken to be the buy from its
    /// layout alone: to verify live (a click on a shop item, then a click on the inventory).
    /// </summary>
    public static Buy? ReadBuy(ReadOnlySpan<byte> m) => ReadBuyLayout(m, BuyId);

    /// <summary>
    /// The code's number for a PoE2 1.0 message that has none in 0.5.5e: wire 0xb6, one of the two ids 1.0 inserted
    /// before the buy (<see cref="Poe2WireIds.Client100"/>). Live on 1.0 (2026-12-19) a click on a choice of Renly's
    /// reward window (S→C 0xa8) sent it, 16 bytes, while the window was open; nothing else sent it. It is taken to
    /// carry the buy's layout (<see cref="ReadBuy"/>, the same 16 bytes with a one-byte compact int), and is only ever a
    /// reward pick: never a shop purchase. Outside the 0.5.5e id space, so no build sends it under this number.
    /// </summary>
    public const ushort RewardPickId = 0xfe01;

    /// <summary>C→S wire 0xb6 on 1.0 (<see cref="RewardPickId"/>): the reward window's choice placed into a cell.</summary>
    public static Buy? ReadRewardPick(ReadOnlySpan<byte> m) => ReadBuyLayout(m, RewardPickId);

    private static Buy? ReadBuyLayout(ReadOnlySpan<byte> m, ushort id)
    {
        if (BuyLength(m) is not int n || n != m.Length || (m[0] << 8 | m[1]) != id) return null;
        var r = new LoginReader(m[3..]);
        uint item = r.U32(), inventory = r.U32();
        byte x = r.U8(), y = r.U8(), u8 = r.U8(), flags = r.U8();
        return new Buy(item, inventory, x, y, u8, flags, CompactUInt(m[15..]));
    }

    /// <summary>The length of a C→S 0xa9 at the start of <paramref name="data"/>, or null until its compact int arrived.</summary>
    public static int? BuyLength(ReadOnlySpan<byte> data) =>
        data.Length < 16 ? null : 15 + CompactLength(data[15]) is int n && data.Length >= n ? n : null;

    public const ushort CtrlBuyId = 0xad;
    public const int CtrlBuyLength = 8;

    /// <summary>
    /// C→S 0xad (8 bytes; build 26744644: built at 0x140477b39, vtable 0x1434fba00, writer 0x141f47720): u8 route, u32 BE
    /// item, u8 (1 when the item is in ExpandedInventory1, Inventories row 0x61). Wave 52: sent by the grids' Ctrl + click
    /// handler 0x140476f80 (grid vtable slot +0xb10) with no trade open, when the game UI's +0x6d8 (the vendor window)
    /// is open and the clicked grid is the main inventory (row 0 or 0x61): the quick sell, not PoE1's 0x8a. The session
    /// still buys when the id is one of the open shop's lines (wave 41's reading, kept until seen live).
    /// </summary>
    public static uint? ReadCtrlBuy(ReadOnlySpan<byte> m) =>
        m.Length == CtrlBuyLength && m[0] == 0 && m[1] == CtrlBuyId ? System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m[3..]) : null;

    /// <summary>C→S 0xaa (21 bytes; built at 0x14047c5bd, writer 0x141f4c1b0): u8 route, four u32 BE, u8, u8. Unknown
    /// (PoE1's 0x89); only its length is known, so the split goes on past it.</summary>
    public const ushort ShopOtherId = 0xaa;
    public const int ShopOtherLength = 21;

    // The sell window (wave 44): PoE1's NPC sale (0xb8 / 0xb9, 0xb1–0xb7) with ids + 0x21 and the route byte.

    public const ushort TradeOpenId = 0xd9, TradeCloseId = 0xda;

    /// <summary>0xd9 flags bit 0: the trade is the active one (Ctrl + click on an inventory item then offers it, C→S
    /// 0xd3 with x = y = 0xff), and bit 4: Accept needs no mouse-over of the other side's items (the Accept handler
    /// 0x140de7c20 sends 0xd7 only with 0x10 set and 0x04 clear). PoE1's 0xb8 flags.</summary>
    public const byte TradeActive = 0x01, TradeNoMouseOver = 0x10;

    /// <summary>The sell window's two offers ("Your Offer", the NPC's), manager-1 inventories above the shop tabs.</summary>
    public const uint SaleMineId = FirstShopTabId + 0x10, SaleTheirsId = SaleMineId + 1;

    /// <summary>An offer grid: the main inventory's row and size, as PoE1's (the client checks a drop against the row).</summary>
    public static readonly InstanceInventoriesPoe2.Slot SaleOfferSlot = InstanceInventoriesPoe2.PlayerDefaults[0];

    /// <summary>The NPCs row the sell window is sent when the server does not know the NPC's (out of range: the listener
    /// skips the portrait and shows the plain vendor panel, game UI +0x878).</summary>
    public const uint NoNpcRow = 0xffffffff;

    /// <summary>
    /// S→C 0xd9 (factory case 0x142180fc4, class size 0x50, reader 0x142167090): open a trade. u8 route (+0x10), u32 BE
    /// <paramref name="other"/> (+0x40; 0 = an NPC sale), u32 BE <paramref name="mine"/> (+0x38) and <paramref name="theirs"/>
    /// (+0x3c), the two offer inventories (manager 1, created first with 0xdf), u8 flags (+0x48), wide string name (+0x18),
    /// u32 BE NPCs row (+0x44), u16 BE (+0x4a). PoE1's 0xb8 without its TradeWindowVisuals row and last two u16. The game
    /// UI's listener 0x140ff0b50 (listener struct = message + 0x18), on other = 0: closes the dialogue panels (+0x848,
    /// +0x850), plays "SellingItem", shows the vendor sell panel (+0x880 when 0x140600f40 accepts the NPCs row, else
    /// +0x878) and, for a row in range, gives the NPC to 0x1408f0ed0.
    /// </summary>
    public static byte[] TradeOpen(uint other, uint mine, uint theirs, byte flags, string name, uint npcRow = NoNpcRow) =>
        new LoginWriter().U16(TradeOpenId).U8(0).U32(other).U32(mine).U32(theirs).U8(flags).WStr(name).U32(npcRow).U16(0).ToArray();

    /// <summary>S→C 0xda (factory case 0x142180fe4, the "u8 route, u32, u8" class 0x1434fba00): the trade ended. u32 BE
    /// trade (0 = the NPC sale), u8 accepted. The game UI's listener 0x140ff1310 plays "AcceptItem" when accepted and,
    /// for trade 0, hides both vendor sell panels (+0x878, +0x880).</summary>
    public static byte[] TradeClose(uint other, bool accepted) =>
        new LoginWriter().U16(TradeCloseId).U8(0).U32(other).U8((byte)(accepted ? 1 : 0)).ToArray();

    public const ushort TradeAnswerId = 0xd2, TradeOfferId = 0xd3, TradeMoveId = 0xd4, TradeMoveAllId = 0xd6,
        TradeAcceptId = 0xd7, TradeUnacceptId = 0xd8;
    public const int TradeAnswerLength = 8, TradeOfferLength = 17, TradeMoveLength = 13, TradeAcceptLength = 7,
        TradeUnacceptLength = 5;

    /// <summary>C→S 0xd2 (8 bytes, the "u8 route, u32, u8" class 0x1434fba00, sent by 0x1421237a0 and many windows'
    /// buttons; the trade window's Cancel 0x140de7e50 sends it with its +0x380 and 0): u8 route, u32 BE trade (0 for the
    /// NPC sale), u8 answer. PoE1's 0xb1.</summary>
    public static (uint Other, byte Answer)? ReadTradeAnswer(ReadOnlySpan<byte> m) =>
        m.Length == TradeAnswerLength && m[0] == 0 && m[1] == TradeAnswerId ? (U32(m[3..]), m[7]) : null;

    /// <summary>C→S 0xd3: an item into the player's offer.</summary>
    public sealed record TradeOffer(uint InventoryId, uint ItemId, byte X, byte Y);

    /// <summary>
    /// C→S 0xd3 (17 bytes, class 0x1434fbdb0, writer 0x141f4c450 "2 1 4 4 2 1 1 1 1"): u8 route, u32 BE source inventory,
    /// u32 BE item, u16 BE, u8 x, u8 y (the offer cell; 0xff, 0xff: anywhere), u16 (low byte first). Sent by 0x142123800
    /// for a drop of the held item on the offer grid (0x140481480: the held item's +0x47c inventory, +0x480 id) and by
    /// 0x142123910 for Ctrl + click on an inventory item (0x140476f80: the grid's +0x6f0 inventory, x = y = 0xff). PoE1's
    /// 0xb2 with the route byte.
    /// </summary>
    public static TradeOffer? ReadTradeOffer(ReadOnlySpan<byte> m) =>
        m.Length == TradeOfferLength && m[0] == 0 && m[1] == TradeOfferId
            ? new(U32(m[3..]) & 0x1FFFFF, U32(m[7..]), m[13], m[14]) : null;

    /// <summary>C→S 0xd4 / 0xd6 (13 bytes, class 0x1434fb628, writer 0x141f4c710 "2 1 4 4 1 1"): u8 route, u32 BE item,
    /// u32 BE the grid's inventory (0 from the offer grid, 0x140481210), u16 (low byte first). 0xd4: Shift + click on an
    /// inventory item while a trade is open (0x140443a10 → 0x142123a10) or a click on an offered item; the item goes to
    /// the other side. PoE1's 0xb3 / 0xb5.</summary>
    public static (uint ItemId, uint InventoryId)? ReadTradeMove(ReadOnlySpan<byte> m) =>
        m.Length == TradeMoveLength && m[0] == 0 && (m[1] == TradeMoveId || m[1] == TradeMoveAllId)
            ? (U32(m[3..]), U32(m[7..]) & 0x1FFFFF) : null;

    /// <summary>C→S 0xd7 (7 bytes, the "u32" class 0x1430b5960; the Accept handler 0x140de7c20, the only sender): u8
    /// route, u32 BE the revision of the other side's offer (its inventory's +0x1e8, the last 0xde revision). With the
    /// window accepted already (flag 0x04) Accept sends 0xd8 instead (5 bytes, writer 0x141f47e60: u8 route, u16 0).
    /// PoE1's 0xb6 / 0xb7.</summary>
    public static uint? ReadTradeAccept(ReadOnlySpan<byte> m) =>
        m.Length == TradeAcceptLength && m[0] == 0 && m[1] == TradeAcceptId ? U32(m[3..]) : null;

    public static bool IsTradeUnaccept(ReadOnlySpan<byte> m) => m.Length == TradeUnacceptLength && m[0] == 0 && m[1] == TradeUnacceptId;

    static uint U32(ReadOnlySpan<byte> m) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m);

    static int CompactLength(byte first) => first < 0x80 ? 1 : first < 0xc0 ? 2 : first < 0xe0 ? 3 : first < 0xf0 ? 4 : 5;

    static uint CompactUInt(ReadOnlySpan<byte> b) => CompactLength(b[0]) switch
    {
        1 => b[0],
        2 => (uint)(b[0] & 0x3f) << 8 | b[1],
        3 => (uint)(b[0] & 0x1f) << 16 | (uint)b[1] << 8 | b[2],
        4 => (uint)(b[0] & 0x0f) << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3],
        _ => (uint)b[1] << 24 | (uint)b[2] << 16 | (uint)b[3] << 8 | b[4],
    };
}
