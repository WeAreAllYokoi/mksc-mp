using ADMG101.ModApi.Netplay;
using MkscMp.Screens;

namespace MkscMp.Online;

/// <summary>
/// What a screen shows. The window draws on its own thread while the game goes on, so a view never changes once it is
/// made: the next frame gets another.
/// </summary>
internal abstract record ScreenView
{
    public abstract void Draw(Painter paint);
}

/// <summary>Up to three choices, with a question above or a note below them.</summary>
/// <param name="Server">The server public races are on, or empty where that isn't the one the choices are about.</param>
internal sealed record MenuView(string? Question, IReadOnlyList<string> Choices, int Cursor, string? Note, string Server) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.Menu(paint, Question, Choices, Cursor, Note, Server);
}

/// <summary>Stays until the player presses A, B or START, or a friend's room opens.</summary>
internal sealed record MessageView(params string[] Lines) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.Message(paint, "ONLINE", Lines);
}

/// <summary>The room's players and what they wait for.</summary>
internal sealed record WaitingView(IReadOnlyList<int?> Racers, params string[] Lines) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.Waiting(paint, Racers, Lines);
}

/// <summary>A vote, or once it is over, what the room drew.</summary>
internal sealed record VoteView(
    string Title, IReadOnlyList<VoteCard> Cards, int Cursor, int? Drawn, int? SecondsLeft, IReadOnlyList<RoomPlayer> Players,
    bool OverRace, string? Notice) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.Vote(paint, this);
}

/// <summary>The seconds to a cup's next race, on the results.</summary>
internal sealed record NextRaceView(int Seconds) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.NextRace(paint, Seconds);
}

/// <summary>Shown from the first racer's finish until this PC's player is in too.</summary>
internal sealed record FinishView(int Seconds) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.FinishCountdown(paint, Seconds);
}

/// <summary>The question whether to leave, over whatever else is up.</summary>
/// <param name="Question">The question.</param>
/// <param name="Cost">What leaving costs in the season, or null for nothing.</param>
/// <param name="OnLeave">Whether the cursor is on LEAVE.</param>
internal sealed record LeaveView(string Question, string? Cost, bool OnLeave) : ScreenView
{
    public override void Draw(Painter paint)
    {
        string answers = OnLeave ? "  STAY   > LEAVE" : "> STAY     LEAVE";
        if (Cost is null)
        {
            paint.MessageBox(Question, answers);
        }
        else
        {
            paint.MessageBox(Question, Cost, answers);
        }
    }
}

/// <summary>What the cup just finished gave this player in the season.</summary>
internal sealed record SeasonView(NetplayResult Result) : ScreenView
{
    public override void Draw(Painter paint) =>
        OnlineScreens.SeasonPoints(paint, Result.Place, Result.Points, Result.Bonus, Result.Total);
}

/// <summary>A page of a server's leaderboard for the season.</summary>
internal sealed record LeaderboardView(string Server, params NetplayBoardRow[] Rows) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.Leaderboard(paint, Server, Rows);
}

/// <summary>The leaderboard when there is nothing to list.</summary>
internal sealed record LeaderboardMessageView(string Server, string Line) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.LeaderboardMessage(paint, Server, Line);
}
