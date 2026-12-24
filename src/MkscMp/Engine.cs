using System.Buffers.Binary;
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
internal sealed class Engine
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
    /// <summary>The game is adding the computer racers to a race that gets none.</summary>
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
            "sub_8002C24",
            "sub_804AEE8");
        functions.Require([.. OnlineMenus.Required]);

        _room.Changed += OnRoomChanged;
        _context.Mod.Provide<IUiLayer>(_layer);
        _menus.Install(functions, Guard);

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

        // Every way into a race goes through this scene, so the room's race replaces whatever a menu or the game's own
        // next-race setup left in the race state
        functions.Wrap("race_main", (context, next) => Guard("race_main", () =>
        {
            if (InRound && _round != _room.State.Round)
            {
                PrepareRace(functions, context);
            }
            next();
        }));

        // The race keeps 16 script objects for effects and for the one each player's kart owns all race. With 8 karts they
        // run out, and the game then reuses the oldest, a kart's own, while the kart still points at it: the next thing done
        // to that kart happens to whichever kart has the object now. Effects differ between PCs, so that is a different
        // kart on each. The trophy scene asks for its own, smaller number, which is enough there.
        functions.Wrap("sub_804F750", (context, next) => Guard("sub_804F750", () =>
        {
            if (context.Registers.R0 == Game.RaceState + Game.ScriptObjects
                && context.Registers.R2 == Game.GameScriptObjectCount
                && _room.State.Phase != NetplayPhase.None)
            {
                context.Registers.R2 = Game.ScriptObjectCount;
            }
            next();
        }));

        // VS spreads two to four karts over the start line and gives any others no place at all, so a room's race starts
        // from the course's own grid of eight, as Grand Prix does
        functions.Wrap("loadtrack_8031F9C", (context, next) => Guard("loadtrack_8031F9C", () =>
        {
            uint track = context.Registers.R0;
            next();
            if (_roomEndsRace && _spec is { Mode: Game.VsRace })
            {
                functions.CallUnvalidated(context, "sub_8031ED8", track);
            }
        }));

        // VS and Battle put a player label over every other kart, but the game has only three: from the fourth on it draws
        // a null sprite, which fills the sprite list with noise and hides the karts
        functions.Wrap("oam_renderCellData", (context, next) => Guard("oam_renderCellData", () =>
        {
            if (context.Registers.R0 != 0)
            {
                next();
            }
        }));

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

        functions.Wrap("sub_8048D44", (context, next) => Guard("sub_8048D44", () =>
        {
            if (_raceReady && InRound && _round == _room.State.Round)
            {
                _raceReady = false;
                uint seed = _room.State.Seed;
                context.Write32(Game.Random, seed);
                _withoutComputers = _spec is { Computers: false };
                next();
                _withoutComputers = false;
                // The race setup has just put the items' own random number back to 0
                context.Write32(Game.ItemRandom, seed);

                HandOverAbsentCupKarts(context);

                int myKart = FindKartOfSeat(_seatOfKart, _cupUsers.Length, _room.State.MySeat);
                if (myKart >= 0)
                {
                    uint localDriver = context.Read32(Game.RaceState + Game.Drivers + (uint)myKart * 4);
                    if (localDriver != 0)
                    {
                        context.Write32(Game.RaceState + Game.LocalDriver, localDriver);
                    }
                }

                _room.BeginRound();
                _begun = true;
                _context.Mod.Log.Info($"mksc-mp: race set up, round {_round}, seed {seed:X8}");
                return;
            }
            next();
        }));

        // Grand Prix fills its grid up to a number of karts that it sets to 8 just before it calls this
        functions.Wrap("sub_8002C24", (context, next) => Guard("sub_8002C24", () =>
        {
            if (_withoutComputers)
            {
                context.Write8(Game.RaceState + Game.KartCount, (byte)_cupUsers.Length);
            }
            next();
        }));

        // Grand Prix also hands out the starting places from the last of eight up, and a kart only gains a place by passing the
        // one in it. Two karts alone would be seventh and eighth all race, and the eighth would get no race display.
        functions.Wrap("sub_804AEE8", (context, next) => Guard("sub_804AEE8", () =>
        {
            if (_withoutComputers && _spec is { Mode: Game.GrandPrixRace })
            {
                uint place = context.Registers.R1 - (uint)(SeatInputs.Seats - _cupUsers.Length);
                context.Registers.R1 = place;
                context.Write16(context.Registers.R2 + Game.DriverRank, (ushort)(place * 2));
            }
            next();
        }));

        functions.HookReturn("updateKeys", OnUpdateKeys);

        functions.Wrap("sub_803C4C0", (context, next) => Guard("sub_803C4C0", () =>
        {
            if (TryGetSeatControl(context, context.Registers.R0, out ushort control))
            {
                context.Registers.R2 = control;
            }
            next();
        }));

        functions.Wrap("sub_8040E8C", (context, next) => Guard("sub_8040E8C", () =>
        {
            if (TryGetSeatControl(context, context.Registers.R0, out ushort control))
            {
                context.Registers.R1 = control;
            }
            next();
        }));

        functions.Wrap("sub_804A878", (context, next) => Guard("sub_804A878", () =>
        {
            if (_begun)
            {
                bool anyFinished = AnyRacerFinished(context);
                // A room can end the round first (its limit is a server setting); the race then has to end too, or the game
                // would stay in it while the others start the next one
                bool roundOver = !_ended && _lastFrame >= 0 && _room.RoundFrame < 0
                    && _room.State.Phase != NetplayPhase.None;
                if (roundOver || _raceEnd.ShouldFinishRest(_room.RoundFrame, anyFinished))
                {
                    // 10 seconds after the winner finishes, counted in round frames so every PC ends on the same frame.
                    if (_spec is { Mode: Game.BattleRace })
                    {
                        EndBattle(context);
                    }
                    else
                    {
                        FinishRest(context, _roomEndsRace);
                    }
                }
            }
            if (_ended && _roomEndsRace)
            {
                // VS goes on until all but its last racer finish, computers included, then holds the picture a while;
                // the room's next race waits for neither
                FinishRest(context, true);
                if (PostRace.NextRoundStarted(_room.State.Phase, _room.State.Round, _round))
                {
                    context.Write32(Game.RaceEndTimer, 0);
                }
            }
            next();

            if (_begun && !_ended && AllHumansFinished(context))
            {
                _ended = true;
                // A cup's last round goes on until the standings are up, for the room's rest to begin with them
                if (_roomEndsRace || _spec is not { LastOfSet: true })
                {
                    _room.EndRound();
                }
                _context.Mod.Log.Info($"mksc-mp: race over, round {_round}");
            }
        }));

        functions.Wrap("sub_801E7C8", (context, next) => Guard("sub_801E7C8", () =>
        {
            if (!_begun)
            {
                next();
                return;
            }
            uint before = context.Read32(Game.GrandPrixPostRaceState);
            if (before == Game.PostRaceWaitForNext)
            {
                // Every PC leaves the results when the room's next round starts, so the next race starts inside it. A cup's
                // last results lead to the trophy, which doesn't wait for the room.
                ushort keys = context.Read16(Game.KeyPressed);
                if (PostRace.NextRoundStarted(_room.State.Phase, _room.State.Round, _round))
                {
                    context.Write16(Game.KeyPressed, (ushort)(keys | Game.KeyA));
                    if (!_released)
                    {
                        _released = true;
                        _context.Mod.Log.Info(
                            $"mksc-mp: next round {_room.State.Round} started, leaving round {_round}'s results");
                    }
                }
                else if (_spec is { LastOfSet: true })
                {
                    if (++_lastResultsFrames >= LastResultsFrames)
                    {
                        context.Write16(Game.KeyPressed, (ushort)(keys | Game.KeyA));
                    }
                }
                else
                {
                    context.Write16(Game.KeyPressed, (ushort)(keys & ~(Game.KeyA | Game.KeyStart)));
                }
            }
            if (before == Game.PostRaceFinishOrder)
            {
                ShowFinishOrder(context, next);
            }
            else
            {
                next();
            }
            uint after = context.Read32(Game.GrandPrixPostRaceState);
            uint kept = PostRace.AfterStep(before, after);
            if (kept == Game.PostRaceResults && before != kept && _spec is { LastOfSet: true })
            {
                _room.EndRound(PostRace.CupRestSeconds);
            }
            if (kept != after)
            {
                context.Write32(Game.GrandPrixPostRaceState, kept);
                _context.Mod.Log.Info($"mksc-mp: no retry screen, results for round {_round}");
            }
        }));

        // The game's VS and Battle after-race screens hold four players and end in its own menu, so a room's race shows
        // neither: the camera keeps following the karts until the room's next race.
        functions.Wrap("sub_8023AE8", (context, next) => Guard("sub_8023AE8", () => AfterRoomRace(context, next)));
        functions.Wrap("sub_8024E88", (context, next) => Guard("sub_8024E88", () => AfterRoomRace(context, next)));

        _context.Mod.FrameFinished += OnSceneFrameFinished;
    }

    /// <summary>Puts the room's race into the race state, or takes over the one the game set up for a cup's next race.</summary>
    private void PrepareRace(IGameFunctions functions, GuestContext context)
    {
        ResetRound();
        NetplayState room = _room.State;
        _round = room.Round;
        _spec = RaceSpec.From(room);
        _seats = Math.Clamp(room.Roster.Count, 1, SeatInputs.Seats);
        _roomEndsRace = _spec.Mode != Game.GrandPrixRace;
        if (_spec.ContinuesCup && _cupUsers.Length > 0)
        {
            // The game added every racer again itself, with the cup's points
            MapKartsToRoster(_cupUsers, room.Roster, _seatOfKart);
        }
        else
        {
            SetUpRace(functions, context, room, _spec);
        }
        _raceReady = true;
        _context.Mod.Log.Info(
            $"mksc-mp: round {_round} is race {room.SetRound} of {room.SetLength}: mode {_spec.Mode:X} class "
            + $"{context.Read8(Game.RaceState + Game.EngineClass)} course id "
            + $"{context.Read8(Game.RaceState + Game.Course)}, {_seats} players");
    }

    /// <summary>Does what the single-player menu does when it starts a race (spm_main's last steps), from the room.</summary>
    private void SetUpRace(IGameFunctions functions, GuestContext context, NetplayState room, RaceSpec spec)
    {
        functions.CallUnvalidated(context, "sub_8048C74", Game.RaceState);
        // That leaves the last race's karts in the list. With fewer karts now, the rest would still be there, finished, on the
        // PCs that raced it and on no other.
        for (uint kart = 0; kart < SeatInputs.Seats; kart++)
        {
            context.Write32(Game.RaceState + Game.Drivers + kart * 4, 0);
        }
        if (spec.Mode == Game.VsRace)
        {
            // The race reads each PC's own VS options, so every PC gets the game's defaults
            functions.CallUnvalidated(context, "sub_8001B4C");
        }
        string courseTable = spec.Mode == Game.BattleRace ? "sub_8033BDC"
            : spec.ExtraCourses ? "sub_8033BBC" : "sub_8033BAC";
        uint course = functions.CallUnvalidated(context, courseTable, (uint)spec.CourseIndex).Raw;
        context.Write16(Game.RaceState + Game.ModeFlags, spec.Mode);
        context.Write8(Game.RaceState + Game.EngineClass, spec.EngineClass);
        context.Write8(Game.RaceState + Game.Course, (byte)course);
        context.Write32(Game.CourseIndex, (uint)spec.CourseIndex);

        var racers = new uint[_seats];
        for (int seat = 0; seat < _seats; seat++)
        {
            racers[seat] = CharacterOf(seat);
            functions.CallUnvalidated(context, "sub_804AE58", Game.RaceState, racers[seat], 1);
            _seatOfKart[seat] = seat;
        }
        if (spec.Mode == Game.VsRace)
        {
            // Grand Prix adds its own computer racers; VS has none
            int computers = spec.Computers ? SeatInputs.Seats - _seats : 0;
            foreach (uint racer in RaceSpec.ComputerRacers(racers, computers, room.Seed))
            {
                functions.CallUnvalidated(context, "sub_804AE58", Game.RaceState, racer, 0);
            }
        }
        context.Write8(Game.RaceState + Game.HumanCount, (byte)_seats);
        _cupUsers = [.. room.Roster.OrderBy(s => s.Seat).Take(_seats).Select(s => s.UserId)];
        _context.Mod.Log.Info($"mksc-mp: racers {string.Join(",", racers)}");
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

    /// <summary>Ends the race scene when the room's next round starts, or goes to the menu when the room is gone.</summary>
    private void AfterRoomRace(GuestContext context, Action next)
    {
        if (!_roomEndsRace)
        {
            next();
            return;
        }
        bool left = _room.State.Phase == NetplayPhase.None;
        if (_released || (!left && !PostRace.NextRoundStarted(_room.State.Phase, _room.State.Round, _round)))
        {
            return;
        }
        _released = true;
        context.Write8(Game.RaceState + Game.RaceExit, left ? Game.ExitToMenu : Game.ExitToNextRace);
        context.Write32(Game.RaceSceneOver, 1);
        _context.Mod.Log.Info($"mksc-mp: leaving round {_round}'s race for {(left ? "the menu" : "the next one")}");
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

    private void OnUpdateKeys(GuestContext context)
    {
        Guard("updateKeys", () =>
        {
            uint scene = context.Read32(Game.SceneState);
            // In a round the question to leave goes through the room's inputs, until this PC's part in it is over. While the next
            // round's race loads, _ended is still about the last one.
            bool partOver = _ended && _room.RoundFrame < 0 && _round == _room.State.Round;
            _menus.Update(context, scene, InRound && !partOver);
            ShowScreens(context, scene);

            // The trophy's summary waits for A. Once the room votes, the player would miss the vote, and once its next round
            // has started everyone else is waiting for this PC, so A gets pressed for them.
            if (_round >= 0 && _lastScene != Game.RaceScene
                && (_flow.WaitsForScene || PostRace.NextRoundStarted(_room.State.Phase, _room.State.Round, _round)))
            {
                bool press = _hurryFrames++ % 16 == 0;
                context.Write16(Game.KeyPressed, (ushort)(press ? Game.KeyA : 0));
            }

            if (_roomLost)
            {
                // Without the room the game would report a link error; the player goes back to the menu instead
                context.Write16(Game.KeyPressed, 0);
                context.Write8(Game.RaceState + Game.RaceExit, Game.ExitToMenu);
                context.Write32(Game.RaceSceneOver, 1);
                return;
            }

            long frame = _room.RoundFrame;
            if (!_begun || frame < 0)
            {
                return;
            }

            // Prevent this PC's own keys from acting; every seat plays from the room's inputs.
            for (uint i = 0; i < 4; i++)
            {
                context.Write16(Game.KeyHeld + i * 2, 0);
                context.Write16(Game.KeyPressed + i * 2, 0);
            }

            if (frame == _lastFrame)
            {
                return;
            }

            Span<byte> span = _inputs.AsSpan(0, _seats * SeatInputs.InputBytes);
            if (_room.TryGetInputs(span))
            {
                _lastFrame = frame;
                _seatInputs.Update(span, _seats, _controls);
                HandOverLeftSeats(context, frame);
                AnswerToLeave(context);

                if (frame > 0 && frame % 60 == 0)
                {
                    // Taken at the start of round frame N, so it covers the state after frame N-1, the same on every
                    // PC.
                    ReportStateHash(context);
                }
            }
        });
    }

    /// <summary>Leaves the race when this PC's player chose to. The buttons went through the room, so every PC knows.</summary>
    private void AnswerToLeave(GuestContext context)
    {
        int seat = _room.State.MySeat;
        if (seat < 0 || seat >= _seats)
        {
            return;
        }
        _menus.Play(context, _seatInputs.SoundOf(seat));
        if (_seatInputs.LeaveOf(seat).Left)
        {
            _flow.LeaveRoom();
        }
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

    private static bool HasFinished(GuestContext context, int kart)
    {
        uint driver = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
        return driver == 0 || (context.Read32(driver + Game.DriverFlags) & Game.DriverFinished) != 0;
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

    private void ReportStateHash(GuestContext context)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(word, context.Read32(Game.ItemRandom));
        ulong hash = StateHash.Fnv1a(word);

        // Only shared state goes into the hash: a driver's screen position, sprite scale and other view fields differ
        // between PCs that are in sync. So does Game.Random, which Snow Land's snow draws from as each PC's camera moves.
        for (uint i = 0; i < SeatInputs.Seats; i++)
        {
            uint driver = context.Read32(Game.RaceState + Game.Drivers + i * 4);
            if (driver == 0)
            {
                continue;
            }
            word[0] = (byte)i;
            hash = StateHash.Fnv1a(word[..1], hash);
            for (uint offset = 0; offset < Game.DriverPositionBytes; offset += 4)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(word, context.Read32(driver + offset));
                hash = StateHash.Fnv1a(word, hash);
            }
        }

        _room.ReportHash(hash);
    }

    private bool TryGetSeatControl(GuestContext context, uint driver, out ushort control)
    {
        control = 0;
        if (!_begun || driver == 0)
        {
            return false;
        }
        if ((context.Read32(driver + Game.DriverFlags) & Game.DriverHuman) == 0)
        {
            return false;
        }
        byte slot = context.Read8(driver + Game.DriverSlot);
        if (slot >= SeatInputs.Seats)
        {
            return false;
        }
        int seat = _seatOfKart[slot];
        if (seat < 0)
        {
            return false;
        }
        control = _room.RoundFrame >= 0 ? _controls[seat] : (ushort)0;
        return true;
    }

    private static bool AnyRacerFinished(GuestContext context)
    {
        for (uint i = 0; i < SeatInputs.Seats; i++)
        {
            uint driver = context.Read32(Game.RaceState + Game.Drivers + i * 4);
            if (driver == 0)
            {
                continue;
            }
            if ((context.Read32(driver + Game.DriverFlags) & Game.DriverFinished) != 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether every kart a player started the race in has finished, the computer's takeovers included: the finish-order
    /// board waits for those too, and only a running round can end their race.
    /// </summary>
    private bool AllHumansFinished(GuestContext context)
    {
        if (_cupUsers.Length <= 0)
        {
            return false;
        }
        for (int kart = 0; kart < _cupUsers.Length; kart++)
        {
            uint driver = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
            if (driver == 0)
            {
                continue;
            }
            uint flags = context.Read32(driver + Game.DriverFlags);
            if (((flags & Game.DriverHuman) != 0 || _takenOver[kart]) && (flags & Game.DriverFinished) == 0)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Runs the finish-order board for this PC's player alone. The game keeps its counters for four players, so from the
    /// fifth on they overwrite the board's own rows, and it draws from whatever address the damaged row gives.
    /// </summary>
    private static void ShowFinishOrder(GuestContext context, Action next)
    {
        const uint drivers = Game.RaceState + Game.Drivers;
        byte humans = context.Read8(Game.RaceState + Game.HumanCount);
        uint localDriver = context.Read32(Game.RaceState + Game.LocalDriver);
        uint myKart = 0;
        while (myKart < humans && context.Read32(drivers + myKart * 4) != localDriver)
        {
            myKart++;
        }
        if (humans <= 1 || myKart == humans)
        {
            next();
            return;
        }

        var finishedFor = new uint[humans];
        for (uint kart = 0; kart < humans; kart++)
        {
            finishedFor[kart] = context.Read32(Game.FinishTimers + kart * 4);
        }
        uint firstDriver = context.Read32(drivers);
        context.Write8(Game.RaceState + Game.HumanCount, 1);
        context.Write32(drivers + myKart * 4, firstDriver);
        context.Write32(drivers, localDriver);
        context.Write32(Game.FinishTimers, finishedFor[myKart]);
        next();
        context.Write32(Game.FinishTimers, finishedFor[0]);
        context.Write32(drivers, firstDriver);
        context.Write32(drivers + myKart * 4, localDriver);
        context.Write8(Game.RaceState + Game.HumanCount, humans);

        // The standings add the points, so every PC has to reach them on the same frame: when the last player's board is
        // done
        if (context.Read32(Game.GrandPrixPostRaceState) == Game.PostRaceDecide && !PostRace.BoardsDone(finishedFor))
        {
            context.Write32(Game.GrandPrixPostRaceState, Game.PostRaceFinishOrder);
        }
    }

    /// <summary>Finishes every kart a player started the race in, or every racer.</summary>
    private void FinishRest(GuestContext context, bool computers)
    {
        for (int kart = 0; kart < SeatInputs.Seats; kart++)
        {
            uint driver = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
            if (driver == 0)
            {
                continue;
            }
            uint flags = context.Read32(driver + Game.DriverFlags);
            if ((flags & Game.DriverFinished) == 0 && (computers || (flags & Game.DriverHuman) != 0 || _takenOver[kart]))
            {
                context.Write32(driver + Game.DriverFlags, flags | Game.DriverFinished);
            }
        }
    }

    /// <summary>
    /// Ends a Battle on time. The game goes on until at most one kart has balloons and doesn't look at the finished flag,
    /// so everyone but the leader loses theirs: the kart with the most balloons, then the one the game ranks higher.
    /// </summary>
    private static void EndBattle(GuestContext context)
    {
        Span<uint> drivers = stackalloc uint[SeatInputs.Seats];
        Span<byte> balloons = stackalloc byte[SeatInputs.Seats];
        Span<ushort> ranks = stackalloc ushort[SeatInputs.Seats];
        for (int kart = 0; kart < SeatInputs.Seats; kart++)
        {
            drivers[kart] = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
            if (drivers[kart] != 0)
            {
                balloons[kart] = context.Read8(drivers[kart] + Game.DriverBalloons);
                ranks[kart] = context.Read16(drivers[kart] + Game.DriverRank);
            }
        }
        int leader = RaceEnd.BattleLeader(balloons, ranks);
        for (int kart = 0; kart < SeatInputs.Seats; kart++)
        {
            if (drivers[kart] != 0 && kart != leader)
            {
                context.Write8(drivers[kart] + Game.DriverBalloons, 0);
            }
        }
    }

    /// <summary>
    /// Hands every cup kart whose player is absent from this race's roster to the computer.
    /// </summary>
    private void HandOverAbsentCupKarts(GuestContext context)
    {
        for (int kart = 0; kart < _cupUsers.Length; kart++)
        {
            if (_seatOfKart[kart] >= 0)
            {
                continue;
            }
            _takenOver[kart] = true;
            uint driver = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
            if (driver == 0)
            {
                continue;
            }
            uint flags = context.Read32(driver + Game.DriverFlags);
            context.Write32(driver + Game.DriverFlags, (flags & ~Game.DriverHuman) | Game.DriverComputer);
            _context.Mod.Log.Info($"mksc-mp: kart {kart}'s player left the cup; the computer drives it");
        }
    }

    /// <summary>
    /// Gives the computer every cup kart whose seat stopped playing, on the frame the room says, on every PC alike.
    /// </summary>
    private void HandOverLeftSeats(GuestContext context, long frame)
    {
        for (int kart = 0; kart < _cupUsers.Length; kart++)
        {
            int seat = _seatOfKart[kart];
            if (seat < 0 || _takenOver[kart] || _room.IsPlaying(seat))
            {
                continue;
            }
            _takenOver[kart] = true;
            uint driver = context.Read32(Game.RaceState + Game.Drivers + (uint)kart * 4);
            if (driver == 0)
            {
                continue;
            }
            uint flags = context.Read32(driver + Game.DriverFlags);
            context.Write32(driver + Game.DriverFlags, (flags & ~Game.DriverHuman) | Game.DriverComputer);
            _context.Mod.Log.Info($"mksc-mp: seat {seat} left at round frame {frame}; the computer drives kart {kart}");
        }
    }

    /// <summary>
    /// Maps each cup kart to its player's seat in the race's roster, or -1 if that player is absent.
    /// </summary>
    internal static void MapKartsToRoster(
        ReadOnlySpan<string> cupUsers,
        IReadOnlyList<NetplaySeat> roster,
        Span<int> seatOfKart)
    {
        seatOfKart.Fill(-1);
        int count = Math.Min(cupUsers.Length, seatOfKart.Length);
        // A roster user not in _cupUsers (joined between races) has no kart: their inputs are carried but drive
        // nothing.
        for (int kart = 0; kart < count; kart++)
        {
            string userId = cupUsers[kart];
            foreach (NetplaySeat entry in roster)
            {
                if (entry.UserId == userId && (uint)entry.Seat < SeatInputs.Seats)
                {
                    seatOfKart[kart] = entry.Seat;
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Returns the cup kart index driven by the given seat this race, or -1 if the seat has no kart.
    /// </summary>
    internal static int FindKartOfSeat(ReadOnlySpan<int> seatOfKart, int kartCount, int seat)
    {
        if (seat < 0)
        {
            return -1;
        }
        int count = Math.Min(kartCount, seatOfKart.Length);
        for (int kart = 0; kart < count; kart++)
        {
            if (seatOfKart[kart] == seat)
            {
                return kart;
            }
        }
        return -1;
    }

    // Each seat races its player's choice from when the round started; a seat with none gets a fixed racer
    private uint CharacterOf(int seat)
    {
        IReadOnlyList<NetplaySeat> roster = _room.State.Roster;
        foreach (NetplaySeat entry in roster)
        {
            if (entry.Seat == seat && entry.Choice is >= 0 and < 8)
            {
                return (uint)entry.Choice.Value;
            }
        }
        return (uint)(seat % 8);
    }
}
