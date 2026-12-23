using System.Text.Json;
using ADMG101.ModApi.Netplay;

namespace MkscMp;

/// <summary>
/// The race a room's round plays, worked out from the room's state alone, so every PC sets up the same one.
/// </summary>
/// <param name="Mode">The game's mode flags: <see cref="Game.GrandPrixRace"/>, <see cref="Game.VsRace"/> or
/// <see cref="Game.BattleRace"/>.</param>
/// <param name="EngineClass">The game's class: 0 for 50cc, 1 for 100cc, 2 for 150cc.</param>
/// <param name="CourseIndex">The course's place in its table: cup x 4 + race, or the arena.</param>
/// <param name="ExtraCourses">Whether the course is one of the Super NES courses, which have a table of their own.</param>
/// <param name="ContinuesCup">Whether this is a cup's second to fourth race, which the game sets up itself.</param>
/// <param name="LastOfSet">Whether the room votes after this race.</param>
internal sealed record RaceSpec(
    ushort Mode,
    byte EngineClass,
    int CourseIndex,
    bool ExtraCourses,
    bool ContinuesCup,
    bool LastOfSet)
{
    public const string GrandPrixMode = "gp";
    public const string VsMode = "vs";
    public const string BattleMode = "battle";
    public const int RacesPerCup = 4;
    public const int Cups = 10;
    public const int Courses = 40;
    public const int Arenas = 4;

    private const int CoursesPerTable = 20;
    private const byte Class150 = 2;

    /// <summary>How many rounds make a set in a mode: a cup's four races, or one race.</summary>
    public static int SetLength(string mode) => mode == GrandPrixMode ? RacesPerCup : 1;

    /// <summary>
    /// The race of the room's round. The room's draw is a cup in Grand Prix, a course in VS and an arena in Battle; with
    /// no votes to draw from, or one out of range, the round's seed picks.
    /// </summary>
    public static RaceSpec From(NetplayState room)
    {
        bool last = room.SetRound >= room.SetLength;
        switch (room.Mode)
        {
            case GrandPrixMode:
                int cup = Choose(room, Cups);
                return new(
                    Game.GrandPrixRace, ClassOf(room.Settings), cup * RacesPerCup % CoursesPerTable,
                    cup * RacesPerCup >= CoursesPerTable, room.SetRound > 1, last);
            case VsMode:
                int course = Choose(room, Courses);
                return new(
                    Game.VsRace, ClassOf(room.Settings), course % CoursesPerTable, course >= CoursesPerTable, false, last);
            case BattleMode:
                return new(Game.BattleRace, ClassOf(room.Settings), Choose(room, Arenas), false, false, last);
            default:
                throw new InvalidOperationException($"The room's mode '{room.Mode}' isn't one this plugin plays.");
        }
    }

    /// <summary>
    /// The computer racers for the seats no player took: racers nobody picked, in an order the seed gives.
    /// </summary>
    public static uint[] ComputerRacers(IReadOnlyCollection<uint> humans, int count, uint seed)
    {
        uint[] order = [0, 1, 2, 3, 4, 5, 6, 7];
        for (int i = order.Length - 1; i > 0; i--)
        {
            seed = seed * 1103515245 + 12345;
            int other = (int)((seed >> 16) % (uint)(i + 1));
            (order[i], order[other]) = (order[other], order[i]);
        }
        return [.. order.Where(r => !humans.Contains(r)).Take(count)];
    }

    private static int Choose(NetplayState room, int count) =>
        room.Drawn is { } drawn && drawn >= 0 && drawn < count ? drawn : (int)(room.Seed % (uint)count);

    // Public rooms are 150cc; a private room's settings can say "cc": 50 or 100
    private static byte ClassOf(string settings)
    {
        if (string.IsNullOrWhiteSpace(settings))
        {
            return Class150;
        }
        try
        {
            using JsonDocument json = JsonDocument.Parse(settings);
            if (json.RootElement.ValueKind != JsonValueKind.Object
                || !json.RootElement.TryGetProperty("cc", out JsonElement cc)
                || cc.ValueKind != JsonValueKind.Number
                || !cc.TryGetInt32(out int value))
            {
                return Class150;
            }
            return value switch { 50 => 0, 100 => 1, _ => Class150 };
        }
        catch (JsonException)
        {
            return Class150;
        }
    }
}
