using ADMG101.ModApi;
using ADMG101.ModApi.UI;
using MkscMp.Screens;

namespace MkscMp.Online;

/// <summary>
/// Shows the online screens over the game's picture. The game's thread hands it finished views; the window draws them on
/// its own.
/// </summary>
internal sealed class OnlineLayer(ArtLibrary art) : IUiLayer
{
    private volatile IReadOnlyList<ScreenView> _views = [];

    public UiSpace Space => UiSpace.GameScreen;

    public bool IsVisible => _views.Count > 0;

    public void Show(IReadOnlyList<ScreenView> views) => _views = views;

    public void Draw(UiCanvas canvas)
    {
        var paint = new Painter(canvas, art);
        foreach (ScreenView view in _views)
        {
            view.Draw(paint);
        }
    }

    /// <summary>The screens read the game's own buttons, so they never ask for the focus this comes with.</summary>
    public void Input(IReadOnlySet<ModKey> actions) { }
}
