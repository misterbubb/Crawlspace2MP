# Crawlspace 2 Multiplayer

Online co-op for Crawlspace 2, for up to 10 players. PC and standalone Quest players can play together.

This is an unofficial community mod. Everyone in a game needs the same version of it.

## Features

- **PC and Quest together.** Public games, or private ones with an 8-digit code. No account needed
- **Wi-Fi.** Games on the same network, without internet
- **Everything is shared.** Players, puzzles, batteries, monsters and night progress
- **Proximity voice chat** that is muffled by walls and echoes in the vents
- **Ghosts.** Players who die can stay and watch the others
- **Your own name and color.** Type your name in the menu and pick a color for your headset. Your face on the map matches it, and no two players share one
- **Results and a wrist list.** See who escaped and what got the others, and who is still alive during a night
- **Session rules.** Team exit charging, a Henry for each player, Gauntlet, and whether ghosts can talk to the living
- **Custom game modes** through a [public API](docs/GAME-MODES.md)

## Installation

**PC:** install [Crawlspace2MP](https://thunderstore.io/c/crawlspace-2/p/Bub/Crawlspace2MP/) with Thunderstore Mod Manager or r2modman. To install it by hand, set up BepInEx 5 and extract the package into the game folder.

**Quest:** follow the [Quest guide](quest/README.md).

Finish Night 0 on your own first. After that, the multiplayer menu is on the wall at Home.

## Playing together

**Network** on the Host page chooses how you connect. It applies to joining too:

| Network | Who can join | Good to know |
| --- | --- | --- |
| Online | PC and Quest, anywhere | Uses Epic Online Services, without an Epic account |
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

The mod is released under the [MIT License](LICENSE). It is not affiliated with Kiririn, Epic Games or Meta.

Online play uses Epic Online Services. To connect players, Epic gets the name you play under and a random ID for your device, and others in your lobby can see the name. You don't need an account. The Epic Online Services SDK is copyright Epic Games, Inc. It comes "as is", without any warranty from Epic, and may only be used as part of this mod.

## Support

If you enjoy the mod, you can [support me on Ko-fi](https://ko-fi.com/mrbub). It is completely optional and much appreciated. 💜
