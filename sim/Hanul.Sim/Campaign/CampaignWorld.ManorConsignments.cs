using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum ConsignmentStatus
{
    Outbound,
    Returning,
    AwaitingCollection,
    Sold,
    Reclaimed,
}

public enum ConsignmentReturn
{
    None,
    RouteClosed,
    PriceBelowLimit,
    BuyerFull,
    ControlChanged,
    PurseFull,
}

/// <summary>A manor's cargo and the receipt for its last delivery. Unit prices and fees are in silver.</summary>
public sealed record ManorConsignment(int Ware, int Destination, int Quantity, int MinimumUnitPrice, int Fee, int TravelDays,
    int DueDay, int Player, ConsignmentStatus Status, ConsignmentReturn Reason = ConsignmentReturn.None, int SoldUnitPrice = 0)
{
    public bool Pending => Status is ConsignmentStatus.Outbound or ConsignmentStatus.Returning or ConsignmentStatus.AwaitingCollection;
}

public readonly record struct ManorConsignmentQuote(int Destination, int UnitPrice, long DestinationStock, long DestinationDemand,
    int Fee, int TravelDays, int ArrivalDay, int RoadPercent, bool Open, int Capacity);

public sealed partial class CampaignWorld
{
    private const int ConsignmentStamp = 0x4D434E31;
    private readonly SortedDictionary<int, ManorConsignment> _consignments = new();

    public ManorConsignment? ConsignmentOf(Manor manor) => _consignments.GetValueOrDefault(manor.Id);

    public bool CanConsignWare(int ware)
    {
        int commodity = TownCommodityOf(ware);
        return commodity >= 0 && _commodityDefs[commodity].ManorConsignment;
    }

    public IReadOnlyList<ManorConsignmentQuote> ConsignmentQuotes(Manor manor, int ware, int quantity)
    {
        ArgumentNullException.ThrowIfNull(manor);
        if (!CanConsignWare(ware) || !ConsignmentQuantity(quantity))
        {
            return Array.Empty<ManorConsignmentQuote>();
        }

        int commodity = TownCommodityOf(ware);
        var quotes = new List<ManorConsignmentQuote>();
        foreach (TradeRoute route in _routes)
        {
            if (!route.BySea && (route.A == manor.Region || route.B == manor.Region))
            {
                int destination = route.A == manor.Region ? route.B : route.A;
                quotes.Add(ConsignmentQuote(route, manor.Region, destination, ware, commodity, quantity));
            }
        }

        quotes.Sort(static (a, b) => a.Destination.CompareTo(b.Destination));
        return quotes;
    }

    public string? ConsignmentObstacle(Manor manor, int ware, int destination, int quantity, int minimumUnitPrice)
    {
        ArgumentNullException.ThrowIfNull(manor);
        if (!CanConsignWare(ware) || !ConsignmentQuantity(quantity) || minimumUnitPrice <= 0
            || minimumUnitPrice > SellPrice(ware) * 2L)
        {
            return ManorObstacle.Wares;
        }
        if (ConsignmentOf(manor) is { Pending: true })
        {
            return "pending";
        }
        if (!HasMarket(manor))
        {
            return ManorObstacle.Market;
        }
        if (manor.Stores[ware] < quantity)
        {
            return ManorObstacle.Wares;
        }
        TradeRoute? route = LandRoute(manor.Region, destination);
        if (route is null || !RouteOpen(route))
        {
            return "route";
        }

        int commodity = TownCommodityOf(ware);
        ManorConsignmentQuote quote = ConsignmentQuote(route, manor.Region, destination, ware, commodity, quantity);
        if (quote.Capacity < quantity)
        {
            return "capacity";
        }
        return PurseOf(manor) < quote.Fee ? ManorObstacle.Silver : null;
    }

    public string? CollectConsignmentObstacle(Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        if (ConsignmentOf(manor) is not { Status: ConsignmentStatus.AwaitingCollection } order)
        {
            return "pending";
        }

        WareStore store = _wareDefs[order.Ware].Store;
        return StoredIn(manor, store) + order.Quantity > StoreCapOf(manor, store) ? ManorObstacle.Store : null;
    }

    private static bool ConsignmentQuantity(int quantity) => quantity is 5 or 10;

    private TradeRoute? LandRoute(int origin, int destination) =>
        _routes.Find(route => !route.BySea && ((route.A == origin && route.B == destination) || (route.B == origin && route.A == destination)));

    private ManorConsignmentQuote ConsignmentQuote(TradeRoute route, int origin, int destination, int ware, int commodity, int quantity)
    {
        int way = WayBetween(origin, destination);
        int pace = way >= 0 ? WayPace(_ways[way]) : 1000;
        long ticks = (long)TravelTicks(origin, destination) * pace / 1000L;
        int days = (int)Math.Clamp((ticks + TicksPerDay - 1) / TicksPerDay, 1L, 30L);
        int road = WayTradePercent(route);
        int fee = quantity / 5 + days - 1 + Math.Max(0, (100 - road) / 20);
        City city = _cities[destination]!;
        return new ManorConsignmentQuote(destination, ConsignmentPrice(city, ware, commodity), city.Stock[commodity],
            city.Desired[commodity], fee, days, Day + days + (Tick % TicksPerDay == 0 ? 0 : 1),
            road, RouteOpen(route), RouteCapacity(route));
    }

    private int ConsignmentPrice(City city, int ware, int commodity) =>
        (int)Math.Clamp((long)SellPrice(ware) * Math.Clamp(city.Price[commodity], 50, 200) / 100L, 1L, int.MaxValue);

    private void DispatchConsignment(DispatchManorConsignmentCommand command)
    {
        Manor? manor = Managed(command.PlayerId, command.Manor);
        int ware = WareIndexOf(command.Ware);
        if (manor is null || ConsignmentObstacle(manor, ware, command.Destination, command.Quantity, command.MinimumUnitPrice) is not null)
        {
            return;
        }

        TradeRoute route = LandRoute(manor.Region, command.Destination)!;
        ManorConsignmentQuote quote = ConsignmentQuote(route, manor.Region, command.Destination, ware, TownCommodityOf(ware), command.Quantity);
        manor.Stores[ware] -= command.Quantity;
        Pay(manor, -quote.Fee);
        _consignments[manor.Id] = new ManorConsignment(ware, quote.Destination, command.Quantity, command.MinimumUnitPrice,
            quote.Fee, quote.TravelDays, quote.ArrivalDay, command.PlayerId, ConsignmentStatus.Outbound);
    }

    private void CollectConsignment(CollectManorConsignmentCommand command)
    {
        Manor? manor = Managed(command.PlayerId, command.Manor);
        if (manor is null || CollectConsignmentObstacle(manor) is not null)
        {
            return;
        }

        ManorConsignment order = _consignments[manor.Id];
        manor.Stores[order.Ware] += order.Quantity;
        _consignments[manor.Id] = order with { Status = ConsignmentStatus.Reclaimed };
    }

    private void SettleConsignment(Manor manor, int arrivingDay)
    {
        if (ConsignmentOf(manor) is not { Pending: true } order || arrivingDay < order.DueDay)
        {
            return;
        }
        if (order.Status == ConsignmentStatus.Returning)
        {
            _consignments[manor.Id] = order with { Status = ConsignmentStatus.AwaitingCollection };
            return;
        }
        if (order.Status != ConsignmentStatus.Outbound)
        {
            return;
        }

        TradeRoute? route = LandRoute(manor.Region, order.Destination);
        if (!MayManage(order.Player, manor))
        {
            Return(ConsignmentReturn.ControlChanged);
            return;
        }
        if (route is null || !RouteOpen(route))
        {
            Return(ConsignmentReturn.RouteClosed);
            return;
        }

        int commodity = TownCommodityOf(order.Ware);
        City city = _cities[order.Destination]!;
        int unitPrice = ConsignmentPrice(city, order.Ware, commodity);
        if (unitPrice < order.MinimumUnitPrice)
        {
            Return(ConsignmentReturn.PriceBelowLimit);
            return;
        }
        long delivered = order.Quantity * 1000L;
        if (city.Desired[commodity] - city.Stock[commodity] < delivered)
        {
            Return(ConsignmentReturn.BuyerFull);
            return;
        }
        long proceeds = (long)unitPrice * order.Quantity;
        if (proceeds > int.MaxValue || PurseOf(manor) + proceeds > int.MaxValue || manor.LastSilver + proceeds > int.MaxValue)
        {
            Return(ConsignmentReturn.PurseFull);
            return;
        }
        Pay(manor, (int)proceeds);
        city.Stock[commodity] += delivered;
        city.Carried[commodity] += delivered;
        _cityDirty = true;
        _consignments[manor.Id] = order with { Status = ConsignmentStatus.Sold, SoldUnitPrice = unitPrice };

        void Return(ConsignmentReturn reason) =>
            _consignments[manor.Id] = order with
            {
                DueDay = arrivingDay + order.TravelDays, Status = ConsignmentStatus.Returning, Reason = reason,
            };
    }

    private void WriteConsignmentHash(StateHasher hasher)
    {
        if (_consignments.Count == 0)
        {
            return;
        }

        hasher.Add(ConsignmentStamp);
        hasher.Add(_consignments.Count);
        foreach ((int manor, ManorConsignment order) in _consignments)
        {
            hasher.Add(manor);
            hasher.Add(order.Ware);
            hasher.Add(order.Destination);
            hasher.Add(order.Quantity);
            hasher.Add(order.MinimumUnitPrice);
            hasher.Add(order.Fee);
            hasher.Add(order.TravelDays);
            hasher.Add(order.DueDay);
            hasher.Add(order.Player);
            hasher.Add((int)order.Status);
            hasher.Add((int)order.Reason);
            hasher.Add(order.SoldUnitPrice);
        }
    }

    private void SaveConsignments(SimWriter writer)
    {
        if (_consignments.Count == 0)
        {
            return;
        }

        writer.WriteInt32(ConsignmentStamp);
        writer.WriteInt32(_consignments.Count);
        foreach ((int manor, ManorConsignment order) in _consignments)
        {
            writer.WriteInt32(manor);
            writer.WriteString(_wareDefs[order.Ware].Id.Value);
            writer.WriteInt32(order.Destination);
            writer.WriteInt32(order.Quantity);
            writer.WriteInt32(order.MinimumUnitPrice);
            writer.WriteInt32(order.Fee);
            writer.WriteInt32(order.TravelDays);
            writer.WriteInt32(order.DueDay);
            writer.WriteInt32(order.Player);
            writer.WriteInt32((int)order.Status);
            writer.WriteInt32((int)order.Reason);
            writer.WriteInt32(order.SoldUnitPrice);
        }
    }

    private void LoadConsignments(SimReader reader)
    {
        _consignments.Clear();
        if (!reader.TryReadTag(ConsignmentStamp))
        {
            return;
        }

        int count = reader.ReadInt32();
        if (count < 0 || count > _manors.Count)
        {
            throw new InvalidDataException("Invalid number of manor consignments.");
        }
        for (int i = 0; i < count; i++)
        {
            int manor = reader.ReadInt32();
            int ware = WareIndexOf(ContentId.Parse(reader.ReadString()));
            var order = new ManorConsignment(ware, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), (ConsignmentStatus)reader.ReadInt32(),
                (ConsignmentReturn)reader.ReadInt32(), reader.ReadInt32());
            if (ManorById(manor) is null || !CanConsignWare(ware) || CityAt(order.Destination) is null
                || !ConsignmentQuantity(order.Quantity) || order.MinimumUnitPrice <= 0 || order.Fee <= 0
                || order.TravelDays is < 1 or > 30 || !Enum.IsDefined(order.Status) || !Enum.IsDefined(order.Reason)
                || !_consignments.TryAdd(manor, order))
            {
                throw new InvalidDataException("Invalid manor consignment.");
            }
        }
    }
}
