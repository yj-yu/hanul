using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal TownDirections? MarketRoad(int region)
    {
        if (MarketRider(region) is not { } hero) return null;

        var pack = World.WayfarerOf(hero.Id)?.Satchel;
        (long Cost, int Fare, int Ticks, int Market, int To)? best = null;
        foreach (int to in World.TravelLinksOf(region))
        {
            if (MarketDeparture(hero, to) is not { } leg) continue;

            // Price the current satchel as CatchWorth would at this market.
            // Empty-handed travellers favour a cheap, short trip to a busy town.
            long fen = 0;
            if (pack != null)
                for (int c = 0; c < pack.Length; c++)
                    if (pack[c] > 0)
                        fen += (long)pack[c] * World.PriceOf(leg.City, c) * CampaignWorld.CatchPricePercent / 100;

            int fare = leg.Ride.RationSilver + leg.Ride.GateSilver;
            var rank = (fare - fen / 100, fare, leg.Ride.TravelTicks, -leg.City.Population, to);
            if (best == null || rank.CompareTo(best.Value) < 0) best = rank;
        }

        return best is { } road ? MarketDirections(region, road.To) : null;
    }

    private TownDirections MarketDirections(int from, int to) =>
        new(from, to, HeroId, Loc.IsEnglish ? "Trader" : "장꾼", -1, "market") { Market = true };

    internal TownDirections? ResumeMarketRoad(int from, int to)
    {
        var selected = MarketDirections(from, to);
        return CanLeadMarketRoad(selected) ? selected : null;
    }

    private SavedMarketLeg? _marketLeg;

    internal TownDirections? TrackedMarketRoad => _marketLeg is { } leg && RoadPlan == null
        && leg.Fits(World, HeroId) ? MarketDirections(leg.From, leg.To) : null;

    internal bool AtMarketDestination(TownDirections tip) =>
        _marketLeg is { ArrivalTick: >= 0 } leg && leg.From == tip.From && leg.To == tip.To && RoadPlan == null;

    internal bool FollowMarketLeg(TownDirections tip)
    {
        var leg = new SavedMarketLeg(tip.From, tip.To);
        if (tip.Hero != HeroId || !tip.Market || RoadPlan != null || !leg.Fits(World, HeroId)) return false;
        _marketLeg = leg;
        return true;
    }

    internal void ForgetMarketLeg() => _marketLeg = null;

    // Only the tick that completes a guided trip may return the player from
    // the atlas. Loading a save or opening the map again must leave it alone.
    internal int MarketLandingSince(int tick) =>
        _marketLeg is { ArrivalTick: >= 0 } leg && leg.ArrivalTick > tick
        && !Autoplay && !Sleeping && !HeroInCustody && RoadPlan == null ? leg.To : -1;

    private void CheckMarketLeg()
    {
        if (_marketLeg is not { } leg) return;
        bool arriving = leg.ArrivalTick < 0 && Hero is { TravelTo: < 0 } rider && rider.Region == leg.To;
        if (arriving)
            _marketLeg = leg = leg with { ArrivalTick = World.Tick };
        if (RoadPlan != null || !leg.Fits(World, HeroId)) ForgetMarketLeg();
        else if (arriving && !Autoplay && !Sleeping && !HeroInCustody) Time.Pause();
    }

    // A price change can favour another market without closing the road the player chose.
    internal bool CanLeadMarketRoad(TownDirections tip) =>
        tip.Market && tip.Hero == HeroId && MarketRider(tip.From) is { } hero
        && MarketDeparture(hero, tip.To) != null;

    private Character? MarketRider(int from) =>
        CanLeaveBarracks && !Sleeping && RoadPlan == null && Hero is { Army: < 0, TravelTo: < 0 } hero
        && hero.Region == from && World.CityAt(from) != null && StationaryTownOf(hero) == from ? hero : null;

    private (City City, RoadDepartureQuote Ride)? MarketDeparture(Character hero, int to)
    {
        int from = hero.Region;
        if (World.CityAt(to) is not { } city || Explorer?.Regions[to] == RegionKnowledge.Unknown
            || World.WayBetween(from, to) is not (>= 0 and var index)
            || World.Ways[index] is not { Camp: 0 } way || World.WildOf(way) is { Sea: true, Tidal: false }
            || World.TradeWarClosureBetween(from, to) != WartimeTradeClosure.None
            || hero.Faction >= 0 && World.Regions[to].Owner is >= 0 and var owner && World.AtWar(hero.Faction, owner)
            || World.QuoteRoadDeparture(hero, to, cliffPath: World.WildOf(way).Tidal && World.IsHighTide(World.Tick),
                initialClaim: AwaitingInitialClaim) is not { } ride)
            return null;
        return (city, ride);
    }
}
