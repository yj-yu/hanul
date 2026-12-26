using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal SavedRiceHandoff? LastRiceHandoff { get; set; }

    internal SavedRiceHandoff? RecentRiceHandoff(int region) =>
        LastRiceHandoff is { } handoff && handoff.Region == region && handoff.Fits(World, HeroId) ? handoff : null;
}
