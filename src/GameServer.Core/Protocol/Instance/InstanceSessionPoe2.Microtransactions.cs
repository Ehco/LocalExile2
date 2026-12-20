using System.Globalization;
using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The in-game microtransaction shop (PORTING-POE2.md, wave 56; <see cref="InstanceShopPoe2"/> has the messages): the
/// account's shop points and owned microtransactions, kept by Auth with the account. The shop asks for the balance
/// (0x144 → 0x14a) and the owned lists (0x225 → 0x227, 0x229 + 0x228); a purchase (0x140) pays the catalogue's price from
/// the points and grants the microtransaction (0x141, then the new balance and lists). Equip (0x22c) wears an owned one in
/// a MicrotransactionSlot, saved with the character and sent as the worn table (0x226) then and on entering an area.
/// There is no way to earn points: the chat command <c>/points</c> adds them (the client's Buy Points goes to Steam, which
/// the server cannot answer).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private uint _shopPoints;
    private readonly SortedSet<uint> _ownedMtx = [];
    private Poe2Microtransactions _mtxTable = Poe2Microtransactions.Empty;
    private Action<uint, IReadOnlyList<uint>>? _onShop;
    private bool _shopHinted;

    /// <summary>Gives the session the account's shop points and owned microtransactions (MtxTypes HASH32s, from its save)
    /// and the table purchases grant from; <paramref name="onShop"/> gets the whole new state to save after each change
    /// (a purchase, a <c>/points</c>). Without a table every purchase is refused (MicrotransactionDoesNotExist).</summary>
    public void SetUpShop(uint points, IEnumerable<uint>? owned, Poe2Microtransactions? table, Action<uint, IReadOnlyList<uint>>? onShop)
    {
        lock (_lock)
        {
            _shopPoints = points;
            _ownedMtx.Clear();
            foreach (uint hash in owned ?? []) _ownedMtx.Add(hash);
            _mtxTable = table ?? Poe2Microtransactions.Empty;
            _onShop = onShop;
        }
    }

    /// <summary>The account's shop points as the session has them.</summary>
    public uint ShopPoints { get { lock (_lock) return _shopPoints; } }

    /// <summary>The account's owned microtransactions (MtxTypes HASH32s), in order.</summary>
    public IReadOnlyList<uint> OwnedMicrotransactions { get { lock (_lock) return [.. _ownedMtx]; } }

    /// <summary>Gets one line per shop event (a purchase and what came of it, a <c>/points</c>), for the Gateway's log.</summary>
    public Action<string>? ShopLog { get; set; }

    // The shop's messages, or null for any other: called from HandleLocked.
    private IReadOnlyList<byte[]>? HandleShop(ReadOnlySpan<byte> message)
    {
        if (HandleMysteryBox(message) is { } box) return box;
        if (InstanceShopPoe2.IsBalanceRequest(message))
        {
            // The first time the shop opens in a session, a chat line says how to get points: the shop's own Buy
            // Points goes to Steam's checkout, which the server cannot answer.
            if (_shopHinted) return [InstanceShopPoe2.Balance(_shopPoints, GuildPoints)];
            _shopHinted = true;
            return [InstanceShopPoe2.Balance(_shopPoints, GuildPoints), InstanceShopPoe2.ChatLine(
                $"Shop points: {Number(_shopPoints)}. To add points, type /points <amount> in chat (up to {Number(InstanceShopPoe2.MaxPoints)} in all).")];
        }
        if (InstanceShopPoe2.ReadListsRequest(message) is { } lists)
            return SendOwnedLists ? [.. InstanceShopPoe2.AnswerLists(lists, OwnedRecords())] : [];
        if (InstanceShopPoe2.ReadPurchase(message) is { } purchase) return Buy(purchase);
        if (InstanceShopPoe2.ReadPickCosmetic(message) is { } pick) return PickCosmetic(pick.Slot, pick.RecordId, pick.Option);
        if (InstanceShopPoe2.ReadChat(message) is { } text && InstanceShopPoe2.ParsePointsCommand(text) is { } command)
            return PointsCommand(command.Action, command.Amount, command.Error);
        if (InstanceShopPoe2.ReadChat(message) is { } goldText && InstanceShopPoe2.ParseGoldCommand(goldText) is { } gold)
            return GoldCommand(gold.Action, gold.Amount, gold.Error);
        return null;
    }

    /// <summary>Whether the owned lists (0x227 / 0x228 / 0x229) and the worn table (0x226) go out. Live 2026-11-29,
    /// opening the shop with 0x227 and 0x228 (both empty) crashed the client in its hideout test (0x1408d65e0 →
    /// 0x1408d66a5): not the record layout, which the reader 0x142172360 / 0x141f40c20 confirms, but the hideout unlock
    /// bitset (local player +0x4020), which only S→C 0x229 sizes and which the 0x228 made the shop read
    /// (<see cref="InstanceShopPoe2.HideoutUnlocks"/>); an 0x229 now goes before every 0x228. On by default; off, the
    /// shop works without them but a bought item is not known as owned (no Equip).</summary>
    public bool SendOwnedLists { get; set; } = true;

    private readonly SortedDictionary<byte, (uint Hash, byte Option)> _worn = [];
    private Action<IReadOnlyList<SavedCosmeticPoe2>>? _onWorn;

    /// <summary>Gives the session the character's worn cosmetics (from its save) and <paramref name="onWorn"/>, which
    /// gets the whole list to save after each change (a 0x22c). A slot out of range is dropped; one whose
    /// microtransaction is not owned is kept but not sent.</summary>
    public void SetUpCosmetics(IEnumerable<SavedCosmeticPoe2>? worn, Action<IReadOnlyList<SavedCosmeticPoe2>>? onWorn)
    {
        lock (_lock)
        {
            _worn.Clear();
            foreach (var w in worn ?? [])
                if (w.Slot is > 0 and < InstanceShopPoe2.WornSlotCount) _worn[w.Slot] = (w.Hash, w.Option);
            _onWorn = onWorn;
        }
    }

    /// <summary>The character's worn cosmetics as the session has them, by slot.</summary>
    public IReadOnlyList<SavedCosmeticPoe2> WornCosmetics { get { lock (_lock) return SavedWorn(); } }

    private List<SavedCosmeticPoe2> SavedWorn() => [.. _worn.Select(w => new SavedCosmeticPoe2(w.Key, w.Value.Hash, w.Value.Option))];

    // The worn slots the client can be told of: an owned microtransaction the table knows (its record id is its row + 1).
    private List<InstanceShopPoe2.WornCosmetic> WornEntries() =>
        [.. _worn.Where(w => _ownedMtx.Contains(w.Value.Hash))
            .Select(w => (w.Key, w.Value.Option, Mtx: _mtxTable.ByHash(w.Value.Hash)))
            .Where(w => w.Mtx is not null)
            .Select(w => new InstanceShopPoe2.WornCosmetic(w.Key, (uint)w.Mtx!.Row + 1, w.Mtx.Hash, w.Option))];

    // The worn table with the worn items' own records (upserted by id into the records list, so they are known even if
    // the shop's 0x227 never came; the whole owned list goes by 0x227, whose count is a u32, not this message's u8).
    private byte[] WornMessage()
    {
        var worn = WornEntries();
        var ids = worn.Select(w => w.RecordId).ToHashSet();
        return InstanceShopPoe2.Worn([.. OwnedRecords().Where(r => ids.Contains(r.Id))], worn);
    }

    /// <summary>On entering an area: the worn table (0x226, with the worn items' records) when something is worn.</summary>
    private IEnumerable<byte[]> CosmeticMessages()
    {
        if (SendOwnedLists && WornEntries().Count > 0) yield return WornMessage();
        // Drawn on the model, as stats and as pets (wave 94, InstanceSessionPoe2.CosmeticLooks.cs; off without a table).
        if (SendOwnedLists) foreach (var m in CosmeticDrawMessages(null)) yield return m;
    }

    // The Equip / Unequip of a cosmetic (0x22c): record 0 empties the slot; any other must be an owned microtransaction's
    // record (its MtxTypes row + 1). The answer is always the whole worn table (0x226), so a refused pick leaves the
    // client as it was.
    private IReadOnlyList<byte[]> PickCosmetic(byte slot, uint recordId, byte option)
    {
        if (slot is 0 or >= InstanceShopPoe2.WornSlotCount)
        {
            ShopLog?.Invoke($"cosmetic pick refused: slot {slot} is not a MicrotransactionSlot Id (record {recordId})");
            return SendOwnedLists ? [WornMessage()] : [];
        }
        bool changed;
        if (recordId == 0)
        {
            changed = _worn.Remove(slot);
            ShopLog?.Invoke($"cosmetic slot {slot} emptied");
        }
        else if (_ownedMtx.Select(h => _mtxTable.ByHash(h)).FirstOrDefault(m => m is not null && (uint)m.Row + 1 == recordId) is { } mtx)
        {
            changed = !_worn.TryGetValue(slot, out var was) || was != (mtx.Hash, option);
            _worn[slot] = (mtx.Hash, option);
            ShopLog?.Invoke($"cosmetic slot {slot} wears {mtx.Id} ({mtx.Name}, record {recordId}, option {option})");
        }
        else
        {
            ShopLog?.Invoke($"cosmetic pick refused: record {recordId} is not an owned microtransaction (slot {slot})");
            return SendOwnedLists ? [WornMessage()] : [];
        }
        if (changed) _onWorn?.Invoke(SavedWorn());
        // The pick drawn (wave 94): the dressed look, the stats and, for a Pet slot, the pets.
        return SendOwnedLists ? [WornMessage(), .. changed ? CosmeticDrawMessages(slot) : []] : [];
    }

    private IReadOnlyList<InstanceMicrotransactions.Record> OwnedRecords() =>
        [.. _ownedMtx.Select(h => _mtxTable.ByHash(h)).OfType<Poe2Microtransactions.Mtx>().OrderBy(m => m.Row).Select(Poe2Microtransactions.Record), .. MysteryBoxRecords()];

    // One item of a purchase: refused (0x141 with a BackendErrors code, nothing changes) for a guild item (no guild, no
    // guild points), an item the server cannot grant (a bundle, a mystery box, a stash tab: not an MtxTypes row), one
    // already owned, or a price above the balance; else the price is paid, the item owned and saved, and the client gets
    // both owned lists, the new balance and the result, in that order (InstanceShopPoe2.Completed).
    private IReadOnlyList<byte[]> Buy(InstanceShopPoe2.Purchase purchase)
    {
        // A guild item with a guild: paid from the guild's points (IGuildPoints, InstanceSessionPoe2.Guild.cs; wave 60).
        if (purchase.Guild && HasGuild) return BuyForGuild(purchase);
        if (BuyStashTabs(purchase) is { } tabs) return tabs;   // a stash tab (InstanceSessionPoe2.StashTabs.cs, wave 57)
        // The specific products first: the bundle table also lists the mystery box bundles and CharacterSlotBundle, which
        // their own branches grant (a bundle would refuse them: no part grant for a box or a slot).
        if (BuyMysteryBox(purchase) is { } boxes) return boxes;   // InstanceSessionPoe2.MysteryBoxes.cs (wave 58)
        if (BuyAccountService(purchase) is { } service) return service;   // InstanceSessionPoe2.ShopServices.cs (wave 59)
        if (BuyBundle(purchase) is { } bundle) return bundle;   // InstanceSessionPoe2.Bundles.cs
        ushort refused = purchase.Guild ? InstanceShopPoe2.NotEnoughPoints
            : _mtxTable.Find(purchase.ItemId) is not { } mtx ? InstanceShopPoe2.DoesNotExist
            : _ownedMtx.Contains(mtx.Hash) ? InstanceShopPoe2.AlreadyOwned
            : purchase.Price > _shopPoints ? InstanceShopPoe2.NotEnoughPoints
            : InstanceShopPoe2.Success;
        if (refused != InstanceShopPoe2.Success)
        {
            ShopLog?.Invoke($"purchase of {purchase.ItemId} for {purchase.Price} points{(purchase.Guild ? " (guild)" : "")} refused: " +
                $"code {refused}, balance {_shopPoints}");
            return [InstanceShopPoe2.PurchaseResult(refused)];
        }
        var bought = _mtxTable.Find(purchase.ItemId)!;
        _shopPoints -= purchase.Price;
        _ownedMtx.Add(bought.Hash);
        ShopChanged();
        ShopLog?.Invoke($"bought {purchase.ItemId} ({bought.Name}, MtxTypes row {bought.Row}) for {purchase.Price} points; balance {_shopPoints}");
        return InstanceShopPoe2.Completed(OwnedListMessages(), _shopPoints, GuildPoints);
    }

    // Both owned lists (0x227 records and store owned), for a purchase's answer: they go before its 0x141, whose handler
    // refreshes the shop page's Equip button from the records (InstanceShopPoe2.Completed). None with the lists off.
    private IReadOnlyList<byte[]> OwnedListMessages()
    {
        if (!SendOwnedLists) return [];
        var records = OwnedRecords();
        return [InstanceShopPoe2.Owned(records, InstanceMicrotransactions.Records), InstanceShopPoe2.Owned(records, InstanceMicrotransactions.StoreOwned)];
    }

    // /points [set] <amount>: adds (or sets) the account's points, clamped to the client's u32; /points alone shows them.
    // The answer is a chat line and the balance (the shop's label follows it).
    private IReadOnlyList<byte[]> PointsCommand(InstanceShopPoe2.PointsAction action, uint amount, string? error)
    {
        if (error is not null) return [InstanceShopPoe2.ChatLine($"Points: {error}. Usage: /points <amount> or /points set <amount>")];
        uint before = _shopPoints;
        _shopPoints = InstanceShopPoe2.Apply(action, _shopPoints, amount);
        string line = action == InstanceShopPoe2.PointsAction.Show
            ? $"Points: {Number(_shopPoints)}. Add more with /points <amount> (up to {Number(InstanceShopPoe2.MaxPoints)} in all)."
            : $"Points: {Number(before)} -> {Number(_shopPoints)}" + (_shopPoints == InstanceShopPoe2.MaxPoints ? " (the most the balance holds)." : ".");
        if (_shopPoints != before)
        {
            ShopChanged();
            ShopLog?.Invoke($"/points {action.ToString().ToLowerInvariant()} {amount}: {before} -> {_shopPoints}");
        }
        return [InstanceShopPoe2.ChatLine(line), InstanceShopPoe2.Balance(_shopPoints, GuildPoints)];
    }

    private static string Number(uint n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private void ShopChanged() => _onShop?.Invoke(_shopPoints, [.. _ownedMtx]);
}
