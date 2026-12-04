using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Realm management (내정): every held region has a development level, an order that drifts toward a target, buildings
/// and one work in progress; every court sets a tax, studies doctrines with learning points, keeps edicts in force,
/// answers the affairs that come before it, and may win the campaign by conquest, prosperity or its great work.
/// </summary>
public sealed partial class CampaignWorld
{
    public const int MaxDevelopment = 10;
    public const int MaxOrder = 100;

    /// <summary>Order under which rebels may rise.</summary>
    public const int RebelOrder = 20;

    /// <summary>Order at or under which a region may go over to the court of its own culture.</summary>
    public const int DefectOrder = 5;

    /// <summary>Days a region keeps its focus before the court may turn it again.</summary>
    public const int FocusTurnDays = 30;

    /// <summary>The least silver a day of hurried work costs.</summary>
    public const int HurryDayMinimum = 10;

    /// <summary>Affairs a court can have waiting at once.</summary>
    public const int MaxPendingAffairs = 2;

    /// <summary>Days a court has to answer an affair before the first answer is taken for it.</summary>
    public const int AffairDays = 12;

    /// <summary>Learning a court may bank while it studies nothing.</summary>
    public const int MaxBankedLearning = 240;

    /// <summary>Regions a court can hold before each further one weighs on order everywhere (sprawl).</summary>
    public const int SprawlFreeRegions = 7;

    /// <summary>Days the memory of a conquest weighs on a region's order.</summary>
    public const int ConquestMemoryDays = 96;

    /// <summary>Soldiers of the court's own blocks that one silver a day pays for.</summary>
    public const int MenPerSilver = 10;

    private BuildingDef[] _buildingDefs = Array.Empty<BuildingDef>();
    private DoctrineDef[] _doctrineDefs = Array.Empty<DoctrineDef>();
    private EdictDef[] _edictDefs = Array.Empty<EdictDef>();
    private AffairDef[] _affairDefs = Array.Empty<AffairDef>();
    private FocusDef[] _focusDefs = Array.Empty<FocusDef>();
    private readonly Dictionary<ContentId, int> _focusIndex = new();
    private readonly Dictionary<ContentId, int> _buildingIndex = new();
    private readonly Dictionary<ContentId, int> _doctrineIndex = new();
    private readonly Dictionary<ContentId, int> _edictIndex = new();
    private RegionRealm[] _regionRealm = Array.Empty<RegionRealm>();
    private FactionRealm[] _factionRealm = Array.Empty<FactionRealm>();
    private readonly List<PendingAffair> _pendingAffairs = new();
    private int _nextAffairId;
    private VictoryRules _victoryRules = VictoryRules.Default;
    private int _victor = -1;
    private VictoryKind _victoryKind;

    /// <summary>True while a region changes hands by defection rather than by force (not state: it never outlives a call).</summary>
    private bool _defecting;
    private int _victoryDay = -1;

    public IReadOnlyList<BuildingDef> BuildingList => _buildingDefs;

    public IReadOnlyList<DoctrineDef> DoctrineList => _doctrineDefs;

    public IReadOnlyList<EdictDef> EdictList => _edictDefs;

    /// <summary>The region focuses, in content order; <see cref="RegionRealm.Focus"/> indexes this list.</summary>
    public IReadOnlyList<FocusDef> FocusList => _focusDefs;

    public int FocusIndexOf(ContentId id) => _focusIndex.TryGetValue(id, out int i) ? i : -1;

    public IReadOnlyList<AffairDef> AffairList => _affairDefs;

    public IReadOnlyList<PendingAffair> PendingAffairs => _pendingAffairs;

    public VictoryRules Victory => _victoryRules;

    /// <summary>The court that won the campaign, or -1 while it goes on.</summary>
    public int Victor => _victor;

    public VictoryKind VictoryKind => _victoryKind;

    public int VictoryDay => _victoryDay;

    public RegionRealm RealmOf(int region) => _regionRealm[region];

    public FactionRealm RealmOfFaction(int faction) => _factionRealm[faction];

    public int BuildingIndexOf(ContentId id) => _buildingIndex.TryGetValue(id, out int i) ? i : -1;

    public int DoctrineIndexOf(ContentId id) => _doctrineIndex.TryGetValue(id, out int i) ? i : -1;

    public int EdictIndexOf(ContentId id) => _edictIndex.TryGetValue(id, out int i) ? i : -1;

    public bool IsSeat(int region) => _regions[region].Owner >= 0 && CapitalOf(_regions[region].Owner) == region;

    /// <summary>Hands a region to a court at once, as a capture would; for scenario scripting and tests.</summary>
    public void ForceCapture(int region, int faction)
    {
        if (!ValidFaction(faction) || _regions[region].Owner == faction || _regionData[region].IsSea)
        {
            return;
        }

        OnRegionCaptured(region, faction);
        _regions[region].Owner = faction;
        _regions[region].CapturingFaction = -1;
        _regions[region].CaptureTicks = 0;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RegionCaptured, region, -1, -1, faction));
    }

    // ---------------------------------------------------------------- setup

    private void InitRealm(CampaignSetup setup)
    {
        _victoryRules = setup.Victory;
        _buildingDefs = _content.Buildings.ToArray();
        _doctrineDefs = _content.Doctrines.ToArray();
        _edictDefs = _content.Edicts.ToArray();
        _affairDefs = _content.Affairs.ToArray();
        _focusDefs = _content.Focuses.ToArray();
        for (int i = 0; i < _focusDefs.Length; i++)
        {
            _focusIndex[_focusDefs[i].Id] = i;
        }

        for (int i = 0; i < _buildingDefs.Length; i++)
        {
            _buildingIndex[_buildingDefs[i].Id] = i;
        }

        for (int i = 0; i < _doctrineDefs.Length; i++)
        {
            _doctrineIndex[_doctrineDefs[i].Id] = i;
        }

        for (int i = 0; i < _edictDefs.Length; i++)
        {
            _edictIndex[_edictDefs[i].Id] = i;
        }

        IndexTerrainGoods();
        _regionRealm = new RegionRealm[_regions.Length];
        for (int r = 0; r < _regions.Length; r++)
        {
            int owner = _regions[r].Owner;
            bool seat = owner >= 0 && CapitalOf(owner) == r;
            bool own = owner >= 0 && _factions[owner].Culture == _regionData[r].Culture;
            _regionRealm[r] = new RegionRealm
            {
                Development = seat ? 3 : Math.Clamp(_regionData[r].Food / 35, 1, 3),
                Order = seat ? 70 : own ? 60 : 40,
            };
        }

        _factionRealm = new FactionRealm[_factions.Length];
        for (int f = 0; f < _factions.Length; f++)
        {
            _factionRealm[f] = new FactionRealm(_doctrineDefs.Length, _edictDefs.Length, _affairDefs.Length);
        }

        for (int r = 0; r < _regions.Length; r++)
        {
            _regionRealm[r].OrderTarget = OrderTargetOf(r);
        }
    }

    // ---------------------------------------------------------------- modifiers

    private static bool Applies(RealmModifier m, RealmStat stat, Terrain terrain, bool seat) =>
        m.Stat == stat && (m.Terrain is null || m.Terrain == terrain) && (!m.Seat || seat);

    /// <summary>A region stat: the buildings standing in the region plus the holder's doctrines, edicts and passing conditions.</summary>
    public int RegionStat(int region, RealmStat stat)
    {
        if (_regionRealm.Length == 0)
        {
            return 0;
        }

        int owner = _regions[region].Owner;
        Terrain terrain = _regionData[region].Terrain;
        bool seat = owner >= 0 && CapitalOf(owner) == region;
        int sum = 0;
        List<int> buildings = _regionRealm[region].Buildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            IReadOnlyList<RealmModifier> effects = _buildingDefs[buildings[i]].Effects;
            for (int k = 0; k < effects.Count; k++)
            {
                if (Applies(effects[k], stat, terrain, seat))
                {
                    sum += effects[k].Value;
                }
            }
        }

        sum += FocusStat(region, stat, terrain, seat);
        if (owner >= 0 && stat is not (RealmStat.Silver or RealmStat.Learning or RealmStat.EdictSlots or RealmStat.BuildCost or RealmStat.Authority or RealmStat.Council or RealmStat.Reform or RealmStat.Sprawl or RealmStat.Conversion or RealmStat.Piety or RealmStat.Tolerance))
        {
            sum += FactionStat(owner, stat, terrain, seat);
        }

        return sum;
    }

    /// <summary>A court stat (learning, edict slots, flat silver, build cost): its doctrines, edicts and conditions, and for learning and the rest every building in its land.</summary>
    public int RealmStatOf(int faction, RealmStat stat)
    {
        if (!ValidFaction(faction) || _factionRealm.Length == 0)
        {
            return 0;
        }

        int sum = FactionStat(faction, stat, null, false);
        if (stat is RealmStat.Learning or RealmStat.EdictSlots or RealmStat.BuildCost or RealmStat.Authority)
        {
            for (int r = 0; r < _regions.Length; r++)
            {
                if (_regions[r].Owner != faction)
                {
                    continue;
                }

                List<int> buildings = _regionRealm[r].Buildings;
                bool seat = CapitalOf(faction) == r;
                sum += FocusStat(r, stat, _regionData[r].Terrain, seat);
                for (int i = 0; i < buildings.Count; i++)
                {
                    IReadOnlyList<RealmModifier> effects = _buildingDefs[buildings[i]].Effects;
                    for (int k = 0; k < effects.Count; k++)
                    {
                        if (Applies(effects[k], stat, _regionData[r].Terrain, seat))
                        {
                            sum += effects[k].Value;
                        }
                    }
                }
            }
        }

        return sum;
    }

    private int FocusStat(int region, RealmStat stat, Terrain terrain, bool seat)
    {
        int focus = _regionRealm[region].Focus;
        if (focus < 0 || _regions[region].Owner < 0)
        {
            return 0;
        }

        int sum = 0;
        IReadOnlyList<RealmModifier> effects = _focusDefs[focus].Effects;
        for (int k = 0; k < effects.Count; k++)
        {
            if (Applies(effects[k], stat, terrain, seat))
            {
                sum += effects[k].Value;
            }
        }

        return sum;
    }

    private int FactionStat(int faction, RealmStat stat, Terrain? terrain, bool seat)
    {
        FactionRealm realm = _factionRealm[faction];
        int sum = 0;
        for (int i = 0; i < realm.Doctrines.Count; i++)
        {
            sum += Sum(_doctrineDefs[realm.Doctrines[i]].Effects);
        }

        for (int i = 0; i < realm.Edicts.Count; i++)
        {
            sum += Sum(_edictDefs[realm.Edicts[i]].Effects);
        }

        for (int i = 0; i < realm.Passing.Count; i++)
        {
            RealmModifier m = realm.Passing[i].Modifier;
            if (Matches(m))
            {
                sum += m.Value;
            }
        }

        return sum + StateStat(faction, stat) + CultureStat(faction, stat, terrain, seat) + EthosStat(faction, stat) + LifestyleStat(faction, stat);

        int Sum(IReadOnlyList<RealmModifier> effects)
        {
            int s = 0;
            for (int k = 0; k < effects.Count; k++)
            {
                if (Matches(effects[k]))
                {
                    s += effects[k].Value;
                }
            }

            return s;
        }

        bool Matches(RealmModifier m) =>
            m.Stat == stat && (terrain is null ? m.Terrain is null && !m.Seat : (m.Terrain is null || m.Terrain == terrain) && (!m.Seat || seat));
    }

    // ---------------------------------------------------------------- numbers the rest of the world reads

    /// <summary>Silver a held region pays a day: its harvest and its development, its governor, the tax and its buildings, cut when order is poor.</summary>
    public int RegionIncome(int region)
    {
        int owner = _regions[region].Owner;
        if (owner < 0 || _regionRealm.Length == 0)
        {
            return owner < 0 ? 0 : _regionData[region].Food / 10;
        }

        RegionRealm realm = _regionRealm[region];
        int income = _regionData[region].Food / 10 + realm.Development;
        Character? governor = GovernorOf(region);
        if (governor is not null)
        {
            income += governor.Governance / 10;
        }

        int percent = 100 + RegionStat(region, RealmStat.Income) + TaxIncomePercent(_factionRealm[owner].Tax);
        income = income * Math.Max(0, percent) / 100;
        if (realm.Order < 50)
        {
            income = income * (50 + realm.Order) / 100;
        }

        return Math.Max(0, income + RegionStat(region, RealmStat.Silver));
    }

    public static int TaxIncomePercent(TaxLevel tax) => tax switch
    {
        TaxLevel.Low => -30,
        TaxLevel.High => 35,
        _ => 0,
    };

    public static int TaxOrder(TaxLevel tax) => tax switch
    {
        TaxLevel.Low => 12,
        TaxLevel.High => -15,
        _ => 0,
    };

    /// <summary>The recruits a region raises a day, after its buildings and doctrines and its order.</summary>
    private int RealmRecruits(int region, int baseline)
    {
        if (_regionRealm.Length == 0 || _regions[region].Owner < 0)
        {
            return baseline;
        }

        int percent = 100 + RegionStat(region, RealmStat.Recruits) + (_regionRealm[region].Development - 1) * 5;
        int order = _regionRealm[region].Order;
        if (order < 30)
        {
            percent = percent * (40 + order * 2) / 100;
        }

        return Math.Max(1, baseline * Math.Max(0, percent) / 100);
    }

    /// <summary>The most food a region's granary holds and regrows toward.</summary>
    public int FoodCap(int region)
    {
        int food = _regionData[region].Food;
        if (_regionRealm.Length == 0 || _regions[region].Owner < 0)
        {
            return food;
        }

        return Math.Max(0, food * (100 + RegionStat(region, RealmStat.Food)) / 100);
    }

    /// <summary>The wall levels a region's city has, its buildings included.</summary>
    public int WallsOf(int region) => Math.Max(0, _regionData[region].City.Walls + (_regions[region].Owner >= 0 ? RegionStat(region, RealmStat.Walls) : 0)) + ManorWalls(region);

    /// <summary>Building slots a region has: one, one more every two levels of development, two more in the seat, and what buildings add.</summary>
    public int SlotsOf(int region) =>
        1 + _regionRealm[region].Development / 2 + (IsSeat(region) ? 2 : 0) + RegionStat(region, RealmStat.Slots);

    public int EdictSlotsOf(int faction) => 1 + RealmStatOf(faction, RealmStat.EdictSlots);

    /// <summary>Learning a court gathers a day: two, a twentieth of its ruler's wisdom, and its academies and doctrines.</summary>
    public int LearningPerDay(int faction)
    {
        int wisdom = RulerOf(faction)?.Wisdom ?? 0;
        return Math.Max(0, 2 + wisdom / 20 + RealmStatOf(faction, RealmStat.Learning));
    }

    /// <summary>Silver a court pays a day to keep its buildings and edicts, less the flat silver its doctrines and edicts bring.</summary>
    public int RealmUpkeep(int faction)
    {
        int upkeep = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner != faction)
            {
                continue;
            }

            List<int> buildings = _regionRealm[r].Buildings;
            for (int i = 0; i < buildings.Count; i++)
            {
                upkeep += _buildingDefs[buildings[i]].Upkeep;
            }
        }

        FactionRealm realm = _factionRealm[faction];
        for (int i = 0; i < realm.Edicts.Count; i++)
        {
            upkeep += _edictDefs[realm.Edicts[i]].Upkeep;
        }

        return upkeep - RealmStatOf(faction, RealmStat.Silver);
    }

    /// <summary>Different goods a court has, its own and those its trade brings in; each lifts order everywhere a little (variety keeps people content).</summary>
    public int GoodsVariety(int faction)
    {
        if (_goods.Length == 0 || !ValidFaction(faction))
        {
            return 0;
        }

        _varietyScratch ??= new bool[_goods.Length];
        bool[] held = _varietyScratch;
        Array.Clear(held);
        int count = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == faction)
            {
                foreach (int g in RealmGoodsOf(r))
                {
                    count += Mark(held, g);
                }
            }
        }

        foreach (int g in ImportsOf(faction))
        {
            count += Mark(held, g);
        }

        return count;

        static int Mark(bool[] held, int g)
        {
            if (g < 0 || g >= held.Length || held[g])
            {
                return 0;
            }

            held[g] = true;
            return 1;
        }
    }

    private bool[]? _varietyScratch;

    /// <summary>
    /// The goods a region yields for building and variety: those the map lists, or, where it lists none, what its ground
    /// gives (timber from forest, iron from hills and mountains, horses from steppe and plain, salt from coast and desert).
    /// </summary>
    public IReadOnlyList<int> RealmGoodsOf(int region)
    {
        int[] listed = _regionGoods[region];
        if (listed.Length > 0)
        {
            return listed;
        }

        return _terrainGoods.Length == 0 ? Array.Empty<int>() : _terrainGoods[(int)_regionData[region].Terrain];
    }

    private int[][] _terrainGoods = Array.Empty<int[]>();

    private void IndexTerrainGoods()
    {
        Terrain[] all = Enum.GetValues<Terrain>();
        _terrainGoods = new int[all.Length][];
        for (int t = 0; t < all.Length; t++)
        {
            string? name = all[t] switch
            {
                Terrain.Forest or Terrain.Jungle => "timber",
                Terrain.Hills or Terrain.Mountain => "iron",
                Terrain.Steppe or Terrain.Plain => "horses",
                Terrain.Coast or Terrain.Desert => "salt",
                _ => null,
            };
            int g = name is null ? -1 : Array.FindIndex(_goods, x => x.Id.Name == name);
            _terrainGoods[t] = g >= 0 ? new[] { g } : Array.Empty<int>();
        }
    }

    public int RegionsHeld(int faction)
    {
        int n = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == faction && !_regionData[r].IsSea)
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>The order a region drifts toward, with each part named for the screens.</summary>
    public OrderBreakdown OrderBreakdownOf(int region)
    {
        int owner = _regions[region].Owner;
        if (owner < 0)
        {
            return new OrderBreakdown();
        }

        RegionRealm realm = _regionRealm[region];
        Character? governor = GovernorOf(region);
        int since = Day - realm.ConqueredDay;
        bool raided = false;
        for (int i = 0; i < _armies.Count; i++)
        {
            if (_armies[i].IsAlive && _armies[i].Raiding && _armies[i].Node == region)
            {
                raided = true;
                break;
            }
        }

        return new OrderBreakdown
        {
            Base = 45,
            Culture = CultureOrder(region),
            Seat = IsSeat(region) ? 15 : 0,
            Governor = governor is null ? 0 : 5 + governor.Governance / 10,
            Tax = TaxOrder(_factionRealm[owner].Tax),
            Works = RegionStat(region, RealmStat.Order),
            Goods = Math.Min(6, GoodsVariety(owner)) * 2,
            Weariness = -WearinessOf(owner) / 4,
            Conquest = since < ConquestMemoryDays ? -(ConquestMemoryDays - since) * 35 / ConquestMemoryDays : 0,
            Raids = raided ? -15 : 0,
            Crowding = -Math.Max(0, realm.Development - 3) * 2,
            Sprawl = -Math.Max(0, RegionsHeld(owner) - SprawlFreeOf(owner)),
            Manor = ManorOrder(region),
            City = CityOrder(region),
            State = StateOrder(region),
            Faith = FaithOrder(region),
            Town = TownOrder(region),
            Hardship = HardshipOrder(region),
        };
    }

    public int OrderTargetOf(int region) => Math.Clamp(OrderBreakdownOf(region).Total, 0, MaxOrder);

    /// <summary>Growth points a region gathers a day.</summary>
    public int GrowthPerDay(int region)
    {
        RegionRealm realm = _regionRealm[region];
        int growth = 1 + (realm.Order >= 60 ? 1 : 0) + (GovernorOf(region)?.Governance ?? 0) / 40 + RegionStat(region, RealmStat.Growth) + ManorGrowth(region) + TownGrowth(region);
        if (realm.Order < 25)
        {
            growth -= 1;
        }

        return Math.Max(0, growth);
    }

    /// <summary>Growth points the next development level needs: 60 for the second, 120 for the third, 1100 for the tenth.</summary>
    public static int GrowthNeeded(int development) => 10 * (development + 1) * (development + 2);

    public int ProsperityOf(int faction)
    {
        int sum = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == faction)
            {
                sum += _regionRealm[r].Development;
            }
        }

        return sum;
    }

    /// <summary>Total development that wins the prosperity victory: the scenario's number, or six levels for each region a court would hold if the land were shared out evenly, plus forty.</summary>
    public int ProsperityTarget
    {
        get
        {
            if (_victoryRules.Prosperity > 0)
            {
                return _victoryRules.Prosperity;
            }

            int land = 0;
            for (int r = 0; r < _regions.Length; r++)
            {
                land += _regionData[r].IsSea ? 0 : 1;
            }

            return land * 6 / Math.Max(1, _factions.Length) + 40;
        }
    }

    public int AverageOrder(int faction)
    {
        int sum = 0;
        int n = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == faction && !_regionData[r].IsSea)
            {
                sum += _regionRealm[r].Order;
                n++;
            }
        }

        return n == 0 ? 0 : sum / n;
    }

    /// <summary>Percent cut from a building's price for this court.</summary>
    public int BuildPrice(int faction, int building) =>
        Math.Max(0, _buildingDefs[building].Cost * (100 - Math.Clamp(RealmStatOf(faction, RealmStat.BuildCost), 0, 75)) / 100);

    // ---------------------------------------------------------------- what a court may do

    public BuildCheck CanBuild(int faction, int region, int building)
    {
        if (!ValidFaction(faction) || region < 0 || region >= _regions.Length || building < 0 || building >= _buildingDefs.Length)
        {
            return BuildCheck.Invalid;
        }

        BuildingDef def = _buildingDefs[building];
        RegionRealm realm = _regionRealm[region];
        if (_regions[region].Owner != faction || _regionData[region].IsSea)
        {
            return BuildCheck.NotHeld;
        }

        if (realm.Project >= 0)
        {
            return BuildCheck.Busy;
        }

        if (realm.Buildings.Contains(building) || StandsImproved(realm, building))
        {
            return BuildCheck.Standing;
        }

        if (def.Culture is { } culture && culture != _factions[faction].Culture)
        {
            return BuildCheck.Culture;
        }

        if (def.Doctrine is { } doctrine && !_factionRealm[faction].Known[_doctrineIndex[doctrine]])
        {
            return BuildCheck.Doctrine;
        }

        if (def.Seat && !IsSeat(region))
        {
            return BuildCheck.Seat;
        }

        if (def.Terrain.Count > 0 && !def.Terrain.Contains(_regionData[region].Terrain))
        {
            return BuildCheck.Terrain;
        }

        if (def.Good is { } good && !ProducesGood(region, good))
        {
            return BuildCheck.Good;
        }

        if (realm.Development < def.Development)
        {
            return BuildCheck.Development;
        }

        bool upgrade = def.Upgrades is { } from && realm.Buildings.Contains(_buildingIndex[from]);
        if (def.Upgrades is not null && !upgrade)
        {
            return BuildCheck.Upgrade;
        }

        if (def.Wonder && WonderStands(building))
        {
            return BuildCheck.Wonder;
        }

        if (!upgrade && realm.Buildings.Count >= SlotsOf(region))
        {
            return BuildCheck.NoSlot;
        }

        if (_factions[faction].Silver < BuildPrice(faction, building))
        {
            return BuildCheck.Silver;
        }

        return BuildCheck.Ok;
    }

    /// <summary>Days of construction when this work starts, including the court's recorded design for a great work.</summary>
    public int BuildDays(int faction, int building)
    {
        BuildingDef def = _buildingDefs[building];
        if (!def.Wonder || !ValidFaction(faction))
        {
            return def.Days;
        }

        return GreatWorkBuildDays(def, SagaGreatWorkDays(faction));
    }

    /// <summary>How long the court's great work would take if started under the proposed design.</summary>
    public int? PreviewSagaBuildDays(SagaEntry entry, SagaOption option)
    {
        if (option.GreatWorkDays is not int adjustment || !ValidFaction(entry.Court))
        {
            return null;
        }

        ContentId culture = _factions[entry.Court].Culture;
        BuildingDef[] works = _buildingDefs.Where(def => def.Wonder && def.Culture == culture).ToArray();
        return works.Length == 1 ? GreatWorkBuildDays(works[0], adjustment) : null;
    }

    private static int GreatWorkBuildDays(BuildingDef def, int adjustment)
    {
        int limit = def.Days / 4;
        return def.Days + Math.Clamp(adjustment, -limit, limit);
    }

    private bool ProducesGood(int region, ContentId good)
    {
        foreach (int g in RealmGoodsOf(region))
        {
            if (_goods[g].Id == good)
            {
                return true;
            }
        }

        return false;
    }

    private bool WonderStands(int building)
    {
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regionRealm[r].Buildings.Contains(building) || _regionRealm[r].Project == building)
            {
                return true;
            }
        }

        return false;
    }

    public bool CanResearch(int faction, int doctrine)
    {
        if (!ValidFaction(faction) || doctrine < 0 || doctrine >= _doctrineDefs.Length)
        {
            return false;
        }

        DoctrineDef def = _doctrineDefs[doctrine];
        FactionRealm realm = _factionRealm[faction];
        if (realm.Known[doctrine] || (def.Culture is { } c && c != _factions[faction].Culture))
        {
            return false;
        }

        foreach (ContentId need in def.Requires)
        {
            if (!realm.Known[_doctrineIndex[need]])
            {
                return false;
            }
        }

        return true;
    }

    public bool CanEnact(int faction, int edict)
    {
        if (!ValidFaction(faction) || edict < 0 || edict >= _edictDefs.Length)
        {
            return false;
        }

        EdictDef def = _edictDefs[edict];
        FactionRealm realm = _factionRealm[faction];
        return !realm.Edicts.Contains(edict)
            && realm.Edicts.Count < EdictSlotsOf(faction)
            && Day >= realm.EdictReadyDay[edict]
            && (def.Culture is null || def.Culture == _factions[faction].Culture)
            && (def.Doctrine is null || realm.Known[_doctrineIndex[def.Doctrine.Value]])
            && _factions[faction].Silver >= def.Upkeep * 10;
    }

    /// <summary>Whether the court can afford an answer (its silver cost) right now.</summary>
    public bool CanAfford(int faction, AffairOption option) => option.Effect.Silver >= 0 || _factions[faction].Silver >= -option.Effect.Silver;

    // ---------------------------------------------------------------- commands

    private void Build(BuildCommand command)
    {
        int f = command.PlayerId;
        int b = BuildingIndexOf(command.Building);
        if (CanBuild(f, command.Region, b) != BuildCheck.Ok)
        {
            return;
        }

        int price = BuildPrice(f, b);
        _factions[f].Silver -= price;
        RegionRealm realm = _regionRealm[command.Region];
        realm.Project = b;
        realm.ProjectDays = BuildDays(f, b);
        realm.ProjectPaid = price;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BuildingStarted, command.Region, -1, -1, f, Value: b, Amount: price));
    }

    private void CancelBuild(CancelBuildCommand command)
    {
        int f = command.PlayerId;
        if (!ValidFaction(f) || command.Region < 0 || command.Region >= _regions.Length || _regions[command.Region].Owner != f)
        {
            return;
        }

        RegionRealm realm = _regionRealm[command.Region];
        if (realm.Project < 0)
        {
            return;
        }

        _factions[f].Silver += realm.ProjectPaid / 2;
        realm.Project = -1;
        realm.ProjectDays = 0;
        realm.ProjectPaid = 0;
    }

    /// <summary>Silver a day of work costs to hurry in the region: twice the work's daily share of its price, at least 10, and thrice that for a great work; -1 when nothing can be hurried.</summary>
    public int HurryPrice(int region)
    {
        if (region < 0 || region >= _regions.Length)
        {
            return -1;
        }

        RegionRealm realm = _regionRealm[region];
        if (realm.Project < 0 || realm.ProjectDays <= 1 || ConstructionHoldDays(region) > 0)
        {
            return -1;
        }

        BuildingDef def = _buildingDefs[realm.Project];
        int perDay = Math.Max(HurryDayMinimum, realm.ProjectPaid * 2 / Math.Max(1, def.Days));
        return (realm.ProjectDays - 1) * perDay * (def.Wonder ? 3 : 1);
    }

    /// <summary>Whether the court can pay to have the region's work done by tomorrow.</summary>
    public bool CanHurry(int faction, int region)
    {
        int price = HurryPrice(region);
        return ValidFaction(faction) && price > 0 && _regions[region].Owner == faction && _regions[region].CapturingFaction < 0
            && _factions[faction].Silver >= price;
    }

    private void HurryBuild(HurryBuildCommand command)
    {
        int f = command.PlayerId;
        if (!CanHurry(f, command.Region))
        {
            return;
        }

        int price = HurryPrice(command.Region);
        RegionRealm realm = _regionRealm[command.Region];
        _factions[f].Silver -= price;
        realm.ProjectPaid += price;
        realm.ProjectDays = 1;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BuildingHurried, command.Region, -1, -1, f, Value: realm.Project, Amount: price));
    }

    /// <summary>Why the court cannot set this focus (-1 to clear it) in the region now, or null when it can.</summary>
    public string? FocusObstacle(int faction, int region, int focus)
    {
        if (!ValidFaction(faction) || region < 0 || region >= _regions.Length || _regions[region].Owner != faction || _regionData[region].IsSea)
        {
            return "held";
        }

        RegionRealm realm = _regionRealm[region];
        if (focus < -1 || focus >= _focusDefs.Length || focus == realm.Focus)
        {
            return "same";
        }

        if (Day - realm.FocusDay < FocusTurnDays)
        {
            return "turning";
        }

        if (focus >= 0 && _focusDefs[focus].Doctrine is { } doctrine && !HoldsDoctrine(faction, doctrine))
        {
            return "doctrine";
        }

        return null;
    }

    /// <summary>Days until the region may change its focus again.</summary>
    public int FocusWait(int region) => Math.Max(0, FocusTurnDays - (Day - _regionRealm[region].FocusDay));

    private bool HoldsDoctrine(int faction, ContentId doctrine)
    {
        int d = DoctrineIndexOf(doctrine);
        return d >= 0 && _factionRealm[faction].Known[d];
    }

    private void SetFocus(SetFocusCommand command)
    {
        int f = command.PlayerId;
        int focus = command.Focus is { } id ? FocusIndexOf(id) : -1;
        if ((command.Focus is not null && focus < 0) || FocusObstacle(f, command.Region, focus) is not null)
        {
            return;
        }

        RegionRealm realm = _regionRealm[command.Region];
        realm.Focus = focus;
        realm.FocusDay = Day;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FocusSet, command.Region, -1, -1, f, Value: focus));
    }

    private void Research(ResearchCommand command)
    {
        int f = command.PlayerId;
        int d = DoctrineIndexOf(command.Doctrine);
        if (CanResearch(f, d))
        {
            _factionRealm[f].Researching = d;
        }
    }

    private void Edict(EdictCommand command)
    {
        int f = command.PlayerId;
        int e = EdictIndexOf(command.Edict);
        if (!ValidFaction(f) || e < 0)
        {
            return;
        }

        FactionRealm realm = _factionRealm[f];
        if (command.Enact)
        {
            if (CanEnact(f, e))
            {
                realm.Edicts.Add(e);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.EdictEnacted, CapitalOf(f), -1, -1, f, Value: e));
            }
        }
        else if (realm.Edicts.Remove(e))
        {
            realm.EdictReadyDay[e] = Day + _edictDefs[e].Cooldown;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.EdictRevoked, CapitalOf(f), -1, -1, f, Value: e));
        }
    }

    private void SetTax(TaxCommand command)
    {
        int f = command.PlayerId;
        if (ValidFaction(f) && _factionRealm[f].Tax != command.Level)
        {
            _factionRealm[f].Tax = command.Level;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.TaxChanged, CapitalOf(f), -1, -1, f, Value: (int)command.Level));
        }
    }

    private void AnswerAffair(AnswerAffairCommand command)
    {
        int index = _pendingAffairs.FindIndex(a => a.Id == command.AffairId);
        if (index < 0)
        {
            return;
        }

        PendingAffair pending = _pendingAffairs[index];
        AffairDef def = _affairDefs[pending.Affair];
        if (pending.Faction != command.PlayerId || command.Option < 0 || command.Option >= def.Options.Count || !CanAfford(pending.Faction, def.Options[command.Option]))
        {
            return;
        }

        _pendingAffairs.RemoveAt(index);
        Resolve(pending, command.Option);
    }

    // ---------------------------------------------------------------- the day

    private void RealmDaily()
    {
        if (_regionRealm.Length == 0)
        {
            return;
        }

        for (int f = 0; f < _factionRealm.Length; f++)
        {
            FactionRealm realm = _factionRealm[f];
            realm.Passing.RemoveAll(p => p.Until <= Day);
        }

        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner >= 0 && !_regionData[r].IsSea)
            {
                RegionDaily(r);
            }
        }

        for (int f = 0; f < _factionRealm.Length; f++)
        {
            if (RegionsHeld(f) > 0)
            {
                CourtDaily(f);
            }
        }

        RaiseAffairs();
        LapseAffairs();
        CheckVictory();
    }

    private void RegionDaily(int r)
    {
        RegionRealm realm = _regionRealm[r];
        int owner = _regions[r].Owner;
        int target = OrderTargetOf(r);
        realm.OrderTarget = target;
        int step = Math.Abs(target - realm.Order) > 20 ? 2 : 1;
        realm.Order = realm.Order < target ? Math.Min(target, realm.Order + step) : Math.Max(target, realm.Order - step);

        bool contested = _regions[r].CapturingFaction >= 0;
        bool raided = false;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Node == r)
            {
                raided |= army.Raiding;
                int rest = RegionStat(r, RealmStat.Rest);
                if (rest > 0 && army.Faction == owner && army.State == ArmyState.Idle && !army.Militia)
                {
                    army.Morale = Numerics.Fix64.Min(Numerics.Fix64.FromInt(MaxMorale), army.Morale + Numerics.Fix64.FromInt(rest));
                }
            }
        }

        if (raided)
        {
            realm.Growth = Math.Max(0, realm.Growth - 5);
        }
        else
        {
            realm.Growth += GrowthPerDay(r);
            if (realm.Development < MaxDevelopment && realm.Growth >= GrowthNeeded(realm.Development))
            {
                realm.Growth -= GrowthNeeded(realm.Development);
                realm.Development++;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.RegionDeveloped, r, -1, -1, owner, Value: realm.Development));
            }
            else if (realm.Development >= MaxDevelopment)
            {
                realm.Growth = Math.Min(realm.Growth, GrowthNeeded(realm.Development));
            }
        }

        if (realm.Project >= 0 && !contested && !raided && ConstructionHoldDays(r) == 0)
        {
            realm.ProjectDays--;
            if (realm.ProjectDays <= 0)
            {
                Complete(r, realm.Project);
                realm.Project = -1;
                realm.ProjectDays = 0;
                realm.ProjectPaid = 0;
            }
        }

        Unrest(r);
    }

    private void Complete(int r, int b)
    {
        RegionRealm realm = _regionRealm[r];
        BuildingDef def = _buildingDefs[b];
        if (realm.Buildings.Contains(b))
        {
            // An affair already raised it while the work went on; the work simply ends.
            return;
        }

        if (def.Upgrades is { } from)
        {
            int old = _buildingIndex[from];
            int at = realm.Buildings.IndexOf(old);
            if (at >= 0)
            {
                realm.Buildings[at] = b;
            }
            else
            {
                realm.Buildings.Add(b);
            }
        }
        else
        {
            realm.Buildings.Add(b);
        }

        int owner = _regions[r].Owner;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BuildingCompleted, r, -1, -1, owner, Value: b));
        if (def.Wonder && def.Culture == _factions[owner].Culture)
        {
            _factionRealm[owner].WonderDay = Day;
            if (RulerOf(owner) is { } ruler)
            {
                AddPrestige(HouseOf(ruler), 50);
            }
        }
    }

    /// <summary>Under <see cref="RebelOrder"/>, rebels may rise where none of the court's men stand; at <see cref="DefectOrder"/>, a region may go over to the court of its own people.</summary>
    private void Unrest(int r)
    {
        RegionRealm realm = _regionRealm[r];
        int owner = _regions[r].Owner;
        if (realm.Order >= RebelOrder || Day - realm.RebelDay < 12 || OwnerStandsIn(r, owner))
        {
            return;
        }

        if (realm.Order <= DefectOrder)
        {
            int home = CourtOfCulture(_regionData[r].Culture);
            if (home >= 0 && home != owner && Random.NextInt(100) < 4)
            {
                Defect(r, home);
                return;
            }
        }

        if (Random.NextInt(1000) < (RebelOrder - realm.Order) * 4)
        {
            RiseInRevolt(r);
        }
    }

    private bool OwnerStandsIn(int r, int owner)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Node == r && army.Faction == owner && !army.Free && army.Strength >= MinCaptureStrength)
            {
                return true;
            }
        }

        return false;
    }

    private int CourtOfCulture(ContentId culture)
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            if (_factions[f].Culture == culture && RegionsHeld(f) > 0)
            {
                return f;
            }
        }

        return -1;
    }

    /// <summary>Rebels rise: an outlaw band the bigger for the region's development; the anger is spent, and order climbs back a little.</summary>
    private void RiseInRevolt(int r)
    {
        RegionRealm realm = _regionRealm[r];
        realm.RebelDay = Day;
        Army? band = SpawnOutlaws(r);
        if (band is not null && band.Squads.Count > 0)
        {
            ArmySquad first = band.Squads[0];
            int more = realm.Development * 4;
            band.Squads[0] = first with { Count = first.Count + more, Full = first.Full + more };
        }

        realm.Order = Math.Min(MaxOrder, realm.Order + 15);
        realm.Growth = 0;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RebelsRose, r, band?.Id ?? -1, -1, _regions[r].Owner, Amount: band?.Strength ?? 0));
    }

    /// <summary>The region throws off its holder and goes over to the court of its own culture.</summary>
    private void Defect(int r, int to)
    {
        int from = _regions[r].Owner;
        _defecting = true;
        OnRegionCaptured(r, to);
        _defecting = false;
        _regions[r].Owner = to;
        _regions[r].CapturingFaction = -1;
        _regions[r].CaptureTicks = 0;
        RegionRealm realm = _regionRealm[r];
        realm.Order = 55;
        realm.ConqueredDay = -100000;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RegionDefected, r, -1, -1, to, Value: from));
    }

    /// <summary>A region taken by force loses its work in progress and a level of development; some of what stood is burnt; order falls.</summary>
    private void RealmRegionCaptured(int r, int captor)
    {
        if (_regionRealm.Length == 0)
        {
            return;
        }

        RegionRealm realm = _regionRealm[r];
        int previous = _regions[r].Owner;
        _pendingAffairs.RemoveAll(a => a.Region == r);
        realm.Focus = -1;
        realm.FocusDay = Day;
        if (_defecting)
        {
            // A region that goes over of its own will keeps what it built; only the work in hand is dropped.
            realm.Project = -1;
            realm.ProjectDays = 0;
            realm.ProjectPaid = 0;
            ReckonWonders(r, previous, captor);
            return;
        }

        realm.Project = -1;
        realm.ProjectDays = 0;
        realm.ProjectPaid = 0;
        realm.Development = Math.Max(1, realm.Development - 1);
        realm.Growth = 0;
        realm.ConqueredDay = Day;
        realm.Order = Math.Min(realm.Order, 30);
        for (int i = realm.Buildings.Count - 1; i >= 0; i--)
        {
            BuildingDef def = _buildingDefs[realm.Buildings[i]];
            if (!def.Wonder && Random.NextInt(4) == 0)
            {
                realm.Buildings.RemoveAt(i);
            }
        }

        ReckonWonders(r, previous, captor);
    }

    /// <summary>The court that loses its own great work loses its count; a court that wins its own back starts it again.</summary>
    private void ReckonWonders(int r, int previous, int captor)
    {
        RegionRealm realm = _regionRealm[r];
        if (ValidFaction(previous) && _factionRealm[previous].WonderDay >= 0)
        {
            for (int i = 0; i < realm.Buildings.Count; i++)
            {
                BuildingDef def = _buildingDefs[realm.Buildings[i]];
                if (def.Wonder && def.Culture == _factions[previous].Culture)
                {
                    _factionRealm[previous].WonderDay = -1;
                }
            }
        }

        if (ValidFaction(captor))
        {
            for (int i = 0; i < realm.Buildings.Count; i++)
            {
                BuildingDef def = _buildingDefs[realm.Buildings[i]];
                if (def.Wonder && def.Culture == _factions[captor].Culture && _factionRealm[captor].WonderDay < 0)
                {
                    // A court that wins its own great work back starts the count again.
                    _factionRealm[captor].WonderDay = Day;
                }
            }
        }
    }

    /// <summary>The day's tax count starts afresh before the regions pay.</summary>
    private void ClearRealmIncome()
    {
        for (int f = 0; f < _factionRealm.Length; f++)
        {
            _factionRealm[f].LastIncome = 0;
        }
    }

    /// <summary>Counts what a region paid its court today, before any fief holder's share.</summary>
    private void NoteRealmIncome(int faction, int income)
    {
        if (faction < _factionRealm.Length)
        {
            _factionRealm[faction].LastIncome += income;
        }
    }

    /// <summary>Whether the region already holds a building raised on top of this one, which stands in its place.</summary>
    private bool StandsImproved(RegionRealm realm, int building)
    {
        ContentId id = _buildingDefs[building].Id;
        for (int i = 0; i < realm.Buildings.Count; i++)
        {
            if (_buildingDefs[realm.Buildings[i]].Upgrades == id)
            {
                return true;
            }
        }

        return false;
    }

    private void CourtDaily(int f)
    {
        FactionRealm realm = _factionRealm[f];
        int upkeep = RealmUpkeep(f);
        realm.LastUpkeep = upkeep;
        Faction faction = _factions[f];
        faction.Silver -= upkeep;
        PayWages(f);
        while (faction.Silver < 0 && realm.Edicts.Count > 0)
        {
            // An empty treasury cannot pay heralds: the dearest edict lapses first.
            int dearest = 0;
            for (int i = 1; i < realm.Edicts.Count; i++)
            {
                if (_edictDefs[realm.Edicts[i]].Upkeep > _edictDefs[realm.Edicts[dearest]].Upkeep)
                {
                    dearest = i;
                }
            }

            int e = realm.Edicts[dearest];
            realm.Edicts.RemoveAt(dearest);
            realm.EdictReadyDay[e] = Day + _edictDefs[e].Cooldown;
            faction.Silver += _edictDefs[e].Upkeep;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.EdictLapsed, CapitalOf(f), -1, -1, f, Value: e));
        }

        faction.Silver = Math.Max(0, faction.Silver);

        int learning = LearningPerDay(f);
        if (realm.Researching >= 0 && !CanResearch(f, realm.Researching))
        {
            realm.Researching = -1;
        }

        realm.Learning += learning;
        if (realm.Researching >= 0)
        {
            DoctrineDef def = _doctrineDefs[realm.Researching];
            if (realm.Learning >= def.Cost)
            {
                realm.Learning -= def.Cost;
                realm.Known[realm.Researching] = true;
                realm.Doctrines.Add(realm.Researching);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.DoctrineLearned, CapitalOf(f), -1, -1, f, Value: realm.Researching));
                realm.Researching = -1;
            }
        }
        else
        {
            realm.Learning = Math.Min(realm.Learning, MaxBankedLearning);
        }
    }

    /// <summary>Recruits a region must have ready before a new army can be raised there.</summary>
    public const int RaiseMinimum = 40;

    /// <summary>Field armies a court may keep: one, and one more for every three regions it holds.</summary>
    public int ArmyCapOf(int faction) => 1 + RegionsHeld(faction) / 3;

    public int FieldArmiesOf(int faction)
    {
        int n = 0;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            n += army.IsAlive && !army.Militia && !army.Free && army.Faction == faction ? 1 : 0;
        }

        return n;
    }

    /// <summary>The blocks a new army raised in a region would muster: the culture's standard army at half establishment, filled from the recruits in proportion.</summary>
    public List<ArmySquad> RaisedSquads(int faction, int region)
    {
        IReadOnlyList<ArmySquad> standard = CampaignSetup.StandardArmy(_content, _factions[faction].Culture, 2);
        int full = 0;
        foreach (ArmySquad squad in standard)
        {
            full += squad.Count;
        }

        int men = Math.Min(_regions[region].Recruits, full);
        var squads = new List<ArmySquad>(standard.Count);
        foreach (ArmySquad squad in standard)
        {
            int count = Math.Max(1, squad.Count * men / Math.Max(1, full));
            squads.Add(new ArmySquad(squad.Unit, count, squad.Count));
        }

        return squads;
    }

    /// <summary>Silver to arm a new army: a twentieth of the men's unit cost.</summary>
    public int RaisePrice(int faction, int region)
    {
        int price = 0;
        foreach (ArmySquad squad in RaisedSquads(faction, region))
        {
            price += squad.Count * _content.GetUnit(squad.Unit).Stats.Cost;
        }

        return (int)((long)price / 20 * ArmsPricePercent(region) / 100);
    }

    /// <summary>Men a unit of arms off the market fits out.</summary>
    public const int MenPerArms = 10;

    /// <summary>Percent of the base the arms for new soldiers cost in a region: the dearer arms-kind price at its town, 100 to 200 (100 with no town).</summary>
    public int ArmsPricePercent(int region)
    {
        if (CityAt(region) is not City town)
        {
            return 100;
        }

        int price = 100;
        for (int c = 0; c < _commodityDefs.Length; c++)
        {
            if (_commodityDefs[c].Kind == CommodityKind.Arms)
            {
                price = Math.Max(price, town.Price[c]);
            }
        }

        return Math.Clamp(price, 100, 200);
    }

    /// <summary>New soldiers take their arms from the town's stalls, a unit for every <see cref="MenPerArms"/> men, spread over the arms on sale.</summary>
    internal void TakeArmsForRecruits(int region, int men)
    {
        if (CityAt(region) is not City town)
        {
            return;
        }

        long wanted = (long)men * 1000 / MenPerArms;
        for (int c = 0; c < _commodityDefs.Length && wanted > 0; c++)
        {
            if (_commodityDefs[c].Kind != CommodityKind.Arms)
            {
                continue;
            }

            long take = Math.Min(wanted, town.Stock[c]);
            town.Stock[c] -= take;
            wanted -= take;
        }

        _cityDirty = true;
    }

    /// <summary>A new army can be raised in a held land region of the seat or of development three or more, with recruits ready, no enemy at the gates, room under the cap and the silver.</summary>
    public bool CanRaiseArmy(int faction, int region)
    {
        if (!ValidFaction(faction) || region < 0 || region >= _regions.Length || _regions[region].Owner != faction || _regionData[region].IsSea
            || _regions[region].Recruits < RaiseMinimum || (!IsSeat(region) && _regionRealm[region].Development < 3)
            || FieldArmiesOf(faction) >= ArmyCapOf(faction) || _regions[region].CapturingFaction >= 0)
        {
            return false;
        }

        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Node == region && army.Faction != faction && HostileToLand(army, faction))
            {
                return false;
            }
        }

        return _factions[faction].Silver >= RaisePrice(faction, region);
    }

    private void RaiseArmy(RaiseArmyCommand command)
    {
        int f = command.PlayerId;
        int r = command.Region;
        if (!CanRaiseArmy(f, r))
        {
            return;
        }

        int price = RaisePrice(f, r);
        List<ArmySquad> squads = RaisedSquads(f, r);
        int men = 0;
        foreach (ArmySquad squad in squads)
        {
            men += squad.Count;
        }

        _factions[f].Silver -= price;
        _regions[r].Recruits = Math.Max(0, _regions[r].Recruits - men);
        TakeArmsForRecruits(r, men);
        var army = new Army(_nextArmyId++, f, _factions[f].Culture, squads)
        {
            Node = r,
            EdgeFrom = r,
            Food = Numerics.Fix64.FromInt(MaxFoodDays / 2),
            Morale = StartingMorale,
        };
        _armies.Add(army);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ArmyRaised, r, army.Id, -1, f, Amount: men));
    }

    /// <summary>Silver a day the court owes its soldiers: one for every <see cref="MenPerSilver"/> men of its own blocks, more for circles and beasts (hired bands are paid by contract, militia not at all).</summary>
    public int WagesOf(int faction)
    {
        int men = 0;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || army.Militia || army.Free || army.Faction != faction)
            {
                continue;
            }

            for (int s = 0; s < army.Squads.Count; s++)
            {
                men += army.Squads[s].Mercenary ? 0 : army.Squads[s].Count;
            }
        }

        return men / MenPerSilver + WonderWagesOf(faction);
    }

    /// <summary>The court pays its soldiers; what it cannot pay costs morale, and one man in twenty-five walks home.</summary>
    private void PayWages(int f)
    {
        FactionRealm realm = _factionRealm[f];
        Faction faction = _factions[f];
        int wages = WagesOf(f);
        realm.LastWages = wages;
        int paid = Math.Clamp(faction.Silver, 0, wages);
        faction.Silver -= paid;
        bool unpaid = paid < wages;
        if (unpaid)
        {
            for (int i = 0; i < _armies.Count; i++)
            {
                Army army = _armies[i];
                if (!army.IsAlive || army.Militia || army.Free || army.Faction != f || army.State == ArmyState.InBattle)
                {
                    continue;
                }

                army.Morale = Numerics.Fix64.Max(Numerics.Fix64.Zero, army.Morale - Numerics.Fix64.FromInt(3));
                for (int s = 0; s < army.Squads.Count; s++)
                {
                    ArmySquad squad = army.Squads[s];
                    if (!squad.Mercenary && squad.Count >= 25)
                    {
                        army.Squads[s] = squad.Shrunk(squad.Count - squad.Count / 25);
                    }
                }
            }

            if (!realm.Unpaid)
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.WagesUnpaid, CapitalOf(f), -1, -1, f, Amount: wages - paid));
            }
        }

        realm.Unpaid = unpaid;
    }

    // ---------------------------------------------------------------- affairs

    private int PendingCount(int faction)
    {
        int n = 0;
        for (int i = 0; i < _pendingAffairs.Count; i++)
        {
            n += _pendingAffairs[i].Faction == faction ? 1 : 0;
        }

        return n;
    }

    private void RaiseAffairs()
    {
        var eligible = new List<int>();
        for (int f = 0; f < _factions.Length; f++)
        {
            if (RegionsHeld(f) == 0 || PendingCount(f) >= MaxPendingAffairs)
            {
                continue;
            }

            FactionRealm realm = _factionRealm[f];
            for (int a = 0; a < _affairDefs.Length; a++)
            {
                AffairDef def = _affairDefs[a];
                if (Day < realm.AffairReadyDay[a] || !CourtFits(f, def.Trigger))
                {
                    continue;
                }

                int region;
                if (def.Scope == AffairScope.Realm)
                {
                    if (Random.NextInt(1000) >= def.Trigger.Chance)
                    {
                        continue;
                    }

                    region = CapitalOf(f);
                    if (def.Trigger.Building is { } building && !HoldsBuilding(f, _buildingIndex[building]))
                    {
                        continue;
                    }
                }
                else
                {
                    eligible.Clear();
                    for (int r = 0; r < _regions.Length; r++)
                    {
                        if (_regions[r].Owner == f && !_regionData[r].IsSea && RegionFits(r, f, def.Trigger))
                        {
                            eligible.Add(r);
                        }
                    }

                    if (eligible.Count == 0 || Random.NextInt(1000) >= Math.Min(1000, def.Trigger.Chance * eligible.Count))
                    {
                        continue;
                    }

                    region = eligible[Random.NextInt(eligible.Count)];
                }

                var pending = new PendingAffair(_nextAffairId++, a, f, region, Day, Day + AffairDays);
                _pendingAffairs.Add(pending);
                realm.AffairReadyDay[a] = Day + def.Trigger.Cooldown;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.AffairRaised, region, -1, -1, f, Value: a, Amount: pending.Id));
                break;
            }
        }
    }

    private bool HoldsBuilding(int faction, int building)
    {
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == faction && _regionRealm[r].Buildings.Contains(building))
            {
                return true;
            }
        }

        return false;
    }

    private bool CourtFits(int f, AffairTrigger t)
    {
        int silver = _factions[f].Silver;
        return Day >= t.MinDay
            && (t.AtWar is null || t.AtWar == AtWarWithAnyone(f))
            && (t.SilverAtLeast is null || silver >= t.SilverAtLeast)
            && (t.SilverBelow is null || silver < t.SilverBelow)
            && (t.Seasons.Count == 0 || (CurrentSeason is { } season && t.Seasons.Contains(season.Id)))
            && (t.Culture is null || t.Culture == _factions[f].Culture)
            && StateFits(f, t);
    }

    private bool RegionFits(int r, int f, AffairTrigger t)
    {
        RegionRealm realm = _regionRealm[r];
        return (t.OrderBelow is null || realm.Order < t.OrderBelow)
            && (t.OrderAbove is null || realm.Order > t.OrderAbove)
            && (t.DevelopmentAtLeast is null || realm.Development >= t.DevelopmentAtLeast)
            && (t.Terrain.Count == 0 || t.Terrain.Contains(_regionData[r].Terrain))
            && (t.Building is null || realm.Buildings.Contains(_buildingIndex[t.Building.Value]))
            && (t.Good is null || ProducesGood(r, t.Good.Value))
            && (t.ConqueredWithin is null || Day - realm.ConqueredDay <= t.ConqueredWithin)
            && (t.Foreign is null || t.Foreign == (_regionData[r].Culture != _factions[f].Culture));
    }

    /// <summary>Affairs left unanswered past their day take their first answer; affairs of a region that changed hands lapse.</summary>
    private void LapseAffairs()
    {
        for (int i = 0; i < _pendingAffairs.Count; i++)
        {
            PendingAffair pending = _pendingAffairs[i];
            bool lost = _regions[pending.Region].Owner != pending.Faction;
            if (!lost && Day < pending.DueDay)
            {
                continue;
            }

            _pendingAffairs.RemoveAt(i);
            i--;
            if (!lost)
            {
                Resolve(pending, 0);
            }
        }
    }

    private void Resolve(PendingAffair pending, int option)
    {
        AffairEffect effect = _affairDefs[pending.Affair].Options[option].Effect;
        bool failed = false;
        if (effect.Chance < 100 && Random.NextInt(100) >= effect.Chance)
        {
            effect = effect.Otherwise!;
            failed = true;
        }

        Apply(pending.Faction, pending.Region, effect, pending.Affair);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AffairAnswered, pending.Region, -1, -1, pending.Faction, Value: pending.Affair, Amount: option + (failed ? 100 : 0)));
    }

    private void Apply(int f, int r, AffairEffect effect, int affair)
    {
        Faction faction = _factions[f];
        faction.Silver = Math.Max(0, faction.Silver + effect.Silver);
        FactionRealm realm = _factionRealm[f];
        realm.Learning = Math.Max(0, realm.Learning + effect.Learning);
        StateApply(f, effect);
        if (r >= 0 && _regions[r].Owner == f)
        {
            RegionRealm region = _regionRealm[r];
            region.Order = Math.Clamp(region.Order + effect.Order, 0, MaxOrder);
            region.Development = Math.Clamp(region.Development + effect.Development, 1, MaxDevelopment);
            _regions[r].Recruits = Math.Clamp(_regions[r].Recruits + effect.Recruits, 0, Math.Max(_regions[r].Recruits, RecruitCap(r)));
            _regions[r].Food = Math.Clamp(_regions[r].Food + effect.Food, 0, Math.Max(_regions[r].Food, FoodCap(r)));
            if (effect.Building is { } id && BuildingIndexOf(id) is int b and >= 0 && !region.Buildings.Contains(b) && !StandsImproved(region, b)
                && region.Project != b && _buildingDefs[b].Upgrades is null)
            {
                region.Buildings.Add(b);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.BuildingCompleted, r, -1, -1, f, Value: b));
            }

            if (effect.Rebels)
            {
                RiseInRevolt(r);
            }
        }

        if (effect.RealmOrder != 0)
        {
            for (int k = 0; k < _regions.Length; k++)
            {
                if (_regions[k].Owner == f)
                {
                    _regionRealm[k].Order = Math.Clamp(_regionRealm[k].Order + effect.RealmOrder, 0, MaxOrder);
                }
            }
        }

        if (effect.Prestige != 0 && RulerOf(f) is { } ruler)
        {
            AddPrestige(HouseOf(ruler), effect.Prestige);
        }

        if (effect.Weariness != 0)
        {
            AddWeariness(f, effect.Weariness);
        }

        foreach (RealmModifier m in effect.Modifiers)
        {
            realm.Passing.Add(new PassingModifier(m, Day + effect.Days, affair));
        }
    }

    // ---------------------------------------------------------------- victory

    /// <summary>Days of custody required by this court's current great work, including recorded terms.</summary>
    public int WonderDaysNeeded(int faction) => Math.Max(0, _victoryRules.WonderDays + (SagaWonderTermsOf(faction)?.Days ?? 0));

    private void CheckVictory()
    {
        if (_victor >= 0 || Day < _victoryRules.MinDay)
        {
            return;
        }

        int land = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            land += _regionData[r].IsSea ? 0 : 1;
        }

        int alive = 0;
        for (int f = 0; f < _factions.Length; f++)
        {
            alive += RegionsHeld(f) > 0 ? 1 : 0;
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            int held = RegionsHeld(f);
            if (held == 0)
            {
                continue;
            }

            VictoryKind kind = VictoryKind.None;
            if ((alive == 1 && _factions.Length > 1) || held * 100 >= land * _victoryRules.ConquestPercent)
            {
                kind = VictoryKind.Conquest;
            }
            else if (_factionRealm[f].WonderDay >= 0 && Day - _factionRealm[f].WonderDay >= WonderDaysNeeded(f))
            {
                kind = VictoryKind.Heavenspire;
            }
            else if (ProsperityOf(f) >= ProsperityTarget && AverageOrder(f) >= _victoryRules.ProsperityOrder)
            {
                kind = VictoryKind.Prosperity;
            }

            if (kind != VictoryKind.None)
            {
                _victor = f;
                _victoryKind = kind;
                _victoryDay = Day;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.VictoryWon, CapitalOf(f), -1, -1, f, Value: (int)kind));
                return;
            }
        }
    }

    // ---------------------------------------------------------------- hash and snapshot

    private void WriteRealmHash(StateHasher hasher)
    {
        hasher.Add(_regionRealm.Length);
        for (int r = 0; r < _regionRealm.Length; r++)
        {
            RegionRealm realm = _regionRealm[r];
            hasher.Add(realm.Development);
            hasher.Add(realm.Growth);
            hasher.Add(realm.Order);
            hasher.Add(realm.OrderTarget);
            hasher.Add(realm.Buildings.Count);
            for (int i = 0; i < realm.Buildings.Count; i++)
            {
                hasher.Add(realm.Buildings[i]);
            }

            hasher.Add(realm.Project);
            hasher.Add(realm.ProjectDays);
            hasher.Add(realm.ProjectPaid);
            hasher.Add(realm.ConqueredDay);
            hasher.Add(realm.RebelDay);
            hasher.Add(realm.Focus);
            hasher.Add(realm.FocusDay);
        }

        hasher.Add(_factionRealm.Length);
        for (int f = 0; f < _factionRealm.Length; f++)
        {
            FactionRealm realm = _factionRealm[f];
            hasher.Add((int)realm.Tax);
            hasher.Add(realm.Learning);
            hasher.Add(realm.Researching);
            hasher.Add(realm.Doctrines.Count);
            for (int i = 0; i < realm.Doctrines.Count; i++)
            {
                hasher.Add(realm.Doctrines[i]);
            }

            hasher.Add(realm.Edicts.Count);
            for (int i = 0; i < realm.Edicts.Count; i++)
            {
                hasher.Add(realm.Edicts[i]);
            }

            for (int i = 0; i < realm.EdictReadyDay.Length; i++)
            {
                hasher.Add(realm.EdictReadyDay[i]);
            }

            for (int i = 0; i < realm.AffairReadyDay.Length; i++)
            {
                hasher.Add(realm.AffairReadyDay[i]);
            }

            hasher.Add(realm.Passing.Count);
            for (int i = 0; i < realm.Passing.Count; i++)
            {
                PassingModifier p = realm.Passing[i];
                hasher.Add(p.Affair);
                hasher.Add(p.Until);
                hasher.Add(OptionModifierIndex(p));
            }

            hasher.Add(realm.LastIncome);
            hasher.Add(realm.LastUpkeep);
            hasher.Add(realm.LastWages);
            hasher.Add(realm.Unpaid ? 1 : 0);
            hasher.Add(realm.WonderDay);
        }

        hasher.Add(_pendingAffairs.Count);
        for (int i = 0; i < _pendingAffairs.Count; i++)
        {
            PendingAffair a = _pendingAffairs[i];
            hasher.Add(a.Id);
            hasher.Add(a.Affair);
            hasher.Add(a.Faction);
            hasher.Add(a.Region);
            hasher.Add(a.RaisedDay);
            hasher.Add(a.DueDay);
        }

        hasher.Add(_nextAffairId);
        hasher.Add(_victor);
        hasher.Add((int)_victoryKind);
        hasher.Add(_victoryDay);
    }

    /// <summary>Where a passing modifier sits in its affair's answers, as (option * 64 + otherwise depth * 16 + modifier); a snapshot stores this position, not the modifier.</summary>
    private int OptionModifierIndex(PassingModifier p)
    {
        IReadOnlyList<AffairOption> options = _affairDefs[p.Affair].Options;
        for (int o = 0; o < options.Count; o++)
        {
            int depth = 0;
            for (AffairEffect? e = options[o].Effect; e is not null; e = e.Otherwise, depth++)
            {
                for (int m = 0; m < e.Modifiers.Count; m++)
                {
                    if (ReferenceEquals(e.Modifiers[m], p.Modifier))
                    {
                        return o * 64 + depth * 16 + m;
                    }
                }
            }
        }

        return -1;
    }

    private RealmModifier ModifierAt(int affair, int index)
    {
        AffairEffect e = _affairDefs[affair].Options[index / 64].Effect;
        for (int depth = (index % 64) / 16; depth > 0; depth--)
        {
            e = e.Otherwise!;
        }

        return e.Modifiers[index % 16];
    }

    private void SaveRealm(SimWriter writer)
    {
        writer.WriteInt32(_regionRealm.Length);
        for (int r = 0; r < _regionRealm.Length; r++)
        {
            RegionRealm realm = _regionRealm[r];
            writer.WriteInt32(realm.Development);
            writer.WriteInt32(realm.Growth);
            writer.WriteInt32(realm.Order);
            writer.WriteInt32(realm.OrderTarget);
            writer.WriteInt32(realm.Buildings.Count);
            for (int i = 0; i < realm.Buildings.Count; i++)
            {
                writer.WriteString(_buildingDefs[realm.Buildings[i]].Id.Value);
            }

            writer.WriteString(realm.Project >= 0 ? _buildingDefs[realm.Project].Id.Value : string.Empty);
            writer.WriteInt32(realm.ProjectDays);
            writer.WriteInt32(realm.ProjectPaid);
            writer.WriteInt32(realm.ConqueredDay);
            writer.WriteInt32(realm.RebelDay);
            writer.WriteString(realm.Focus >= 0 ? _focusDefs[realm.Focus].Id.Value : string.Empty);
            writer.WriteInt32(realm.FocusDay);
        }

        writer.WriteInt32(_factionRealm.Length);
        for (int f = 0; f < _factionRealm.Length; f++)
        {
            FactionRealm realm = _factionRealm[f];
            writer.WriteInt32((int)realm.Tax);
            writer.WriteInt32(realm.Learning);
            writer.WriteString(realm.Researching >= 0 ? _doctrineDefs[realm.Researching].Id.Value : string.Empty);
            writer.WriteInt32(realm.Doctrines.Count);
            for (int i = 0; i < realm.Doctrines.Count; i++)
            {
                writer.WriteString(_doctrineDefs[realm.Doctrines[i]].Id.Value);
            }

            writer.WriteInt32(realm.Edicts.Count);
            for (int i = 0; i < realm.Edicts.Count; i++)
            {
                writer.WriteString(_edictDefs[realm.Edicts[i]].Id.Value);
            }

            for (int i = 0; i < realm.EdictReadyDay.Length; i++)
            {
                writer.WriteInt32(realm.EdictReadyDay[i]);
            }

            for (int i = 0; i < realm.AffairReadyDay.Length; i++)
            {
                writer.WriteInt32(realm.AffairReadyDay[i]);
            }

            writer.WriteInt32(realm.Passing.Count);
            for (int i = 0; i < realm.Passing.Count; i++)
            {
                PassingModifier p = realm.Passing[i];
                writer.WriteInt32(p.Affair);
                writer.WriteInt32(p.Until);
                writer.WriteInt32(OptionModifierIndex(p));
            }

            writer.WriteInt32(realm.LastIncome);
            writer.WriteInt32(realm.LastUpkeep);
            writer.WriteInt32(realm.LastWages);
            writer.WriteInt32(realm.Unpaid ? 1 : 0);
            writer.WriteInt32(realm.WonderDay);
        }

        writer.WriteInt32(_pendingAffairs.Count);
        for (int i = 0; i < _pendingAffairs.Count; i++)
        {
            PendingAffair a = _pendingAffairs[i];
            writer.WriteInt32(a.Id);
            writer.WriteInt32(a.Affair);
            writer.WriteInt32(a.Faction);
            writer.WriteInt32(a.Region);
            writer.WriteInt32(a.RaisedDay);
            writer.WriteInt32(a.DueDay);
        }

        writer.WriteInt32(_nextAffairId);
        writer.WriteInt32(_victor);
        writer.WriteInt32((int)_victoryKind);
        writer.WriteInt32(_victoryDay);
    }

    private void LoadRealm(SimReader reader)
    {
        int regions = reader.ReadInt32();
        if (regions != _regionRealm.Length)
        {
            throw new InvalidDataException($"Snapshot has realm state for {regions} regions, this map has {_regionRealm.Length}.");
        }

        for (int r = 0; r < regions; r++)
        {
            RegionRealm realm = _regionRealm[r];
            realm.Development = reader.ReadInt32();
            realm.Growth = reader.ReadInt32();
            realm.Order = reader.ReadInt32();
            realm.OrderTarget = reader.ReadInt32();
            realm.Buildings.Clear();
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                realm.Buildings.Add(Lookup(_buildingIndex, reader.ReadString()));
            }

            string project = reader.ReadString();
            realm.Project = project.Length == 0 ? -1 : Lookup(_buildingIndex, project);
            realm.ProjectDays = reader.ReadInt32();
            realm.ProjectPaid = reader.ReadInt32();
            realm.ConqueredDay = reader.ReadInt32();
            realm.RebelDay = reader.ReadInt32();
            string focus = reader.ReadString();
            realm.Focus = focus.Length == 0 ? -1 : Lookup(_focusIndex, focus);
            realm.FocusDay = reader.ReadInt32();
        }

        int factions = reader.ReadInt32();
        if (factions != _factionRealm.Length)
        {
            throw new InvalidDataException($"Snapshot has realm state for {factions} courts, this world has {_factionRealm.Length}.");
        }

        for (int f = 0; f < factions; f++)
        {
            FactionRealm realm = _factionRealm[f];
            realm.Tax = (TaxLevel)reader.ReadInt32();
            realm.Learning = reader.ReadInt32();
            string researching = reader.ReadString();
            realm.Researching = researching.Length == 0 ? -1 : Lookup(_doctrineIndex, researching);
            realm.Doctrines.Clear();
            Array.Clear(realm.Known);
            int known = reader.ReadInt32();
            for (int i = 0; i < known; i++)
            {
                int d = Lookup(_doctrineIndex, reader.ReadString());
                realm.Doctrines.Add(d);
                realm.Known[d] = true;
            }

            realm.Edicts.Clear();
            int edicts = reader.ReadInt32();
            for (int i = 0; i < edicts; i++)
            {
                realm.Edicts.Add(Lookup(_edictIndex, reader.ReadString()));
            }

            for (int i = 0; i < realm.EdictReadyDay.Length; i++)
            {
                realm.EdictReadyDay[i] = reader.ReadInt32();
            }

            for (int i = 0; i < realm.AffairReadyDay.Length; i++)
            {
                realm.AffairReadyDay[i] = reader.ReadInt32();
            }

            realm.Passing.Clear();
            int passing = reader.ReadInt32();
            for (int i = 0; i < passing; i++)
            {
                int affair = reader.ReadInt32();
                int until = reader.ReadInt32();
                realm.Passing.Add(new PassingModifier(ModifierAt(affair, reader.ReadInt32()), until, affair));
            }

            realm.LastIncome = reader.ReadInt32();
            realm.LastUpkeep = reader.ReadInt32();
            realm.LastWages = reader.ReadInt32();
            realm.Unpaid = reader.ReadInt32() != 0;
            realm.WonderDay = reader.ReadInt32();
        }

        _pendingAffairs.Clear();
        int pending = reader.ReadInt32();
        for (int i = 0; i < pending; i++)
        {
            _pendingAffairs.Add(new PendingAffair(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }

        _nextAffairId = reader.ReadInt32();
        _victor = reader.ReadInt32();
        _victoryKind = (VictoryKind)reader.ReadInt32();
        _victoryDay = reader.ReadInt32();

        static int Lookup(Dictionary<ContentId, int> index, string id) =>
            index.TryGetValue(ContentId.Parse(id), out int i) ? i : throw new InvalidDataException($"Snapshot names {id}, which this content does not have.");
    }
}

/// <summary>Why a court may or may not raise a building somewhere.</summary>
public enum BuildCheck
{
    Ok,
    Invalid,
    NotHeld,
    Busy,
    Standing,
    Culture,
    Doctrine,
    Seat,
    Terrain,
    Good,
    Development,
    Upgrade,
    Wonder,
    NoSlot,
    Silver,
}

/// <summary>The parts of the order a region drifts toward.</summary>
public readonly record struct OrderBreakdown
{
    public int Base { get; init; }

    public int Culture { get; init; }

    public int Seat { get; init; }

    public int Governor { get; init; }

    public int Tax { get; init; }

    public int Works { get; init; }

    public int Goods { get; init; }

    public int Weariness { get; init; }

    public int Conquest { get; init; }

    public int Raids { get; init; }

    public int Crowding { get; init; }

    public int Sprawl { get; init; }

    /// <summary>The mood of the region's manor, a tenth of its distance from even.</summary>
    public int Manor { get; init; }

    /// <summary>The mood of the region's town (고을 민심), within eight.</summary>
    public int City { get; init; }

    /// <summary>The court's faith and watch toward other customs, less the strain of a reform.</summary>
    public int State { get; init; }

    /// <summary>The region's faith under its holder: unrest when they differ, eased by tolerance; joy at a holy site in faithful hands.</summary>
    public int Faith { get; init; }

    /// <summary>The harmony of a town its holder has arranged (어울림), -6..+8.</summary>
    public int Town { get; init; }

    /// <summary>What the region's hard times (famine, plague, unrest) take from its order.</summary>
    public int Hardship { get; init; }

    public int Total => Base + Culture + Seat + Governor + Tax + Works + Goods + Weariness + Conquest + Raids + Crowding + Sprawl + Manor + City + State + Faith + Town + Hardship;
}
