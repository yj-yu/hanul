namespace Hanul.Sim.Content;

/// <summary>
/// Where a person of the road comes from (a hunter, a fallen noble, a deserter): it decides which ability grows with
/// their victories as a companion and shifts the joining fee, the daily wage and the goodwill they start with.
/// </summary>
public sealed record BackgroundDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>The ability (lowercase name) the person is best at for this background to fit, and that grows as a companion wins.</summary>
    public required string Growth { get; init; }

    /// <summary>Percent added to (or taken off) the joining fee.</summary>
    public int FeePercent { get; init; }

    /// <summary>Silver added to (or taken off) the daily wage; a wage never falls below one.</summary>
    public int Wage { get; init; }

    /// <summary>Goodwill added to (or taken off) what a new companion starts with.</summary>
    public int Loyalty { get; init; }
}
