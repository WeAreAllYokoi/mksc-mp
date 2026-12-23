using System.Reflection;
using ADMG101.ModApi;
using ADMG101.ModApi.Plugins;

namespace MkscMp;

/// <summary>
/// The game plugin for online Super Circuit races. It installs the engine when the host gives it the room API.
/// </summary>
public sealed class MkscMpPlugin : IGamePlugin
{
    /// <summary>The mod game id of Mario Kart: Super Circuit.</summary>
    public const string ModGameId = "mksc";

    /// <summary>The plugin's version, as its mod.json gives it.</summary>
    internal const string Version = "0.1.0";

    private IPluginContext? _context;

    public string GameId => ModGameId;

    /// <summary>The ModApi version the plugin was built against: Directory.Build.props' AdmgModApiVersion.</summary>
    public SemanticVersion ApiVersion { get; } = BuiltAgainst();

    /// <summary>The plugin needs no API descriptor: it finds the game's functions by name in Install.</summary>
    public bool Register(IPluginContext context)
    {
        _context = context;
        return true;
    }

    public void Install(IPluginContext context)
    {
        if (context.Netplay is { } room)
        {
            new Engine(context, room).Install();
        }
    }

    public void ModsLoaded(IPluginContext context) { }

    public void Freezing(IPluginContext context) { }

    public void Prepared(IPluginContext context) { }

    public string Describe() =>
        $"Super Circuit Online {Version} for {_context?.GameId ?? "no game"}; room API "
        + (_context?.Netplay is null ? "unavailable." : "available.");

    private static SemanticVersion BuiltAgainst()
    {
        string version = typeof(MkscMpPlugin).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == "AdmgModApiVersion").Value
            ?? throw new InvalidOperationException("The plugin was built without its ModApi version.");
        int[] parts = [.. version.Split('.').Select(int.Parse)];
        return new SemanticVersion(parts[0], parts[1], parts[2]);
    }
}
