# Crawlspace 2 Multiplayer

Crawlspace 2 Multiplayer adds Steam-based online co-op to Crawlspace 2, with support for up to 10 players. It is a community mod and requires each player to install the same mod version.

## Features

- Steam lobbies, invites, join codes, and a VR lobby interface
- Player, puzzle, battery, monster, and night progression synchronization
- Proximity voice chat and ghost spectating
- Optional team exit charging, individual Henrys, and Gauntlet rules
- A public API for third-party multiplayer game modes

## Installation

Install through Thunderstore or a compatible mod manager. For a manual install, extract the package into the game directory while preserving its `BepInEx` folder structure. The package includes the BepInEx preloader patcher and multiplayer plugin.

Complete Night 0 solo before joining or hosting a lobby. All players must use the same mod version. The host chooses lobby capacity and privacy in the multiplayer interface.

## Compatibility

- Crawlspace 2 PC version with BepInEx 5
- Steam must be running for multiplayer and Steam Voice
- Quest standalone is not currently supported

## Configuration and bug reports

The configuration file is `BepInEx/config/com.crawlspace2.multiplayer.cfg`. `VerboseLogging` is off by default. Enable it when reproducing a problem, then include `BepInEx/LogOutput.log` with your report. Open a GitHub issue or get community help in the [Crawlspace 2 Multiplayer Discord](https://discord.com/invite/BDZ6NjegeR).

## Building from source

The project targets .NET Framework 4.7.2 and references BepInEx, Unity, and Crawlspace 2 assemblies. Those assemblies are not distributed in this repository. Copy the files listed in [`lib/README.md`](lib/README.md) into `lib/` from your own installation, then build with the .NET SDK:

```powershell
dotnet build Crawlspace2MP.sln -c Release
```

The build stages plugin files under `Thunderstore/BepInEx`. It does not install into a game unless `GamePluginsDir` is explicitly set:

```powershell
dotnet build Crawlspace2MP.csproj -c Release -p:GamePluginsDir="D:\Games\Crawlspace 2\BepInEx\plugins"
```

GitHub Actions builds need a private ZIP of the reference assemblies. Configure the repository variable and secret described under [CI and release setup](#ci-and-release-setup). Do not commit game assemblies or credentials.

## Custom game modes

Third-party BepInEx plugins can register host-selected modes through the public API in `Crawlspace2MP.dll`. Every connected player must install a compatible version of the mode plugin. Mode IDs must be unique. Change `ProtocolVersion` when the mode's network rules or payload format become incompatible.

Reference `Crawlspace2MP.dll` when compiling an add-on. Do not include a second copy in its package.

```csharp
using BepInEx;
using Crawlspace2MP;

[BepInPlugin("example.crawlspace.lastalive", "Last Alive Mode", "1.0.0")]
[BepInDependency("com.crawlspace2.multiplayer")]
public sealed class LastAlivePlugin : BaseUnityPlugin
{
    private void Awake()
    {
        if (!GameModeAPI.Register(new LastAliveMode()))
            Logger.LogError("Could not register Last Alive Mode");
    }
}

public sealed class LastAliveMode : GameModeBase
{
    public override string Id => "example.lastalive";
    public override string ProtocolVersion => "1";
    public override string DisplayName => "LAST ALIVE";
    public override string Description => "A short explanation shown in the session rules panel.";

    public override void OnPlayerDeath(GameModeContext context, int peerId, bool localPlayer, int deathType)
    {
        if (context.IsHost)
            context.SetStatus("A player died");
    }
}
```

`GameModeBase` provides empty implementations for unused callbacks. Callbacks cover mode enable/disable, per-frame updates, scene changes, deaths, completed nights, and mode messages. Clients can send requests with `SendRequestToHost(byte[])`. The host must validate requests before acting. The host sends authoritative state with `Broadcast(byte[])`. Messages are reliable and limited to 4,096 bytes. `GameModeAPI.SelectMode("example.lastalive")` lets the host select a registered mode from code. Built-in Gauntlet shares the selector and stays in Crawlspace2MP to coordinate progression and campaign-save protection.

## CI and release setup

Build automation needs game reference assemblies and the `mpassets` bundle without checking them into this public repository. Store a ZIP of the required files described in [`lib/README.md`](lib/README.md) in an authenticated download location, then configure:

- Repository secret `GAME_REFERENCE_ARCHIVE_URL` with the private ZIP link (OneDrive share links are converted to direct downloads)
- Repository secret `GAME_REFERENCE_ARCHIVE_TOKEN` if the URL requires a bearer token
- Protected GitHub Environment `github-release` with required reviewers
- Protected GitHub Environment `thunderstore-release` with required reviewers
- Environment secret `TCLI_AUTH_TOKEN` in `thunderstore-release`
- Repository variable `THUNDERSTORE_NAMESPACE` with the owning Thunderstore team namespace

Forked pull requests do not receive repository secrets, so they cannot download the private build archive and their compile job will stop with a clear error. Maintainers can validate those changes on a branch with access. Keep game references out of public pull requests and the repository.

Push a `vMAJOR.MINOR.PATCH` tag to prepare a GitHub release. GitHub release approval uses `github-release`. Thunderstore publishing is started independently from Actions and uses `thunderstore-release`, allowing GitHub-only releases. The package config targets the Crawlspace 2 community and Mods category. Set `THUNDERSTORE_NAMESPACE` to the owning team namespace (`Bub` for the current listing).

Use **Actions → Build and validate** for a manual, versioned package build; its version must match the plugin and manifest. Push and pull request builds upload the staged install files, while tagged and manual builds also upload the validated Thunderstore package.

Keep the plugin version, Thunderstore manifest, and changelog synchronized. Release workflows reject mismatched versions and duplicate releases.

## Contributing

See [`CONTRIBUTING.md`](CONTRIBUTING.md) for build requirements and review expectations. Issues and pull requests should use the supplied templates.

### 💜 Support My Work

If you enjoy my mods and would like to support future development, consider supporting me on Ko-fi!

Donations are completely optional but greatly appreciated. Your support helps me continue creating, maintaining, and improving free mods for the community.

☕ **[Support me on Ko-fi](https://ko-fi.com/mrbub)**
