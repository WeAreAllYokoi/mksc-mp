using ADMG101.ModApi.Guest;
using ADMG101.ModApi.Netplay;
using ADMG101.ModApi.Plugins;
using ADMG101.ModApi.Symbols;
using ADMG101.ModApi.UI;
using MkscMp.Online;
using MkscMp.Screens;

namespace MkscMp;

/// <summary>
/// Hooks Super Circuit's race loop to drive up to 8 human seats over the netplay room, and shows the room's screens over it.
/// </summary>
internal sealed partial class Engine
{
    /// <summary>How long a cup's final standings stay up before the trophy, in frames.</summary>
    private const int LastResultsFrames = 180;

    private readonly IPluginContext _context;
    private readonly INetplayRoom _room;
    private readonly SeatInputs _seatInputs = new();
    private readonly RaceEnd _raceEnd = new();
    private readonly ushort[] _controls = new ushort[SeatInputs.Seats];
    private readonly byte[] _inputs = new byte[SeatInputs.Seats * SeatInputs.InputBytes];
    private readonly bool[] _takenOver = new bool[SeatInputs.Seats];
    /// <summary>The room seat driving each human kart this race, or -1.</summary>
    private readonly int[] _seatOfKart = new int[SeatInputs.Seats];
    private readonly OnlineFlow _flow;
    private readonly OnlineMenus _menus;
    private readonly OnlineLayer _layer;

    /// <summary>The user id of each human kart in the current cup (kart index = driver slot 0..n-1).</summary>
    private string[] _cupUsers = [];
    private int _seats;
    private int _round = -1;
    /// <summary>The race this PC plays or played last in the room, or null.</summary>
    private RaceSpec? _spec;
    /// <summary>The race scene has the round's race and hasn't loaded it yet.</summary>
    private bool _raceReady;
    /// <summary>The race scene is showing a VS or Battle race from a room, whose after-race screens are the room's.</summary>
    private bool _roomEndsRace;
    /// <summary>This PC's race for the round is set up and running.</summary>
    private bool _begun;
    private bool _ended;
    private bool _released;
    /// <summary>The room went away during a race, which is on its way back to the menu.</summary>
    private bool _roomLost;
    /// <summary>The game was told that every player's console is on the link cable.</summary>
    private bool _linkAnswered;
    private long _lastFrame = -1;
    /// <summary>Set while a race without computer racers loads: the hooks then keep the grid and its places to the players.</summary>
    private bool _withoutComputers;
    private uint? _lastScene;
    private int _lastResultsFrames;
    private int _hurryFrames;

    public Engine(IPluginContext context, INetplayRoom room)
    {
        _context = context;
        _room = room;
        _flow = new OnlineFlow(room);
        _menus = new OnlineMenus(context, room, _flow);
        ReadOnlyMemory<byte> rom = context.StoredRom
            ?? throw new InvalidOperationException("The online screens are drawn from the game's ROM, and the host gave none.");
        var art = new ArtLibrary(new GameArt(rom), context.Mod.Manifest.Id);
        art.Register(context.Mod);
        _layer = new OnlineLayer(art);
        Array.Fill(_seatOfKart, -1);
    }

    /// <summary>This PC has a seat in the room's round now running.</summary>
    private bool InRound =>
        _room.State.Phase == NetplayPhase.Round
        && _room.State.MySeat >= 0
        && _room.State.MySeat < _room.State.Roster.Count;

    public void Install()
    {
        IGameFunctions functions = _context.CreateFunctions(_context.Mod, null);
        functions.Require(
            "sio2_vblank",
            "sio2_update",
            "sio2_stop",
            "updateKeys",
            "main_frameProc",
            "oam_renderCellData",
            "title_main",
            "spm_main",
            "race_main",
            "loadtrack_8031F9C",
            "sub_8031ED8",
            "sub_8001B4C",
            "sub_8023AE8",
            "sub_8024E88",
            "sub_8033BAC",
            "sub_8033BBC",
            "sub_8033BDC",
            "sub_8048C74",
            "sub_804AE58",
            "sub_804F750",
            "sub_8048D44",
            "sub_802DC88",
            "sub_803C4C0",
            "sub_8040E8C",
            "sub_804A878",
            "sub_801E7C8",
            "sub_80278E0",
            "sub_8002C24",
            "sub_804AEE8");
        functions.Require([.. OnlineMenus.Required]);

        _room.Changed += OnRoomChanged;
        _context.Mod.Provide<IUiLayer>(_layer);
        _menus.Install(functions, Guard);
        InstallLink(functions);
        InstallMenuScenes(functions);
        InstallRaceSetup(functions);
        InstallInputs(functions);
        InstallRaceEnd(functions);
        _context.Mod.FrameFinished += OnSceneFrameFinished;
    }

    /// <summary>Keeps the link cable's code out of a room's race: the game takes any race with several players for a cable race.</summary>
    private void InstallLink(IGameFunctions functions)
    {
        // The cable driver also hands this PC's keys to the menus, so it is only replaced once the race is set up
        functions.Wrap("sio2_vblank", (_, next) => Guard("sio2_vblank", () =>
        {
            if (!_begun && !_roomLost)
            {
                next();
            }
        }));

        functions.Wrap("sio2_update", (context, next) => Guard("sio2_update", () =>
        {
            if (!_begun && !_roomLost)
            {
                next();
                return;
            }
            // Keep main_frameProc from stalling while waiting on a link cable.
            for (uint i = 0; i < 4; i++)
            {
                context.Write16(Game.Sio2KeyBuffer + i * 2, 0x03FF);
            }
            context.Registers.R0 = 0;
        }));

        functions.Wrap("sub_802DC88", (context, next) => Guard("sub_802DC88", () =>
        {
            if (_begun || _roomLost)
            {
                byte humans = context.Read8(Game.RaceState + Game.HumanCount);
                if (humans > 1)
                {
                    // race_main jumps to its link error screen every frame unless SIO2 reports connected humans.
                    context.Write8(Game.Sio2State + Game.Sio2Players, humans);
                    context.Write8(Game.Sio2State + Game.Sio2Connected, 1);
                    _linkAnswered = true;
                    context.Registers.R0 = 1;
                    return;
                }
            }
            next();
        }));
    }

    /// <summary>Holds the game between a room's rounds, and sends it to the online menus.</summary>
    private void InstallMenuScenes(IGameFunctions functions)
    {
        // Between two races of a room the game would go back to its menus: wait there for the room instead
        functions.Wrap("title_main", (context, next) => Guard("title_main", () =>
        {
            if (WaitForRoom(functions, context))
            {
                return;
            }
            if (_flow.Step != OnlineStep.Off)
            {
                OnlineMenus.OpenMenuScene(context);
                return;
            }
            next();
        }));

        functions.Wrap("spm_main", (context, next) => Guard("spm_main", () =>
        {
            if (WaitForRoom(functions, context))
            {
                return;
            }
            if (_flow.Step != OnlineStep.Off)
            {
                context.Write16(Game.MenuStartStep, 0);
            }
            next();
        }));
    }

    /// <summary>
    /// Holds a game that raced in the room at the start of a menu scene until the room's next round, then goes straight to
    /// the race and gives true. A game that left the room gets its menu.
    /// </summary>
    private bool WaitForRoom(IGameFunctions functions, GuestContext context)
    {
        if (_round >= 0 && _flow.Step == OnlineStep.Room)
        {
            _context.Mod.Log.Info($"mksc-mp: waiting for the room after round {_round}");
            while (_flow.Step == OnlineStep.Room && !(InRound && _room.State.Round != _round))
            {
                functions.CallUnvalidated(context, "main_frameProc");
            }
            if (_flow.Step == OnlineStep.Room)
            {
                OnlineMenus.ChangeScene(context, Game.RaceScene);
                return true;
            }
        }
        if (_linkAnswered)
        {
            // The menus open for link play while the cable still counts the race's players, and show the link error screen
            // when the race's player count isn't the cable's: the cable is stopped, as that screen does, and one player
            // is left.
            _linkAnswered = false;
            _roomLost = false;
            context.Write8(Game.Sio2State + Game.Sio2Connected, 0);
            functions.CallUnvalidated(context, "sio2_stop");
            context.Write8(Game.RaceState + Game.HumanCount, 1);
        }
        return false;
    }

    private void OnRoomChanged(NetplayState state)
    {
        // The room's next round can start while this game still shows the last race's results, which keep checking the
        // link: only leaving the room, also for a friend's, ends the race here
        bool none = state.Phase == NetplayPhase.None;
        if (none || PostRace.IsOtherRoom(state, _round))
        {
            bool racing = _round >= 0 && _lastScene == Game.RaceScene;
            ResetRound();
            _roomLost = racing;
            // 0 is before any room's first round: the game waits for the new room's next one
            _round = none ? -1 : 0;
            _cupUsers = [];
        }
        _flow.RoomChanged(state, Environment.TickCount64);
        string choices = string.Join(",", state.Roster.Select(s => s.Choice?.ToString() ?? "-"));
        _context.Mod.Log.Info(
            $"mksc-mp: room {state.Phase} round {state.Round} set {state.SetRound}/{state.SetLength} drawn " +
            $"{state.Drawn?.ToString() ?? "-"} waiting {state.Waiting} seats {state.Roster.Count} my seat {state.MySeat} " +
            $"choices {choices}");
    }

    private void OnSceneFrameFinished()
    {
        uint scene;
        try
        {
            scene = _context.Machine.Memory.Read32(Game.SceneState);
        }
        catch (InvalidOperationException)
        {
            return;
        }

        if (scene != _lastScene)
        {
            if (_lastScene == Game.RaceScene)
            {
                ResetRound();
                _roomEndsRace = false;
            }
            _lastScene = scene;
        }
    }

    private void ResetRound()
    {
        _begun = false;
        _ended = false;
        _released = false;
        _raceReady = false;
        _roomLost = false;
        _lastResultsFrames = 0;
        _lastFrame = -1;
        _seatInputs.Reset();
        _raceEnd.Reset();
        Array.Clear(_controls);
        Array.Clear(_takenOver);
        Array.Fill(_seatOfKart, -1);
    }

    /// <summary>Gives the window this frame's screens: the flow's, and during a race the finish countdown and the question.</summary>
    private void ShowScreens(GuestContext context, uint scene)
    {
        Backdrop behind = scene switch
        {
            Game.RaceScene when _begun && _spec is { Mode: Game.GrandPrixRace }
                && context.Read32(Game.GrandPrixPostRaceState) == Game.PostRaceWaitForNext => Backdrop.Standings,
            Game.RaceScene => Backdrop.Race,
            Game.MenuScene or Game.TitleScene => Backdrop.Menus,
            _ => Backdrop.Scene,
        };
        List<ScreenView> views = [.. _flow.Views(behind, Environment.TickCount64, _menus.Hidden)];
        int seat = _room.State.MySeat;
        if (_begun && InRound && _flow.Step == OnlineStep.Room && seat < _seats)
        {
            int kart = FindKartOfSeat(_seatOfKart, _cupUsers.Length, seat);
            if (!_ended && kart >= 0 && !HasFinished(context, kart) && _raceEnd.SecondsLeft(_room.RoundFrame) is { } seconds)
            {
                views.Add(new FinishView(seconds));
            }
            if (_room.RoundFrame >= 0 && _seatInputs.LeaveOf(seat) is { IsOpen: true } box)
            {
                views.Add(_flow.LeaveQuestion(box));
            }
        }
        _layer.Show(views);
    }

    private void Guard(string name, Action body)
    {
        try
        {
            body();
        }
        catch (Exception exception)
        {
            _context.Mod.Log.Warn($"mksc-mp: {name} failed: {exception}");
            throw;
        }
    }
}
