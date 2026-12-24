namespace MkscMp;

/// <summary>
/// Decides when racers still on the road are finished where they stand: 10 seconds after the first racer finishes, or
/// when the race has run so long that the room is about to end the round itself.
/// </summary>
internal sealed class RaceEnd
{
    public const long CutoffFrames = 600;

    /// <summary>
    /// 12 minutes at full speed. A room's limit is 15 minutes of real time by default and reaches each PC at its own moment,
    /// so this leaves room for a game that runs slow: the race then ends on the same round frame on every PC.
    /// </summary>
    public const long LimitFrames = 12 * 60 * 60;

    public long FirstFinishFrame { get; private set; } = -1;

    public void Reset() => FirstFinishFrame = -1;

    /// <summary>The seconds left to finish on a round frame, or null while nobody has finished or once it is over.</summary>
    public int? SecondsLeft(long frame)
    {
        const int FramesPerSecond = 60;
        long left = FirstFinishFrame + CutoffFrames - frame;
        return FirstFinishFrame >= 0 && frame >= 0 && left > 0 ? (int)((left + FramesPerSecond - 1) / FramesPerSecond) : null;
    }

    /// <summary>
    /// The kart that wins a Battle ended on time: the most balloons, then the better rank, then the lower kart number.
    /// </summary>
    public static int BattleLeader(ReadOnlySpan<byte> balloons, ReadOnlySpan<ushort> ranks)
    {
        int leader = 0;
        for (int kart = 1; kart < balloons.Length; kart++)
        {
            if (balloons[kart] > balloons[leader]
                || (balloons[kart] == balloons[leader] && balloons[kart] > 0 && ranks[kart] < ranks[leader]))
            {
                leader = kart;
            }
        }
        return leader;
    }

    public bool ShouldFinishRest(long frame, bool anyFinished)
    {
        if (FirstFinishFrame < 0 && anyFinished)
        {
            FirstFinishFrame = frame;
        }
        return frame >= LimitFrames || (FirstFinishFrame >= 0 && frame - FirstFinishFrame >= CutoffFrames);
    }
}
