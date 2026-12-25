using ADMG101.ModApi.Netplay;
using MkscMp.Online;

namespace MkscMp.Tests;

/// <summary>Walks the online menus and rooms as a player does, without the game.</summary>
public sealed class OnlineFlowTests
{
    private const int Yoshi = 7, Peach = 3;

    private readonly FakeRoom _room = new();
    private readonly OnlineFlow _flow;
    private long _now = 1000;

    public OnlineFlowTests()
    {
        _flow = new OnlineFlow(_room);
        _room.Changed += state => _flow.RoomChanged(state, _now);
    }

    [Fact]
    public void PublicVsAsksForARoomOnceARacerIsPicked()
    {
        _flow.Open();
        Assert.Equal(["PUBLIC", "PRIVATE"], Menu().Choices);
        Press(Keys.A);
        Assert.Equal(["MARIO GP", "VS", "BATTLE"], Menu().Choices);
        Press(Keys.Down, Keys.A);
        Assert.Equal(OnlineStep.RacerScreen, _flow.Step);
        Assert.Empty(_flow.Views(Backdrop.Menus, _now));
        Assert.Empty(_room.Asked);

        _flow.RacerPicked(Yoshi);
        Assert.Equal(["find vs {} 8 1"], _room.Asked);
        Assert.Equal(["LOOKING FOR RACERS."], Shown<WaitingView>().Lines);
    }

    [Fact]
    public void APrivateCupAsksForItsClassAndComputerRacers()
    {
        _flow.Open();
        Press(Keys.Down);
        Assert.Equal("ONLY FRIENDS CAN JOIN.", Menu().Note);
        Press(Keys.A, Keys.A);
        Assert.Equal(OnlineStep.ClassScreen, _flow.Step);
        _flow.ClassPicked(1);
        Assert.Equal("COMPUTER RACERS", Menu().Question);
        Press(Keys.Down, Keys.A);
        _flow.RacerPicked(Yoshi);
        Assert.Equal(["private gp {\"cc\":100,\"cpu\":false} 8 4"], _room.Asked);
        RaceSpec race = RaceSpec.From(InRoom(NetplayPhase.Round) with { Mode = "gp", Settings = "{\"cc\":100,\"cpu\":false}" });
        Assert.Equal((1, false), (race.EngineClass, race.Computers));
    }

    [Fact]
    public void APrivateBattleHasNoClassOrComputerRacers()
    {
        _flow.Open();
        Press(Keys.Down, Keys.A, Keys.Down, Keys.Down, Keys.A);
        Assert.Equal(OnlineStep.RacerScreen, _flow.Step);
        _flow.RacerPicked(Yoshi);
        Assert.Equal(["private battle {} 8 1"], _room.Asked);
    }

    [Fact]
    public void BackGoesThroughEveryPageToTheTitle()
    {
        _flow.Open();
        Press(Keys.Down, Keys.A, Keys.Down, Keys.A);
        _flow.ClassPicked(2);
        Press(Keys.A);
        _flow.RacerPicked(null);
        Assert.Equal("COMPUTER RACERS", Menu().Question);
        Press(Keys.B);
        Assert.Equal(OnlineStep.ClassScreen, _flow.Step);
        Assert.Empty(_flow.Views(Backdrop.Menus, _now));
        Press(Keys.B);
        Assert.Equal(1, Menu().Cursor); // still on VS
        Press(Keys.A);
        // The game's page is still on its way out, so the menu stays in front of it
        Assert.Equal(OnlineStep.ClassScreen, _flow.Step);
        Assert.IsType<MenuView>(Assert.Single(_flow.Views(Backdrop.Menus, _now, hidden: true)));
        Press(Keys.B);
        Press(Keys.B);
        Assert.Equal(1, Menu().Cursor); // still on PRIVATE
        Press(Keys.B);
        Assert.Equal(OnlineStep.Off, _flow.Step);
    }

    [Fact]
    public void SignedOutSaysSoAndGoesBackToTheTitle()
    {
        _room.IsAvailable = false;
        _flow.Open();
        Assert.Equal(["SIGN IN TO ADMG-101 TO", "PLAY ONLINE."], Shown<MessageView>().Lines);
        Press(Keys.A);
        Assert.Equal(OnlineStep.Off, _flow.Step);
    }

    [Fact]
    public void AFailedSearchIsNeverRepeatedUnasked()
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Joining));
        _room.Become(Gone(NetplayEnd.JoinFailed));
        Assert.Equal("COULDN'T FIND A RACE.", Menu().Question);
        Assert.Single(_room.Asked, a => a.StartsWith("find", StringComparison.Ordinal));
        Press(Keys.A);
        Assert.Equal(OnlineStep.Room, _flow.Step);
        Assert.Equal(2, _room.Asked.Count(a => a.StartsWith("find", StringComparison.Ordinal)));
        _room.Become(Gone(NetplayEnd.JoinFailed));
        Press(Keys.Down, Keys.A);
        Assert.Equal(["MARIO GP", "VS", "BATTLE"], Menu().Choices);
    }

    [Theory]
    [InlineData(NetplayEnd.RemovedIdle, "YOU WERE TAKEN OUT FOR|NOT RACING.")]
    [InlineData(NetplayEnd.RemovedStalled, "THE CONNECTION WAS LOST.")]
    [InlineData(NetplayEnd.ConnectionLost, "THE CONNECTION WAS LOST.")]
    public void ARoomThatEndsSaysWhy(NetplayEnd end, string text)
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Round));
        _room.Become(Gone(end));
        Assert.Equal(text.Split('|'), Shown<MessageView>().Lines);
        Press(Keys.A);
        Assert.Equal(["PUBLIC", "PRIVATE"], Menu().Choices);
    }

    [Fact]
    public void AVoteCanBeChangedAndANewOneStartsClean()
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Picking));
        VoteView vote = Shown<VoteView>();
        Assert.Equal((0, false, 20), (vote.Cursor, vote.OverRace, vote.SecondsLeft));
        Press(Keys.Left, Keys.Right, Keys.A, Keys.Right, Keys.Right, Keys.Right, Keys.A);
        Ballot ballot = new("vs", 7);
        Assert.Equal([$"pick {ballot.Values[1]}", "pick 65535"], Votes());
        _now += 5500;
        Assert.Equal(15, Shown<VoteView>().SecondsLeft);

        // Every new vote has its own seed
        _room.Become(InRoom(NetplayPhase.Picking) with { Seed = 8 });
        vote = Shown<VoteView>();
        Assert.Equal((0, 20, null), (vote.Cursor, vote.SecondsLeft, vote.Notice));
    }

    [Fact]
    public void UnderTheTrophiesTheButtonsAreNotVotesAndTheSceneIsEnded()
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Countdown) with { SetRound = 4, SetLength = 4 });
        Assert.Empty(_flow.Views(Backdrop.Scene, _now));
        Assert.False(_flow.WaitsForScene(_now));

        _room.Become(InRoom(NetplayPhase.Picking));
        Assert.Empty(_flow.Views(Backdrop.Scene, _now));
        Assert.True(_flow.WaitsForScene(_now));
        Press(Keys.A);
        Assert.Empty(Votes());

        Shown<VoteView>();
        Assert.False(_flow.WaitsForScene(_now));
        Press(Keys.A);
        Assert.Single(Votes());
    }

    [Fact]
    public void TheDrawnCardIsShownUntilTheRaceStarts()
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Picking));
        int second = new Ballot("vs", 7).Values[1];
        _room.Become(InRoom(NetplayPhase.Countdown) with { Drawn = second });
        Assert.Equal(1, Shown<VoteView>().Drawn);
        _room.Become(InRoom(NetplayPhase.Countdown) with { Drawn = null });
        Assert.Equal(3, Shown<VoteView>().Drawn);
        _room.Become(InRoom(NetplayPhase.Countdown) with { Drawn = Ballot.Random });
        Assert.Equal(3, Shown<VoteView>().Drawn);
    }

    [Fact]
    public void TwoRoomsBecomingOneSaysMoreRacersJoined()
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Picking));
        Assert.Null(Shown<VoteView>().Notice);
        _room.Become(InRoom(NetplayPhase.Picking, 5) with { Seed = 9 });
        Assert.Equal("MORE RACERS JOINED!", Shown<VoteView>().Notice);
        _now += 3000;
        Assert.Null(Shown<VoteView>().Notice);
    }

    [Fact]
    public void OnePlayerJoiningIsNoMergeButSeveralAtOnceAre()
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Picking));
        _now += 5000;
        _room.Become(InRoom(NetplayPhase.Picking, 3));
        Assert.Null(Shown<VoteView>().Notice);
        _now += 5000;
        _room.Become(InRoom(NetplayPhase.Picking, 4));
        _now += 100;
        _room.Become(InRoom(NetplayPhase.Picking, 5));
        Assert.Equal("MORE RACERS JOINED!", Shown<VoteView>().Notice);
    }

    [Fact]
    public void TheHostStartsOnceAFriendIsThere()
    {
        _flow.Open();
        Press(Keys.Down, Keys.A, Keys.Down, Keys.Down, Keys.A);
        _flow.RacerPicked(Yoshi);
        NetplayState alone = InRoom(NetplayPhase.Gathering, 1) with { IsOwner = true };
        _room.Become(alone);
        Assert.Equal(["WAITING FOR RACERS."], Shown<WaitingView>().Lines);
        Press(Keys.Start);
        Assert.DoesNotContain("start", _room.Asked);
        _room.Become(InRoom(NetplayPhase.Gathering) with { IsOwner = true });
        Assert.Equal(["WAITING FOR RACERS.", "PRESS START TO RACE."], Shown<WaitingView>().Lines);
        Press(Keys.Start);
        Assert.Contains("start", _room.Asked);
    }

    [Fact]
    public void AFriendPulledInPicksARacerAndWaitsForTheHost()
    {
        _room.Become(InRoom(NetplayPhase.Gathering));
        Assert.Equal(OnlineStep.RacerScreen, _flow.Step);
        _flow.RacerHighlighted(Peach);
        _flow.RacerPicked(Yoshi);
        Assert.Equal(["racer 3", "racer 7"], _room.Asked);
        Assert.Equal(["WAITING FOR THE HOST."], Shown<WaitingView>().Lines);
        // Going back can't open a room of their own
        Press(Keys.B);
        Assert.Equal(["PUBLIC", "PRIVATE"], Menu().Choices);
        Assert.Equal("leave", _room.Asked[^1]);
        _room.Become(InRoom(NetplayPhase.Gathering)); // a state from before the leave
        Assert.Equal(OnlineStep.Menu, _flow.Step);
        _room.Become(Gone(NetplayEnd.Left));
        Assert.Equal(["PUBLIC", "PRIVATE"], Menu().Choices);
        _room.Become(InRoom(NetplayPhase.Gathering)); // the host's next room
        Assert.Equal(OnlineStep.RacerScreen, _flow.Step);
    }

    [Fact]
    public void LeavingAFriendsRoomThatReplacedAPublicOneDoesntSearchAgain()
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Picking));
        _room.Become(InRoom(NetplayPhase.Gathering));
        Assert.Equal(["WAITING FOR THE HOST."], Shown<WaitingView>().Lines);
        Press(Keys.B);
        Assert.Equal("leave", _room.Asked[^1]);
        Assert.Equal(["PUBLIC", "PRIVATE"], Menu().Choices);
    }

    [Fact]
    public void AFriendArrivingDuringARaceWaitsForTheNext()
    {
        _room.Become(InRoom(NetplayPhase.Round) with { MySeat = -1, Waiting = true });
        _flow.RacerPicked(Yoshi);
        Assert.False(_flow.Seated);
        Assert.Equal(["WAITING FOR THE NEXT", "RACE."], Shown<WaitingView>().Lines);
    }

    [Fact]
    public void BackLeavesASearchAtOnceAndTheRacerCanBeChanged()
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Joining, 0));
        Press(Keys.B);
        Assert.Equal(OnlineStep.RacerScreen, _flow.Step);
        _room.Become(Gone(NetplayEnd.Left));
        Assert.Equal(OnlineStep.RacerScreen, _flow.Step);
        _flow.RacerPicked(Peach);
        Assert.Equal(["find vs {} 8 1", "leave", "find vs {} 8 1"], _room.Asked);
    }

    [Fact]
    public void LeavingAVoteIsAskedFirst()
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Picking));
        Press(Keys.Start);
        Assert.Equal(new LeaveView("LEAVE THE RACE?", null, false), Shown<LeaveView>());
        Press(Keys.A);
        Shown<VoteView>();
        Press(Keys.Start, Keys.Right, Keys.A);
        Assert.Equal("leave", _room.Asked[^1]);
        Assert.Equal(["PUBLIC", "PRIVATE"], Menu().Choices);
    }

    [Fact]
    public void APublicCupAsksForARaceOrTheLeaderboard()
    {
        _flow.Open();
        Press(Keys.A, Keys.A);
        Assert.Equal(["RACE", "LEADERBOARD"], Menu().Choices);
        Press(Keys.A);
        Assert.Equal(OnlineStep.RacerScreen, _flow.Step);
        _flow.RacerPicked(null);
        Assert.Equal(["RACE", "LEADERBOARD"], Menu().Choices);
        Press(Keys.B);
        Assert.Equal(["MARIO GP", "VS", "BATTLE"], Menu().Choices);
    }

    [Fact]
    public void TheLeaderboardTurnsItsPagesAndGoesBack()
    {
        _room.Board = Task.FromResult<IReadOnlyList<NetplayBoardRow>>(
            [.. Enumerable.Range(1, 23).Select(i => new NetplayBoardRow(i, $"P{i}", 100 - i, 1, Yoshi, i == 12))]);
        OpenLeaderboard();
        Assert.Equal(["board gp"], _room.Asked);
        Assert.Equal((1, 10), PlacesShown());
        Press(Keys.Left);
        Assert.Equal((1, 10), PlacesShown());
        Press(Keys.Right);
        Assert.Equal((11, 20), PlacesShown());
        Press(Keys.Right, Keys.Right, Keys.A);
        Assert.Equal((21, 23), PlacesShown());
        Press(Keys.B);
        Assert.Equal(1, Menu().Cursor); // still on LEADERBOARD
    }

    [Fact]
    public void AnEmptyOrMissingLeaderboardSaysSo()
    {
        OpenLeaderboard();
        Assert.Equal("NO SCORES YET.", Shown<LeaderboardMessageView>().Line);
        Press(Keys.B);
        _room.Board = Task.FromException<IReadOnlyList<NetplayBoardRow>>(new InvalidOperationException("no server"));
        Press(Keys.A);
        Press(default(Keys));
        Assert.Equal("COULDN'T GET THE SCORES.", Shown<LeaderboardMessageView>().Line);
        Press(Keys.A);
        Assert.Equal(["RACE", "LEADERBOARD"], Menu().Choices);
    }

    [Fact]
    public void TheServersNameShowsWherePublicRacesAndTheirScoresAre()
    {
        _room.ServerName = "Rainbow Road Club";
        _flow.Open();
        Assert.Equal("Rainbow Road Club", Menu().Server);
        Press(Keys.A);
        Assert.Equal("Rainbow Road Club", Menu().Server);
        Press(Keys.A, Keys.Down, Keys.A);
        Press(default(Keys));
        Assert.Equal("Rainbow Road Club", Shown<LeaderboardMessageView>().Server);

        // Private races are on ADMG-101's server, whichever the player chose
        Press(Keys.B, Keys.B, Keys.B, Keys.Down, Keys.A);
        Assert.Equal(["MARIO GP", "VS", "BATTLE"], Menu().Choices);
        Assert.Equal("", Menu().Server);
        Press(Keys.B);
        Assert.Equal(["PUBLIC", "PRIVATE"], Menu().Choices);
        Assert.Equal("Rainbow Road Club", Menu().Server);
    }

    [Fact]
    public void ALeaderboardThatArrivesLateTakesNobodyOutOfWhereTheyWent()
    {
        var late = new TaskCompletionSource<IReadOnlyList<NetplayBoardRow>>();
        _room.Board = late.Task;
        OpenLeaderboard();
        Press(Keys.A);
        Assert.Equal(["board gp"], _room.Asked); // one request, however often it is pressed
        Assert.Equal(["RACE", "LEADERBOARD"], Menu().Choices);
        _room.Become(InRoom(NetplayPhase.Gathering)); // a friend's room
        late.SetResult([]);
        Press(default(Keys));
        Assert.Equal(OnlineStep.RacerScreen, _flow.Step);
    }

    [Theory]
    [InlineData(NetplayLeaving.Free, 0, null)]
    [InlineData(NetplayLeaving.Warning, 0, "YOU'LL GET A WARNING.")]
    [InlineData(NetplayLeaving.Points, 10, "YOU'LL LOSE 10 POINTS.")]
    [InlineData(NetplayLeaving.Points, 1, "YOU'LL LOSE 1 POINT.")]
    public void LeavingACupSaysWhatItCosts(NetplayLeaving leaving, int points, string? cost)
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Countdown) with { Mode = "gp", SetLength = 4, SetRound = 1, Season = new(leaving, points, null) });
        Press(Keys.Start);
        Assert.Equal(new LeaveView("LEAVE THE CUP?", cost, false), Shown<LeaveView>());
    }

    [Theory]
    [InlineData(NetplayLeaving.Free, 0, null)]
    [InlineData(NetplayLeaving.Warning, 0, "YOU GOT A WARNING.")]
    [InlineData(NetplayLeaving.Points, 10, "YOU LOST 10 POINTS.")]
    public void APlayerTakenOutIsToldWhatItCost(NetplayLeaving leaving, int points, string? cost)
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Round));
        _room.Become(Gone(NetplayEnd.RemovedIdle) with { Season = new(leaving, points, null) });
        string[] lines = ["YOU WERE TAKEN OUT FOR", "NOT RACING."];
        Assert.Equal(cost is null ? lines : [.. lines, cost], Shown<MessageView>().Lines);
    }

    [Fact]
    public void TheSeasonPointsFollowTheTrophiesAndEndThemInTime()
    {
        FindVs();
        var result = new NetplayResult(1, 8, 4, 30);
        NetplayState rest = InRoom(NetplayPhase.Countdown) with { Mode = "gp", SetLength = 4, SetRound = 4, SecondsLeft = 56 };
        _room.Become(rest with { Season = new(NetplayLeaving.Free, 0, result) });
        Assert.Empty(_flow.Views(Backdrop.Race, _now));
        Assert.Empty(_flow.Views(Backdrop.Scene, _now));
        Assert.False(_flow.WaitsForScene(_now + 47_000));
        Assert.True(_flow.WaitsForScene(_now + 48_000));
        Assert.Equal(new SeasonView(result), Shown<SeasonView>());

        // A cup that doesn't count has nothing to end the trophies for
        _room.Become(rest with { Season = new(NetplayLeaving.Free, 0, null) });
        Assert.Empty(_flow.Views(Backdrop.Scene, _now));
        Assert.False(_flow.WaitsForScene(_now + 55_000));
        Assert.Equal(["WAITING FOR THE NEXT", "RACE."], Shown<WaitingView>().Lines);
    }

    [Fact]
    public void ACupCountsDownToItsNextRaceOnTheStandings()
    {
        _flow.Open();
        Press(Keys.A, Keys.A, Keys.A);
        _flow.RacerPicked(Yoshi);
        NetplayState state = InRoom(NetplayPhase.Countdown) with { Mode = "gp", SetLength = 4, SetRound = 1 };
        _room.Become(state);
        Assert.Equal(new NextRaceView(20), Shown<NextRaceView>(Backdrop.Standings));
        Assert.Empty(_flow.Views(Backdrop.Race, _now));
        Press(Keys.Start);
        Assert.Equal("LEAVE THE CUP?", Shown<LeaveView>(Backdrop.Standings).Question);
    }

    [Fact]
    public void TheRestAfterACupIsNoCountdownToARace()
    {
        _flow.Open();
        Press(Keys.A, Keys.A, Keys.A);
        _flow.RacerPicked(Yoshi);
        _room.Become(InRoom(NetplayPhase.Countdown) with { Mode = "gp", SetLength = 4, SetRound = 4 });
        Assert.Empty(_flow.Views(Backdrop.Standings, _now));
        Assert.Empty(_flow.Views(Backdrop.Scene, _now));
        Assert.Equal(["WAITING FOR THE NEXT", "RACE."], Shown<WaitingView>().Lines);
    }

    [Fact]
    public void NothingCoversTheTrophies()
    {
        FindVs();
        _room.Become(InRoom(NetplayPhase.Picking));
        Assert.Empty(_flow.Views(Backdrop.Scene, _now));
        Assert.True(Shown<VoteView>(Backdrop.Race).OverRace);
    }

    [Fact]
    public void TheRacerIsSentAgainUntilTheRoomHasIt()
    {
        FindVs();
        _room.Asked.Clear();
        _room.Become(InRoom(NetplayPhase.Picking));
        Assert.Equal(["racer 7"], _room.Asked);
        _room.Become(InRoom(NetplayPhase.Picking) with
        {
            Players = [new("me", "me", true, Yoshi, null), new("other", "other", false, Peach, null)],
        });
        Assert.Single(_room.Asked);
    }

    [Theory]
    [InlineData("gp", 10)]
    [InlineData("vs", 40)]
    [InlineData("battle", 4)]
    public void ABallotOffersThreeDifferentThingsAndRandom(string mode, int count)
    {
        var seen = new HashSet<int>();
        for (uint seed = 0; seed < 2000; seed++)
        {
            Ballot ballot = new(mode, seed);
            Assert.Equal(4, ballot.Values.Distinct().Count());
            Assert.Equal(Ballot.Random, ballot.Values[3]);
            Assert.All(ballot.Values.Take(3), value => Assert.InRange(value, 0, count - 1));
            Assert.Equal(ballot.Values, new Ballot(mode, seed).Values);
            // Two cards that look alike in the strip couldn't be told apart
            Assert.Equal(4, ballot.Cards.Distinct().Count());
            Assert.Equal(mode == "gp" ? 4 : 1, ballot.Cards.Select(c => c.NameText).Distinct().Count(n => n.Length > 0));
            seen.UnionWith(ballot.Values.Take(3));
        }
        Assert.Equal(count, seen.Count);
    }

    [Fact]
    public void TheLeaveBoxStartsOnStayAndKeepsAChoiceToLeave()
    {
        LeaveBox box = new();
        Assert.Null(box.Press(Keys.A | Keys.Right));
        Assert.False(box.TakesKeys);
        Assert.Equal(MenuSound.Confirm, box.Press(Keys.Start));
        Assert.Equal(MenuSound.Move, box.Press(Keys.Right));
        Assert.Equal(MenuSound.Back, box.Press(Keys.B));
        box.Press(Keys.Start);
        Assert.False(box.OnLeave);
        box.Press(Keys.Right);
        box.Press(Keys.A);
        Assert.Equal((true, false, true), (box.Left, box.IsOpen, box.TakesKeys));
        Assert.Null(box.Press(Keys.Start));
        Assert.True(box.Left);
    }

    private static NetplayState InRoom(NetplayPhase phase, int members = 2) => NetplayState.None with
    {
        Phase = phase,
        SecondsLeft = 20,
        Seed = 7,
        Mode = "vs",
        MySeat = phase == NetplayPhase.Round ? 0 : -1,
        Roster = phase == NetplayPhase.Round ? [new(0, "me", "me"), new(1, "other", "other")] : [],
        Members = members,
        Players = [.. Enumerable.Range(0, members).Select(i => new NetplayPlayer(i == 0 ? "me" : $"p{i}", $"p{i}", i == 0, null, null))],
    };

    private static NetplayState Gone(NetplayEnd end) => NetplayState.None with { End = end };

    private void FindVs()
    {
        _flow.Open();
        Press(Keys.A, Keys.Down, Keys.A);
        _flow.RacerPicked(Yoshi);
    }

    private void OpenLeaderboard()
    {
        _flow.Open();
        Press(Keys.A, Keys.A, Keys.Down, Keys.A);
        Press(default(Keys)); // the scores are taken on the frame after
    }

    private (int First, int Last) PlacesShown()
    {
        NetplayBoardRow[] rows = Shown<LeaderboardView>().Rows;
        return (rows[0].Place, rows[^1].Place);
    }

    private void Press(params Keys[] keys)
    {
        foreach (Keys key in keys)
        {
            _flow.Press(key, inRound: false);
        }
    }

    private MenuView Menu() => Shown<MenuView>();

    private T Shown<T>(Backdrop behind = Backdrop.Menus) => Assert.IsType<T>(_flow.Views(behind, _now)[^1]);

    private string[] Votes() => [.. _room.Asked.Where(a => a.StartsWith("pick", StringComparison.Ordinal))];
}
