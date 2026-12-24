namespace MkscMp;

/// <summary>Turns the character screen's numbers into the game's racer numbers.</summary>
internal static class MenuRacer
{
    private static readonly int[] RacerOfMenuNumber = [0, 1, 3, 6, 7, 4, 5, 2];

    /// <summary>The racer, or null for RANDOM and for a menu that has none yet.</summary>
    public static int? From(uint menuNumber) => menuNumber < RacerOfMenuNumber.Length ? RacerOfMenuNumber[menuNumber] : null;
}
