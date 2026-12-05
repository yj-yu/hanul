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
    public int SpeculationOf(City city)
    {
        for (int p = 0; p < _policyDefs.Length; p++)
        {
            if (city.Policies[p] && _policyDefs[p].FoodCrisis == FoodCrisisResponse.ReleaseHoard)
            {
                return 0;
            }
        }

        return Math.Clamp(100 + CityStatOf(city, CityStat.Speculation), 0, 300);
    }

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

    /// <summary>Percent of its capital a neutral merchant house lends its court in a war.</summary>
    public const int LoanShare = 30;

    /// <summary>Percent the court owes on top of what it borrowed.</summary>
    public const int LoanInterest = 20;

    /// <summary>Days a war loan may run before the house counts it lost and the town's merchants turn sour.</summary>
    public const int LoanTermDays = 120;

    /// <summary>Capital in 푼 a house keeps before it will lend: fifty silver.</summary>
    public const long LoanFloor = 5_000;

    /// <summary>Approval the town's merchants lose when their court breaks a loan, and gain when it pays one off.</summary>
    public const int LoanTrust = 20;

    /// <summary>Silver under which a court at war borrows from its towns' houses: three days of wages, twenty at least.</summary>
    public int BorrowBelow(int faction) => ValidFaction(faction) ? Math.Max(20, WagesOf(faction) * 3) : 0;

    /// <summary>The share a house offers on a new war loan, accounting for local trust and recent levies.</summary>
    public int LoanShareOf(MerchantHouse house)
    {
        ArgumentNullException.ThrowIfNull(house);
        int approval = MerchantClass >= 0 && CityAt(house.Home) is { } city ? city.Approval[MerchantClass] : 50;
        int trust = Math.Max(0, approval - 70) / 3 - Math.Max(0, 50 - approval) / 2;
        int levy = house.LevyWaitDays(Day) > 0 ? 10 : 0;
        return Math.Clamp(LoanShare + trust - levy, 10, 40);
    }

    /// <summary>푼 a court owes the merchant houses in all.</summary>
    public long DebtOf(int faction)
    {
        long debt = 0;
        for (int i = 0; i < _merchantHouses.Count; i++)
        {
            if (_merchantHouses[i].LentTo == faction)
            {
                debt += _merchantHouses[i].Lent;
            }
        }

        return debt;
    }

    /// <summary>
    /// War loans: a court at war whose treasury runs low borrows a share of each house's capital in its towns, and
    /// pays it back with interest once the treasury is full again. A loan dies with the town (the captor owes
    /// nothing) or after its term, and a broken loan sours the town's merchants.
    /// </summary>
    internal void WarLoans()
    {
        int merchant = MerchantClass;
        for (int i = 0; i < _merchantHouses.Count; i++)
        {
            MerchantHouse house = _merchantHouses[i];
            int owner = _regions[house.Home].Owner;
            City? city = _cities[house.Home];
            if (house.LentTo >= 0)
            {
                int debtor = house.LentTo;
                if (debtor != owner || !ValidFaction(debtor))
                {
                    // The town changed hands: the new holder does not pay the old court's debts.
                    BreakLoan(house, city, merchant, sour: false);
                    continue;
                }

                int spare = _factions[debtor].Silver - BorrowBelow(debtor) * 3;
                if (spare > 0)
                {
                    int paid = (int)Math.Min(spare, (house.Lent + 99) / 100);
                    _factions[debtor].Silver -= paid;
                    house.Capital += Math.Min(house.Lent, paid * 100L);
                    house.Lent = Math.Max(0, house.Lent - paid * 100L);
                    if (house.Lent == 0)
                    {
                        house.LentTo = -1;
                        if (city is not null && merchant >= 0)
                        {
                            city.Approval[merchant] = Math.Min(100, city.Approval[merchant] + LoanTrust / 2);
                        }

                        _events.Add(new CampaignEvent(Tick, CampaignEventKind.WarLoanRepaid, house.Home, -1, -1, debtor, Value: house.Id));
                    }
                }
                else if (Day - house.LentDay > LoanTermDays)
                {
                    BreakLoan(house, city, merchant, sour: true);
                }

                continue;
            }

            if (!ValidFaction(owner) || !AtWarWithAnyone(owner) || _factions[owner].Silver >= BorrowBelow(owner) || house.Capital < LoanFloor)
            {
                continue;
            }

            int silver = (int)Math.Min(int.MaxValue / 4, house.Capital * LoanShareOf(house) / 100 / 100);
            if (silver <= 0)
            {
                continue;
            }

            house.Capital -= silver * 100L;
            house.Lent = silver * 100L * (100 + LoanInterest) / 100;
            house.LentTo = owner;
            house.LentDay = Day;
            _factions[owner].Silver += silver;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.WarLoanTaken, house.Home, -1, -1, owner, Value: house.Id, Amount: silver));
        }
    }

    private void BreakLoan(MerchantHouse house, City? city, int merchant, bool sour)
    {
        int debtor = house.LentTo;
        house.Lent = 0;
        house.LentTo = -1;
        if (sour && city is not null && merchant >= 0)
        {
            city.Approval[merchant] = Math.Max(0, city.Approval[merchant] - LoanTrust);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.WarLoanBroken, house.Home, -1, -1, debtor, Value: house.Id));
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

    private bool CityHouseOrder(CityHouseCommand command)
    {
        if (!MayGovern(command.PlayerId, command.Region) || CityAt(command.Region) is not City city || MerchantHouseById(command.House) is not MerchantHouse house || house.Home != command.Region)
        {
            return false;
        }

        int merchant = MerchantClass;
        switch (command.Action)
        {
            case HouseAction.Seize:
            {
                long units = house.Hoarded;
                if (units <= 0)
                {
                    return false;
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
                return true;
            }

            case HouseAction.Levy:
            {
                long levy = house.LevyAmount;
                if (house.LevyWaitDays(Day) > 0 || levy == 0)
                {
                    return false;
                }

                house.Capital -= levy;
                city.Coffer += levy;
                house.LastLevyDay = Day;
                if (merchant >= 0)
                {
                    city.Approval[merchant] = Math.Max(0, city.Approval[merchant] - 6);
                }

                return true;
            }

            default:
                return false;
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
                hasher.Add(c.Hard);
                hasher.Add(c.Holy);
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
            hasher.Add(h.LentTo);
            hasher.Add(h.Lent);
            hasher.Add(h.LentDay);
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
                writer.WriteInt32(c.Hard);
                writer.WriteInt32(c.Holy);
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
            writer.WriteInt32(h.LentTo);
            writer.WriteInt64(h.Lent);
            writer.WriteInt32(h.LentDay);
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
                c.Hard = reader.ReadInt32();
                c.Holy = reader.ReadInt32();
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
            h.LentTo = reader.ReadInt32();
            h.Lent = reader.ReadInt64();
            h.LentDay = reader.ReadInt32();
            _merchantHouses.Add(h);
        }
    }
}
