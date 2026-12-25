# Server mods

A mod is a .NET class library the Gateway loads. It changes the server only: the client is not touched and needs nothing installed.

## Install

Put each mod in a folder of its own name under `mods`, in the Gateway's working folder (the one that holds `data`). The Gateway looks at the folder every second, so no restart is needed.

```
mods/
  HelloMod/
    HelloMod.dll
```

Type `/mods` in chat to list the mods. One that failed is listed with the reason, and the Gateway's log has the whole error. To remove a mod, delete its folder, also while the Gateway runs. `Game_POE2_MODS` names another folder; `Game_POE2_MODS=0` loads none.

**A mod is ordinary code with the server's rights on your computer. Install only mods you trust, and prefer ones you can read.**

## Write

Copy [samples/HelloMod](../../samples/HelloMod/HelloMod.cs). It greets the player, answers `/hello` and doubles gold drops. [IdentifiedDrops](../../samples/IdentifiedDrops/IdentifiedDrops.cs) is a one-hook mod: loot drops identified.

```csharp
using GameServer.Core.Modding;

public sealed class MyMod : Mod
{
    public override void OnEnter(IModSession session) => session.Say("Hello!");
}
```

The assembly name must match the folder name, and the library must hold exactly one public `Mod` class. Outside this repository, replace the sample's `ProjectReference` with the server's built DLL:

```xml
<Reference Include="GameServer.Core" HintPath="C:\path\to\GameServer.Core.dll" Private="false" />
```

| Hook | When |
|---|---|
| `OnLoad()` | the mod was loaded, at the start or by a reload; `Folder` is the mod's own folder |
| `OnUnload()` | the mod is about to be replaced or removed, or the Gateway stops |
| `OnEnter(session)` | the client has loaded an area, or the mod was loaded while the player was in one. Comes before the session's other hooks |
| `OnCommand(session, command, arguments)` | a chat line starting with `/`; return `true` to answer it, `false` to pass it on. Mods come before most of the server's own commands |
| `OnKill(session, kill)` | a monster died; change `kill.Drops` before it falls |
| `OnDrops(session, drops)` | items are about to fall, from a killed monster or an opened chest; change the list |
| `OnTick(session)` | every server frame, about 30 times a second |

`IModSession` gives the character, area, level, gold, position and clock, and can `Say`, `AddGold`, `CreateItem` and `TypeOf`. [Mod.cs](../../src/GameServer.Core/Modding/Mod.cs) documents each member.

## Reload while you play

Build the mod into its folder. The Gateway replaces the running copy about two seconds after the DLLs stop changing, and calls `OnEnter` again for the player.

```powershell
dotnet build -c Release -o C:\path\to\mods\MyMod
```

Only DLLs are watched. After changing a settings file, or to start a stopped mod again, type `/mods reload`: it reloads every mod.

A reload makes a new instance, so its fields start empty. Save what has to survive in `OnUnload` and read it back in `OnLoad`. Stop your threads and timers in `OnUnload` too: they would go on running the old code. The game waits while a mod loads, so keep `OnLoad` short.

## Rules

- One mod instance serves every session, and hooks run one at a time. Fields need no lock.
- Use a session only during the hook it came with. Every change of area makes a new one.
- A hook that throws stops its mod until it is loaded again. The game goes on without it. A hook that never returns stops the server.
- A mod is built against one server version. If an update changes something it uses, the mod stops with an error in `/mods`: rebuild it.
- Nothing is saved for a mod. Keep its data in files under `Folder`. `Assembly.Location` is empty, as mods run from memory.

## Not included

Client changes, custom network messages, native libraries, and dependencies between mods. Add a hook when a mod needs it, with a test in [ModLoaderPoe2Tests.cs](../../tests/GameServer.Core.Tests/ModLoaderPoe2Tests.cs).
