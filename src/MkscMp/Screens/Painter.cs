using System.Globalization;
using ADMG101.ModApi.UI;

namespace MkscMp.Screens;

/// <summary>Draws the pieces the online screens share, on the game's 240x160 screen in the middle of a canvas.</summary>
internal sealed class Painter(UiCanvas canvas, ArtLibrary art)
{
    public const int LetterWidth = 8;

    private const int TitleX = 2;
    private const int TitleY = 4;
    private const int TitleSpace = 6;
    private const int BarHeight = 24;
    private const int BoxY = 96;
    private const int LineX = 24;
    private const int LineY = 104;
    private const int LineHeight = 16;
    private const int StripY = 144;
    private const int CheckerWidth = 40;
    private const int CheckerSize = 8;

    // The most of the backdrop's 32-pixel repeats that fit in the screen's width
    private const int BackdropRepeat = 224;

    private static readonly UiColor White = new(255, 255, 255);
    private static readonly UiColor Black = new(0, 0, 0);
    private static readonly UiColor Navy = new(24, 24, 57);
    private static readonly UiColor Red = new(255, 41, 41);
    private static readonly UiColor Green = new(0, 222, 66);
    private static readonly UiColor Selected = new(255, 214, 0);
    private static readonly UiColor CursorFill = new(173, 222, 255);
    private static readonly UiColor CursorOutline = new(33, 41, 82);
    private static readonly UiColor EmptySeat = new(197, 197, 197);

    private readonly int _left = (canvas.Width - GameArt.ScreenWidth) / 2;
    private readonly int _top = (canvas.Height - GameArt.ScreenHeight) / 2;

    public void Fill(int x, int y, int width, int height, UiColor color) =>
        canvas.Fill(new UiRect(_left + x, _top + y, width, height), color);

    public void Picture(string name, int x, int y, int scale = 1)
    {
        Picture picture = art.Pictures[name];
        Picture(name, x, y, picture.Width * scale, picture.Height * scale);
    }

    public void Picture(string name, int x, int y, int width, int height) =>
        canvas.Image(art.Key(name), new UiRect(_left + x, _top + y, width, height), White);

    /// <summary>The menus' background, over the whole canvas.</summary>
    public void Backdrop()
    {
        Picture(ArtLibrary.Backdrop, 0, 0);
        // A wider picture's margins take more of the same pattern
        int right = canvas.Width - _left - GameArt.ScreenWidth;
        if (_left > 0)
        {
            canvas.PushClip(new UiRect(0, _top, _left, GameArt.ScreenHeight));
            Picture(ArtLibrary.Backdrop, -BackdropRepeat, 0);
            canvas.PopClip();
        }
        if (right > 0)
        {
            canvas.PushClip(new UiRect(_left + GameArt.ScreenWidth, _top, right, GameArt.ScreenHeight));
            Picture(ArtLibrary.Backdrop, BackdropRepeat, 0);
            canvas.PopClip();
        }
    }

    /// <summary>Gold capitals from the top left corner.</summary>
    public void Title(string text)
    {
        int x = TitleX;
        foreach (char c in text)
        {
            if (c == ' ')
            {
                x += TitleSpace;
                continue;
            }
            Picture(ArtLibrary.TitleName(c), x, TitleY);
            x += art.TitleWidth(c) - 1;
        }
    }

    /// <summary>The server the player is on, under the title; nothing without a name. A long name loses what doesn't fit.</summary>
    public void Server(string name)
    {
        const string Label = "SERVER: ";
        const int X = 4, Y = 22;
        int letters = (GameArt.ScreenWidth - X) / LetterWidth - Label.Length;
        if (name.Length > 0)
        {
            string plain = Plain(name);
            Text(Label + (plain.Length > letters ? plain[..letters] : plain), X, Y, LetterStyle.Gold);
        }
    }

    // The font has no accents, and '>' is the menus' cursor. The game runs without the language data that string.Normalize
    // needs to take accents off, so the letters are listed.
    private static string Plain(string name)
    {
        const string Accented = "ÀÁÂÃÄÅĀĂĄÇĆĈĊČÐĎĐÈÉÊËĒĔĖĘĚĜĞĠĢĤĦÌÍÎÏĨĪĬĮİĴĶĹĻĽĿŁÑŃŅŇÒÓÔÕÖØŌŎŐŔŖŘŚŜŞŠŢŤŦÙÚÛÜŨŪŬŮŰŲŴÝŶŸŹŻŽ";
        const string Bare = "AAAAAAAAACCCCCDDDEEEEEEEEEGGGGHHIIIIIIIIIJKLLLLLNNNNOOOOOOOOORRRSSSSTTTUUUUUUUUUUWYYYZZZ";
        return string.Concat(name.ToUpperInvariant().Select(c =>
            c == '>' ? '?' : Accented.IndexOf(c, StringComparison.Ordinal) is >= 0 and var i ? Bare[i] : c));
    }

    /// <summary>Keeps a title readable when a race shows behind it.</summary>
    public void TitleBar() => Fill(0, 0, GameArt.ScreenWidth, BarHeight, Black);

    public void Text(string text, int x, int y, LetterStyle style)
    {
        foreach (char c in text.ToUpperInvariant())
        {
            if (c == '>')
            {
                Cursor(x, y);
            }
            else if (c != ' ')
            {
                char shown = c is > GameArt.FirstLetter and <= GameArt.LastLetter ? c : '?';
                Picture(ArtLibrary.LetterName(shown, style), x, y);
            }
            x += LetterWidth;
        }
    }

    // A small triangle the size of the letters, which their font doesn't have
    private void Cursor(int x, int y)
    {
        ReadOnlySpan<int> widths = [1, 3, 4, 5, 4, 3, 1];
        const int Down = 4;
        for (int i = -1; i <= widths.Length; i++)
        {
            int widest = Math.Max(i < 0 ? 0 : widths[Math.Min(i, widths.Length - 1)], i + 1 < widths.Length ? widths[i + 1] : 0);
            widest = Math.Max(widest, i > 0 ? widths[i - 1] : 0);
            Fill(x, y + Down + i, widest + 2, 1, CursorOutline);
        }
        for (int i = 0; i < widths.Length; i++)
        {
            Fill(x + 1, y + Down + i, widths[i], 1, CursorFill);
        }
    }

    public void TextRight(string text, int right, int y, LetterStyle style) => Text(text, right - text.Length * LetterWidth, y, style);

    /// <summary>A number in the race timer's digits.</summary>
    public void Number(int value, int x, int y, int scale = 1)
    {
        foreach (char c in value.ToString(CultureInfo.InvariantCulture))
        {
            Picture(ArtLibrary.DigitName(c - '0'), x, y, scale);
            x += LetterWidth * scale;
        }
    }

    /// <summary>Has room for three lines.</summary>
    public void MessageBox(params ReadOnlySpan<string> lines)
    {
        Picture(ArtLibrary.MessageBox, 0, BoxY);
        for (int i = 0; i < lines.Length; i++)
        {
            Text(lines[i], LineX, LineY + i * LineHeight, LetterStyle.Dialog);
        }
    }

    /// <summary>Mario's head is a picture of its own, laid over the empty screen of a big Game Boy Advance.</summary>
    public void Console()
    {
        const int X = 57, Y = 6, Scale = 2, HeadX = 89, HeadY = 42;
        Picture(ArtLibrary.Console, X, Y, Scale);
        Picture(ArtLibrary.Head, HeadX, HeadY, Scale);
    }

    /// <summary>Eight Game Boys, each showing the racer of the player in that place.</summary>
    public void Consoles(IReadOnlyList<int?> racers)
    {
        const int Columns = 4, ColumnWidth = 58, RowHeight = 36, X = 1, Y = 5;
        const int ScreenX = 18, ScreenY = 22, ScreenWidth = 27, ScreenHeight = 22;
        for (int i = 0; i < SeatInputs.Seats; i++)
        {
            int x = X + i % Columns * ColumnWidth, y = Y + i / Columns * RowHeight;
            Picture(ArtLibrary.Console, x, y);
            if (i < racers.Count && racers[i] is { } racer)
            {
                canvas.PushClip(new UiRect(_left + x + ScreenX, _top + y + ScreenY, ScreenWidth, ScreenHeight));
                Picture(ArtLibrary.PortraitName(racer), x + ScreenX - 2, y + ScreenY - 3);
                canvas.PopClip();
            }
        }
    }

    /// <summary>A racer's face in a white frame, red for this player; an empty place while the racer isn't known.</summary>
    public void Face(int? racer, bool isMe, int x, int y, int size)
    {
        Fill(x, y, size, size, isMe ? Red : White);
        if (racer is { } known)
        {
            Picture(ArtLibrary.FaceName(known), x + 1, y + 1, size - 2, size - 2);
        }
        else
        {
            Fill(x + 1, y + 1, size - 2, size - 2, EmptySeat);
        }
    }

    /// <summary>A row of eight places: who is in the room.</summary>
    public void Room(IReadOnlyList<RoomPlayer> players)
    {
        const int X = 10, Y = 108, Step = 28, Size = 24;
        for (int i = 0; i < SeatInputs.Seats; i++)
        {
            int x = X + i * Step;
            Fill(x - 1, Y - 1, Size + 2, Size + 2, Navy);
            if (i < players.Count)
            {
                Face(players[i].Racer, players[i].IsMe, x, Y, Size);
            }
            else
            {
                Fill(x, Y, Size, Size, White);
                Fill(x + 1, Y + 1, Size - 2, Size - 2, EmptySeat);
            }
        }
    }

    /// <summary>One choice of a vote: its picture and the faces of the players who voted for it.</summary>
    public void Card(string picture, int place, bool selected, bool dimmed, IEnumerable<RoomPlayer> voters)
    {
        const int X = 8, Y = 29, Step = 58, Width = 50, Height = 40, FaceSize = 12, FacesInRow = 4;
        int x = X + place * Step;
        Fill(x - 3, Y - 3, Width + 6, Height + 6, Navy);
        Fill(x - 2, Y - 2, Width + 4, Height + 4, selected ? Selected : White);
        if (!selected)
        {
            Fill(x - 1, Y - 1, Width + 2, Height + 2, Navy);
        }
        Picture(picture, x, Y, Width, Height);
        if (dimmed)
        {
            Fill(x, Y, Width, Height, Black with { A = 140 });
        }
        int i = 0;
        foreach (RoomPlayer voter in voters)
        {
            Face(voter.Racer, voter.IsMe, x + 1 + i % FacesInRow * FaceSize, Y + Height + 5 + i / FacesInRow * FaceSize, FaceSize);
            i++;
        }
    }

    /// <summary>Closes a vote at the bottom, with a checkered flag on each side of the name.</summary>
    public void Strip()
    {
        Fill(0, StripY, GameArt.ScreenWidth, GameArt.ScreenHeight - StripY, Black);
        for (int row = 0; row < 2; row++)
        {
            for (int x = row * CheckerSize; x < CheckerWidth; x += CheckerSize * 2)
            {
                Fill(x, StripY + row * CheckerSize, CheckerSize, CheckerSize, Green);
                Fill(GameArt.ScreenWidth - CheckerSize - x, StripY + row * CheckerSize, CheckerSize, CheckerSize, Green);
            }
        }
    }

    public void StripText(string text) =>
        Text(text, (GameArt.ScreenWidth - text.Length * LetterWidth) / 2, StripY - 1, LetterStyle.Gold);

    public void StripPicture(string name) =>
        Picture(name, (GameArt.ScreenWidth - art.Pictures[name].Width) / 2, StripY);

    /// <summary>A dark panel under the title bar, for lists.</summary>
    public void ListPanel() => Fill(0, BarHeight, GameArt.ScreenWidth, GameArt.ScreenHeight - BarHeight, new UiColor(16, 33, 107, 209));

    /// <summary>The band behind this player's row of a list.</summary>
    public void OwnRow(int y, int height) => Fill(0, y, GameArt.ScreenWidth, height, new UiColor(198, 49, 24));
}
