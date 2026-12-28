# Building from source

```powershell
dotnet build
```

That builds the PC and the Quest version, and puts both release zips in `artifacts/release`. You need the .NET 8 SDK or newer.

## First-time setup

1. Copy `Directory.Build.user.props.template` to `Directory.Build.user.props` and set the folder of your game. It needs BepInEx 5 and Crawlspace2MP installed. The build takes the game's files from there.
2. For online play, add Epic's SDK and the mod's Epic settings as described in [`lib/README.md`](../lib/README.md). Without them, the mod builds with Wi-Fi only.
3. For the Quest version, add the files listed in [`quest/BUILDING.md`](../quest/BUILDING.md). Without them, only the PC version is built.

None of these files can be part of the repository, and Git ignores them.

## Where things are

| Folder | Contents |
| --- | --- |
| `src/Core` | The session: players, puzzles, batteries, monsters, night progress and voice |
| `src/Networking` | The Online and Wi-Fi connections behind one interface, `INetworkTransport` |
| `src/Patches` | Harmony patches to the game |
| `src/UI` | The multiplayer menu |
| `src/Api` | The public API for custom game modes |
| `src/Platform` | Differences between the PC and Quest versions of the game |
| `src/Quest` | What only the headset needs |
| `assets` | The script that made the helmet paintable |
| `src/Testing` | The automatic test, described in [`quest/BUILDING.md`](../quest/BUILDING.md#automatic-test) |
