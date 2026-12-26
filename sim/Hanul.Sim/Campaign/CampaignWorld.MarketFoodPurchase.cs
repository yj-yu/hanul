using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>A local market's offer to put surplus food into the hero's satchel.</summary>
public readonly record struct MarketFoodPurchase(int Region, int Owner, int Commodity, long Stock, long Demand,
    int UnitPriceInPun, int Units)
{
    /// <summary>The market charges whole silver for the whole purchase, rounded up once.</summary>
    public int Cost(int quantity) => (int)(((long)quantity * UnitPriceInPun + 99) / 100);
}

public sealed record BuyMarketFoodCommand : SimCommand
{
    public required MarketFoodPurchase Offer { get; init; }
    public required int Quantity { get; init; }
}

public sealed partial class CampaignWorld
{
    public MarketFoodPurchase? MarketFoodPurchaseOf(Character hero, int region, int commodity)
    {
        if (!IsHero(hero.Id) || (uint)commodity >= (uint)_commodityDefs.Length
            || _commodityDefs[commodity].Kind is not (CommodityKind.Food or CommodityKind.Staple)
            || hero.Follows >= 0 || LocationOf(hero) != region || DailyObstacle(hero) is not null
            || CityAt(region) is not { Peril: < 2 } city)
        {
            return null;
        }

        int owner = _regions[region].Owner;
        int service = ServiceOf(hero);
        if (owner < 0 || (service >= 0 && AtWar(service, owner)))
        {
            return null;
        }

        int room = Wayfarer.SatchelSize - (WayfarerOf(hero.Id)?.Carried ?? 0);
        long surplus = (city.Stock[commodity] - city.Desired[commodity]) / 1000;
        if (room <= 0 || surplus <= 0 || MarketFoodAt(region).InCrisis)
        {
            return null;
        }

        int price = PriceOf(city, commodity);
        int units = (int)Math.Min(Math.Min(room, surplus), (long)hero.Silver * 100 / price);
        return units > 0 ? new MarketFoodPurchase(region, owner, commodity, city.Stock[commodity], city.Desired[commodity], price, units) : null;
    }

    private void BuyMarketFood(BuyMarketFoodCommand command)
    {
        MarketFoodPurchase offer = command.Offer;
        int quantity = command.Quantity;
        if (quantity <= 0 || quantity > offer.Units || CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || MarketFoodPurchaseOf(hero, offer.Region, offer.Commodity) != offer)
        {
            return;
        }

        City city = CityAt(offer.Region)!;
        int cost = offer.Cost(quantity);
        hero.Silver -= cost;
        city.Coffer += cost * 100L;
        city.Stock[offer.Commodity] -= quantity * 1000L;
        WayfarerFor(hero).Satchel[offer.Commodity] += quantity;
        MarkMarketPackSold(hero.Id, offer.Region, offer.Commodity);
        _cityDirty = true;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MarketFoodBought, offer.Region, -1, -1, offer.Owner,
            hero.Id, People: cost, Value: offer.Commodity, Amount: quantity));
    }
}
