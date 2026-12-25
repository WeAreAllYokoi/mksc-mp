using System.Buffers.Binary;
using ADMG101.ModApi.Resources;

namespace MkscMp.Screens;

/// <summary>How the dialog letters are coloured.</summary>
internal enum LetterStyle
{
    /// <summary>The game's own dialog blue.</summary>
    Dialog,

    /// <summary>The pink of Peach's name on the results board, for every name.</summary>
    Name,

    /// <summary>The pale blue of the board's numbers.</summary>
    Number,

    /// <summary>The gold of this player's row and of captions.</summary>
    Gold,
}

/// <summary>
/// Reads the pictures the online screens are made of from the player's own ROM (USA). The addresses are where the game's
/// menus load the same art from. Tiles and maps are LZ77-compressed; palettes are 15-bit BGR. Hacks change what
/// courses have, so a course's pictures are checked, and something else is shown for one that is missing or unreadable.
/// </summary>
internal sealed class GameArt(ReadOnlyMemory<byte> rom)
{
    public const int ScreenWidth = 240;
    public const int ScreenHeight = 160;
    public const int CourseWidth = 80;
    public const int CourseHeight = 64;
    public const int PortraitSize = 32;
    public const char FirstLetter = ' ';
    public const char LastLetter = '_';

    private const int Cartridge = 0x08000000;
    private const int FrameWidth = 3;
    private const int TileSize = 8;
    private const int TilePixels = 64;
    private const int BankColors = 16;
    private const int MapColumns = 32;

    // The link screen: its message box and the two layers of its moving background
    private const int BoxTiles = 0xBB758;
    private const int BoxMap = 0xC4DAC;
    private const int BoxFirstTile = 0x3A0;
    private const int BoxTopRow = 12;
    private const int LinkPalette = 0xC3A8C;
    private const int BackdropTiles = 0x7D1E8;
    private const int CirclesMap = 0x7DA94;
    private const int StarsMap = 0x7DB98;
    private const int CirclesOffsetX = 4;
    private const int CirclesOffsetY = 3;

    // Letters: 8x16 ASCII from the space, 32 to a row of the sheet, and the 16x16 title capitals
    private const int DialogTiles = 0xA97F8;
    private const int DialogPalette = 0xB2450;
    private const int DialogRow = 32;
    private const int DialogLight = 11;
    private const int DialogShade = 12;
    private const int DialogOutline = 14;
    private const uint LetterOutline = 0x422918;
    private const int TitleTiles = 0xC2FA8;
    private const int SpritePalette = 0xC3B68;
    private const int TitleBank = 7;
    private const int DigitTiles = 0xC17E0;
    private const int DigitOutline = 14;

    private const int ConsoleTiles = 0xC41BC;
    private const int HeadTiles = 0xC53CC;
    private const int HeadPalette = 0x344600;
    private const int HeadFirstTile = 48;

    // Course tables: a course's id by its place in the cups, an arena's by its number, and each id's entry
    private const int CourseIds = 0xE7464;
    private const int ExtraCourseIds = 0xE74C4;
    private const int ArenaIds = 0xE7524;
    private const int CourseEntries = 0xE7FFC;
    private const int FirstCourseId = 4;
    private const int CoursesPerTable = RaceSpec.CoursesPerTable;
    private const int EntryTrack = 0x0;
    private const int EntryPicture = 0x24;
    private const int EntryPalette = 0x28;
    private const int EntryName = 0x30;

    // The tracks themselves: offsets to each one's data, which has the offset of its map
    private const int Tracks = 0x258000;
    private const int TrackMap = 0xC4;
    private const int MapPalette = 0x66EAC;
    private const int MapSize = 64;

    /// <summary>The backdrop's colours by circle index (1, 2) and star index (1 to 4), as the link screen blends them.</summary>
    private static readonly uint[,] BackdropColors =
    {
        { 0xE7FFFF, 0xCEFFF7, 0xBDFFFF, 0xB5FFF7 },
        { 0xBDFFFF, 0xA5FFF7, 0x94FFFF, 0x8CFFF7 },
    };

    /// <summary>Each racer's portrait tiles and palette, by the game's character id.</summary>
    private static readonly (int Tiles, int Palette)[] Portraits =
    [
        (0x7E5B4, 0x7E228), // Mario
        (0x7EF7C, 0x7EF30), // Luigi
        (0x84380, 0x84334), // Bowser
        (0x7FE48, 0x7FA70), // Peach
        (0x82538, 0x824EC), // Donkey Kong
        (0x833C0, 0x83374), // Wario
        (0x80978, 0x8092C), // Toad
        (0x818AC, 0x814C4), // Yoshi
    ];

    public static int Racers => Portraits.Length;

    /// <summary>The link screen's background, still.</summary>
    public Picture Backdrop()
    {
        byte[] tiles = Tiles4(BackdropTiles);
        ushort[] circles = Halfwords(Unpack(CirclesMap)), stars = Halfwords(Unpack(StarsMap));
        var picture = new Picture(ScreenWidth, ScreenHeight);
        for (int y = 0; y < ScreenHeight; y++)
        {
            for (int x = 0; x < ScreenWidth; x++)
            {
                int circle = MapPixel(circles, tiles, x + CirclesOffsetX, y + CirclesOffsetY);
                int star = MapPixel(stars, tiles, x, y);
                picture.Set(x, y, BackdropColors[circle - 1, star - 1]);
            }
        }
        return picture;
    }

    /// <summary>The orange-framed message box, 240x64.</summary>
    public Picture MessageBox()
    {
        byte[] tiles = Tiles4(BoxTiles);
        ushort[] map = Halfwords(Unpack(BoxMap));
        uint[] palette = Colors(Unpack(LinkPalette));
        const int Columns = ScreenWidth / TileSize, Rows = ScreenHeight / TileSize - BoxTopRow;
        var picture = new Picture(ScreenWidth, Rows * TileSize);
        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                int cell = map[(row + BoxTopRow) * MapColumns + column];
                int tile = (cell & 0x3FF) - BoxFirstTile;
                if (tile >= 0 && (tile + 1) * TilePixels <= tiles.Length)
                {
                    picture.DrawTile(tiles.AsSpan(tile * TilePixels, TilePixels), column * TileSize, row * TileSize,
                        palette.AsSpan((cell >> 12) * BankColors, BankColors), (cell & 0x400) != 0, (cell & 0x800) != 0);
                }
            }
        }
        return picture;
    }

    /// <summary>A letter, digit or sign of the dialog font, 8x16.</summary>
    public Picture Letter(char letter, LetterStyle style)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(letter, FirstLetter);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(letter, LastLetter);
        byte[] tiles = Tiles4(DialogTiles);
        // The game's sheet has these two the other way round
        char drawn = letter switch { '\'' => '&', '&' => '\'', _ => letter };
        int index = drawn - FirstLetter;
        int top = index / DialogRow * 2 * DialogRow + index % DialogRow;
        var picture = new Picture(TileSize, TileSize * 2);
        uint[] palette = style == LetterStyle.Dialog ? Colors(rom.Slice(DialogPalette, BankColors * 2).Span) : new uint[BankColors];
        for (int half = 0; half < 2; half++)
        {
            ReadOnlySpan<byte> tile = tiles.AsSpan((top + half * DialogRow) * TilePixels, TilePixels);
            for (int i = 0; i < TilePixels; i++)
            {
                if (tile[i] != 0)
                {
                    int y = half * TileSize + i / TileSize;
                    uint color = style == LetterStyle.Dialog ? palette[tile[i]] : Recolor(tile[i], y, style);
                    picture.Set(i % TileSize, y, color);
                }
            }
        }
        return picture;
    }

    /// <summary>A gold capital of the screen titles, 16x16.</summary>
    public Picture TitleLetter(char letter)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(letter, 'A');
        ArgumentOutOfRangeException.ThrowIfGreaterThan(letter, 'Z');
        return Sprite(Tiles4(TitleTiles), (letter - 'A') * 4, 2, 2, Colors(Unpack(SpritePalette)).AsSpan(TitleBank * BankColors, BankColors));
    }

    /// <summary>A digit of the race timer, 8x16, in the timer's yellow.</summary>
    public Picture Digit(int digit)
    {
        uint[] palette = new uint[BankColors];
        Array.Fill(palette, 0xFFFF39u);
        (palette[10], palette[7], palette[5], palette[DigitOutline]) = (0xFFE700, 0xFFAD00, 0xFF7B00, 0);
        return Sprite(Tiles4(DigitTiles), digit * 2, 1, 2, palette);
    }

    /// <summary>The Game Boy Advance of the link screen, 64x64, its screen empty.</summary>
    public Picture Console() =>
        Sprite(Tiles4(ConsoleTiles), 0, 8, 8, Colors(Unpack(SpritePalette)));

    /// <summary>Mario's head as the link screen's Game Boy shows it, 32x32.</summary>
    public Picture Head() =>
        Sprite(Tiles4(HeadTiles), HeadFirstTile, 4, 4, Colors(rom.Slice(HeadPalette, BankColors * 2).Span));

    /// <summary>A racer's portrait from the character screen, 32x32 with its frame.</summary>
    public Picture Portrait(int racer) =>
        Sprite(Tiles4(Portraits[racer].Tiles), 0, 4, 4, Colors(rom.Slice(Portraits[racer].Palette, BankColors * 2).Span));

    /// <summary>A portrait without its frame, 26x26.</summary>
    public Picture Face(int racer) => Portrait(racer).Crop(FrameWidth, FrameWidth, PortraitSize - 2 * FrameWidth, PortraitSize - 2 * FrameWidth);

    /// <summary>
    /// A course's picture, 80x64, by its place in the cups (cup x 4 + race). The Super NES courses, which follow the
    /// game's own, have none: theirs is the track's map, as on the cup screen. So is that of a hack's course without one.
    /// </summary>
    public Picture Course(int index) => index < CoursesPerTable
        ? CardPicture(CourseEntry(CourseIds, index))
        : TrackPicture(CourseEntry(ExtraCourseIds, index - CoursesPerTable)) ?? BlankCard();

    /// <summary>A Battle course's picture, by the arena's number.</summary>
    public Picture Arena(int index) => CardPicture(CourseEntry(ArenaIds, index));

    /// <summary>A course's name in the game's letters, 96x16. Empty for a hack's course without one.</summary>
    public Picture CourseName(int index) => NamePicture(index < CoursesPerTable
        ? CourseEntry(CourseIds, index)
        : CourseEntry(ExtraCourseIds, index - CoursesPerTable));

    /// <summary>A Battle course's name.</summary>
    public Picture ArenaName(int index) => NamePicture(CourseEntry(ArenaIds, index));

    private long? CourseEntry(int table, int index) => MaybePointer(CourseEntries + (MaybeWord(table + index * 4) - FirstCourseId) * 4);

    private Picture CardPicture(long? entry) => CoursePicture(entry) ?? TrackPicture(entry) ?? BlankCard();

    private Picture? CoursePicture(long? entry)
    {
        if (MaybeUnpack(MaybePointer(entry + EntryPicture)) is not { } pixels || pixels.Length < TilePixels + CourseWidth * CourseHeight
            || MaybeUnpack(MaybePointer(entry + EntryPalette)) is not { Length: >= 2 } colors)
        {
            return null;
        }
        uint[] palette = Colors(colors);
        var picture = new Picture(CourseWidth, CourseHeight);
        const int Columns = CourseWidth / TileSize;
        // One 8-bit tile for every cell, after an empty first tile. Color 0 is part of the picture here.
        uint color = palette[0];
        for (int i = 0; i < CourseWidth * CourseHeight; i++)
        {
            int cell = i / TilePixels, index = pixels[TilePixels + i];
            // Freemastered 4.0 has a few pixels past its palette's end, which keep the color before them
            color = index < palette.Length ? palette[index] : color;
            picture.Set(cell % Columns * TileSize + i % TileSize, cell / Columns * TileSize + i % TilePixels / TileSize, color);
        }
        return picture;
    }

    // The data can be longer than the map, as for one of R Advance's
    private Picture? TrackPicture(long? entry)
    {
        long? track = Tracks + MaybeWord(Tracks + MaybeWord(entry + EntryTrack) * 4);
        if (MaybeUnpack(track + MaybeWord(track + TrackMap)) is not { Length: >= MapSize * MapSize / 2 } packed)
        {
            return null;
        }
        byte[] tiles = Nibbles(packed);
        uint[] palette = Colors(rom.Slice(MapPalette, BankColors * 2).Span);
        const int Columns = MapSize / TileSize, Left = (CourseWidth - MapSize) / 2, Top = (CourseHeight - MapSize) / 2;
        Picture picture = BlankCard();
        for (int i = 0; i < Columns * Columns; i++)
        {
            picture.DrawTile(tiles.AsSpan(i * TilePixels, TilePixels), Left + i % Columns * TileSize, Top + i / Columns * TileSize, palette);
        }
        return picture;
    }

    // On the cup screen a name lies on a pill that takes the row's colour; here only its letters are drawn
    private Picture NamePicture(long? entry)
    {
        const int Columns = 12, Rows = 2, Fill = 1, Outline = 4;
        byte[] tiles = MaybeUnpack(MaybePointer(entry + EntryName)) is { } packed ? Nibbles(packed) : [];
        var picture = new Picture(Columns * TileSize, Rows * TileSize);
        for (int i = 0; i < Math.Min(tiles.Length, Columns * Rows * TilePixels); i++)
        {
            int cell = i / TilePixels, y = cell / Columns * TileSize + i % TilePixels / TileSize;
            if (tiles[i] is Fill or Outline)
            {
                picture.Set(cell % Columns * TileSize + i % TileSize, y, tiles[i] == Fill ? Shade(LetterStyle.Gold, y) : LetterOutline);
            }
        }
        return picture;
    }

    /// <summary>A vote card with only its background, for what has no picture of its own.</summary>
    public static Picture BlankCard()
    {
        const uint Blue = 0x4A6BD6;
        var card = new Picture(CourseWidth, CourseHeight);
        for (int i = 0; i < CourseWidth * CourseHeight; i++)
        {
            card.Set(i % CourseWidth, i / CourseWidth, Blue);
        }
        return card;
    }

    private static Picture Sprite(byte[] tiles, int first, int columns, int rows, ReadOnlySpan<uint> palette)
    {
        var picture = new Picture(columns * TileSize, rows * TileSize);
        for (int i = 0; i < columns * rows; i++)
        {
            picture.DrawTile(tiles.AsSpan((first + i) * TilePixels, TilePixels), i % columns * TileSize, i / columns * TileSize, palette);
        }
        return picture;
    }

    private static uint Recolor(byte index, int y, LetterStyle style) => index switch
    {
        DialogOutline => LetterOutline,
        DialogLight or DialogShade => Shade(style, y),
        _ => 0xFFFFFF,
    };

    // The results board shades its letters from top to bottom
    private static uint Shade(LetterStyle style, int y)
    {
        (uint top, uint bottom) = style switch
        {
            LetterStyle.Name => (0xFF84C6u, 0xFFEFFFu),
            LetterStyle.Number => (0xFFA5B5u, 0x94E7F7u),
            _ => (0xFFB542u, 0xFFEFCEu),
        };
        int part = Math.Clamp(y - 3, 0, 9);
        uint Mix(int shift) => ((((top >> shift) & 255) * (uint)(9 - part) + ((bottom >> shift) & 255) * (uint)part) / 9) << shift;
        return Mix(16) | Mix(8) | Mix(0);
    }

    private static int MapPixel(ushort[] map, byte[] tiles, int x, int y)
    {
        int cell = map[y / TileSize % MapColumns * MapColumns + x / TileSize % MapColumns];
        int column = x % TileSize, row = y % TileSize;
        column = (cell & 0x400) != 0 ? TileSize - 1 - column : column;
        row = (cell & 0x800) != 0 ? TileSize - 1 - row : row;
        return tiles[(cell & 0x3FF) * TilePixels + row * TileSize + column];
    }

    private byte[] Unpack(int offset) => GbaGraphics.DecompressLz77(rom.Span[offset..]);

    // 4-bit tiles as one index per byte
    private byte[] Tiles4(int offset) => Nibbles(Unpack(offset));

    private static byte[] Nibbles(byte[] packed)
    {
        byte[] pixels = new byte[packed.Length * 2];
        for (int i = 0; i < packed.Length; i++)
        {
            (pixels[i * 2], pixels[i * 2 + 1]) = ((byte)(packed[i] & 15), (byte)(packed[i] >> 4));
        }
        return pixels;
    }

    // For what a hack can leave out or point elsewhere: null when it isn't in the ROM or can't be read, and for a null offset
    private long? MaybeWord(long? offset) =>
        offset is >= 0 && offset <= rom.Length - 4 ? BinaryPrimitives.ReadInt32LittleEndian(rom.Span[(int)offset..]) : null;

    private long? MaybePointer(long? offset) => MaybeWord(offset) - Cartridge;

    private byte[]? MaybeUnpack(long? offset)
    {
        if (offset is not >= 0 || offset >= rom.Length)
        {
            return null;
        }
        try
        {
            return Unpack((int)offset);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static ushort[] Halfwords(ReadOnlySpan<byte> data)
    {
        ushort[] values = new ushort[data.Length / 2];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = BinaryPrimitives.ReadUInt16LittleEndian(data[(i * 2)..]);
        }
        return values;
    }

    private static uint[] Colors(ReadOnlySpan<byte> data)
    {
        static uint Channel(int value) => (uint)(value << 3 | value >> 2);
        return [.. Halfwords(data).Select(c => Channel(c & 31) << 16 | Channel(c >> 5 & 31) << 8 | Channel(c >> 10 & 31))];
    }
}
