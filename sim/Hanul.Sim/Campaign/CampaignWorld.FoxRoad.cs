using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>One packed meal buys a moon fox's lead. Road includes any normal resupply before the offering.</summary>
public readonly record struct FoxRoadOffer(int From, int To, RoadDepartureQuote Road);

public sealed partial class CampaignWorld
{
    /// <summary>Visible even to a traveller who still needs to fetch a meal from the market.</summary>
    public bool FoxWaitsAt(Character hero, int destination) => FoxRoute(hero, destination).HasValue;

    public FoxRoadOffer? QuoteFoxRoad(Character hero, int destination) =>
        IsHero(hero.Id) && DailyOf(hero.Id) is { Rations: > 0 } ? FoxRoute(hero, destination) : null;

    public RoadCampForecast? ForecastFoxCamp(Character hero, int destination) =>
        QuoteFoxRoad(hero, destination) is { } offer
            ? ForecastRoadCampOnLeg(hero, offer.From, offer.To, offer.Road.TravelTicks)
            : null;

    private FoxRoadOffer? FoxRoute(Character hero, int destination)
    {
        ArgumentNullException.ThrowIfNull(hero);
        bool daylight = HourOfDay is >= 6 and < 18;
        if (hero.TravelTo >= 0 || (!IsHero(hero.Id) && Tick != 0)
            || CharacterById(hero.Id) != hero || LocationOf(hero) != hero.Region
            || (daylight && RecentMarketDelivery(hero, hero.Region) is not { Working: false })
            || TravelObstacle(hero, destination) is not null
            || !IsFoxRoadLink(hero.Region, destination))
            return null;

        int ordinary = RideTicksAt(hero, hero.Region, destination, Tick, cliffPath: false, out var marking);
        int guided = Math.Max(TicksPerHour, ordinary - ordinary / (daylight ? 2 : 3));
        if (guided >= ordinary || guided > int.MaxValue - Tick)
            return null;

        return new FoxRoadOffer(hero.Region, destination, RoadDepartureCosts(hero, destination, guided, marking));
    }

    private bool IsFoxRoadLink(int from, int to)
    {
        int way = WayBetween(from, to);
        return !_sea[from] && !_sea[to] && way >= 0 && WildOf(_ways[way]) is { Sea: false, Tidal: false };
    }

    public bool OnFoxRoad(Character hero) =>
        _roadDepartures.TryGetValue(hero.Id, out RoadLeg leg) && leg.FoxRoad && OnRecordedLeg(hero, leg);
}
