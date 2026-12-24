using ADMG101.ModApi.Resources;

namespace MkscMp.Online;

/// <summary>
/// The title menu's ONLINE, put together from the letters of the game's own SINGLE PLAYER and GHOST EXCHANGE labels.
/// </summary>
internal static class TitleLabel
{
    /// <summary>Where the label goes in the sprites' video memory: the place of a link-play option the menu no longer has.</summary>
    public const uint Address = 0x06010000 + FirstTile * TileBytes;

    private const uint FirstTile = 0x360;
    private const uint TileBytes = 32;

    // The game's sheet with the title's labels, and where the two labels start in it
    private const int Sheet = 0xCC1F0;
    private const int SinglePlayer = 0x500;
    private const int GhostExchange = 0xD00;
    private const int SheetSprites = 3;

    // The label is three 32x16 sprites and a 16x16 one
    private const int Width = 112;
    private const int Height = 16;
    private const int Top = 2;
    private const int Bottom = 13;
    private const int Tiles = 28;
    private const int TileSize = 8;
    private const int SpriteTiles = 8;
    private const int SpriteColumns = 4;

    /// <summary>Each letter's first and last column in its label. Neighbours share the column of outline between them.</summary>
    private static readonly (int Label, int First, int Last)[] Letters =
    [
        (GhostExchange, 16, 22), // O
        (SinglePlayer, 18, 25), // N
        (SinglePlayer, 32, 38), // L
        (SinglePlayer, 15, 18), // I
        (SinglePlayer, 18, 25), // N
        (SinglePlayer, 38, 44), // E
    ];

    /// <summary>The label's tiles, as the game keeps them in video memory.</summary>
    public static byte[] Draw(ReadOnlySpan<byte> rom)
    {
        byte[] sheet = GbaGraphics.DecompressLz77(rom[Sheet..]);
        byte[] label = new byte[Tiles * TileBytes];
        int width = 1 + Letters.Sum(l => l.Last - l.First);
        int left = (Width - width) / 2, x = left;
        foreach ((int source, int first, int last) in Letters)
        {
            for (int column = first; column <= last; column++, x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    int color = Pixel(sheet, source, column, y);
                    if (color != 0)
                    {
                        Set(label, x, y, color);
                    }
                }
            }
            x--;
        }
        // The O came from the middle of a word, where the outline runs on; a word begins with round corners
        Set(label, left, Top, 0);
        Set(label, left, Bottom, 0);
        return label;
    }

    /// <summary>The color at a place in a label, which is a row of 32x16 sprites of 4-bit tiles.</summary>
    internal static int Pixel(ReadOnlySpan<byte> tiles, int start, int x, int y)
    {
        (int offset, int shift) = Place(x, y);
        return tiles[start + offset] >> shift & 15;
    }

    private static void Set(byte[] tiles, int x, int y, int color)
    {
        (int offset, int shift) = Place(x, y);
        tiles[offset] = (byte)(tiles[offset] & ~(15 << shift) | color << shift);
    }

    private static (int Offset, int Shift) Place(int x, int y)
    {
        int sprite = x / (SpriteColumns * TileSize), column = x / TileSize % SpriteColumns;
        // The last sprite is only two tiles wide
        int columns = sprite == SheetSprites ? 2 : SpriteColumns;
        int tile = sprite * SpriteTiles + y / TileSize * columns + column;
        return (tile * (int)TileBytes + y % TileSize * 4 + x % TileSize / 2, x % 2 * 4);
    }
}
