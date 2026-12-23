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
}
