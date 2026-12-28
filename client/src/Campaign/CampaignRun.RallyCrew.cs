using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private readonly List<RallyCrew> _rallyCrews = [];
    internal int? VisitingMarketTown { get; set; }

    internal RallyCrew? MarketGrain(int region)
    {
        foreach (var crew in _rallyCrews)
            if (crew.Town == region) return crew;
        return null;
    }

    // Only the actual hiring tick can claim a cart. The view reads the claim,
    // never initiates work when a save is loaded or a gate is crossed.
    private void CheckRallyCrews(IReadOnlyList<RallyReport> waiting)
    {
        for (int i = _rallyCrews.Count - 1; i >= 0; --i)
        {
            var current = _rallyCrews[i];
            if (!World.HasRallyCrew(HeroId, current) || RecentRiceHandoff(current.Town) != null)
                _rallyCrews.RemoveAt(i);
        }
        for (int i = 0; i < waiting.Count; i++)
        {
            var report = waiting[i];
            int town = report.Offer.Town;
            if (VisitingMarketTown == town || ReturningWithWatch == report || RecentRiceHandoff(town) != null
                || ArrivedWatches.GetValueOrDefault(town) == report || MarketGrain(town) != null
                || Hero is not { IsAlive: true } hero
                || World.RecentMarketDelivery(hero, town)?.Day == report.Offer.Day
                || World.OpeningRallyCrew(report) is not { } crew) continue;
            if (WorkMeeting(town) is { } appointment
                && (appointment.Contact == crew.Giver || appointment.Contact == crew.Receiver)) continue;
            _rallyCrews.Add(crew);
        }
    }
}
