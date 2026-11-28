namespace Hanul.Sim.Core;

/// <summary>
/// Everything needed to reproduce a session: the seed, the content version the session ran with and the
/// ordered command log. Per-tick hashes are optional and let a verifier find the first diverging tick.
/// Command (de)serialization is game-specific and lives next to the command types.
/// </summary>
public sealed class ReplayLog
{
    public ReplayLog(ulong seed, string contentVersion)
    {
        Seed = seed;
        ContentVersion = contentVersion ?? throw new ArgumentNullException(nameof(contentVersion));
    }

    public ulong Seed { get; }

    public string ContentVersion { get; }

    public List<SimCommand> Commands { get; } = new();

    public List<ulong> TickHashes { get; } = new();

    /// <summary>Returns the first tick whose hash differs from <paramref name="other"/>, or -1 when none differ.</summary>
    public int FirstDivergence(ReplayLog other)
    {
        ArgumentNullException.ThrowIfNull(other);
        int shared = System.Math.Min(TickHashes.Count, other.TickHashes.Count);
        for (int i = 0; i < shared; i++)
        {
            if (TickHashes[i] != other.TickHashes[i])
            {
                return i;
            }
        }

        return TickHashes.Count == other.TickHashes.Count ? -1 : shared;
    }
}
