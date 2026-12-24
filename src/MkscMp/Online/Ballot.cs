using MkscMp.Screens;

namespace MkscMp.Online;

/// <summary>
/// What a room votes on: three different cups, courses or arenas and RANDOM. They come from the vote's seed, which is the
/// same on every PC, so everyone sees the same ones in the same places.
/// </summary>
internal sealed class Ballot
{
    /// <summary>The vote for RANDOM: no cup or course has this number, so the round's seed picks one.</summary>
    public const int Random = 65535;

    private const int Offered = 3;

    private static readonly string[] CupNames = ["MUSHROOM CUP", "FLOWER CUP", "LIGHTNING CUP", "STAR CUP", "SPECIAL CUP"];

    public Ballot(string mode, uint seed)
    {
        Title = mode == RaceSpec.GrandPrixMode ? "CHOOSE A CUP" : "CHOOSE A COURSE";
        int count = mode switch
        {
            RaceSpec.GrandPrixMode => RaceSpec.Cups,
            RaceSpec.BattleMode => RaceSpec.Arenas,
            _ => RaceSpec.Courses,
        };
        int[] all = [.. Enumerable.Range(0, count)];
        for (int i = 0; i < Offered; i++)
        {
            seed = seed * 1103515245 + 12345;
            int other = i + (int)((seed >> 16) % (uint)(count - i));
            (all[i], all[other]) = (all[other], all[i]);
        }
        Values = [.. all.Take(Offered), Random];
        Cards = [.. Values.Select(value => CardOf(mode, value))];
    }

    public string Title { get; }

    /// <summary>What a vote for each card sends the room.</summary>
    public IReadOnlyList<int> Values { get; }

    public IReadOnlyList<VoteCard> Cards { get; }

    /// <summary>The place of a vote's card, or null for something this ballot doesn't offer.</summary>
    public int? PlaceOf(int? value)
    {
        for (int i = 0; i < Values.Count; i++)
        {
            if (Values[i] == value)
            {
                return i;
            }
        }
        return null;
    }

    /// <summary>The card for a cup, course or arena, or for <see cref="Random"/>.</summary>
    public static VoteCard CardOf(string mode, int value)
    {
        if (value == Random)
        {
            return new(ArtLibrary.RandomCard, null, "RANDOM");
        }
        return mode switch
        {
            RaceSpec.BattleMode => new(ArtLibrary.ArenaName(value), ArtLibrary.ArenaLabel(value), ""),
            // A cup shows its first course
            RaceSpec.GrandPrixMode => new(ArtLibrary.CourseName(value * RaceSpec.RacesPerCup), null, CupName(value)),
            _ => new(ArtLibrary.CourseName(value), ArtLibrary.CourseLabel(value), ""),
        };
    }

    // The Super NES courses make a second set of the same five cups, which both can be in one vote
    private static string CupName(int cup) => (cup < CupNames.Length ? "" : "EXTRA ") + CupNames[cup % CupNames.Length];
}
