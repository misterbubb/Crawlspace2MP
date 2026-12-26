# Building from source

The mod needs files from the game, BepInEx and Epic that cannot be part of this repository. [`lib/README.md`](../lib/README.md) lists them and says where each one goes.

## PC

```powershell
dotnet build Crawlspace2MP.sln -c Release
```

The project targets .NET Framework 4.7.2. The finished files end up in `Thunderstore/BepInEx`. To copy them into the game as well, name its plugin folder:

```powershell
dotnet build Crawlspace2MP.csproj -c Release -p:GamePluginsDir="D:\Games\Crawlspace 2\BepInEx\plugins"
```

Without Epic's SDK, the mod builds with Steam and Wi-Fi only.

## Quest

See [`quest/BUILDING.md`](../quest/BUILDING.md).

## Where things are

| Folder | Contents |
| --- | --- |
| `src/Core` | The session: players, puzzles, batteries, monsters, night progress and voice |
| `src/Networking` | The Online, Steam and Wi-Fi connections behind one interface, `INetworkTransport` |
| `src/Patches` | Harmony patches to the game |
| `src/UI` | The multiplayer menu |
| `src/Api` | The public API for custom game modes |
| `src/Platform` | Differences between the PC and Quest versions of the game |
| `src/Quest` | What only the headset needs |
| `src/Preloader` | BepInEx patcher that makes sure the Steam library is in place |
| `src/Testing` | The automatic test, described in [`quest/BUILDING.md`](../quest/BUILDING.md#automatic-test) |
