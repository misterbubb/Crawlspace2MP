# Custom game modes

Other BepInEx plugins can add their own game modes, which the host then picks in the multiplayer menu. This is available on PC.

Reference `Crawlspace2MP.dll` in your project, but do not ship a copy of it. Every player in the game needs a compatible version of your plugin.

## Example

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

## Rules

- `Id` has to be unique.
- Change `ProtocolVersion` whenever versions of your mode can no longer play together.
- `GameModeBase` has an empty version of every callback, so you only override what you need: turning the mode on and off, updates, scene changes, deaths, completed nights and messages.
- The host decides. Clients ask with `SendRequestToHost(byte[])`, the host checks the request and sends the result to everyone with `Broadcast(byte[])`.
- Messages always arrive and can be up to 4,096 bytes long.
- `GameModeAPI.SelectMode("example.lastalive")` picks a mode from code. Only the host can do this.
