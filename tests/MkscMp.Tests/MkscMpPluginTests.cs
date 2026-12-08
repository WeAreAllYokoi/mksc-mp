using System.Text.Json;
using ADMG101.ModApi;
using ADMG101.ModApi.Plugins;

namespace MkscMp.Tests;

/// <summary>
/// The plugin against its mod.json and its ModApi: one plugin class, for Super Circuit, built against the ModApi it
/// references, with one version everywhere.
/// </summary>
public sealed class MkscMpPluginTests
{
    [Fact]
    public void ThePluginServesSuperCircuit() => Assert.Equal("mksc", new MkscMpPlugin().GameId);

    [Fact]
    public void ItIsBuiltAgainstTheModApiItReferences()
    {
        var version = typeof(IGamePlugin).Assembly.GetName().Version!;
        Assert.Equal(new SemanticVersion(version.Major, version.Minor, version.Build), new MkscMpPlugin().ApiVersion);
    }

    [Fact]
    public void TheLogLineGivesTheVersionTheAssemblyWasBuiltAs()
    {
        var version = typeof(MkscMpPlugin).Assembly.GetName().Version!;
        Assert.Equal(MkscMpPlugin.Version, $"{version.Major}.{version.Minor}.{version.Build}");
    }

    [Fact]
    public void TheModManifestMatchesThePlugin()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "mod.json")));
        Assert.Equal(MkscMpPlugin.ModGameId, manifest.RootElement.GetProperty("game_id").GetString());
        Assert.Equal(MkscMpPlugin.Version, manifest.RootElement.GetProperty("version").GetString());
    }

    [Fact]
    public void TheAssemblyDeclaresExactlyOnePlugin()
    {
        var plugins = typeof(MkscMpPlugin).Assembly.GetExportedTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IGamePlugin).IsAssignableFrom(type));
        Assert.Single(plugins);
    }
}
