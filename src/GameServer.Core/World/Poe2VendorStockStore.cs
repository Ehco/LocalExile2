namespace GameServer.Core.World;

/// <summary>
/// Every character's <see cref="Poe2VendorStocks"/>, kept by the Gateway for its lifetime. By the character's id, not its
/// name: a rename keeps the stock, and a new character with a deleted or renamed one's old name starts with its own.
/// </summary>
public sealed class Poe2VendorStockStore
{
    private readonly record struct Entry(string? Account, Poe2VendorStocks Stocks);

    private readonly Dictionary<Guid, Entry> _byId = [];
    // Characters without an id: a ticket Auth does not know (a local test login).
    private readonly Dictionary<string, Poe2VendorStocks> _byName = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    /// <summary>The characters with an id whose stocks are kept.</summary>
    public IReadOnlyCollection<Guid> Characters { get { lock (_lock) return [.. _byId.Keys]; } }

    /// <summary>The entering character's stocks, new on its first visit. With the ids of all the characters its account
    /// has now, the stocks of the account's deleted ones are dropped.</summary>
    public Poe2VendorStocks Of(Guid? id, string name, string? account = null, IReadOnlyCollection<Guid>? accountCharacters = null)
    {
        lock (_lock)
        {
            if (id is not { } known)
                return _byName.TryGetValue(name, out var kept) ? kept : _byName[name] = new();
            if (account is not null && accountCharacters is not null)
                foreach (var gone in _byId.Where(e => e.Value.Account == account && !accountCharacters.Contains(e.Key)).Select(e => e.Key).ToList())
                    _byId.Remove(gone);
            if (!_byId.TryGetValue(known, out var entry)) _byId[known] = entry = new(account, new());
            return entry.Stocks;
        }
    }
}
