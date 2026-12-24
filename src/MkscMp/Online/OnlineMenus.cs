using System.Buffers.Binary;
using ADMG101.ModApi.Guest;
using ADMG101.ModApi.Netplay;
using ADMG101.ModApi.Plugins;
using ADMG101.ModApi.Symbols;

namespace MkscMp.Online;

/// <summary>
/// Puts the online flow into the game: ONLINE on the title screen, the mod's pages where the game's menu has its own, the
/// game's class and racer screens between them, and the player's own buttons for all of it.
/// </summary>
/// <remarks>
/// The single-player menu (spm_main) runs one function for each of its steps, and what each returns decides the next. So the
/// online pages run inside those functions: the first step shows the mod's pages and the game's class page, the second the
/// game's racer screen, and the third, the game's cup screen, waits for the room.
/// </remarks>
internal sealed class OnlineMenus(IPluginContext context, INetplayRoom room, OnlineFlow flow)
{
    private const uint AllKeys = 0x3FF;
    private const int PulseFrames = 16;

    private readonly byte[] _label = context.StoredRom is { } rom ? TitleLabel.Draw(rom.Span) : [];
    private IGameFunctions? _functions;
    private ushort _heldBefore = (ushort)AllKeys;
    private int _pulse;
    // The game's own online screen now running, or Off
    private OnlineStep _running = OnlineStep.Off;
    // The flow has gone on from it, and the game is being taken out of it
    private bool _leaving;

    private IGameFunctions Functions => _functions ?? throw new InvalidOperationException("The menus aren't installed.");

    /// <summary>
    /// Whether the game's screen has to stay out of sight: it is on its way out, through pages the online menus don't have.
    /// </summary>
    public bool Hidden => _leaving;

    /// <summary>What the engine checks for before it hooks anything, so a build without one fails with its name.</summary>
    public static IReadOnlyList<string> Required { get; } =
    [
        "title_loadGraphics", "multilink_main", "sub_8004860", "sub_8007138", "sub_800AF94", "main_frameProc", "m4aSongNumStart",
    ];

    public void Install(IGameFunctions functions, Action<string, Action> guard)
    {
        _functions = functions;
        functions.Wrap("title_loadGraphics", (guest, next) => guard("title_loadGraphics", () =>
        {
            next();
            uint title = guest.Read32(Game.TitleStatePointer);
            guest.Write8(title + Game.TitleOptions + Game.TitleOptionSize, Game.TitleOptionLink);
            // Sprite memory takes no single bytes
            for (int i = 0; i < _label.Length; i += sizeof(uint))
            {
                guest.Write32(TitleLabel.Address + (uint)i, BinaryPrimitives.ReadUInt32LittleEndian(_label.AsSpan(i)));
            }
        }));
        functions.Wrap("multilink_main", (guest, _) => guard("multilink_main", () =>
        {
            flow.Open();
            OpenMenuScene(guest);
        }));
        functions.Wrap("sub_8004860", (guest, next) => guard("sub_8004860", () => RunPages(guest, next)));
        functions.Wrap("sub_8007138", (guest, next) => guard("sub_8007138", () => RunRacerScreen(guest, next)));
        functions.Wrap("sub_800AF94", (guest, next) => guard("sub_800AF94", () => RunRoom(guest, next)));
    }

    /// <summary>Goes from any scene to the start of the game's menu, where the flow's pages are.</summary>
    public static void OpenMenuScene(GuestContext guest)
    {
        guest.Write16(Game.MenuStartStep, 0);
        ChangeScene(guest, Game.MenuScene);
    }

    /// <summary>Ends the running scene's function in favour of another scene, as the game's own do.</summary>
    public static void ChangeScene(GuestContext guest, uint scene)
    {
        guest.Write32(Game.SceneState, scene);
        byte changes = guest.Read8(Game.SceneState + Game.SceneChanges);
        guest.Write8(Game.SceneState + Game.SceneChanges, (byte)((changes + 1) & 7));
        guest.Registers.R0 = 1;
    }

    /// <summary>Plays one of the menus' sounds.</summary>
    public void Play(GuestContext guest, MenuSound? sound)
    {
        if (sound is { } played)
        {
            Functions.CallUnvalidated(guest, "m4aSongNumStart", (uint)played);
        }
    }

    /// <summary>
    /// Takes the player's buttons once a frame, right after the game read them. The pad is read directly, because in a
    /// room's race the game's own buttons come from the room.
    /// </summary>
    public void Update(GuestContext guest, uint? scene, bool inRound)
    {
        ushort held = (ushort)(~guest.Read16(Game.KeyInput) & AllKeys);
        var pressed = (Keys)(held & ~_heldBefore);
        _heldBefore = held;
        if (_running == OnlineStep.RacerScreen && CursorRacer(guest) is { } racer)
        {
            flow.RacerHighlighted(racer);
        }
        flow.Press(pressed, inRound);
        _leaving |= _running != OnlineStep.Off && _running != flow.Step;
        Play(guest, flow.TakeSound());
        Steer(guest, scene);
    }

    /// <summary>
    /// Takes the game to where the flow is when something other than the player moved it: a friend's room opening, or a room
    /// that is gone.
    /// </summary>
    private void Steer(GuestContext guest, uint? scene)
    {
        if (flow.Step is OnlineStep.Off or OnlineStep.Room)
        {
            return;
        }
        uint? key = scene switch
        {
            // A round has this player's seat: the racer under the cursor is the one they race
            Game.MenuScene when _running == flow.Step && !_leaving => flow is { Step: OnlineStep.RacerScreen, Seated: true } ? Game.KeyA : null,
            Game.MenuScene or Game.GhostScene => Game.KeyB,
            _ => Game.KeyA,
        };
        if (scene == Game.TitleScene)
        {
            uint title = guest.Read32(Game.TitleStatePointer);
            for (uint i = 0; title != 0 && i < Game.TitleOptionCount; i++)
            {
                guest.Write8(title + Game.TitleOptions + i * Game.TitleOptionSize, Game.TitleOptionLink);
            }
        }
        else if (scene == Game.RaceScene)
        {
            guest.Write8(Game.RaceState + Game.RaceExit, Game.ExitToMenu);
            guest.Write32(Game.RaceSceneOver, 1);
        }
        if (key is { } wanted)
        {
            guest.Write16(Game.KeyPressed, (ushort)(_pulse++ % PulseFrames == 0 ? wanted : 0));
        }
    }

    // The menu's first step: its mode and class pages
    private void RunPages(GuestContext guest, Action next)
    {
        uint menu = guest.Registers.R0;
        if (flow.Step == OnlineStep.Off)
        {
            next();
            // Leaving for the title screen, the game has faded the picture out and nothing here fades it in again. If a
            // friend's room opened meanwhile, the title screen brings the player back (Steer).
            if (flow.Step == OnlineStep.Off || guest.Registers.R0 == 0)
            {
                return;
            }
        }
        while (true)
        {
            switch (flow.Step)
            {
                case OnlineStep.Off:
                    guest.Registers.R0 = 0;
                    return;
                case OnlineStep.Menu:
                    Functions.CallUnvalidated(guest, "main_frameProc");
                    break;
                case OnlineStep.ClassScreen:
                    // Coming back to Grand Prix, the game opens this step on the class page
                    guest.Write32(menu + Game.MenuMode, 0);
                    (guest.Registers.R0, guest.Registers.R1) = (menu, 1);
                    if (Run(guest, OnlineStep.ClassScreen, next))
                    {
                        flow.ClassPicked((int)guest.Read32(menu + Game.MenuClass));
                    }
                    break;
                default:
                    guest.Write32(menu + Game.MenuMode, 0);
                    guest.Registers.R0 = 1;
                    return;
            }
        }
    }

    private void RunRacerScreen(GuestContext guest, Action next)
    {
        uint menu = guest.Registers.R0;
        if (flow.Step == OnlineStep.Off)
        {
            next();
            return;
        }
        if (flow.Step == OnlineStep.RacerScreen)
        {
            // The class page, which usually loads the background, may not have been shown, so this screen loads all of its own
            guest.Registers.R1 = 1;
            guest.Write32(menu + Game.MenuPlayersTab, Game.MenuNoTab);
            if (Run(guest, OnlineStep.RacerScreen, next))
            {
                flow.RacerPicked(guest.Registers.R0 == 0 ? null : MenuRacer.From(guest.Read32(menu + Game.MenuRacerIndex)));
            }
        }
        guest.Registers.R0 = flow.Step == OnlineStep.Room ? 1u : 0;
    }

    // The menu's third step: its cup screen, where an online player waits for the room instead
    private void RunRoom(GuestContext guest, Action next)
    {
        if (flow.Step == OnlineStep.Off)
        {
            next();
            return;
        }
        while (flow.Step == OnlineStep.Room && !flow.Seated)
        {
            Functions.CallUnvalidated(guest, "main_frameProc");
        }
        guest.Registers.R0 = flow.Step == OnlineStep.Room ? 1u : 0;
        if (flow.Step == OnlineStep.Room)
        {
            context.Mod.Log.Info($"mksc-mp: seated in round {room.State.Round}, leaving the menu");
        }
    }

    // Runs one of the game's screens; false when the flow went on without it, so what it returned means nothing
    private bool Run(GuestContext guest, OnlineStep step, Action next)
    {
        (_running, _leaving) = (step, false);
        try
        {
            // The way out of the class page goes back past picking the number of players, which leaves none, and a page with
            // no players never fades in
            guest.Write32(guest.Registers.R0 + Game.MenuLastPlayer, 0);
            next();
            return !_leaving;
        }
        finally
        {
            (_running, _leaving) = (OnlineStep.Off, false);
        }
    }

    private static int? CursorRacer(GuestContext guest)
    {
        uint menu = guest.Read32(Game.MenuStatePointer);
        uint place = menu == 0 ? uint.MaxValue : guest.Read32(menu + Game.MenuRacerCursor);
        return place < Game.MenuRacerPlaces
            ? MenuRacer.From(guest.Read32(Game.MenuRacers + place * Game.MenuRacerSize + Game.MenuRacerNumber))
            : null;
    }
}
