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
        if (!ValidFaction(faction) || rate <= 0 || _cityRules is not { } rules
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

        TradeRoute? route = _routes.FirstOrDefault(r => !r.BySea
            && ((r.A == way.A && r.B == way.B) || (r.A == way.B && r.B == way.A)));
        if (route is null || !RouteOpen(route) || (RouteCapacity(route) <= 0
            && !HousesAt(way.A).Any(house => house.Carts > 0) && !HousesAt(way.B).Any(house => house.Carts > 0)))
        {
            return false;
        }

        City source = ownerA == faction ? b : a;
        City target = ownerA == faction ? a : b;
        City originA = _cities[route.A]!;
        City originB = _cities[route.B]!;
        bool comesFromA = route.A == source.Region;
        int ordinary = OrdinaryTradeCost(route);
        int taxed = Math.Min(900, ordinary + rate * CargoTollPerRate);
        for (int commodity = 0; commodity < _commodityDefs.Length; commodity++)
        {
            if (rules.Kind[commodity] != (int)CommodityKind.Staple
                || CityStewardship.UrgentStapleNeed(target, commodity) <= 0
                || source.Stock[commodity] <= source.Desired[commodity] / 2)
            {
                continue;
            }

            CommodityOffer? free = CargoOffer(rules, originA, originB, commodity, ordinary, ordinary);
            CommodityOffer? charged = CargoOffer(rules, originA, originB, commodity, comesFromA ? taxed : ordinary, comesFromA ? ordinary : taxed);
            if (free is { } untaxed && untaxed.Forward == comesFromA
                && (charged is not { } atGate || atGate.Forward != comesFromA))
            {
                return true;
            }
        }

        return false;
    }
}
