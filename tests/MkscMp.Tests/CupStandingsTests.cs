namespace MkscMp.Tests;

public sealed class CupStandingsTests
{
    [Fact]
    public void MorePointsComeFirstWhateverTheSeat()
    {
        // Kart 0 is seat 1's and kart 1 is seat 0's
        Assert.Equal([1, 3], CupStandings.Places([(12, true), (30, true), (20, false)], [1, 0, -1], 2)!);
    }

    [Fact]
    public void AmongEqualsPlayersComeFirstAndThenTheLowerKart()
    {
        Assert.Equal([2, 3], CupStandings.Places([(9, false), (9, true), (9, true), (20, false)], [-1, 0, 1, -1], 2)!);
    }

    [Fact]
    public void AKartThatIsNotThereTakesNoPlace()
    {
        Assert.Equal([1, 2], CupStandings.Places([(5, true), (4, true), null, null], [0, 1, -1, -1], 2)!);
    }

    [Fact]
    public void ASeatWithoutAKartGivesNoPlacesAtAll()
    {
        Assert.Null(CupStandings.Places([(5, true), (4, true)], [0, 1], 3));
    }
}
