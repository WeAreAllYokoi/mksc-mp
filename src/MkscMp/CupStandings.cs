namespace MkscMp;

/// <summary>
/// A cup's final standings. The players are placed as in the game's trophy scene, where nobody shares a place.
/// </summary>
internal static class CupStandings
{
    /// <summary>
    /// The place of each seat, from 1, or null when a seat has no kart. More points come first; between racers with the same, a
    /// player comes before a computer racer, and the lower kart before the higher. The game sets no such rule among computer
    /// racers, so theirs can differ from the trophy scene's.
    /// </summary>
    /// <param name="karts">Each kart's cup points and whether a player still drives it; null for a kart that isn't there.</param>
    /// <param name="seatOfKart">The seat of each kart's player, or -1.</param>
    /// <param name="seats">How many seats the round has.</param>
    public static int[]? Places(IReadOnlyList<(int Points, bool Human)?> karts, IReadOnlyList<int> seatOfKart, int seats)
    {
        var there = new List<(int Kart, int Points, bool Human)>();
        for (int kart = 0; kart < karts.Count; kart++)
        {
            if (karts[kart] is var (points, human))
            {
                there.Add((kart, points, human));
            }
        }
        int[] order =
        [
            .. there.OrderByDescending(one => one.Points).ThenByDescending(one => one.Human).ThenBy(one => one.Kart)
                .Select(one => one.Kart),
        ];
        var places = new int[seats];
        for (int i = 0; i < order.Length; i++)
        {
            int seat = seatOfKart[order[i]];
            if (seat >= 0 && seat < seats)
            {
                places[seat] = i + 1;
            }
        }
        return places.Contains(0) ? null : places;
    }
}
