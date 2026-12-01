using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A copy of a merchant house's public ledger as it stood on a visit.</summary>
public readonly record struct MarketHouseLedger(int House, int Region, int Tick, string Family, int Carts, long Capital, long TradeIncome);

public sealed record RecordMarketHouseCommand : SimCommand
{
    public required int Region { get; init; }
    public required int House { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int MarketHouseWatchTag = 0x5448_574D; // MWHT
    private readonly SortedDictionary<int, MarketHouseLedger> _marketHouseWatches = new();

    public MarketHouseLedger? MarketHouseWatchOf(int hero) =>
        _marketHouseWatches.TryGetValue(hero, out MarketHouseLedger entry) ? entry : null;

    public bool CanReadMarketHouseLedger(Character hero, int region) =>
        IsHero(hero.Id) && hero.IsAlive && hero.HeldBy < 0 && hero.Post is not (CharacterPost.Prisoner or CharacterPost.Child)
        && hero.Army < 0 && hero.Follows < 0 && hero.TravelTo < 0 && hero.Region == region
        && !IsJailed(hero) && !IsAsleep(hero) && CityAt(region) is not null;

    public MarketHouseLedger? ReadLocalMarketHouseLedger(Character hero, int region, int house) =>
        CanReadMarketHouseLedger(hero, region) && MerchantHouseById(house) is { } current && current.Home == region
            ? new MarketHouseLedger(current.Id, region, Tick, current.Family, current.Carts, current.Capital, current.Earned)
            : null;

    private void RecordMarketHouse(RecordMarketHouseCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || MarketHouseWatchOf(hero.Id)?.House == command.House
            || ReadLocalMarketHouseLedger(hero, command.Region, command.House) is not { } ledger)
        {
            return;
        }

        _marketHouseWatches[hero.Id] = ledger;
    }

    private void HashMarketHouseWatches(StateHasher hasher)
    {
        if (_marketHouseWatches.Count == 0)
        {
            return;
        }

        hasher.Add(MarketHouseWatchTag);
        hasher.Add(_marketHouseWatches.Count);
        foreach ((int hero, MarketHouseLedger record) in _marketHouseWatches)
        {
            hasher.Add(hero);
            hasher.Add(record.House);
            hasher.Add(record.Region);
            hasher.Add(record.Tick);
            hasher.Add(record.Family);
            hasher.Add(record.Carts);
            hasher.Add(record.Capital);
            hasher.Add(record.TradeIncome);
        }
    }

    private void SaveMarketHouseWatches(SimWriter writer)
    {
        if (_marketHouseWatches.Count == 0)
        {
            return;
        }

        writer.WriteInt32(MarketHouseWatchTag);
        writer.WriteInt32(_marketHouseWatches.Count);
        foreach ((int hero, MarketHouseLedger record) in _marketHouseWatches)
        {
            writer.WriteInt32(hero);
            writer.WriteInt32(record.House);
            writer.WriteInt32(record.Region);
            writer.WriteInt32(record.Tick);
            writer.WriteString(record.Family);
            writer.WriteInt32(record.Carts);
            writer.WriteInt64(record.Capital);
            writer.WriteInt64(record.TradeIncome);
        }
    }

    private void LoadMarketHouseWatches(SimReader reader)
    {
        _marketHouseWatches.Clear();
        if (!reader.TryReadTag(MarketHouseWatchTag))
        {
            return;
        }

        int count = reader.ReadInt32();
        if (count < 0 || count > _people.Count)
        {
            throw new InvalidDataException("Invalid number of merchant house observations.");
        }

        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            var record = new MarketHouseLedger(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                reader.ReadString(), reader.ReadInt32(), reader.ReadInt64(), reader.ReadInt64());
            if (CharacterById(hero) is null || (uint)record.House >= (uint)_nextMerchantHouseId || CityAt(record.Region) is null
                || (uint)record.Tick > (uint)Tick || record.Family.Length == 0 || record.Carts <= 0 || record.TradeIncome < 0
                || (MerchantHouseById(record.House) is { } current && (current.Home != record.Region || current.Family != record.Family))
                || !_marketHouseWatches.TryAdd(hero, record))
            {
                throw new InvalidDataException("Invalid merchant house observation.");
            }
        }
    }
}
