using MkscMp.Online;

namespace MkscMp;

/// <summary>
/// Turns each seat's GBA buttons into the game's controls: newly pressed ones count once, and while a player is asked
/// whether to leave, their buttons answer that and drive nothing, on every PC alike.
/// </summary>
internal sealed class SeatInputs
{
    public const int Seats = 8;
    public const int InputBytes = 2;

    private readonly ushort[] _previous = new ushort[Seats];

    private readonly LeaveBox[] _leave = [.. Enumerable.Range(0, Seats).Select(_ => new LeaveBox())];
    private readonly MenuSound?[] _sounds = new MenuSound?[Seats];

    /// <summary>The question to leave as a seat's player sees it.</summary>
    public LeaveBox LeaveOf(int seat) => _leave[seat];

    /// <summary>The sound a seat's last buttons made in the question, if any.</summary>
    public MenuSound? SoundOf(int seat) => _sounds[seat];

    public void Reset()
    {
        Array.Clear(_previous);
        Array.Clear(_sounds);
        foreach (LeaveBox box in _leave)
        {
            box.Reset();
        }
    }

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
            bool asked = _leave[seat].TakesKeys;
            _sounds[seat] = _leave[seat].Press((Keys)pressed);
            controls[seat] = asked || _leave[seat].TakesKeys ? (ushort)0 : Controls.ToControl(held, pressed);
            _previous[seat] = held;
        }

        for (int seat = seats; seat < Seats; seat++)
        {
            controls[seat] = 0;
            _previous[seat] = 0;
            _sounds[seat] = null;
        }
    }
}
