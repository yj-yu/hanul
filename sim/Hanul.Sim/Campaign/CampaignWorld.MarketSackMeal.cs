using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>One road meal from a completed delivery, at the usual packing price.</summary>
public readonly record struct MarketSackMeal(MarketDelivery Load, int Commodity, int Hero, int Owner, long Stock, long Demand);

public sealed partial class CampaignWorld
{
    private const int MarketSackOpenedKey = -5;
    private const long SackMealGrain = 1000;

    // As for MarketShiftRegionKey, the site and exact end tick identify the load for either worker.
    public bool MarketSackOpened(MarketDelivery load) =>
        LastMarketShift(LifeOf(load.Partner), MarketSackOpenedKey) == new LifeAsked(load.Region, MarketSackOpenedKey, load.Until);

    public MarketSackMeal? QuoteSackMeal(Character hero, int region)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!IsHero(hero.Id) || hero.Follows >= 0 || LocationOf(hero) != region || PackObstacle(hero) is not null
            || RecentMarketDelivery(hero, region) is not { Working: false } load || MarketSackOpened(load)
            || _cityRules is null || CityAt(region) is not { Peril: 0, Hard: 0, EmergencyFoodPolicy: < 0 } city
            || city.Coffer > long.MaxValue - MealPrice * 100L)
        {
            return null;
        }

        int owner = _regions[region].Owner;
        int service = ServiceOf(hero);
        // War and food crises give frontier donations priority over sales.
        if (!ValidFaction(owner) || (service >= 0 && AtWar(service, owner)) || _regions[region].CapturingFaction >= 0
            || WarIn(region) || MarketFoodAt(region) is not { HasRoomToFeedReturnees: true } food)
        {
            return null;
        }

        // Keep three quarters of each staple's demand and preserve the town-wide threshold too.
        // The largest margin wins, with ties resolved in the content's stable commodity order.
        long best = 0;
        MarketSackMeal? offer = null;
        foreach (int c in _cityRules.KindMembers[(int)CommodityKind.Staple])
        {
            long stock = city.Stock[c], demand = city.Desired[c];
            if (demand <= 0 || stock < SackMealGrain) continue;
            long margin = stock - (demand - demand / 4);
            if (margin < SackMealGrain || margin <= best) continue;
            long lost = Math.Min(stock, demand) - Math.Min(stock - SackMealGrain, demand);
            if (!(food with { Stock = food.Stock - lost }).HasRoomToFeedReturnees) continue;
            best = margin;
            offer = new MarketSackMeal(load, c, hero.Id, owner, stock, demand);
        }
        return offer;
    }

    private bool OpenMarketSack(Character hero, MarketSackMeal offer)
    {
        MarketDelivery load = offer.Load;
        if (QuoteSackMeal(hero, load.Region) != offer) return false;

        City city = CityAt(load.Region)!;
        city.Stock[offer.Commodity] -= SackMealGrain;
        city.Coffer += MealPrice * 100L;
        _cityDirty = true;
        MarkOpened(hero.Id);
        MarkOpened(load.Partner);
        return true;

        void MarkOpened(int worker)
        {
            LifeRecord life = LifeOf(worker)!;
            life.Asked.RemoveAll(static a => a.Interaction == MarketSackOpenedKey);
            life.Asked.Add(new LifeAsked(load.Region, MarketSackOpenedKey, load.Until));
        }
    }
}
