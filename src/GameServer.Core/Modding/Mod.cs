using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Modding;

/// <summary>
/// A server mod: derive from it in a class library built as <c>mods/&lt;Name&gt;/&lt;Name&gt;.dll</c> and override the hooks
/// needed (Agents/docs/modding.md). One instance serves every session. <see cref="ModHost"/> makes one hook call at a time,
/// so a mod's own fields need no lock. A hook that throws stops its mod until it is loaded again.
/// </summary>
public abstract class Mod
{
    internal Action<string> Logger { get; set; } = _ => { };

    /// <summary>The mod's own folder, for its settings and data. Empty in the constructor, set from <see cref="OnLoad"/> on.</summary>
    public string Folder { get; internal set; } = "";

    /// <summary>Writes a line to the Gateway's log.</summary>
    protected void Log(string line) => Logger(line);

    /// <summary>The mod was loaded: at the Gateway's start, or again after its DLL changed or <c>/mods reload</c>. A reload
    /// makes a new instance.</summary>
    public virtual void OnLoad() { }

    /// <summary>The mod is about to be replaced or removed, or the Gateway stops. Save what the next instance needs and stop
    /// every thread and timer the mod started.</summary>
    public virtual void OnUnload() { }

    /// <summary>The client has loaded an area and the player is in it, or the mod was loaded while the player was there. It
    /// comes before the session's other hooks. Every change of area is a new session.</summary>
    public virtual void OnEnter(IModSession session) { }

    /// <summary>A chat line starting with a slash: <c>/Hello a b</c> is command "hello", arguments "a b". Return true to
    /// answer it; false passes it on to the next mod, then to the server's own commands.</summary>
    public virtual bool OnCommand(IModSession session, string command, string arguments) => false;

    /// <summary>A monster died. <see cref="ModKill.Drops"/> can be changed before it falls to the ground.</summary>
    public virtual void OnKill(IModSession session, ModKill kill) { }

    /// <summary>Items are about to fall to the ground, from a killed monster (after <see cref="OnKill"/>) or an opened chest.
    /// Add, remove or replace them. Quest items are not in the list.</summary>
    public virtual void OnDrops(IModSession session, List<Item> drops) { }

    /// <summary>Every server frame, about 30 times a second. Keep it short: the client waits for the frame.</summary>
    public virtual void OnTick(IModSession session) { }
}

/// <summary>A player in an area, as a mod sees it. Use it only during the hook it was passed to.</summary>
public interface IModSession
{
    string Character { get; }

    /// <summary>The area's WorldAreas Id ("G1_2" is Clearfell), or null when the server does not know it.</summary>
    string? AreaId { get; }

    int Level { get; }
    uint Gold { get; }

    /// <summary>The player's grid cell, by the server's estimate.</summary>
    (int X, int Y) Position { get; }

    /// <summary>Seconds on the session's clock, for timers.</summary>
    double Now { get; }

    /// <summary>Prints a line in the player's chat.</summary>
    void Say(string line);

    /// <summary>Adds gold to the character and saves it.</summary>
    void AddGold(uint amount);

    /// <summary>A plain item of a BaseItemTypes Id ("Metadata/Items/Currency/CurrencyIdentification"), the stack limited to
    /// what the type holds; null for a type the server has no data for.</summary>
    Item? CreateItem(string typeId, int stack = 1);

    /// <summary>An item's BaseItemTypes Id, or null when the server has no data for it.</summary>
    string? TypeOf(Item item);
}

/// <summary>A killed monster. <paramref name="VarietyId"/> is its MonsterVarieties Id. <paramref name="Drops"/> is what it
/// drops: add, remove or replace items. A boss's quest item is not in the list, so a mod cannot lose it.</summary>
public sealed record ModKill(string? VarietyId, int Level, MonsterRarity Rarity, List<Item> Drops);
