using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>Hinekora's Lock (PORTING-POE2.md, "Hinekora's Lock"): a locked item shows what the next currency will make of it.
/// The lock is a seed on the item (<see cref="Item.Foresight"/>), and <see cref="Poe2Crafting.Apply"/> draws from it instead
/// of the server's own chance. So a preview is that same call with its result thrown away: it has nothing to keep and
/// nothing to cancel, and using the currency gives the item that was shown. What currency makes of an item has no seed.
/// <para>That one item is refused and another is not is the client's check (0x142155950). The seed is ours: how the game
/// draws the result is not known.</para></summary>
public static class Poe2Foresight
{
    /// <summary>The item under a new lock, or null when the client would refuse it: an item without modifiers of its own
    /// (no Mods component), an unidentified or mirrored one, and one that is locked already. A corrupted item is fine.</summary>
    public static Item? Lock(Item target, Random random) =>
        !target.Components.Contains("Mods") || !target.Identified || target.Mirrored || target.Foresight != 0 ? null
            : target with { Foresight = (uint)random.Next(1, int.MaxValue) };

    /// <summary>The chance a locked item has with one currency: the same on every call, for each currency its own. The hash
    /// is written out (FNV-1a) because a string's own differs from one server run to the next, and a lock is saved.</summary>
    public static Random RandomOf(uint lockSeed, string currency)
    {
        uint hash = (2166136261 ^ lockSeed) * 16777619;
        foreach (char c in currency) hash = (hash ^ c) * 16777619;
        return new((int)hash);
    }
}
