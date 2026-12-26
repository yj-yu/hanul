using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Towns (고을 살림): every land region holds a town whose people, markets, workshops, office and guilds live their own
/// economy, linked to the others by merchants on the roads and the sea lanes. Towns a hero watches are reckoned every
/// day; the rest every few days in one step, spread over the days by region so the load is even. Each town draws only
/// from its own random stream and changes only its own state when it is reckoned, so the towns of a day may be
/// reckoned on several cores at once; trade, the court's share and the events follow one after another in fixed order.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between the reckonings of a town nobody watches.</summary>
    public const int CityStride = 4;

    /// <summary>Percent of the taxes a town sends up to the court unless told otherwise.</summary>
    public const int DefaultRemit = 40;

    /// <summary>Days of use the market wants in stock before storage buildings.</summary>
    public const int CoverDays = 10;

    /// <summary>Per mille of a class able to work.</summary>
    public const int WorkingShare = 600;

    /// <summary>Most sea regions a merchant ship crosses between two harbours.</summary>
    public const int MaxSeaHops = 6;

    /// <summary>Sea trade roads kept from each harbour, the nearest first.</summary>
    public const int SeaRoutesPerPort = 6;

    /// <summary>Each tier past the last listed one needs this many tenths of the people of the one before.</summary>
    public const int TierStepTenths = 16;

    private const ulong CityStream = 0x434954595F4C4946UL;

    private CommodityDef[] _commodityDefs = Array.Empty<CommodityDef>();
    private ClassDef[] _classDefs = Array.Empty<ClassDef>();
    private DistrictDef[] _districtDefs = Array.Empty<DistrictDef>();
    private WorkshopDef[] _workshopDefs = Array.Empty<WorkshopDef>();
    private OfficeDef[] _officeDefs = Array.Empty<OfficeDef>();
    private PolicyDef[] _policyDefs = Array.Empty<PolicyDef>();
    private GuildDef[] _guildDefs = Array.Empty<GuildDef>();
    private TaxDef[] _taxDefs = Array.Empty<TaxDef>();
    private CityTierDef[] _tierDefs = Array.Empty<CityTierDef>();
    private SpecialtyDef[] _specialtyDefs = Array.Empty<SpecialtyDef>();
    private ShockDef[] _shockDefs = Array.Empty<ShockDef>();
    private CityRules? _cityRules;
    private City?[] _cities = Array.Empty<City?>();
    private readonly List<TradeRoute> _routes = new();
    private int[] _citySilver = Array.Empty<int>();

    // The towns are hashed into one digest, made again only after something changed them (the day's reckoning, an
    // order, a capture or a load), so hashing every tick does not walk every market.
    private ulong _cityDigest;
    private bool _cityDirty = true;

    /// <summary>Most cores the day's towns are reckoned on; 1 reckons them one after another (the answer is the same).</summary>
    public int CityThreads { get; set; } = Environment.ProcessorCount;

    public IReadOnlyList<CommodityDef> CommodityList => _commodityDefs;

    public IReadOnlyList<ClassDef> ClassList => _classDefs;

    public IReadOnlyList<DistrictDef> DistrictList => _districtDefs;

    public IReadOnlyList<WorkshopDef> WorkshopList => _workshopDefs;

    public IReadOnlyList<OfficeDef> OfficeList => _officeDefs;

    public IReadOnlyList<PolicyDef> PolicyList => _policyDefs;

    public IReadOnlyList<GuildDef> GuildList => _guildDefs;

    public IReadOnlyList<TaxDef> TaxList => _taxDefs;

    /// <summary>The listed tiers by rank; <see cref="TierPopulation"/> carries them on past the last.</summary>
    public IReadOnlyList<CityTierDef> TierList => _tierDefs;

    public IReadOnlyList<SpecialtyDef> SpecialtyList => _specialtyDefs;

    public IReadOnlyList<ShockDef> ShockList => _shockDefs;

    /// <summary>The merchant houses of the world in id order.</summary>
    public IReadOnlyList<MerchantHouse> MerchantHouses => _merchantHouses;

    public IReadOnlyList<TradeRoute> TradeRoutes => _routes;

    /// <summary>The town of a region, or null for the sea or a world without town content.</summary>
    public City? CityAt(int region) => region >= 0 && region < _cities.Length ? _cities[region] : null;

    /// <summary>Towns in region order.</summary>
    public IEnumerable<City> Cities
    {
        get
        {
            for (int r = 0; r < _cities.Length; r++)
            {
                if (_cities[r] is City city)
                {
                    yield return city;
                }
            }
        }
    }

    /// <summary>Silver the towns of a court sent up to its treasury today.</summary>
    public int CitySilverOf(int faction) => faction >= 0 && faction < _citySilver.Length ? _citySilver[faction] : 0;

    public int CommodityIndexOf(ContentId id) => IndexOf(_commodityDefs, id, d => d.Id);

    public int ClassIndexOf(ContentId id) => IndexOf(_classDefs, id, d => d.Id);

    public int DistrictIndexOf(ContentId id) => IndexOf(_districtDefs, id, d => d.Id);

    public int WorkshopIndexOf(ContentId id) => IndexOf(_workshopDefs, id, d => d.Id);

    public int OfficeIndexOf(ContentId id) => IndexOf(_officeDefs, id, d => d.Id);

    public int PolicyIndexOf(ContentId id) => IndexOf(_policyDefs, id, d => d.Id);

    public int GuildIndexOf(ContentId id) => IndexOf(_guildDefs, id, d => d.Id);

    public int TaxIndexOf(ContentId id) => IndexOf(_taxDefs, id, d => d.Id);

    private static int IndexOf<T>(T[] defs, ContentId id, Func<T, ContentId> key)
    {
        for (int i = 0; i < defs.Length; i++)
        {
            if (key(defs[i]) == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The price of a commodity in a town, in 푼 a unit.</summary>
    public int PriceOf(City city, int commodity)
    {
        ArgumentNullException.ThrowIfNull(city);
        return Math.Max(1, _commodityDefs[commodity].Price * city.Price[commodity] / 100 * HardshipPrices(city.Region) / 100);
    }

    /// <summary>People a town needs to reach tier <paramref name="rank"/>; tiers past the listed ones go on by <see cref="TierStepTenths"/>.</summary>
    public long TierPopulation(int rank)
    {
        if (_tierDefs.Length == 0 || rank <= 0)
        {
            return 0;
        }

        if (rank < _tierDefs.Length)
        {
            return _tierDefs[rank].Population;
        }

        long people = _tierDefs[^1].Population;
        for (int r = _tierDefs.Length - 1; r < rank && people < long.MaxValue / TierStepTenths; r++)
        {
            people = people * TierStepTenths / 10;
        }

        return people;
    }

    /// <summary>Districts a town of tier <paramref name="rank"/> may hold; past the listed tiers the room grows with the people.</summary>
    public int TierDistricts(int rank)
    {
        if (_tierDefs.Length == 0)
        {
            return 0;
        }

        if (rank < _tierDefs.Length)
        {
            return _tierDefs[Math.Max(0, rank)].Districts;
        }

        // Past the list, room grows with the people: each tier needs TierStepTenths/10 times the people.
        long districts = _tierDefs[^1].Districts;
        for (int r = _tierDefs.Length - 1; r < rank && districts < 100_000; r++)
        {
            districts = districts * TierStepTenths / 10;
        }

        return (int)districts;
    }

    /// <summary>The listed tier at or below a rank (the last for ranks past the list), and how many steps past it the rank is.</summary>
    public (CityTierDef? Tier, int Beyond) TierOf(int rank)
    {
        if (_tierDefs.Length == 0)
        {
            return (null, 0);
        }

        return rank < _tierDefs.Length ? (_tierDefs[Math.Max(0, rank)], 0) : (_tierDefs[^1], rank - (_tierDefs.Length - 1));
    }

    private int TierFor(long people)
    {
        int rank = 0;
        while (rank < 1000 && people >= TierPopulation(rank + 1))
        {
            rank++;
        }

        return rank;
    }

    // ---------------------------------------------------------------- setup

    private void InitCities()
    {
        _commodityDefs = _content.Commodities.ToArray();
        _classDefs = _content.Classes.ToArray();
        _districtDefs = _content.Districts.ToArray();
        _workshopDefs = _content.Workshops.ToArray();
        _officeDefs = _content.Offices.ToArray();
        _policyDefs = _content.Policies.ToArray();
        _guildDefs = _content.Guilds.ToArray();
        _taxDefs = _content.Taxes.ToArray();
        _tierDefs = _content.Tiers.ToArray();
        _specialtyDefs = _content.Specialties.ToArray();
        _shockDefs = _content.Shocks.ToArray();
        _merchantHouses.Clear();
        _nextMerchantHouseId = 0;
        _cities = new City?[_regions.Length];
        _citySilver = new int[_factions.Length];
        _routes.Clear();
        _cityDirty = true;
        if (_classDefs.Length == 0)
        {
            return;
        }

        _cityRules = new CityRules(this);
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regionData[r].Kind == RegionKind.Land)
            {
                _cities[r] = FoundCity(r);
            }
        }

        BuildRoutes();
    }

    private City NewCity(int region) =>
        new(region, _classDefs.Length, _commodityDefs.Length, _officeDefs.Length, _policyDefs.Length, _taxDefs.Length, _guildDefs.Length, _specialtyDefs.Length,
            Seed ^ CityStream ^ ((ulong)(region + 1) * 0x9E3779B97F4A7C15UL));

    /// <summary>
    /// A town as the world finds it: people from the region's development and harvest, shared out by class; homes for
    /// all of them; fields that feed them and the workshops that fit the ground; a market stocked for ten days; clerks.
    /// </summary>
    private City FoundCity(int region)
    {
        CityRules rules = _cityRules!;
        City city = NewCity(region);
        Region data = _regionData[region];
        int development = _regionRealm.Length > region ? _regionRealm[region].Development : 1;
        long people = 1200 + development * development * 700 + data.Food * 20;
        if (data.Capital)
        {
            people = people * 3 / 2;
        }

        for (int k = 0; k < _classDefs.Length; k++)
        {
            city.People[k] = (int)(people * _classDefs[k].Share / 1000);
        }

        for (int t = 0; t < _taxDefs.Length; t++)
        {
            city.TaxLevels[t] = _taxDefs[t].Default;
        }

        city.Tier = TierFor(city.Population);
        city.Peak = city.Population;
        city.LastStepDay = -1;

        // Districts: the starting ones, then whatever the ground and the people call for.
        for (int d = 0; d < _districtDefs.Length; d++)
        {
            if (_districtDefs[d].Start || (DistrictFits(region, d) && (_districtDefs[d].Port || _districtDefs[d].Terrain.Count > 0)))
            {
                city.Districts.Add(new CityDistrict(d));
            }
        }

        for (int k = 0; k < _classDefs.Length; k++)
        {
            for (int guard = 0; guard < 20 && rules.HousingOf(city, k, null) < city.People[k]; guard++)
            {
                int best = -1;
                for (int d = 0; d < _districtDefs.Length; d++)
                {
                    if (DistrictFits(region, d) && rules.DistrictHouses(d, k) > (best < 0 ? 0 : rules.DistrictHouses(best, k)))
                    {
                        best = d;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                city.Districts.Add(new CityDistrict(best));
            }
        }

        // Workshops: grain enough to feed everyone, then one of each that fits, grown to its demand.
        int[] order = rules.SeedOrder;
        for (int i = 0; i < order.Length; i++)
        {
            int w = order[i];
            if (!WorkshopFits(city, w) || _workshopDefs[w].Tier > city.Tier)
            {
                continue;
            }

            int levels = rules.SeedLevels(city, w);
            for (int l = 0; l < levels; l++)
            {
                if (!SeedLevel(city, w))
                {
                    break;
                }
            }
        }

        rules.Reckon(city, 1, ReadOnlyCityDay(region), stockOnly: true);
        for (int o = 0; o < _officeDefs.Length; o++)
        {
            if (_officeDefs[o].Tier <= city.Tier)
            {
                HireClerk(city, o);
            }
        }

        city.Coffer = 100 * 100;
        return city;
    }

    /// <summary>Adds a level to the first workshop of the kind, or a new one at level one in a district with room (a new district when none has).</summary>
    private bool SeedLevel(City city, int w)
    {
        for (int i = 0; i < city.Workshops.Count; i++)
        {
            if (city.Workshops[i].Def == w)
            {
                if (_workshopDefs[w].MaxLevel > 0 && city.Workshops[i].Level >= _workshopDefs[w].MaxLevel)
                {
                    return false;
                }

                city.Workshops[i].Level++;
                return true;
            }
        }

        int district = FreeDistrict(city, _cityRules!.WorkshopDistrict[w]);
        if (district < 0)
        {
            if (!DistrictFits(city.Region, _cityRules!.WorkshopDistrict[w]))
            {
                return false;
            }

            city.Districts.Add(new CityDistrict(_cityRules!.WorkshopDistrict[w]));
            district = city.Districts.Count - 1;
        }

        city.Workshops.Add(new CityWorkshop(w, district) { Level = 1, Running = 1000 });
        return true;
    }

    /// <summary>Index of a district of the kind with a free workshop place, or -1.</summary>
    public int FreeDistrict(City city, int districtDef)
    {
        ArgumentNullException.ThrowIfNull(city);
        for (int d = 0; d < city.Districts.Count; d++)
        {
            if (city.Districts[d].Def == districtDef && WorkshopsIn(city, d) < _districtDefs[districtDef].Slots)
            {
                return d;
            }
        }

        return -1;
    }

    /// <summary>Workshops standing or queued in a district of a town.</summary>
    public int WorkshopsIn(City city, int district)
    {
        ArgumentNullException.ThrowIfNull(city);
        int n = 0;
        for (int i = 0; i < city.Workshops.Count; i++)
        {
            if (city.Workshops[i].District == district)
            {
                n++;
            }
        }

        for (int i = 0; i < city.Projects.Count; i++)
        {
            if (city.Projects[i].Kind == CityWorkKind.Workshop && city.Projects[i].Target == district)
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>Whether the ground of the region allows the district at all (tier aside).</summary>
    public bool DistrictFits(int region, int districtDef)
    {
        DistrictDef d = _districtDefs[districtDef];
        Region data = _regionData[region];
        return (!d.Port || data.Port) && (d.Terrain.Count == 0 || Contains(d.Terrain, data.Terrain));
    }

    /// <summary>Whether the region's ground and goods allow the workshop at all (tier and places aside).</summary>
    public bool WorkshopFits(City city, int workshopDef)
    {
        ArgumentNullException.ThrowIfNull(city);
        WorkshopDef w = _workshopDefs[workshopDef];
        Region data = _regionData[city.Region];
        if ((w.Port && !data.Port) || (w.Terrain.Count > 0 && !Contains(w.Terrain, data.Terrain)))
        {
            return false;
        }

        if (w.Goods.Count > 0)
        {
            bool any = false;
            for (int g = 0; g < w.Goods.Count && !any; g++)
            {
                any = Contains(data.Goods, w.Goods[g]);
            }

            if (!any)
            {
                return false;
            }
        }

        return DistrictFits(city.Region, _cityRules!.WorkshopDistrict[workshopDef]);
    }

    private static bool Contains<T>(IReadOnlyList<T> list, T value)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(list[i], value))
            {
                return true;
            }
        }

        return false;
    }

    internal void HireClerk(City city, int office)
    {
        Region data = _regionData[city.Region];
        int owner = _regions[city.Region].Owner;
        ContentId cultureId = owner >= 0 ? _factions[owner].Culture : data.Culture;
        Culture culture = _content.GetCulture(cultureId);
        CityOfficial seat = city.Offices[office];
        seat.Clear();
        seat.Given = PersonNames.Given(culture, city.Random);
        seat.Family = PersonNames.Family(culture, city.Random);
        seat.Ability = 20 + city.Random.NextInt(45);
        seat.Honesty = 25 + city.Random.NextInt(70);
    }

    // ---------------------------------------------------------------- the day

    /// <summary>What a town's reckoning reads from the rest of the world, gathered before the towns are reckoned.</summary>
    internal readonly record struct CityDay(int Day, int Tick, int DaysPerYear, int Order, int Governance, int Owner, bool Attended, string? Season = null);

    private CityDay ReadOnlyCityDay(int region) =>
        new(Day, Tick, DaysPerYear, _regionRealm.Length > region ? _regionRealm[region].Order : 50, 0, _regions[region].Owner, false, CurrentSeason?.Id);

    private void CityDaily()
    {
        if (_cityRules is null)
        {
            return;
        }

        Array.Clear(_citySilver);
        bool[] attended = new bool[_regions.Length];
        int[] governance = new int[_regions.Length];
        Array.Fill(governance, -1);
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Governs >= 0 && person.Governs < governance.Length && governance[person.Governs] < 0)
            {
                governance[person.Governs] = person.Governance;
            }
        }

        for (int h = 0; h < _heroes.Count; h++)
        {
            Character? hero = CharacterById(_heroes[h]);
            if (hero is null || !hero.IsAlive)
            {
                continue;
            }

            int at = LocationOf(hero);
            if (at >= 0 && at < attended.Length)
            {
                attended[at] = true;
            }

            if (hero.Governs >= 0 && hero.Governs < attended.Length)
            {
                attended[hero.Governs] = true;
            }

            if (hero.Post == CharacterPost.Ruler && hero.Faction >= 0)
            {
                for (int r = 0; r < _regions.Length; r++)
                {
                    attended[r] |= _regions[r].Owner == hero.Faction;
                }
            }
        }

        string? season = CurrentSeason?.Id;
        var due = new List<City>();
        var days = new List<CityDay>();
        var steps = new List<int>();
        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is not City city)
            {
                continue;
            }

            int period = attended[r] ? 1 : CityStride;
            int since = Day - city.LastStepDay;
            if (since < period || (period > 1 && (Day + r) % period != 0))
            {
                continue;
            }

            due.Add(city);
            steps.Add(Math.Min(since, 2 * CityStride));
            days.Add(new CityDay(Day, Tick, DaysPerYear, _regionRealm.Length > r ? _regionRealm[r].Order : 50, Math.Max(0, governance[r]), _regions[r].Owner, attended[r], season));
        }

        CountGarrisons();
        CountOmens();
        CityRules rules = _cityRules;
        if (CityThreads > 1 && due.Count >= 16)
        {
            Parallel.For(0, due.Count, new ParallelOptions { MaxDegreeOfParallelism = CityThreads }, i => rules.Reckon(due[i], steps[i], days[i], stockOnly: false));
        }
        else
        {
            for (int i = 0; i < due.Count; i++)
            {
                rules.Reckon(due[i], steps[i], days[i], stockOnly: false);
            }
        }

        for (int i = 0; i < due.Count; i++)
        {
            due[i].LastStepDay = Day;
            CityStewardship.RespondToFoodCrisis(this, rules, due[i]);
        }

        _cityDirty = true;
        TradeDaily(attended);
        HousesDaily();
        MarketMigrationDaily();
        WarLoans();
        ProvisionedArmies();
        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is City city)
            {
                SettleCity(city);
            }
        }

        for (int i = 0; i < due.Count; i++)
        {
            List<CampaignEvent> news = rules.TakeEvents(due[i]);
            for (int e = 0; e < news.Count; e++)
            {
                _events.Add(news[e]);
                if (news[e].Kind == CampaignEventKind.CityShock)
                {
                    EchoShock(due[i]);
                }
            }
        }
    }

    /// <summary>Morale a garrison gains a day in a town that kept it well supplied.</summary>
    private static readonly Fix64 ProvisionedMorale = Fix64.FromInt(2);

    /// <summary>
    /// Marks what moves each town's wants beyond trade and war: hard times in its land, and whether it is a holy site
    /// of a faith (more so with pilgrims on the road to it).
    /// </summary>
    private void CountOmens()
    {
        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is City city)
            {
                city.Hard = 0;
                city.Holy = 0;
            }
        }

        for (int i = 0; i < _hardships.Count; i++)
        {
            if (_hardships[i].Region < _cities.Length && !HardshipList[_hardships[i].Def].Boon && _cities[_hardships[i].Region] is City hard)
            {
                hard.Hard++;
            }
        }

        for (int f = 0; f < _holySites.Length; f++)
        {
            int[] sites = _holySites[f];
            for (int k = 0; k < sites.Length; k++)
            {
                if (sites[k] >= 0 && sites[k] < _cities.Length && _cities[sites[k]] is City holy)
                {
                    holy.Holy = Math.Max(holy.Holy, 1);
                }
            }
        }

        for (int i = 0; i < _pilgrimages.Count; i++)
        {
            int site = _pilgrimages[i].Site;
            if (site >= 0 && site < _cities.Length && _cities[site] is City visited)
            {
                visited.Holy = 2;
            }
        }
    }

    /// <summary>
    /// Counts the soldiers of each holder's own idle armies in its towns, for the market's army wants, and how near
    /// the war is to each town: an enemy (or outlaw) army in its region or the next.
    /// </summary>
    private void CountGarrisons()
    {
        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is City city)
            {
                city.Garrison = 0;
                city.Peril = 0;
            }
        }

        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || army.Node < 0 || army.Node >= _cities.Length)
            {
                continue;
            }

            if (!army.Outlaw && army.State == ArmyState.Idle && AtHome(army) && _cities[army.Node] is City home)
            {
                home.Garrison += army.Strength;
            }

            if (_cities[army.Node] is City at && HostileToLand(army, _regions[army.Node].Owner) && _regions[army.Node].Owner >= 0)
            {
                at.Peril = 2;
            }

            int[] links = _links[army.Node];
            for (int k = 0; k < links.Length; k++)
            {
                int n = links[k];
                if (_cities[n] is City near && near.Peril < 1 && _regions[n].Owner >= 0 && HostileToLand(army, _regions[n].Owner))
                {
                    near.Peril = 1;
                }
            }
        }
    }

    /// <summary>
    /// What bread costs across a court's towns, in percent of a fair price: in each town the cheapest grain on sale,
    /// weighed by its people; 100 with no towns.
    /// </summary>
    public int BreadPriceOf(int faction)
    {
        if (_cityRules is null || !ValidFaction(faction))
        {
            return 100;
        }

        int[] staples = _cityRules.KindMembers[(int)CommodityKind.Staple];
        long weighted = 0;
        long people = 0;
        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is not City town || _regions[r].Owner != faction || staples.Length == 0)
            {
                continue;
            }

            int cheapest = int.MaxValue;
            foreach (int c in staples)
            {
                cheapest = Math.Min(cheapest, town.Price[c]);
            }

            long weight = Math.Max(1, town.Population);
            weighted += cheapest * weight;
            people += weight;
        }

        return people == 0 ? 100 : (int)(weighted / people);
    }

    /// <summary>Thousandths of a unit of grain a soldier eats a day, as townsfolk do.</summary>
    public const int SoldierGrain = 100;

    /// <summary>
    /// A court's army camped in the field next to its own land is fed from there (carts reach a camp, not a column on the march): the court buys grain at the nearest own
    /// town's market (the lowest region id among equals), leaving the town a quarter of what it wants, and pays for
    /// it with the garrisons' wants at the settling. A town with an enemy in its lands sends nothing out.
    /// </summary>
    internal void SupplyFromTown(Army army)
    {
        if (_cityRules is null || army.Outlaw || army.Faction < 0 || army.State != ArmyState.Idle || army.Node < 0 || army.Strength <= 0)
        {
            return;
        }

        int need = MaxFoodDays - 1 - army.Food.FloorToInt();
        if (need <= 0)
        {
            return;
        }

        City? depot = SupplyDepotOf(army);
        if (depot is null)
        {
            return;
        }

        long perDay = (long)army.Strength * SoldierGrain;
        long wanted = perDay * need;
        long taken = 0;
        foreach (int c in _cityRules.KindMembers[(int)CommodityKind.Staple])
        {
            long spare = ArmyGrainSurplus(depot, c);
            long take = Math.Min(spare, wanted - taken);
            if (take <= 0)
            {
                continue;
            }

            depot.Stock[c] -= take;
            depot.ArmyBought += take * _cityRules.PriceOf(depot, c) / 1000;
            taken += take;
        }

        if (taken > 0)
        {
            army.Food += Fix64.FromInt((int)Math.Min(int.MaxValue, taken)) / Fix64.FromInt((int)Math.Min(int.MaxValue, perDay));
            _cityDirty = true;
        }
    }

    /// <summary>The own town an army in the field draws its grain from: in a region next to its own, held by its court and not under threat.</summary>
    public City? SupplyDepotOf(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        return SupplyDepotAt(army, RegionOf(army));
    }

    private City? SupplyDepotAt(Army army, int camp)
    {
        if ((uint)camp >= (uint)_regions.Length || army.Faction < 0)
        {
            return null;
        }

        int[] links = _links[camp];
        City? best = null;
        for (int k = 0; k < links.Length; k++)
        {
            int n = links[k];
            if (_regions[n].Owner == army.Faction && _cities[n] is City town && town.Peril < 2 && (best is null || n < best.Region))
            {
                best = town;
            }
        }

        return best;
    }

    private static long ArmyGrainSurplus(City depot, int commodity) =>
        Math.Max(0, depot.Stock[commodity] - depot.Desired[commodity] / 4);

    /// <summary>Rations currently available at a land camp, from local stores or the market that supplies it.</summary>
    public ArmyCampSupply? SupplyAtArmyCamp(Army army, int camp)
    {
        ArgumentNullException.ThrowIfNull(army);
        if ((uint)camp >= (uint)_regions.Length || _sea[camp] || army.Faction < 0 || army.Outlaw || army.Strength <= 0)
            return null;

        if (_regions[camp].Owner == army.Faction)
            return new ArmyCampSupply(camp, IsLocal: true, Fix64.FromInt(_regions[camp].Food));

        if (_cityRules is null || SupplyDepotAt(army, camp) is not { } depot)
            return null;

        long surplus = 0;
        foreach (int commodity in _cityRules.KindMembers[(int)CommodityKind.Staple])
            surplus += ArmyGrainSurplus(depot, commodity);

        long perDay = (long)army.Strength * SoldierGrain;
        return new ArmyCampSupply(depot.Region, IsLocal: false, Fix64.FromFraction(surplus, perDay));
    }

    /// <summary>Per mille of each good in a town's market a raiding army carries off an hour.</summary>
    public const int PlunderPerMille = 5;

    /// <summary>What plunder fetches in silver, as a divisor of its market worth: the fence's cut and what spoils on the road.</summary>
    public const int PlunderFence = 2;

    /// <summary>A raiding army empties the stalls of the town it stands in; the silver goes to its court, or to the band's chest.</summary>
    internal void PlunderMarket(Army army)
    {
        if (_cityRules is null || _cities[army.Node] is not City town)
        {
            return;
        }

        long worth = 0;
        bool stockChanged = false;
        for (int c = 0; c < town.Stock.Length; c++)
        {
            long take = town.Stock[c] * PlunderPerMille / 1000;
            if (take <= 0)
            {
                continue;
            }

            town.Stock[c] -= take;
            stockChanged = true;
            worth += take * _cityRules.PriceOf(town, c) / 1000;
        }

        // Inventory changes before the plunder is worth a whole silver.
        _cityDirty |= stockChanged;

        // The 푼 left over from a whole silver ride along to the next hour's take.
        long total = worth + army.PlunderCarry;
        int silver = (int)Math.Min(int.MaxValue / 4, total / 100 / PlunderFence);
        army.PlunderCarry = (int)(total - (long)silver * 100 * PlunderFence);
        if (silver <= 0)
        {
            return;
        }

        army.Plundered += silver;
        if (army.Outlaw)
        {
            army.Loot += silver;
        }
        else if (army.Faction >= 0)
        {
            _factions[army.Faction].Silver += silver;
        }
        else if (CharacterById(army.General) is { IsAlive: true } captain)
        {
            // A free band's take goes into its captain's purse.
            captain.Silver += silver;
        }
    }

    /// <summary>Days the news of a shock keeps a town down the road wanting, of the shock's own.</summary>
    public const int EchoDaysPercent = 50;

    /// <summary>The news of a shock runs down the town's roads: each town at the other end that has none of its own wants the same goods, at half the pull.</summary>
    private void EchoShock(City city)
    {
        if (city.Shock < 0 || city.ShockEcho)
        {
            return;
        }

        int days = Math.Max(1, (city.ShockUntil - Day) * EchoDaysPercent / 100);
        for (int i = 0; i < _routes.Count; i++)
        {
            TradeRoute route = _routes[i];
            int other = route.A == city.Region ? route.B : route.B == city.Region ? route.A : -1;
            if (other < 0 || _cities[other] is not City near || near.Shock >= 0 || !RouteOpen(route))
            {
                continue;
            }

            if (_shockDefs[city.Shock].Port && !_regionData[other].Port)
            {
                continue;
            }

            near.Shock = city.Shock;
            near.ShockEcho = true;
            near.ShockUntil = Day + days;
            _cityDirty = true;
        }
    }

    /// <summary>Armies quartered in a town that kept them in salt, wine, cloth and arms rest in better heart.</summary>
    private void ProvisionedArmies()
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && !army.Outlaw && army.State == ArmyState.Idle && AtHome(army) && _cities[army.Node] is City { Garrison: > 0, Provisioned: >= 800 })
            {
                army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + ProvisionedMorale);
            }
        }
    }

    /// <summary>Covers a coffer in the red from the court's share, sends the court its whole silver, pays the court people in office, and clears seats whose holder died or left the court.</summary>
    private void SettleCity(City city)
    {
        int owner = _regions[city.Region].Owner;
        if (city.Coffer < 0 && city.Owing > 0)
        {
            // A town in the red keeps back the court's share until its own coffer is out of debt.
            long cover = Math.Min(city.Owing, -city.Coffer);
            city.Owing -= cover;
            city.Coffer += cover;
        }

        if (owner >= 0 && city.Owing >= 100)
        {
            int silver = (int)Math.Min(int.MaxValue / 4, city.Owing / 100);
            city.Owing -= silver * 100L;
            _factions[owner].Silver += silver;
            _citySilver[owner] += silver;
            city.LastRemitted = silver;
        }
        else if (owner < 0 && city.Owing > 0)
        {
            city.Coffer += city.Owing;
            city.Owing = 0;
        }

        // The court pays the town for what its garrison bought, as far as the treasury goes; the rest is taken.
        city.LastArmyPaid = 0;
        if (city.ArmyBought >= 100)
        {
            int silver = (int)Math.Min(int.MaxValue / 4, city.ArmyBought / 100);
            int paid = owner >= 0 ? Math.Clamp(Math.Min(silver, _factions[owner].Silver), 0, silver) : 0;
            city.ArmyBought -= silver * 100L;
            if (paid > 0)
            {
                _factions[owner].Silver -= paid;
                _citySilver[owner] -= paid;
                city.Coffer += paid * 100L;
                city.LastArmyPaid = paid;
            }
        }

        for (int o = 0; o < city.Offices.Length; o++)
        {
            CityOfficial seat = city.Offices[o];
            if (seat.Person < 0)
            {
                continue;
            }

            Character? person = CharacterById(seat.Person);
            if (person is null || !person.IsAlive || person.Faction != owner || owner < 0)
            {
                seat.Clear();
                continue;
            }

            if (seat.Owed >= 100)
            {
                person.Silver += seat.Owed / 100;
                seat.Owed %= 100;
            }
        }
    }

    /// <summary>The town's contentment as order for its region: a fifth of its distance from even and what its works add, within eight.</summary>
    private int CityOrder(int region) => CityAt(region)?.OrderBonus ?? 0;

    /// <summary>A town taken by force: its people sour, clerks of the old court flee, its queue is dropped, and the clerks run it again.</summary>
    /// <summary>Per mille of each good in the market a taken town loses to the sack.</summary>
    public const int SackPerMille = 300;

    /// <summary>Percent of a taken town's coffer the captor carries off to its treasury.</summary>
    public const int SackCofferPercent = 40;

    private void CityCaptured(int region, int captor)
    {
        if (CityAt(region) is not City city)
        {
            return;
        }

        _cityDirty = true;
        if (!_defecting && !SparedThisCapture(region))
        {
            // Taken by force: the soldiers empty the stalls and the strongroom.
            for (int c = 0; c < city.Stock.Length; c++)
            {
                city.Stock[c] -= city.Stock[c] * SackPerMille / 1000;
            }

            int loot = 0;
            if (city.Coffer > 0)
            {
                long taken = city.Coffer * SackCofferPercent / 100;
                city.Coffer -= taken;
                loot = (int)Math.Min(int.MaxValue / 4, taken / 100);
                if (ValidFaction(captor) && loot > 0)
                {
                    _factions[captor].Silver += loot;
                }
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CitySacked, region, -1, -1, captor, Value: SackPerMille, Amount: loot));
        }

        for (int k = 0; k < city.Approval.Length; k++)
        {
            city.Approval[k] = Math.Max(0, city.Approval[k] - 15);
        }

        for (int i = city.Projects.Count - 1; i >= 0; i--)
        {
            city.Projects.RemoveAt(i);
        }

        city.Steward = true;
        city.Remit = DefaultRemit;
        city.Owing = 0;
    }

    // ---------------------------------------------------------------- hash and save

    private void WriteCityHash(StateHasher hasher)
    {
        if (_cityDirty)
        {
            var digest = new StateHasher();
            WriteCityState(digest);
            _cityDigest = digest.Finish();
            _cityDirty = false;
        }

        hasher.Add(_cityDigest);
    }

    private void WriteCityState(StateHasher hasher)
    {
        hasher.Add(_cities.Length);
        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is not City c)
            {
                hasher.Add(false);
                continue;
            }

            hasher.Add(true);
            AddAll(hasher, c.People);
            AddAll(hasher, c.Approval);
            AddAll(hasher, c.Basic);
            AddAll(hasher, c.Comfort);
            AddAll(hasher, c.Luxury);
            AddAll(hasher, c.Housing);
            AddAll(hasher, c.Stock);
            AddAll(hasher, c.Price);
            AddAll(hasher, c.Desired);
            AddAll(hasher, c.Made);
            AddAll(hasher, c.Used);
            AddAll(hasher, c.Moved);
            AddAll(hasher, c.Carried);
            hasher.Add(c.Districts.Count);
            for (int i = 0; i < c.Districts.Count; i++)
            {
                hasher.Add(c.Districts[i].Def);
            }

            hasher.Add(c.Workshops.Count);
            for (int i = 0; i < c.Workshops.Count; i++)
            {
                hasher.Add(c.Workshops[i].Def);
                hasher.Add(c.Workshops[i].District);
                hasher.Add(c.Workshops[i].Level);
                hasher.Add(c.Workshops[i].Running);
            }

            hasher.Add(c.Projects.Count);
            for (int i = 0; i < c.Projects.Count; i++)
            {
                hasher.Add((byte)c.Projects[i].Kind);
                hasher.Add(c.Projects[i].Def);
                hasher.Add(c.Projects[i].Target);
                hasher.Add(c.Projects[i].DaysLeft);
                hasher.Add(c.Projects[i].Paid);
                hasher.Add(c.Projects[i].Days);
                hasher.Add(c.Projects[i].Done);
                hasher.Add(c.Projects[i].Lacking);
            }

            for (int i = 0; i < c.Offices.Length; i++)
            {
                CityOfficial seat = c.Offices[i];
                hasher.Add(seat.Person);
                hasher.Add(seat.Given);
                hasher.Add(seat.Family);
                hasher.Add(seat.Ability);
                hasher.Add(seat.Honesty);
                hasher.Add(seat.Owed);
            }

            for (int i = 0; i < c.Policies.Length; i++)
            {
                hasher.Add(c.PolicyFlag(i));
            }

            AddAll(hasher, c.TaxLevels);
            hasher.Add(c.Guilds.Count);
            for (int i = 0; i < c.Guilds.Count; i++)
            {
                hasher.Add(c.Guilds[i].Def);
                hasher.Add(c.Guilds[i].FormedDay);
                hasher.Add(c.Guilds[i].Influence);
                hasher.Add(c.Guilds[i].Chartered);
            }

            AddAll(hasher, c.GuildBanUntil);
            hasher.Add(c.Coffer);
            hasher.Add(c.Owing);
            hasher.Add(c.Remit);
            hasher.Add(c.Steward);
            hasher.Add(c.Tier);
            hasher.Add(c.LastStepDay);
            hasher.Add(c.TradeValue);
            hasher.Add(c.TradeCapacity);
            hasher.Add(c.OrderBonus);
            hasher.Add(c.LastTaxes);
            hasher.Add(c.LastUpkeep);
            hasher.Add(c.LastSkimmed);
            hasher.Add(c.LastRemitted);
            hasher.Add(c.Peak);
            RandomState state = c.Random.State;
            hasher.Add(state.S0);
            hasher.Add(state.S1);
            hasher.Add(state.S2);
            hasher.Add(state.S3);
        }

        hasher.Add(_routes.Count);
        for (int i = 0; i < _routes.Count; i++)
        {
            hasher.Add(_routes[i].LastDay);
            hasher.Add(_routes[i].LastValue);
        }

        AddAll(hasher, _citySilver);
        WriteMerchantHouseState(hasher);
    }

    private static void AddAll(StateHasher hasher, int[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            hasher.Add(values[i]);
        }
    }

    private static void AddAll(StateHasher hasher, long[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            hasher.Add(values[i]);
        }
    }

    private void SaveCities(SimWriter writer)
    {
        writer.WriteInt32(_cities.Length);
        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is not City c)
            {
                writer.WriteBool(false);
                continue;
            }

            writer.WriteBool(true);
            WriteAll(writer, c.People);
            WriteAll(writer, c.Approval);
            WriteAll(writer, c.Basic);
            WriteAll(writer, c.Comfort);
            WriteAll(writer, c.Luxury);
            WriteAll(writer, c.Housing);
            WriteAll(writer, c.Stock);
            WriteAll(writer, c.Price);
            WriteAll(writer, c.Desired);
            WriteAll(writer, c.Made);
            WriteAll(writer, c.Used);
            WriteAll(writer, c.Moved);
            WriteAll(writer, c.Carried);
            writer.WriteInt32(c.Districts.Count);
            for (int i = 0; i < c.Districts.Count; i++)
            {
                writer.WriteInt32(c.Districts[i].Def);
            }

            writer.WriteInt32(c.Workshops.Count);
            for (int i = 0; i < c.Workshops.Count; i++)
            {
                writer.WriteInt32(c.Workshops[i].Def);
                writer.WriteInt32(c.Workshops[i].District);
                writer.WriteInt32(c.Workshops[i].Level);
                writer.WriteInt32(c.Workshops[i].Running);
            }

            writer.WriteInt32(c.Projects.Count);
            for (int i = 0; i < c.Projects.Count; i++)
            {
                writer.WriteByte((byte)c.Projects[i].Kind);
                writer.WriteInt32(c.Projects[i].Def);
                writer.WriteInt32(c.Projects[i].Target);
                writer.WriteInt32(c.Projects[i].DaysLeft);
                writer.WriteInt32(c.Projects[i].Paid);
                writer.WriteInt32(c.Projects[i].Days);
                writer.WriteInt64(c.Projects[i].Done);
                writer.WriteInt32(c.Projects[i].Lacking);
            }

            for (int i = 0; i < c.Offices.Length; i++)
            {
                CityOfficial seat = c.Offices[i];
                writer.WriteInt32(seat.Person);
                writer.WriteString(seat.Given);
                writer.WriteString(seat.Family);
                writer.WriteInt32(seat.Ability);
                writer.WriteInt32(seat.Honesty);
                writer.WriteInt32(seat.Owed);
            }

            for (int i = 0; i < c.Policies.Length; i++)
            {
                writer.WriteByte(c.PolicyFlag(i));
            }

            WriteAll(writer, c.TaxLevels);
            writer.WriteInt32(c.Guilds.Count);
            for (int i = 0; i < c.Guilds.Count; i++)
            {
                writer.WriteInt32(c.Guilds[i].Def);
                writer.WriteInt32(c.Guilds[i].FormedDay);
                writer.WriteInt32(c.Guilds[i].Influence);
                writer.WriteBool(c.Guilds[i].Chartered);
            }

            WriteAll(writer, c.GuildBanUntil);
            writer.WriteInt64(c.Coffer);
            writer.WriteInt64(c.Owing);
            writer.WriteInt32(c.Remit);
            writer.WriteBool(c.Steward);
            writer.WriteInt32(c.Tier);
            writer.WriteInt32(c.LastStepDay);
            writer.WriteInt64(c.TradeValue);
            writer.WriteInt32(c.TradeCapacity);
            writer.WriteInt32(c.OrderBonus);
            writer.WriteInt64(c.LastTaxes);
            writer.WriteInt64(c.LastUpkeep);
            writer.WriteInt64(c.LastSkimmed);
            writer.WriteInt32(c.LastRemitted);
            writer.WriteInt32(c.Peak);
            RandomState state = c.Random.State;
            writer.WriteUInt64(state.S0);
            writer.WriteUInt64(state.S1);
            writer.WriteUInt64(state.S2);
            writer.WriteUInt64(state.S3);
        }

        writer.WriteInt32(_routes.Count);
        for (int i = 0; i < _routes.Count; i++)
        {
            writer.WriteInt32(_routes[i].LastDay);
            writer.WriteInt64(_routes[i].LastValue);
        }

        WriteAll(writer, _citySilver);
        SaveMerchantHouses(writer);
    }

    private static void WriteAll(SimWriter writer, int[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            writer.WriteInt32(values[i]);
        }
    }

    private static void WriteAll(SimWriter writer, long[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            writer.WriteInt64(values[i]);
        }
    }

    private void LoadCities(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count != _cities.Length)
        {
            throw new InvalidDataException($"Snapshot has {count} town slots, this world has {_cities.Length}.");
        }

        for (int r = 0; r < count; r++)
        {
            if (!reader.ReadBool())
            {
                _cities[r] = null;
                continue;
            }

            City c = NewCity(r);
            ReadAll(reader, c.People);
            ReadAll(reader, c.Approval);
            ReadAll(reader, c.Basic);
            ReadAll(reader, c.Comfort);
            ReadAll(reader, c.Luxury);
            ReadAll(reader, c.Housing);
            ReadAll(reader, c.Stock);
            ReadAll(reader, c.Price);
            ReadAll(reader, c.Desired);
            ReadAll(reader, c.Made);
            ReadAll(reader, c.Used);
            ReadAll(reader, c.Moved);
            ReadAll(reader, c.Carried);
            int districts = reader.ReadInt32();
            for (int i = 0; i < districts; i++)
            {
                c.Districts.Add(new CityDistrict(reader.ReadInt32()));
            }

            int workshops = reader.ReadInt32();
            for (int i = 0; i < workshops; i++)
            {
                int def = reader.ReadInt32();
                int district = reader.ReadInt32();
                c.Workshops.Add(new CityWorkshop(def, district) { Level = reader.ReadInt32(), Running = reader.ReadInt32() });
            }

            int projects = reader.ReadInt32();
            for (int i = 0; i < projects; i++)
            {
                var kind = (CityWorkKind)reader.ReadByte();
                int def = reader.ReadInt32();
                int target = reader.ReadInt32();
                int left = reader.ReadInt32();
                int paid = reader.ReadInt32();
                int days = reader.ReadInt32();
                long done = reader.ReadInt64();
                int lacking = reader.ReadInt32();
                c.Projects.Add(new CityProject { Kind = kind, Def = def, Target = target, DaysLeft = left, Paid = paid, Days = days, Done = done, Lacking = lacking });
            }

            for (int i = 0; i < c.Offices.Length; i++)
            {
                CityOfficial seat = c.Offices[i];
                seat.Person = reader.ReadInt32();
                seat.Given = reader.ReadString();
                seat.Family = reader.ReadString();
                seat.Ability = reader.ReadInt32();
                seat.Honesty = reader.ReadInt32();
                seat.Owed = reader.ReadInt32();
            }

            for (int i = 0; i < c.Policies.Length; i++)
            {
                byte flag = reader.ReadByte();
                c.Policies[i] = flag != 0;
                if (flag == 2)
                {
                    c.EmergencyFoodPolicy = i;
                }
            }

            ReadAll(reader, c.TaxLevels);
            int guilds = reader.ReadInt32();
            for (int i = 0; i < guilds; i++)
            {
                int def = reader.ReadInt32();
                int formed = reader.ReadInt32();
                c.Guilds.Add(new CityGuild(def, formed) { Influence = reader.ReadInt32(), Chartered = reader.ReadBool() });
            }

            ReadAll(reader, c.GuildBanUntil);
            c.Coffer = reader.ReadInt64();
            c.Owing = reader.ReadInt64();
            c.Remit = reader.ReadInt32();
            c.Steward = reader.ReadBool();
            c.Tier = reader.ReadInt32();
            c.LastStepDay = reader.ReadInt32();
            c.TradeValue = reader.ReadInt64();
            c.TradeCapacity = reader.ReadInt32();
            c.OrderBonus = reader.ReadInt32();
            c.LastTaxes = reader.ReadInt64();
            c.LastUpkeep = reader.ReadInt64();
            c.LastSkimmed = reader.ReadInt64();
            c.LastRemitted = reader.ReadInt32();
            c.Peak = reader.ReadInt32();
            c.Random = DeterministicRandom.FromState(new RandomState(reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64()));
            _cities[r] = c;
        }

        int routes = reader.ReadInt32();
        if (routes != _routes.Count)
        {
            throw new InvalidDataException($"Snapshot has {routes} trade roads, this world has {_routes.Count}.");
        }

        for (int i = 0; i < routes; i++)
        {
            _routes[i].LastDay = reader.ReadInt32();
            _routes[i].LastValue = reader.ReadInt64();
        }

        ReadAll(reader, _citySilver);
        LoadMerchantHouses(reader);
        _cityDirty = true;
    }

    private static void ReadAll(SimReader reader, int[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = reader.ReadInt32();
        }
    }

    private static void ReadAll(SimReader reader, long[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = reader.ReadInt64();
        }
    }
}
