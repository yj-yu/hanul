using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>The town's first work and its currently available material, in the same thousandths used by city stock and work.</summary>
public readonly record struct CityWorkMaterialNeed(CityWorkKind Kind, int Definition, int WorkshopLevel,
    long DaysRemaining, long RequiredPerDay, long OnHand)
{
    public long Shortage => Math.Max(0L, RequiredPerDay - OnHand);
}

/// <summary>A full day's material needs and the stock available for the work, in thousandths.</summary>
public readonly record struct CityWorkStockNeed(int Commodity, long RequiredPerDay, long OnHand, long EarlierWork)
{
    public long Shortage => ShortageAfter(0);

    public long ShortageAfter(long incoming) => Math.Max(0L, RequiredPerDay - Math.Max(0L, OnHand - EarlierWork + incoming));
}

/// <summary>
/// The governor's orders for a town: works, offices, policies, taxes, the court's share, funding and guilds. A hero may
/// give them for the town they govern or any town of the court they rule; a court for its own towns unless a hero
/// governs there.
/// </summary>
public sealed partial class CampaignWorld
{
    public const int MaxCityProjects = 8;

    private readonly List<SimCommand> _appliedCityOrders = [];
    private int _cityOrderTick = -1;

    /// <summary>Whether a ledger command was accepted on the last completed tick.</summary>
    public bool CityOrderApplied(SimCommand command) =>
        command.Tick == Tick - 1 && command.Tick == _cityOrderTick && _appliedCityOrders.Contains(command);

    private void RecordCityOrder(SimCommand command, bool applied)
    {
        if (!applied)
        {
            return;
        }

        if (_cityOrderTick != Tick)
        {
            _cityOrderTick = Tick;
            _appliedCityOrders.Clear();
        }
        _appliedCityOrders.Add(command);
    }

    /// <summary>The first queued work's usual material need for one day at full pace, when it uses this commodity.</summary>
    public CityWorkMaterialNeed? CurrentCityWorkNeed(int region, int commodity)
    {
        if (_cityRules is not { } rules || CityAt(region) is not { Projects.Count: > 0 } city
            || commodity < 0 || commodity >= _commodityDefs.Length)
        {
            return null;
        }

        CityProject work = city.Projects[0];
        (var materials, _, int scale) = rules.WorkNeeds(city, work);
        long perDay = DailyWorkMaterial(materials, commodity, scale, work.Days);
        if (perDay <= 0)
        {
            return null;
        }

        int level = work.Kind == CityWorkKind.Level ? scale - 1 : work.Kind == CityWorkKind.Workshop ? 1 : 0;
        long remaining = Math.Max(0L, (long)work.DaysLeft * 1000 - work.Done);
        return new CityWorkMaterialNeed(work.Kind, work.Def, level, remaining, perDay, city.Stock[commodity]);
    }

    /// <summary>Plans from today's stock, estimating the remaining use of works ahead in the queue.</summary>
    public IReadOnlyList<CityWorkStockNeed> CityWorkStockNeeds(City city, CityProject project)
    {
        int index = city.Projects.IndexOf(project);
        if (_cityRules is not { } rules || index < 0)
            return [];

        var (materials, _, scale) = rules.WorkNeeds(city, project);
        scale += EarlierWorkshopUpgrades(city, index, project);
        var needs = new List<CityWorkStockNeed>();
        foreach (int commodity in materials.Select(material => material.Commodity).Distinct())
        {
            if ((uint)commodity >= (uint)city.Stock.Length)
                continue;

            long perDay = DailyWorkMaterial(materials, commodity, scale, project.Days);
            if (perDay <= 0)
                continue;

            long earlier = 0;
            for (int i = 0; i < index; i++)
            {
                CityProject ahead = city.Projects[i];
                var (aheadMaterials, _, aheadScale) = rules.WorkNeeds(city, ahead);
                aheadScale += EarlierWorkshopUpgrades(city, i, ahead);
                long days = Math.Max(0L, (long)ahead.DaysLeft * 1000 - ahead.Done);
                earlier += DailyWorkMaterial(aheadMaterials, commodity, aheadScale, ahead.Days) * days / 1000;
            }
            needs.Add(new CityWorkStockNeed(commodity, perDay, city.Stock[commodity], earlier));
        }
        return needs;
    }

    private static long DailyWorkMaterial((int Commodity, int Amount)[] materials, int commodity, int scale, int days)
    {
        long perDay = 0;
        foreach ((int material, int amount) in materials)
        {
            if (material == commodity && amount > 0)
                perDay += (long)amount * 1000 * scale / 2 / Math.Max(1, days);
        }
        return perDay;
    }

    private static int EarlierWorkshopUpgrades(City city, int index, CityProject project)
    {
        if (project.Kind != CityWorkKind.Level)
            return 0;

        int levels = 0;
        for (int i = 0; i < index; i++)
        {
            CityProject ahead = city.Projects[i];
            if (ahead.Kind == CityWorkKind.Level && ahead.Target == project.Target)
                levels++;
        }
        return levels;
    }

    /// <summary>Whether the player may run the region's town.</summary>
    public bool MayGovern(int playerId, int region)
    {
        if (CityAt(region) is null)
        {
            return false;
        }

        int owner = _regions[region].Owner;
        int hero = HeroOf(playerId);
        if (hero >= 0)
        {
            Character? person = CharacterById(hero);
            return person is { IsAlive: true } && (person.Governs == region || (owner >= 0 && _factions[owner].Ruler == hero));
        }

        if (!ValidFaction(playerId) || owner != playerId)
        {
            return false;
        }

        Character? governor = GovernorOf(region);
        return governor is null || !IsHero(governor.Id);
    }

    /// <summary>Silver a work costs: a district its price; a workshop level L its price times (L+1)/2; less the town's build bonus (at most 60%).</summary>
    public int WorkCost(City city, CityWorkKind kind, int def, int level)
    {
        ArgumentNullException.ThrowIfNull(city);
        long cost = kind == CityWorkKind.District ? _districtDefs[def].Cost : (long)_workshopDefs[def].Cost * (level + 1) / 2;
        int cut = Math.Clamp(_cityRules!.Stats(city).Get(CityStat.Build), 0, 60);
        return (int)Math.Min(int.MaxValue / 4, cost * (100 - cut) / 100);
    }

    /// <summary>Days a work takes before the town's build bonus speeds it: a workshop level L takes (L+3)/4 of the first.</summary>
    public int WorkDays(CityWorkKind kind, int def, int level) =>
        kind == CityWorkKind.District ? _districtDefs[def].Days : Math.Max(1, _workshopDefs[def].Days * (level + 3) / 4);

    /// <summary>Districts a town holds and has queued.</summary>
    public int DistrictCount(City city)
    {
        ArgumentNullException.ThrowIfNull(city);
        int n = city.Districts.Count;
        for (int i = 0; i < city.Projects.Count; i++)
        {
            n += city.Projects[i].Kind == CityWorkKind.District ? 1 : 0;
        }

        return n;
    }

    /// <summary>The level the next work on a workshop would raise it to, counting levels already queued.</summary>
    public int NextLevel(City city, int workshop)
    {
        ArgumentNullException.ThrowIfNull(city);
        int level = city.Workshops[workshop].Level + 1;
        for (int i = 0; i < city.Projects.Count; i++)
        {
            level += city.Projects[i].Kind == CityWorkKind.Level && city.Projects[i].Target == workshop ? 1 : 0;
        }

        return level;
    }

    /// <summary>Why the work cannot be queued in the town now (authority aside); null when it can.</summary>
    public string? WorkObstacle(City city, CityWorkKind kind, int def, int target)
    {
        ArgumentNullException.ThrowIfNull(city);
        if (city.Projects.Count >= MaxCityProjects)
        {
            return CityObstacle.Queue;
        }

        int cost;
        switch (kind)
        {
            case CityWorkKind.District:
                if (def < 0 || def >= _districtDefs.Length || !DistrictFits(city.Region, def))
                {
                    return CityObstacle.Place;
                }

                if (_districtDefs[def].Tier > city.Tier)
                {
                    return CityObstacle.Tier;
                }

                if (DistrictCount(city) >= TierDistricts(city.Tier))
                {
                    return CityObstacle.Slots;
                }

                cost = WorkCost(city, kind, def, 1);
                break;
            case CityWorkKind.Workshop:
                if (def < 0 || def >= _workshopDefs.Length || target < 0 || target >= city.Districts.Count || city.Districts[target].Def != _cityRules!.WorkshopDistrict[def])
                {
                    return CityObstacle.Place;
                }

                if (!WorkshopFits(city, def))
                {
                    return CityObstacle.Requires;
                }

                if (_workshopDefs[def].Tier > city.Tier)
                {
                    return CityObstacle.Tier;
                }

                if (WorkshopsIn(city, target) >= _districtDefs[city.Districts[target].Def].Slots)
                {
                    return CityObstacle.Slots;
                }

                cost = WorkCost(city, kind, def, 1);
                break;
            default:
                if (target < 0 || target >= city.Workshops.Count)
                {
                    return CityObstacle.Place;
                }

                WorkshopDef w = _workshopDefs[city.Workshops[target].Def];
                int next = NextLevel(city, target);
                if (w.MaxLevel > 0 && next > w.MaxLevel)
                {
                    return CityObstacle.MaxLevel;
                }

                cost = WorkCost(city, kind, city.Workshops[target].Def, next);
                break;
        }

        return city.Coffer < cost * 100L ? CityObstacle.Silver : null;
    }

    /// <summary>Pays for and queues a work that has no obstacle.</summary>
    internal void QueueWork(City city, CityWorkKind kind, int def, int target)
    {
        int level = kind == CityWorkKind.Level ? NextLevel(city, target) : 1;
        int workDef = kind == CityWorkKind.Level ? city.Workshops[target].Def : def;
        int cost = WorkCost(city, kind, workDef, level);
        city.Coffer -= cost * 100L;
        int days = WorkDays(kind, workDef, level);
        city.Projects.Add(new CityProject { Kind = kind, Def = workDef, Target = target, DaysLeft = days, Days = days, Paid = cost });
    }

    private bool CityBuild(CityBuildCommand command)
    {
        if (!MayGovern(command.PlayerId, command.Region) || CityAt(command.Region) is not City city)
        {
            return false;
        }

        int def = command.Kind switch
        {
            CityWorkKind.District => command.Def is { } d ? DistrictIndexOf(d) : -1,
            CityWorkKind.Workshop => command.Def is { } w ? WorkshopIndexOf(w) : -1,
            _ => -1,
        };
        if (WorkObstacle(city, command.Kind, def, command.Target) is not null)
        {
            return false;
        }

        QueueWork(city, command.Kind, def, command.Target);
        return true;
    }

    private bool CityCancel(CityCancelCommand command)
    {
        if (!MayGovern(command.PlayerId, command.Region) || CityAt(command.Region) is not City city || command.Index < 0 || command.Index >= city.Projects.Count)
        {
            return false;
        }

        // Only works on standing districts and workshops can be queued, so nothing later depends on this one.
        CityProject work = city.Projects[command.Index];
        city.Coffer += work.CancellationRefund;
        city.Projects.RemoveAt(command.Index);
        return true;
    }

    /// <summary>Why a person cannot take a town office now; null when they can.</summary>
    public string? AppointObstacle(City city, int office, int person)
    {
        ArgumentNullException.ThrowIfNull(city);
        if (office < 0 || office >= _officeDefs.Length)
        {
            return CityObstacle.Place;
        }

        if (_officeDefs[office].Tier > city.Tier)
        {
            return CityObstacle.Tier;
        }

        if (person < 0)
        {
            return null;
        }

        int owner = _regions[city.Region].Owner;
        Character? who = CharacterById(person);
        if (who is null || !who.IsAlive || owner < 0 || who.Faction != owner || who.Post is CharacterPost.Child or CharacterPost.Prisoner || OfficeHeldBy(person) is not null)
        {
            return CityObstacle.Person;
        }

        return null;
    }

    /// <summary>The town and office a person holds, or null.</summary>
    public (int Region, int Office)? OfficeHeldBy(int person)
    {
        if (person < 0)
        {
            return null;
        }

        for (int r = 0; r < _cities.Length; r++)
        {
            if (_cities[r] is not City city)
            {
                continue;
            }

            for (int o = 0; o < city.Offices.Length; o++)
            {
                if (city.Offices[o].Person == person)
                {
                    return (r, o);
                }
            }
        }

        return null;
    }

    private bool CityAppoint(CityAppointCommand command)
    {
        if (!MayGovern(command.PlayerId, command.Region) || CityAt(command.Region) is not City city)
        {
            return false;
        }

        int office = OfficeIndexOf(command.Office);
        if (AppointObstacle(city, office, command.Person) is not null)
        {
            return false;
        }

        if (command.Person >= 0)
        {
            city.Offices[office].Clear();
            city.Offices[office].Person = command.Person;
        }
        else if (command.HireClerk)
        {
            HireClerk(city, office);
        }
        else
        {
            city.Offices[office].Clear();
        }
        return true;
    }

    /// <summary>Why a policy cannot be put in force in the town; null when it can.</summary>
    public string? PolicyObstacle(City city, int policy)
    {
        ArgumentNullException.ThrowIfNull(city);
        if (policy < 0 || policy >= _policyDefs.Length)
        {
            return CityObstacle.Place;
        }

        PolicyDef def = _policyDefs[policy];
        if (def.Port && !_regionData[city.Region].Port)
        {
            return CityObstacle.Requires;
        }

        return def.Tier > city.Tier ? CityObstacle.Tier : null;
    }

    private bool CityPolicy(CityPolicyCommand command)
    {
        if (!MayGovern(command.PlayerId, command.Region) || CityAt(command.Region) is not City city)
        {
            return false;
        }

        int policy = PolicyIndexOf(command.Policy);
        if (policy < 0)
        {
            return false;
        }

        if (!command.On)
        {
            city.Policies[policy] = false;
            if (city.EmergencyFoodPolicy == policy)
            {
                city.EmergencyFoodPolicy = -1;
            }

            return true;
        }

        if (PolicyObstacle(city, policy) is not null)
        {
            return false;
        }

        Enact(city, policy);
        return true;
    }

    /// <summary>Puts a policy in force, lifting the others of its group.</summary>
    internal void Enact(City city, int policy)
    {
        for (int p = 0; p < _policyDefs.Length; p++)
        {
            if (_policyDefs[p].Group == _policyDefs[policy].Group)
            {
                city.Policies[p] = false;
                if (city.EmergencyFoodPolicy == p)
                {
                    city.EmergencyFoodPolicy = -1;
                }
            }
        }

        city.Policies[policy] = true;
    }

    private bool CityTax(CityTaxCommand command)
    {
        int tax = TaxIndexOf(command.Tax);
        if (!MayGovern(command.PlayerId, command.Region) || CityAt(command.Region) is not City city || tax < 0 || command.Level < 0 || command.Level >= _taxDefs[tax].Levels.Count)
        {
            return false;
        }

        city.TaxLevels[tax] = command.Level;
        _cityDirty = true;
        return true;
    }

    private bool CityRun(CityRunCommand command)
    {
        if (!MayGovern(command.PlayerId, command.Region) || CityAt(command.Region) is not City city)
        {
            return false;
        }

        if (command.Remit is int remit)
        {
            city.Remit = Math.Clamp(remit, 0, 100);
        }

        if (command.Steward is bool steward)
        {
            city.Steward = steward;
        }
        return true;
    }

    private bool CityFund(CityFundCommand command)
    {
        if (command.Silver <= 0 || !MayGovern(command.PlayerId, command.Region) || CityAt(command.Region) is not City city)
        {
            return false;
        }

        int hero = HeroOf(command.PlayerId);
        if (hero >= 0)
        {
            Character person = CharacterById(hero)!;
            int paid = Math.Min(person.Silver, command.Silver);
            person.Silver -= paid;
            city.Coffer += paid * 100L;
            return paid > 0;
        }

        int owner = command.PlayerId;
        int given = Math.Min(Math.Max(0, _factions[owner].Silver), command.Silver);
        _factions[owner].Silver -= given;
        city.Coffer += given * 100L;
        return given > 0;
    }

    private bool CityGuildOrder(CityGuildCommand command)
    {
        int def = GuildIndexOf(command.Guild);
        if (!MayGovern(command.PlayerId, command.Region) || CityAt(command.Region) is not City city || def < 0 || city.GuildOf(def) is not CityGuild guild)
        {
            return false;
        }
        int cls = _cityRules!.GuildClass[def];
        switch (command.Action)
        {
            case GuildAction.Charter:
                guild.Chartered = true;
                break;
            case GuildAction.Revoke:
                if (guild.Chartered)
                {
                    guild.Chartered = false;
                    city.Approval[cls] = Math.Max(0, city.Approval[cls] - 5);
                }

                break;
            default:
                city.Guilds.Remove(guild);
                city.GuildBanUntil[def] = Day + DaysPerYear;
                city.Approval[cls] = Math.Max(0, city.Approval[cls] - 20);
                break;
        }
        return true;
    }

    /// <summary>The town's modifiers as they stand, for the screens: everyone's, plus the class and kind when given.</summary>
    public int CityStatOf(City city, CityStat stat, int cls = -1, CommodityKind? kind = null)
    {
        ArgumentNullException.ThrowIfNull(city);
        return _cityRules is null ? 0 : _cityRules.Stats(city).Get(stat, cls, kind is { } k ? (int)k : -1);
    }

    /// <summary>The ability whoever sits in a town office brings to it.</summary>
    public int OfficialAbility(City city, int office)
    {
        ArgumentNullException.ThrowIfNull(city);
        return _cityRules?.AbilityOf(city.Offices[office], office) ?? 0;
    }
}
