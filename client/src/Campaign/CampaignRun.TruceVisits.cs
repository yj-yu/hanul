using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal readonly record struct TruceVisit(int Person, int Region, int Ends, PersonTrailClue? Trail, int TravelTicks);
    private IReadOnlyList<TruceVisit> _truceVisits = Array.Empty<TruceVisit>();
    private (int Hero, int Here, int Tick)? _truceVisitKey;

    internal IReadOnlyList<TruceVisit> TruceVisits(bool refresh = false)
    {
        if (Hero is not { IsAlive: true } hero || !World.HasHouseTruceReviewWindow(hero))
            return Array.Empty<TruceVisit>();

        int here = StationaryTownOf(hero);
        if (here < 0)
            return Array.Empty<TruceVisit>();
        var key = (hero.Id, here, World.Tick / 30);
        if (!refresh && _truceVisitKey == key)
            return _truceVisits;
        _truceVisitKey = key;

        var trails = PersonTrailClues(hero, here);
        IReadOnlyList<int>? times = null;
        var visits = new List<(HouseConnection Tie, TruceVisit Visit)>();
        foreach (Character other in World.People)
        {
            if (other.Id == hero.Id || !other.IsAlive)
                continue;

            bool local = StationaryTownOf(other) == here;
            if (!local && !trails.ContainsKey(other.Id))
                continue;

            if (World.HouseTruceReviewWith(hero, other) is not { } review)
                continue;

            if (local)
            {
                if (World.HouseMeetingWith(hero, other) is { Kind: "house_truce_review" })
                    visits.Add((review.Tie, new TruceVisit(other.Id, here, review.Ends, null, 0)));
                continue;
            }

            PersonTrailClue clue = trails[other.Id];
            if (clue.Region == here)
                continue;

            times ??= World.KnownRoadTravelTicks(hero);
            if ((uint)clue.Region >= (uint)times.Count || times[clue.Region] == int.MaxValue)
                continue;

            int ticks = times[clue.Region];
            if ((long)World.Tick + ticks < (long)review.Ends * CampaignWorld.TicksPerDay)
                visits.Add((review.Tie, new TruceVisit(other.Id, clue.Region, review.Ends, clue, ticks)));
        }

        _truceVisits = visits.OrderBy(item => item.Visit.Ends)
            .ThenByDescending(item => item.Visit.Trail?.Day ?? int.MaxValue)
            .ThenBy(item => item.Visit.TravelTicks).ThenBy(item => item.Visit.Person)
            .DistinctBy(item => (item.Tie.HouseA, item.Tie.HouseB)).Select(item => item.Visit).ToArray();
        return _truceVisits;
    }
}
