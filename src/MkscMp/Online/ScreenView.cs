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

/// <summary>A menu with a cursor.</summary>
internal sealed record MenuView(string? Question, IReadOnlyList<string> Choices, int Cursor, string? Note) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.Menu(paint, Question, Choices, Cursor, Note);
}

/// <summary>A message the player reads and closes.</summary>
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
    public override void Draw(Painter paint) =>
        OnlineScreens.Vote(paint, Title, Cards, Cursor, Drawn, SecondsLeft, Players, OverRace, Notice);
}

/// <summary>The seconds to a cup's next race, on the results.</summary>
internal sealed record NextRaceView(int Seconds) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.NextRace(paint, Seconds);
}

/// <summary>The seconds left to finish the race.</summary>
internal sealed record FinishView(int Seconds) : ScreenView
{
    public override void Draw(Painter paint) => OnlineScreens.FinishCountdown(paint, Seconds);
}

/// <summary>The question whether to leave, over whatever else is up.</summary>
internal sealed record LeaveView(string Question, bool OnLeave) : ScreenView
{
    public override void Draw(Painter paint) =>
        paint.MessageBox(Question, OnLeave ? "  STAY   > LEAVE" : "> STAY     LEAVE");
}
