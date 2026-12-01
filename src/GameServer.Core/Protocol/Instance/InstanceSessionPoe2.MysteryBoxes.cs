using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Mystery boxes (PORTING-POE2.md, wave 58; <see cref="InstanceMysteryBoxesPoe2"/> has the messages). Buying a box (or a
/// bundle of five) from the shop pays its price and adds unopened boxes, kept by Auth with the account; each is an owned
/// record with the box's MtxTypes HASH32 and an id of its own for the session. Opening one (0x23a) rolls a prize from the
/// box's list by weight (no duplicate while an unowned prize is left), owns it, and answers with the reveal, the prize's
/// record and the box's removal.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private readonly List<(uint Id, uint Hash)> _mysteryBoxes = [];
    private uint _nextMysteryBoxId = InstanceMysteryBoxesPoe2.FirstBoxRecordId;
    private Poe2MysteryBoxes _mysteryBoxTable = Poe2MysteryBoxes.Empty;
    private Action<IReadOnlyList<uint>>? _onMysteryBoxes;

    /// <summary>Gives the session the account's unopened boxes (their MtxTypes HASH32s, one per box) and the box table;
    /// <paramref name="onChange"/> gets the whole new list to save after each purchase or opening. Without a table boxes
    /// are refused as before (MicrotransactionDoesNotExist).</summary>
    public void SetUpMysteryBoxes(IEnumerable<uint>? unopened, Poe2MysteryBoxes? table, Action<IReadOnlyList<uint>>? onChange)
    {
        lock (_lock)
        {
            _mysteryBoxTable = table ?? Poe2MysteryBoxes.Empty;
            _onMysteryBoxes = onChange;
            _mysteryBoxes.Clear();
            foreach (uint hash in unopened ?? [])
                if (_mysteryBoxTable.ByHash(hash) is not null) _mysteryBoxes.Add((_nextMysteryBoxId++, hash));
        }
    }

    /// <summary>The account's unopened boxes (MtxTypes HASH32s, one per box).</summary>
    public IReadOnlyList<uint> UnopenedMysteryBoxes { get { lock (_lock) return [.. _mysteryBoxes.Select(b => b.Hash)]; } }

    /// <summary>Rolls a box's prize; tests set a seeded one.</summary>
    public Random MysteryBoxRandom { get; set; } = Random.Shared;

    // The unopened boxes as owned records, for the owned list (0x227).
    private IEnumerable<InstanceMicrotransactions.Record> MysteryBoxRecords() =>
        _mysteryBoxes.Select(b => new InstanceMicrotransactions.Record(b.Hash, b.Id));

    // A box (or its bundle) bought from the shop, or null for any other item: called first by Buy.
    private IReadOnlyList<byte[]>? BuyMysteryBox(InstanceShopPoe2.Purchase purchase)
    {
        if (_mysteryBoxTable.Find(purchase.ItemId) is not { } found) return null;
        ushort refused = purchase.Guild || purchase.Price > _shopPoints ? InstanceShopPoe2.NotEnoughPoints : InstanceShopPoe2.Success;
        if (refused != InstanceShopPoe2.Success)
        {
            ShopLog?.Invoke($"purchase of {purchase.ItemId} for {purchase.Price} points{(purchase.Guild ? " (guild)" : "")} refused: " +
                $"code {refused}, balance {_shopPoints}");
            return [InstanceShopPoe2.PurchaseResult(refused)];
        }
        _shopPoints -= purchase.Price;
        var added = new List<byte[]>();
        for (int i = 0; i < found.Count; i++)
        {
            var box = (Id: _nextMysteryBoxId++, found.Box.Hash);
            _mysteryBoxes.Add(box);
            added.Add(InstanceMysteryBoxesPoe2.RecordAdded(new(box.Hash, box.Id)));
        }
        ShopChanged();
        MysteryBoxesChanged();
        ShopLog?.Invoke($"bought {purchase.ItemId}: {found.Count} × {found.Box.Name} (MtxTypes row {found.Box.Row}) for {purchase.Price} points; " +
            $"balance {_shopPoints}, {_mysteryBoxes.Count} unopened");
        // The box records before the 0x141, whose handler refreshes the shop's page (InstanceShopPoe2.Completed).
        return InstanceShopPoe2.Completed(added, _shopPoints, GuildPoints);
    }

    // 0x23a, or null for any other message: called from HandleShop.
    private IReadOnlyList<byte[]>? HandleMysteryBox(ReadOnlySpan<byte> message)
    {
        if (InstanceMysteryBoxesPoe2.ReadOpen(message) is not uint id) return null;
        int index = _mysteryBoxes.FindIndex(b => b.Id == id);
        if (index < 0 || _mysteryBoxTable.ByHash(_mysteryBoxes[index].Hash) is not { } box)
        {
            ShopLog?.Invoke($"open record {id}: not an unopened mystery box (nothing done)");
            return [];
        }
        var prize = Poe2MysteryBoxes.Roll(box, _ownedMtx, MysteryBoxRandom);
        _mysteryBoxes.RemoveAt(index);
        bool isNew = _ownedMtx.Add(prize.Hash);
        ShopChanged();
        MysteryBoxesChanged();
        ShopLog?.Invoke($"opened {box.Name} (record {id}): {prize.Id} (MtxTypes row {prize.Row}){(isNew ? "" : ", already owned")}; " +
            $"{_mysteryBoxes.Count} unopened");
        // The reveal first: the window plays it only while it still shows the box's tile, which the removal can take away.
        var prizeRecord = new InstanceMicrotransactions.Record(prize.Hash, (uint)prize.Row + 1);
        var answers = new List<byte[]> { InstanceMysteryBoxesPoe2.Reveal(prize.Hash) };
        if (isNew)
        {
            answers.Add(InstanceMysteryBoxesPoe2.RecordAdded(prizeRecord));
            answers.Add(InstanceMysteryBoxesPoe2.RecordAdded(prizeRecord, InstanceMicrotransactions.StoreOwned));
        }
        answers.Add(InstanceMysteryBoxesPoe2.RecordRemoved(id));
        return answers;
    }

    private void MysteryBoxesChanged() => _onMysteryBoxes?.Invoke([.. _mysteryBoxes.Select(b => b.Hash)]);
}
