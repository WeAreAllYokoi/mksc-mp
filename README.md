# Super Circuit Online

Online races in Mario Kart: Super Circuit for up to 8 players, on ADMG-101, with computer racers in the empty seats.
It's a game plugin: ADMG-101 runs the rooms and carries everyone's buttons, and this plugin teaches the game to race
with 8.

## What it shows

This is a prototype for romhackers to learn from: online play for a game that isn't Pokémon. Start with
`src/MkscMp/MkscMpPlugin.cs`, which is short. From there:

- **Write a plugin for a game without an SDK.** The class implements
  [`IGamePlugin`](https://github.com/WeAreAllYokoi/eesdk/blob/main/docs/sdk/reference/platform/IGamePlugin.md). The
  plugin finds the game's functions by name. The memory addresses and layouts it needs are in `src/MkscMp/Game.cs`. The
  places of the game's pictures in the ROM are in `Screens/GameArt.cs` and `Online/TitleLabel.cs`, in the same folder.
- **Play through an online room.** The `Engine` class, in `src/MkscMp/Engine*.cs`, uses
  [`INetplayRoom`](https://github.com/WeAreAllYokoi/eesdk/blob/main/docs/sdk/reference/platform/INetplayRoom.md) to
  start and end rounds, read every seat's buttons and check that all the PCs still agree.
- **Give a game more players than it was made for.** The same class shows where a game built for 4 players had to change
  for 8.
- **Keep the rules apart from the game.** `RaceSpec.cs` and `RaceEnd.cs` can be tested without the game.

It runs on the USA version of Super Circuit.

It also runs on Freemastered 4.0, a ROM hack of that version. Get it from
[Nintenja's page](https://archive.org/details/mario-kart-super-circuit-freemastered), then open Mario Kart: Super
Circuit in the launcher and press **Add a ROM hack…**.

## What it does

The plugin runs Grand Prix cups, VS races and Battle rounds over an ADMG-101 room:

- Up to 8 human players race together, with computer racers in the remaining seats of a Grand Prix or VS race. Every
  PC runs the same race from everyone's buttons carried by the room, and reports a hash of the shared state (the random
  number that decides items and each kart's position) every 60 frames so the room can catch PCs that drift apart.
- The room decides the race. Its mode, its draw (a cup in Grand Prix, a course in VS, an arena in Battle) and the
  `cc` in its settings give every PC the same course and class, whatever each player chose in the game's own menus.
  RANDOM, or no votes at all, leaves it to the round's seed. The class is 150cc unless a private room says 50 or 100.
- ONLINE on the title screen, in the place of MULTIPLAYER, leads to PUBLIC or PRIVATE, then MARIO GP, VS or BATTLE,
  then the game's own racer screen. A player picks a racer once, before looking for a room, and drives it until they
  leave. Two players can drive the same racer. When the room needs other mods than the ones running, the launcher starts
  the game again for it, and the new game asks for the racer again. If the room is gone by then, it says nothing.
- Before a cup, a VS race or a Battle, everyone votes on the same three choices or RANDOM, and the room draws one of the
  votes. The Super NES cups and courses are among them.
- A public room is 150cc with computer racers. In a private one, the player who opens it chooses the class and whether
  computers race, friends join through its lobby, and START begins once one is there.
- A server can keep a season for public cups. A finished cup then gives points by place, and SEASON POINTS shows them
  after the trophies. Leaving a cup early costs a warning, and points if the player still has one; the question whether
  to leave says which. PUBLIC's MARIO GP asks for RACE or LEADERBOARD, which lists the best 100.
- Several people can run a server for the game, each with its own races and season. The public menus and LEADERBOARD name
  the one the player chose in the launcher.
- START asks whether to leave, from the first vote on. A race goes on meanwhile. While a room is still being found or
  filled, B leaves it.
- A race ends 10 seconds (600 round frames) after the first racer finishes; the racers still on the track are marked
  finished so the race wraps up together.
- A race nobody finishes ends after 12 minutes, or when the room ends the round, whichever comes first. A Battle stopped
  that way goes to the player with the most balloons, or the better placed of two with the same number.
- In a cup, the results stay up until the room's next round starts, then every PC goes on to the next race. Nobody sees
  the retry screen, regardless of placement. After a cup's last race come the final standings and the game's trophy
  scene, and the room waits for them before the next vote. After a VS or Battle race the camera
  keeps following the karts until the room's next race.
- If a player leaves or is removed by the room, the computer takes over their kart starting on the same round frame on
  every PC. That player's game goes back to its menu.

Battle has no computer players: only the seats with a player have a kart.

No game code or art is in this repository or in the plugin: its screens are drawn from the pictures and letters in the
player's own game. You need your own copy of the game, prepared in the
ADMG-101 launcher.

## Build

You need the .NET 10 SDK, and access to the package feed that has `ADMG101.ModApi`. The feed belongs to the ADMG-101
organization on GitHub; it takes a personal access token (classic) with the `read:packages` scope.

```powershell
$env:ADMG_PACKAGES_USER = '<your GitHub user name>'
$env:ADMG_PACKAGES_TOKEN = '<the token>'
dotnet build mksc-mp.slnx -c Release
dotnet test mksc-mp.slnx -c Release
```

The plugin is `src\MkscMp\bin\Release\net10.0\package\mksc-mp-<version>.zip`. Install it with the launcher's mod
manager, or copy it into the `mods` folder in the game's user data.

`AdmgModApiVersion` in `Directory.Build.props` is the oldest ModApi that has everything the plugin uses. An ADMG-101
release with a later compatible ModApi loads it too.

## Playing on your own server

Anyone can run a server for these races.
[Run a server with online rooms](https://github.com/ADMG-101/admg-101/blob/master/server/shard/README.md) shows how to
set one up. Then put the mod's `.zip` in the server's `mods/mario-kart-super-circuit/` folder, and every player who joins
gets it.

For the season's points and LEADERBOARD, set `SEASONS=mario-kart-super-circuit/gp` in the server's `shard.env`.
`SEASON_RULES` below it changes the points by place, the penalty and the other rules. Without a season, LEADERBOARD says
that it couldn't get the scores.

## How it's made

| File | What it does |
| --- | --- |
| `src/MkscMp/MkscMpPlugin.cs` | The plugin the game host loads |
| `src/MkscMp/Engine.cs` | Hooks the game's code and drives it from the room; `Engine.RaceSetup.cs`, `Engine.Inputs.cs` and `Engine.RaceEnd.cs` hold a race's start, its running and its end |
| `src/MkscMp/RaceSpec.cs` | Works out the mode, class and course of a round from the room's state |
| `src/MkscMp/Game.cs` | Memory addresses, struct offsets, and flags for Super Circuit (USA) |
| `src/MkscMp/SeatInputs.cs` | Tracks each seat's previous GBA buttons so newly pressed bits fire only on edges |
| `src/MkscMp/Controls.cs` | Translates held and newly pressed GBA button masks into the game's control word |
| `src/MkscMp/RaceEnd.cs` | Enforces the 10-second cutoff after the first racer finishes, and the 12-minute limit, and picks the winner of a Battle stopped by it |
| `src/MkscMp/PostRace.cs` | Skips the retry screen, and decides when every player's finish board is done and when the room's next round has started |
| `src/MkscMp/CupStandings.cs` | Works out each player's place in a cup, as the game's trophy scene does |
| `src/MkscMp/MenuRacer.cs` | Turns the racer screen's numbers into the game's racer numbers |
| `src/MkscMp/Online/OnlineFlow.cs` | The way through the online menus, the room and back, without anything of the game's memory |
| `src/MkscMp/Online/OnlineMenus.cs` | Puts that flow into the game's title screen and menus |
| `src/MkscMp/Online/OnlineLayer.cs` | Shows the online screens over the game's picture |
| `src/MkscMp/Online/ScreenView.cs` | What each online screen shows, worked out on the game's thread and drawn on the window's |
| `src/MkscMp/Online/TitleLabel.cs` | Puts the title screen's ONLINE together from letters of the game's other labels |
| `src/MkscMp/Online/Keys.cs`, `MenuSound.cs` | The buttons the screens read and the game's menu sounds they play |
| `src/MkscMp/Online/Ballot.cs` | What a room votes on, from the vote's seed |
| `src/MkscMp/Online/LeaveBox.cs` | The question whether to leave |
| `src/MkscMp/Screens` | Draws the online screens from the pictures and letters in the player's game |
| `src/MkscMp/StateHash.cs` | FNV-1a 64-bit hash of shared race state for room drift checks |
| `src/MkscMp/mod.json` | Its name and version, as the launcher shows them |
| `tests/MkscMp.Tests` | Checks the plugin, `mod.json`, the ModApi version and the engine's rules |

## License

MIT. See [LICENSE](LICENSE).
