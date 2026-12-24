using ADMG101.ModApi;
using ADMG101.ModApi.UI;
using MkscMp.Screens;

namespace MkscMp.Tests;

/// <summary>A canvas over plain pixels, drawing as the runtime's does, for looking at the screens without the game.</summary>
internal sealed class PictureCanvas(int width, int height, ArtLibrary art) : UiCanvas
{
    private readonly Dictionary<ModKey, Picture> _pictures = art.Pictures.ToDictionary(p => art.Key(p.Key), p => p.Value);
    private readonly Stack<UiRect> _clips = new([new UiRect(0, 0, width, height)]);

    public override int Width => width;

    public override int Height => height;

    public byte[] Pixels { get; } = new byte[width * height * 4];

    /// <summary>The pictures drawn, by key, in order.</summary>
    public List<ModKey> Drawn { get; } = [];

    public override void Fill(UiRect rect, UiColor color) =>
        Paint(rect, (_, _) => (color.R, color.G, color.B, color.A));

    public override void Image(ModKey image, UiRect rect, UiColor tint)
    {
        Picture picture = _pictures[image];
        Drawn.Add(image);
        Paint(rect, (x, y) =>
        {
            int i = (y * picture.Height / rect.Height * picture.Width + x * picture.Width / rect.Width) * 4;
            return (picture.Pixels[i], picture.Pixels[i + 1], picture.Pixels[i + 2], picture.Pixels[i + 3]);
        });
    }

    public override int Text(ModKey font, int size, string text, int x, int y, UiColor color) =>
        throw new NotSupportedException("The screens draw the game's letters as pictures.");

    public override void PushClip(UiRect rect)
    {
        UiRect clip = _clips.Peek();
        int left = Math.Max(clip.X, rect.X), top = Math.Max(clip.Y, rect.Y);
        int right = Math.Min(clip.X + clip.Width, rect.X + rect.Width), bottom = Math.Min(clip.Y + clip.Height, rect.Y + rect.Height);
        _clips.Push(new UiRect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top)));
    }

    public override void PopClip() => _clips.Pop();

    private void Paint(UiRect rect, Func<int, int, (byte R, byte G, byte B, byte A)> source)
    {
        UiRect clip = _clips.Peek();
        for (int y = Math.Max(rect.Y, clip.Y); y < Math.Min(rect.Y + rect.Height, clip.Y + clip.Height); y++)
        {
            for (int x = Math.Max(rect.X, clip.X); x < Math.Min(rect.X + rect.Width, clip.X + clip.Width); x++)
            {
                (byte r, byte g, byte b, byte a) = source(x - rect.X, y - rect.Y);
                if (a == 0)
                {
                    continue;
                }
                int i = (y * width + x) * 4, under = Pixels[i + 3] * (255 - a) / 255, total = a + under;
                Pixels[i] = (byte)((r * a + Pixels[i] * under) / total);
                Pixels[i + 1] = (byte)((g * a + Pixels[i + 1] * under) / total);
                Pixels[i + 2] = (byte)((b * a + Pixels[i + 2] * under) / total);
                Pixels[i + 3] = (byte)total;
            }
        }
    }
}
