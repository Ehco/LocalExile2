using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// The Currency stash tab's slots (PORTING-POE2.md, wave 57), from data/poe2/stash-layouts.json
/// (scripts/re/poe2/stash_layouts.py, CurrencyStashTabLayout.datc64). Slot n is cell (n, 0) of the tab's 53 × 4
/// inventory, as on PoE1 (Agents/docs/protocol/18-stash.md §7): a slot with an item (a BaseItemTypes Id) holds that item
/// only; a slot without one (Generic1 … Generic14, CraftingSlot) holds any item the tab holds, CraftingSlot any item at all
/// (its cell is 2 × 4).
/// </summary>
public sealed class Poe2StashLayouts
{
    public sealed record Slot(int Index, string Id, string? Item, byte Width, byte Height);

    public const string DefaultPath = "data/poe2/stash-layouts.json";

    /// <summary>The CurrencyStashTabLayout row Id of the big cell: any item, at its own size.</summary>
    public const string CraftingSlot = "CraftingSlot";

    readonly IReadOnlyDictionary<string, Slot> _byItem;

    public Poe2StashLayouts(IEnumerable<Slot> currency)
    {
        Currency = [.. currency.OrderBy(s => s.Index)];
        var byItem = new Dictionary<string, Slot>(StringComparer.Ordinal);
        foreach (var s in Currency)
            if (s.Item is { } item) byItem.TryAdd(item, s);
        _byItem = byItem;
    }

    public static readonly Poe2StashLayouts Empty = new([]);

    public IReadOnlyList<Slot> Currency { get; }

    /// <summary>The Currency tab's slot of an item type (its metadata Id), or null for an item without one.</summary>
    public Slot? CurrencySlotOf(string itemId) => _byItem.GetValueOrDefault(itemId);

    /// <summary>The slot at <paramref name="index"/>, or null.</summary>
    public Slot? CurrencySlot(int index) => Currency.FirstOrDefault(s => s.Index == index);

    /// <summary>The layouts in <paramref name="path"/>, or <see cref="Empty"/> without the file.</summary>
    public static Poe2StashLayouts Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (!doc.RootElement.TryGetProperty("currency", out var currency)) return Empty;
        return new([.. currency.EnumerateArray().Select(e => new Slot(e.GetProperty("slot").GetInt32(), e.GetProperty("id").GetString() ?? "",
            e.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null,
            (byte)e.GetProperty("width").GetInt32(), (byte)e.GetProperty("height").GetInt32()))]);
    }
}
