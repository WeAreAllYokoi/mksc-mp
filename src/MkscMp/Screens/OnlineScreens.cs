using System.Globalization;
using ADMG101.ModApi.Netplay;
using MkscMp.Online;

namespace MkscMp.Screens;

/// <summary>A player in the room: a face in the row of eight, and a small one under the card they voted for.</summary>
/// <param name="Racer">The game's racer number, or null while the room doesn't have it yet.</param>
/// <param name="IsMe">Whether it's this PC's player.</param>
/// <param name="Vote">The place of the card they voted for, or null.</param>
internal sealed record RoomPlayer(int? Racer, bool IsMe, int? Vote = null);

/// <summary>A choice of a vote: its picture, and its name as a picture or as text.</summary>
internal sealed record VoteCard(string Picture, string? NamePicture, string NameText);

/// <summary>Draws each online screen from what it shows. The text is the approved mockups'.</summary>
internal static class OnlineScreens
{
    private const string Online = "ONLINE";
    private const string LeaderboardTitle = "LEADERBOARD";

    /// <summary>A menu: a title, an optional question, and the choices under it.</summary>
    public static void Menu(Painter paint, string? question, IReadOnlyList<string> choices, int cursor, string? note = null, string server = "")
    {
        List<string> lines = question is null ? [] : [question];
        lines.AddRange(choices.Select((choice, i) => (i == cursor ? "> " : "  ") + choice));
        if (note is not null)
        {
            lines.Add(note);
        }
        Message(paint, Online, [.. lines]);
        paint.Server(server);
    }

    /// <summary>A message on the menus' background.</summary>
    public static void Message(Painter paint, string title, params ReadOnlySpan<string> lines)
    {
        paint.Backdrop();
        paint.MessageBox(lines);
        paint.Console();
        paint.Title(title);
    }

    /// <summary>The room before a race: a Game Boy for each place, and what is being waited for.</summary>
    public static void Waiting(Painter paint, IReadOnlyList<int?> racers, params ReadOnlySpan<string> lines)
    {
        paint.Backdrop();
        paint.Consoles(racers);
        paint.Title(Online);
        paint.MessageBox(lines);
    }

    /// <summary>
    /// A vote. It lies over the race that just ended, or on the menus' background with the room's players when there was
    /// none.
    /// </summary>
    public static void Vote(Painter paint, VoteView vote)
    {
        int shownPlace = vote.Drawn ?? vote.Cursor;
        if (!vote.OverRace)
        {
            paint.Backdrop();
        }
        paint.TitleBar();
        paint.Title(vote.Title);
        if (vote.SecondsLeft is { } seconds)
        {
            const int Right = 236, Y = -8, Scale = 2;
            paint.Number(seconds, Right - seconds.ToString(CultureInfo.InvariantCulture).Length * Painter.LetterWidth * Scale, Y, Scale);
        }
        for (int i = 0; i < vote.Cards.Count; i++)
        {
            int place = i;
            paint.Card(vote.Cards[i].Picture, i, i == shownPlace, vote.Drawn is { } winner && winner != i, vote.Players.Where(p => p.Vote == place));
        }
        if (!vote.OverRace)
        {
            paint.Room(vote.Players);
        }
        paint.Strip();
        VoteCard shown = vote.Cards[shownPlace];
        if (vote.Notice is not null)
        {
            paint.StripText(vote.Notice);
        }
        else if (shown.NamePicture is not null)
        {
            paint.StripPicture(shown.NamePicture);
        }
        else
        {
            paint.StripText(shown.NameText);
        }
    }

    /// <summary>The seconds the others have left once the first racer is in, as one big number near the top.</summary>
    public static void FinishCountdown(Painter paint, int seconds)
    {
        const int CenterX = 120, Y = 34, Scale = 2;
        int width = seconds.ToString(CultureInfo.InvariantCulture).Length * Painter.LetterWidth * Scale;
        paint.Number(seconds, CenterX - width / 2, Y, Scale);
    }

    /// <summary>The seconds to a cup's next race, on the game's points board.</summary>
    public static void NextRace(Painter paint, int seconds)
    {
        const int CenterX = 141, TextY = 100, NumberY = 108, Scale = 2;
        const string Text = "NEXT RACE";
        paint.Text(Text, CenterX - Text.Length * Painter.LetterWidth / 2, TextY, LetterStyle.Gold);
        int width = seconds.ToString(CultureInfo.InvariantCulture).Length * Painter.LetterWidth * Scale;
        paint.Number(seconds, CenterX - width / 2, NumberY, Scale);
    }

    /// <summary>What a finished public cup added to the season.</summary>
    public static void SeasonPoints(Painter paint, int place, int placePoints, int winBonus, int total)
    {
        const int Left = 36, Right = 208, Top = 40, Step = 18;
        paint.Backdrop();
        paint.TitleBar();
        paint.Title("SEASON POINTS");
        int y = Top;
        void Row(string text, string points, LetterStyle style, LetterStyle numbers)
        {
            paint.Text(text, Left, y, style);
            paint.TextRight(points, Right, y, numbers);
            y += Step;
        }
        Row($"{Ordinal(place)} PLACE", $"+{placePoints}", LetterStyle.Name, LetterStyle.Number);
        if (winBonus > 0)
        {
            Row("CUP WIN BONUS", $"+{winBonus}", LetterStyle.Name, LetterStyle.Number);
        }
        Row("SEASON TOTAL", total.ToString(CultureInfo.InvariantCulture), LetterStyle.Gold, LetterStyle.Gold);
    }

    private static string Ordinal(int place) => place switch { 1 => "1ST", 2 => "2ND", 3 => "3RD", _ => $"{place}TH" };

    /// <summary>A page of a server's leaderboard for the season.</summary>
    public static void Leaderboard(Painter paint, string server, IReadOnlyList<NetplayBoardRow> rows)
    {
        // The server's name takes a line of its own, so the ten rows under it are a little closer
        (int top, int step) = server.Length > 0 ? (39, 12) : (27, 13);
        const int PlaceRight = 26, FaceX = 29, FaceSize = 12, NameX = 45, CupsRight = 194, CupsTitleRight = 186, PointsRight = 234;
        // A name of 16 letters ends right before two digits of cups, whose heading stands clear of the next one
        const int NameLetters = 16;
        paint.Backdrop();
        paint.ListPanel();
        paint.TitleBar();
        paint.Title(LeaderboardTitle);
        paint.TextRight("CUPS", CupsTitleRight, 5, LetterStyle.Gold);
        paint.TextRight("POINTS", PointsRight + 4, 5, LetterStyle.Gold);
        paint.Server(server);
        for (int i = 0; i < rows.Count; i++)
        {
            NetplayBoardRow row = rows[i];
            int y = top + i * step;
            if (row.IsMe)
            {
                paint.OwnRow(y - 1, step);
            }
            paint.TextRight(row.Place.ToString(CultureInfo.InvariantCulture), PlaceRight, y - 2, LetterStyle.Number);
            paint.Face(row.Choice is >= 0 and < SeatInputs.Seats ? row.Choice : null, isMe: false, FaceX, y, FaceSize);
            paint.Text(row.Name.Length > NameLetters ? row.Name[..NameLetters] : row.Name, NameX, y - 2, row.IsMe ? LetterStyle.Gold : LetterStyle.Name);
            paint.TextRight(row.Wins.ToString(CultureInfo.InvariantCulture), CupsRight, y - 2, LetterStyle.Number);
            paint.TextRight(row.Points.ToString(CultureInfo.InvariantCulture), PointsRight, y - 2, LetterStyle.Number);
        }
    }

    /// <summary>The leaderboard when there is nothing to list.</summary>
    public static void LeaderboardMessage(Painter paint, string server, string line)
    {
        Message(paint, LeaderboardTitle, line);
        paint.Server(server);
    }
}
