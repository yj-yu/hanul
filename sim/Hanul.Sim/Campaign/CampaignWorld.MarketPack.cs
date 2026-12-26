using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    // The pack travels on consignment. The two markets clear one unit (stock
    // is in thousandths) together on a completed leg, never on the way out.
    private const int MarketPackSize = 1000;

    /// <summary>The trader's proposed food, or -1 if only directions are available.</summary>
    public int MarketPackGood(int from, int to)
    {
        if (MarketPackRoute(from, to) is not { } route)
            return -1;

        // Fill a gap first. At even prices prefer a cheap accompaniment over
        // staple grain. Commodity order breaks ties without consuming a roll.
        (bool Needed, int Margin, bool Side, int Saving)? best = null;
        int good = -1;
        for (int c = 0; c < _commodityDefs.Length; c++)
        {
            int price = MarketPackPrice(route.Source, route.Target, c);
            if (price == 0) continue;
            var rank = (route.Target.Stock[c] < route.Target.Desired[c], PriceOf(route.Target, c) - price,
                _commodityDefs[c].Kind == CommodityKind.Food, -price);
            if (best.HasValue && rank.CompareTo(best.Value) <= 0) continue;
            good = c;
            best = rank;
        }
        return good;
    }

    private (City Source, City Target)? MarketPackRoute(int from, int to)
    {
        if (CityAt(from) is not { Hard: 0 } source || CityAt(to) is not { Hard: 0 } target
            || _regions[from].Owner < 0 || _regions[to].Owner < 0
            || WayBetween(from, to) is not (>= 0 and var index) || _ways[index] is not { Camp: 0 } way
            || WildOf(way) is { Sea: true, Tidal: false }
            || TradeWarClosureBetween(from, to) != WartimeTradeClosure.None
            || !FoodStatus(source, 0).HasRoomToFeedReturnees || !FoodStatus(target, 0).HasRoomToFeedReturnees)
            return null;
        return (source, target);
    }

    private int MarketPackPrice(City source, City target, int c)
    {
        // A full market can spare a sample but must retain at least nine
        // tenths of its own needs. A stall with a surplus needs no more.
        if ((uint)c >= (uint)_commodityDefs.Length
            || _commodityDefs[c].Kind is not (CommodityKind.Food or CommodityKind.Staple)
            || source.Stock[c] < source.Desired[c]
            || source.Stock[c] - MarketPackSize < source.Desired[c] - source.Desired[c] / 10
            || target.Desired[c] <= 0 || target.Stock[c] > target.Desired[c])
            return 0;
        int price = PriceOf(source, c);
        return price <= target.Coffer && price <= PriceOf(target, c) ? price : 0;
    }

    private RoadLeg SettleMarketPack(Character hero, RoadLeg leg)
    {
        // Recheck the actual load. A road can close, the stock can sell out
        // or the buyer can leave while the hero is waiting out the tide.
        int c = leg.MarketGood;
        if (!IsHero(hero.Id) || MarketPackRoute(leg.From, leg.To) is not { } route
            || ServiceOf(hero) is >= 0 and var service && AtWar(service, _regions[leg.To].Owner))
            return leg;
        var (source, target) = route;
        int price = MarketPackPrice(source, target, c);
        if (price == 0 || source.Coffer > long.MaxValue - price || target.Stock[c] > long.MaxValue - MarketPackSize)
            return leg;

        Character? buyer = null;
        int trust = -1;
        foreach (Character local in _people)
        {
            if (local.Region != leg.To || !HasOwnWill(local) || local.Post != CharacterPost.Drifter
                || !MayTravel(local) || MissionOf(local.Id) is not null || DailyObstacle(local) is not null
                || local.Nemesis == hero.Id || hero.Nemesis == local.Id)
                continue;
            int relation = local.RelationWith(hero.Id);
            if (relation < 0) continue;
            int score = relation + (RecentSharedMarketDay(local, hero).HasValue ? 101 : 0);
            if (score <= trust) continue;
            trust = score;
            buyer = local;
        }
        if (buyer is null) return leg;

        target.Coffer -= price;
        source.Coffer += price;
        source.Stock[c] -= MarketPackSize;
        source.Carried[c] -= MarketPackSize;
        target.Stock[c] += MarketPackSize;
        target.Carried[c] += MarketPackSize;
        _cityDirty = true;
        return leg with { MarketBuyer = buyer.Id };
    }
}
