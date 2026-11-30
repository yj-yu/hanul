using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>A city modifier with its class and kind resolved to indices (-1 for none).</summary>
internal readonly record struct CityMod(CityStat Stat, int Value, int Class, int Kind);

/// <summary>A class need with its commodity or kind resolved (-1 for none); amounts per thousand people a day.</summary>
internal readonly record struct CityNeed(int Commodity, int Kind, int Amount, NeedLevel Level);

/// <summary>The modifiers on a town summed by stat, by stat and class, and by stat and commodity kind.</summary>
internal sealed class CityStats
{
    private static readonly int StatCount = Enum.GetValues<CityStat>().Length;
    private readonly int[] _all = new int[StatCount];
    private readonly int[] _byClass;
    private readonly int[] _byKind;
    private readonly int _classes;

    public CityStats(int classes)
    {
        _classes = classes;
        _byClass = new int[StatCount * classes];
        _byKind = new int[StatCount * CityRules.KindCount];
    }

    public void Add(CityMod m, long scaled)
    {
        int v = (int)Math.Clamp(scaled, -1_000_000, 1_000_000);
        if (m.Class >= 0)
        {
            _byClass[(int)m.Stat * _classes + m.Class] += v;
        }
        else if (m.Kind >= 0)
        {
            _byKind[(int)m.Stat * CityRules.KindCount + m.Kind] += v;
        }
        else
        {
            _all[(int)m.Stat] += v;
        }
    }

    /// <summary>The stat for everyone, plus what is laid on the class and the kind when they are given.</summary>
    public int Get(CityStat stat, int cls = -1, int kind = -1) =>
        _all[(int)stat] + (cls >= 0 ? _byClass[(int)stat * _classes + cls] : 0) + (kind >= 0 ? _byKind[(int)stat * CityRules.KindCount + kind] : 0);
}

/// <summary>
/// The town content resolved into arrays, and the day's reckoning of one town: work, making, eating, spoiling,
/// prices, births and rising, contentment, taxes, works, tiers, guilds and the clerks' own management. A reckoning
/// changes only its own town and draws only from that town's random stream, so many may run at once.
/// </summary>
internal sealed class CityRules
{
    public static readonly int KindCount = Enum.GetValues<CommodityKind>().Length;

    private readonly CampaignWorld _world;
    private readonly int _c;
    private readonly int _k;

    public CityRules(CampaignWorld world)
    {
        _world = world;
        IReadOnlyList<CommodityDef> commodities = world.CommodityList;
        IReadOnlyList<ClassDef> classes = world.ClassList;
        _c = commodities.Count;
        _k = classes.Count;
        BasePrice = new int[_c];
        Spoil = new int[_c];
        ArmyWant = new int[_c];
        WarWant = new int[_c];
        HardWant = new int[_c];
        HolyWant = new int[_c];
        Kind = new int[_c];
        var members = new List<int>[KindCount];
        for (int i = 0; i < KindCount; i++)
        {
            members[i] = new List<int>();
        }

        for (int i = 0; i < _c; i++)
        {
            BasePrice[i] = commodities[i].Price;
            Spoil[i] = commodities[i].Spoil;
            ArmyWant[i] = commodities[i].Army;
            WarWant[i] = commodities[i].War;
            HardWant[i] = commodities[i].Hard;
            HolyWant[i] = commodities[i].Holy;
            foreach ((string season, int percent) in commodities[i].Seasons)
            {
                if (!_seasonWant.TryGetValue(season, out int[]? wants))
                {
                    wants = new int[_c];
                    _seasonWant[season] = wants;
                }

                wants[i] = percent;
            }

            Kind[i] = (int)commodities[i].Kind;
            members[Kind[i]].Add(i);
        }

        _noWant = new int[_c];
        KindMembers = members.Select(m => m.ToArray()).ToArray();
        BuildClass = Enumerable.Range(0, classes.Count).FirstOrDefault(k => classes[k].Builds, -1);
        RisesTo = new int[_k];
        Idle = new bool[_k];
        Needs = new CityNeed[_k][];
        for (int k = 0; k < _k; k++)
        {
            ClassDef def = classes[k];
            RisesTo[k] = def.RisesTo is { } up ? world.ClassIndexOf(up) : -1;
            Idle[k] = def.Idle;
            Needs[k] = def.Needs.Select(n => new CityNeed(n.Commodity is { } c ? world.CommodityIndexOf(c) : -1, n.Kind is { } kind ? (int)kind : -1, n.Amount, n.Level)).ToArray();
        }

        RankOrder = Enumerable.Range(0, _k).OrderByDescending(k => classes[k].Rank).ThenBy(k => k).ToArray();
        IReadOnlyList<DistrictDef> districts = world.DistrictList;
        DistrictHousing = new int[districts.Count][];
        DistrictEffects = new CityMod[districts.Count][];
        for (int d = 0; d < districts.Count; d++)
        {
            DistrictHousing[d] = new int[_k];
            foreach (ClassHousing h in districts[d].Housing)
            {
                DistrictHousing[d][world.ClassIndexOf(h.Class)] += h.People;
            }

            DistrictEffects[d] = Resolve(districts[d].Effects);
        }

        DistrictMaterials = districts.Select(d => d.Materials.Select(a => (world.CommodityIndexOf(a.Commodity), a.Amount)).ToArray()).ToArray();
        DistrictLabour = districts.Select(d => d.Labour).ToArray();

        IReadOnlyList<WorkshopDef> workshops = world.WorkshopList;
        WorkshopDistrict = new int[workshops.Count];
        WorkshopClass = new int[workshops.Count];
        Inputs = new (int, int)[workshops.Count][];
        Outputs = new (int, int)[workshops.Count][];
        WorkshopEffects = new CityMod[workshops.Count][];
        for (int w = 0; w < workshops.Count; w++)
        {
            WorkshopDef def = workshops[w];
            WorkshopDistrict[w] = world.DistrictIndexOf(def.District);
            WorkshopClass[w] = world.ClassIndexOf(def.Class);
            Inputs[w] = def.Inputs.Select(a => (world.CommodityIndexOf(a.Commodity), a.Amount)).ToArray();
            Outputs[w] = def.Outputs.Select(a => (world.CommodityIndexOf(a.Commodity), a.Amount)).ToArray();
            WorkshopEffects[w] = Resolve(def.Effects);
        }

        WorkshopMaterials = workshops.Select(d => d.Materials.Select(a => (world.CommodityIndexOf(a.Commodity), a.Amount)).ToArray()).ToArray();
        WorkshopLabour = workshops.Select(d => d.Labour).ToArray();

        IReadOnlyList<SpecialtyDef> specialties = world.SpecialtyList;
        SpecialtyCommodity = new int[specialties.Count];
        SpecialtyWorkshop = new int[specialties.Count];
        for (int i = 0; i < specialties.Count; i++)
        {
            SpecialtyCommodity[i] = world.CommodityIndexOf(specialties[i].Commodity);
            SpecialtyWorkshop[i] = world.WorkshopIndexOf(specialties[i].Workshop);
        }

        // Grain first, then the rest in id order, so a new town is fed before it is furnished.
        SeedOrder = Enumerable.Range(0, workshops.Count)
            .Where(w => workshops[w].Seed)
            .OrderBy(w => Outputs[w].Any(o => Kind[o.Item1] == (int)CommodityKind.Staple) ? 0 : 1)
            .ThenBy(w => w)
            .ToArray();
        IReadOnlyList<OfficeDef> offices = world.OfficeList;
        OfficeAbility = offices.Select(o => o.Ability switch
        {
            "valour" => Ability.Valour,
            "wisdom" => Ability.Wisdom,
            "command" => Ability.Command,
            "charm" => Ability.Charm,
            _ => Ability.Governance,
        }).ToArray();
        OfficeEffects = offices.Select(o => Resolve(o.Effects)).ToArray();
        IReadOnlyList<PolicyDef> policies = world.PolicyList;
        PolicyEffects = policies.Select(p => Resolve(p.Effects)).ToArray();
        PolicyApproval = policies.Select(p => p.Approval.Select(a => (a.Class is { } c ? world.ClassIndexOf(c) : -1, a.Value)).ToArray()).ToArray();
        IReadOnlyList<GuildDef> guilds = world.GuildList;
        GuildClass = guilds.Select(g => world.ClassIndexOf(g.Class)).ToArray();
        GuildWorkshops = guilds.Select(g => g.Workshops.Select(world.WorkshopIndexOf).ToArray()).ToArray();
        GuildEffects = guilds.Select(g => Resolve(g.Effects)).ToArray();
        GuildCharter = guilds.Select(g => Resolve(g.Charter)).ToArray();
        GuildWants = guilds.Select(g => g.Wants is { } p ? world.PolicyIndexOf(p) : -1).ToArray();
        IReadOnlyList<TaxDef> taxes = world.TaxList;
        TaxClass = taxes.Select(t => t.Class is { } c ? world.ClassIndexOf(c) : -1).ToArray();
        TaxCommodity = taxes.Select(t => t.Commodity is { } c ? world.CommodityIndexOf(c) : -1).ToArray();
        TaxApprovalClass = taxes.Select(t => t.ApprovalClass is { } c ? world.ClassIndexOf(c) : -1).ToArray();

        CityMod[] Resolve(IReadOnlyList<CityModifier> mods) =>
            mods.Select(m => new CityMod(m.Stat, m.Value, m.Class is { } c ? world.ClassIndexOf(c) : -1, m.Kind is { } kind ? (int)kind : -1)).ToArray();
    }

    public int[] BasePrice { get; }

    public int[] Spoil { get; }

    /// <summary>Per commodity, units a thousand soldiers quartered in a town buy a day.</summary>
    public int[] ArmyWant { get; }

    /// <summary>Per commodity, percent more the town wants with an enemy at the gates (half with one nearby).</summary>
    public int[] WarWant { get; }

    /// <summary>Per commodity, percent more the town wants while its land suffers a hard time.</summary>
    public int[] HardWant { get; }

    /// <summary>Per commodity, percent more a holy town wants (twice that with pilgrims on the road to it).</summary>
    public int[] HolyWant { get; }

    private readonly Dictionary<string, int[]> _seasonWant = new();

    /// <summary>Per commodity, percent more the town wants in the season; zeros for a season that moves nothing.</summary>
    public int[] SeasonWant(string? season) => season is not null && _seasonWant.TryGetValue(season, out int[]? wants) ? wants : _noWant;

    private int[] _noWant = Array.Empty<int>();

    public int[] Kind { get; }

    public int[][] KindMembers { get; }

    public int[] RisesTo { get; }

    public bool[] Idle { get; }

    public CityNeed[][] Needs { get; }

    /// <summary>Classes from the highest rank down: who buys first when the market runs short.</summary>
    public int[] RankOrder { get; }

    public int[][] DistrictHousing { get; }

    public CityMod[][] DistrictEffects { get; }

    /// <summary>The class whose hands the town's works hire, or -1.</summary>
    public int BuildClass { get; }

    public (int Commodity, int Amount)[][] DistrictMaterials { get; }

    public int[] DistrictLabour { get; }

    public (int Commodity, int Amount)[][] WorkshopMaterials { get; }

    public int[] WorkshopLabour { get; }

    public int[] WorkshopDistrict { get; }

    public int[] WorkshopClass { get; }

    public int[] SpecialtyCommodity { get; }

    public int[] SpecialtyWorkshop { get; }

    public (int Commodity, int Amount)[][] Inputs { get; }

    public (int Commodity, int Amount)[][] Outputs { get; }

    public CityMod[][] WorkshopEffects { get; }

    public int[] SeedOrder { get; }

    public Ability[] OfficeAbility { get; }

    public CityMod[][] OfficeEffects { get; }

    public CityMod[][] PolicyEffects { get; }

    public (int Class, int Value)[][] PolicyApproval { get; }

    public int[] GuildClass { get; }

    public int[][] GuildWorkshops { get; }

    public CityMod[][] GuildEffects { get; }

    public CityMod[][] GuildCharter { get; }

    public int[] GuildWants { get; }

    public int[] TaxClass { get; }

    public int[] TaxCommodity { get; }

    public int[] TaxApprovalClass { get; }

    public int DistrictHouses(int district, int cls) => DistrictHousing[district][cls];

    /// <summary>The ability of whoever sits in an office: the court person's, or the clerk's.</summary>
    public int AbilityOf(CityOfficial seat, int office)
    {
        if (seat.Person >= 0)
        {
            Character? person = _world.CharacterById(seat.Person);
            return person is { IsAlive: true } ? person.Get(OfficeAbility[office]) : 0;
        }

        return seat.IsClerk ? seat.Ability : 0;
    }

    public CityStats Stats(City city)
    {
        var stats = new CityStats(_k);
        for (int d = 0; d < city.Districts.Count; d++)
        {
            foreach (CityMod m in DistrictEffects[city.Districts[d].Def])
            {
                stats.Add(m, m.Value);
            }
        }

        for (int i = 0; i < city.Workshops.Count; i++)
        {
            CityWorkshop w = city.Workshops[i];
            if (w.Level <= 0)
            {
                continue;
            }

            bool staffed = _world.WorkshopList[w.Def].Workers > 0;
            foreach (CityMod m in WorkshopEffects[w.Def])
            {
                stats.Add(m, staffed ? (long)m.Value * w.Level * w.Running / 1000 : (long)m.Value * w.Level);
            }
        }

        for (int o = 0; o < city.Offices.Length; o++)
        {
            int ability = AbilityOf(city.Offices[o], o);
            if (ability <= 0)
            {
                continue;
            }

            foreach (CityMod m in OfficeEffects[o])
            {
                stats.Add(m, (long)m.Value * ability / 100);
            }
        }

        for (int p = 0; p < city.Policies.Length; p++)
        {
            if (city.Policies[p])
            {
                foreach (CityMod m in PolicyEffects[p])
                {
                    stats.Add(m, m.Value);
                }
            }
        }

        for (int g = 0; g < city.Guilds.Count; g++)
        {
            CityGuild guild = city.Guilds[g];
            foreach (CityMod m in GuildEffects[guild.Def])
            {
                stats.Add(m, m.Value);
            }

            if (guild.Chartered)
            {
                foreach (CityMod m in GuildCharter[guild.Def])
                {
                    stats.Add(m, m.Value);
                }
            }
        }

        // The holder's laws: how freely trade runs and how eagerly the houses hoard.
        if (_world.Regions[city.Region].Owner >= 0)
        {
            stats.Add(new CityMod(CityStat.Trade, 0, -1, -1), _world.RegionStat(city.Region, RealmStat.Commerce));
            stats.Add(new CityMod(CityStat.Speculation, 0, -1, -1), _world.RegionStat(city.Region, RealmStat.Hoarding));
        }

        return stats;
    }

    /// <summary>Homes for a class: what its districts hold and what buildings add.</summary>
    public int HousingOf(City city, int cls, CityStats? stats)
    {
        long homes = 0;
        for (int d = 0; d < city.Districts.Count; d++)
        {
            homes += DistrictHousing[city.Districts[d].Def][cls];
        }

        homes += (stats ?? Stats(city)).Get(CityStat.Housing, cls);
        return (int)Math.Clamp(homes, 0, int.MaxValue / 2);
    }

    /// <summary>Levels a new town gives a seeded workshop: enough to feed its people for grain, else what its outputs are wanted for (one to three), within the workers of its class.</summary>
    public int SeedLevels(City city, int w)
    {
        WorkshopDef def = _world.WorkshopList[w];
        if (def.Workers <= 0 || Outputs[w].Length == 0)
        {
            return 1;
        }

        int cls = WorkshopClass[w];
        long workforce = (long)city.People[cls] * CampaignWorld.WorkingShare / 1000;
        long busy = 0;
        for (int i = 0; i < city.Workshops.Count; i++)
        {
            CityWorkshop other = city.Workshops[i];
            if (WorkshopClass[other.Def] == cls)
            {
                busy += (long)_world.WorkshopList[other.Def].Workers * other.Level;
            }
        }

        long free = Math.Max(0, workforce - busy);
        int byWorkers = (int)Math.Min(40, free / def.Workers);
        (int out0, int amount) = Outputs[w][0];
        long want = 0;
        for (int k = 0; k < _k; k++)
        {
            foreach (CityNeed n in Needs[k])
            {
                if (n.Commodity == out0 || (n.Commodity < 0 && n.Kind == Kind[out0]))
                {
                    want += (long)city.People[k] * n.Amount / 1000;
                }
            }
        }

        for (int i = 0; i < city.Workshops.Count; i++)
        {
            foreach ((int c, int a) in Inputs[city.Workshops[i].Def])
            {
                want += c == out0 ? (long)a * city.Workshops[i].Level : 0;
            }
        }

        // Grain is shared among the grain fields that fit, with a margin; other goods are made for half again the
        // town's own use so there is some to sell, at most four levels.
        bool staple = Kind[out0] == (int)CommodityKind.Staple;
        if (staple)
        {
            int fields = 0;
            foreach (int s in SeedOrder)
            {
                fields += Outputs[s].Length > 0 && Kind[Outputs[s][0].Item1] == (int)CommodityKind.Staple && _world.WorkshopFits(city, s) ? 1 : 0;
            }

            want = want * 115 / 100 / Math.Max(1, fields);
        }
        else
        {
            want = want * 3 / 2;
        }

        long made = 0;
        for (int i = 0; i < city.Workshops.Count; i++)
        {
            foreach ((int c, int a) in Outputs[city.Workshops[i].Def])
            {
                made += c == out0 ? (long)a * city.Workshops[i].Level : 0;
            }
        }

        long lack = Math.Max(0, want - made);
        int byWant = (int)Math.Min(staple ? 60 : 4, (lack + amount - 1) / amount);
        return Math.Max(staple ? 0 : 1, Math.Min(byWorkers, byWant));
    }

    /// <summary>
    /// A new year's harvest for the town, from its own stream: mostly fair to good, now and then lean, and one year in
    /// twelve or so a blight. Lean and rich years are told.
    /// </summary>
    private static void DrawHarvest(City city, CampaignWorld.CityDay day)
    {
        int year = day.Day / Math.Max(1, day.DaysPerYear);
        if (city.HarvestYear == year)
        {
            return;
        }

        bool first = city.HarvestYear < 0;
        city.HarvestYear = year;
        int roll = city.Random.NextInt(100);
        city.Harvest = roll < 8 ? 40 + city.Random.NextInt(25) : roll < 25 ? 70 + city.Random.NextInt(20) : 90 + city.Random.NextInt(35);
        if (!first && (city.Harvest < 80 || city.Harvest >= 118))
        {
            city.News.Add(new CampaignEvent(day.Tick, CampaignEventKind.CityHarvest, city.Region, -1, -1, day.Owner, Value: city.Harvest));
        }
    }

    /// <summary>
    /// Which famous makes the town holds now (the workshop at its levels, on the right land, with the right goods),
    /// what each adds to the town's own output (returned per commodity) and the premium its make fetches abroad.
    /// </summary>
    private int[] Fame(City city, CampaignWorld.CityDay day, bool announce)
    {
        int[] output = new int[_c];
        Array.Clear(city.Premium);
        IReadOnlyList<SpecialtyDef> specialties = _world.SpecialtyList;
        Region region = _world.RegionData(city.Region);
        for (int s = 0; s < specialties.Count; s++)
        {
            SpecialtyDef def = specialties[s];
            bool held = city.LevelsOf(SpecialtyWorkshop[s]) >= def.Levels
                && (def.Terrain.Count == 0 || def.Terrain.Contains(region.Terrain))
                && (def.Goods.Count == 0 || def.Goods.Any(g => region.Goods.Contains(g)));
            if (held && !city.Famed[s] && announce)
            {
                city.News.Add(new CampaignEvent(day.Tick, CampaignEventKind.CitySpecialtyFamed, city.Region, -1, -1, day.Owner, Value: s));
            }

            city.Famed[s] = held;
            if (held)
            {
                int c = SpecialtyCommodity[s];
                output[c] += def.Output;
                city.Premium[c] = Math.Max(city.Premium[c], def.Premium);
            }
        }

        return output;
    }

    public List<CampaignEvent> TakeEvents(City city)
    {
        var news = new List<CampaignEvent>(city.News);
        city.News.Clear();
        return news;
    }

    // ---------------------------------------------------------------- the reckoning

    public void Reckon(City city, int dt, CampaignWorld.CityDay day, bool stockOnly)
    {
        dt = Math.Max(1, dt);
        CityStats stats = Stats(city);
        int[] people = city.People;
        for (int k = 0; k < _k; k++)
        {
            city.Housing[k] = HousingOf(city, k, stats);
        }

        // Work: each class shares its hands evenly among its workshops.
        long[] workforce = new long[_k];
        long[] wanted = new long[_k];
        for (int k = 0; k < _k; k++)
        {
            workforce[k] = Idle[k] ? 0 : (long)people[k] * CampaignWorld.WorkingShare / 1000;
        }

        for (int i = 0; i < city.Workshops.Count; i++)
        {
            CityWorkshop w = city.Workshops[i];
            if (w.Level > 0)
            {
                wanted[WorkshopClass[w.Def]] += (long)_world.WorkshopList[w.Def].Workers * w.Level;
            }
        }

        int[] staff = new int[_k];
        for (int k = 0; k < _k; k++)
        {
            staff[k] = wanted[k] == 0 ? 1000 : (int)Math.Min(1000, workforce[k] * 1000 / wanted[k]);
        }

        long[] stock = city.Stock;
        long[] demand = new long[_c];
        if (stockOnly)
        {
            AddDemand(city, demand);
            for (int c = 0; c < _c; c++)
            {
                city.Desired[c] = Desired(demand[c], c, stats);
                stock[c] = city.Desired[c];
                city.Price[c] = 100;
            }

            city.TradeCapacity = TradeCapacity(city, stats);
            Fame(city, day, announce: false);
            return;
        }

        DrawHarvest(city, day);
        Strike(city, dt, day);
        int[] famed = Fame(city, day, announce: true);

        // Making: workshops that need nothing first, then those that work up what the others made.
        long[] made = new long[_c];
        long[] used = new long[_c];
        long[] classOutput = new long[_k];
        int governance = day.Governance;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < city.Workshops.Count; i++)
            {
                CityWorkshop w = city.Workshops[i];
                (int Commodity, int Amount)[] inputs = Inputs[w.Def];
                if ((inputs.Length > 0) != (pass == 1))
                {
                    continue;
                }

                WorkshopDef def = _world.WorkshopList[w.Def];
                if (w.Level <= 0 || def.Workers <= 0)
                {
                    w.Running = 1000;
                    continue;
                }

                int cls = WorkshopClass[w.Def];
                long run = staff[cls];
                for (int a = 0; a < inputs.Length; a++)
                {
                    long full = (long)inputs[a].Amount * 1000 * w.Level * dt;
                    demand[inputs[a].Commodity] += (long)inputs[a].Amount * 1000 * w.Level;
                    run = Math.Min(run, full == 0 ? 1000 : stock[inputs[a].Commodity] * 1000 / full);
                }

                run = Math.Max(0, run);
                for (int a = 0; a < inputs.Length; a++)
                {
                    long take = (long)inputs[a].Amount * 1000 * w.Level * dt * run / 1000;
                    take = Math.Min(take, stock[inputs[a].Commodity]);
                    stock[inputs[a].Commodity] -= take;
                    used[inputs[a].Commodity] += take;
                }

                (int Commodity, int Amount)[] outputs = Outputs[w.Def];
                for (int o = 0; o < outputs.Length; o++)
                {
                    int c = outputs[o].Commodity;
                    int bonus = stats.Get(CityStat.Output, cls, Kind[c]) + governance / 10 + famed[c];
                    if (Kind[c] == (int)CommodityKind.Staple)
                    {
                        bonus += city.Harvest - 100;
                    }

                    bonus = Math.Max(-90, bonus);
                    long units = (long)outputs[o].Amount * 1000 * w.Level * dt * run / 1000 * (100 + bonus) / 100;
                    stock[c] += units;
                    made[c] += units;
                    classOutput[cls] += units * PriceOf(city, c) / 1000;
                }

                w.Running = (int)run;
            }
        }

        // Eating and using: the higher classes buy first.
        long[] eaten = new long[_c];
        for (int r = 0; r < RankOrder.Length; r++)
        {
            int k = RankOrder[r];
            long[] want = new long[3];
            long[] got = new long[3];
            foreach (CityNeed n in Needs[k])
            {
                long perDay = (long)people[k] * n.Amount;
                long need = perDay * dt;
                if (n.Commodity >= 0)
                {
                    demand[n.Commodity] += perDay;
                }
                else
                {
                    SpreadDemand(demand, n.Kind, perDay, stock);
                }

                want[(int)n.Level] += need;
                got[(int)n.Level] += Take(stock, n, need, used, eaten);
            }

            city.Basic[k] = Share(got[0], want[0]);
            city.Comfort[k] = Share(got[1], want[1]);
            city.Luxury[k] = Share(got[2], want[2]);
        }

        // The garrison buys what is left of its wants; its court pays at the settling.
        long armyWanted = 0;
        long armyGot = 0;
        for (int c = 0; c < _c && city.Garrison > 0; c++)
        {
            if (ArmyWant[c] <= 0)
            {
                continue;
            }

            long perDay = (long)city.Garrison * ArmyWant[c];
            demand[c] += perDay;
            long take = Math.Min(perDay * dt, stock[c]);
            stock[c] -= take;
            used[c] += take;
            city.ArmyBought += take * PriceOf(city, c) / 1000;
            armyWanted += perDay * dt;
            armyGot += take;
        }

        city.Provisioned = armyWanted == 0 ? 1000 : (int)(armyGot * 1000 / armyWanted);

        // A shock still on keeps the town wanting more of its goods.
        if (city.Shock >= 0 && city.ShockUntil > day.Day)
        {
            ShockDef shock = _world.ShockList[city.Shock];
            int strength = city.ShockEcho ? 2 : 1;
            foreach (int c in ShockTargets(city.Shock))
            {
                demand[c] += demand[c] * shock.Demand / 100 / strength;
            }
        }

        // The year, the war, hard times and faith move what the town wants: firewood in winter, grain and arms with an
        // enemy near, medicine and prayers in a plague, incense where pilgrims come.
        int[] seasonal = SeasonWant(day.Season);
        int hard = city.Hard > 0 ? 1 : 0;
        int holy = Math.Clamp(city.Holy, 0, 2);
        for (int c = 0; c < _c; c++)
        {
            int war = WarWant[c] * Math.Clamp(city.Peril, 0, 2) / 2;
            int percent = seasonal[c] + war + HardWant[c] * hard + HolyWant[c] * holy;
            if (percent != 0)
            {
                demand[c] = Math.Max(0, demand[c] + demand[c] * Math.Max(-90, percent) / 100);
            }

            if (war > 0)
            {
                // Townsfolk lay in what they do not use in peace: a blade by the door, a cart horse kept back.
                demand[c] += (long)city.Population * war / 100;
            }
        }

        // The work under way wants its timber, stone and iron at the pace it goes.
        if (city.Projects.Count > 0)
        {
            CityProject work = city.Projects[0];
            (var materials, _, int scale) = WorkNeeds(city, work);
            foreach ((int c, int amount) in materials)
            {
                demand[c] += (long)amount * 1000 * scale / 2 / Math.Max(1, work.Days);
            }
        }

        // Spoiling, then prices: dear when the market holds less than it wants, cheap when it holds more.
        for (int c = 0; c < _c; c++)
        {
            if (Spoil[c] > 0 && stock[c] > 0)
            {
                long percent = Math.Max(0, 100 + stats.Get(CityStat.Spoil, -1, Kind[c]));
                long lost = stock[c] * Spoil[c] / 1000 * percent / 100 * dt;
                stock[c] = Math.Max(0, stock[c] - lost);
            }

            city.Desired[c] = Desired(demand[c], c, stats);
            int target = TargetPrice(stock[c], city.Desired[c]);
            int step = (target - city.Price[c]) * Math.Min(dt, 4) / 4;
            if (step == 0 && target != city.Price[c])
            {
                step = Math.Sign(target - city.Price[c]);
            }

            city.Price[c] = Math.Clamp(city.Price[c] + step, 25, 400);
            city.Made[c] = made[c] / dt;
            city.Used[c] = used[c] / dt;
            city.Moved[c] = city.Carried[c] / dt;
            city.Carried[c] = 0;
        }

        Grow(city, dt, day, stats);
        Content(city, dt, day, stats, workforce, wanted);
        Taxes(city, dt, day, stats, classOutput, eaten);
        Works(city, dt, day, stats);
        Guilds(city, dt, day);
        int population = city.Population;
        city.Peak = Math.Max(city.Peak, population);
        if (population >= _world.TierPopulation(city.Tier + 1))
        {
            while (population >= _world.TierPopulation(city.Tier + 1) && city.Tier < 1000)
            {
                city.Tier++;
            }

            city.News.Add(new CampaignEvent(day.Tick, CampaignEventKind.CityTierRose, city.Region, -1, -1, day.Owner, Value: city.Tier));
        }
        else if (city.Tier > 0 && population < _world.TierPopulation(city.Tier) * 9 / 10)
        {
            city.Tier--;
            city.News.Add(new CampaignEvent(day.Tick, CampaignEventKind.CityTierFell, city.Region, -1, -1, day.Owner, Value: city.Tier));
        }

        city.TradeCapacity = TradeCapacity(city, stats);
        city.OrderBonus = Math.Clamp((city.AverageApproval - 50) / 5 + stats.Get(CityStat.Order), -8, 8);
        if (city.Steward)
        {
            CityStewardship.Run(_world, this, city, stats, workforce, wanted);
        }
    }

    private void AddDemand(City city, long[] demand)
    {
        for (int k = 0; k < _k; k++)
        {
            foreach (CityNeed n in Needs[k])
            {
                long perDay = (long)city.People[k] * n.Amount;
                if (n.Commodity >= 0)
                {
                    demand[n.Commodity] += perDay;
                }
                else
                {
                    SpreadDemand(demand, n.Kind, perDay, null);
                }
            }
        }

        for (int i = 0; i < city.Workshops.Count; i++)
        {
            CityWorkshop w = city.Workshops[i];
            foreach ((int c, int a) in Inputs[w.Def])
            {
                demand[c] += (long)a * 1000 * w.Level;
            }
        }
    }

    /// <summary>A need for a kind is wanted of its commodities by their share of the stock (evenly when there is none).</summary>
    private void SpreadDemand(long[] demand, int kind, long perDay, long[]? stock)
    {
        int[] members = KindMembers[kind];
        long total = 0;
        if (stock is not null)
        {
            for (int i = 0; i < members.Length; i++)
            {
                total += stock[members[i]];
            }
        }

        for (int i = 0; i < members.Length; i++)
        {
            demand[members[i]] += total > 0 ? (long)((Int128)perDay * stock![members[i]] / total) : perDay / members.Length;
        }
    }

    private long Take(long[] stock, CityNeed n, long need, long[] used, long[] eaten)
    {
        if (need <= 0)
        {
            return 0;
        }

        if (n.Commodity >= 0)
        {
            long got = Math.Min(need, stock[n.Commodity]);
            stock[n.Commodity] -= got;
            used[n.Commodity] += got;
            eaten[n.Commodity] += got;
            return got;
        }

        int[] members = KindMembers[n.Kind];
        long total = 0;
        for (int i = 0; i < members.Length; i++)
        {
            total += stock[members[i]];
        }

        if (total <= 0)
        {
            return 0;
        }

        long take = Math.Min(need, total);
        long left = take;
        for (int i = 0; i < members.Length; i++)
        {
            int c = members[i];
            long part = Math.Min(stock[c], (long)((Int128)stock[c] * take / total));
            stock[c] -= part;
            used[c] += part;
            eaten[c] += part;
            left -= part;
        }

        for (int i = 0; i < members.Length && left > 0; i++)
        {
            int c = members[i];
            long part = Math.Min(stock[c], left);
            stock[c] -= part;
            used[c] += part;
            eaten[c] += part;
            left -= part;
        }

        return take - left;
    }

    private static int Share(long got, long want) => want <= 0 ? 1000 : (int)Math.Min(1000, got * 1000 / want);

    private long Desired(long demandPerDay, int c, CityStats stats) =>
        demandPerDay * CampaignWorld.CoverDays * Math.Max(20, 100 + stats.Get(CityStat.Storage, -1, Kind[c])) / 100;

    /// <summary>Percent of the base price the market settles at: 100 when it holds what it wants, twice that at half, 25 to 400.</summary>
    public static int TargetPrice(long stock, long desired)
    {
        if (desired <= 0)
        {
            return stock > 0 ? 25 : 100;
        }

        long floor = Math.Max(1, desired / 8);
        return (int)Math.Clamp(100L * desired / Math.Max(stock, floor), 25, 400);
    }

    public int PriceOf(City city, int c) => Math.Max(1, BasePrice[c] * city.Price[c] / 100);

    private static int TradeCapacity(City city, CityStats stats) => Math.Max(0, stats.Get(CityStat.Trade) + 10);

    private static long Round(City city, long numerator, long denominator)
    {
        if (numerator <= 0 || denominator <= 0)
        {
            return 0;
        }

        long q = numerator / denominator;
        long r = numerator % denominator;
        if (r > 0 && denominator <= int.MaxValue && city.Random.NextInt((int)denominator) < r)
        {
            q++;
        }

        return q;
    }

    private void Grow(City city, int dt, CampaignWorld.CityDay day, CityStats stats)
    {
        int[] people = city.People;
        bool hungry = false;
        for (int k = 0; k < _k; k++)
        {
            int room = city.Housing[k] - people[k];
            if (city.Basic[k] >= 900 && room > 0)
            {
                int rate = Math.Max(0, 20 + stats.Get(CityStat.Growth, k));
                long births = Round(city, (long)people[k] * rate * dt + 10L * dt * day.DaysPerYear, 1000L * day.DaysPerYear);
                people[k] += (int)Math.Min(births, room);
            }
            else if (city.Basic[k] < 600 && people[k] > 0)
            {
                long deaths = Round(city, (long)people[k] * (600 - city.Basic[k]) * dt, 1000L * 150);
                people[k] -= (int)Math.Min(deaths, people[k]);
                hungry |= city.Basic[k] < 500;
            }

            if (room < 0)
            {
                int leave = (int)Math.Min(people[k], (-(long)room * dt / 20) + 1);
                people[k] -= leave;
            }
        }

        if (hungry)
        {
            int worst = 1000;
            for (int k = 0; k < _k; k++)
            {
                worst = Math.Min(worst, city.Basic[k]);
            }

            city.News.Add(new CampaignEvent(day.Tick, CampaignEventKind.CityFamine, city.Region, -1, -1, day.Owner, Value: worst));
        }

        for (int k = 0; k < _k; k++)
        {
            int up = RisesTo[k];
            if (up < 0 || city.Comfort[k] < 500 || city.Approval[k] < 55 || people[k] < 10)
            {
                continue;
            }

            int room = city.Housing[up] - people[up];
            if (room <= 0)
            {
                continue;
            }

            long percent = Math.Max(0, 100 + stats.Get(CityStat.Promotion, k));
            long rise = Round(city, (long)people[k] * percent * dt, 100L * 1000);
            int moved = (int)Math.Min(Math.Min(rise, room), people[k] / 10);
            people[k] -= moved;
            people[up] += moved;
        }
    }

    private void Content(City city, int dt, CampaignWorld.CityDay day, CityStats stats, long[] workforce, long[] wanted)
    {
        int[] bonus = new int[_k];
        int everyone = (day.Order - 50) / 5 + (city.Coffer < 0 ? -5 : 0);
        for (int p = 0; p < city.Policies.Length; p++)
        {
            if (!city.Policies[p])
            {
                continue;
            }

            foreach ((int cls, int value) in PolicyApproval[p])
            {
                if (cls < 0)
                {
                    everyone += value;
                }
                else
                {
                    bonus[cls] += value;
                }
            }
        }

        IReadOnlyList<TaxDef> taxes = _world.TaxList;
        for (int t = 0; t < taxes.Count; t++)
        {
            int value = taxes[t].Levels[Math.Clamp(city.TaxLevels[t], 0, taxes[t].Levels.Count - 1)].Approval;
            if (TaxApprovalClass[t] < 0)
            {
                everyone += value;
            }
            else
            {
                bonus[TaxApprovalClass[t]] += value;
            }
        }

        int chartered = 0;
        for (int g = 0; g < city.Guilds.Count; g++)
        {
            CityGuild guild = city.Guilds[g];
            int cls = GuildClass[guild.Def];
            int wants = GuildWants[guild.Def];
            if (wants >= 0 && city.Policies[wants])
            {
                bonus[cls] += 4;
            }
            else if (guild.Influence > 50)
            {
                bonus[cls] -= Math.Min(5, (guild.Influence - 50) / 10);
            }

            if (guild.Chartered)
            {
                bonus[cls] += 3;
                chartered++;
            }
        }

        everyone -= chartered;
        int staple = 0;
        int staples = 0;
        foreach (int c in KindMembers[(int)CommodityKind.Staple])
        {
            if (city.Desired[c] > 0)
            {
                staple += city.Price[c];
                staples++;
            }
        }

        if (staples > 0)
        {
            everyone -= Math.Max(0, staple / staples - 140) / 8;
        }

        for (int k = 0; k < _k; k++)
        {
            int target = 20 + city.Basic[k] * 30 / 1000 + city.Comfort[k] * 20 / 1000 + city.Luxury[k] * 15 / 1000;
            target += stats.Get(CityStat.Approval, k) + bonus[k] + everyone;
            if (!Idle[k] && workforce[k] > 0)
            {
                long idle = Math.Max(0, workforce[k] - wanted[k]) * 1000 / workforce[k];
                target -= (int)(idle / 40);
            }

            target = Math.Clamp(target, 0, 100);
            int step = (target - city.Approval[k]) * Math.Min(dt, 5) / 5;
            if (step == 0 && target != city.Approval[k])
            {
                step = Math.Sign(target - city.Approval[k]);
            }

            city.Approval[k] = Math.Clamp(city.Approval[k] + step, 0, 100);
        }
    }

    private void Taxes(City city, int dt, CampaignWorld.CityDay day, CityStats stats, long[] classOutput, long[] eaten)
    {
        IReadOnlyList<TaxDef> taxes = _world.TaxList;
        long total = 0;
        for (int t = 0; t < taxes.Count; t++)
        {
            TaxDef tax = taxes[t];
            long rate = tax.Levels[Math.Clamp(city.TaxLevels[t], 0, tax.Levels.Count - 1)].Rate;
            total += tax.Base switch
            {
                TaxBase.Output => classOutput[TaxClass[t]] * rate / 1000,
                TaxBase.Head => (TaxClass[t] < 0 ? city.Population : city.People[TaxClass[t]]) * rate * dt / 1000,
                TaxBase.Trade => city.TradeValue * rate / 1000,
                TaxBase.Sales => eaten[TaxCommodity[t]] * PriceOf(city, TaxCommodity[t]) / 1000 * rate / 1000,
                _ => 0,
            };
        }

        city.TradeValue = 0;
        total = total * Math.Max(0, 100 + stats.Get(CityStat.Tax)) / 100;
        int clerks = 0;
        for (int o = 0; o < city.Offices.Length; o++)
        {
            if (city.Offices[o].IsClerk)
            {
                clerks += (50 - city.Offices[o].Honesty) / 10;
            }
        }

        int corruption = Math.Clamp(10 + stats.Get(CityStat.Corruption) - day.Governance / 10 + clerks, 0, 60);
        long skimmed = total * corruption / 100;
        total -= skimmed;
        if (day.Owner >= 0)
        {
            long owed = total * Math.Clamp(city.Remit, 0, 100) / 100;
            city.Owing += owed;
            city.Coffer += total - owed;
        }
        else
        {
            city.Coffer += total;
        }

        long upkeep = 0;
        long percent = Math.Max(0, 100 + stats.Get(CityStat.Upkeep));
        for (int i = 0; i < city.Workshops.Count; i++)
        {
            upkeep += (long)_world.WorkshopList[city.Workshops[i].Def].Upkeep * city.Workshops[i].Level * percent / 100 * dt;
        }

        for (int p = 0; p < city.Policies.Length; p++)
        {
            if (city.Policies[p])
            {
                upkeep += (long)_world.PolicyList[p].Upkeep * dt;
            }
        }

        for (int o = 0; o < city.Offices.Length; o++)
        {
            CityOfficial seat = city.Offices[o];
            if (seat.IsEmpty)
            {
                continue;
            }

            int salary = _world.OfficeList[o].Salary * dt;
            upkeep += salary;
            if (seat.Person >= 0)
            {
                seat.Owed += salary;
            }
        }

        city.Coffer -= upkeep;
        city.LastTaxes = total / dt;
        city.LastSkimmed = skimmed / dt;
        city.LastUpkeep = upkeep / dt;
    }

    private void Works(City city, int dt, CampaignWorld.CityDay day, CityStats stats)
    {
        if (city.Projects.Count == 0)
        {
            return;
        }

        CityProject work = city.Projects[0];
        int days = Math.Max(1, dt * Math.Max(20, 100 + stats.Get(CityStat.Build)) / 100);

        // Hands: the work goes at full pace with its labour hired, slower with fewer (a quarter of the class hires out).
        ((int Commodity, int Amount)[] materials, int labour, int scale) = WorkNeeds(city, work);
        long hands = BuildClass >= 0 ? city.People[BuildClass] / 4 : 0;
        long need = (long)labour * scale / 2;
        int pace = need <= 0 ? 1000 : (int)Math.Min(1000, hands * 1000 / need);
        work.Lacking = pace < 1000 ? -2 : -1;

        // Materials: what this stretch of work uses up; short of any, it goes at what the market holds.
        long milli = (long)days * 1000;
        long[] stock = city.Stock;
        foreach ((int c, int amount) in materials)
        {
            long want = (long)amount * 1000 * scale / 2 * milli / 1000 / Math.Max(1, work.Days);
            if (want > 0 && stock[c] < want)
            {
                int had = (int)(stock[c] * 1000 / want);
                if (had < pace)
                {
                    pace = had;
                    work.Lacking = c;
                }
            }
        }

        pace = Math.Max(MinimumPace, pace);
        foreach ((int c, int amount) in materials)
        {
            long want = (long)amount * 1000 * scale / 2 * milli / 1000 / Math.Max(1, work.Days) * pace / 1000;
            long take = Math.Min(want, stock[c]);
            stock[c] -= take;
            city.Used[c] += take / Math.Max(1, dt);
        }

        work.Done += milli * pace / 1000;
        int whole = (int)(work.Done / 1000);
        work.Done -= whole * 1000L;
        work.DaysLeft -= whole;
        if (work.DaysLeft > 0)
        {
            return;
        }

        city.Projects.RemoveAt(0);
        int value = work.Def;
        switch (work.Kind)
        {
            case CityWorkKind.District:
                city.Districts.Add(new CityDistrict(work.Def));
                break;
            case CityWorkKind.Workshop:
                city.Workshops.Add(new CityWorkshop(work.Def, work.Target) { Level = 1, Running = 0 });
                break;
            default:
                CityWorkshop raised = city.Workshops[work.Target];
                raised.Level++;
                value = raised.Def;
                break;
        }

        city.News.Add(new CampaignEvent(day.Tick, CampaignEventKind.CityWorkDone, city.Region, -1, -1, day.Owner, Value: value, Amount: (int)work.Kind));
    }

    /// <summary>One town in this many is struck by a market shock on a given day.</summary>
    public const int ShockOdds = 150;

    private int[][]? _shockTargets;

    /// <summary>The commodities a shock strikes: its one commodity, or every commodity of its kind.</summary>
    public int[] ShockTargets(int shock)
    {
        if (_shockTargets is null)
        {
            IReadOnlyList<ShockDef> shocks = _world.ShockList;
            var targets = new int[shocks.Count][];
            for (int i = 0; i < shocks.Count; i++)
            {
                targets[i] = shocks[i].Commodity is { } id ? new[] { _world.CommodityIndexOf(id) } : shocks[i].Kind is { } kind ? KindMembers[(int)kind] : Array.Empty<int>();
            }

            Interlocked.CompareExchange(ref _shockTargets, targets, null);
        }

        return _shockTargets[shock];
    }

    /// <summary>Now and then a market shock strikes: stock lost or found at once, and a want that lasts its days.</summary>
    private void Strike(City city, int dt, CampaignWorld.CityDay day)
    {
        if (city.Shock >= 0 && city.ShockUntil <= day.Day)
        {
            city.Shock = -1;
            city.ShockEcho = false;
        }

        IReadOnlyList<ShockDef> shocks = _world.ShockList;
        if (shocks.Count == 0 || city.Shock >= 0 || city.Random.NextInt(ShockOdds) >= dt)
        {
            return;
        }

        bool port = _world.RegionData(city.Region).Port;
        int total = 0;
        for (int i = 0; i < shocks.Count; i++)
        {
            total += !shocks[i].Port || port ? shocks[i].Weight : 0;
        }

        int roll = city.Random.NextInt(Math.Max(1, total));
        int pick = -1;
        for (int i = 0; i < shocks.Count && pick < 0; i++)
        {
            int w = !shocks[i].Port || port ? shocks[i].Weight : 0;
            if (roll < w)
            {
                pick = i;
            }

            roll -= w;
        }

        if (pick < 0)
        {
            return;
        }

        ShockDef shock = shocks[pick];
        foreach (int c in ShockTargets(pick))
        {
            city.Stock[c] = Math.Max(0, city.Stock[c] + city.Stock[c] * shock.Stock / 100);
        }

        city.Shock = pick;
        city.ShockEcho = false;
        city.ShockUntil = day.Day + shock.Days;
        city.News.Add(new CampaignEvent(day.Tick, CampaignEventKind.CityShock, city.Region, -1, -1, day.Owner, Value: pick));
    }

    /// <summary>The slowest a work goes for want of hands or materials, per mille: a crew still does what it can.</summary>
    public const int MinimumPace = 250;

    /// <summary>What a queued work uses up in all, the hands it wants, and its size in halves (a workshop level L is (L+1)/2 of the first).</summary>
    public ((int Commodity, int Amount)[] Materials, int Labour, int Scale) WorkNeeds(City city, CityProject work)
    {
        switch (work.Kind)
        {
            case CityWorkKind.District:
                return (DistrictMaterials[work.Def], DistrictLabour[work.Def], 2);
            case CityWorkKind.Workshop:
                return (WorkshopMaterials[work.Def], WorkshopLabour[work.Def], 2);
            default:
                int level = work.Target >= 0 && work.Target < city.Workshops.Count ? city.Workshops[work.Target].Level + 1 : 1;
                return (WorkshopMaterials[work.Def], WorkshopLabour[work.Def], level + 1);
        }
    }

    private void Guilds(City city, int dt, CampaignWorld.CityDay day)
    {
        for (int g = 0; g < GuildClass.Length; g++)
        {
            int levels = 0;
            foreach (int w in GuildWorkshops[g])
            {
                levels += city.LevelsOf(w);
            }

            GuildDef def = _world.GuildList[g];
            int people = city.People[GuildClass[g]];
            CityGuild? guild = city.GuildOf(g);
            if (guild is null)
            {
                if (day.Day >= city.GuildBanUntil[g] && people >= def.People && levels >= def.Levels)
                {
                    city.Guilds.Add(new CityGuild(g, day.Day));
                    city.News.Add(new CampaignEvent(day.Tick, CampaignEventKind.CityGuildFormed, city.Region, -1, -1, day.Owner, Value: g));
                }

                continue;
            }

            guild.Influence = Math.Min(100, guild.Influence + dt);
            if (people < def.People / 2 || levels == 0)
            {
                city.Guilds.Remove(guild);
                city.News.Add(new CampaignEvent(day.Tick, CampaignEventKind.CityGuildDissolved, city.Region, -1, -1, day.Owner, Value: g));
            }
        }
    }
}
