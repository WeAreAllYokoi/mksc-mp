# Super Circuit Online

Online races in Mario Kart: Super Circuit for up to 8 players, on ADMG-101, with computer racers in the empty seats.
It's a game plugin: ADMG-101 runs the rooms and carries everyone's buttons, and this plugin teaches the game to race
with 8.

## What it does

The plugin runs Grand Prix cups, VS races and Battle rounds over an ADMG-101 room:

- Up to 8 human players race together, with computer racers in the remaining seats of a Grand Prix or VS race. Every
  PC runs the same race from everyone's buttons carried by the room, and reports a hash of the shared state (the random
  number that decides items and each kart's position) every 60 frames so the room can catch PCs that drift apart.
- The room decides the race. Its mode, its draw (a cup in Grand Prix, a course in VS, an arena in Battle) and the
  `cc` in its settings give every PC the same course and class, whatever each player chose in the game's own menus.
  Without a draw, the round's seed picks. The class is 150cc unless a private room says 50 or 100.
- Each player drives the racer they confirmed in the game's single-player menu, sent to the room as their choice. Two
  players can drive the same racer.
- A race ends 10 seconds (600 round frames) after the first racer finishes; the racers still on the track are marked
  finished so the race wraps up together.
- A race nobody finishes ends after 12 minutes, or when the room ends the round, whichever comes first. A Battle stopped
  that way goes to the player with the most balloons, or the better placed of two with the same number.
- In a cup, the results stay up until the room's next round starts, then every PC goes on to the next race. Nobody sees
  the retry screen, regardless of placement. After a cup's last race come the final standings and the game's trophy
  scene; a game still showing them when the next cup starts leaves them by itself. After a VS or Battle race the camera
  keeps following the karts until the room's next race.
- If a player leaves or is removed by the room, the computer takes over their kart starting on the same round frame on
  every PC. That player's game goes back to its menu.

The online menus, the vote and the waiting screen aren't implemented yet, so the seed picks every course. Battle has no
computer players: only the seats with a player have a kart.

No game code or art is in this repository or in the plugin. You need your own copy of the game, prepared in the
ADMG-101 launcher.

## Build

You need the .NET 10 SDK, and access to the package feed that has `ADMG101.ModApi`. The feed belongs to the ADMG-101
organization on GitHub and is private until release; it takes a personal access token (classic) with the
`read:packages` scope, from an account that can see it.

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

## Trying it without the online menus

Until the online menus exist, set the environment variable `MKSC_DEV_ROOM=public` for the game. The first time you
confirm a racer in the single-player menu, the plugin asks for a public room. `MKSC_DEV_MODE` names its mode: `gp` (the
default), `vs` or `battle`. The cup screen then waits until this PC is seated in a running round and leaves by itself;
the cup it shows doesn't matter, because the room's race replaces it.

The room requires a server configured with Super Circuit's public mods, because rooms only accept the mods the server
names.

## How it's made

| File | What it does |
| --- | --- |
| `src/MkscMp/MkscMpPlugin.cs` | The plugin the game host loads |
| `src/MkscMp/Engine.cs` | Hooks the game's race, menu, and results code and drives it from the room |
| `src/MkscMp/RaceSpec.cs` | Works out the mode, class and course of a round from the room's state |
| `src/MkscMp/Game.cs` | Memory addresses, struct offsets, and flags for Super Circuit (USA) |
| `src/MkscMp/SeatInputs.cs` | Tracks each seat's previous GBA buttons so newly pressed bits fire only on edges |
| `src/MkscMp/Controls.cs` | Translates held and newly pressed GBA button masks into the game's control word |
| `src/MkscMp/RaceEnd.cs` | Enforces the 10-second cutoff after the first racer finishes, and the 12-minute limit, and picks the winner of a Battle stopped by it |
| `src/MkscMp/PostRace.cs` | Skips the retry screen, and decides when every player's finish board is done and when the room's next round has started |
| `src/MkscMp/MenuPick.cs` | Detects the racer confirmed when the menu moves from racer to cup selection |
| `src/MkscMp/StateHash.cs` | FNV-1a 64-bit hash of shared race state for room drift checks |
| `src/MkscMp/mod.json` | Its name and version, as the launcher shows them |
| `tests/MkscMp.Tests` | Checks the plugin, `mod.json`, the ModApi version and the engine's rules |
