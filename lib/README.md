# Files needed for building

The files below belong to others, so they are not in this repository and Git ignores them.

The files from the game and BepInEx are found by themselves once `GamePath` is set in `Directory.Build.user.props`. Copy them here only if you build on a PC without the game.

## From `Crawlspace 2_Data/Managed/`

- `Assembly-CSharp.dll`
- `UnityEngine.dll`
- `UnityEngine.CoreModule.dll`
- `UnityEngine.AudioModule.dll`
- `UnityEngine.PhysicsModule.dll`
- `UnityEngine.AIModule.dll`
- `UnityEngine.AnimationModule.dll`
- `UnityEngine.IMGUIModule.dll`
- `UnityEngine.UI.dll`
- `UnityEngine.UIModule.dll`
- `UnityEngine.VideoModule.dll`
- `UnityEngine.InputLegacyModule.dll`
- `UnityEngine.AssetBundleModule.dll`
- `UnityEngine.TextRenderingModule.dll`
- `Unity.TextMeshPro.dll`
- `UnityEngine.TextCoreFontEngineModule.dll`
- `UnityEngine.TextCoreTextEngineModule.dll`
- `UnityEngine.XRModule.dll`
- `Unity.InputSystem.dll`
- `Unity.XR.Management.dll`
- `Unity.XR.Interaction.Toolkit.dll`

## From `BepInEx/core/`

- `BepInEx.dll`
- `0Harmony.dll`

## Epic Online Services, for online play

Download the SDK yourself from the [Epic developer portal](https://dev.epicgames.com/portal) with the account that owns the mod's product, after accepting Epic's agreement. Do not take the files from another project. The mod is written for SDK 1.19.1.2.

| File | From |
| --- | --- |
| `lib/eos/csharp/` | The `Source` folder of the C# SDK |
| `lib/eos/EOSSDK-Win64-Shipping.dll` | The C# SDK's binaries |
| `lib/eos/libEOSSDK.so` | The Android SDK, `arm64-v8a` |
| `lib/eos/classes.dex` (and `classes2.dex`, ...) | The Android SDK's Java classes and the AndroidX libraries they need, converted with Android's `d8` tool |

The mod's own Epic credentials go in `local/Crawlspace2MP.eos.txt`, or in `BepInEx/config/Crawlspace2MP.eos.txt` of your game, and are built into the DLL. Players can read them there, as in any game that uses Epic, so give the client only the `Peer2Peer` policy and nothing that can manage the product. Never commit the file.

```
ProductId=
SandboxId=
DeploymentId=
ClientId=
ClientSecret=
```

## Helmet

`lib/mpassets` is the bundle with the helmet and headset that players wear. Without it, the build takes the one from the mod in your game folder.

## Quest references

See [`quest/BUILDING.md`](../quest/BUILDING.md).

## Private archive for GitHub Actions

The archive is extracted into `lib`, so its root holds the DLLs above plus the mod's `mpassets` bundle. The workflow rejects an archive missing any of those.

Release builds also need `eos/` and `quest/` in the archive, laid out as above, with `mpassets.quest` in `quest/`. Keep the archive and its contents out of the Git repository.
