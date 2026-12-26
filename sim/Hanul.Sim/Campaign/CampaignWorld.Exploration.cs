using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The wide world to explore: hundreds of sites scattered over the regions from the content's kinds and named
/// landmarks, each hero's map (the regions walked, seen and charted, the sites heard of and found), delves into ruins,
/// caves and dens taken a room at a time with the haul at stake, searches, guides, charts, the travel journal and its
/// feats. Exploration draws from its own random stream, so the rest of the world never feels it.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Silver a guide asks before the region's development is added.</summary>
    public const int GuideBaseCost = 12;

    /// <summary>Days a guide rides with the hero.</summary>
    public const int GuideDays = 10;

    /// <summary>Hours a search of the region takes.</summary>
    public const int SearchHours = 3;

    /// <summary>Renown for the first landfall on a continent other than the one the journey began on.</summary>
    public const int LandfallFame = 12;

    private const ulong ExploreSeedSalt = 0x5EA5_0F_7AB1_E5A1UL;

    private readonly List<Site> _sites = new();
    private readonly List<Explorer> _explorers = new();
    private SiteKindDef[] _siteKindDefs = Array.Empty<SiteKindDef>();
    private LandmarkDef[] _landmarkDefs = Array.Empty<LandmarkDef>();
    private int[] _namedLandmarkSites = Array.Empty<int>();
    private int _landfallContinentCount;
    private FeatDef[] _featDefs = Array.Empty<FeatDef>();
    private Continent[] _continentDefs = Array.Empty<Continent>();
    private ItemDef[] _itemDefList = Array.Empty<ItemDef>();
    private int[][] _sitesIn = Array.Empty<int[]>();
    private DeterministicRandom _exploreRandom = new(1);

    /// <summary>Every site of the world, by id.</summary>
    public IReadOnlyList<Site> Sites => _sites;

    /// <summary>Kinds of sites, in content order (sites name theirs by index).</summary>
    public IReadOnlyList<SiteKindDef> SiteKindList => _siteKindDefs;

    /// <summary>Named places, in content order.</summary>
    public IReadOnlyList<LandmarkDef> LandmarkList => _landmarkDefs;

    /// <summary>Exploration feats, in content order.</summary>
    public IReadOnlyList<FeatDef> FeatList => _featDefs;

    /// <summary>Continents in content order, as <see cref="ContinentList"/> (journal landfalls name them by index).</summary>
    public IReadOnlyList<Continent> ContinentDefs => _continentDefs;

    /// <summary>Items in content order (hauls name them by index).</summary>
    public IReadOnlyList<ItemDef> ItemDefList => _itemDefList;

    /// <summary>Everyone keeping a map of their own, by person id.</summary>
    public IReadOnlyList<Explorer> Explorers => _explorers;

    /// <summary>The sites standing in a region, by id.</summary>
    public IReadOnlyList<int> SitesIn(int region) => region >= 0 && region < _sitesIn.Length ? _sitesIn[region] : Array.Empty<int>();

    public SiteKindDef KindOf(Site site) => _siteKindDefs[site.Kind];

    public LandmarkDef? LandmarkOf(Site site) => site.Landmark >= 0 ? _landmarkDefs[site.Landmark] : null;

    /// <summary>Rooms the site's delve has; 0 for a place one visits.</summary>
    public int RoomsOf(Site site) => LandmarkOf(site)?.Rooms ?? KindOf(site).Rooms;

    public int DangerOf(Site site) => LandmarkOf(site)?.Danger ?? KindOf(site).Danger;

    public int HiddenOf(Site site) => LandmarkOf(site)?.Hidden ?? KindOf(site).Hidden;

    /// <summary>The water required outside this site, or null if there is no tidal restriction.</summary>
    public string? SiteTide(Site site) => LandmarkOf(site)?.Tide ?? (KindOf(site).TidalEntrance ? "low" : null);

    /// <summary>Whether the site's heart lies empty now.</summary>
    public bool IsEmptied(Site site)
    {
        ArgumentNullException.ThrowIfNull(site);
        if (site.EmptiedDay < 0)
        {
            return false;
        }

        int refill = KindOf(site).RefillDays;
        return site.Landmark >= 0 || refill <= 0 || Day < site.EmptiedDay + refill;
    }

    /// <summary>The person's map, or null for someone who keeps none.</summary>
    public Explorer? ExplorerOf(int person)
    {
        int lo = 0;
        int hi = _explorers.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int found = _explorers[mid].Person;
            if (found == person)
            {
                return _explorers[mid];
            }

            if (found < person)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return null;
    }

    /// <summary>Whether a landmark keeps the item at its heart; such treasures are never drawn as loot.</summary>
    private bool KeptByLandmark(ContentId item)
    {
        for (int i = 0; i < _landmarkDefs.Length; i++)
        {
            if (_landmarkDefs[i].Item == item)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Silver a guide asks in the region.</summary>
    public int GuideCost(int region) => GuideBaseCost + 3 * (region >= 0 && region < _regions.Length ? _regionRealm[region].Development : 0);

    // ---------------------------------------------------------------- the world's sites

    /// <summary>Scatters the sites over the land from the content and the seed; called once from the constructor.</summary>
    private void InitExploration(ulong seed, WorldLegacy? legacy)
    {
        // Append annals-only kinds so the ids and generation order of existing sites stay stable.
        _siteKindDefs = _content.SiteKinds.OrderBy(def => def.Id == AgeRuinKind || def.Id == AgeTombKind || def.Id == AgeFieldKind).ToArray();
        _landmarkDefs = _content.Landmarks.ToArray();
        _featDefs = _content.Feats.ToArray();
        _continentDefs = _content.Continents.ToArray();
        _itemDefList = _content.Items.ToArray();
        _exploreRandom = new DeterministicRandom(seed ^ ExploreSeedSalt);
        var kindIndex = new Dictionary<ContentId, int>();
        for (int k = 0; k < _siteKindDefs.Length; k++)
        {
            kindIndex[_siteKindDefs[k].Id] = k;
        }

        var homes = new Dictionary<ContentId, IReadOnlyList<Terrain>>();
        foreach (Folk folk in _content.Peoples)
        {
            homes[folk.Id] = folk.HomeTerrains;
        }

        _sitesIn = new int[_regionData.Length][];
        var here = new List<int>();
        var fits = new List<int>();
        for (int r = 0; r < _regionData.Length; r++)
        {
            here.Clear();
            Region region = _regionData[r];
            if (region.IsSea || _siteKindDefs.Length == 0)
            {
                _sitesIn[r] = Array.Empty<int>();
                continue;
            }

            var rng = new DeterministicRandom(seed ^ ExploreSeedSalt ^ (0x9E37_79B9_7F4A_7C15UL * (ulong)(r + 1)));
            for (int l = 0; l < _landmarkDefs.Length; l++)
            {
                if (_landmarkDefs[l].Region == region.Id && kindIndex.TryGetValue(_landmarkDefs[l].Kind, out int kind))
                {
                    (int x, int y) = SiteOffset(rng);
                    here.Add(AddSite(r, kind, l, -1, x, y));
                }
            }

            int count = 1 + rng.NextInt(2) + (region.Terrain is Terrain.Mountain or Terrain.Forest or Terrain.Jungle or Terrain.Hills ? rng.NextInt(2) : 0);
            for (int n = 0; n < count; n++)
            {
                fits.Clear();
                int total = 0;
                for (int k = 0; k < _siteKindDefs.Length; k++)
                {
                    SiteKindDef def = _siteKindDefs[k];
                    if (def.Weight <= 0 || !KindFits(def, region, homes) || AlreadyHere(here, k))
                    {
                        continue;
                    }

                    fits.Add(k);
                    total += def.Weight;
                }

                if (total == 0)
                {
                    break;
                }

                int roll = rng.NextInt(total);
                int pick = fits[^1];
                for (int f = 0; f < fits.Count; f++)
                {
                    if (roll < _siteKindDefs[fits[f]].Weight)
                    {
                        pick = fits[f];
                        break;
                    }

                    roll -= _siteKindDefs[fits[f]].Weight;
                }

                (int x, int y) = SiteOffset(rng);
                here.Add(AddSite(r, pick, -1, rng.NextInt(_siteKindDefs[pick].Prefixes.Count), x, y));
            }

            _sitesIn[r] = here.ToArray();
        }

        _namedLandmarkSites = _sites.Where(site => site.Landmark >= 0).Select(site => site.Id).ToArray();
        _landfallContinentCount = _landRegions.Select(region => _regionContinent[region])
            .Where(continent => continent >= 0).Distinct().Count();
        InitAges(legacy, seed);
    }

    private bool AlreadyHere(List<int> here, int kind)
    {
        for (int i = 0; i < here.Count; i++)
        {
            if (_sites[here[i]].Kind == kind)
            {
                return true;
            }
        }

        return false;
    }

    private static (int X, int Y) SiteOffset(DeterministicRandom rng)
    {
        int x = rng.NextInt(-24, 25);
        int y = rng.NextInt(-20, 21);
        if (Math.Abs(x) + Math.Abs(y) < 12)
        {
            x += x < 0 ? -12 : 12;
        }

        return (x, y);
    }

    private static bool KindFits(SiteKindDef def, Region region, Dictionary<ContentId, IReadOnlyList<Terrain>> homes)
    {
        if (def.Continents.Count > 0 && (region.Continent is not { } continent || !def.Continents.Contains(continent)))
        {
            return false;
        }

        if (def.Terrains.Count > 0)
        {
            return NamesTerrain(def.Terrains, region.Terrain);
        }

        if (def.People is { } people && homes.TryGetValue(people, out IReadOnlyList<Terrain>? home) && home.Count > 0)
        {
            return home.Contains(region.Terrain);
        }

        return true;
    }

    private int AddSite(int region, int kind, int landmark, int prefix, int x, int y)
    {
        var site = new Site(_sites.Count, region, kind, landmark, prefix, x, y);
        _sites.Add(site);
        return site.Id;
    }

    // ---------------------------------------------------------------- the step

    /// <summary>Every tick: heroes who came somewhere new see it; once a day charts held are studied and guides go home.</summary>
    private void ExplorationStep()
    {
        bool daily = (Tick + 1) % TicksPerDay == 0;
        for (int h = 0; h < _heroes.Count; h++)
        {
            Character? hero = CharacterById(_heroes[h]);
            if (hero is null || !hero.IsAlive)
            {
                continue;
            }

            Explorer explorer = ExplorerFor(hero);
            int where = LastReachedRegion(hero);
            if (explorer.DelveSite >= 0 && (where != _sites[explorer.DelveSite].Region || LifeStateObstacle(hero) is "self" or "state" or "jailed"))
            {
                EndDelve(hero, explorer, DelveOutcome.CarriedOut, keepHaul: false);
            }

            bool arrived = where >= 0 && where < _regions.Length && where != explorer.LastRegion;
            if (arrived)
            {
                RememberExplorerArrival(hero, explorer, where);
            }

            if (_banditClearances.Count > 0 && (arrived || (Tick + 1) % TicksPerHour == 0))
                HearBanditClearances(hero, explorer, where);
            if (arrived || (Tick + 1) % TicksPerHour == 0)
                HearBanditRoadCargoNews(hero, explorer, where);

            if (arrived || daily)
            {
                if (_travelLinks.TryGetValue(where, out var crossings))
                {
                    foreach (int next in crossings.Skip(_links[where].Length))
                    {
                        if (CanCompleteSeasonalCrossing(where, next, daily ? Tick + 1 : Tick, 1))
                        {
                            See(explorer, next, RegionKnowledge.Known);
                        }
                    }
                }
                ConsiderCaptiveGuidance(hero, explorer, where);
            }

            if (daily)
            {
                StudyCharts(hero, explorer);
            }
        }
    }

    private Explorer ExplorerFor(Character hero)
    {
        Explorer? found = ExplorerOf(hero.Id);
        if (found is not null)
        {
            return found;
        }

        var explorer = new Explorer(hero.Id, _regions.Length, _sites.Count);
        int at = 0;
        while (at < _explorers.Count && _explorers[at].Person < hero.Id)
        {
            at++;
        }

        _explorers.Insert(at, explorer);
        return explorer;
    }

    private void RememberExplorerArrival(Character person, Explorer explorer, int where)
    {
        int from = explorer.LastRegion;
        explorer.LastRegion = where;
        Arrive(person, explorer, from, where);
    }

    private void Arrive(Character hero, Explorer explorer, int from, int to)
    {
        if (from < 0)
        {
            AddJournal(explorer, JournalKind.Began, to);
        }

        if (_sea[to])
        {
            if (from >= 0 && !_sea[from])
            {
                explorer.Voyages++;
                AddJournal(explorer, JournalKind.Voyage, to);
            }

            See(explorer, to, RegionKnowledge.Visited);
            SeeAround(explorer, to);
            CheckFeats(hero, explorer);
            return;
        }

        if (explorer.Regions[to] != RegionKnowledge.Visited)
        {
            RecallOldGateBranch(hero, explorer, from, to);
            explorer.Regions[to] = RegionKnowledge.Visited;
            if (from >= 0)
            {
                AddJournal(explorer, JournalKind.Region, to);
            }

            int continent = _regionContinent[to];
            if (continent >= 0)
            {
                int at = explorer.Continents.BinarySearch(continent);
                if (at < 0)
                {
                    bool first = explorer.Continents.Count == 0;
                    explorer.Continents.Insert(~at, continent);
                    if (!first)
                    {
                        hero.Fame += LandfallFame;
                        AddJournal(explorer, JournalKind.Landfall, to, value: continent);
                        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Landfall, to, -1, -1, hero.Faction, hero.Id, Value: continent));
                    }
                }
            }
        }

        SeeAround(explorer, to);
        bool guided = explorer.Guided(Day);
        int[] sites = _sitesIn[to];
        for (int i = 0; i < sites.Length; i++)
        {
            Site site = _sites[sites[i]];
            SiteKnowledge known = explorer.Sites[site.Id];
            if (known >= SiteKnowledge.Found)
            {
                continue;
            }

            int hidden = HiddenOf(site);
            if (known == SiteKnowledge.Rumoured || guided || hidden <= 0 || _exploreRandom.NextInt(100) >= hidden)
            {
                FindSite(hero, explorer, site);
            }
        }

        CheckFeats(hero, explorer);
    }

    private void See(Explorer explorer, int region, RegionKnowledge level)
    {
        if (explorer.Regions[region] < level)
        {
            explorer.Regions[region] = level;
        }
    }

    private void SeeAround(Explorer explorer, int region)
    {
        int[] links = _links[region];
        for (int i = 0; i < links.Length; i++)
        {
            See(explorer, links[i], RegionKnowledge.Known);
        }
    }

    private void FindSite(Character hero, Explorer explorer, Site site)
    {
        explorer.Sites[site.Id] = SiteKnowledge.Found;
        AddJournal(explorer, JournalKind.Found, site.Region, site.Id);
        int fame = 0;
        if (site.Landmark >= 0)
        {
            fame = _landmarkDefs[site.Landmark].Fame;
            if (site.FirstFoundBy >= 0)
            {
                fame /= 3;
            }
            else
            {
                Record(hero, DeedKind.FoundLandmark, site.Id);
            }
        }

        if (site.FirstFoundBy < 0)
        {
            site.FirstFoundBy = hero.Id;
        }

        hero.Fame += fame;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SiteFound, site.Region, -1, -1, hero.Faction, hero.Id, Value: site.Id, Amount: fame));
    }

    private void RumourSite(Explorer explorer, Site site)
    {
        if (explorer.Sites[site.Id] != SiteKnowledge.Unknown)
        {
            return;
        }

        explorer.Sites[site.Id] = SiteKnowledge.Rumoured;
        See(explorer, site.Region, RegionKnowledge.Known);
        AddJournal(explorer, JournalKind.Rumour, site.Region, site.Id);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SiteRumoured, site.Region, -1, -1, -1, explorer.Person, Value: site.Id));
    }

    private void AddJournal(Explorer explorer, JournalKind kind, int region, int site = -1, int value = 0) =>
        explorer.AppendJournal(new JournalEntry(Day, kind, region, site, value));

    // ---------------------------------------------------------------- rumours and charts

    /// <summary>The person hears of sites they did not know, the nearest first, up to three links away (an effect of the town life and the road).</summary>
    private void RevealNear(Character person, int where, int count)
    {
        Explorer? explorer = ExplorerOf(person.Id);
        if (explorer is null || where < 0 || where >= _regions.Length)
        {
            return;
        }

        List<int> ring = Rings(where, 3);
        for (int n = 0; n < count; n++)
        {
            int best = -1;
            for (int i = 0; i < ring.Count && best < 0; i++)
            {
                int[] sites = _sitesIn[ring[i]];
                int unknown = 0;
                for (int s = 0; s < sites.Length; s++)
                {
                    if (explorer.Sites[sites[s]] == SiteKnowledge.Unknown)
                    {
                        unknown++;
                    }
                }

                if (unknown == 0)
                {
                    continue;
                }

                int pick = _exploreRandom.NextInt(unknown);
                for (int s = 0; s < sites.Length; s++)
                {
                    if (explorer.Sites[sites[s]] == SiteKnowledge.Unknown && pick-- == 0)
                    {
                        best = sites[s];
                        break;
                    }
                }
            }

            if (best < 0)
            {
                return;
            }

            RumourSite(explorer, _sites[best]);
        }
    }

    /// <summary>The person learns the lie of the land around them: every region within the links becomes known.</summary>
    private void ChartAround(Character person, int where, int hops)
    {
        Explorer? explorer = ExplorerOf(person.Id);
        if (explorer is null || where < 0 || where >= _regions.Length)
        {
            return;
        }

        List<int> ring = Rings(where, hops);
        for (int i = 0; i < ring.Count; i++)
        {
            See(explorer, ring[i], RegionKnowledge.Known);
        }
    }

    /// <summary>Regions within the links of a region, nearest first (by links, then by index), the region itself first.</summary>
    private List<int> Rings(int from, int hops)
    {
        var order = new List<int> { from };
        var seen = new bool[_regions.Length];
        seen[from] = true;
        int start = 0;
        for (int depth = 0; depth < hops; depth++)
        {
            int end = order.Count;
            var next = new List<int>();
            for (int i = start; i < end; i++)
            {
                int[] links = _links[order[i]];
                for (int k = 0; k < links.Length; k++)
                {
                    if (!seen[links[k]])
                    {
                        seen[links[k]] = true;
                        next.Add(links[k]);
                    }
                }
            }

            next.Sort();
            order.AddRange(next);
            start = end;
        }

        return order;
    }

    private void StudyCharts(Character hero, Explorer explorer)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            if (item.Owner != hero.Id || explorer.Charts.BinarySearch(item.Id) >= 0 || ItemDefOf(item).Chart is null)
            {
                continue;
            }

            StudyChart(hero, explorer, item);
        }
    }

    private void StudyChart(Character hero, Explorer explorer, Item item)
    {
        ItemChart chart = ItemDefOf(item).Chart!;
        int at = explorer.Charts.BinarySearch(item.Id);
        if (at >= 0)
        {
            return;
        }

        explorer.Charts.Insert(~at, item.Id);
        for (int r = 0; r < _regionData.Length; r++)
        {
            if (_regionData[r].Continent == chart.Continent)
            {
                See(explorer, r, RegionKnowledge.Known);
            }
        }

        for (int s = 0; s < _sites.Count; s++)
        {
            Site site = _sites[s];
            if (_regionData[site.Region].Continent != chart.Continent)
            {
                continue;
            }

            bool marks = (chart.Landmarks && site.Landmark >= 0) || chart.Sites.Contains(KindOf(site).Category);
            if (marks && explorer.Sites[s] == SiteKnowledge.Unknown)
            {
                explorer.Sites[s] = SiteKnowledge.Rumoured;
            }
        }

        AddJournal(explorer, JournalKind.Chart, LocationOf(hero), -1, item.Id);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ChartStudied, LocationOf(hero), -1, -1, hero.Faction, hero.Id, Value: item.Id));
    }

    // ---------------------------------------------------------------- feats

    private int DiscoveredLandmarks(Explorer explorer)
    {
        int found = 0;
        foreach (int site in _namedLandmarkSites)
        {
            found += explorer.Sites[site] >= SiteKnowledge.Found ? 1 : 0;
        }

        return found;
    }

    /// <summary>How far the explorer has come toward a feat.</summary>
    public int FeatProgress(Explorer explorer, FeatDef feat)
    {
        ArgumentNullException.ThrowIfNull(explorer);
        ArgumentNullException.ThrowIfNull(feat);
        switch (feat.Kind)
        {
            case FeatKind.Regions:
            {
                int n = 0;
                for (int r = 0; r < explorer.Regions.Length; r++)
                {
                    if (explorer.Regions[r] == RegionKnowledge.Visited && !_sea[r])
                    {
                        n++;
                    }
                }

                return n;
            }

            case FeatKind.Continents:
                return explorer.Continents.Count;
            case FeatKind.Landmarks:
                return DiscoveredLandmarks(explorer);
            case FeatKind.Delves:
                return explorer.Delves;
            case FeatKind.Voyages:
                return explorer.Voyages;
            case FeatKind.Cuisines:
            {
                var cultures = new SortedSet<ContentId>();
                for (int r = 0; r < explorer.Regions.Length; r++)
                {
                    if (explorer.Regions[r] == RegionKnowledge.Visited && !_sea[r] && _regionData[r].City is not null)
                    {
                        cultures.Add(_regionData[r].Culture);
                    }
                }

                return cultures.Count;
            }

            case FeatKind.Peoples:
            {
                var peoples = new SortedSet<ContentId>();
                for (int s = 0; s < _sites.Count; s++)
                {
                    if (explorer.Sites[s] >= SiteKnowledge.Found && KindOf(_sites[s]).People is { } people)
                    {
                        peoples.Add(people);
                    }
                }

                return peoples.Count;
            }

            default:
            {
                int n = 0;
                for (int s = 0; s < _sites.Count; s++)
                {
                    if (explorer.Sites[s] < SiteKnowledge.Found)
                    {
                        continue;
                    }

                    Site site = _sites[s];
                    bool counts = feat.Kind switch
                    {
                        FeatKind.Sites => true,

                        FeatKind.Shards => site.Landmark >= 0 && _landmarkDefs[site.Landmark].Shard,
                        FeatKind.Category => KindOf(site).Category == feat.Category,
                        _ => false,
                    };
                    if (counts)
                    {
                        n++;
                    }
                }

                return n;
            }
        }
    }

    internal void CheckFeats(Character hero, Explorer explorer)
    {
        for (int f = 0; f < _featDefs.Length; f++)
        {
            if (explorer.Feats.BinarySearch(f) >= 0 || FeatProgress(explorer, _featDefs[f]) < _featDefs[f].Count)
            {
                continue;
            }

            explorer.Feats.Insert(~explorer.Feats.BinarySearch(f), f);
            hero.Fame += _featDefs[f].Fame;
            AddJournal(explorer, JournalKind.Feat, LocationOf(hero), -1, f);
            Record(hero, DeedKind.EarnedFeat, f);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.FeatEarned, LocationOf(hero), -1, -1, hero.Faction, hero.Id, Value: f, Amount: _featDefs[f].Fame));
        }
    }

    // ---------------------------------------------------------------- obstacles

    /// <summary>
    /// Why the person cannot explore the site now: a life-state code ("self", "state", "jailed", "travel", "place",
    /// "encounter", "busy"), "keeper" (keeps no map), "site", "far" (not standing there), "unknown" (not found yet),
    /// "delving" (in another delve), "visited" (a place of no delve whose blessing is spent), "emptied", or "tide"; null when they can.
    /// A delve under way can always be pressed on or left.
    /// </summary>
    public string? ExploreObstacle(Character person, int siteId)
    {
        ArgumentNullException.ThrowIfNull(person);
        Explorer? explorer = ExplorerOf(person.Id);
        if (explorer is null)
        {
            return "keeper";
        }

        if (siteId < 0 || siteId >= _sites.Count)
        {
            return "site";
        }

        if (explorer.DelveSite == siteId)
        {
            return null;
        }

        string? state = LifeStateObstacle(person);
        if (state is not null)
        {
            return state;
        }

        Site site = _sites[siteId];
        if (LocationOf(person) != site.Region)
        {
            return "far";
        }

        if (explorer.Sites[siteId] < SiteKnowledge.Found)
        {
            return "unknown";
        }

        if (explorer.DelveSite >= 0)
        {
            return "delving";
        }

        if (RoomsOf(site) == 0)
        {
            if (explorer.Sites[siteId] == SiteKnowledge.Visited)
            {
                return "visited";
            }
        }
        else if (IsEmptied(site))
        {
            return "emptied";
        }

        return SiteTide(site) switch
        {
            "low" when !IsLowTide(Tick) => "tide",
            "high" when !IsHighTide(Tick) => "flood",
            _ => null,
        };
    }

    /// <summary>Why the person cannot search the region they stand in: a life-state code, "keeper", "delving" or "searched" (today, here); null when they can.</summary>
    public string? SearchObstacle(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        Explorer? explorer = ExplorerOf(person.Id);
        if (explorer is null)
        {
            return "keeper";
        }

        if (LifeStateObstacle(person) is { } state)
        {
            return state;
        }

        if (explorer.DelveSite >= 0)
        {
            return "delving";
        }

        return explorer.SearchDay == Day && explorer.SearchRegion == LocationOf(person) ? "searched" : null;
    }

    /// <summary>Why the person cannot hire a guide where they stand: a life-state code, "keeper", "guided" (one rides with them already), "silver"; null when they can.</summary>
    public string? GuideObstacle(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        Explorer? explorer = ExplorerOf(person.Id);
        if (explorer is null)
        {
            return "keeper";
        }

        if (LifeStateObstacle(person) is { } state && state != "busy")
        {
            return state;
        }

        if (explorer.Guided(Day))
        {
            return "guided";
        }

        return person.Silver < GuideCost(LocationOf(person)) ? "silver" : null;
    }

    /// <summary>
    /// Why the person cannot buy the chart where they stand: a life-state code, "keeper", "chart" (no such chart for sale),
    /// "town" (no map-seller in a hamlet), "continent" (charts of other lands are sold only in harbours), "owned", "silver"; null when they can.
    /// </summary>
    public string? ChartObstacle(Character person, ContentId chart)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (ExplorerOf(person.Id) is null)
        {
            return "keeper";
        }

        if (LifeStateObstacle(person) is { } state && state != "busy")
        {
            return state;
        }

        if (!_content.TryGetItem(chart, out ItemDef? def) || def!.Chart is not { Sold: true } map)
        {
            return "chart";
        }

        int where = LocationOf(person);
        if (_regionData[where].City is null || _regionRealm[where].Development < 2)
        {
            return "town";
        }

        if (_regionData[where].Continent != map.Continent && !_regionData[where].Port)
        {
            return "continent";
        }

        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Owner == person.Id && _items[i].Def == chart)
            {
                return "owned";
            }
        }

        return person.Silver < def.Value ? "silver" : null;
    }

    /// <summary>The charts for sale where the person stands (those whose obstacle is only silver or nothing).</summary>
    public IEnumerable<ItemDef> ChartsForSale(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        foreach (ItemDef def in _itemDefList)
        {
            if (def.Chart is { Sold: true } && ChartObstacle(person, def.Id) is null or "silver" or "owned")
            {
                yield return def;
            }
        }
    }

    // ---------------------------------------------------------------- commands

    private void ExploreSite(ExploreSiteCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || ExploreObstacle(hero, command.Site) is not null)
        {
            return;
        }

        if (command.Survey && (!command.Press || command.Detour || !CanSurveyDelve(hero, command.Site))
            || command.Detour && (!command.Press || !CanDetourDelve(hero, command.Site)))
        {
            return;
        }

        Explore(hero, command.Site, command.Press, command.Survey, command.Detour);
    }

    /// <summary>The person takes the next step at the site (tests call it directly): enters, presses on a room, or walks out when <paramref name="press"/> is false.</summary>
    internal void Explore(Character hero, int siteId, bool press, bool survey = false, bool detour = false)
    {
        Explorer explorer = ExplorerFor(hero);
        Site site = _sites[siteId];
        explorer.LastSite = siteId;
        if (explorer.DelveSite == siteId)
        {
            if (!press)
            {
                EndDelve(hero, explorer, DelveOutcome.Left, keepHaul: true);
                return;
            }

            if (detour)
            {
                DailyOf(hero.Id)!.Rations -= DelveDetourRations;
                explorer.DelveRoom++;
                SetOutcome(explorer, DelveOutcome.Detour, 0, -1);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.DelveStep, site.Region, -1, -1, hero.Faction, hero.Id,
                    Value: siteId, Amount: (int)DelveOutcome.Detour));
                return;
            }

            if (survey)
            {
                DailyOf(hero.Id)!.Rations--;
            }
            DelveRoom(hero, explorer, site, survey);
            return;
        }

        if (!press)
        {
            return;
        }

        bool firstVisit = explorer.Sites[siteId] != SiteKnowledge.Visited;
        if (firstVisit)
        {
            explorer.Sites[siteId] = SiteKnowledge.Visited;
            SiteKindDef kind = KindOf(site);
            if (kind.Visit.Count > 0)
            {
                LifeRecord record = Life(hero);
                var tally = new LifeTally(hero, record.Heat);
                ApplyLife(hero, null, site.Region, kind.Visit, ref tally);
            }

            AddJournal(explorer, JournalKind.Visited, site.Region, siteId);
            if (RoomsOf(site) == 0 && kind.Id != AgeInscriptionKind)
            {
                BookFromSite(hero, site);
            }
        }

        if (RoomsOf(site) == 0)
        {
            SetOutcome(explorer, DelveOutcome.Visited, 0, -1);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.SiteVisited, site.Region, -1, -1, hero.Faction, hero.Id, Value: siteId));
            CheckFeats(hero, explorer);
            return;
        }

        explorer.DelveSite = siteId;
        explorer.DelveRoom = 0;
        explorer.DelveWounds = 0;
        explorer.HaulSilver = 0;
        explorer.HaulItems.Clear();
        SetOutcome(explorer, DelveOutcome.Entered, 0, PickRoomText(site));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.DelveStep, site.Region, -1, -1, hero.Faction, hero.Id, Value: siteId, Amount: (int)DelveOutcome.Entered));
    }

    private void SetOutcome(Explorer explorer, DelveOutcome outcome, int amount, int text)
    {
        explorer.LastOutcome = outcome;
        explorer.LastAmount = amount;
        explorer.LastRoomText = text;
    }

    private int PickRoomText(Site site)
    {
        int count = KindOf(site).RoomTexts.Count;
        return count == 0 ? -1 : _exploreRandom.NextInt(count);
    }

    /// <summary>The chance in a hundred that the person passes a test of the ability at the difficulty, helped by their company and a guide.</summary>
    public int DelveChance(Character person, Ability ability, int difficulty)
    {
        ArgumentNullException.ThrowIfNull(person);
        int score = EffectiveAbility(person, ability);
        int help = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character p = _people[i];
            if (p.IsAlive && p.Post == CharacterPost.Companion && p.Follows == person.Id)
            {
                help += p.Get(ability) / 8;
            }
        }

        score += Math.Min(20, help);
        if (ExplorerOf(person.Id) is { } explorer && explorer.Guided(Day))
        {
            score += 5;
        }

        return Math.Clamp(50 + 3 * (score - difficulty), 5, 95);
    }

    private bool DelveRoll(Character person, Ability ability, int difficulty) => _exploreRandom.NextInt(100) < DelveChance(person, ability, difficulty);

    /// <summary>Rounded chance of taking a wound on the next step of the current delve.</summary>
    public int? NextDelveWoundRisk(Character hero, int siteId, bool survey = false)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if ((uint)siteId >= (uint)_sites.Count || ExplorerOf(hero.Id) is not { } explorer || explorer.DelveSite != siteId ||
            !hero.IsAlive || LocationOf(hero) != _sites[siteId].Region)
        {
            return null;
        }

        Site site = _sites[siteId];
        SiteCategory category = KindOf(site).Category;
        int danger = DelveDifficulty(site, explorer.DelveRoom, survey);
        if (explorer.DelveRoom + 1 >= RoomsOf(site))
        {
            return HasDelveKeeper(category) ? 100 - DelveChance(hero, Ability.Valour, danger + 10) : 0;
        }

        int[] weights = DelveRoomWeights(category);
        int total = weights.Sum();
        int wounds = weights[2] * (100 - DelveChance(hero, Ability.Wisdom, danger))
            + weights[3] * (100 - DelveChance(hero, Ability.Valour, danger));
        return (wounds + total / 2) / total;
    }

    public bool CanSurveyDelve(Character hero, int siteId) =>
        DailyOf(hero.Id) is { Rations: > 0 } && NextDelveWoundRisk(hero, siteId) is int risk &&
        NextDelveWoundRisk(hero, siteId, survey: true) is int surveyed && surveyed < risk;

    public const int DelveDetourRations = 1;

    /// <summary>The visible route around the next room, while the delve still has an ordinary room ahead.</summary>
    public LocalizedText? DelveSidePassage(Character hero, int siteId)
    {
        if ((uint)siteId >= _sites.Count || ExplorerOf(hero.Id) is not { } explorer || explorer.DelveSite != siteId
            || explorer.DelveRoom + 1 >= RoomsOf(_sites[siteId]))
        {
            return null;
        }

        return KindOf(_sites[siteId]).SidePassage;
    }

    public bool CanDetourDelve(Character hero, int siteId) =>
        DailyOf(hero.Id) is { Rations: >= DelveDetourRations } && DelveSidePassage(hero, siteId) is not null;

    private int DelveDifficulty(Site site, int roomsCleared, bool survey) =>
        DangerOf(site) + roomsCleared * 4 - (survey ? 15 : 0);

    private static bool HasDelveKeeper(SiteCategory category) => category is SiteCategory.Lair or SiteCategory.Tomb or SiteCategory.Shard;

    private void DelveRoom(Character hero, Explorer explorer, Site site, bool survey)
    {
        SiteKindDef kind = KindOf(site);
        int rooms = RoomsOf(site);
        int room = explorer.DelveRoom + 1;
        int danger = DelveDifficulty(site, explorer.DelveRoom, survey);
        int text = PickRoomText(site);
        DelveOutcome outcome;
        int amount = 0;
        if (room >= rooms)
        {
            if (HasDelveKeeper(kind.Category) && !DelveRoll(hero, Ability.Valour, danger + 10))
            {
                Wound(hero, explorer, 8);
                outcome = DelveOutcome.HeartGuarded;
            }
            else
            {
                HeartReward(hero, explorer, site, kind);
                return;
            }
        }
        else
        {
            outcome = RollRoom(kind.Category);
            switch (outcome)
            {
                case DelveOutcome.Treasure:
                    amount = (kind.SilverMin + _exploreRandom.NextInt(kind.SilverMax - kind.SilverMin + 1)) * (3 + room) / 3;
                    explorer.HaulSilver += amount;
                    break;
                case DelveOutcome.Item:
                {
                    int tier = kind.ItemTierMin + _exploreRandom.NextInt(kind.ItemTierMax - kind.ItemTierMin + 1);
                    int def = DrawHaulItem(_regionData[site.Region].Culture, tier, explorer);
                    if (def < 0)
                    {
                        outcome = DelveOutcome.Treasure;
                        amount = kind.SilverMax;
                        explorer.HaulSilver += amount;
                    }
                    else
                    {
                        explorer.HaulItems.Add(def);
                        amount = def;
                    }

                    break;
                }

                case DelveOutcome.Trap:
                    if (DelveRoll(hero, Ability.Wisdom, danger))
                    {
                        outcome = DelveOutcome.TrapAvoided;
                    }
                    else
                    {
                        Wound(hero, explorer, 4);
                    }

                    break;
                case DelveOutcome.Guardian:
                    if (DelveRoll(hero, Ability.Valour, danger))
                    {
                        outcome = DelveOutcome.GuardianBeaten;
                        amount = kind.SilverMin + _exploreRandom.NextInt(kind.SilverMax - kind.SilverMin + 1);
                        explorer.HaulSilver += amount;
                        hero.Fame += 1;
                    }
                    else
                    {
                        Wound(hero, explorer, 6);
                    }

                    break;
                case DelveOutcome.Lore:
                    hero.Fame += 1;
                    AddStress(hero, -3);
                    break;
                default:
                    break;
            }

            explorer.DelveRoom = room;
        }

        SetOutcome(explorer, outcome, amount, text);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.DelveStep, site.Region, -1, -1, hero.Faction, hero.Id, Value: site.Id, Amount: (int)outcome));
        if (explorer.DelveWounds >= Explorer.MaxWounds)
        {
            EndDelve(hero, explorer, DelveOutcome.CarriedOut, keepHaul: false);
        }
    }

    // treasure, item, trap, guardian, lore, empty
    private static int[] DelveRoomWeights(SiteCategory category) => category switch
        {
            SiteCategory.Lair => new[] { 25, 10, 10, 40, 5, 10 },
            SiteCategory.Shrine or SiteCategory.Wonder => new[] { 20, 10, 15, 10, 30, 15 },
            SiteCategory.Cave => new[] { 30, 10, 30, 15, 5, 10 },
            SiteCategory.Tomb => new[] { 30, 15, 25, 20, 5, 5 },
            SiteCategory.Shard => new[] { 15, 15, 20, 25, 20, 5 },
            _ => new[] { 30, 10, 20, 20, 10, 10 },
        };

    private DelveOutcome RollRoom(SiteCategory category)
    {
        int[] weights = DelveRoomWeights(category);
        int total = 0;
        for (int i = 0; i < weights.Length; i++)
        {
            total += weights[i];
        }

        int roll = _exploreRandom.NextInt(total);
        DelveOutcome[] outcomes = { DelveOutcome.Treasure, DelveOutcome.Item, DelveOutcome.Trap, DelveOutcome.Guardian, DelveOutcome.Lore, DelveOutcome.Empty };
        for (int i = 0; i < weights.Length; i++)
        {
            if (roll < weights[i])
            {
                return outcomes[i];
            }

            roll -= weights[i];
        }

        return DelveOutcome.Empty;
    }

    /// <summary>An item of the region's culture (or a ware of none) of the tier, never a chart, legend or one carried already; its index, or -1.</summary>
    private int DrawHaulItem(ContentId culture, int tier, Explorer explorer)
    {
        var fits = new List<int>();
        for (int i = 0; i < _itemDefList.Length; i++)
        {
            ItemDef def = _itemDefList[i];
            if (def.Tier != tier || def.Unique || def.Crafted || def.Chart is not null || explorer.HaulItems.Contains(i) || def.Slot == ItemSlot.Treasure && tier >= 3)
            {
                continue;
            }

            if (def.Culture is { } origin && origin != culture)
            {
                continue;
            }

            fits.Add(i);
        }

        return fits.Count == 0 ? -1 : fits[_exploreRandom.NextInt(fits.Count)];
    }

    private void Wound(Character hero, Explorer explorer, int stress)
    {
        explorer.DelveWounds++;
        AddStress(hero, stress);
    }

    private void HeartReward(Character hero, Explorer explorer, Site site, SiteKindDef kind)
    {
        int silver = kind.SilverMax * 2 + _exploreRandom.NextInt(kind.SilverMax * 2 + 1);
        explorer.HaulSilver += silver;
        LandmarkDef? landmark = LandmarkOf(site);
        if (TakeAgeRelic(hero, site))
        {
            // The relic of a past age is the heart's treasure.
        }
        else if (landmark?.Item is { } unique && !Exists(unique) && _content.TryGetItem(unique, out ItemDef? legend))
        {
            explorer.HaulItems.Add(Array.IndexOf(_itemDefList, legend));
        }
        else
        {
            int def = DrawHaulItem(_regionData[site.Region].Culture, kind.ItemTierMax, explorer);
            if (def >= 0)
            {
                explorer.HaulItems.Add(def);
            }
        }

        hero.Fame += kind.Fame + (landmark is null ? 0 : kind.Fame);
        site.EmptiedDay = Day;
        site.EmptiedBy = hero.Id;
        explorer.Delves++;
        explorer.DelveRoom = RoomsOf(site);
        Record(hero, DeedKind.ClearedSite, site.Id);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SiteCleared, site.Region, -1, -1, hero.Faction, hero.Id, Value: site.Id, Amount: explorer.HaulSilver));
        EndDelve(hero, explorer, DelveOutcome.Heart, keepHaul: true);
        CheckFeats(hero, explorer);
    }

    private void EndDelve(Character hero, Explorer explorer, DelveOutcome outcome, bool keepHaul)
    {
        int siteId = explorer.DelveSite;
        if (siteId < 0)
        {
            return;
        }

        Site site = _sites[siteId];
        int silver = explorer.HaulSilver;
        if (keepHaul)
        {
            hero.Silver += silver;
            for (int i = 0; i < explorer.HaulItems.Count; i++)
            {
                Item item = Forge(_itemDefList[explorer.HaulItems[i]], hero);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.ItemFound, site.Region, -1, -1, hero.Faction, hero.Id, Value: explorer.HaulItems[i], Amount: item.Id));
            }
        }
        else
        {
            silver /= 2;
            hero.Silver += silver;
            AddStress(hero, 12);
            hero.Fame = Math.Max(0, hero.Fame - 1);
        }

        if (outcome == DelveOutcome.Heart)
        {
            AddJournal(explorer, JournalKind.Cleared, site.Region, siteId, silver);
            BookFromSite(hero, site);
        }
        else if (outcome == DelveOutcome.CarriedOut)
        {
            AddJournal(explorer, JournalKind.Fled, site.Region, siteId, silver);
        }

        explorer.DelveSite = -1;
        explorer.HaulSilver = 0;
        explorer.HaulItems.Clear();
        explorer.DelveWounds = 0;
        SetOutcome(explorer, outcome, silver, -1);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.DelveStep, site.Region, -1, -1, hero.Faction, hero.Id, Value: siteId, Amount: (int)outcome));
    }

    private void SearchRegion(SearchRegionCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || SearchObstacle(hero) is not null)
        {
            return;
        }

        RecordTideSurvey(hero);
        Search(hero);
    }

    /// <summary>The person spends some hours combing the region for what is hidden (tests call it directly); returns how many sites came to light.</summary>
    internal int Search(Character hero)
    {
        Explorer explorer = ExplorerFor(hero);
        int where = LocationOf(hero);
        explorer.SearchDay = Day;
        explorer.SearchRegion = where;
        LifeRecord record = Life(hero);
        record.BusyUntil = Math.Max(record.BusyUntil, Tick) + SearchHours * TicksPerHour;
        int chance = Math.Min(95, 30 + EffectiveAbility(hero, Ability.Wisdom) / 2 + (explorer.Guided(Day) ? 40 : 0));
        int found = 0;
        int[] sites = _sitesIn[where];
        for (int i = 0; i < sites.Length; i++)
        {
            Site site = _sites[sites[i]];
            if (explorer.Sites[site.Id] < SiteKnowledge.Found && _exploreRandom.NextInt(100) < chance)
            {
                FindSite(hero, explorer, site);
                found++;
            }
        }

        if (_exploreRandom.NextInt(3) == 0)
        {
            RevealNear(hero, where, 1);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Searched, where, -1, -1, hero.Faction, hero.Id, Amount: found));
        CheckFeats(hero, explorer);
        return found;
    }

    private void HireGuide(HireGuideCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || GuideObstacle(hero) is not null)
        {
            return;
        }

        Explorer explorer = ExplorerFor(hero);
        int where = LocationOf(hero);
        int cost = GuideCost(where);
        hero.Silver -= cost;
        explorer.GuideUntil = Day + GuideDays;
        AddJournal(explorer, JournalKind.Guide, where, -1, cost);
        ChartAround(hero, where, 2);
        RevealNear(hero, where, 1);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.GuideHired, where, -1, -1, hero.Faction, hero.Id, Amount: cost));
    }

    private void BuyChart(BuyChartCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || ChartObstacle(hero, command.Chart) is not null || !_content.TryGetItem(command.Chart, out ItemDef? def))
        {
            return;
        }

        hero.Silver -= def!.Value;
        Item item = Forge(def, hero);
        StudyChart(hero, ExplorerFor(hero), item);
        CheckFeats(hero, ExplorerFor(hero));
    }

    private void MarkMap(MarkMapCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || ExplorerOf(hero.Id) is not { } explorer || command.Region < 0 || command.Region >= _regions.Length)
        {
            return;
        }

        int at = explorer.Notes.FindIndex(n => n.Region == command.Region);
        if (command.Mark == MapMark.None)
        {
            if (at >= 0)
            {
                explorer.Notes.RemoveAt(at);
            }

            return;
        }

        string note = (command.Note ?? string.Empty).Trim();
        if (note.Length > Explorer.MaxNoteLength)
        {
            note = note[..Explorer.MaxNoteLength];
        }

        var mark = new MapNote(command.Region, command.Mark, note);
        if (at >= 0)
        {
            explorer.Notes[at] = mark;
            return;
        }

        if (explorer.Notes.Count >= Explorer.MaxNotes)
        {
            return;
        }

        int insert = 0;
        while (insert < explorer.Notes.Count && explorer.Notes[insert].Region < command.Region)
        {
            insert++;
        }

        explorer.Notes.Insert(insert, mark);
    }

    /// <summary>The ticks a guided lone rider saves on open country: a third.</summary>
    private int GuidedTravelTicks(Character hero, int from, int to, int ticks, int day)
    {
        if (ExplorerOf(hero.Id) is { } explorer && explorer.Guided(day) && !_sea[from] && !_sea[to] && !IsRoad(from, to))
        {
            return Math.Max(TicksPerHour, ticks * 2 / 3);
        }

        return ticks;
    }

    // ---------------------------------------------------------------- requirements of the town life

    private string? _arrivalGround;

    private string? ExploreRequireObstacle(LifeRequire requires, int where)
    {
        if (requires.Seasons.Count > 0 && (CurrentSeason is not { } season || !requires.Seasons.Contains(season.Id)))
        {
            return "season";
        }

        if (requires.Continents.Count > 0 && (_regionData[where].Continent is not { } continent || !requires.Continents.Contains(continent)))
        {
            return "continent";
        }

        if (requires.Ground is { } ground && _arrivalGround != ground)
        {
            return "ground";
        }

        if (requires.HourFrom is { } from && requires.HourTo is { } to)
        {
            int hour = HourOfDay;
            bool inside = from <= to ? hour >= from && hour <= to : hour >= from || hour <= to;
            if (!inside)
            {
                return "hour";
            }
        }

        return null;
    }

    // ---------------------------------------------------------------- hash and snapshot

    private void WriteExploreHash(StateHasher hasher)
    {
        WriteAgesHash(hasher);
        RandomState state = _exploreRandom.State;
        hasher.Add(state.S0);
        hasher.Add(state.S1);
        hasher.Add(state.S2);
        hasher.Add(state.S3);
        hasher.Add(_sites.Count);
        for (int i = 0; i < _sites.Count; i++)
        {
            hasher.Add(_sites[i].EmptiedDay);
            hasher.Add(_sites[i].EmptiedBy);
            hasher.Add(_sites[i].FirstFoundBy);
        }

        hasher.Add(_explorers.Count);
        for (int e = 0; e < _explorers.Count; e++)
        {
            Explorer x = _explorers[e];
            hasher.Add(x.Person);
            for (int r = 0; r < x.Regions.Length; r++)
            {
                hasher.Add((byte)x.Regions[r]);
            }

            for (int s = 0; s < x.Sites.Length; s++)
            {
                hasher.Add((byte)x.Sites[s]);
            }

            hasher.Add(x.Journal.Count);
            foreach (JournalEntry j in x.Journal)
            {
                hasher.Add(j.Day);
                hasher.Add((byte)j.Kind);
                hasher.Add(j.Region);
                hasher.Add(j.Site);
                hasher.Add(j.Value);
            }

            AddList(hasher, x.Feats);
            AddList(hasher, x.Charts);
            AddList(hasher, x.Continents);
            AddList(hasher, x.HaulItems);
            hasher.Add(x.Notes.Count);
            foreach (MapNote note in x.Notes)
            {
                hasher.Add(note.Region);
                hasher.Add((byte)note.Mark);
                hasher.Add(note.Note);
            }

            hasher.Add(x.LastRegion);
            hasher.Add(x.GuideUntil);
            hasher.Add(x.Voyages);
            hasher.Add(x.Delves);
            hasher.Add(x.SearchDay);
            hasher.Add(x.SearchRegion);
            hasher.Add(x.DelveSite);
            hasher.Add(x.DelveRoom);
            hasher.Add(x.DelveWounds);
            hasher.Add(x.HaulSilver);
            hasher.Add((byte)x.LastOutcome);
            hasher.Add(x.LastAmount);
            hasher.Add(x.LastRoomText);
            hasher.Add(x.LastSite);
        }

        static void AddList(StateHasher hasher, List<int> list)
        {
            hasher.Add(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                hasher.Add(list[i]);
            }
        }
    }

    private void SaveExplore(SimWriter writer)
    {
        RandomState state = _exploreRandom.State;
        writer.WriteUInt64(state.S0);
        writer.WriteUInt64(state.S1);
        writer.WriteUInt64(state.S2);
        writer.WriteUInt64(state.S3);
        SaveAges(writer);
        writer.WriteInt32(_sites.Count);
        for (int i = 0; i < _sites.Count; i++)
        {
            writer.WriteInt32(_sites[i].EmptiedDay);
            writer.WriteInt32(_sites[i].EmptiedBy);
            writer.WriteInt32(_sites[i].FirstFoundBy);
        }

        writer.WriteInt32(_explorers.Count);
        foreach (Explorer x in _explorers)
        {
            writer.WriteInt32(x.Person);
            for (int r = 0; r < x.Regions.Length; r++)
            {
                writer.WriteByte((byte)x.Regions[r]);
            }

            for (int s = 0; s < x.Sites.Length; s++)
            {
                writer.WriteByte((byte)x.Sites[s]);
            }

            writer.WriteInt32(x.Journal.Count);
            foreach (JournalEntry j in x.Journal)
            {
                writer.WriteInt32(j.Day);
                writer.WriteByte((byte)j.Kind);
                writer.WriteInt32(j.Region);
                writer.WriteInt32(j.Site);
                writer.WriteInt32(j.Value);
            }

            WriteList(writer, x.Feats);
            WriteList(writer, x.Charts);
            WriteList(writer, x.Continents);
            WriteList(writer, x.HaulItems);
            writer.WriteInt32(x.Notes.Count);
            foreach (MapNote note in x.Notes)
            {
                writer.WriteInt32(note.Region);
                writer.WriteByte((byte)note.Mark);
                writer.WriteString(note.Note);
            }

            writer.WriteInt32(x.LastRegion);
            writer.WriteInt32(x.GuideUntil);
            writer.WriteInt32(x.Voyages);
            writer.WriteInt32(x.Delves);
            writer.WriteInt32(x.SearchDay);
            writer.WriteInt32(x.SearchRegion);
            writer.WriteInt32(x.DelveSite);
            writer.WriteInt32(x.DelveRoom);
            writer.WriteInt32(x.DelveWounds);
            writer.WriteInt32(x.HaulSilver);
            writer.WriteByte((byte)x.LastOutcome);
            writer.WriteInt32(x.LastAmount);
            writer.WriteInt32(x.LastRoomText);
            writer.WriteInt32(x.LastSite);
        }

        static void WriteList(SimWriter writer, List<int> list)
        {
            writer.WriteInt32(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                writer.WriteInt32(list[i]);
            }
        }
    }

    private void LoadExplore(SimReader reader)
    {
        _exploreRandom = DeterministicRandom.FromState(new RandomState(reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64()));
        LoadAges(reader);
        int sites = reader.ReadInt32();
        if (sites != _sites.Count)
        {
            throw new InvalidDataException($"Snapshot has {sites} sites, this world has {_sites.Count}.");
        }

        for (int i = 0; i < sites; i++)
        {
            _sites[i].EmptiedDay = reader.ReadInt32();
            _sites[i].EmptiedBy = reader.ReadInt32();
            _sites[i].FirstFoundBy = reader.ReadInt32();
        }

        _explorers.Clear();
        int count = reader.ReadInt32();
        for (int e = 0; e < count; e++)
        {
            var x = new Explorer(reader.ReadInt32(), _regions.Length, _sites.Count);
            for (int r = 0; r < x.Regions.Length; r++)
            {
                x.Regions[r] = (RegionKnowledge)reader.ReadByte();
            }

            for (int s = 0; s < x.Sites.Length; s++)
            {
                x.Sites[s] = (SiteKnowledge)reader.ReadByte();
            }

            int journal = reader.ReadInt32();
            for (int j = 0; j < journal; j++)
            {
                x.AppendJournal(new JournalEntry(reader.ReadInt32(), (JournalKind)reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
            }

            ReadList(reader, x.Feats);
            ReadList(reader, x.Charts);
            ReadList(reader, x.Continents);
            ReadList(reader, x.HaulItems);
            int notes = reader.ReadInt32();
            for (int n = 0; n < notes; n++)
            {
                x.Notes.Add(new MapNote(reader.ReadInt32(), (MapMark)reader.ReadByte(), reader.ReadString()));
            }

            x.LastRegion = reader.ReadInt32();
            x.GuideUntil = reader.ReadInt32();
            x.Voyages = reader.ReadInt32();
            x.Delves = reader.ReadInt32();
            x.SearchDay = reader.ReadInt32();
            x.SearchRegion = reader.ReadInt32();
            x.DelveSite = reader.ReadInt32();
            x.DelveRoom = reader.ReadInt32();
            x.DelveWounds = reader.ReadInt32();
            x.HaulSilver = reader.ReadInt32();
            x.LastOutcome = (DelveOutcome)reader.ReadByte();
            x.LastAmount = reader.ReadInt32();
            x.LastRoomText = reader.ReadInt32();
            x.LastSite = reader.ReadInt32();
            _explorers.Add(x);
        }

        static void ReadList(SimReader reader, List<int> list)
        {
            list.Clear();
            int n = reader.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                list.Add(reader.ReadInt32());
            }
        }
    }
}
