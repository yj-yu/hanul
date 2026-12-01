using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum CampProvisionBlock : byte
{
    None, Army, Camp, Peace, Town, Alliance, Gratitude, Danger, Full, Stock, Silver, Price, Pending, Ownership,
}

public enum CampProvisionStatus : byte
{
    Preparing, Delivered, Cancelled,
}

public sealed record CampProvisionQuote(
    int Army, int Camp, int Source, int SourceFaction, int Commodity, long Grain, int MaxSilver, int DueTick);

public sealed record CampProvisionOrder(
    CampProvisionQuote Quote, CampProvisionStatus Status, CampProvisionBlock Block = CampProvisionBlock.None, int PaidSilver = 0);

public sealed record RequestCampProvisionsCommand : SimCommand
{
    public required CampProvisionQuote Quote { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int CampProvisionGratitude = 20;
    private const int CampProvisionStamp = 0x56525043; // CPRV

    private readonly SortedDictionary<int, CampProvisionOrder> _campProvisionOrders = new();
    private readonly SortedSet<(int DueTick, int Hero)> _campProvisionDue = new();

    public CampProvisionOrder? CampProvisionsOf(int hero) => _campProvisionOrders.GetValueOrDefault(hero);

    /// <summary>Adjacent allied markets can prepare a delivery for a stationary army in the field.</summary>
    public (CampProvisionQuote? Quote, CampProvisionBlock Block) QuoteCampProvisions(Character hero, int armyId, int source)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (CampProvisionsOf(hero.Id) is { Status: CampProvisionStatus.Preparing })
        {
            return (null, CampProvisionBlock.Pending);
        }

        Army? army = ArmyById(armyId);
        City? city = CityAt(source);
        int owner = city is null ? -1 : _regions[source].Owner;
        CampProvisionBlock block = CampProvisionEligibility(hero, army, city, owner);
        if (block != CampProvisionBlock.None)
        {
            return (null, block);
        }

        long capacity = CampGrainCapacity(army!);
        if (capacity <= 0)
        {
            return (null, CampProvisionBlock.Full);
        }

        int commodity = -1;
        long grain = 0;
        int silver = 0;
        foreach (int staple in _cityRules!.KindMembers[(int)CommodityKind.Staple])
        {
            long amount = Math.Min(capacity, CampGrainSurplus(city!, staple));
            if (amount <= 0)
            {
                continue;
            }

            int cost = CampGrainCost(city!, staple, amount);
            if (amount > grain || amount == grain && cost < silver)
            {
                commodity = staple;
                grain = amount;
                silver = cost;
            }
        }

        if (commodity < 0)
        {
            return (null, CampProvisionBlock.Stock);
        }

        var quote = new CampProvisionQuote(army!.Id, army.Node, source, owner, commodity, grain, silver, Tick + TicksPerDay);
        return (quote, hero.Silver < silver ? CampProvisionBlock.Silver : CampProvisionBlock.None);
    }

    private CampProvisionBlock CampProvisionEligibility(Character? hero, Army? army, City? city, int owner)
    {
        if (hero is not { IsAlive: true } || hero.Post is CharacterPost.Child or CharacterPost.Prisoner
            || army is not { IsAlive: true, Faction: >= 0, Outlaw: false } || army.General != hero.Id)
        {
            return CampProvisionBlock.Army;
        }

        int camp = army.Node;
        if (army.State != ArmyState.Idle || camp < 0 || IsSea(camp) || _regions[camp].Owner == army.Faction)
        {
            return CampProvisionBlock.Camp;
        }

        if (!AtWarWithAnyone(army.Faction))
        {
            return CampProvisionBlock.Peace;
        }

        if (city is null || _cityRules is null || !_links[camp].Contains(city.Region))
        {
            return CampProvisionBlock.Town;
        }

        if (_regions[city.Region].Owner != owner)
        {
            return CampProvisionBlock.Ownership;
        }

        if (owner < 0 || !Allied(army.Faction, owner))
        {
            return CampProvisionBlock.Alliance;
        }

        if (GratitudeOf(hero.Id, city.Region) < CampProvisionGratitude)
        {
            return CampProvisionBlock.Gratitude;
        }

        return city.Peril >= 2 ? CampProvisionBlock.Danger : CampProvisionBlock.None;
    }

    private static long CampGrainCapacity(Army army)
    {
        long perDay = (long)army.Strength * SoldierGrain;
        Fix64 room = Fix64.FromInt(MaxFoodDays) - army.Food;
        long roomInGrain = (long)(((Int128)room.Raw * perDay) >> Fix64.FractionalBits);
        return Math.Min(perDay, roomInGrain);
    }

    private static long CampGrainSurplus(City city, int commodity) =>
        Math.Max(0, city.Stock[commodity] - city.Desired[commodity]);

    // Market prices are pennies per unit, stock is in thousandths, and a hero carries whole silver.
    private int CampGrainCost(City city, int commodity, long grain) =>
        (int)Int128.Min(int.MaxValue, ((Int128)grain * PriceOf(city, commodity) + 99_999) / 100_000);

    private bool CampStaple(int commodity) => commodity >= 0 && commodity < _commodityDefs.Length
        && _commodityDefs[commodity].Kind == CommodityKind.Staple;

    private void RequestCampProvisions(RequestCampProvisionsCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || CampProvisionsOf(hero.Id) is { Status: CampProvisionStatus.Preparing })
        {
            return;
        }

        if (command.Quote is not CampProvisionQuote quote)
        {
            return;
        }

        Army? army = ArmyById(quote.Army);
        City? city = CityAt(quote.Source);
        CampProvisionBlock block = CheckCampProvision(hero, army, city, quote, out _);
        if (block != CampProvisionBlock.None)
        {
            return;
        }

        quote = quote with { DueTick = Tick + TicksPerDay };
        _campProvisionOrders[hero.Id] = new CampProvisionOrder(quote, CampProvisionStatus.Preparing);
        _campProvisionDue.Add((quote.DueTick, hero.Id));
    }

    private CampProvisionBlock CheckCampProvision(Character? hero, Army? army, City? city, CampProvisionQuote quote, out int silver)
    {
        silver = 0;
        CampProvisionBlock block = CampProvisionEligibility(hero, army, city, quote.SourceFaction);
        if (block != CampProvisionBlock.None)
        {
            return block;
        }

        if (army!.Node != quote.Camp)
        {
            return CampProvisionBlock.Camp;
        }

        if (quote.Grain > CampGrainCapacity(army))
        {
            return CampProvisionBlock.Full;
        }

        if (!CampStaple(quote.Commodity) || quote.Grain <= 0 || quote.Grain > CampGrainSurplus(city!, quote.Commodity))
        {
            return CampProvisionBlock.Stock;
        }

        silver = CampGrainCost(city!, quote.Commodity, quote.Grain);
        if (silver > quote.MaxSilver)
        {
            return CampProvisionBlock.Price;
        }

        return hero!.Silver < silver ? CampProvisionBlock.Silver : CampProvisionBlock.None;
    }

    private void StepCampProvisions()
    {
        while (_campProvisionDue.Count > 0 && _campProvisionDue.Min.DueTick <= Tick + 1)
        {
            var (due, person) = _campProvisionDue.Min;
            _campProvisionDue.Remove((due, person));
            CampProvisionOrder order = _campProvisionOrders[person];
            CampProvisionQuote quote = order.Quote;
            var hero = CharacterById(person);
            var army = ArmyById(quote.Army);
            var city = CityAt(quote.Source);
            CampProvisionBlock block = CheckCampProvision(hero, army, city, quote, out int silver);
            if (block != CampProvisionBlock.None)
            {
                _campProvisionOrders[person] = order with { Status = CampProvisionStatus.Cancelled, Block = block };
                continue;
            }

            hero!.Silver -= silver;
            city!.Coffer += silver * 100L;
            city.Stock[quote.Commodity] -= quote.Grain;
            army!.Food += Fix64.FromFraction(quote.Grain, (long)army.Strength * SoldierGrain);
            _cityDirty = true;
            _campProvisionOrders[person] = order with { Status = CampProvisionStatus.Delivered, PaidSilver = silver };
        }
    }

    private void WriteCampProvisionHash(StateHasher hasher)
    {
        if (_campProvisionOrders.Count == 0)
        {
            return;
        }

        hasher.Add(CampProvisionStamp);
        hasher.Add(_campProvisionOrders.Count);
        foreach (var (hero, order) in _campProvisionOrders)
        {
            var quote = order.Quote;
            hasher.Add(hero);
            hasher.Add(quote.Army);
            hasher.Add(quote.Camp);
            hasher.Add(quote.Source);
            hasher.Add(quote.SourceFaction);
            hasher.Add(quote.Commodity);
            hasher.Add(quote.Grain);
            hasher.Add(quote.MaxSilver);
            hasher.Add(quote.DueTick);
            hasher.Add((int)order.Status);
            hasher.Add((int)order.Block);
            hasher.Add(order.PaidSilver);
        }
    }

    private void SaveCampProvisions(SimWriter writer)
    {
        if (_campProvisionOrders.Count == 0)
        {
            return;
        }

        writer.WriteInt32(CampProvisionStamp);
        writer.WriteInt32(_campProvisionOrders.Count);
        foreach (var (hero, order) in _campProvisionOrders)
        {
            var quote = order.Quote;
            writer.WriteInt32(hero);
            writer.WriteInt32(quote.Army);
            writer.WriteInt32(quote.Camp);
            writer.WriteInt32(quote.Source);
            writer.WriteInt32(quote.SourceFaction);
            writer.WriteString(_commodityDefs[quote.Commodity].Id.Value);
            writer.WriteInt64(quote.Grain);
            writer.WriteInt32(quote.MaxSilver);
            writer.WriteInt32(quote.DueTick);
            writer.WriteByte((byte)order.Status);
            writer.WriteByte((byte)order.Block);
            writer.WriteInt32(order.PaidSilver);
        }
    }

    private void LoadCampProvisions(SimReader reader)
    {
        _campProvisionOrders.Clear();
        _campProvisionDue.Clear();
        if (!reader.TryReadTag(CampProvisionStamp))
        {
            return;
        }

        int count = reader.ReadInt32();
        if (count < 0 || count > _people.Count)
        {
            throw new InvalidDataException("Invalid number of civilian camp provision orders.");
        }

        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            int army = reader.ReadInt32();
            int camp = reader.ReadInt32();
            int source = reader.ReadInt32();
            int owner = reader.ReadInt32();
            int commodity = CommodityIndexOf(ContentId.Parse(reader.ReadString()));
            var quote = new CampProvisionQuote(army, camp, source, owner, commodity,
                reader.ReadInt64(), reader.ReadInt32(), reader.ReadInt32());
            var order = new CampProvisionOrder(quote, (CampProvisionStatus)reader.ReadByte(), (CampProvisionBlock)reader.ReadByte(), reader.ReadInt32());
            if (CharacterById(hero) is null || army < 0 || camp < 0 || camp >= _regions.Length || IsSea(camp)
                || CityAt(source) is null || owner < 0 || owner >= _factions.Length || !CampStaple(commodity)
                || quote.Grain <= 0 || quote.MaxSilver <= 0 || quote.DueTick <= 0 || !Enum.IsDefined(order.Status)
                || !Enum.IsDefined(order.Block) || order.PaidSilver < 0 || order.PaidSilver > quote.MaxSilver
                || (order.Status == CampProvisionStatus.Preparing && quote.DueTick <= Tick)
                || (order.Status == CampProvisionStatus.Delivered) != (order.PaidSilver > 0)
                || (order.Status == CampProvisionStatus.Cancelled) != (order.Block != CampProvisionBlock.None)
                || !_campProvisionOrders.TryAdd(hero, order))
            {
                throw new InvalidDataException("Invalid civilian camp provision order.");
            }

            if (order.Status == CampProvisionStatus.Preparing)
            {
                _campProvisionDue.Add((quote.DueTick, hero));
            }
        }
    }
}
