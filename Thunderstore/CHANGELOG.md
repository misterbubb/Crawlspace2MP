# Changelog

## [2.3.0]

Everyone in a game needs this version.

### Voice chat

- Voices are muffled by walls and corners, and echo in the vents. Around a corner they get clearer bit by bit. Ghosts are always heard clearly.
- On Quest, a voice no longer repeats over and over while a night loads.
- Speech that piled up during loading is skipped. Before, a voice could stay behind by up to two seconds.

### Monsters

- Henry hunts whoever is closest to him in the vents. Before, he only went after the host, even when the host was in the main room, and vanished in front of others when the host walked away from him.
- With a Henry for each player, a teammate in the main room no longer makes yours vanish right in front of you.
- Dead players no longer see and hear a second Jeff, Sparky or Smile that is not really there.
- Getting rid of Jeff or Sparky no longer brings the next one right away when the host still has theirs.
- Flashing your Jeff no longer counts against the next Jeff of somebody else.
- Jeff stands still from the moment he shows up.

### Exit door

- Redesign the screen while you charge the door. The sign turns from red to green, and everyone who is alive has their smiley on it, which lights up when their share is done.
- The text is on the screen now, and no longer floats in front of the door.

## [2.2.0]

### New menu

- The multiplayer menu is now a wooden board between the two windows at Home, made to look like part of the game: its pixel font, the calendar's arrows and click sound, and wood from the wardrobe.
- Show one thing at a time: Host, Join, Color and Name, and in a lobby Players, Rules, Voice and Color. The buttons for what you can do are always along the bottom.
- Make all text larger and easier to read in a headset.
- Add a list of everyone in the lobby that shows who is ready.
- Show what to do next, such as picking a night or touching the front door.
- Type game codes on a normal keypad, and show them as two groups of four digits.
- Turn pages in long lists with the arrows or the right stick.
- Match the sign on the front door and the Night 0 sign to the new look.

### Your own name and color

- Type your name on the new Name page, on PC and Quest. It is saved on your device.
- Pick the color of your headset on the new Color page, with your helmet in front of the menu to try it on. There are ten, one for each player in the largest lobby, and it is remembered.
- It is painted onto the helmet's shell and the stripe of the headset, with all the dirt and scratches. The lamp, straps and lenses stay as they are.
- Your face on the minimap and your name on the wrist list have the same color, and so do the lists in the lobby and the results.
- Nobody has to share. If somebody already has your color, you get a free one.

### Playing together

- Show the results of the night when everyone is back Home: who escaped, what killed the others and how long they lasted. It also counts each player's escapes since the lobby opened.
- Show everyone's name next to the minimap on your wrist, with who is still alive.
- Mute single players from the Players page. This only changes what you hear.

### Without Steam

- Remove Steam lobbies and invites. Online does the same for PC and Quest: open games are in the list, and private ones are joined with a code.
- The mod no longer needs Steam's library, and no longer adds files to the game folder.
- Your name no longer comes from Steam. Until you type one, you are called something like "PC 482".

### Fixes

- The faces on the minimap now show the right colors. Dead players turn gray.
- The menu, its laser and the signs no longer show through when the screen fades to black.
- The hint at Home no longer stays on paintings for the rest of the session after a painting has killed you.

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
