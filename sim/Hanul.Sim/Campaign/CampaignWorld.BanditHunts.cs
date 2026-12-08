using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A posted bounty and the terms of taking its direct road out of town.</summary>
public readonly record struct BanditHuntOffer(int Way, int Town, int Destination, int Court,
    int Silver, int Strength, int FightChance, RoadDepartureQuote Road);

public sealed partial class CampaignWorld
{
    public IEnumerable<BanditHuntOffer> BanditHuntOffers(Character hero)
    {
        foreach (int way in WaysOf(hero.Region))
            if (QuoteBanditHunt(hero, way) is { } offer)
                yield return offer;
    }

    public BanditHuntOffer? QuoteBanditHunt(Character hero, int index)
    {
        if ((uint)index >= (uint)_ways.Count || !IsHero(hero.Id) || hero.TravelTo >= 0 || hero.Follows >= 0
            || DailyObstacle(hero) is not null || CityAt(hero.Region) is not { Peril: < 2 })
            return null;

        int town = hero.Region;
        Way way = _ways[index];
        if ((town != way.A && town != way.B) || way.Camp <= 0 || way.Reward <= 0 || !ValidFaction(way.RewardBy)
            || (_regions[way.A].Owner != way.RewardBy && _regions[way.B].Owner != way.RewardBy)
            || (ValidFaction(hero.Faction) && AtWar(hero.Faction, way.RewardBy)))
            return null;

        int destination = way.Other(town);
        return QuoteRoadDeparture(hero, destination) is { } road
            ? new BanditHuntOffer(index, town, destination, way.RewardBy, way.Reward, way.Camp, BanditOdds(hero, index), road)
            : null;
    }
}
