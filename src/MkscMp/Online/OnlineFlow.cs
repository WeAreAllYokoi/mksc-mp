using System.Globalization;
using ADMG101.ModApi.Netplay;
using MkscMp.Screens;

namespace MkscMp.Online;

/// <summary>What the game should be running for the player's online session.</summary>
internal enum OnlineStep
{
    /// <summary>Not online: the game's own title and menus.</summary>
    Off,

    /// <summary>One of the mod's menus or messages.</summary>
    Menu,

    /// <summary>The game's own class page.</summary>
    ClassScreen,

    /// <summary>The game's own racer screen.</summary>
    RacerScreen,

    /// <summary>In a room, or on the way into one.</summary>
    Room,
}

/// <summary>What the game's picture is while a room's screen may lie over it.</summary>
internal enum Backdrop
{
    /// <summary>Nothing to look at: the screens bring their own background.</summary>
    Menus,

    /// <summary>A race, still running or just over.</summary>
    Race,

    /// <summary>The standings between two of a cup's races.</summary>
    Standings,

    /// <summary>A scene of the game's own that nothing may cover, such as the trophies.</summary>
    Scene,
}

/// <summary>
/// The player's way through the online menus, the room and back: which screen is up, what the buttons do there and what
/// is asked of the room. It knows nothing of the game's memory; the engine gives it the buttons and the room's state and
/// runs the game's own screens when <see cref="Step"/> says so.
/// </summary>
internal sealed class OnlineFlow(INetplayRoom room)
{
    private const int NoticeMilliseconds = 3000;

    /// <summary>How close together two arrivals are to count as other racers joining rather than one player.</summary>
    private const int ArrivalMilliseconds = 2000;

    private const int BoardPageRows = 10;

    private static readonly string[] Modes = [RaceSpec.GrandPrixMode, RaceSpec.VsMode, RaceSpec.BattleMode];

    private readonly LeaveBox _leave = new();
    private Page _page;
    private int _cursor;
    private string[] _message = [];
    private bool _private;
    private string _mode = RaceSpec.GrandPrixMode;
    private int _engineClass;
    private bool _computers = true;
    // The game asked for this room and hasn't left it; a room that comes without it is one the player's lobby opened
    private bool _asked;
    // The player's lobby opened this room: leaving it can't go back a page, for the player chose none of its settings
    private bool _invited;
    // Leave was asked for, and states from before it can still arrive
    private bool _leaving;
    private Ballot? _ballot;
    private uint _ballotSeed;
    private Backdrop _behind;
    private int _voteCursor;
    // The players in the vote now, before those arriving together came, and when the first of them did
    private int _voters;
    private int _votersBefore;
    private long _arrivedAt;
    private long _noticeUntil;
    private long _deadline;
    private MenuSound? _sound;
    // The leaderboard asked for and not here yet; the page it was asked from stays up until then
    private Task<IReadOnlyList<NetplayBoardRow>>? _boardAsked;
    // Null when the scores couldn't be read
    private IReadOnlyList<NetplayBoardRow>? _board;
    private int _boardPage;

    private enum Page
    {
        Place,
        Mode,
        GrandPrix,
        Leaderboard,
        Computers,
        SearchFailed,
        Message,
        SignedOut,
    }

    public OnlineStep Step { get; private set; }

    /// <summary>The racer the player picked for this session (the game's racer number), or -1.</summary>
    public int Racer { get; private set; } = -1;

    /// <summary>Whether this player has a seat in a round now running.</summary>
    public bool Seated => room.State is { Phase: NetplayPhase.Round, MySeat: >= 0 } state && state.MySeat < state.Roster.Count;

    /// <summary>The sound the last buttons made, once.</summary>
    public MenuSound? TakeSound()
    {
        MenuSound? sound = _sound;
        _sound = null;
        return sound;
    }

    /// <summary>Starts at PUBLIC or PRIVATE, or says to sign in when the launcher gave the game no rooms or is gone.</summary>
    public void Open()
    {
        if (Step == OnlineStep.Off)
        {
            Show(room.IsAvailable ? Page.Place : Page.SignedOut);
        }
    }

    /// <summary>The player picked a class: 0 to 2 for 50cc to 150cc.</summary>
    public void ClassPicked(int engineClass)
    {
        if (Step != OnlineStep.ClassScreen)
        {
            return;
        }
        _engineClass = engineClass;
        Show(Page.Computers, _computers ? 0 : 1);
    }

    /// <summary>The cursor moved on the racer screen. A round that starts meanwhile gets the racer it is on.</summary>
    public void RacerHighlighted(int racer)
    {
        if (Step == OnlineStep.RacerScreen && racer != Racer && racer >= 0)
        {
            Racer = racer;
            SendRacer(room.State);
        }
    }

    /// <summary>The racer screen closed: the racer picked, or null when the player went back.</summary>
    public void RacerPicked(int? racer)
    {
        if (Step != OnlineStep.RacerScreen)
        {
            return;
        }
        if (racer is { } picked)
        {
            Racer = picked;
            Step = OnlineStep.Room;
            if (room.State.Phase == NetplayPhase.None || _leaving)
            {
                Ask();
            }
            else
            {
                SendRacer(room.State);
            }
            return;
        }
        if (room.State.Phase != NetplayPhase.None && !_leaving)
        {
            // Out of a room the player's lobby opened
            Leave();
            Show(Page.Place);
        }
        else if (_private && _mode != RaceSpec.BattleMode)
        {
            Show(Page.Computers, _computers ? 0 : 1);
        }
        else if (IsPublicCup)
        {
            Show(Page.GrandPrix);
        }
        else
        {
            Show(Page.Mode, Array.IndexOf(Modes, _mode));
        }
    }

    /// <summary>
    /// Follows the room: to a vote, into a friend's room, or back to the menus when it is gone, with a message when the player
    /// was taken out or the connection was lost.
    /// </summary>
    public void RoomChanged(NetplayState state, long now)
    {
        if (state.Phase == NetplayPhase.None)
        {
            RoomGone(state);
            return;
        }
        if (_leaving)
        {
            return;
        }
        if (!_asked && Step != OnlineStep.Room)
        {
            // The player's lobby opened a room, and the launcher took its seat for this game
            _asked = true;
            _invited = true;
            _private = true;
            if (Step != OnlineStep.RacerScreen)
            {
                Step = OnlineStep.RacerScreen;
            }
        }
        else if (state is { Phase: NetplayPhase.Gathering, IsOwner: false })
        {
            // Only private rooms gather: a friend's took the place of the room or the search this player asked for
            _invited = true;
            _private = true;
        }
        _deadline = now + state.SecondsLeft * 1000L;
        if (state.Phase == NetplayPhase.Picking)
        {
            CountVoters(state, now);
        }
        else
        {
            _voters = 0;
        }
        if (state.Phase == NetplayPhase.Round)
        {
            _leave.Reset();
        }
        SendRacer(state);
    }

    /// <summary>Takes the buttons pressed this frame. During a round the question to leave has its own (see the engine).</summary>
    public void Press(Keys pressed, bool inRound)
    {
        TakeBoard();
        if (Step == OnlineStep.Menu)
        {
            PressMenu(pressed);
        }
        else if (Step == OnlineStep.ClassScreen && (pressed & Keys.B) != 0)
        {
            // The game's own way back is to its modes, which aren't the online ones. It plays the sound itself.
            Show(Page.Mode, Array.IndexOf(Modes, _mode));
        }
        else if (Step == OnlineStep.Room && !inRound)
        {
            PressRoom(pressed);
        }
    }

    /// <summary>
    /// Whether the player should see one of the room's screens now while the game still shows a scene of its own, such as a
    /// cup's trophies, that waits for the player to press A: a vote, what it drew, or the season points shortly before it.
    /// </summary>
    public bool WaitsForScene(long now) => _behind == Backdrop.Scene && Step == OnlineStep.Room
        && (room.State is { Phase: NetplayPhase.Picking } or { Phase: NetplayPhase.Countdown, SetRound: 0 }
            || (CupResult is not null && SecondsLeft(now) <= PostRace.SeasonPointsSeconds));

    /// <summary>Leaves without asking, back to PUBLIC or PRIVATE.</summary>
    public void LeaveRoom()
    {
        Leave();
        Show(Page.Place);
    }

    /// <summary>
    /// The screens to draw, the last on top; none while one of the game's own is up, unless it is
    /// <paramref name="hidden"/>: then the menu page last seen stays.
    /// </summary>
    public IReadOnlyList<ScreenView> Views(Backdrop behind, long now, bool hidden = false)
    {
        _behind = behind;
        switch (Step)
        {
            case OnlineStep.ClassScreen or OnlineStep.RacerScreen when hidden:
            case OnlineStep.Menu:
                return [MenuPage()];
            case OnlineStep.Room when RoomView(behind, now) is { } view:
                return _leave.IsOpen ? [view, LeaveQuestion(_leave)] : [view];
            case OnlineStep.Room when _leave.IsOpen:
                return [LeaveQuestion(_leave)];
            default:
                return [];
        }
    }

    /// <summary>The question to leave as a picture, for the room as it is.</summary>
    public LeaveView LeaveQuestion(LeaveBox box) => new(InCup ? "LEAVE THE CUP?" : "LEAVE THE RACE?", CostOfLeaving, box.OnLeave);

    private string? CostOfLeaving => room.State.Season switch
    {
        { Leaving: NetplayLeaving.Warning } => "YOU'LL GET A WARNING.",
        { Leaving: NetplayLeaving.Points, Points: var points } => $"YOU'LL LOSE {Points(points)}.",
        _ => null,
    };

    /// <summary>What the cup just finished gave this player, from its end until the next vote.</summary>
    private NetplayResult? CupResult =>
        room.State is { Phase: NetplayPhase.Countdown, SetRound: > 0 } state && state.SetRound == state.SetLength ? state.Season?.Result : null;

    private bool IsPublicCup => !_private && _mode == RaceSpec.GrandPrixMode;

    private static string Points(int points) => points == 1 ? "1 POINT" : string.Create(CultureInfo.InvariantCulture, $"{points} POINTS");

    private bool InCup => room.State is { Mode: RaceSpec.GrandPrixMode, SetRound: > 0, Waiting: false };

    private void Show(Page page, int cursor = 0)
    {
        Step = OnlineStep.Menu;
        _page = page;
        _cursor = cursor;
        _boardAsked = null;
        _leave.Reset();
    }

    private void ShowMessage(params string[] lines)
    {
        _message = lines;
        Show(Page.Message);
    }

    private void Ask()
    {
        _asked = true;
        _invited = false;
        _leaving = false;
        _ballot = null;
        _leave.Reset();
        if (_private)
        {
            room.OpenPrivate(_mode, Settings(), SeatInputs.Seats, SeatInputs.InputBytes, RaceSpec.SetLength(_mode));
        }
        else
        {
            room.Find(_mode, "{}", SeatInputs.Seats, SeatInputs.InputBytes, RaceSpec.SetLength(_mode));
        }
    }

    private string Settings()
    {
        if (_mode == RaceSpec.BattleMode)
        {
            return "{}";
        }
        int cc = 50 * (_engineClass + 1);
        return string.Create(CultureInfo.InvariantCulture, $"{{\"cc\":{cc},\"cpu\":{(_computers ? "true" : "false")}}}");
    }

    private void Leave()
    {
        // Without a room there is no last state to wait for
        _leaving = room.State.Phase != NetplayPhase.None;
        room.Leave();
        _asked = false;
        _leave.Reset();
    }

    private void RoomGone(NetplayState state)
    {
        bool left = _leaving;
        bool wasIn = _asked;
        _leaving = false;
        _asked = false;
        _ballot = null;
        _voters = 0;
        if (left || !wasIn)
        {
            return;
        }
        switch (state.End)
        {
            case NetplayEnd.RemovedIdle:
                string[] taken = ["YOU WERE TAKEN OUT FOR", "NOT RACING."];
                ShowMessage(state.Season switch
                {
                    { Leaving: NetplayLeaving.Warning } => [.. taken, "YOU GOT A WARNING."],
                    { Leaving: NetplayLeaving.Points, Points: var points } => [.. taken, $"YOU LOST {Points(points)}."],
                    _ => taken,
                });
                break;
            case NetplayEnd.JoinFailed when !_invited:
                Show(Page.SearchFailed);
                break;
            case NetplayEnd.RemovedStalled or NetplayEnd.ConnectionLost:
                ShowMessage("THE CONNECTION WAS LOST.");
                break;
            default:
                // The player left the lobby themselves, so there is nothing to tell them
                Show(Page.Place);
                break;
        }
    }

    // The room keeps each player's latest choice and shows it back, so it is sent until the room has it
    private void SendRacer(NetplayState state)
    {
        if (Racer >= 0 && state.Players.FirstOrDefault(p => p.IsMe) is { } me && me.Choice != Racer)
        {
            room.SetChoice(Racer);
        }
    }

    // A new seed is a new vote. One that comes with more players, or several arriving together, is two rooms becoming one.
    private void CountVoters(NetplayState state, long now)
    {
        int before = _voters;
        _voters = state.Members;
        if (_ballot is null || state.Seed != _ballotSeed)
        {
            _ballot = new Ballot(state.Mode, state.Seed);
            _ballotSeed = state.Seed;
            _voteCursor = 0;
            _votersBefore = _voters;
            _leave.Reset();
            _noticeUntil = before > 0 && _voters > before ? now + NoticeMilliseconds : 0;
            return;
        }
        if (_voters < before)
        {
            _votersBefore = _voters;
        }
        else if (_voters > before)
        {
            if (now - _arrivedAt > ArrivalMilliseconds)
            {
                (_votersBefore, _arrivedAt) = (before, now);
            }
            if (_voters >= _votersBefore + 2)
            {
                _noticeUntil = now + NoticeMilliseconds;
            }
        }
    }

    private void PressMenu(Keys pressed)
    {
        if (_page is Page.Message or Page.SignedOut)
        {
            if ((pressed & (Keys.A | Keys.B | Keys.Start)) != 0)
            {
                _sound = MenuSound.Back;
                if (_page == Page.SignedOut)
                {
                    Step = OnlineStep.Off;
                }
                else
                {
                    Show(room.IsAvailable ? Page.Place : Page.SignedOut);
                }
            }
            return;
        }
        if (_page == Page.Leaderboard)
        {
            PressLeaderboard(pressed);
            return;
        }
        int choices = Choices().Length;
        if ((pressed & (Keys.A | Keys.Start)) != 0)
        {
            _sound = MenuSound.Confirm;
            Choose();
        }
        else if ((pressed & Keys.B) != 0)
        {
            _sound = MenuSound.Back;
            GoBack();
        }
        else if ((pressed & Keys.Up) != 0 && _cursor > 0)
        {
            _sound = MenuSound.Move;
            _cursor--;
            _boardAsked = null;
        }
        else if ((pressed & Keys.Down) != 0 && _cursor < choices - 1)
        {
            _sound = MenuSound.Move;
            _cursor++;
        }
    }

    private void PressLeaderboard(Keys pressed)
    {
        bool rows = _board is { Count: > 0 };
        if ((pressed & Keys.B) != 0 || (!rows && (pressed & (Keys.A | Keys.Start)) != 0))
        {
            _sound = MenuSound.Back;
            Show(Page.GrandPrix, 1);
        }
        else if ((pressed & Keys.Left) != 0 && _boardPage > 0)
        {
            _sound = MenuSound.Move;
            _boardPage--;
        }
        else if ((pressed & Keys.Right) != 0 && (_boardPage + 1) * BoardPageRows < (_board?.Count ?? 0))
        {
            _sound = MenuSound.Move;
            _boardPage++;
        }
    }

    // The scores arrive on another thread, and the buttons come once a frame
    private void TakeBoard()
    {
        if (_boardAsked is not { IsCompleted: true } board)
        {
            return;
        }
        _boardAsked = null;
        if (Step == OnlineStep.Menu && _page == Page.GrandPrix)
        {
            _board = board.IsCompletedSuccessfully ? board.Result : null;
            _boardPage = 0;
            Show(Page.Leaderboard);
        }
    }

    private string[] Choices() => _page switch
    {
        Page.Place => ["PUBLIC", "PRIVATE"],
        Page.Mode => ["MARIO GP", "VS", "BATTLE"],
        Page.GrandPrix => ["RACE", "LEADERBOARD"],
        Page.Computers => ["ON", "OFF"],
        _ => ["TRY AGAIN", "BACK"],
    };

    private void Choose()
    {
        switch (_page)
        {
            case Page.Place:
                _private = _cursor == 1;
                Show(Page.Mode);
                break;
            case Page.Mode:
                _mode = Modes[_cursor];
                if (IsPublicCup)
                {
                    Show(Page.GrandPrix);
                    break;
                }
                // Public rooms are 150cc with computer racers, and a Battle has neither classes nor computers
                Step = _private && _mode != RaceSpec.BattleMode ? OnlineStep.ClassScreen : OnlineStep.RacerScreen;
                break;
            case Page.GrandPrix when _cursor == 0:
                Step = OnlineStep.RacerScreen;
                break;
            case Page.GrandPrix:
                _boardAsked ??= room.SeasonBoardAsync(RaceSpec.GrandPrixMode);
                break;
            case Page.Computers:
                _computers = _cursor == 0;
                Step = OnlineStep.RacerScreen;
                break;
            case Page.SearchFailed when _cursor == 0:
                if (room.IsAvailable)
                {
                    Step = OnlineStep.Room;
                    Ask();
                }
                else
                {
                    Show(Page.SignedOut);
                }
                break;
            default:
                Show(Page.Mode, Array.IndexOf(Modes, _mode));
                break;
        }
    }

    private void GoBack()
    {
        switch (_page)
        {
            case Page.Place:
                Step = OnlineStep.Off;
                break;
            case Page.Mode:
                Show(Page.Place, _private ? 1 : 0);
                break;
            case Page.Computers:
                Step = OnlineStep.ClassScreen;
                break;
            default:
                Show(Page.Mode, Array.IndexOf(Modes, _mode));
                break;
        }
    }

    private void PressRoom(Keys pressed)
    {
        NetplayState state = room.State;
        if (_leave.IsOpen)
        {
            _sound = _leave.Press(pressed) ?? _sound;
            if (_leave.Left)
            {
                LeaveRoom();
            }
            return;
        }
        if (state.Phase is NetplayPhase.None or NetplayPhase.Joining or NetplayPhase.Gathering)
        {
            if ((pressed & Keys.B) != 0)
            {
                // Nothing has started, so there is nothing to ask: back to the racer screen
                _sound = MenuSound.Back;
                Leave();
                if (_invited)
                {
                    Show(Page.Place);
                }
                else
                {
                    Step = OnlineStep.RacerScreen;
                }
            }
            else if ((pressed & Keys.Start) != 0 && CanStart(state))
            {
                _sound = MenuSound.Confirm;
                room.Start();
            }
            return;
        }
        // Under the trophies there is no vote to see yet, so the buttons aren't votes
        if (state.Phase == NetplayPhase.Picking && _behind != Backdrop.Scene && _ballot is { } ballot)
        {
            Vote(ballot, pressed);
        }
        if ((pressed & Keys.Start) != 0)
        {
            _sound = _leave.Press(Keys.Start);
        }
    }

    private static bool CanStart(NetplayState state) => state is { Phase: NetplayPhase.Gathering, IsOwner: true, Members: > 1 };

    private void Vote(Ballot ballot, Keys pressed)
    {
        if ((pressed & Keys.A) != 0)
        {
            _sound = MenuSound.Confirm;
            room.Pick(ballot.Values[_voteCursor]);
        }
        else if ((pressed & Keys.Left) != 0 && _voteCursor > 0)
        {
            _sound = MenuSound.Move;
            _voteCursor--;
        }
        else if ((pressed & Keys.Right) != 0 && _voteCursor < ballot.Values.Count - 1)
        {
            _sound = MenuSound.Move;
            _voteCursor++;
        }
    }

    // Private races are always on ADMG-101's server, whichever the player chose, so that one's name could mislead there
    private string Server => _private && _page != Page.Place ? "" : room.ServerName;

    private ScreenView MenuPage() => _page switch
    {
        Page.Message => new MessageView(_message),
        Page.SignedOut => new MessageView("SIGN IN TO ADMG-101 TO", "PLAY ONLINE."),
        Page.Place => new MenuView(null, Choices(), _cursor, _cursor == 1 ? "ONLY FRIENDS CAN JOIN." : null, Server),
        Page.Leaderboard when _board is null => new LeaderboardMessageView(Server, "COULDN'T GET THE SCORES."),
        Page.Leaderboard when _board.Count == 0 => new LeaderboardMessageView(Server, "NO SCORES YET."),
        Page.Leaderboard => new LeaderboardView(Server, [.. _board.Skip(_boardPage * BoardPageRows).Take(BoardPageRows)]),
        Page.Computers => new MenuView("COMPUTER RACERS", Choices(), _cursor, null, Server),
        Page.SearchFailed => new MenuView("COULDN'T FIND A RACE.", Choices(), _cursor, null, Server),
        _ => new MenuView(null, Choices(), _cursor, null, Server),
    };

    private ScreenView? RoomView(Backdrop behind, long now)
    {
        if (behind == Backdrop.Scene)
        {
            return null;
        }
        NetplayState state = room.State;
        bool menus = behind == Backdrop.Menus;
        switch (state.Phase)
        {
            case NetplayPhase.None or NetplayPhase.Joining:
                return menus ? new WaitingView([Racer], _private ? "WAITING FOR RACERS." : "LOOKING FOR RACERS.") : null;
            case NetplayPhase.Gathering when state.IsOwner:
                return new WaitingView(Racers(state),
                    CanStart(state) ? ["WAITING FOR RACERS.", "PRESS START TO RACE."] : ["WAITING FOR RACERS."]);
            case NetplayPhase.Gathering:
                return new WaitingView(Racers(state), "WAITING FOR THE HOST.");
            case NetplayPhase.Picking when _ballot is { } ballot:
                return new VoteView(ballot.Title, ballot.Cards, _voteCursor, null, SecondsLeft(now), Voters(state, ballot),
                    !menus, now < _noticeUntil ? "MORE RACERS JOINED!" : null);
            case NetplayPhase.Countdown when state.SetRound == 0 && _ballot is { } ballot:
                // Nobody voting leaves it to the round's seed, as RANDOM does
                int drawn = ballot.PlaceOf(state.Drawn) ?? ballot.Values.Count - 1;
                return new VoteView(ballot.Title, ballot.Cards, _voteCursor, drawn, null, Voters(state, ballot), !menus, null);
            case NetplayPhase.Countdown when behind == Backdrop.Standings && !state.Waiting && state.SetRound < state.SetLength:
                return new NextRaceView(SecondsLeft(now));
            case NetplayPhase.Countdown when CupResult is { } result:
                return menus ? new SeasonView(result) : null;
            default:
                // A round this player isn't in, or the time between a cup's races with no standings to look at
                return menus && !Seated ? new WaitingView(Racers(state), "WAITING FOR THE NEXT", "RACE.") : null;
        }
    }

    private int SecondsLeft(long now) => (int)Math.Max(0, (_deadline - now + 999) / 1000);

    private static int?[] Racers(NetplayState state) => [.. state.Players.Select(RacerOf)];

    private static List<RoomPlayer> Voters(NetplayState state, Ballot ballot) =>
        [.. state.Players.Select(p => new RoomPlayer(RacerOf(p), p.IsMe, ballot.PlaceOf(p.Pick)))];

    private static int? RacerOf(NetplayPlayer player) => player.Choice is >= 0 and < SeatInputs.Seats ? player.Choice : null;
}
