using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    /// <summary>Each step on the gate tariff takes 2.5% of a foreign merchant's cargo sales.</summary>
    public const int CargoTollPerRate = 25;

    public int CargoTollPermille(Way way)
    {
        ArgumentNullException.ThrowIfNull(way);
        return way.Toll > 0 && ValidFaction(way.TollBy) && Gateable(way)
            && (_regions[way.A].Owner == way.TollBy || _regions[way.B].Owner == way.TollBy)
            ? way.Toll * CargoTollPerRate : 0;
    }

    private readonly record struct TradeTerms(int Cost, int Toll);

    private TradeTerms TermsFor(TradeRoute route, int source)
    {
        int ordinary = OrdinaryTradeCost(route);
        int wayIndex = route.BySea ? -1 : WayBetween(route.A, route.B);
        if (wayIndex < 0 || _regions[source].Owner == _ways[wayIndex].TollBy)
        {
            return new TradeTerms(ordinary, 0);
        }

        int toll = Math.Min(900 - ordinary, CargoTollPermille(_ways[wayIndex]));
        return new TradeTerms(ordinary + toll, toll);
    }

    private int OrdinaryTradeCost(TradeRoute route) => Math.Min(900, route.Cost + WayTradeCost(route));

    private void CreditCargoToll(TradeRoute route, long tollInPun)
    {
        if (tollInPun <= 0 || route.BySea)
        {
            return;
        }

        int wayIndex = WayBetween(route.A, route.B);
        if (wayIndex < 0)
        {
            return;
        }

        Way way = _ways[wayIndex];
        if (CargoTollPermille(way) <= 0)
        {
            return;
        }

        long paid = tollInPun + way.CargoTollRemainder;
        long silver = paid / 100;
        way.CargoTollRemainder = (byte)(paid % 100);
        _factions[way.TollBy].Silver = (int)Math.Min(int.MaxValue, _factions[way.TollBy].Silver + silver);
        way.TollTaken = (int)Math.Min(int.MaxValue, way.TollTaken + silver);
    }

    /// <summary>Whether the rate would turn away a viable foreign staple shipment for a town that needs it.</summary>
    public bool TollBlocksFoodSupply(int faction, Way way, int rate)
    {
        ArgumentNullException.ThrowIfNull(way);
        if (!ValidFaction(faction) || rate is <= 0 or > MaxToll || _cityRules is not { } rules
            || _cities[way.A] is not { } a || _cities[way.B] is not { } b)
        {
            return false;
        }

        int ownerA = _regions[way.A].Owner;
        int ownerB = _regions[way.B].Owner;
        if (ownerA == ownerB || (ownerA != faction && ownerB != faction))
        {
            return false;
        }

        int routeIndex = _routes.FindIndex(r => !r.BySea
            && ((r.A == way.A && r.B == way.B) || (r.A == way.B && r.B == way.A)));
        if (routeIndex < 0 || !RouteOpen(_routes[routeIndex]))
        {
            return false;
        }

        TradeRoute route = _routes[routeIndex];
        City source = ownerA == faction ? b : a;
        City target = ownerA == faction ? a : b;
        var sourceMarket = new CargoMarket(source, source.Stock);
        var targetMarket = new CargoMarket(target, target.Stock);
        int[] staples = rules.KindMembers[(int)CommodityKind.Staple];
        if (!staples.Any(c => CityStewardship.UrgentStapleNeed(target, c) > 0 && CanSendCommodity(sourceMarket, targetMarket, c)))
        {
            return false;
        }

        int carts = HousesAt(way.A).Sum(house => house.Carts) + HousesAt(way.B).Sum(house => house.Carts);
        long room = (RouteCapacity(route) + (long)carts * CartLoad) * 1000 * NextCargoBatch(route, routeIndex);
        if (room <= 0)
        {
            return false;
        }

        bool comesFromA = route.A == source.Region;
        int ordinary = OrdinaryTradeCost(route);
        int taxed = Math.Min(900, ordinary + rate * CargoTollPerRate);
        var offers = new List<(int Commodity, bool Forward, long Margin)>();
        CargoMarket freeTarget = CargoMarket.Copy(target);
        CargoMarket freeSource = CargoMarket.Copy(source);
        CargoMarket chargedTarget = CargoMarket.Copy(target);
        CargoMarket chargedSource = CargoMarket.Copy(source);
        QuoteCargo(rules, comesFromA ? freeSource : freeTarget, comesFromA ? freeTarget : freeSource,
            room, ordinary, ordinary, offers);
        QuoteCargo(rules, comesFromA ? chargedSource : chargedTarget, comesFromA ? chargedTarget : chargedSource,
            room, comesFromA ? taxed : ordinary, comesFromA ? ordinary : taxed, offers);

        return staples.Any(c => freeTarget.Stock[c] > target.Stock[c] && chargedTarget.Stock[c] <= target.Stock[c]
            && CityStewardship.UrgentStapleNeed(target, c) > 0);
    }

    private int NextCargoBatch(TradeRoute route, int routeIndex)
    {
        int period = CityStride;
        foreach (int heroId in _heroes)
        {
            if (CharacterById(heroId) is not { IsAlive: true } hero)
            {
                continue;
            }

            int here = LocationOf(hero);
            if (here == route.A || here == route.B || hero.Governs == route.A || hero.Governs == route.B
                || (hero.Post == CharacterPost.Ruler && hero.Faction >= 0
                    && (_regions[route.A].Owner == hero.Faction || _regions[route.B].Owner == hero.Faction)))
            {
                period = 1;
                break;
            }
        }

        int next = Math.Max(Day, route.LastDay + period);
        next += (period - (next + routeIndex) % period) % period;
        return Math.Min(next - route.LastDay, 2 * CityStride);
    }
}
