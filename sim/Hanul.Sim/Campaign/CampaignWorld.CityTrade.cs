using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public enum WartimeTradeClosure { None, GuardedGates, HostileCourts }

/// <summary>
/// Trade between towns: merchants buy where a commodity is cheap and sell where it is dear, along the land roads and
/// across the sea between harbours (from one continent to another when the lanes reach). Roads between courts at
/// war are shut, and so are sea roads over water closed by the season or not yet opened by the age. Discontented
/// people drift along the land roads to a happier neighbour.
/// </summary>
public sealed partial class CampaignWorld
{
    private readonly List<(int Commodity, bool Forward, long Margin)> _tradeOffers = new();

    private void BuildRoutes()
    {
        for (int a = 0; a < _regions.Length; a++)
        {
            if (_cities[a] is null)
            {
                continue;
            }

            int[] links = _links[a];
            for (int i = 0; i < links.Length; i++)
            {
                int b = links[i];
                if (b > a && _cities[b] is not null)
                {
                    _routes.Add(new TradeRoute(a, b, Array.Empty<int>()));
                }
            }
        }

        // Sea roads: from each harbour, breadth first over open water, to the nearest harbours on any shore.
        int[] parent = new int[_regions.Length];
        int[] depth = new int[_regions.Length];
        var queue = new Queue<int>();
        for (int a = 0; a < _regions.Length; a++)
        {
            if (_cities[a] is null || !_regionData[a].Port)
            {
                continue;
            }

            Array.Fill(depth, -1);
            queue.Clear();
            foreach (int s in _links[a])
            {
                if (_sea.Length > s && _sea[s] && depth[s] < 0)
                {
                    depth[s] = 1;
                    parent[s] = -1;
                    queue.Enqueue(s);
                }
            }

            var found = new List<(int Port, int Hops, int Via)>();
            var seen = new HashSet<int> { a };
            while (queue.Count > 0)
            {
                int s = queue.Dequeue();
                foreach (int n in _links[s])
                {
                    if (_sea[n])
                    {
                        if (depth[n] < 0 && depth[s] < MaxSeaHops)
                        {
                            depth[n] = depth[s] + 1;
                            parent[n] = s;
                            queue.Enqueue(n);
                        }
                    }
                    else if (_cities[n] is not null && _regionData[n].Port && seen.Add(n))
                    {
                        found.Add((n, depth[s], s));
                    }
                }
            }

            found.Sort((x, y) => x.Hops != y.Hops ? x.Hops.CompareTo(y.Hops) : x.Port.CompareTo(y.Port));
            int kept = 0;
            for (int i = 0; i < found.Count && kept < SeaRoutesPerPort; i++)
            {
                (int port, int hops, int via) = found[i];
                if (port < a || IsLandNeighbour(a, port))
                {
                    continue;
                }

                var seas = new int[hops];
                for (int s = via, j = hops - 1; s >= 0 && j >= 0; s = parent[s], j--)
                {
                    seas[j] = s;
                }

                _routes.Add(new TradeRoute(a, port, seas));
                kept++;
            }
        }

        for (int i = 0; i < _routes.Count; i++)
        {
            _routes[i].LastDay = -1;
        }
    }

    private bool IsLandNeighbour(int a, int b)
    {
        foreach (int n in _links[a])
        {
            if (n == b)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether merchants may take the road today: no war between the two courts, and the water open.</summary>
    public bool RouteOpen(TradeRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (WartimeTradeBlocked(route.A, route.B))
        {
            return false;
        }

        for (int i = 0; i < route.Seas.Length; i++)
        {
            if (!SeaOpen(route.Seas[i]))
            {
                return false;
            }
        }

        return true;
    }

    private bool WartimeTradeBlocked(int from, int to) =>
        TradeWarClosureBetween(from, to) != WartimeTradeClosure.None;

    /// <summary>The reason merchants cannot cross, using the same rule as trade and cargo delivery.</summary>
    public WartimeTradeClosure TradeWarClosureBetween(int from, int to)
    {
        if (_cities[from] is { Peril: >= 2 } || _cities[to] is { Peril: >= 2 })
        {
            return WartimeTradeClosure.GuardedGates;
        }

        int source = _regions[from].Owner;
        int destination = _regions[to].Owner;
        return source >= 0 && destination >= 0 && source != destination && AtWar(source, destination)
            ? WartimeTradeClosure.HostileCourts : WartimeTradeClosure.None;
    }

    /// <summary>Units a day merchants can carry on a road: a tenth of both towns' merchants and what their markets and harbours add.</summary>
    public int RouteCapacity(TradeRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        City a = _cities[route.A]!;
        City b = _cities[route.B]!;
        int merchant = MerchantClass;
        int merchants = merchant >= 0 ? (a.People[merchant] + b.People[merchant]) / 10 : 0;
        int capacity = merchants + (a.TradeCapacity + b.TradeCapacity) / 2;
        return route.BySea ? capacity : capacity * 3 / 4 * WayTradePercent(route) / 100;
    }

    /// <summary>Percent of the usual carts a land road carries for the wild way under it: more on a beaten path, fewer through the wilds.</summary>
    public const int TroddenTradePercent = 120;

    /// <summary>Percent of the usual carts a land road carries when its way has gone back to the wilds.</summary>
    public const int WildTradePercent = 75;

    /// <summary>Per mille more a land road's carriers lose to the way (broken axles, wolves, getting lost) when it is wild.</summary>
    public const int WildTradeCost = 30;

    /// <summary>Silver of goods carried on a land road for each point of wear it adds to its way.</summary>
    public const int TradeSilverPerWear = 20;

    /// <summary>Most wear a day's trade adds to a way.</summary>
    public const int TradeWearCap = 15;

    /// <summary>Percent of the usual carts the land road carries for the state of its wild way (100 at sea or with no way).</summary>
    public int WayTradePercent(TradeRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        int w = route.BySea ? -1 : WayBetween(route.A, route.B);
        if (w < 0)
        {
            return 100;
        }

        Way way = _ways[w];
        return IsTrodden(way) ? TroddenTradePercent : IsWild(way) ? WildTradePercent : 100;
    }

    /// <summary>
    /// The carts wear the way under a land road by the goods they carried (푼 over the days): a busy road keeps itself a
    /// beaten path, and the path keeps the road busy.
    /// </summary>
    internal void WearByTrade(TradeRoute route, long value, int dt)
    {
        int w = route.BySea ? -1 : WayBetween(route.A, route.B);
        if (w >= 0 && value > 0)
        {
            _ways[w].Traffic += (int)Math.Min((long)TradeWearCap * Math.Max(1, dt), value / 100 / TradeSilverPerWear);
        }
    }

    /// <summary>Per mille the road's carriers lose to the way and the weather on top of the road's own cost.</summary>
    public int WayTradeCost(TradeRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        int w = route.BySea ? -1 : WayBetween(route.A, route.B);
        return w >= 0 && IsWild(_ways[w]) ? WildTradeCost : 0;
    }

    /// <summary>The class whose numbers carry trade (the first marked so in content), or -1.</summary>
    private int MerchantClass
    {
        get
        {
            for (int k = 0; k < _classDefs.Length; k++)
            {
                if (_classDefs[k].Trades)
                {
                    return k;
                }
            }

            return -1;
        }
    }

    /// <summary>Per mille a day that pirates take a sea road's ships: more seas crossed, more risk; the ports' patrols or letters of marque move it.</summary>
    public int PiracyOf(TradeRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (!route.BySea || _cities[route.A] is not City a || _cities[route.B] is not City b)
        {
            return 0;
        }

        int stat = (CityStatOf(a, CityStat.Piracy) + CityStatOf(b, CityStat.Piracy)) / 2;
        return Math.Max(0, (PiracyBase + PiracyPerSea * route.Seas.Length) * Math.Max(0, 100 + stat) / 100);
    }

    /// <summary>Per mille a day of a sea road's ships lost before the seas it crosses are counted.</summary>
    public const int PiracyBase = 6;

    /// <summary>Per mille a day added for each sea a road crosses.</summary>
    public const int PiracyPerSea = 3;

    private void LoseToPirates(TradeRoute route, int houseCarts, long value)
    {
        // Each house of either port that sailed with the convoy loses a boat (keeping at least one).
        for (int i = 0; i < _merchantHouses.Count && houseCarts > 0; i++)
        {
            MerchantHouse house = _merchantHouses[i];
            if ((house.Home == route.A || house.Home == route.B) && house.Carts > 1)
            {
                house.Carts--;
            }
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SeaRaided, route.A, -1, -1, _regions[route.A].Owner, Value: route.B, Amount: (int)Math.Min(int.MaxValue, value / 100)));
    }

    private void TradeDaily(bool[] attended)
    {
        CityRules rules = _cityRules!;
        int[] carts = HouseCartsByRegion();
        for (int i = 0; i < _routes.Count; i++)
        {
            TradeRoute route = _routes[i];
            int period = attended[route.A] || attended[route.B] ? 1 : CityStride;
            int since = Day - route.LastDay;
            if (since < period || (period > 1 && (Day + i) % period != 0))
            {
                continue;
            }

            int dt = Math.Min(since, 2 * CityStride);
            route.LastDay = Day;
            route.LastValue = 0;
            if (!RouteOpen(route))
            {
                continue;
            }

            City a = _cities[route.A]!;
            City b = _cities[route.B]!;
            // The houses of both ends add their trains to what the town's own merchants carry.
            int houseCarts = carts[route.A] + carts[route.B];
            long capacity = ((long)RouteCapacity(route) + (long)houseCarts * CartLoad) * 1000 * dt;
            long full = capacity;
            TradeTerms forwardTerms = TermsFor(route, route.A);
            TradeTerms returnTerms = TermsFor(route, route.B);
            var marketA = new CargoMarket(a, a.Stock);
            var marketB = new CargoMarket(b, b.Stock);
            CollectCargoOffers(rules, marketA, marketB, forwardTerms.Cost, returnTerms.Cost, _tradeOffers);
            long value = 0;
            long profit = 0;
            long toll = 0;
            bool raided = route.BySea && _tradeOffers.Count > 0 && a.Random.NextInt(1000) < Math.Min(900, PiracyOf(route) * dt);
            for (int o = 0; o < _tradeOffers.Count && capacity > 0; o++)
            {
                (int c, bool forward, _) = _tradeOffers[o];
                CargoMarket source = forward ? marketA : marketB;
                CargoMarket destination = forward ? marketB : marketA;
                long amount = AvailableCargo(source, destination, c, capacity);
                if (amount <= 0)
                {
                    continue;
                }

                City from = source.Town;
                City to = destination.Town;
                from.Stock[c] -= amount;
                from.Carried[c] -= amount;
                capacity -= amount;
                if (raided)
                {
                    // Pirates took the ships: the goods are gone and nobody is paid for them.
                    value += amount * rules.PriceOf(from, c) / 1000;
                    continue;
                }

                to.Stock[c] += amount;
                to.Carried[c] += amount;
                long bought = amount * rules.PriceOf(from, c) / 1000;
                TradeTerms terms = forward ? forwardTerms : returnTerms;
                long saleValue = amount * rules.PriceOf(to, c) / 1000 * (100 + from.Premium[c]) / 100;
                long sold = saleValue * (1000 - terms.Cost) / 1000;
                toll += saleValue * terms.Toll / 1000;
                value += bought;
                profit += Math.Max(0, sold - bought);
            }

            if (raided)
            {
                if (value > 0)
                {
                    LoseToPirates(route, houseCarts, value);
                }

                continue;
            }

            if (houseCarts > 0 && value > 0)
            {
                // The houses take the profit of the share of the load their carts carried, and a carter's fee on the
                // goods they hauled.
                long load = Math.Min(full, (long)houseCarts * CartLoad * 1000 * dt);
                long share = (profit + value * FreightPercent / 100) * load / Math.Max(1, full);
                ShareProfit(route.A, route.B, houseCarts, share);
            }

            CreditCargoToll(route, toll);
            a.TradeValue += value;
            b.TradeValue += value;
            route.LastValue = value;
            if (!route.BySea)
            {
                WearByTrade(route, value, dt);
                Drift(a, b, dt);
            }
        }
    }

    private readonly record struct CommodityOffer(bool Forward, long Margin);
    private readonly record struct CargoMarket(City Town, long[] Stock)
    {
        public static CargoMarket Copy(City town) => new(town, (long[])town.Stock.Clone());
    }

    private void CollectCargoOffers(CityRules rules, CargoMarket a, CargoMarket b, int forwardCost, int returnCost,
        List<(int Commodity, bool Forward, long Margin)> offers)
    {
        offers.Clear();
        for (int commodity = 0; commodity < _commodityDefs.Length; commodity++)
        {
            if (CargoOffer(rules, a, b, commodity, forwardCost, returnCost) is { } offer)
            {
                offers.Add((commodity, offer.Forward, offer.Margin));
            }
        }

        offers.Sort((x, y) => x.Margin != y.Margin ? y.Margin.CompareTo(x.Margin) : x.Commodity.CompareTo(y.Commodity));
    }

    private static long AvailableCargo(CargoMarket source, CargoMarket destination, int commodity, long room) =>
        Math.Min(room, Math.Min(source.Stock[commodity] - source.Town.Desired[commodity] / 2,
            destination.Town.Desired[commodity] - destination.Stock[commodity]));

    // Reserve cargo against shadow stocks so neighbouring routes cannot fill the same demand twice.
    private void QuoteCargo(CityRules rules, CargoMarket a, CargoMarket b, long room, int forwardCost,
        int returnCost, List<(int Commodity, bool Forward, long Margin)> offers)
    {
        if (room <= 0)
        {
            return;
        }

        CollectCargoOffers(rules, a, b, forwardCost, returnCost, offers);
        foreach (var (commodity, forward, _) in offers)
        {
            CargoMarket from = forward ? a : b;
            CargoMarket to = forward ? b : a;
            long amount = AvailableCargo(from, to, commodity, room);
            from.Stock[commodity] -= amount;
            to.Stock[commodity] += amount;
            room -= amount;
            if (room <= 0)
            {
                break;
            }
        }
    }

    private static CommodityOffer? CargoOffer(CityRules rules, CargoMarket a, CargoMarket b, int commodity, int forwardCost, int returnCost)
    {
        bool forwardCanSend = CanSendCommodity(a, b, commodity);
        bool returnCanSend = CanSendCommodity(b, a, commodity);
        if (!forwardCanSend && !returnCanSend)
        {
            return null;
        }

        int pa = rules.PriceOf(a.Town, commodity);
        int pb = rules.PriceOf(b.Town, commodity);
        long forward = forwardCanSend ? MarginRatio(TradeMargin(pa, pb, a.Town.Premium[commodity], forwardCost), pa) : 0;
        long back = returnCanSend ? MarginRatio(TradeMargin(pb, pa, b.Town.Premium[commodity], returnCost), pb) : 0;
        if (forward <= 0 && back <= 0)
        {
            return null;
        }

        return forward >= back ? new CommodityOffer(true, forward) : new CommodityOffer(false, back);
    }

    private static long MarginRatio(long profit, int buy) => profit <= 0 ? 0 : Math.Max(1, profit * 1000 / buy);

    private static bool CanSendCommodity(CargoMarket source, CargoMarket destination, int commodity) =>
        AvailableCargo(source, destination, commodity, 1) > 0;

    private static long TradeMargin(int buy, int sell, int premium, int cost) =>
        (long)sell * (100 + premium) / 100 * (1000 - cost) - (long)buy * 1050;

    internal long EmergencyStapleImports(City city, int[] staples, CityRules rules)
    {
        CargoMarket local = CargoMarket.Copy(city);
        int localCarts = HousesAt(city.Region).Sum(house => house.Carts);
        var offers = new List<(int Commodity, bool Forward, long Margin)>();
        var neighbours = new Dictionary<int, CargoMarket>();
        foreach (TradeRoute route in _routes)
        {
            int other = route.A == city.Region ? route.B : route.B == city.Region ? route.A : -1;
            if (other < 0 || !RouteOpen(route))
            {
                continue;
            }

            if (!neighbours.TryGetValue(other, out CargoMarket neighbour))
            {
                neighbour = CargoMarket.Copy(_cities[other]!);
                neighbours.Add(other, neighbour);
            }

            int carts = localCarts + HousesAt(other).Sum(house => house.Carts);
            // The steward compares everyday imports with today's shortage. Batched loads are normalized to one day.
            long room = (RouteCapacity(route) + (long)carts * CartLoad) * 1000;
            bool localFirst = route.A == city.Region;
            QuoteCargo(rules, localFirst ? local : neighbour, localFirst ? neighbour : local,
                room, TermsFor(route, route.A).Cost, TermsFor(route, route.B).Cost, offers);
        }

        return staples.Sum(c => Math.Clamp(local.Stock[c] - city.Stock[c], 0, CityStewardship.UrgentStapleNeed(city, c)));
    }

    /// <summary>Unhappy farmers and labourers drift toward a neighbour that is clearly happier and has homes for them.</summary>
    private void Drift(City a, City b, int dt)
    {
        int diff = a.AverageApproval - b.AverageApproval;
        if (Math.Abs(diff) <= 15)
        {
            return;
        }

        City from = diff > 0 ? b : a;
        City to = diff > 0 ? a : b;
        for (int k = 0; k < _classDefs.Length; k++)
        {
            if (_classDefs[k].Rank > 1)
            {
                continue;
            }

            int room = to.Housing[k] - to.People[k];
            int moving = (int)Math.Min(room, (long)from.People[k] * dt / 1000);
            if (moving > 0)
            {
                from.People[k] -= moving;
                to.People[k] += moving;
            }
        }
    }
}
