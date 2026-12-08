# Super Circuit Online

Online races in Mario Kart: Super Circuit for up to 8 players, on ADMG-101, with computer racers in the empty seats.
It's a game plugin: ADMG-101 runs the rooms and carries everyone's buttons, and this plugin will teach the game to race
with 8.

It's early: the plugin loads and logs one line, and does nothing else yet.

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

The host only loads a plugin built against its own ModApi version, so `AdmgModApiVersion` in `Directory.Build.props`
follows the ADMG-101 release you play on.

## How it's made

| File | What it does |
| --- | --- |
| `src/MkscMp/MkscMpPlugin.cs` | The plugin the game host loads |
| `src/MkscMp/mod.json` | Its name and version, as the launcher shows them |
| `tests/MkscMp.Tests` | Checks the plugin class, mod.json and the ModApi version agree |
