using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Buying a shop bundle (PORTING-POE2.md, wave 56, "Bundles"): the cart sends a bundle as one C→S 0x140 naming the
/// bundle's own catalogue id and cost, and waits for one 0x141 (code 0 moves the cart to its next item). The server pays
/// the price, owns every cosmetic part not owned yet, appends the stash tab parts (ShopItemToStashId, wave 57) and saves;
/// the other parts (character slots, mystery boxes) go to <see cref="ShopPartGrants"/>, and without a yes from it for
/// each the bundle is refused before anything is paid. A bundle whose parts are all cosmetics already owned is refused
/// as AlreadyOwned.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private Poe2ShopBundles _shopBundles = Poe2ShopBundles.Empty;

    /// <summary>Gives the session the bundles (data/poe2/mtx-bundles.json) purchases can name; without them a bundle is
    /// refused as MicrotransactionDoesNotExist, as before.</summary>
    public void SetUpShopBundles(Poe2ShopBundles? bundles)
    {
        lock (_lock) _shopBundles = bundles ?? Poe2ShopBundles.Empty;
    }

    /// <summary>Grants the parts of a bundle that are not cosmetics (stash tabs, character slots, mystery boxes); null
    /// (today) refuses every bundle that has one.</summary>
    public IPoe2ShopPartGrants? ShopPartGrants { get; set; }

    // A purchase naming a bundle, or null for any other (called first by Buy).
    private IReadOnlyList<byte[]>? BuyBundle(InstanceShopPoe2.Purchase purchase)
    {
        if (_shopBundles.Find(purchase.ItemId) is not { } bundle) return null;
        string what = $"bundle {bundle.Id} ({bundle.Name}) for {purchase.Price} points{(purchase.Guild ? " (guild)" : "")}";
        if (purchase.Price != bundle.Cost)
            ShopLog?.Invoke($"{what}: the catalogue's cost is {bundle.Cost}; the client's price is the one paid");

        var cosmetics = new List<Poe2Microtransactions.Mtx>();
        var tabs = new List<InstanceStashTabsPoe2.Product>();
        var others = new List<Poe2ShopBundles.Part>();
        var missing = new List<string>();
        foreach (var part in bundle.Parts)
        {
            if (part.Hash != 0)
            {
                // By id, else by the catalogue's itemHash ("TransmutedPeddlersRain" is MtxTypes' "GuildTransmutedPeddlersRain").
                if ((_mtxTable.Find(part.Id) ?? _mtxTable.ByHash(part.Hash)) is { } mtx) cosmetics.Add(mtx);
                else missing.Add($"{part.Id} (cosmetic {part.Hash} not in {Poe2Microtransactions.DefaultPath})");
            }
            else if (InstanceStashTabsPoe2.Find(_stashLayouts, part.Id, part.Quantity) is { } tab) tabs.Add(tab);
            else if (ShopPartGrants?.CanGrant(part.Id, part.Quantity) == true) others.Add(part);
            else missing.Add($"{part.Id} x{part.Quantity} (" + (ShopPartGrants is null
                ? "not a cosmetic: no grant for stash tabs, slots or mystery boxes yet, IPoe2ShopPartGrants)"
                : "refused by IPoe2ShopPartGrants)"));
        }
        var fresh = cosmetics.Where(m => !_ownedMtx.Contains(m.Hash)).DistinctBy(m => m.Hash).ToList();

        ushort refused = purchase.Guild ? InstanceShopPoe2.NotEnoughPoints
            : missing.Count > 0 ? InstanceShopPoe2.DoesNotExist
            : _stashTabs.Count + tabs.Sum(t => t.Count) > InstanceStashTabsPoe2.MaxTabs ? InstanceShopPoe2.DoesNotExist
            : fresh.Count == 0 && others.Count == 0 && tabs.Count == 0 ? InstanceShopPoe2.AlreadyOwned
            : purchase.Price > _shopPoints ? InstanceShopPoe2.NotEnoughPoints
            : InstanceShopPoe2.Success;
        if (refused != InstanceShopPoe2.Success)
        {
            ShopLog?.Invoke($"purchase of {what} refused: code {refused}, balance {_shopPoints}" +
                (missing.Count > 0 ? $"; cannot grant: {string.Join(", ", missing)}" : ""));
            return [InstanceShopPoe2.PurchaseResult(refused)];
        }

        _shopPoints -= purchase.Price;
        foreach (var m in fresh) _ownedMtx.Add(m.Hash);
        foreach (var part in others) ShopPartGrants!.Grant(part.Id, part.Quantity);
        var tabMessages = AddBoughtTabs(tabs);
        ShopChanged();
        // The tabs and the points in one write, as a single tab's purchase ("set_stash_tabs" with the points).
        if (tabs.Count > 0) _onStashTabs?.Invoke([.. _boughtTabs], _shopPoints);
        ShopLog?.Invoke($"bought {what}: {fresh.Count} cosmetics owned ({string.Join(", ", fresh.Select(m => m.Id))})" +
            (cosmetics.Count > fresh.Count ? $", {cosmetics.Count - fresh.Count} already owned" : "") +
            (tabs.Count > 0 ? $", tabs {string.Join(", ", tabs.Select(t => $"{t.Id} x{t.Count} (StashType {t.Type})"))}" : "") +
            (others.Count > 0 ? $", granted {string.Join(", ", others.Select(p => $"{p.Id} x{p.Quantity}"))}" : "") +
            $"; balance {_shopPoints}");
        return InstanceShopPoe2.Completed([.. tabMessages, .. fresh.Count > 0 ? OwnedListMessages() : []], _shopPoints, GuildPoints);
    }
}
