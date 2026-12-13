# Changelog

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
