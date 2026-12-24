using ADMG101.ModApi.Netplay;

namespace MkscMp;

/// <summary>
/// Decides how the Grand Prix post-race flow runs in a room: no retry screen, and the next race waits for the
/// room's next round.
/// </summary>
internal static class PostRace
{
    /// <summary>Frames the game leaves the finish-order board up after a player finishes.</summary>
    public const uint BoardFrames = 0x21C;

    /// <summary>
    /// The seconds the room waits after a cup before it votes on the next one: the last standings and the trophy scene take
    /// about 40, and 6 more for a player on the podium.
    /// </summary>
    private const int CupRestSeconds = 48;

    /// <summary>How long the season points show after the trophies, before the vote.</summary>
    public const int SeasonPointsSeconds = 8;

    /// <summary>The seconds the room rests after a cup, from what leaving would cost just before the cup ends.</summary>
    public static int CupRest(NetplaySeason? season) =>
        // Leaving costs something only in a cup that gives points
        season is null or { Leaving: NetplayLeaving.Free } ? CupRestSeconds : CupRestSeconds + SeasonPointsSeconds;

    /// <summary>Whether every player finished long enough ago for the standings to replace the finish order.</summary>
    public static bool BoardsDone(ReadOnlySpan<uint> framesSinceFinish)
    {
        foreach (uint frames in framesSinceFinish)
        {
            if (frames <= BoardFrames)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// The state to keep after one step of the flow: the retry screen is replaced by the results, so every race
    /// counts.
    /// </summary>
    public static uint AfterStep(uint before, uint after)
    {
        if (before == Game.PostRaceDecide && after == Game.PostRaceRetry)
        {
            return Game.PostRaceResults;
        }
        return after;
    }

    /// <summary>Whether the room has started the round after the one this race belongs to.</summary>
    public static bool NextRoundStarted(NetplayPhase phase, int roomRound, int raceRound)
    {
        return phase == NetplayPhase.Round && roomRound != raceRound;
    }

    /// <summary>
    /// Whether the room isn't the one this game last raced in, as when a player joins a friend's private room during a public
    /// race. A new room counts its rounds from 1 again, and in one that is racing already the player has no seat yet.
    /// </summary>
    public static bool IsOtherRoom(NetplayState room, int raceRound)
    {
        return raceRound > 0 && (room.Round < raceRound || (room.Phase == NetplayPhase.Round && room.MySeat < 0));
    }
}
