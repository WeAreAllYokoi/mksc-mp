using System.Buffers.Binary;

namespace MkscMp.Screens;

/// <summary>A picture in RGBA, 8 bits per channel, top row first.</summary>
internal sealed class Picture(int width, int height)
{
    private const int TileSize = 8;
    private const int HeaderBytes = 8;

    public int Width { get; } = width;

    public int Height { get; } = height;

    public byte[] Pixels { get; } = new byte[width * height * 4];

    /// <summary>The picture in the runtime's <c>rgba8</c> resource format: both sizes, then the pixels.</summary>
    public byte[] ToResource()
    {
        byte[] data = new byte[HeaderBytes + Pixels.Length];
        BinaryPrimitives.WriteInt32LittleEndian(data, Width);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), Height);
        Pixels.CopyTo(data.AsSpan(HeaderBytes));
        return data;
    }

    public void Set(int x, int y, uint rgb)
    {
        int i = (y * Width + x) * 4;
        (Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]) = ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }

    /// <summary>Draws one 8x8 tile of palette indices; index 0 stays transparent.</summary>
    public void DrawTile(ReadOnlySpan<byte> tile, int x, int y, ReadOnlySpan<uint> palette, bool flipX = false, bool flipY = false)
    {
        for (int i = 0; i < tile.Length; i++)
        {
            if (tile[i] == 0)
            {
                continue;
            }
            int column = i % TileSize, row = i / TileSize;
            Set(x + (flipX ? TileSize - 1 - column : column), y + (flipY ? TileSize - 1 - row : row), palette[tile[i]]);
        }
    }

    /// <summary>The part of the picture in a rectangle.</summary>
    public Picture Crop(int x, int y, int width, int height)
    {
        var part = new Picture(width, height);
        for (int row = 0; row < height; row++)
        {
            Pixels.AsSpan(((y + row) * Width + x) * 4, width * 4).CopyTo(part.Pixels.AsSpan(row * width * 4));
        }
        return part;
    }

    /// <summary>The first and last column with a visible pixel; (0, -1) for an empty picture.</summary>
    public (int First, int Last) VisibleColumns()
    {
        int first = Width, last = -1;
        for (int i = 3; i < Pixels.Length; i += 4)
        {
            if (Pixels[i] != 0)
            {
                int x = i / 4 % Width;
                (first, last) = (Math.Min(first, x), Math.Max(last, x));
            }
        }
        return last < 0 ? (0, -1) : (first, last);
    }
}
