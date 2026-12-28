# Building the Quest version

For contributors. To install the mod, see [`README.md`](README.md).

Put these under `lib/quest`. None of them belong in the repository:

| Folder | Contents |
| --- | --- |
| `lib/quest/loader` | `MelonLoader/net8` from LemonLoader's `melon_data.zip` |
| `lib/quest/interop` | The game's generated assemblies: `adb pull /sdcard/MelonLoader/com.DefaultCompany.VRFighter/MelonLoader/Il2CppAssemblies lib/quest/interop` |

After that, `dotnet build` in the main folder also builds the Quest version. See [Building from source](../docs/BUILDING.md).

Use the files from LemonLoader 0.6.5.1. The next LemonLoader moves to a new major version of Il2CppInterop, so expect to adapt the mod for it.

For the helmet, run `python quest/make_quest_assets.py lib/mpassets quest/mpassets.quest` once. Do that again whenever `lib/mpassets` changes. `assets/paint_helmet.py` is what made the helmet in it paintable, and does not have to be run again.

## Notes for contributors

Both builds compile the same `src` folder. `src/Platform` hides the differences and `src/Quest` holds what only the headset needs. The game runs on IL2CPP there, which causes most surprises:

- Private game fields are properties, so use `GameField(...)`.
- Small game methods are often inlined into their callers, and a patch on them never runs. `QuestPatches.cs` replaces those.
- The same game object can arrive in a new wrapper each time. Use `UnityKey<T>` for dictionaries and sets.
- Float and vector arrays must be created through `QuestFloats` or `QuestMesh`. The generated wrappers crash the game.

### Automatic test

`src/Testing` plays a real online game between a PC and a Quest without anyone touching them, and writes a report to `BepInEx/config/Crawlspace2MP-test-report.txt`. Put a name into `UserData/Crawlspace2MP/autotest.txt` on the headset, start the PC game with `-c2mptest <that name>`, then start the Quest game. `-c2mphost` instead makes the PC stand in as a host while you play on the headset. Neither runs in a normal launch, and unlocked nights stay as they are.
