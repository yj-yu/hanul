using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>
/// Someone tries a stratagem (계책). A court (player id the faction) acts through its ruler or any grown member of
/// its court and pays from the treasury; a hero acts for themselves and pays from their purse. What
/// <see cref="Target"/> names depends on the kind: a person for slander, praise, discord and defection; the court
/// to be soured for a provocation (with <see cref="Other"/> the court it is soured against); the court to unsettle
/// for unrest; an army for sabotage and false orders; a region for an ambush.
/// </summary>
public sealed record StratagemCommand : SimCommand
{
    public required int OwnerId { get; init; }

    public required WileKind Kind { get; init; }

    public required int Target { get; init; }

    public int Other { get; init; } = -1;
}

/// <summary>The plotter lets a plot (암계) drop.</summary>
public sealed record AbandonPlotCommand : SimCommand
{
    public required int PlotId { get; init; }
}

public enum RumourInquiryAction : byte { Investigate, CorrectQuietly, NamePlanter, CheckWitness }

/// <summary>Investigate a rumour at the source, or act on a private report.</summary>
public sealed record RumourInquiryCommand : SimCommand
{
    public required int RumourId { get; init; }
    public required RumourInquiryAction Action { get; init; }
    public int WitnessRegion { get; init; } = -1;
}
