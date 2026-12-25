using ADMG101.ModApi.Netplay;

namespace MkscMp.Tests;

/// <summary>A room a test moves by hand. It keeps what the plugin asked for.</summary>
internal sealed class FakeRoom : INetplayRoom
{
    public bool IsAvailable { get; set; } = true;

    public string ServerName { get; set; } = "";

    public NetplayState State { get; private set; } = NetplayState.None;

    public List<string> Asked { get; } = [];

    /// <summary>What the next request for the season's board gets.</summary>
    public Task<IReadOnlyList<NetplayBoardRow>> Board { get; set; } = Task.FromResult<IReadOnlyList<NetplayBoardRow>>([]);

    public event Action<NetplayState>? Changed;

    public event Action<int, long>? SeatLeft { add { } remove { } }

    public event Action<long>? Desynced { add { } remove { } }

    public long RoundFrame => 0;

    /// <summary>Gives the plugin the room's next state.</summary>
    public void Become(NetplayState state)
    {
        State = state;
        Changed?.Invoke(state);
    }

    public void Find(string mode, string settings, int capacity, int inputBytes) => Find(mode, settings, capacity, inputBytes, 1);

    public void Find(string mode, string settings, int capacity, int inputBytes, int setLength) =>
        Asked.Add($"find {mode} {settings} {capacity} {setLength}");

    public void OpenPrivate(string mode, string settings, int capacity, int inputBytes) =>
        OpenPrivate(mode, settings, capacity, inputBytes, 1);

    public void OpenPrivate(string mode, string settings, int capacity, int inputBytes, int setLength) =>
        Asked.Add($"private {mode} {settings} {capacity} {setLength}");

    public void Start() => Asked.Add("start");

    public void Pick(int pick) => Asked.Add($"pick {pick}");

    public void SetChoice(int choice) => Asked.Add($"racer {choice}");

    public void Leave() => Asked.Add("leave");

    public void BeginRound() => throw new NotSupportedException();

    public bool TryGetInputs(Span<byte> inputs) => throw new NotSupportedException();

    public bool IsPlaying(int seat) => true;

    public void ReportHash(ulong hash) => throw new NotSupportedException();

    public void EndRound() => throw new NotSupportedException();

    public void EndRound(int restSeconds) => throw new NotSupportedException();

    public Task<IReadOnlyList<NetplayBoardRow>> SeasonBoardAsync(string mode)
    {
        Asked.Add($"board {mode}");
        return Board;
    }
}
