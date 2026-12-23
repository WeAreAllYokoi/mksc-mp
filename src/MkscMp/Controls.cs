namespace MkscMp;

/// <summary>
/// Translates GBA held/pressed button masks into Super Circuit's internal control word.
/// </summary>
internal static class Controls
{
    private static readonly (ushort From, ushort To)[] HeldMap =
    [
        (0x001, 0x8000), // A
        (0x002, 0x4000), // B
        (0x010, 0x0100), // RIGHT
        (0x020, 0x0200), // LEFT
        (0x040, 0x0800), // UP
        (0x080, 0x0400), // DOWN
        (0x100, 0x0010), // R
        (0x200, 0x0040), // L
    ];

    // The game pauses on its own reading of START, which the engine clears, so START has no place here.
    private static readonly (ushort From, ushort To)[] PressedMap =
    [
        (0x004, 0x2000), // SELECT
        (0x100, 0x0004), // R
        (0x200, 0x0080), // L
    ];

    public static ushort ToControl(ushort held, ushort pressed) =>
        (ushort)(MapBits(held, HeldMap) | MapBits(pressed, PressedMap));

    private static ushort MapBits(ushort source, ReadOnlySpan<(ushort From, ushort To)> map)
    {
        ushort result = 0;
        foreach ((ushort from, ushort to) in map)
        {
            if ((source & from) != 0)
            {
                result |= to;
            }
        }
        return result;
    }
}
