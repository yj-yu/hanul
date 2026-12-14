using Hanul.Sim.Campaign.People;

namespace Hanul.Shared.Presentation;

/// <summary>A retreat comparison bound to the journal evidence, direction and remaining displayed itinerary.</summary>
public readonly record struct NextUpBanditRetreat(int Hero, int Origin, JournalEntry Evidence, int BlockedStop,
    int Destination, string? PinnedStops)
{
    public static NextUpBanditRetreat? Resolve(int hero, int origin, JournalEntry evidence, int blockedStop,
        IReadOnlyList<int>? stops, int leg, bool battlePending, bool autoResolving, bool innOpen)
    {
        if (hero < 0 || origin < 0 || blockedStop < 0 || blockedStop == origin
            || evidence.Region != origin || evidence.Value < 0
            || evidence.Kind is not (JournalKind.BanditRetreat or JournalKind.BanditReportRetreat)
            || battlePending || autoResolving || innOpen)
        {
            return null;
        }

        // Only a pin continuing through the blocked stop changes the comparison's destination.
        if (stops is not null && leg >= 0 && leg < stops.Count && stops[leg] == blockedStop)
        {
            return new NextUpBanditRetreat(hero, origin, evidence, blockedStop, stops[^1],
                string.Join(",", stops.Skip(leg)));
        }

        return new NextUpBanditRetreat(hero, origin, evidence, blockedStop, blockedStop, null);
    }

    public bool Matches(NextUpBanditRetreat? current) => current == this;

    public string Identity => $"bandit-retreat:{Hero}:{Origin}:{Evidence.Day}:{(int)Evidence.Kind}:{Evidence.Site}:{Evidence.Value}:"
        + $"{BlockedStop}:{Destination}:{PinnedStops ?? "direct"}";
}
