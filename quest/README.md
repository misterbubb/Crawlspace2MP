# Crawlspace 2 Multiplayer on Quest

Play Crawlspace 2 with friends on Quest and PC. After setup, you don't need a PC to play.

Tested on Quest 3 with game version 1.9. Quest 2, Pro and 3S should work but have not been tested.

> **Warning: this erases your progress in the game.** You need to finish Night 0 again before you can play multiplayer.

## What you need

- Crawlspace 2 from the Meta store
- A PC and a USB cable
- [Developer mode](https://developers.meta.com/horizon/documentation/native/android/mobile-device-setup/) turned on for your headset
- [SideQuest](https://sidequestvr.com/setup-howto), or another app that can install APK files on your headset
- `Crawlspace2MP-Quest`, the zip file with the mod, from the [releases page](https://github.com/misterbubb/Crawlspace2MP/releases)
- `com.lavagang.melonloader.installer.apk` from [LemonLoader 0.6.5.1](https://github.com/LemonLoader/MelonLoader/releases/tag/0.6.5.1). Use exactly this version

## Step 1: Prepare the game

1. Start Crawlspace 2 once on the headset, then close it.
2. Connect the headset to the PC and install the LemonLoader APK with SideQuest.
3. On the headset, open **MelonLoader Installer** from your apps, under Unknown Sources. Allow both permissions it asks for.
4. Pick **VRFighter** from the list. That is the name Crawlspace 2 has here.
5. Press **Patch** once and wait. Say yes when it asks to uninstall the game and to install it again.
6. When it says the game was patched, close the installer.
7. Start Crawlspace 2 and allow file access when it asks. **Keep the headset on.** The first start usually takes 1 to 3 minutes and only shows a loading screen. Later starts are quick.
8. When you are in the game, close it.

## Step 2: Add the mod

1. On the PC, extract the `Crawlspace2MP-Quest` zip.
2. Open the headset in File Explorer and go to `MelonLoader`, then `com.DefaultCompany.VRFighter`.
3. Copy `Crawlspace2MP.Quest.dll` from the zip into the `Mods` folder.

## Step 3: Play

1. Put the headset on, then start the game. The multiplayer menu is on the wall at Home.
2. On the **Host** page, set **Network** to **Online** to play with anyone on PC or Quest.
3. Host a game or join one. Allow the microphone if you want to talk.

Everyone needs the same version of the mod.

## Good to know

- An "Unofficial App" warning when you start the game is normal. Close it and the game continues.
- **To update the mod,** repeat step 2 with the new zip.
- **If the store updates the game,** the mod is removed. Check that the mod supports the new version, then repeat all steps.

## Something not working?

- **Patching fails with `DirectoryNotFoundException`:** the installer still has the old location of the game. Close it completely, open it again, and patch once more.
- **Patching fails in another way:** take a picture of the text in the installer and include it in your report.
- **Stuck on the loading screen the first time:** give it 10 minutes with the headset on. Then close the game and start it again. You don't need to patch it again.
- **The game closes while it is starting:** start it again and keep the headset on. This can happen when the headset loses tracking during the start.
- **No multiplayer menu:** check that `Crawlspace2MP.Quest.dll` is in `MelonLoader/com.DefaultCompany.VRFighter/Mods`.
- **Online is missing under Network:** download the zip again and repeat step 2.
- **Anything else:** [report it](https://github.com/misterbubb/Crawlspace2MP/issues) and attach the newest `mp_` log file from `MelonLoader/com.DefaultCompany.VRFighter/UserData/Crawlspace2MP`.

## About online play

Online play uses Epic Online Services. To connect players, Epic gets the name you play under and a random ID for your device, and others in your lobby can see the name. You don't need an account. The Epic Online Services SDK is copyright Epic Games, Inc. It comes "as is", without any warranty from Epic, and may only be used as part of this mod.
