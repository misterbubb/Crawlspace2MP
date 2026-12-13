# Private build references

The DLL references in this folder are ignored by Git and are not included in this repository. Copy them from your own game and BepInEx installation.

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
- `UnityEngine.ImageConversionModule.dll`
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

For GitHub Actions, the private reference archive must contain these DLLs at its root, plus `steam_api64.dll` and the mod's `mpassets` bundle. The workflow stages all three into the package and rejects an archive missing any of them. Keep the private archive and its binary contents out of the Git repository.

## From `BepInEx/core/`

- `BepInEx.dll`
- `0Harmony.dll`
