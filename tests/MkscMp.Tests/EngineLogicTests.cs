using MkscMp.Online;
using ADMG101.ModApi.Netplay;

namespace MkscMp.Tests;

public sealed class EngineLogicTests
{
    [Fact]
    public void Controls_ZeroProducesZero()
    {
        Assert.Equal(0, Controls.ToControl(0, 0));
    }

    [Fact]
    public void Controls_HeldCombinationMapsExpectedBits()
    {
        ushort actual = Controls.ToControl(held: 0x001 | 0x010 | 0x100, pressed: 0);
        Assert.Equal((ushort)(0x8000 | 0x0100 | 0x0010), actual);
    }

    [Fact]
    public void Controls_PressedStartIsIgnoredAndLMaps()
    {
        ushort actual = Controls.ToControl(held: 0, pressed: 0x008 | 0x200);
        Assert.Equal((ushort)0x0080, actual);
    }

    [Fact]
    public void Controls_HeldAndPressedLMapsBothBits()
    {
        ushort actual = Controls.ToControl(held: 0x200, pressed: 0x200);
        Assert.Equal((ushort)(0x0040 | 0x0080), actual);
    }

    [Theory]
    [InlineData((ushort)0x001, (ushort)0x8000)]
    [InlineData((ushort)0x002, (ushort)0x4000)]
    [InlineData((ushort)0x010, (ushort)0x0100)]
    [InlineData((ushort)0x020, (ushort)0x0200)]
    [InlineData((ushort)0x040, (ushort)0x0800)]
    [InlineData((ushort)0x080, (ushort)0x0400)]
    [InlineData((ushort)0x100, (ushort)0x0010)]
    [InlineData((ushort)0x200, (ushort)0x0040)]
    public void Controls_EachHeldBitMapsAlone(ushort heldBit, ushort expected)
    {
        Assert.Equal(expected, Controls.ToControl(heldBit, 0));
    }

    [Fact]
    public void SeatInputs_HeldAAndEdgePressedSelect()
    {
        var seatInputs = new SeatInputs();
        var controls = new ushort[SeatInputs.Seats];

        byte[] frame1 = [0x01, 0x00, 0x00, 0x00]; // seat 0: A, seat 1: none
        seatInputs.Update(frame1, 2, controls);
        Assert.Equal(0x8000, controls[0]);
        Assert.Equal(0, controls[1]);

        byte[] frame2 = [0x05, 0x00, 0x00, 0x00]; // seat 0: A + SELECT newly pressed
        seatInputs.Update(frame2, 2, controls);
        Assert.Equal((ushort)(0x8000 | 0x2000), controls[0]);

        seatInputs.Update(frame2, 2, controls); // seat 0: A + SELECT still held, not newly pressed
        Assert.Equal(0x8000, controls[0]);
    }

    [Fact]
    public void SeatInputs_UnusedSeatsClearedToZero()
    {
        var seatInputs = new SeatInputs();
        var controls = new ushort[SeatInputs.Seats];
        Array.Fill(controls, (ushort)0xFFFF);

        byte[] input = [0x01, 0x00];
        seatInputs.Update(input, 1, controls);

        Assert.Equal(0x8000, controls[0]);
        for (int seat = 1; seat < SeatInputs.Seats; seat++)
        {
            Assert.Equal(0, controls[seat]);
        }
    }

    [Fact]
    public void SeatInputs_ShortInputThrowsArgumentException()
    {
        var seatInputs = new SeatInputs();
        var controls = new ushort[SeatInputs.Seats];
        byte[] shortInput = [0x01, 0x00, 0x02];

        Assert.Throws<ArgumentException>(() => seatInputs.Update(shortInput, 2, controls));
    }

    [Fact]
    public void RaceEnd_NoFinishNeverTriggersCutoff()
    {
        var raceEnd = new RaceEnd();
        Assert.False(raceEnd.ShouldFinishRest(0, false));
        Assert.False(raceEnd.ShouldFinishRest(10000, false));
        Assert.Equal(-1, raceEnd.FirstFinishFrame);
    }

    [Fact]
    public void RaceEnd_TriggersAfterCutoffAndResetClears()
    {
        var raceEnd = new RaceEnd();
        Assert.False(raceEnd.ShouldFinishRest(100, true));
        Assert.Equal(100, raceEnd.FirstFinishFrame);
        Assert.False(raceEnd.ShouldFinishRest(100 + RaceEnd.CutoffFrames - 1, false));
        Assert.True(raceEnd.ShouldFinishRest(100 + RaceEnd.CutoffFrames, false));

        raceEnd.Reset();
        Assert.Equal(-1, raceEnd.FirstFinishFrame);
        Assert.False(raceEnd.ShouldFinishRest(100 + RaceEnd.CutoffFrames, false));
    }

    [Fact]
    public void RaceEnd_EndsARaceNobodyFinishesBeforeTheRoomDoes()
    {
        var raceEnd = new RaceEnd();
        Assert.False(raceEnd.ShouldFinishRest(RaceEnd.LimitFrames - 1, false));
        Assert.True(raceEnd.ShouldFinishRest(RaceEnd.LimitFrames, false));
        Assert.Equal(-1, raceEnd.FirstFinishFrame);
    }

    [Fact]
    public void RaceEnd_OutsideARoundNothingIsCutOff()
    {
        var raceEnd = new RaceEnd();
        Assert.False(raceEnd.ShouldFinishRest(100, true));
        Assert.False(raceEnd.ShouldFinishRest(-1, true));
    }

    [Theory]
    [InlineData(new byte[] { 1, 3, 2, 0 }, new ushort[] { 4, 0, 2, 6 }, 1)]
    [InlineData(new byte[] { 2, 2, 2, 0 }, new ushort[] { 4, 2, 0, 6 }, 2)]
    [InlineData(new byte[] { 0, 0, 1, 1 }, new ushort[] { 0, 0, 2, 2 }, 2)]
    public void RaceEnd_TheBattleGoesToTheMostBalloonsThenTheBetterRank(byte[] balloons, ushort[] ranks, int expected) =>
        Assert.Equal(expected, RaceEnd.BattleLeader(balloons, ranks));

    [Fact]
    public void StateHash_EmptyAndSingleByteMatchFnv1a64()
    {
        Assert.Equal(14695981039346656037UL, StateHash.Fnv1a([]));
        Assert.Equal(0xAF63DC4C8601EC8CUL, StateHash.Fnv1a("a"u8));
    }

    [Fact]
    public void PostRace_AfterStepReplacesRetryOnlyFromDecide()
    {
        Assert.Equal(Game.PostRaceResults, PostRace.AfterStep(Game.PostRaceDecide, Game.PostRaceRetry));
        Assert.Equal(Game.PostRaceResults, PostRace.AfterStep(Game.PostRaceDecide, Game.PostRaceResults));
        Assert.Equal(Game.PostRaceRetry, PostRace.AfterStep(0x1A, Game.PostRaceRetry));
        Assert.Equal(Game.PostRaceWaitForNext, PostRace.AfterStep(Game.PostRaceWaitForNext, Game.PostRaceWaitForNext));
    }

    [Fact]
    public void PostRace_BoardsDoneWaitsForTheLastPlayer()
    {
        const uint done = PostRace.BoardFrames + 1;
        Assert.True(PostRace.BoardsDone([done, done, done, done, done, done, done, done]));
        Assert.False(PostRace.BoardsDone([done, done, done, done, done, done, done, PostRace.BoardFrames]));
        Assert.False(PostRace.BoardsDone([0, done]));
    }

    [Fact]
    public void PostRace_AnotherRoomStartsItsRoundsAgainOrHasNoSeatYet()
    {
        NetplayState racing = NetplayState.None with { Phase = NetplayPhase.Round, Round = 2, MySeat = 0 };
        Assert.False(PostRace.IsOtherRoom(racing, 2));
        Assert.False(PostRace.IsOtherRoom(racing with { Round = 3 }, 2));
        Assert.False(PostRace.IsOtherRoom(racing with { Phase = NetplayPhase.Picking, MySeat = -1 }, 2));
        Assert.True(PostRace.IsOtherRoom(racing with { Phase = NetplayPhase.Gathering, Round = 0, MySeat = -1 }, 2));
        Assert.True(PostRace.IsOtherRoom(racing with { Round = 5, MySeat = -1 }, 2));
        Assert.False(PostRace.IsOtherRoom(NetplayState.None with { Phase = NetplayPhase.Gathering }, -1));
    }

    [Fact]
    public void PostRace_NextRoundStartedRequiresRoundPhaseAndDifferentRound()
    {
        Assert.True(PostRace.NextRoundStarted(NetplayPhase.Round, 2, 1));
        Assert.False(PostRace.NextRoundStarted(NetplayPhase.Round, 1, 1));
        Assert.False(PostRace.NextRoundStarted(NetplayPhase.Picking, 2, 1));
        Assert.False(PostRace.NextRoundStarted(NetplayPhase.Countdown, 2, 1));
    }

    [Theory]
    [InlineData(0u, 0)]
    [InlineData(3u, 6)]
    [InlineData(7u, 2)]
    [InlineData(8u, null)]
    [InlineData(uint.MaxValue, null)]
    public void MenuRacer_MapsTheScreensNumbers(uint menuNumber, int? racer) => Assert.Equal(racer, MenuRacer.From(menuNumber));

    [Fact]
    public void SeatInputs_TheQuestionToLeaveTakesThatSeatsButtonsOnly()
    {
        const byte Start = 0x08, Accelerate = 0x01, SteerRight = 0x10;
        var inputs = new SeatInputs();
        ushort[] controls = new ushort[SeatInputs.Seats];
        void Step(byte mine, byte other) => inputs.Update([mine, 0, other, 0], 2, controls);

        Step(Accelerate, Accelerate);
        Assert.Equal((0x8000, 0x8000), (controls[0], controls[1]));
        Step(Accelerate | Start, Accelerate);
        Assert.Equal((0, 0x8000), (controls[0], controls[1]));
        Assert.Equal(MenuSound.Confirm, inputs.SoundOf(0));
        Assert.Null(inputs.SoundOf(1));
        // Holding the accelerator answers nothing, and the kart coasts
        Step(Accelerate, Accelerate);
        Assert.True(inputs.LeaveOf(0).IsOpen);
        Assert.Equal(0, controls[0]);
        Step(0, 0);
        Step(SteerRight, SteerRight);
        Assert.Equal((0, 0x0100), (controls[0], controls[1]));
        Step(Accelerate, 0);
        Assert.True(inputs.LeaveOf(0).Left);
        Assert.False(inputs.LeaveOf(1).TakesKeys);
        inputs.Reset();
        Assert.False(inputs.LeaveOf(0).TakesKeys);
    }

    [Fact]
    public void RaceEnd_CountsDownTheLastTenSeconds()
    {
        var end = new RaceEnd();
        Assert.Null(end.SecondsLeft(100));
        end.ShouldFinishRest(100, true);
        Assert.Equal(10, end.SecondsLeft(100));
        Assert.Equal(10, end.SecondsLeft(159));
        Assert.Equal(9, end.SecondsLeft(160));
        Assert.Equal(1, end.SecondsLeft(699));
        Assert.Null(end.SecondsLeft(700));
        Assert.Null(end.SecondsLeft(-1));
    }

    [Fact]
    public void MapKartsToRoster_LeaverGetsMinusOneAndRemainingKeepTheirKarts()
    {
        string[] cupUsers = ["alice", "bob", "carol"];
        NetplaySeat[] roster =
        [
            new(0, "alice", "Alice", 0),
            new(1, "carol", "Carol", 2),
        ];
        int[] seatOfKart = new int[SeatInputs.Seats];

        Engine.MapKartsToRoster(cupUsers, roster, seatOfKart);

        Assert.Equal(0, seatOfKart[0]);
        Assert.Equal(-1, seatOfKart[1]);
        Assert.Equal(1, seatOfKart[2]);
        for (int kart = 3; kart < SeatInputs.Seats; kart++)
        {
            Assert.Equal(-1, seatOfKart[kart]);
        }

        Assert.Equal(0, Engine.FindKartOfSeat(seatOfKart, cupUsers.Length, 0));
        Assert.Equal(2, Engine.FindKartOfSeat(seatOfKart, cupUsers.Length, 1));
        Assert.Equal(-1, Engine.FindKartOfSeat(seatOfKart, cupUsers.Length, -1));
    }

    [Fact]
    public void MapKartsToRoster_MidCupJoinerHasNoKart()
    {
        string[] cupUsers = ["alice", "bob"];
        NetplaySeat[] roster =
        [
            new(0, "alice", "Alice", 0),
            new(1, "bob", "Bob", 1),
            new(2, "dave", "Dave", 3),
        ];
        int[] seatOfKart = new int[SeatInputs.Seats];

        Engine.MapKartsToRoster(cupUsers, roster, seatOfKart);

        Assert.Equal(0, seatOfKart[0]);
        Assert.Equal(1, seatOfKart[1]);
        Assert.Equal(-1, Engine.FindKartOfSeat(seatOfKart, cupUsers.Length, 2));
    }

    [Fact]
    public void TheRestAfterACupIsLongerOnlyWhenPointsFollow()
    {
        Assert.Equal(48, PostRace.CupRest(null));
        Assert.Equal(48, PostRace.CupRest(new NetplaySeason(NetplayLeaving.Free, 0, null)));
        Assert.Equal(56, PostRace.CupRest(new NetplaySeason(NetplayLeaving.Warning, 0, null)));
        Assert.Equal(56, PostRace.CupRest(new NetplaySeason(NetplayLeaving.Points, 10, null)));
    }
}
