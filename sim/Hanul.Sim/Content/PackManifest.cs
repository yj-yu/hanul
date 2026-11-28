namespace Hanul.Sim.Content;

/// <summary>pack.json: identity and version of a content pack.</summary>
public sealed record PackManifest
{
    public required string Id { get; init; }

    public required string Namespace { get; init; }

    public required string Version { get; init; }

    /// <summary>Monotonic number recorded in replays; bumped whenever a balance value changes.</summary>
    public required int ContentVersion { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public IReadOnlyList<string> Authors { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Dependencies { get; init; } = Array.Empty<string>();
}
