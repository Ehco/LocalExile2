using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>Unique items (PORTING-POE2.md, wave 70): the test knob that hands one out. Making them is
/// <see cref="Poe2Uniques.Create(Poe2Uniques.Unique, IReadOnlyDictionary{string, Poe2Items.ItemType}, Random, int, bool)"/>;
/// a save brings one back through <see cref="Poe2Uniques.Restore"/> (<c>Restored</c>).</summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The unique (by name) each entry puts in the main inventory when none of its name is there: a test aid, the
    /// Gateway's Game_POE2_UNIQUE (names separated by '|'). Null: none.</summary>
    public static string? TestUniques { get; set; }

    // After InitGems: the item types and the main inventory are ready; the item goes out with the entry's 0xde.
    private void InitTestUniques()
    {
        if (string.IsNullOrWhiteSpace(TestUniques)) return;
        var types = _itemTypesByHash.Values.GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (string name in TestUniques.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Poe2Uniques.Current.ByName(name) is not { } unique || unique.Word is not uint word) continue;
            if (_mainInventory.Items.Any(e => e.Item.Rarity == ItemRarity.Unique && e.Item.NameWords.Contains(word))) continue;
            if (Poe2Uniques.Current.Create(unique, types, _random, itemLevel: Math.Max(1, unique.Level)) is not { } item
                || !types.TryGetValue(unique.Base, out var type)) continue;
            if (_mainInventory.Add(item, type.Width, type.Height, 1) is { } given) _gemChanges.Add(given);
        }
    }
}
