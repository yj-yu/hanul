using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A planned journey on the hero's known map, with current ride time and scheduled gate fees.</summary>
public sealed record RoadItinerary(IReadOnlyList<int> Regions, int Ticks, int GateFees);

public sealed partial class CampaignWorld
{
    /// <summary>Finds the fastest known itinerary and, where it saves silver, an alternative with lower gate fees.</summary>
    public IReadOnlyList<RoadItinerary> RoadItineraries(Character hero, int destination)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int here = LocationOf(hero);
        if (!IsHero(hero.Id) || !MayTravel(hero) || hero.TravelTo >= 0 || ExplorerOf(hero.Id) is not { } explorer
            || (uint)destination >= (uint)_regions.Length || destination == here
            || explorer.Regions[destination] == RegionKnowledge.Unknown)
        {
            return Array.Empty<RoadItinerary>();
        }

        RoadSearch fastest = SearchKnownRoads(hero, here, explorer, destination, cheapest: false);
        if (fastest.Ticks[destination] == int.MaxValue)
        {
            return Array.Empty<RoadItinerary>();
        }

        RoadItinerary fast = Path(fastest);
        if (fast.GateFees == 0)
        {
            return new[] { fast };
        }

        RoadSearch cheapest = SearchKnownRoads(hero, here, explorer, destination, cheapest: true);
        return cheapest.Fees[destination] < fast.GateFees
            ? new[] { fast, Path(cheapest) }
            : new[] { fast };

        RoadItinerary Path(RoadSearch search)
        {
            var regions = new List<int> { destination };
            for (int at = destination; at != here;)
            {
                at = search.Previous[at];
                regions.Add(at);
            }
            regions.Reverse();
            return new RoadItinerary(regions.ToArray(), search.Ticks[destination], search.Fees[destination]);
        }
    }

    private readonly record struct RoadSearch(int[] Ticks, int[] First, int[] Previous, int[] Fees);

    private RoadSearch SearchKnownRoads(Character hero, int here, Explorer explorer, int destination = -1, bool cheapest = false)
    {
        int[] ticks = new int[_regions.Length];
        int[] first = new int[_regions.Length];
        int[] previous = destination >= 0 ? new int[_regions.Length] : Array.Empty<int>();
        int[] fees = destination >= 0 ? new int[_regions.Length] : Array.Empty<int>();
        Array.Fill(ticks, int.MaxValue);
        Array.Fill(first, -1);
        ticks[here] = 0;
        var result = new RoadSearch(ticks, first, previous, fees);
        if (!MayTravel(hero))
        {
            return result;
        }

        var frontier = new PriorityQueue<int, (int Primary, int Secondary, int Region)>();
        frontier.Enqueue(here, (0, 0, here));
        while (frontier.TryDequeue(out int from, out var priority))
        {
            if (priority != (cheapest ? (fees[from], ticks[from], from) : (ticks[from], 0, from)))
            {
                continue;
            }

            if (from == destination)
            {
                break;
            }

            foreach (int next in _links[from])
            {
                if (explorer.Regions[next] == RegionKnowledge.Unknown)
                {
                    continue;
                }

                long travel = (long)ticks[from] + HeroRideTicks(hero, from, next);
                if (travel >= int.MaxValue)
                {
                    continue;
                }

                int totalTicks = (int)travel;
                int totalFees = destination >= 0 ? fees[from] + HeroToll(hero, WayBetween(from, next)) : 0;
                bool better = cheapest && ticks[next] != int.MaxValue && totalFees != fees[next]
                    ? totalFees < fees[next]
                    : totalTicks < ticks[next];
                if (!better)
                {
                    continue;
                }

                ticks[next] = totalTicks;
                first[next] = from == here ? next : first[from];
                if (destination >= 0)
                {
                    previous[next] = from;
                    fees[next] = totalFees;
                }
                frontier.Enqueue(next, cheapest ? (totalFees, totalTicks, next) : (totalTicks, 0, next));
            }
        }

        return result;
    }
}
