using ADMG101.ModApi.Netplay;
using MkscMp.Online;
using MkscMp.Screens;

namespace MkscMp.Tests;

/// <summary>
/// Draws every online screen from a real ROM. Set MKSC_ROM to a Mario Kart: Super Circuit (USA) ROM to run these, and
/// MKSC_SCREENS to a folder to keep the pictures (240x160 RGBA).
/// </summary>
public sealed class OnlineScreensTests
{
    private const int Mario = 0, Bowser = 2, Peach = 3, DonkeyKong = 4, Wario = 5, Toad = 6, Yoshi = 7, Luigi = 1;

    private static readonly Lazy<ArtLibrary?> Art = new(() =>
        Environment.GetEnvironmentVariable("MKSC_ROM") is { Length: > 0 } path
            ? new ArtLibrary(new GameArt(File.ReadAllBytes(path)), "mksc-mp")
            : null);

    private static readonly RoomPlayer[] Three = [new(Mario, true, 1), new(Yoshi, false, 0), new(Toad, false)];

    private static readonly RoomPlayer[] Seven =
    [
        new(Mario, true), new(Yoshi, false), new(Toad, false), new(Peach, false, 3), new(Bowser, false),
        new(DonkeyKong, false, 2), new(Wario, false),
    ];

    private static readonly VoteCard Random = new(ArtLibrary.RandomCard, null, "RANDOM");

    private static readonly VoteCard[] Courses = [Course(1), Course(0), Course(9), Random];

    private static readonly VoteCard[] Arenas = [Arena(0), Arena(1), Arena(3), Random];

    private static readonly VoteCard[] Cups =
        [new(ArtLibrary.CourseName(0), null, "MUSHROOM CUP"), new(ArtLibrary.CourseName(4), null, "FLOWER CUP"), new(ArtLibrary.CourseName(12), null, "STAR CUP"), Random];

    private static readonly NetplayBoardRow[] Rows =
    [
        new(1, "GREENSHELL", 212, 14, Yoshi, false), new(2, "KINOPIO", 198, 12, Toad, false), new(3, "REDCAP", 190, 11, Mario, false),
        new(4, "BARREL", 171, 9, DonkeyKong, false), new(5, "PLAYER ONE", 142, 8, Mario, true), new(6, "GOLDTOOTH", 133, 6, Wario, false),
        new(7, "SIXTEEN_LETTERS1", 1120, 16, Peach, false), new(8, "SPIKES", 97, 4, Bowser, false), new(9, "MANSION", 88, 3, null, false),
        new(100, "SEVENTEEN_LETTERS", 75, 2, Luigi, false),
    ];

    private static readonly Dictionary<string, Action<Painter>> Screens = new()
    {
        ["public"] = p => OnlineScreens.Menu(p, null, ["PUBLIC", "PRIVATE"], 0),
        ["private"] = p => OnlineScreens.Menu(p, null, ["PUBLIC", "PRIVATE"], 1, "ONLY FRIENDS CAN JOIN."),
        ["mode"] = p => OnlineScreens.Menu(p, null, ["MARIO GP", "VS", "BATTLE"], 0),
        ["gp"] = p => OnlineScreens.Menu(p, null, ["RACE", "LEADERBOARD"], 0),
        ["looking"] = p => OnlineScreens.Waiting(p, [Mario], "LOOKING FOR RACERS."),
        ["first-vote"] = p => new VoteView("CHOOSE A COURSE", Courses, 1, null, 14, Three, false, null).Draw(p),
        ["extra-courses"] = p => new VoteView("CHOOSE A COURSE", [Course(20), Course(27), Course(34), Random], 1, null, 14, Three, true, null).Draw(p),
        ["extra-courses-2"] = p => new VoteView("CHOOSE A COURSE", [Course(23), Course(30), Course(5), Random], 0, null, 14, Three, true, null).Draw(p),
        ["extra-cups"] = p => new VoteView("CHOOSE A CUP", [.. new[] { 0, 5, 7 }.Select(c => Ballot.CardOf(RaceSpec.GrandPrixMode, c)), Random], 1, null, 14, Three, true, null).Draw(p),
        ["merged"] = p => new VoteView("CHOOSE A COURSE", Courses, 1, null, 12, Seven, false, "MORE RACERS JOINED!").Draw(p),
        ["cup-vote"] = p => new VoteView("CHOOSE A CUP", Cups, 0, null, 17, [new(Mario, true, 0), new(DonkeyKong, false, 0), new(Peach, false, 1), new(Yoshi, false, 2)], true, null).Draw(p),
        ["drawn"] = p => new VoteView("CHOOSE A COURSE", Courses, 1, 2, null, [new(Mario, true, 1), new(DonkeyKong, false, 2), new(Peach, false, 3), new(Yoshi, false, 0)], true, null).Draw(p),
        ["battle-vote"] = p => new VoteView("CHOOSE A COURSE", Arenas, 1, null, 16, [new(Mario, true, 1), new(Peach, false, 1), new(Yoshi, false, 2)], true, null).Draw(p),
        ["finish"] = p => OnlineScreens.FinishCountdown(p, 10),
        ["next-race"] = p => OnlineScreens.NextRace(p, 14),
        ["season"] = p => OnlineScreens.SeasonPoints(p, 1, 8, 6, 142),
        ["season-no-bonus"] = p => OnlineScreens.SeasonPoints(p, 4, 4, 0, 136),
        ["leaderboard"] = p => OnlineScreens.Leaderboard(p, "", Rows),
        ["no-scores"] = p => OnlineScreens.LeaderboardMessage(p, "", "NO SCORES YET."),
        ["server-public"] = p => OnlineScreens.Menu(p, null, ["PUBLIC", "PRIVATE"], 0, server: "ADMG-101"),
        ["server-other"] = p => OnlineScreens.Menu(p, null, ["PUBLIC", "PRIVATE"], 0, server: "Rainbow Road Club"),
        ["server-long"] = p => OnlineScreens.Menu(p, null, ["RACE", "LEADERBOARD"], 0, server: "The Mushroom Kingdom Racing Club"),
        ["server-accents"] = p => OnlineScreens.Menu(p, null, ["RACE", "LEADERBOARD"], 0, server: "Pokémon > Kärt Club"),
        ["server-search-failed"] = p => OnlineScreens.Menu(p, "COULDN'T FIND A RACE.", ["TRY AGAIN", "BACK"], 0, server: "Rainbow Road Club"),
        ["server-leaderboard"] = p => OnlineScreens.Leaderboard(p, "Rainbow Road Club", Rows),
        ["server-no-scores"] = p => OnlineScreens.LeaderboardMessage(p, "Rainbow Road Club", "NO SCORES YET."),
        ["scores-failed"] = p => OnlineScreens.LeaderboardMessage(p, "", "COULDN'T GET THE SCORES."),
        ["leave-warning"] = p => p.MessageBox("LEAVE THE CUP?", "YOU'LL GET A WARNING.", "> STAY     LEAVE"),
        ["leave-points"] = p => p.MessageBox("LEAVE THE CUP?", "YOU'LL LOSE 10 POINTS.", "> STAY     LEAVE"),
        ["leave-race"] = p => p.MessageBox("LEAVE THE RACE?", "> STAY     LEAVE"),
        ["idle"] = p => OnlineScreens.Message(p, "ONLINE", "YOU WERE TAKEN OUT FOR", "NOT RACING.", "YOU GOT A WARNING."),
        ["idle-points"] = p => OnlineScreens.Message(p, "ONLINE", "YOU WERE TAKEN OUT FOR", "NOT RACING.", "YOU LOST 10 POINTS."),
        ["search-failed"] = p => OnlineScreens.Menu(p, "COULDN'T FIND A RACE.", ["TRY AGAIN", "BACK"], 0),
        ["connection-lost"] = p => OnlineScreens.Message(p, "ONLINE", "THE CONNECTION WAS LOST."),
        ["signed-out"] = p => OnlineScreens.Message(p, "ONLINE", "SIGN IN TO ADMG-101 TO", "PLAY ONLINE."),
        ["computer-racers"] = p => OnlineScreens.Menu(p, "COMPUTER RACERS", ["ON", "OFF"], 0),
        ["host"] = p => OnlineScreens.Waiting(p, [Mario, Yoshi, Peach], "WAITING FOR RACERS.", "PRESS START TO RACE."),
        ["guest"] = p => OnlineScreens.Waiting(p, [Mario, Yoshi, Peach], "WAITING FOR THE HOST."),
        ["next-room-race"] = p => OnlineScreens.Waiting(p, [Mario, Yoshi, Peach, Toad], "WAITING FOR THE NEXT", "RACE."),
    };

    public static TheoryData<string> Names => [.. Screens.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void DrawsFromTheGamesOwnArt(string name)
    {
        ArtLibrary art = LoadArt();
        var canvas = new PictureCanvas(GameArt.ScreenWidth, GameArt.ScreenHeight, art);
        Screens[name](new Painter(canvas, art));
        Assert.NotEmpty(canvas.Drawn);
        if (Environment.GetEnvironmentVariable("MKSC_SCREENS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name + ".rgba"), canvas.Pixels);
        }
    }

    [Fact]
    public void EveryPictureOfTheRomHasSomethingInIt()
    {
        string[] empty = [.. LoadArt().Pictures.Where(p => p.Value.VisibleColumns().Last < 0).Select(p => p.Key)];
        Assert.All(empty, name => Assert.EndsWith($"/{(int)' '}", name)); // only the space
    }

    [Fact]
    public void AWiderScreenKeepsTheMenuInTheMiddleAndFillsItsMargins()
    {
        ArtLibrary art = LoadArt();
        const int Wide = 284, Margin = (Wide - GameArt.ScreenWidth) / 2;
        var narrow = new PictureCanvas(GameArt.ScreenWidth, GameArt.ScreenHeight, art);
        var wide = new PictureCanvas(Wide, GameArt.ScreenHeight, art);
        new Painter(narrow, art).Backdrop();
        new Painter(wide, art).Backdrop();
        for (int y = 0; y < GameArt.ScreenHeight; y++)
        {
            Assert.Equal(narrow.Pixels.AsSpan(y * GameArt.ScreenWidth * 4, GameArt.ScreenWidth * 4),
                wide.Pixels.AsSpan((y * Wide + Margin) * 4, GameArt.ScreenWidth * 4));
            // The margins go on with the 32-pixel pattern
            Assert.Equal(wide.Pixels.AsSpan(y * Wide * 4, Margin * 4), wide.Pixels.AsSpan((y * Wide + 32) * 4, Margin * 4));
            Assert.Equal(wide.Pixels.AsSpan((y * Wide + Wide - Margin) * 4, Margin * 4), wide.Pixels.AsSpan((y * Wide + Wide - Margin - 32) * 4, Margin * 4));
        }
    }

    [Theory]
    [InlineData(RaceSpec.GrandPrixMode)]
    [InlineData(RaceSpec.VsMode)]
    [InlineData(RaceSpec.BattleMode)]
    public void Every_card_a_room_can_offer_has_its_pictures(string mode)
    {
        ArtLibrary art = LoadArt();
        for (uint seed = 0; seed < 500; seed++)
        {
            foreach (VoteCard card in new Ballot(mode, seed).Cards)
            {
                Assert.Contains(card.Picture, art.Pictures.Keys);
                if (card.NamePicture is { } name)
                {
                    Assert.Contains(name, art.Pictures.Keys);
                }
            }
        }
    }

    [Fact]
    public void Each_Super_NES_course_has_a_map_and_a_name_of_its_own()
    {
        ArtLibrary art = LoadArt();
        IEnumerable<int> extra = Enumerable.Range(RaceSpec.CoursesPerTable, RaceSpec.Courses - RaceSpec.CoursesPerTable);
        Assert.Equal(RaceSpec.Courses - RaceSpec.CoursesPerTable, extra.Select(i => Convert.ToHexString(art.Pictures[ArtLibrary.CourseName(i)].Pixels)).Distinct().Count());
        Assert.Equal(RaceSpec.Courses - RaceSpec.CoursesPerTable, extra.Select(i => Convert.ToHexString(art.Pictures[ArtLibrary.CourseLabel(i)].Pixels)).Distinct().Count());
    }

    [Fact]
    public void The_title_label_fills_its_sprites_exactly()
    {
        LoadArt();
        byte[] label = TitleLabel.Draw(File.ReadAllBytes(Environment.GetEnvironmentVariable("MKSC_ROM")!));
        // Three 32x16 sprites and a 16x16 one, at 32 bytes a tile
        Assert.Equal((3 * 8 + 4) * 32, label.Length);
        Assert.Contains(label, b => b != 0);
    }

    private static VoteCard Course(int index) => new(ArtLibrary.CourseName(index), ArtLibrary.CourseLabel(index), "");

    private static VoteCard Arena(int index) => new(ArtLibrary.ArenaName(index), ArtLibrary.ArenaLabel(index), "");

    private static ArtLibrary LoadArt()
    {
        Assert.SkipWhen(Art.Value is null, "Set MKSC_ROM to a Super Circuit (USA) ROM.");
        return Art.Value!;
    }
}
