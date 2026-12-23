namespace MkscMp;

/// <summary>
/// FNV-1a 64-bit hash used to check race state determinism across peers.
/// </summary>
internal static class StateHash
{
    private const ulong OffsetBasis = 14695981039346656037UL;
    private const ulong Prime = 1099511628211UL;

    public static ulong Fnv1a(ReadOnlySpan<byte> data, ulong hash = OffsetBasis)
    {
        foreach (byte b in data)
        {
            hash ^= b;
            hash *= Prime;
        }
        return hash;
    }
}
