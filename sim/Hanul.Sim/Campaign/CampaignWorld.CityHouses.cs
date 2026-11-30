using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The merchant houses (상단) of the towns: founded where merchants are many and trade runs, they put carts on the
/// town's roads and take the profit of what those carts carry, buy more carts as their capital grows, and go under
/// when it runs out. In a lean year a house may buy up its town's grain and hold it back until the price is high, and
/// the governor may forbid it, levy the house, or seize what it holds.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Units a day one cart carries on a road.</summary>
    public const int CartLoad = 4;

    /// <summary>What a cart costs a house, in 푼.</summary>
    public const int CartPrice = 3000;

    /// <summary>What a cart costs to keep a day, in 푼.</summary>
    public const int CartUpkeep = 4;

    /// <summary>Percent of the worth of the goods a house's carts haul that it takes as a carter's fee.</summary>
    public const int FreightPercent = 4;

    /// <summary>Merchants a town needs for each house it can hold.</summary>
    public const int MerchantsPerHouse = 500;

    /// <summary>Most houses one town holds.</summary>
    public const int HousesPerTown = 4;

    /// <summary>Days between two levies on one house.</summary>
    public const int LevyDays = 90;

    private readonly List<MerchantHouse> _merchantHouses = new();
    private int _nextMerchantHouseId;

    /// <summary>The house with the id, or null.</summary>
    public MerchantHouse? MerchantHouseById(int id)
    {
        for (int i = 0; i < _merchantHouses.Count; i++)
        {
            if (_merchantHouses[i].Id == id)
            {
                return _merchantHouses[i];
            }
        }

        return null;
    }

    /// <summary>The houses based in a region's town, in id order.</summary>
    public IEnumerable<MerchantHouse> HousesAt(int region)
    {
        for (int i = 0; i < _merchantHouses.Count; i++)
        {
            if (_merchantHouses[i].Home == region)
            {
                yield return _merchantHouses[i];
            }
        }
    }

    /// <summary>Percent the town's merchant houses buy up grain at in a lean year; 0 when forbidden.</summary>
    public int SpeculationOf(City city) => Math.Clamp(100 + CityStatOf(city, CityStat.Speculation), 0, 300);

    private int[] HouseCartsByRegion()
    {
        int[] carts = new int[_regions.Length];
        for (int i = 0; i < _merchantHouses.Count; i++)
        {
            carts[_merchantHouses[i].Home] += _merchantHouses[i].Carts;
        }

        return carts;
    }

    /// <summary>Shares a road's profit among the houses of both ends by their carts, in id order; the rounding stays with the road.</summary>
    private void ShareProfit(int a, int b, int carts, long profit)
    {
        for (int i = 0; i < _merchantHouses.Count; i++)
        {
            MerchantHouse house = _merchantHouses[i];
            if (house.Home != a && house.Home != b)
            {
                continue;
            }

            long part = profit * house.Carts / Math.Max(1, carts);
            house.Capital += part;
            house.LastProfit += part;
            house.Earned += part;
        }
    }

    private void HousesDaily()
    {
        CityRules rules = _cityRules!;
        for (int i = 0; i < _merchantHouses.Count; i++)
        {
            _merchantHouses[i].LastProfit = 0;
        }

        // Upkeep, growth, grain, and the end of the houses that ran out.
        for (int i = _merchantHouses.Count - 1; i >= 0; i--)
        {
            MerchantHouse house = _merchantHouses[i];
            City? city = _cities[house.Home];
            house.Capital -= (long)house.Carts * CartUpkeep;
            if (city is null || house.Capital < -CartPrice)
            {
                if (city is not null)
                {
                    ReleaseHoard(city, house, rules, told: false);
                }

                _events.Add(new CampaignEvent(Tick, CampaignEventKind.MerchantHouseFailed, house.Home, -1, -1, _regions[house.Home].Owner, Value: house.Id));
                _merchantHouses.RemoveAt(i);
                continue;
            }

            if (house.Capital >= (long)CartPrice * (house.Carts + 2))
            {
                house.Carts++;
                house.Capital -= CartPrice;
            }

            Speculate(city, house, rules);
        }

        // New houses where the merchants are many and the town trades.
        int[] count = new int[_regions.Length];
        for (int i = 0; i < _merchantHouses.Count; i++)
        {
            count[_merchantHouses[i].Home]++;
        }

        int merchant = MerchantClass;
        if (merchant < 0)
        {
            return;
        }

        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is not City city || city.TradeValue <= 0)
            {
                continue;
            }

            int room = Math.Min(HousesPerTown, city.People[merchant] / MerchantsPerHouse);
            if (count[r] >= room || city.Random.NextInt(60) != 0)
            {
                continue;
            }

            FoundHouse(city);
            count[r]++;
        }
    }

    /// <summary>Founds a merchant house in the town, its family drawn from the town's own stream.</summary>
    internal MerchantHouse FoundHouse(City city)
    {
        int r = city.Region;
        int owner = _regions[r].Owner;
        ContentId culture = owner >= 0 ? _factions[owner].Culture : _regionData[r].Culture;
        string family = PersonNames.Family(_content.GetCulture(culture), city.Random);
        var house = new MerchantHouse(_nextMerchantHouseId++, r, family, culture, _commodityDefs.Length, Day) { Capital = 15000, Carts = 2 };
        _merchantHouses.Add(house);
        _cityDirty = true;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MerchantHouseFounded, r, -1, -1, owner, Value: house.Id));
        return house;
    }

    /// <summary>
    /// A house and its town's grain: in a lean year, while the price is not yet wild, it buys up a share of the market
    /// and holds it back; when the price has soared, the year turns, or the governor forbids it, it sells it all.
    /// </summary>
    private void Speculate(City city, MerchantHouse house, CityRules rules)
    {
        int appetite = SpeculationOf(city);
        int[] staples = rules.KindMembers[(int)CommodityKind.Staple];
        bool held = house.Hoarded > 0;
        bool sell = held && (appetite == 0 || city.Harvest >= 95);
        for (int s = 0; s < staples.Length && !sell && held; s++)
        {
            sell |= house.Hoard[staples[s]] > 0 && city.Price[staples[s]] >= 260;
        }

        if (sell)
        {
            ReleaseHoard(city, house, rules, told: true);
            return;
        }

        if (appetite == 0 || city.Harvest >= 90 || house.Capital <= 0)
        {
            return;
        }

        for (int s = 0; s < staples.Length; s++)
        {
            int c = staples[s];
            if (city.Price[c] < 100 || city.Price[c] > 220 || city.Stock[c] <= 0)
            {
                continue;
            }

            int price = rules.PriceOf(city, c);
            long amount = Math.Min(city.Stock[c] * 3 / 100 * appetite / 100, house.Capital * 1000 / Math.Max(1, price));
            if (amount <= 0)
            {
                continue;
            }

            long paid = amount * price / 1000;
            city.Stock[c] -= amount;
            house.Hoard[c] += amount;
            house.HoardCost += paid;
            house.Capital -= paid;
        }
    }

    private void ReleaseHoard(City city, MerchantHouse house, CityRules rules, bool told)
    {
        long units = 0;
        for (int c = 0; c < house.Hoard.Length; c++)
        {
            if (house.Hoard[c] <= 0)
            {
                continue;
            }

            long amount = house.Hoard[c];
            city.Stock[c] += amount;
            house.Capital += amount * rules.PriceOf(city, c) / 1000;
            units += amount;
            house.Hoard[c] = 0;
        }

        house.HoardCost = 0;
        if (told && units >= 1000)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.HoardReleased, city.Region, -1, -1, _regions[city.Region].Owner, Value: house.Id, Amount: (int)Math.Min(int.MaxValue, units / 1000)));
        }
    }

    private void CityHouseOrder(CityHouseCommand command)
    {
        if (!MayGovern(command.PlayerId, command.Region) || CityAt(command.Region) is not City city || MerchantHouseById(command.House) is not MerchantHouse house || house.Home != command.Region)
        {
            return;
        }

        int merchant = MerchantClass;
        switch (command.Action)
        {
            case HouseAction.Seize:
            {
                long units = house.Hoarded;
                if (units <= 0)
                {
                    return;
                }

                for (int c = 0; c < house.Hoard.Length; c++)
                {
                    city.Stock[c] += house.Hoard[c];
                    house.Hoard[c] = 0;
                }

                house.HoardCost = 0;
                if (merchant >= 0)
                {
                    city.Approval[merchant] = Math.Max(0, city.Approval[merchant] - 10);
                }

                _events.Add(new CampaignEvent(Tick, CampaignEventKind.HoardSeized, city.Region, -1, -1, _regions[city.Region].Owner, Value: house.Id, Amount: (int)Math.Min(int.MaxValue, units / 1000)));
                break;
            }

            case HouseAction.Levy:
            {
                if (Day - house.LastLevyDay < LevyDays || house.Capital <= 0)
                {
                    return;
                }

                long levy = house.Capital / 5;
                house.Capital -= levy;
                city.Coffer += levy;
                house.LastLevyDay = Day;
                if (merchant >= 0)
                {
                    city.Approval[merchant] = Math.Max(0, city.Approval[merchant] - 6);
                }

                break;
            }

            default:
                break;
        }
    }

    // ---------------------------------------------------------------- hash and save

    private void WriteMerchantHouseState(StateHasher hasher)
    {
        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is City c)
            {
                hasher.Add(c.Harvest);
                hasher.Add(c.HarvestYear);
                hasher.Add(c.Provisioned);
                hasher.Add(c.Shock);
                hasher.Add(c.ShockUntil);
                hasher.Add(c.ShockEcho);
                hasher.Add(c.Peril);
                hasher.Add(c.ArmyBought);
                hasher.Add(c.LastArmyPaid);
                AddAll(hasher, c.Premium);
                for (int s = 0; s < c.Famed.Length; s++)
                {
                    hasher.Add(c.Famed[s]);
                }
            }
        }

        hasher.Add(_nextMerchantHouseId);
        hasher.Add(_merchantHouses.Count);
        for (int i = 0; i < _merchantHouses.Count; i++)
        {
            MerchantHouse h = _merchantHouses[i];
            hasher.Add(h.Id);
            hasher.Add(h.Home);
            hasher.Add(h.Family);
            hasher.Add(h.Culture.Value);
            hasher.Add(h.FoundedDay);
            hasher.Add(h.Capital);
            hasher.Add(h.Carts);
            hasher.Add(h.LastProfit);
            hasher.Add(h.Earned);
            AddAll(hasher, h.Hoard);
            hasher.Add(h.HoardCost);
            hasher.Add(h.LastLevyDay);
        }
    }

    private void SaveMerchantHouses(SimWriter writer)
    {
        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is City c)
            {
                writer.WriteInt32(c.Harvest);
                writer.WriteInt32(c.HarvestYear);
                writer.WriteInt32(c.Provisioned);
                writer.WriteInt32(c.Shock);
                writer.WriteInt32(c.ShockUntil);
                writer.WriteBool(c.ShockEcho);
                writer.WriteInt32(c.Peril);
                writer.WriteInt64(c.ArmyBought);
                writer.WriteInt32(c.LastArmyPaid);
                WriteAll(writer, c.Premium);
                for (int s = 0; s < c.Famed.Length; s++)
                {
                    writer.WriteBool(c.Famed[s]);
                }
            }
        }

        writer.WriteInt32(_nextMerchantHouseId);
        writer.WriteInt32(_merchantHouses.Count);
        for (int i = 0; i < _merchantHouses.Count; i++)
        {
            MerchantHouse h = _merchantHouses[i];
            writer.WriteInt32(h.Id);
            writer.WriteInt32(h.Home);
            writer.WriteString(h.Family);
            writer.WriteString(h.Culture.Value);
            writer.WriteInt32(h.FoundedDay);
            writer.WriteInt64(h.Capital);
            writer.WriteInt32(h.Carts);
            writer.WriteInt64(h.LastProfit);
            writer.WriteInt64(h.Earned);
            WriteAll(writer, h.Hoard);
            writer.WriteInt64(h.HoardCost);
            writer.WriteInt32(h.LastLevyDay);
        }
    }

    private void LoadMerchantHouses(SimReader reader)
    {
        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is City c)
            {
                c.Harvest = reader.ReadInt32();
                c.HarvestYear = reader.ReadInt32();
                c.Provisioned = reader.ReadInt32();
                c.Shock = reader.ReadInt32();
                c.ShockUntil = reader.ReadInt32();
                c.ShockEcho = reader.ReadBool();
                c.Peril = reader.ReadInt32();
                c.ArmyBought = reader.ReadInt64();
                c.LastArmyPaid = reader.ReadInt32();
                ReadAll(reader, c.Premium);
                for (int s = 0; s < c.Famed.Length; s++)
                {
                    c.Famed[s] = reader.ReadBool();
                }
            }
        }

        _nextMerchantHouseId = reader.ReadInt32();
        int count = reader.ReadInt32();
        _merchantHouses.Clear();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            int home = reader.ReadInt32();
            string family = reader.ReadString();
            ContentId culture = ContentId.Parse(reader.ReadString());
            int founded = reader.ReadInt32();
            var h = new MerchantHouse(id, home, family, culture, _commodityDefs.Length, founded)
            {
                Capital = reader.ReadInt64(),
                Carts = reader.ReadInt32(),
                LastProfit = reader.ReadInt64(),
                Earned = reader.ReadInt64(),
            };
            ReadAll(reader, h.Hoard);
            h.HoardCost = reader.ReadInt64();
            h.LastLevyDay = reader.ReadInt32();
            _merchantHouses.Add(h);
        }
    }
}
