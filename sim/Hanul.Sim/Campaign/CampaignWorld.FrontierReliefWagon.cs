using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>One private food shipment for a neighbouring market in shortage.</summary>
public readonly record struct FrontierReliefWagonQuote(int Way, int From, int To, int SourceOwner, int TargetOwner,
    int Commodity, int Units, int Silver, int TravelTicks);

public sealed record SendFrontierReliefWagonCommand : SimCommand
{
    public required FrontierReliefWagonQuote Offer { get; init; }
}

public sealed partial class CampaignWorld
{
    private static readonly ContentId ReliefWagonKind = ContentId.Parse("core:passer/zz_relief_wagon");
    private const int ReliefWagonFare = 4;
    public const int FoodReportFreshDays = 4;
    private int _reliefWagonKind = -1;

    /// <summary>Outside war, a provider can act on a recent report that still calls for food.</summary>
    public bool HasFreshFoodReport(Character hero, int town) =>
        FreshMarketReport(hero, town) is JournalKind.MarketShortageReport or JournalKind.ReliefNeedsFollowUp;

    private JournalKind? FreshMarketReport(Character hero, int town) =>
        ExplorerOf(hero.Id)?.LatestMarketReport(town) is { } entry && Day - entry.Day is >= 0 and <= FoodReportFreshDays
            ? entry.Kind : null;

    private void ReportReliefMarket(Passer wagon, int escort, MarketFoodStatus food)
    {
        JournalKind kind = food.HasRoomToFeedReturnees ? JournalKind.ReliefMarketRecovered : JournalKind.ReliefNeedsFollowUp;
        if (ExplorerOf(wagon.ReliefSponsor) is { } sponsor)
        {
            AddJournal(sponsor, kind, wagon.To, value: food.Coverage);
        }
        if (escort != wagon.ReliefSponsor && ExplorerOf(escort) is { } guard)
        {
            AddJournal(guard, kind, wagon.To, value: food.Coverage);
        }
    }

    /// <summary>Quotes a chosen food, or defaults to the largest affordable cargo.</summary>
    public FrontierReliefWagonQuote? QuoteFrontierReliefWagon(Character hero, int to, int? quantity = null, int? commodity = null)
    {
        FrontierReliefWagonQuote? chosen = OrderReliefCargo(AvailableReliefCargo(hero, to, commodity))
            .Select(quote => (FrontierReliefWagonQuote?)quote).FirstOrDefault();
        if (chosen is not { } full)
            return null;

        int loads = quantity ?? full.Units;
        return loads > 0 && loads <= full.Units ? ResizeReliefQuote(full, loads) : null;
    }

    public IReadOnlyList<FrontierReliefWagonQuote> FrontierReliefCargoOptions(Character hero, int to) =>
        OrderReliefCargo(AvailableReliefCargo(hero, to, null)).ToArray();

    private static IOrderedEnumerable<FrontierReliefWagonQuote> OrderReliefCargo(IEnumerable<FrontierReliefWagonQuote> offers) =>
        offers.OrderByDescending(offer => offer.Units).ThenBy(offer => offer.Silver);

    private IEnumerable<FrontierReliefWagonQuote> AvailableReliefCargo(Character hero, int to, int? requestedCommodity)
    {
        int from = LocationOf(hero);
        if (_reliefWagonKind < 0 || _passers.Count >= MaxPassers || !IsHero(hero.Id) || hero.Follows >= 0
            || (uint)to >= (uint)_cities.Length || from == to
            || CityAt(from) is not { Peril: < 2 } source || CityAt(to) is not { Peril: < 2 } target
            || DailyObstacle(hero) is not null || ExplorerOf(hero.Id) is not { } explorer
            || explorer.Regions[to] == RegionKnowledge.Unknown)
        {
            yield break;
        }

        int sourceOwner = _regions[from].Owner;
        int targetOwner = _regions[to].Owner;
        int service = ServiceOf(hero);
        int way = WayBetween(from, to);
        if (way < 0 || WildOf(_ways[way]).Sea || sourceOwner < 0 || targetOwner < 0
            || !CanSponsorFrontierRelief(service, sourceOwner, targetOwner)
            || _passers.Any(passer => passer.Way == way && passer.Kind == _reliefWagonKind)
            || MarketFoodAt(from).InCrisis)
        {
            yield break;
        }

        MarketFoodStatus food = MarketFoodAt(to);
        JournalKind? report = FreshMarketReport(hero, to);
        bool ongoingRelief = report == JournalKind.ReliefNeedsFollowUp && food.Demand > 0 && !food.HasRoomToFeedReturnees;
        bool newRelief = food.InCrisis && (AtWar(sourceOwner, targetOwner) || report == JournalKind.MarketShortageReport);
        if (!ongoingRelief && !newRelief)
        {
            yield break;
        }

        PasserDef wagon = _passerDefs[_reliefWagonKind];
        int travel = PasserTravelTicks(_ways[way], from, to, wagon);
        for (int c = 0; c < _commodityDefs.Length; c++)
        {
            if ((requestedCommodity.HasValue && c != requestedCommodity.Value)
                || _commodityDefs[c].Kind is not (CommodityKind.Staple or CommodityKind.Food))
            {
                continue;
            }

            long surplus = source.Stock[c] - source.Desired[c];
            long need = target.Desired[c] - target.Stock[c];
            int count = (int)Math.Clamp(Math.Min(surplus, need) / 1000, 0, wagon.Units);
            int price = PriceOf(source, c);
            int affordable = (int)Math.Min(wagon.Units, Math.Max(0L, (long)hero.Silver - ReliefWagonFare) * 100 / price);
            int units = Math.Min(count, affordable);
            if (units > 0)
                yield return new FrontierReliefWagonQuote(way, from, to, sourceOwner, targetOwner, c,
                    units, ReliefPrice(units, price), travel);
        }
    }

    private static int ReliefPrice(int loads, int unitPrice) => ReliefWagonFare + (int)(((long)loads * unitPrice + 99) / 100);

    private FrontierReliefWagonQuote ResizeReliefQuote(FrontierReliefWagonQuote full, int loads) =>
        loads == full.Units ? full : full with { Units = loads, Silver = ReliefPrice(loads, PriceOf(CityAt(full.From)!, full.Commodity)) };

    /// <summary>Whole loads above local demand that would remain at the source after departing.</summary>
    public int FrontierReliefSourceSpare(FrontierReliefWagonQuote offer) =>
        CityAt(offer.From) is { } source && (uint)offer.Commodity < (uint)_commodityDefs.Length
            ? (int)Math.Clamp((source.Stock[offer.Commodity] - source.Desired[offer.Commodity]) / 1000 - offer.Units, 0, int.MaxValue)
            : 0;

    public FrontierReliefWagonQuote? FrontierReliefRecoveryQuote(FrontierReliefWagonQuote maximum) =>
        CityAt(maximum.From) is not null && FrontierReliefRecoveryLoad(maximum) is int loads
            ? ResizeReliefQuote(maximum, loads) : null;

    /// <summary>Food coverage if this shipment were added to the destination's current stock.</summary>
    public int FrontierReliefCoverage(FrontierReliefWagonQuote offer) => FoodAfterRelief(offer).Coverage;

    /// <summary>Smallest load that would put the market above its returnee threshold at today's stock.</summary>
    public int? FrontierReliefRecoveryLoad(FrontierReliefWagonQuote maximum)
    {
        int capacity = _reliefWagonKind < 0 ? 0 : _passerDefs[_reliefWagonKind].Units;
        int available = Math.Min(maximum.Units, capacity);
        for (int units = 1; units <= available; units++)
        {
            if (FoodAfterRelief(maximum with { Units = units }).HasRoomToFeedReturnees)
                return units;
        }

        return null;
    }

    private MarketFoodStatus FoodAfterRelief(FrontierReliefWagonQuote offer)
    {
        if (CityAt(offer.To) is not { } market)
        {
            return default;
        }

        MarketFoodStatus current = FoodStatus(market, blocked: 0);
        int commodity = offer.Commodity;
        if ((uint)commodity >= (uint)_commodityDefs.Length || offer.Units <= 0
            || _commodityDefs[commodity].Kind is not (CommodityKind.Staple or CommodityKind.Food))
        {
            return current;
        }

        long needed = Math.Max(0, market.Desired[commodity] - market.Stock[commodity]);
        long delivered = Math.Min(needed, offer.Units * 1000L);
        return current with { Stock = current.Stock + delivered };
    }

    private bool CanSponsorFrontierRelief(int service, int sourceOwner, int targetOwner) =>
        service < 0 || (!AtWar(service, sourceOwner) && !AtWar(service, targetOwner));

    private void SendFrontierReliefWagon(SendFrontierReliefWagonCommand command)
    {
        FrontierReliefWagonQuote offer = command.Offer;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || QuoteFrontierReliefWagon(hero, offer.To, offer.Units, offer.Commodity) != offer)
        {
            return;
        }

        int projectedCoverage = FrontierReliefCoverage(offer);
        City source = CityAt(offer.From)!;
        hero.Silver -= offer.Silver;
        source.Coffer += (offer.Silver - ReliefWagonFare) * 100L;
        source.Stock[offer.Commodity] -= offer.Units * 1000L;
        _cityDirty = true;
        var wagon = new Passer(_nextPasserId++, _reliefWagonKind, offer.Way, offer.From, offer.To)
        {
            Start = Tick,
            Arrive = Tick + offer.TravelTicks,
            Goods = offer.Commodity,
            Units = offer.Units,
            Silver = ReliefWagonFare,
            ReliefSponsor = hero.Id,
        };
        _passers.Add(wagon);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FrontierReliefDispatched, offer.To, -1, -1, -1,
            hero.Id, People: projectedCoverage, Value: wagon.Id, Amount: offer.Units,
            ReliefCargo: new FrontierReliefCargo(offer.From, offer.Commodity)));
    }
}
