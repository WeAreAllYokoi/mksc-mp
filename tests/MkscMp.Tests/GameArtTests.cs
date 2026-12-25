using System.Buffers.Binary;
using MkscMp.Screens;

namespace MkscMp.Tests;

/// <summary>A course's pictures from a made-up ROM, as hacks change them.</summary>
public sealed class GameArtTests
{
    private const int CourseIds = 0xE7464, ExtraCourseIds = 0xE74C4, ArenaIds = 0xE7524, Entries = 0xE7FFC, Entry = 0xF0000, Tracks = 0x258000, Track = 0x1000, MapPalette = 0x66EAC;
    private const uint Blue = 0x4A6BD6, Red = 0xFF0000, Green = 0x00FF00;
    private readonly byte[] _rom = new byte[0x300000];
    private int _free = 0x100000;

    public GameArtTests()
    {
        // The first place of each table holds course 4, whose track is number 0
        Word(Entries, 0x08000000 + Entry);
        Word(CourseIds, 4);
        Word(ExtraCourseIds, 4);
        Word(ArenaIds, 4);
        Word(Tracks, Track);
        Word(MapPalette, 0x03E0 << 16);   // color 1 is green
    }

    private void Word(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(_rom.AsSpan(offset), value);

    // LZ77 data that repeats nothing
    private int Pack(ReadOnlySpan<byte> data)
    {
        int start = _free;
        Word(_free, 0x10 | data.Length << 8);
        _free += 4;
        for (int i = 0; i < data.Length; i++)
        {
            _free += i % 8 == 0 ? 1 : 0;
            _rom[_free++] = data[i];
        }
        _free = (_free + 3) & ~3;
        return start;
    }

    private void Point(int field, ReadOnlySpan<byte> data) => Word(Entry + field, 0x08000000 + Pack(data));

    private void GiveMap(ReadOnlySpan<byte> tiles) => Word(Tracks + Track + 0xC4, Pack(tiles) - Tracks - Track);

    private static uint At(Picture picture, int x, int y)
    {
        ReadOnlySpan<byte> pixel = picture.Pixels.AsSpan((y * picture.Width + x) * 4, 4);
        return (uint)(pixel[0] << 16 | pixel[1] << 8 | pixel[2]);
    }

    private Picture Course() => new GameArt(_rom).Course(0);

    [Fact]
    public void APixelPastThePalettesEndKeepsTheColorBeforeIt()
    {
        byte[] pixels = Enumerable.Repeat((byte)1, 64 + 80 * 64).ToArray();
        pixels[64] = 204;   // nothing before it: the first color
        pixels[64 + 3] = 204;
        Point(0x24, pixels);
        Point(0x28, [0x1F, 0x00, 0xE0, 0x03]);
        Assert.Equal((Red, Green, Green), (At(Course(), 0, 0), At(Course(), 3, 0), At(Course(), 4, 0)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6144)]    // zeros after the map
    public void ACourseWithoutAPictureShowsItsTracksMap(int more)
    {
        // The lower right quarter of its 8x8 tiles is filled
        byte[] tiles = new byte[64 * 64 / 2 + more];
        for (int tile = 0; tile < 64; tile++)
        {
            if (tile / 8 >= 4 && tile % 8 >= 4)
            {
                tiles.AsSpan(tile * 32, 32).Fill(0x11);
            }
        }
        GiveMap(tiles);
        var art = new GameArt(_rom);
        Assert.All(new[] { art.Course(0), art.Course(RaceSpec.CoursesPerTable), art.Arena(0) }, card => Assert.Equal((Blue, Blue, Blue, Green, Green, Blue),
            (At(card, 39, 31), At(card, 40, 31), At(card, 39, 32), At(card, 40, 32), At(card, 71, 63), At(card, 72, 63))));
    }

    [Fact]
    public void AMapThatIsTooShortIsntDrawn()
    {
        GiveMap(new byte[64 * 64 / 2 - 1]);
        Assert.Equal(GameArt.BlankCard().Pixels, Course().Pixels);
    }

    [Fact]
    public void PackedDataThatIsCutShortCountsAsMissing()
    {
        GiveMap(Enumerable.Repeat((byte)0x11, 64 * 64 / 2).ToArray());
        Word(Entry + 0x28, 0x08000000 + Pack([0x1F, 0x00]));
        Word(_rom.Length - 8, 0x10 | (64 + 80 * 64) << 8);   // a picture that goes on past the ROM's end
        Word(Entry + 0x24, 0x08000000 + _rom.Length - 8);
        Assert.Equal(Green, At(Course(), 40, 32));
    }

    [Theory]
    [InlineData(0)]             // nothing there
    [InlineData(0x7FFFFFFF)]    // past the ROM's end
    [InlineData(0x08200000)]    // not packed
    public void ACourseWithNothingToShowHasAnEmptyCardAndName(int pointer)
    {
        foreach (int field in new[] { 0x24, 0x28, 0x30 })
        {
            Word(Entry + field, pointer);
        }
        var art = new GameArt(_rom);
        Assert.Equal(GameArt.BlankCard().Pixels, art.Course(0).Pixels);
        Assert.All(art.CourseName(0).Pixels, part => Assert.Equal(0, part));
        Word(CourseIds, 5000000);   // no such course
        Assert.Equal(GameArt.BlankCard().Pixels, art.Course(0).Pixels);
    }
}
