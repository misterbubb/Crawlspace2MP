# Crawlspace 2 Multiplayer

Online co-op for Crawlspace 2, for up to 10 players. PC and standalone Quest players can play together.

This is an unofficial community mod. Everyone in a game needs the same version of it.

## Features

- **PC and Quest together.** Public games, or private ones with an 8-digit code. No account needed
- **Steam and Wi-Fi.** Steam lobbies and invites on PC, and games on the same network without internet
- **Everything is shared.** Players, puzzles, batteries, monsters and night progress
- **Proximity voice chat**
- **Ghosts.** Players who die can stay and watch the others
- **Session rules.** Team exit charging, a Henry for each player, Gauntlet, and whether ghosts can talk to the living
- **Custom game modes** through a [public API](docs/GAME-MODES.md)

## Installation

**PC:** install [Crawlspace2MP](https://thunderstore.io/c/crawlspace-2/p/Bub/Crawlspace2MP/) with Thunderstore Mod Manager or r2modman. To install it by hand, set up BepInEx 5 and extract the package into the game folder.

**Quest:** follow the [Quest guide](quest/README.md).

Finish Night 0 on your own first. After that, the multiplayer menu is on the wall at Home.

## Playing together

The **NETWORK** button in the menu chooses how you connect:

| Network | Who can join | Good to know |
| --- | --- | --- |
| Online | PC and Quest, anywhere | Uses Epic Online Services, without an Epic account |
| Steam | PC | Friends list, invites and Steam voice. Steam must be running |
| Wi-Fi | PC and Quest on the same network | Works without internet |

The host picks the number of players, who can join, and the session rules.

## Something not working?

Ask in the [Discord](https://discord.com/invite/BDZ6NjegeR), or [open an issue](https://github.com/misterbubb/Crawlspace2MP/issues) with your log file:

- **PC:** set `VerboseLogging` to `true` in `BepInEx/config/com.crawlspace2.multiplayer.cfg`, make the problem happen again, and attach `BepInEx/LogOutput.log`.
- **Quest:** see the [Quest guide](quest/README.md#something-not-working).

## For developers

- [Building from source](docs/BUILDING.md)
- [Making a custom game mode](docs/GAME-MODES.md)
- [Contributing](CONTRIBUTING.md)
- [Publishing a release](docs/RELEASING.md)

## License and privacy

The mod is released under the [MIT License](LICENSE). [Third-party notices](THIRD-PARTY-NOTICES.md) lists the libraries it uses and what is sent to Epic when you play online.

## Support

If you enjoy the mod, you can [support me on Ko-fi](https://ko-fi.com/mrbub). It is completely optional and much appreciated. 💜
