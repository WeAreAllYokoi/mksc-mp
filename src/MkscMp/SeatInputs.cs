namespace MkscMp;

/// <summary>
/// Tracks each seat's previous GBA buttons so newly pressed bits are only raised on edge transitions.
/// </summary>
internal sealed class SeatInputs
{
    public const int Seats = 8;
    public const int InputBytes = 2;

    private readonly ushort[] _previous = new ushort[Seats];

    public void Reset() => Array.Clear(_previous);

    public void Update(ReadOnlySpan<byte> inputs, int seats, Span<ushort> controls)
    {
        if ((uint)seats > Seats)
        {
            throw new ArgumentOutOfRangeException(nameof(seats), seats, $"Seat count must be between 0 and {Seats}.");
        }
        if (inputs.Length < seats * InputBytes)
        {
            throw new ArgumentException($"Expected at least {seats * InputBytes} input bytes.", nameof(inputs));
        }
        if (controls.Length < Seats)
        {
            throw new ArgumentException($"Expected at least {Seats} control slots.", nameof(controls));
        }

        for (int seat = 0; seat < seats; seat++)
        {
            ushort held = (ushort)((inputs[seat * 2] | (inputs[seat * 2 + 1] << 8)) & 0x3FF);
            ushort pressed = (ushort)(held & ~_previous[seat]);
            controls[seat] = Controls.ToControl(held, pressed);
            _previous[seat] = held;
        }

        for (int seat = seats; seat < Seats; seat++)
        {
            controls[seat] = 0;
            _previous[seat] = 0;
        }
    }
}
