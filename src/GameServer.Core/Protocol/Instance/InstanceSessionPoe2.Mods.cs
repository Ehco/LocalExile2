using GameServer.Core.Modding;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

// The server mods' hooks (Modding/ModHost.cs, Agents/docs/modding.md). All run under the session's lock.
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The Gateway's mods; null: none, and no /mods.</summary>
    public ModHost? Mods { get; init; }

    // What the mods' calls send, with the next frame.
    private readonly List<byte[]> _modMessages = [];
    private int _modsEntered;   // ModHost.Enter

    private IReadOnlyList<byte[]>? HandleMods(ReadOnlySpan<byte> message, double now)
    {
        if (Mods is not { } mods || InstanceShopPoe2.ReadChat(message)?.Trim() is not ['/', .. var line]) return null;
        var words = line.Split((char[]?)null, 2, StringSplitOptions.TrimEntries);
        string command = words[0].ToLowerInvariant(), arguments = words.ElementAtOrDefault(1) ?? "";
        if (command == "mods")
        {
            if (arguments.Equals("reload", StringComparison.OrdinalIgnoreCase)) mods.Refresh(force: true);
            return [.. mods.Describe().Select(InstanceShopPoe2.ChatLine)];
        }
        var session = new ModSession(this, now);
        return mods.Any(nameof(Mod.OnCommand), _modsEntered, mod => mod.OnCommand(session, command, arguments)) ? [] : null;
    }

    private void ModsKill(Poe2Monster monster, List<Item> drops, double now)
    {
        if (Mods is not { } mods) return;
        var session = new ModSession(this, now);
        var kill = new ModKill(monster.VarietyId, monster.Level, monster.Rolled?.Rarity ?? monster.Object.Rarity, drops);
        mods.Each(nameof(Mod.OnKill), _modsEntered, mod => mod.OnKill(session, kill));
        ModsDrops(drops, now);
    }

    private void ModsDrops(List<Item> drops, double now)
    {
        if (Mods is not { } mods) return;
        var session = new ModSession(this, now);
        drops.RemoveAll(item => item is null);   // an unchecked CreateItem in OnKill
        mods.Each(nameof(Mod.OnDrops), _modsEntered, mod => mod.OnDrops(session, drops));
        drops.RemoveAll(item => item is null);
    }

    private IReadOnlyList<byte[]> ModsTick(double now)
    {
        if (Mods is not { } mods) return [];
        var session = new ModSession(this, now);
        // Not with the entry's messages: a chat line sent while the client still loads would be missed.
        if (_modsEntered > 0 || now >= _clientReadyAt) _modsEntered = mods.Enter(_modsEntered, session);
        mods.Each(nameof(Mod.OnTick), _modsEntered, mod => mod.OnTick(session));
        if (_modMessages.Count == 0) return [];
        byte[][] sent = [.. _modMessages];
        _modMessages.Clear();
        return sent;
    }

    private sealed class ModSession(InstanceSessionPoe2 session, double now) : IModSession
    {
        public string Character => session._player.Name;
        public string? AreaId => session._area?.Id;
        public int Level => session._level;
        public uint Gold => session._gold;
        public (int X, int Y) Position => session.Walk.Cell(now);
        public double Now => now;

        public void Say(string line) => session._modMessages.Add(InstanceShopPoe2.ChatLine(line));

        public void AddGold(uint amount)
        {
            session._gold = (uint)Math.Min(uint.MaxValue, (ulong)session._gold + amount);
            session._modMessages.Add(session.GoldMessage());
            session.ProgressChanged();
        }

        public Item? CreateItem(string typeId, int stack) =>
            session._itemTypes.TryGetValue(typeId, out var type) ? Poe2Items.Create(type, stack) : null;

        public string? TypeOf(Item item) => session._itemTypesByHash.GetValueOrDefault(item.TypeHash)?.Id;
    }
}
