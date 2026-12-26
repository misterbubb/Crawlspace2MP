# Crawlspace 2 Multiplayer on Quest

Play Crawlspace 2 with friends on Quest and PC. After setup, you don't need a PC to play.

Tested on Quest 3 with game version 1.9. Quest 2, Pro and 3S should work but have not been tested.

> **Warning: this erases your progress in the game.** You need to finish Night 0 again before you can play multiplayer.

## What you need

- Crawlspace 2 from the Meta store
- A Windows PC and a USB cable
- [Developer mode](https://developers.meta.com/horizon/documentation/native/android/mobile-device-setup/) turned on for your headset
- `Crawlspace2MP-Quest`, the zip file with the mod, from the [releases page](https://github.com/misterbubb/Crawlspace2MP/releases)
- `lemoninstaller-win-x64.zip` from [LemonLoader 0.6.5.1](https://github.com/LemonLoader/MelonLoader/releases/tag/0.6.5.1). Use exactly this version

## Step 1: Prepare the game

1. Start Crawlspace 2 once on the headset, then close it.
2. Connect the headset to the PC. Put it on and allow USB debugging.
3. On the PC, extract the LemonLoader zip and open the installer.
4. Pick Crawlspace 2, press **Patch**, and wait until it is finished.
5. Put the headset on, start the game and allow file access when it asks. This first start can take several minutes. If the game closes by itself, start it again.
6. When you are in the game, close it.

## Step 2: Add the mod

1. On the PC, extract the `Crawlspace2MP-Quest` zip.
2. Open the headset in File Explorer and go to `MelonLoader`, then `com.DefaultCompany.VRFighter`.
3. Copy the `Mods` and `UserData` folders from the zip into it. If Windows asks, merge the folders.

## Step 3: Play

1. Put the headset on, then start the game. The multiplayer menu is on the wall at Home.
2. Set **NETWORK** to **Online** to play with anyone on PC or Quest.
3. Host a game or join one. Allow the microphone if you want to talk.

Everyone needs the same version of the mod.

## Good to know

- An "Unofficial App" warning when you start the game is normal. Close it and the game continues.
- **To update the mod,** repeat step 2 with the new zip.
- **If the store updates the game,** the mod is removed. Check that the mod supports the new version, then repeat all steps.

## Something not working?

- **Patching fails:** copy the text from the LemonLoader window and include it in your report.
- **The game closes while it is starting:** start it again and keep the headset on. This can happen when the headset loses tracking during the start.
- **No multiplayer menu:** check that `Crawlspace2MP.Quest.dll` is in `MelonLoader/com.DefaultCompany.VRFighter/Mods`.
- **Online is missing under NETWORK:** copy the `UserData` folder from the zip again.
- **Anything else:** [report it](https://github.com/misterbubb/Crawlspace2MP/issues) and attach the newest `mp_` log file from `MelonLoader/com.DefaultCompany.VRFighter/UserData/Crawlspace2MP`.
