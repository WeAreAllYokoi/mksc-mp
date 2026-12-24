namespace MkscMp;

/// <summary>
/// Memory addresses, struct offsets, and flags for Mario Kart: Super Circuit (USA).
/// </summary>
internal static class Game
{
    /// <summary>Base address of the race state struct in IWRAM.</summary>
    public const uint RaceState = 0x03002E44;

    /// <summary>Byte offset in RaceState for the number of human drivers.</summary>
    public const uint HumanCount = 0x7D7;

    /// <summary>U16 offset in RaceState for the active game mode flags.</summary>
    public const uint ModeFlags = 0x7DA;

    /// <summary>Offset in RaceState for the lists of free and used script objects.</summary>
    public const uint ScriptObjects = 0x71C;

    /// <summary>How many script objects the game gives a race.</summary>
    public const uint GameScriptObjectCount = 16;

    /// <summary>How many script objects a room's race gets instead.</summary>
    public const uint ScriptObjectCount = 48;

    /// <summary>Offset in RaceState for the 8 u32 driver pointers.</summary>
    public const uint Drivers = 0x7F4;

    /// <summary>Offset in RaceState for the u32 pointer to the driver this PC's camera follows.</summary>
    public const uint LocalDriver = 0x814;

    /// <summary>World position (x, y, z) at the start of each driver; the hashed part of the driver.</summary>
    public const uint DriverPositionBytes = 0x0C;

    /// <summary>U32 offset in a driver struct for its status flags.</summary>
    public const uint DriverFlags = 0x48;

    /// <summary>DriverFlags bit indicating a human-controlled driver.</summary>
    public const uint DriverHuman = 0x8000;

    /// <summary>DriverFlags bit for a computer-driven kart.</summary>
    public const uint DriverComputer = 0x2000;

    /// <summary>DriverFlags bit indicating the driver has finished the race.</summary>
    public const uint DriverFinished = 0x20;

    /// <summary>Byte offset in a driver struct for its slot index (0..7).</summary>
    public const uint DriverSlot = 0xEC;

    /// <summary>Byte offset in a driver struct for its points in the cup.</summary>
    public const uint DriverCupPoints = 0xC4;

    /// <summary>U16 offset in a driver struct for twice its place, from 0 for the leader.</summary>
    public const uint DriverRank = 0xBA;

    /// <summary>Byte offset in a driver struct for the balloons it has left in a Battle.</summary>
    public const uint DriverBalloons = 0x17D;

    /// <summary>ModeFlags of a Grand Prix race, as the single-player menu writes them.</summary>
    public const ushort GrandPrixRace = 0x0180;

    /// <summary>ModeFlags of a VS race.</summary>
    public const ushort VsRace = 0x0400;

    /// <summary>ModeFlags of a Battle.</summary>
    public const ushort BattleRace = 0x0800;

    /// <summary>Byte offset in RaceState for the class: 0 to 2 for 50cc to 150cc.</summary>
    public const uint EngineClass = 0x7DC;

    /// <summary>Byte offset in RaceState for the course's id.</summary>
    public const uint Course = 0x7DD;

    /// <summary>Address of the u32 course index (cup x 4 + race, or the arena).</summary>
    public const uint CourseIndex = 0x03000008;

    /// <summary>Byte offset in RaceState for what the race scene does when it ends.</summary>
    public const uint RaceExit = 0x7E8;

    /// <summary>RaceExit value that opens the menu.</summary>
    public const byte ExitToMenu = 2;

    /// <summary>RaceExit value that starts the next race.</summary>
    public const byte ExitToNextRace = 8;

    /// <summary>Address of the u32 that is 1 once the race scene should end.</summary>
    public const uint RaceSceneOver = 0x03005C50;

    /// <summary>Address of the u32 count of frames a finished race stays up before its results.</summary>
    public const uint RaceEndTimer = 0x03002350;

    /// <summary>Address of the u32[8] frames since each human driver finished.</summary>
    public const uint FinishTimers = 0x03005C60;

    /// <summary>Address of the scene state: the running scene's function, then at +8 a byte each scene change steps.</summary>
    public const uint SceneState = 0x03002E20;

    /// <summary>Byte offset in SceneState of the counter each scene change steps (0 to 7).</summary>
    public const uint SceneChanges = 0x8;

    /// <summary>The race scene (race_main).</summary>
    public const uint RaceScene = 0x0805167D;

    /// <summary>Base address of the link cable's state.</summary>
    public const uint Sio2State = 0x03002C80;

    /// <summary>Byte offset in Sio2State for how many consoles are on the cable.</summary>
    public const uint Sio2Players = 0x1;

    /// <summary>Byte offset in Sio2State that is 1 while the cable is connected.</summary>
    public const uint Sio2Connected = 0x16;

    /// <summary>Address of the u16[4] held key buffer.</summary>
    public const uint KeyHeld = 0x03004F30;

    /// <summary>Address of the u16[4] newly pressed key buffer.</summary>
    public const uint KeyPressed = 0x03004EA0;

    /// <summary>Address of the u16[4] SIO2 link key buffer.</summary>
    public const uint Sio2KeyBuffer = 0x03004F58;

    /// <summary>Address of the game's general u32 random number, which effects draw from.</summary>
    public const uint Random = 0x030001B8;

    /// <summary>Address of the u32 random number that decides items.</summary>
    public const uint ItemRandom = 0x03002344;

    /// <summary>Address of the u32 state of the Grand Prix post-race flow (sub_801E7C8).</summary>
    public const uint GrandPrixPostRaceState = 0x03000048 + 0x4;

    /// <summary>Post-race state that shows the finish order while players are still racing.</summary>
    public const uint PostRaceFinishOrder = 0;

    /// <summary>Post-race state that decides between the results and the retry screen.</summary>
    public const uint PostRaceDecide = 1;

    /// <summary>Post-race state that shows the results and adds the points.</summary>
    public const uint PostRaceResults = 2;

    /// <summary>Post-race state that opens the TRY AGAIN / QUIT screen.</summary>
    public const uint PostRaceRetry = 0x1B;

    /// <summary>Post-race state that waits for A or START before the next race.</summary>
    public const uint PostRaceWaitForNext = 0x19;

    /// <summary>Address of the u32[8] pointers to the drivers in the order of the cup's final standings (sub_80278E0).</summary>
    public const uint TrophyOrder = 0x0203EB90;

    /// <summary>GBA key bit for A.</summary>
    public const uint KeyA = 0x1;

    /// <summary>GBA key bit for START.</summary>
    public const uint KeyStart = 0x8;

    /// <summary>Scene of the single-player menu (spm_main).</summary>
    public const uint MenuScene = 0x080021CD;

    /// <summary>Address of the u32 pointer to the single-player menu's state.</summary>
    public const uint MenuStatePointer = 0x0203EBE8;

    /// <summary>Address of the u16 step the single-player menu starts at; 0 is its first page.</summary>
    public const uint MenuStartStep = 0x0203EBE4;

    /// <summary>The menu's label for the number of players (1-P, 2-P and so on), or <see cref="MenuNoTab"/>.</summary>
    public const uint MenuPlayersTab = 0x4;

    /// <summary>What <see cref="MenuPlayersTab"/> holds for no label.</summary>
    public const uint MenuNoTab = 0xFFFFFFFF;

    /// <summary>U32 offset in the menu state for the last player's number: 0 for one player, -1 before that is picked.</summary>
    public const uint MenuLastPlayer = 0x8;

    /// <summary>U32 offset in the menu state for the mode picked; 0 is Grand Prix.</summary>
    public const uint MenuMode = 0x10;

    /// <summary>U32 offset in the menu state for the class picked: 0 to 2 for 50cc to 150cc.</summary>
    public const uint MenuClass = 0x14;

    /// <summary>U32 offset in the menu state for the confirmed racer's menu number.</summary>
    public const uint MenuRacerIndex = 0x18;

    /// <summary>U32 offset in the menu state for the racer screen's cursor, a place in <see cref="MenuRacers"/>.</summary>
    public const uint MenuRacerCursor = 0x4EC;

    /// <summary>The racer screen's places, <see cref="MenuRacerSize"/> bytes each.</summary>
    public const uint MenuRacers = 0x080D9130;

    public const uint MenuRacerPlaces = 9;

    public const uint MenuRacerSize = 20;

    /// <summary>U32 offset in a place of the racer screen for its menu number; 8 is RANDOM.</summary>
    public const uint MenuRacerNumber = 0x10;

    /// <summary>The title screen's scene (title_main).</summary>
    public const uint TitleScene = 0x08000E6D;

    /// <summary>The ghost screen's scene (ghost_main).</summary>
    public const uint GhostScene = 0x0801CED1;

    /// <summary>Address of the u32 pointer to the title screen's state.</summary>
    public const uint TitleStatePointer = 0x03000000;

    /// <summary>Offset in the title's state for its three options, <see cref="TitleOptionSize"/> bytes each, the id first.</summary>
    public const uint TitleOptions = 0x74;

    public const uint TitleOptionSize = 8;

    public const uint TitleOptionCount = 3;

    /// <summary>The title option that opens the link-play scene without its submenu; the plugin makes it ONLINE.</summary>
    public const byte TitleOptionLink = 4;

    /// <summary>The memory-mapped register of the buttons, 0 for a held one.</summary>
    public const uint KeyInput = 0x04000130;

    /// <summary>GBA key bit for B.</summary>
    public const uint KeyB = 0x2;

    /// <summary>Byte offset in RaceState for how many karts race.</summary>
    public const uint KartCount = 0x7F1;
}
