namespace MkscMp.Online;

/// <summary>The GBA's buttons, as the online screens read them.</summary>
[Flags]
internal enum Keys : ushort
{
    None = 0,
    A = 0x1,
    B = 0x2,
    Start = 0x8,
    Right = 0x10,
    Left = 0x20,
    Up = 0x40,
    Down = 0x80,
}
