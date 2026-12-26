# Changelog

## [2.1.0]

### Play together on PC and Quest

- Add a standalone Quest version. PC and Quest players can join each other's games.
- Add online play through Epic Online Services. Nobody needs an Epic account. Games are public or joined with an 8-digit code, which can be typed on a keypad in VR.
- Add games over the same Wi-Fi. Steam lobbies and invites still work on PC. The NETWORK button in the menu switches between them.
- Add voice chat for games that do not run through Steam.

### Fixes

- Everyone now goes Home when the host is the last player to die. Ghosts used to be left behind in the night.
- The shared Henry now flickers, hides and groans for every player instead of being a still picture for everyone but the host.
- Henry keeps hunting after the host dies.
- With individual Henrys, a player waiting in the main room no longer keeps everybody's Henry away.
- Smile appears as far away as in the base game again. Version 2.0 put him much closer, which left less than half the time to escape.
- The clown no longer vanishes and attacks while another player is looking at him.
- The clown now stays a threat to everyone in the room after the host leaves it or dies.
- Players no longer load Home twice after everyone has died.
- Remove the hidden camera feed that was sent after a death. Nothing displayed it, and it cost performance.

## [2.0.0]

### Multiplayer

- Support lobbies with up to 10 players and improve player, monster, puzzle, battery, vent, and progression synchronization.
- Improve packet validation, host migration, disconnect cleanup, and ghost spectator handling.
- Add a public API for third-party host-selected multiplayer game modes.

### Session options

- Add lobby capacity, privacy controls, and a door-based ready check.
- Add team exit charging, individual Henrys, Gauntlet wipe rules, and ghost voice access settings.
- Keep Gauntlet progress session-only and protect campaign saves.
- Synchronize night starts and exits, including the game's fade and door sound.

### Voice and entities

- Add microphone volume up to 200 percent and received voice gain up to +12 dB with peak limiting.
- Add a host-controlled ghost voice policy.
- Make ghost entity visibility reflect living players' views.
- Improve individual Henry movement, appearance, and damage behavior.
- Fix dark-room ambience continuing for ghosts and limit Smile's spawn distance.

### Interface and reliability

- Redesign the multiplayer interface with the game's ARCADECLASSIC font and a red, white, and black palette.
- Improve lobby layout, ready indicator, settings descriptions, friend list, and VR pointer interaction.
- Reduce repetitive log messages and make routine diagnostics opt-in.
- Improve VR tracking recovery and reorganize synchronization and patch code.
- Remove trailer-only actor recording, playback, and entity staging tools.
