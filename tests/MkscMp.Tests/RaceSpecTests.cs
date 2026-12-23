using ADMG101.ModApi.Netplay;

namespace MkscMp.Tests;

public sealed class RaceSpecTests
{
    private static NetplayState Room(
        string mode, int? drawn, uint seed = 0, int setRound = 1, string settings = "{}") =>
        NetplayState.None with
        {
            Phase = NetplayPhase.Round,
            Mode = mode,
            Drawn = drawn,
            Seed = seed,
            Settings = settings,
            SetRound = setRound,
            SetLength = RaceSpec.SetLength(mode),
        };

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(4, 16, false)]
    [InlineData(5, 0, true)]
    [InlineData(9, 16, true)]
    public void GrandPrixStartsAtTheDrawnCupsFirstCourse(int cup, int course, bool extra)
    {
        RaceSpec spec = RaceSpec.From(Room("gp", cup));
        Assert.Equal(Game.GrandPrixRace, spec.Mode);
        Assert.Equal(course, spec.CourseIndex);
        Assert.Equal(extra, spec.ExtraCourses);
        Assert.Equal(2, spec.EngineClass);
        Assert.False(spec.ContinuesCup);
        Assert.False(spec.LastOfSet);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public void LaterCupRacesContinueTheCup(int race, bool last)
    {
        RaceSpec spec = RaceSpec.From(Room("gp", 1, setRound: race));
        Assert.True(spec.ContinuesCup);
        Assert.Equal(last, spec.LastOfSet);
    }

    [Theory]
    [InlineData(7, 7, false)]
    [InlineData(20, 0, true)]
    [InlineData(39, 19, true)]
    public void VsPlaysTheDrawnCourse(int drawn, int course, bool extra)
    {
        RaceSpec spec = RaceSpec.From(Room("vs", drawn));
        Assert.Equal(new RaceSpec(Game.VsRace, 2, course, extra, false, true), spec);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(40)]
    public void TheSeedPicksWhenNoVoteCan(int? drawn) =>
        Assert.Equal(5, RaceSpec.From(Room("vs", drawn, seed: 85)).CourseIndex);

    [Theory]
    [InlineData("", 2)]
    [InlineData("{}", 2)]
    [InlineData("{\"cc\":50}", 0)]
    [InlineData("{\"cc\":100}", 1)]
    [InlineData("{\"cc\":150}", 2)]
    [InlineData("{\"cc\":\"50\"}", 2)]
    [InlineData("not json", 2)]
    public void TheClassComesFromTheRoomsSettings(string settings, byte expected) =>
        Assert.Equal(expected, RaceSpec.From(Room("vs", 0, settings: settings)).EngineClass);

    [Fact]
    public void AnUnknownModeThrows() =>
        Assert.Throws<InvalidOperationException>(() => RaceSpec.From(Room("race", 0)));

    [Fact]
    public void ComputerRacersAreTheOnesNobodyPickedAndTheSameForOneSeed()
    {
        uint[] first = RaceSpec.ComputerRacers([0, 7], 6, 1234);
        Assert.Equal([1u, 2u, 3u, 4u, 5u, 6u], first.Order());
        Assert.Equal(first, RaceSpec.ComputerRacers([0, 7], 6, 1234));
    }

    [Fact]
    public void TwoPlayersOnOneRacerLeaveADifferentOneForEverySeat()
    {
        uint[] racers = RaceSpec.ComputerRacers([3, 3], 6, 99);
        Assert.Equal(6, racers.Distinct().Count());
        Assert.DoesNotContain(3u, racers);
    }
}
