using ADMG101.ModApi;

namespace MkscMp.Screens;

/// <summary>
/// The screens' pictures by name. A UI layer draws whole pictures by resource key, so every letter and portrait is one.
/// </summary>
internal sealed class ArtLibrary
{
    public const string Backdrop = "backdrop";
    public const string MessageBox = "message-box";
    public const string Console = "console";
    public const string Head = "head";
    public const string RandomCard = "random";

    private readonly string _namespace;
    private readonly Dictionary<string, Picture> _pictures = [];
    private readonly Dictionary<char, (int First, int Width)> _titleSpans = [];

    public ArtLibrary(GameArt art, string modId)
    {
        _namespace = modId;
        _pictures[Backdrop] = art.Backdrop();
        _pictures[MessageBox] = art.MessageBox();
        _pictures[Console] = art.Console();
        _pictures[Head] = art.Head();
        _pictures[RandomCard] = DrawRandomCard(art);
        foreach (LetterStyle style in Enum.GetValues<LetterStyle>())
        {
            for (char c = GameArt.FirstLetter; c <= GameArt.LastLetter; c++)
            {
                _pictures[LetterName(c, style)] = art.Letter(c, style);
            }
        }
        for (char c = 'A'; c <= 'Z'; c++)
        {
            Picture letter = art.TitleLetter(c);
            (int first, int last) = letter.VisibleColumns();
            _titleSpans[c] = (first, last - first + 1);
            _pictures[TitleName(c)] = letter.Crop(first, 0, last - first + 1, letter.Height);
        }
        for (int i = 0; i < 10; i++)
        {
            _pictures[DigitName(i)] = art.Digit(i);
        }
        for (int i = 0; i < GameArt.Racers; i++)
        {
            _pictures[PortraitName(i)] = art.Portrait(i);
            _pictures[FaceName(i)] = art.Face(i);
        }
        for (int i = 0; i < RaceSpec.Courses; i++)
        {
            _pictures[CourseName(i)] = art.Course(i);
            _pictures[CourseLabel(i)] = art.CourseName(i);
        }
        for (int i = 0; i < RaceSpec.Arenas; i++)
        {
            _pictures[ArenaName(i)] = art.Arena(i);
            _pictures[ArenaLabel(i)] = art.ArenaName(i);
        }
    }

    public IReadOnlyDictionary<string, Picture> Pictures => _pictures;

    public static string PortraitName(int racer) => $"racer/{racer}";

    public static string FaceName(int racer) => $"face/{racer}";

    public static string CourseName(int course) => $"course/{course}";

    public static string CourseLabel(int course) => $"course-name/{course}";

    public static string ArenaName(int arena) => $"arena/{arena}";

    public static string ArenaLabel(int arena) => $"arena-name/{arena}";

    public static string DigitName(int digit) => $"digit/{digit}";

    public static string LetterName(char letter, LetterStyle style) => $"letter/{(int)style}/{(int)letter}";

    public static string TitleName(char letter) => $"title/{letter}";

    /// <summary>A title capital's width without its empty columns.</summary>
    public int TitleWidth(char letter) => _titleSpans[letter].Width;

    public ModKey Key(string name) => ModKey.Of(_namespace, name);

    /// <summary>Adds every picture to the runtime's resources.</summary>
    public void Register(Mod mod)
    {
        foreach ((string name, Picture picture) in _pictures)
        {
            mod.Resources.Add(mod, Key(name), "rgba8", picture.ToResource);
        }
    }

    // The game draws its turning question block as it runs, so the card is the dialog's question mark, enlarged, on blue
    private static Picture DrawRandomCard(GameArt art)
    {
        const int Scale = 3;
        Picture card = GameArt.BlankCard();
        Picture mark = art.Letter('?', LetterStyle.Dialog);
        int left = (card.Width - mark.Width * Scale) / 2, top = (card.Height - mark.Height * Scale) / 2;
        for (int y = 0; y < mark.Height * Scale; y++)
        {
            for (int x = 0; x < mark.Width * Scale; x++)
            {
                int i = (y / Scale * mark.Width + x / Scale) * 4;
                if (mark.Pixels[i + 3] != 0)
                {
                    card.Set(left + x, top + y, (uint)(mark.Pixels[i] << 16 | mark.Pixels[i + 1] << 8 | mark.Pixels[i + 2]));
                }
            }
        }
        return card;
    }
}
