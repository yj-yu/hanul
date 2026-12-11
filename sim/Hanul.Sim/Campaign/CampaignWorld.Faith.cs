using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Faith (신앙), prestige and piety. Every person keeps a faith (their culture's unless they changed it) and gathers
/// piety (신앙심), spent on great rites, pilgrimages, holy wars, atonement and conversion; piety and renown (명성) each
/// rise through six levels that move the estates and the crown's authority. Every region keeps a faith too: one of
/// another faith than its holder's costs order by how far the two stand apart, and the court's priests win such regions
/// over one at a time. Each faith has a fervour that drifts with its holy sites and its tenets; a cold faith breaks into
/// heresy. A faith with a head has someone to excommunicate the sinful and the unruly. Its tenets act on every court
/// that keeps it, and a holy war is a claim war a court may wage, for piety, over its faith's holy sites or its faithful.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between the steps of piety, loyalty and courtly conversion.</summary>
    public const int FaithTick = 10;

    /// <summary>Days between the steps of fervour, heresy and the heads of faith.</summary>
    public const int FaithMonth = 30;

    public const int StartFervor = 60;

    public const int MaxFervor = 100;

    /// <summary>Conversion progress at which a region takes its holder's faith.</summary>
    public const int ConvertAt = 600;

    /// <summary>Piety a holy war costs before its tenets bend it.</summary>
    public const int HolyWarPiety = 150;

    /// <summary>Silver a great rite costs, the piety it gives and the days before the next.</summary>
    public const int RiteSilver = 150;

    public const int RitePiety = 40;

    public const int RiteCooldown = 48;

    /// <summary>Days a ruler is away on pilgrimage, the silver it costs and the piety it brings before tenets and doctrine.</summary>
    public const int PilgrimageDays = 24;

    public const int PilgrimageSilver = 50;

    public const int PilgrimagePiety = 60;
    public const int PilgrimageFame = 10;
    public const int PilgrimageStressRelief = 20;

    /// <summary>Piety and silver that buy an excommunicated ruler back into the faith.</summary>
    public const int AtonePiety = 100;

    public const int AtoneSilver = 200;

    /// <summary>A facet of piety this high marks a zealot; this low, a person easily turned.</summary>
    public const int ZealousFacet = 40;

    public const int PliantFacet = 20;

    /// <summary>Piety at which each level begins: lapsed, dutiful, faithful, devout, saintly, a living saint.</summary>
    public static readonly int[] PietyLevels = { 0, 50, 150, 350, 700, 1400 };

    /// <summary>Renown (fame) at which each level begins: unknown, noted, respected, renowned, illustrious, legendary.</summary>
    public static readonly int[] RenownLevels = { 0, 40, 100, 200, 400, 800 };

    /// <summary>Order lost in a region of another faith, by how far the two faiths stand apart.</summary>
    private static readonly int[] FaithUnrest = { 0, -2, -5, -9 };

    private const ulong FaithStream = 0xF41_7B00_C0DE_5EEDUL;

    private FaithDef[] _faithDefs = Array.Empty<FaithDef>();
    private TenetDef[][] _faithTenets = Array.Empty<TenetDef[]>();
    private int[][] _holySites = Array.Empty<int[]>();
    private int[][] _pilgrimageSites = Array.Empty<int[]>();
    private int[] _faithFamily = Array.Empty<int>();
    private ContentId?[] _familyMyths = Array.Empty<ContentId?>();
    private ContentId?[] _familyBreakings = Array.Empty<ContentId?>();
    private int[] _faithParent = Array.Empty<int>();
    private int[] _faithHeresy = Array.Empty<int>();
    private readonly Dictionary<ContentId, int> _faithIndex = new();
    private readonly Dictionary<ContentId, int> _cultureFaith = new();

    private int[] _regionFaith = Array.Empty<int>();
    private int[] _conversion = Array.Empty<int>();
    private int[] _fervor = Array.Empty<int>();
    private int[] _faithHead = Array.Empty<int>();
    private int[] _lastRite = Array.Empty<int>();

    /// <summary>Per person by id: their faith index, or -1 for their culture's.</summary>
    private readonly List<int> _personFaith = new();

    private readonly List<int> _piety = new();

    private readonly List<int> _lastPilgrimage = new();

    /// <summary>Excommunicated people, in ascending id order.</summary>
    private readonly List<int> _excommunicated = new();

    private readonly List<Pilgrimage> _pilgrimages = new();

    public IReadOnlyList<FaithDef> FaithList => _faithDefs;

    public IReadOnlyList<Pilgrimage> Pilgrimages => _pilgrimages;

    public int FaithIndexOf(ContentId id) => _faithIndex.TryGetValue(id, out int i) ? i : -1;

    public IReadOnlyList<TenetDef> TenetsOf(int faith) => _faithTenets[faith];

    /// <summary>Holy sites of a faith that lie in this world, as region indices, first the seat of a temporal head.</summary>
    public IReadOnlyList<int> HolySitesOf(int faith) => _holySites[faith];

    /// <summary>Destinations open to a hero's personal rite, including witnessed and inherited guest shrines.</summary>
    public IReadOnlyList<int> PilgrimageSitesOf(int faith)
    {
        int[] permanent = _pilgrimageSites[faith];
        List<int>? sites = null;
        foreach (GuestShrine shrine in SagaGuestShrinesOf(faith))
        {
            if (!permanent.Contains(shrine.Site) && sites?.Contains(shrine.Site) != true && GuestShrineIsOpen(shrine))
            {
                (sites ??= new List<int>(permanent)).Add(shrine.Site);
            }
        }

        return sites is null ? permanent : sites;
    }

    private readonly record struct GuestShrine(int Site, int Origin, int Outcome, ContentId Charter, bool CourtCharter);

    private Dictionary<int, List<GuestShrine>>? _sagaGuestShrines;

    private IReadOnlyList<GuestShrine> SagaGuestShrinesOf(int faith)
    {
        _sagaGuestShrines ??= IndexSagaGuestShrines();
        return _sagaGuestShrines.TryGetValue(faith, out List<GuestShrine>? permits) ? permits : Array.Empty<GuestShrine>();
    }

    private bool GuestShrineIsOpen(GuestShrine shrine)
    {
        int owner = _regions[shrine.Origin].Owner;
        if (shrine.CourtCharter && (!ValidFaction(owner) || _factions[owner].Culture != _regionData[shrine.Origin].Culture))
        {
            return false;
        }

        return CurrentRegionalSagaOutcome(shrine.Charter, shrine.Origin, Day + 1) is { } current
            ? current.Beat == shrine.Outcome
            : HasRegionalLegacyOutcome(_regionData[shrine.Origin].Id, _beatDefs[shrine.Outcome].Id);
    }

    private Dictionary<int, List<GuestShrine>> IndexSagaGuestShrines()
    {
        var byFaith = new Dictionary<int, List<GuestShrine>>();
        for (int outcome = 0; outcome < _beatDefs.Length; outcome++)
        {
            SagaBeatDef beat = _beatDefs[outcome];
            if (beat.AnnalsEcho is not { GuestShrineFaiths: { } faiths } echo
                || beat.CharterSite is not { } shrineSite || !_regionIndex.TryGetValue(shrineSite, out int site))
            {
                continue;
            }

            SagaBeatDef charter = _beatDefs[BeatIndex(echo.Beat)];
            if (charter.CharterSite is not { } charterSite || !_regionIndex.TryGetValue(charterSite, out int origin))
            {
                continue;
            }

            var shrine = new GuestShrine(site, origin, outcome, echo.Beat, charter.Scope == SagaScope.Court);
            foreach (ContentId id in faiths)
            {
                int faith = FaithIndexOf(id);
                if (!byFaith.TryGetValue(faith, out List<GuestShrine>? permits))
                {
                    byFaith.Add(faith, permits = new List<GuestShrine>());
                }

                permits.Add(shrine);
            }
        }

        return byFaith;
    }

    public int FervorOf(int faith) => _fervor[faith];

    /// <summary>The head of a faith, or -1.</summary>
    public int HeadOfFaith(int faith) =>
        faith >= 0 && faith < _faithHead.Length && _faithHead[faith] >= 0 && CharacterById(_faithHead[faith]) is { IsAlive: true } head && FaithOf(head) == faith
            ? _faithHead[faith] : -1;

    /// <summary>The faith of a region, or -1 for a world without faiths.</summary>
    public int FaithOfRegion(int region) => region >= 0 && region < _regionFaith.Length ? _regionFaith[region] : -1;

    public int ConversionOf(int region) => region >= 0 && region < _conversion.Length ? _conversion[region] : 0;

    public int LastRiteOf(int faction) => ValidFaction(faction) && faction < _lastRite.Length ? _lastRite[faction] : int.MinValue / 2;

    /// <summary>The faith index a culture starts in, or -1.</summary>
    public int FaithOfCulture(ContentId culture) => _cultureFaith.TryGetValue(culture, out int f) ? f : -1;

    /// <summary>The faith a person keeps, or -1 for a world without faiths.</summary>
    public int FaithOf(Character person)
    {
        if (_faithDefs.Length == 0)
        {
            return -1;
        }

        int stored = person.Id < _personFaith.Count ? _personFaith[person.Id] : -1;
        return stored >= 0 ? stored : FaithOfCulture(person.Culture);
    }

    /// <summary>The faith of a court: its ruler's, or its culture's while the seat stands empty.</summary>
    public int FaithOfFaction(int faction)
    {
        if (!ValidFaction(faction) || _faithDefs.Length == 0)
        {
            return -1;
        }

        return RulerOf(faction) is { } ruler ? FaithOf(ruler) : FaithOfCulture(_factions[faction].Culture);
    }

    public int PietyOf(Character person) => person.Id < _piety.Count ? _piety[person.Id] : 0;

    public static int PietyLevelOf(int piety) => LevelOf(PietyLevels, piety);

    public int PietyLevelOf(Character person) => PietyLevelOf(PietyOf(person));

    public static int RenownLevelOf(int fame) => LevelOf(RenownLevels, fame);

    public int RenownLevelOf(Character person) => RenownLevelOf(person.Fame);

    public bool IsExcommunicated(Character person) => _excommunicated.BinarySearch(person.Id) >= 0;

    public Pilgrimage? PilgrimageOf(Character person)
    {
        for (int i = 0; i < _pilgrimages.Count; i++)
        {
            if (_pilgrimages[i].Person == person.Id)
            {
                return _pilgrimages[i];
            }
        }

        return null;
    }

    public bool IsHeadOfFaith(Character person)
    {
        int faith = FaithOf(person);
        return faith >= 0 && HeadOfFaith(faith) == person.Id;
    }

    private static int LevelOf(int[] levels, int value)
    {
        int level = 0;
        while (level + 1 < levels.Length && value >= levels[level + 1])
        {
            level++;
        }

        return level;
    }

    /// <summary>
    /// How far faith <paramref name="other"/> stands from <paramref name="viewer"/>, as the viewer sees it: 0 one faith,
    /// 1 astray (the same family), 2 heathen (another family, or a heresy and the faith it broke from), 3 abhorrent (a
    /// hidden faith, either way); a pluralist viewer sees one step softer, a zealous one a step harder.
    /// </summary>
    public int HostilityOf(int viewer, int other)
    {
        if (viewer < 0 || other < 0 || viewer == other)
        {
            return 0;
        }

        FaithDef v = _faithDefs[viewer];
        if (v.Secret || _faithDefs[other].Secret)
        {
            return 3;
        }

        int h = _faithParent[viewer] == other || _faithParent[other] == viewer ? 2 : _faithFamily[viewer] == _faithFamily[other] ? 1 : 2;
        h += v.Stance switch
        {
            FaithStance.Pluralist => -1,
            FaithStance.Zealous => 1,
            _ => 0,
        };
        return Math.Clamp(h, 1, 3);
    }

    // ---------------------------------------------------------------- setup

    private void InitFaith()
    {
        _faithDefs = _content.Faiths.OrderBy(f => f.Order).ThenBy(f => f.Id).ToArray();
        _faithIndex.Clear();
        _cultureFaith.Clear();
        var families = _content.FaithFamilies.OrderBy(f => f.Order).ThenBy(f => f.Id).Select(f => f.Id).ToList();
        _familyMyths = _content.FaithFamilies.OrderBy(f => f.Order).ThenBy(f => f.Id).Select(f => f.Myth).ToArray();
        _familyBreakings = _content.FaithFamilies.OrderBy(f => f.Order).ThenBy(f => f.Id).Select(f => f.Breaking).ToArray();
        _faithTenets = new TenetDef[_faithDefs.Length][];
        _holySites = new int[_faithDefs.Length][];
        _pilgrimageSites = new int[_faithDefs.Length][];
        _faithFamily = new int[_faithDefs.Length];
        _faithParent = new int[_faithDefs.Length];
        _faithHeresy = new int[_faithDefs.Length];
        for (int f = 0; f < _faithDefs.Length; f++)
        {
            _faithIndex[_faithDefs[f].Id] = f;
        }

        for (int f = 0; f < _faithDefs.Length; f++)
        {
            FaithDef def = _faithDefs[f];
            _faithTenets[f] = def.Tenets.Select(_content.GetTenet).ToArray();
            _faithFamily[f] = families.IndexOf(def.Family);
            _faithParent[f] = def.HeresyOf is { } parent ? _faithIndex[parent] : -1;
            _faithHeresy[f] = -1;
            var sites = new List<int>();
            foreach (ContentId site in def.HolySites)
            {
                if (TryGetRegionIndex(site, out int r) && !_sea[r])
                {
                    sites.Add(r);
                }
            }

            _holySites[f] = sites.ToArray();
            foreach (ContentId guest in def.GuestShrines)
            {
                if (TryGetRegionIndex(guest, out int r) && !_sea[r])
                {
                    sites.Add(r);
                }
            }

            _pilgrimageSites[f] = sites.Count == _holySites[f].Length ? _holySites[f] : sites.ToArray();
            foreach (ContentId culture in def.StartCultures)
            {
                _cultureFaith[culture] = f;
            }
        }

        for (int f = 0; f < _faithDefs.Length; f++)
        {
            if (_faithParent[f] >= 0 && _faithHeresy[_faithParent[f]] < 0)
            {
                _faithHeresy[_faithParent[f]] = f;
            }
        }

        _regionFaith = new int[_regions.Length];
        _conversion = new int[_regions.Length];
        for (int r = 0; r < _regions.Length; r++)
        {
            _regionFaith[r] = _sea[r] ? -1 : FaithOfCulture(_regionData[r].Culture);
        }

        _fervor = new int[_faithDefs.Length];
        Array.Fill(_fervor, StartFervor);
        _faithHead = new int[_faithDefs.Length];
        Array.Fill(_faithHead, -1);
        _lastRite = new int[_factions.Length];
        Array.Fill(_lastRite, int.MinValue / 2);
        _personFaith.Clear();
        _piety.Clear();
        _lastPilgrimage.Clear();
        _excommunicated.Clear();
        _pilgrimages.Clear();
        if (_faithDefs.Length == 0)
        {
            return;
        }

        // A court's people start in its ruler's faith when the ruler's culture keeps one; everyone starts with the
        // piety their nature and post would have gathered.
        EnsureFaithRecords();
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive)
            {
                continue;
            }

            int zeal = PietyFacet(person);
            int piety = Math.Max(0, 20 + zeal / 2) + (person.HasTrait(CharacterTrait.Pious) ? 40 : 0);
            if (person.Post == CharacterPost.Ruler)
            {
                piety += 60;
            }

            _piety[i] = piety;
        }

        for (int f = 0; f < _faithDefs.Length; f++)
        {
            ChooseHead(f);
        }
    }

    private void EnsureFaithRecords()
    {
        while (_personFaith.Count < _people.Count)
        {
            _personFaith.Add(-1);
            _piety.Add(0);
            _lastPilgrimage.Add(int.MinValue / 2);
        }
    }

    /// <summary>A newborn keeps their father's faith (their mother's when the father is unknown).</summary>
    private void InheritFaith(Character child, Character? father, Character? mother)
    {
        if (_faithDefs.Length == 0)
        {
            return;
        }

        EnsureFaithRecords();
        Character? parent = father ?? mother;
        if (parent is not null)
        {
            int faith = FaithOf(parent);
            if (faith != FaithOfCulture(child.Culture) && !_faithDefs[faith].Secret)
            {
                _personFaith[child.Id] = faith;
            }
        }
    }

    private int PietyFacet(Character person) => SoulOf(person.Id) is { Tempered: true } soul ? soul.FacetOf(Facet.Piety) : 0;

    private void SetFaith(Character person, int faith)
    {
        EnsureFaithRecords();
        int old = FaithOf(person);
        _personFaith[person.Id] = faith == FaithOfCulture(person.Culture) ? -1 : faith;
        if (old >= 0 && old != faith && old < _faithHead.Length && _faithHead[old] == person.Id)
        {
            _faithHead[old] = -1;
        }
    }

    internal void AddPiety(Character? person, int amount)
    {
        if (person is null || _faithDefs.Length == 0 || amount == 0)
        {
            return;
        }

        EnsureFaithRecords();
        _piety[person.Id] = Math.Max(0, _piety[person.Id] + amount);
    }

    // ---------------------------------------------------------------- what faith adds to the realm

    /// <summary>What the court's faith adds to a realm stat: the tenets it keeps.</summary>
    private int FaithStat(int faction, RealmStat stat)
    {
        int faith = FaithOfFaction(faction);
        if (faith < 0)
        {
            return 0;
        }

        int sum = 0;
        TenetDef[] tenets = _faithTenets[faith];
        for (int t = 0; t < tenets.Length; t++)
        {
            for (int k = 0; k < tenets[t].Effects.Count; k++)
            {
                if (tenets[t].Effects[k].Stat == stat)
                {
                    sum += tenets[t].Effects[k].Value;
                }
            }
        }

        return sum;
    }

    /// <summary>Order the region's faith gives or costs under its holder: unrest by how far the faiths stand apart, eased by tolerance; joy at a holy site in faithful hands.</summary>
    private int FaithOrder(int region)
    {
        int owner = _regions[region].Owner;
        int held = FaithOfRegion(region);
        if (owner < 0 || held < 0)
        {
            return 0;
        }

        int faith = FaithOfFaction(owner);
        int order = FaithUnrest[HostilityOf(faith, held)] * (100 - Math.Clamp(RealmStatOf(owner, RealmStat.Tolerance), 0, 90)) / 100;
        if (held == faith && Array.IndexOf(_holySites[faith], region) >= 0)
        {
            order += 3;
        }

        if (held == faith && RulerOf(owner) is { } ruler && IsExcommunicated(ruler))
        {
            order -= 3;
        }

        return order;
    }

    /// <summary>Authority the ruler's standing adds a day: one at the fourth level of piety and of renown, and one less while away on pilgrimage.</summary>
    private int FaithAuthority(int faction)
    {
        if (_faithDefs.Length == 0 || RulerOf(faction) is not { } ruler)
        {
            return 0;
        }

        int gain = (PietyLevelOf(ruler) >= 3 ? 1 : 0) + (RenownLevelOf(ruler) >= 3 ? 1 : 0);
        return PilgrimageOf(ruler) is not null ? gain - 1 : gain;
    }

    /// <summary>
    /// How much the crown's faith pleases an estate that minds it (per point of the estate's piety weight, a quarter):
    /// holy sites held, the ruler's virtues and sins, the share of the land that keeps the crown's faith, and
    /// excommunication.
    /// </summary>
    public int FaithStandingOf(int faction)
    {
        if (RulerOf(faction) is not { } ruler || _faithDefs.Length == 0)
        {
            return 0;
        }

        int faith = FaithOf(ruler);
        FaithDef def = _faithDefs[faith];
        int standing = 0;
        for (int i = 0; i < _holySites[faith].Length; i++)
        {
            if (_regions[_holySites[faith][i]].Owner == faction)
            {
                standing += 4;
            }
        }

        for (int i = 0; i < def.Virtues.Count; i++)
        {
            standing += ruler.HasTrait(def.Virtues[i]) ? 6 : 0;
        }

        for (int i = 0; i < def.Sins.Count; i++)
        {
            standing -= ruler.HasTrait(def.Sins[i]) ? 6 : 0;
        }

        int held = 0;
        int faithful = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == faction)
            {
                held++;
                faithful += _regionFaith[r] == faith ? 1 : 0;
            }
        }

        if (held > 0)
        {
            standing += (faithful * 100 / held - 70) / 5;
        }

        if (IsExcommunicated(ruler))
        {
            standing -= 40;
        }

        return standing;
    }

    /// <summary>The estate approval the ruler's piety and the crown's faith give (for estates with a piety weight).</summary>
    private int BlocFaith(int faction, BlocDef def)
    {
        if (def.Piety == 0 || RulerOf(faction) is not { } ruler || _faithDefs.Length == 0)
        {
            return 0;
        }

        return def.Piety * (PietyLevelOf(ruler) - 1) + FaithStandingOf(faction) * def.Piety / 4;
    }

    private int BlocRenown(int faction, BlocDef def) =>
        def.Renown == 0 || RulerOf(faction) is not { } ruler ? 0 : def.Renown * (RenownLevelOf(ruler) - 1);

    /// <summary>Piety a person gathers each faith tick: their zeal and virtues, and for a ruler the realm's rites, holy sites and headship.</summary>
    public int PietyPerTick(Character person)
    {
        int faith = FaithOf(person);
        if (faith < 0)
        {
            return 0;
        }

        FaithDef def = _faithDefs[faith];
        int gain = Math.Max(0, PietyFacet(person)) / 25 + (person.HasTrait(CharacterTrait.Pious) ? 2 : 0);
        for (int i = 0; i < def.Virtues.Count; i++)
        {
            gain += person.HasTrait(def.Virtues[i]) ? 1 : 0;
        }

        for (int i = 0; i < def.Sins.Count; i++)
        {
            gain -= person.HasTrait(def.Sins[i]) ? 1 : 0;
        }

        if (person.Post == CharacterPost.Ruler && ValidFaction(person.Faction))
        {
            gain += 1 + RealmStatOf(person.Faction, RealmStat.Piety) + (def.Clergy == ClergyRule.Lay ? 1 : 0);
            for (int i = 0; i < _holySites[faith].Length; i++)
            {
                gain += _regions[_holySites[faith][i]].Owner == person.Faction ? 1 : 0;
            }
        }

        if (_faithHead[faith] == person.Id)
        {
            gain += 3;
        }

        if (gain > 0 && IsExcommunicated(person))
        {
            gain /= 2;
        }

        return gain;
    }

    /// <summary>Conversion progress a day the court's priests make in the region they are working on.</summary>
    public int ConversionPerDay(int faction)
    {
        int faith = FaithOfFaction(faction);
        if (faith < 0)
        {
            return 0;
        }

        int pace = RealmStatOf(faction, RealmStat.Conversion);
        if (_faithDefs[faith].Clergy == ClergyRule.Devoted)
        {
            pace += pace / 4;
        }

        return Math.Max(0, pace);
    }

    /// <summary>The held region of another faith the court's priests work on next: one beside the faithful first, then the lowest index; -1 for none.</summary>
    public int ConversionTargetOf(int faction)
    {
        int faith = FaithOfFaction(faction);
        if (faith < 0)
        {
            return -1;
        }

        int best = -1;
        int bestScore = int.MinValue;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner != faction || _regionFaith[r] == faith || _regionFaith[r] < 0)
            {
                continue;
            }

            int score = _conversion[r] / 10 + (FaithOfCulture(_regionData[r].Culture) == _regionFaith[r] ? 0 : 20);
            IReadOnlyList<RegionLink> links = _regionData[r].Neighbours;
            for (int i = 0; i < links.Count; i++)
            {
                if (TryGetRegionIndex(links[i].Region, out int n) && _regionFaith[n] == faith)
                {
                    score += 30;
                    break;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = r;
            }
        }

        return best;
    }

    /// <summary>Percent of the court's land that keeps another faith than the crown's.</summary>
    public int OtherFaithShare(int faction)
    {
        int faith = FaithOfFaction(faction);
        int held = 0;
        int other = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == faction)
            {
                held++;
                other += _regionFaith[r] != faith ? 1 : 0;
            }
        }

        return held == 0 ? 0 : other * 100 / held;
    }

    /// <summary>The piety a holy war costs the court, after its tenets.</summary>
    public int HolyWarCostOf(int faction)
    {
        int faith = FaithOfFaction(faction);
        if (faith < 0)
        {
            return HolyWarPiety;
        }

        int percent = 100;
        for (int t = 0; t < _faithTenets[faith].Length; t++)
        {
            percent += _faithTenets[faith][t].HolyWar;
        }

        return Math.Max(30, HolyWarPiety * percent / 100);
    }

    /// <summary>Why the court may not call a holy war on the region, or null: "faith", "target", "kin", "truce", "piety", "already".</summary>
    public string? HolyWarObstacle(int faction, int region)
    {
        int faith = FaithOfFaction(faction);
        if (faith < 0 || RulerOf(faction) is not { } ruler)
        {
            return "faith";
        }

        if (region < 0 || region >= _regions.Length || _sea[region] || !ValidFaction(_regions[region].Owner) || _regions[region].Owner == faction)
        {
            return "target";
        }

        int defender = _regions[region].Owner;
        if (Array.IndexOf(_holySites[faith], region) < 0 && _regionFaith[region] != faith)
        {
            return "target";
        }

        if (HostilityOf(faith, FaithOfFaction(defender)) < 2)
        {
            return "kin";
        }

        if (AtTruce(faction, defender))
        {
            return "truce";
        }

        for (int i = 0; i < _claimWars.Count; i++)
        {
            if (_claimWars[i].Attacker == faction && _claimWars[i].Region == region)
            {
                return "already";
            }
        }

        return PietyOf(ruler) < HolyWarCostOf(faction) ? "piety" : null;
    }

    /// <summary>Regions the court could call a holy war on now, in ascending order.</summary>
    public List<int> HolyWarTargetsOf(int faction)
    {
        var targets = new List<int>();
        for (int r = 0; r < _regions.Length; r++)
        {
            string? why = HolyWarObstacle(faction, r);
            if (why is null or "piety")
            {
                targets.Add(r);
            }
        }

        return targets;
    }

    /// <summary>The piety a ruler pays to take up another faith: more the further it stands from their own.</summary>
    public int ConversionCostOf(Character ruler, int faith) => 80 + 60 * HostilityOf(faith, FaithOf(ruler));

    /// <summary>Why a court cannot send its ruler or a traveller cannot offer a rite at this holy site.</summary>
    public string? PilgrimageObstacle(Character person, int site, bool hero)
    {
        int faith = FaithOf(person);
        if (faith < 0)
        {
            return "faith";
        }

        if (_faithDefs[faith].Pilgrimage == PilgrimageRule.Forbidden)
        {
            return "forbidden";
        }

        IReadOnlyList<int> sites = hero ? PilgrimageSitesOf(faith) : _holySites[faith];
        if (!sites.Contains(site))
        {
            return "site";
        }

        if (PilgrimageOf(person) is not null)
        {
            return "away";
        }

        EnsureFaithRecords();
        if (Day - _lastPilgrimage[person.Id] < DaysPerYear)
        {
            return "recent";
        }

        if (hero && (person.HeldBy >= 0 || person.Post == CharacterPost.Prisoner || IsJailed(person)))
        {
            return "held";
        }

        if (hero && ArmyById(person.Army) is { IsAlive: true } army
            && (army.Node < 0 || army.State == ArmyState.InBattle))
        {
            return "army";
        }

        // A traveller's departure region remains known until they actually reach the other end.
        if (hero && (person.TravelTo >= 0 || LocationOf(person) != site))
        {
            return "there";
        }

        int silver = hero ? person.Silver : ValidFaction(person.Faction) ? _factions[person.Faction].Silver : 0;
        return silver < PilgrimageSilver ? "silver" : null;
    }

    // ---------------------------------------------------------------- commands

    private void HoldRite(HoldRiteCommand command)
    {
        int f = command.PlayerId;
        if (!ValidFaction(f) || RulerOf(f) is not { } ruler || FaithOf(ruler) < 0 || _factions[f].Silver < RiteSilver || Day - _lastRite[f] < RiteCooldown)
        {
            return;
        }

        int faith = FaithOf(ruler);
        _factions[f].Silver -= RiteSilver;
        _lastRite[f] = Day;
        int piety = _faithDefs[faith].Clergy == ClergyRule.Lay ? RitePiety * 3 / 2 : RitePiety;
        AddPiety(ruler, piety);
        _fervor[faith] = Math.Min(MaxFervor, _fervor[faith] + 1);
        ShiftPiousBlocs(f, 2);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.GreatRite, CapitalOf(f), -1, -1, f, ruler.Id, Value: faith, Amount: piety));
    }

    private void GoOnPilgrimage(PilgrimageCommand command)
    {
        if (!TryGetRegionIndex(command.Site, out int site))
        {
            return;
        }

        int heroId = HeroOf(command.PlayerId);
        Character? person = heroId >= 0 ? CharacterById(heroId) : RulerOf(command.PlayerId);
        if (person is null || !person.IsAlive || PilgrimageObstacle(person, site, heroId >= 0) is not null)
        {
            return;
        }

        if (heroId >= 0)
        {
            person.Silver -= PilgrimageSilver;
            EndPilgrimage(person, site);
            RecordCrossTraditionPilgrimage(person, site);
            RecordGuestShrinePilgrimage(person, site);
            return;
        }

        _factions[person.Faction].Silver -= PilgrimageSilver;
        _pilgrimages.Add(new Pilgrimage(person.Id, site, Day + PilgrimageDays));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.PilgrimageBegun, site, -1, -1, person.Faction, person.Id, Value: FaithOf(person)));
    }

    /// <summary>Piety received for finishing a pilgrimage in this faith.</summary>
    public int PilgrimagePietyOf(int faith)
    {
        int percent = 100 + (_faithDefs[faith].Pilgrimage == PilgrimageRule.Duty ? 50 : 0);
        for (int t = 0; t < _faithTenets[faith].Length; t++)
        {
            percent += _faithTenets[faith][t].Pilgrimage;
        }

        return PilgrimagePiety * percent / 100;
    }

    private void EndPilgrimage(Character person, int site)
    {
        int faith = FaithOf(person);
        int piety = PilgrimagePietyOf(faith);
        AddPiety(person, piety);
        _lastPilgrimage[person.Id] = Day;
        person.Fame += PilgrimageFame;
        person.Stress = Math.Max(0, person.Stress - PilgrimageStressRelief);
        if (SoulOf(person.Id) is { Tempered: true } soul)
        {
            Drift(soul, Facet.Piety, 4);
        }

        if (person.Post == CharacterPost.Ruler)
        {
            ShiftPiousBlocs(person.Faction, 2);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.PilgrimageDone, site, -1, -1, person.Faction, person.Id, Value: faith, Amount: piety));
        RevealMyth(person, site, faith);
    }

    /// <summary>The lore entry of a faith's family's own telling of the creation, or -1.</summary>
    public int CreationMythOf(int faith) => FamilyLore(_familyMyths, faith);

    /// <summary>The lore entry of a faith's family's own record of the night Heavenspire broke, or -1.</summary>
    public int BreakingRecordOf(int faith) => FamilyLore(_familyBreakings, faith);

    private int FamilyLore(ContentId?[] told, int faith) =>
        faith >= 0 && faith < _faithFamily.Length && _faithFamily[faith] is var family && family >= 0 && family < told.Length && told[family] is { } lore
            ? LoreIndex(lore)
            : -1;

    /// <summary>
    /// A pilgrim comes home with another family's account: first a telling of the creation (the one kept by the people
    /// around the holy site when theirs differs, else the next one in family order not yet heard), and once every
    /// creation is known, another family's record of the night Heavenspire broke.
    /// </summary>
    private void RevealMyth(Character person, int site, int faith)
    {
        int court = IsHero(person.Id) ? -1 : person.Faction;
        int hero = IsHero(person.Id) ? person.Id : -1;
        if (court < 0 && hero < 0)
        {
            return;
        }

        int reveal = -1;
        foreach (ContentId?[] told in new[] { _familyMyths, _familyBreakings })
        {
            int own = FamilyLore(told, faith);
            int local = FamilyLore(told, FaithOfRegion(site));
            reveal = local >= 0 && local != own && !KnowsLore(local, court, hero) ? local : -1;
            int start = faith >= 0 && faith < _faithFamily.Length ? _faithFamily[faith] : -1;
            for (int step = 1; reveal < 0 && step < told.Length; step++)
            {
                int family = ((start < 0 ? 0 : start) + step) % told.Length;
                int lore = told[family] is { } id ? LoreIndex(id) : -1;
                if (lore >= 0 && lore != own && !KnowsLore(lore, court, hero))
                {
                    reveal = lore;
                }
            }

            if (reveal >= 0)
            {
                break;
            }
        }

        if (reveal >= 0)
        {
            TeachLore(court, hero, reveal, site);
        }
    }

    private void CallHolyWar(HolyWarCommand command)
    {
        int f = command.PlayerId;
        if (!TryGetRegionIndex(command.Region, out int region) || HolyWarObstacle(f, region) is not null || RulerOf(f) is not { } ruler)
        {
            return;
        }

        AddPiety(ruler, -HolyWarCostOf(f));
        int defender = _regions[region].Owner;
        if (!HasHolyClaim(f, region))
        {
            AddClaim(ClaimKind.Holy, -1, f, region);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.HolyWarCalled, region, -1, -1, f, ruler.Id, Value: FaithOfFaction(f), Amount: defender));
        PressClaim(new PressClaimCommand { Tick = command.Tick, PlayerId = f, Sequence = command.Sequence, Region = region });
        int faith = FaithOfFaction(f);
        _fervor[faith] = Math.Min(MaxFervor, _fervor[faith] + 2);
        ShiftPiousBlocs(f, 3);
    }

    private bool HasHolyClaim(int faction, int region)
    {
        for (int i = 0; i < _claims.Count; i++)
        {
            if (_claims[i].Kind == ClaimKind.Holy && _claims[i].Court == faction && _claims[i].Region == region)
            {
                return true;
            }
        }

        return false;
    }

    private void Atone(AtoneCommand command)
    {
        int f = command.PlayerId;
        if (!ValidFaction(f) || RulerOf(f) is not { } ruler || !IsExcommunicated(ruler) || PietyOf(ruler) < AtonePiety || _factions[f].Silver < AtoneSilver)
        {
            return;
        }

        AddPiety(ruler, -AtonePiety);
        _factions[f].Silver -= AtoneSilver;
        _excommunicated.Remove(ruler.Id);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Atoned, CapitalOf(f), -1, -1, f, ruler.Id, Value: FaithOf(ruler)));
    }

    private void AdoptFaith(AdoptFaithCommand command)
    {
        int f = command.PlayerId;
        int faith = FaithIndexOf(command.Faith);
        if (!ValidFaction(f) || RulerOf(f) is not { } ruler || faith < 0 || _faithDefs[faith].Secret || faith == FaithOf(ruler) || PietyOf(ruler) < ConversionCostOf(ruler, faith))
        {
            return;
        }

        int old = FaithOf(ruler);
        AddPiety(ruler, -ConversionCostOf(ruler, faith));
        ConvertCourt(f, ruler, faith, old);
    }

    /// <summary>People whose conversion or loss of loyalty at court would be prevented by an honored house peace.</summary>
    public int CountHousePeaceProtectionsAtConversion(Character ruler, int nextFaith) =>
        PreviewHousePeaceProtectionsAtConversion(ruler, nextFaith).Protected;

    public (int Protected, int WrittenAccounts) PreviewHousePeaceProtectionsAtConversion(Character ruler, int nextFaith)
    {
        int oldFaith = FaithOf(ruler);
        if (_housePeace.Count == 0 || (uint)nextFaith >= (uint)_faithDefs.Length || oldFaith == nextFaith
            || RulerOf(ruler.Faction)?.Id != ruler.Id)
            return default;

        int total = 0, written = 0;
        foreach (Character person in _people)
        {
            if (!AtCourtWithFaith(person, ruler, ruler.Faction, oldFaith)
                || !InImmediateHousehold(person, ruler) && PietyFacet(person) < ZealousFacet
                || HousePeaceInFaith(person, ruler, oldFaith, nextFaith) is not { } protection)
                continue;

            total++;
            if (protection.WrittenAccount.HasValue)
                written++;
        }

        return (total, written);
    }

    private bool AtCourtWithFaith(Character person, Character ruler, int faction, int oldFaith) =>
        person.IsAlive && person.Faction == faction && person.Id != ruler.Id && FaithOf(person) == oldFaith;

    private static bool InImmediateHousehold(Character person, Character ruler) =>
        person.Spouse == ruler.Id || person.Father == ruler.Id || person.Mother == ruler.Id;

    /// <summary>The ruler takes up a faith; the household follows unless zealous, and the zealots of the old faith at court resent it.</summary>
    private void ConvertCourt(int f, Character ruler, int faith, int old)
    {
        SetFaith(ruler, faith);
        _excommunicated.Remove(ruler.Id);
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!AtCourtWithFaith(person, ruler, f, old))
            {
                continue;
            }

            bool family = InImmediateHousehold(person, ruler);
            int zeal = PietyFacet(person);
            if (HouseFaithResponse(person, ruler, old, faith, zeal)
                || (family || zeal >= ZealousFacet) && KeepFaithUnderHousePeace(person, ruler, old, faith))
            {
                continue;
            }

            if (zeal >= ZealousFacet)
            {
                person.Loyalty = Math.Max(0, person.Loyalty - 15);
            }
            else if (family)
            {
                SetFaith(person, faith);
            }
        }

        if (_factionState.Length > 0)
        {
            ShiftPiousBlocs(f, -5);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FaithAdopted, CapitalOf(f), -1, -1, f, ruler.Id, Value: faith, Amount: old));
    }

    /// <summary>Moves at once the approval of every estate that minds the crown's faith, by its piety weight.</summary>
    private void ShiftPiousBlocs(int faction, int perWeight)
    {
        if (!ValidFaction(faction) || _factionState.Length == 0)
        {
            return;
        }

        FactionState state = _factionState[faction];
        for (int b = 0; b < _blocDefs.Length; b++)
        {
            if (_blocDefs[b].Piety > 0)
            {
                state.Approval[b] = Math.Clamp(state.Approval[b] + _blocDefs[b].Piety * perWeight, 0, 100);
            }
        }
    }

    // ---------------------------------------------------------------- the day

    private void FaithDaily()
    {
        if (_faithDefs.Length == 0)
        {
            return;
        }

        EnsureFaithRecords();
        // A head who died or left the faith since the last month leaves the seat empty until the next choosing.
        for (int f = 0; f < _faithHead.Length; f++)
        {
            if (_faithHead[f] >= 0 && (CharacterById(_faithHead[f]) is not { IsAlive: true } head || FaithOf(head) != f))
            {
                _faithHead[f] = -1;
            }
        }

        for (int i = _pilgrimages.Count - 1; i >= 0; i--)
        {
            Pilgrimage trip = _pilgrimages[i];
            Character? person = CharacterById(trip.Person);
            if (person is null || !person.IsAlive)
            {
                _pilgrimages.RemoveAt(i);
            }
            else if (Day >= trip.ReturnDay)
            {
                _pilgrimages.RemoveAt(i);
                EndPilgrimage(person, trip.Site);
            }
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            int pace = ConversionPerDay(f);
            int target = pace > 0 ? ConversionTargetOf(f) : -1;
            if (target < 0)
            {
                continue;
            }

            int faith = FaithOfFaction(f);
            int held = _regionFaith[target];
            if (FaithOfCulture(_regionData[target].Culture) == held)
            {
                pace = (pace + 1) / 2;
            }

            if (HostilityOf(held, faith) >= 3)
            {
                pace = (pace + 1) / 2;
            }

            _conversion[target] += pace;
            if (_conversion[target] >= ConvertAt)
            {
                _conversion[target] = 0;
                _regionFaith[target] = faith;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.RegionConverted, target, -1, -1, f, Value: faith, Amount: held));
            }
        }

        if (Day % FaithTick == 0)
        {
            FaithTickStep();
        }

        if (Day % FaithMonth == 0)
        {
            FaithMonthStep();
        }
    }

    private DeterministicRandom FaithRandom(int salt) =>
        new(Seed ^ FaithStream ^ ((ulong)(Day + 1) * 0x9E3779B97F4A7C15UL) ^ ((ulong)(salt + 1) << 40));

    /// <summary>Piety gathers; zealots of a hostile faith at court sour and the pliant drift into their lord's faith.</summary>
    private void FaithTickStep()
    {
        DeterministicRandom dice = FaithRandom(0);
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || !(AdultPost(person.Post) || IsHero(person.Id)))
            {
                continue;
            }

            int gain = PietyPerTick(person);
            if (gain != 0)
            {
                _piety[i] = Math.Max(0, _piety[i] + gain);
            }

            if (person.Post == CharacterPost.Ruler || !ValidFaction(person.Faction) || RulerOf(person.Faction) is not { } lord)
            {
                continue;
            }

            int mine = FaithOf(person);
            int theirs = FaithOf(lord);
            int zeal = PietyFacet(person);
            if (mine != theirs)
            {
                if (HouseFaithResponse(person, lord, mine, theirs, zeal))
                {
                    continue;
                }

                if (zeal >= ZealousFacet && HostilityOf(mine, theirs) >= 2)
                {
                    if (!KeepFaithUnderHousePeace(person, lord, mine, theirs))
                        person.Loyalty = Math.Max(0, person.Loyalty - 1);
                }
                else if (zeal < PliantFacet && !_faithDefs[mine].Secret && dice.NextInt(12) == 0
                    && !KeepFaithUnderHousePeace(person, lord, mine, theirs))
                {
                    SetFaith(person, theirs);
                }
            }
            else if (zeal >= ZealousFacet && PietyLevelOf(lord) >= 3)
            {
                person.Loyalty = Math.Min(Character.MaxLoyalty, person.Loyalty + 1);
            }
        }

        for (int i = _excommunicated.Count - 1; i >= 0; i--)
        {
            Character? person = CharacterById(_excommunicated[i]);
            if (person is null || !person.IsAlive)
            {
                _excommunicated.RemoveAt(i);
            }
        }
    }

    /// <summary>Fervour drifts; a cold faith may break into heresy; heads are chosen and judge the faithful; the Black Moon recruits in the dark.</summary>
    private void FaithMonthStep()
    {
        DeterministicRandom dice = FaithRandom(1);
        for (int f = 0; f < _faithDefs.Length; f++)
        {
            ChooseHead(f);
            int target = FervorTargetOf(f);
            _fervor[f] += Math.Sign(target - _fervor[f]) * Math.Min(2, Math.Abs(target - _fervor[f]));
            int roll = dice.NextInt(100);
            if (_faithHeresy[f] >= 0 && roll < HeresyChance(_fervor[f]) && Adherents(f) > 0)
            {
                Heresy(f, dice);
            }
        }

        for (int f = 0; f < _faithDefs.Length; f++)
        {
            if (_faithHead[f] >= 0)
            {
                Judge(f, dice);
            }
        }

        for (int f = 0; f < _faithDefs.Length; f++)
        {
            if (_faithDefs[f].Secret && _fervor[f] >= 30)
            {
                RecruitInSecret(f, dice);
            }
        }
    }

    /// <summary>The fervour a faith drifts toward: its holy sites in faithful hands, a head to lead it and what its tenets add.</summary>
    public int FervorTargetOf(int faith)
    {
        int target = 45 + (_faithHead[faith] >= 0 ? 5 : 0);
        for (int i = 0; i < _holySites[faith].Length; i++)
        {
            int owner = _regions[_holySites[faith][i]].Owner;
            target += owner >= 0 && FaithOfFaction(owner) == faith ? 5 : 0;
        }

        for (int t = 0; t < _faithTenets[faith].Length; t++)
        {
            target += _faithTenets[faith][t].Fervor;
        }

        return Math.Clamp(target, 0, MaxFervor);
    }

    /// <summary>Percent a month that a faith of this fervour breaks into heresy.</summary>
    public static int HeresyChance(int fervor) => fervor >= 40 ? 0 : fervor >= 30 ? 2 : fervor >= 20 ? 5 : fervor >= 10 ? 10 : 25;

    /// <summary>Regions and courts that keep the faith.</summary>
    public int Adherents(int faith)
    {
        int count = 0;
        for (int r = 0; r < _regionFaith.Length; r++)
        {
            count += _regionFaith[r] == faith ? 1 : 0;
        }

        return count;
    }

    /// <summary>A heresy breaks out: some of the faith's regions take it up, and its least pious ruler may follow them.</summary>
    private void Heresy(int faith, DeterministicRandom dice)
    {
        int heresy = _faithHeresy[faith];
        var regions = new List<int>();
        for (int r = 0; r < _regionFaith.Length; r++)
        {
            if (_regionFaith[r] == faith)
            {
                regions.Add(r);
            }
        }

        int turned = 0;
        int first = -1;
        for (int i = 0; i < regions.Count; i++)
        {
            if (dice.NextInt(4) == 0 || (i == regions.Count - 1 && turned == 0))
            {
                _regionFaith[regions[i]] = heresy;
                _conversion[regions[i]] = 0;
                first = first < 0 ? regions[i] : first;
                turned++;
            }
        }

        Character? weakest = null;
        for (int c = 0; c < _factions.Length; c++)
        {
            if (RulerOf(c) is { } ruler && FaithOf(ruler) == faith && PietyFacet(ruler) < ZealousFacet && RegionsHeld(c) > 0
                && (weakest is null || PietyOf(ruler) < PietyOf(weakest)))
            {
                weakest = ruler;
            }
        }

        if (weakest is not null && dice.NextBool())
        {
            ConvertCourt(weakest.Faction, weakest, heresy, faith);
        }

        _fervor[faith] = Math.Min(MaxFervor, _fervor[faith] + 15);
        _fervor[heresy] = Math.Max(_fervor[heresy], 70);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.HeresyOutbreak, first, -1, -1, weakest?.Faction ?? -1, weakest?.Id ?? -1, Value: heresy, Amount: turned));
    }

    /// <summary>
    /// Chooses the faith's head: for a spiritual head the most pious grown follower who rules nothing (kept until they
    /// die, fall from the faith or are crowned); for a temporal head the ruler holding the first holy site.
    /// </summary>
    private void ChooseHead(int faith)
    {
        FaithDef def = _faithDefs[faith];
        int before = _faithHead[faith];
        if (def.Head == FaithHead.None)
        {
            _faithHead[faith] = -1;
            return;
        }

        if (def.Head == FaithHead.Temporal)
        {
            int seat = _holySites[faith].Length > 0 ? _holySites[faith][0] : -1;
            int owner = seat >= 0 ? _regions[seat].Owner : -1;
            _faithHead[faith] = owner >= 0 && RulerOf(owner) is { } lord && FaithOf(lord) == faith ? lord.Id : -1;
        }
        else
        {
            Character? head = CharacterById(before);
            if (head is null || !head.IsAlive || FaithOf(head) != faith || head.Post is CharacterPost.Ruler or CharacterPost.Prisoner or CharacterPost.Child)
            {
                Character? best = null;
                for (int i = 0; i < _people.Count; i++)
                {
                    Character p = _people[i];
                    if (p.IsAlive && FaithOf(p) == faith && p.Post is CharacterPost.Courtier or CharacterPost.Drifter or CharacterPost.Governor
                        && AgeOf(p) >= 20 && !IsExcommunicated(p) && !IsHero(p.Id) && _piety[i] >= PietyLevels[1]
                        && (best is null || _piety[i] > _piety[best.Id]))
                    {
                        best = p;
                    }
                }

                _faithHead[faith] = best?.Id ?? -1;
            }
        }

        if (_faithHead[faith] >= 0 && _faithHead[faith] != before)
        {
            Character head = _people[_faithHead[faith]];
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.HeadOfFaith, LocationOf(head), -1, -1, head.Faction, head.Id, Value: faith));
        }
    }

    /// <summary>The head of a faith judges the rulers who keep it: a sinner of no piety, or one at war with the head's own court, may be cast out.</summary>
    private void Judge(int faith, DeterministicRandom dice)
    {
        Character head = _people[_faithHead[faith]];
        int seat = _faithDefs[faith].Head == FaithHead.Temporal ? head.Faction : -1;
        for (int c = 0; c < _factions.Length; c++)
        {
            if (c == seat || RulerOf(c) is not { } ruler || ruler.Id == head.Id || FaithOf(ruler) != faith || IsExcommunicated(ruler) || RegionsHeld(c) == 0)
            {
                continue;
            }

            bool sinner = false;
            for (int i = 0; i < _faithDefs[faith].Sins.Count; i++)
            {
                sinner |= ruler.HasTrait(_faithDefs[faith].Sins[i]);
            }

            bool unruly = (sinner && PietyLevelOf(ruler) == 0) || (seat >= 0 && AtWar(c, seat));
            if (unruly && dice.NextInt(100) < 30)
            {
                Excommunicate(ruler, head);
            }
        }
    }

    private void Excommunicate(Character ruler, Character head)
    {
        int at = _excommunicated.BinarySearch(ruler.Id);
        if (at >= 0)
        {
            return;
        }

        _excommunicated.Insert(~at, ruler.Id);
        int faith = FaithOf(ruler);
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Faction == ruler.Faction && person.Id != ruler.Id && FaithOf(person) == faith && PietyFacet(person) >= ZealousFacet)
            {
                person.Loyalty = Math.Max(0, person.Loyalty - 10);
            }
        }

        for (int c = 0; c < _factions.Length; c++)
        {
            if (c != ruler.Faction && FaithOfFaction(c) == faith)
            {
                ChangeOpinion(c, ruler.Faction, -15);
            }
        }

        ShiftPiousBlocs(ruler.Faction, -4);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Excommunicated, CapitalOf(ruler.Faction), -1, -1, ruler.Faction, ruler.Id, head.Id, Value: faith));
    }

    /// <summary>A hidden faith wins a soul in a court of another faith: a sulking or troubled courtier, who now carries it as a secret.</summary>
    private void RecruitInSecret(int faith, DeterministicRandom dice, int court = -1)
    {
        if (court < 0)
        {
            if (_factions.Length == 0 || dice.NextInt(100) >= _fervor[faith] / 3)
            {
                return;
            }

            court = dice.NextInt(_factions.Length);
        }

        if (FaithOfFaction(court) == faith || RegionsHeld(court) == 0)
        {
            return;
        }

        var ripe = new List<Character>();
        for (int i = 0; i < _people.Count; i++)
        {
            Character p = _people[i];
            if (p.IsAlive && p.Faction == court && p.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor
                && FaithOf(p) != faith && PietyFacet(p) < ZealousFacet && (p.Loyalty < 40 || p.Stress >= 50))
            {
                ripe.Add(p);
            }
        }

        if (ripe.Count == 0)
        {
            return;
        }

        Character convert = ripe[dice.NextInt(ripe.Count)];
        SetFaith(convert, faith);
        AddSecret(SecretKind.HiddenFaith, convert, faith);
    }

    /// <summary>A region changes hands: a holy site won fires its new holder's faith and cools the faith that lost it.</summary>
    private void FaithRegionCaptured(int region, int captor, int previous)
    {
        if (_faithDefs.Length == 0 || !ValidFaction(captor))
        {
            return;
        }

        int won = FaithOfFaction(captor);
        int lost = ValidFaction(previous) ? FaithOfFaction(previous) : -1;
        if (won < 0 || won == lost)
        {
            return;
        }

        if (Array.IndexOf(_holySites[won], region) >= 0)
        {
            _fervor[won] = Math.Min(MaxFervor, _fervor[won] + 8);
            AddPiety(RulerOf(captor), 40);
        }

        if (lost >= 0 && Array.IndexOf(_holySites[lost], region) >= 0)
        {
            _fervor[lost] = Math.Max(0, _fervor[lost] - 5);
        }

        if (HasHolyClaim(captor, region))
        {
            AddPiety(RulerOf(captor), 60);
            if (RulerOf(captor) is { } lord)
            {
                lord.Fame += 15;
            }

            _fervor[won] = Math.Min(MaxFervor, _fervor[won] + 6);
        }
    }

    // ---------------------------------------------------------------- test helpers

    internal void ForceRegionFaith(int region, int faith) => _regionFaith[region] = faith;

    internal void ForceFervor(int faith, int fervor) => _fervor[faith] = Math.Clamp(fervor, 0, MaxFervor);

    internal void ForceFaith(Character person, int faith) => SetFaith(person, faith);

    internal void ForceExcommunication(Character ruler)
    {
        int faith = FaithOf(ruler);
        Character head = CharacterById(_faithHead[faith]) ?? ruler;
        Excommunicate(ruler, head);
    }

    internal void ForceSecretRecruit(int faith, int court) => RecruitInSecret(faith, new DeterministicRandom(Seed ^ 0xC0FFEEUL), court);

    // ---------------------------------------------------------------- snapshot

    private void WriteFaithHash(StateHasher hasher)
    {
        hasher.Add(_faithDefs.Length);
        for (int r = 0; r < _regionFaith.Length; r++)
        {
            hasher.Add(_regionFaith[r]);
            hasher.Add(_conversion[r]);
        }

        for (int f = 0; f < _faithDefs.Length; f++)
        {
            hasher.Add(_fervor[f]);
            hasher.Add(_faithHead[f]);
        }

        for (int f = 0; f < _lastRite.Length; f++)
        {
            hasher.Add(_lastRite[f]);
        }

        hasher.Add(_personFaith.Count);
        for (int i = 0; i < _personFaith.Count; i++)
        {
            hasher.Add(_personFaith[i]);
            hasher.Add(_piety[i]);
            hasher.Add(_lastPilgrimage[i]);
        }

        hasher.Add(_excommunicated.Count);
        for (int i = 0; i < _excommunicated.Count; i++)
        {
            hasher.Add(_excommunicated[i]);
        }

        hasher.Add(_pilgrimages.Count);
        for (int i = 0; i < _pilgrimages.Count; i++)
        {
            hasher.Add(_pilgrimages[i].Person);
            hasher.Add(_pilgrimages[i].Site);
            hasher.Add(_pilgrimages[i].ReturnDay);
        }
    }

    private void SaveFaith(SimWriter writer)
    {
        writer.WriteInt32(_faithDefs.Length);
        writer.WriteInt32(_regionFaith.Length);
        for (int r = 0; r < _regionFaith.Length; r++)
        {
            writer.WriteInt32(_regionFaith[r]);
            writer.WriteInt32(_conversion[r]);
        }

        for (int f = 0; f < _faithDefs.Length; f++)
        {
            writer.WriteInt32(_fervor[f]);
            writer.WriteInt32(_faithHead[f]);
        }

        writer.WriteInt32(_lastRite.Length);
        for (int f = 0; f < _lastRite.Length; f++)
        {
            writer.WriteInt32(_lastRite[f]);
        }

        writer.WriteInt32(_personFaith.Count);
        for (int i = 0; i < _personFaith.Count; i++)
        {
            writer.WriteInt32(_personFaith[i]);
            writer.WriteInt32(_piety[i]);
            writer.WriteInt32(_lastPilgrimage[i]);
        }

        writer.WriteInt32(_excommunicated.Count);
        for (int i = 0; i < _excommunicated.Count; i++)
        {
            writer.WriteInt32(_excommunicated[i]);
        }

        writer.WriteInt32(_pilgrimages.Count);
        for (int i = 0; i < _pilgrimages.Count; i++)
        {
            writer.WriteInt32(_pilgrimages[i].Person);
            writer.WriteInt32(_pilgrimages[i].Site);
            writer.WriteInt32(_pilgrimages[i].ReturnDay);
        }
    }

    private void LoadFaith(SimReader reader)
    {
        int faiths = reader.ReadInt32();
        int regions = reader.ReadInt32();
        if (faiths != _faithDefs.Length || regions != _regionFaith.Length)
        {
            throw new InvalidDataException("Snapshot's faiths do not match this content.");
        }

        for (int r = 0; r < regions; r++)
        {
            _regionFaith[r] = reader.ReadInt32();
            _conversion[r] = reader.ReadInt32();
        }

        for (int f = 0; f < faiths; f++)
        {
            _fervor[f] = reader.ReadInt32();
            _faithHead[f] = reader.ReadInt32();
        }

        int courts = reader.ReadInt32();
        if (courts != _lastRite.Length)
        {
            throw new InvalidDataException("Snapshot's courts do not match this world.");
        }

        for (int f = 0; f < courts; f++)
        {
            _lastRite[f] = reader.ReadInt32();
        }

        _personFaith.Clear();
        _piety.Clear();
        _lastPilgrimage.Clear();
        int people = reader.ReadInt32();
        for (int i = 0; i < people; i++)
        {
            _personFaith.Add(reader.ReadInt32());
            _piety.Add(reader.ReadInt32());
            _lastPilgrimage.Add(reader.ReadInt32());
        }

        _excommunicated.Clear();
        int cast = reader.ReadInt32();
        for (int i = 0; i < cast; i++)
        {
            _excommunicated.Add(reader.ReadInt32());
        }

        _pilgrimages.Clear();
        int trips = reader.ReadInt32();
        for (int i = 0; i < trips; i++)
        {
            _pilgrimages.Add(new Pilgrimage(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }
    }
}

/// <summary>A ruler away on pilgrimage to a holy site, home again on <see cref="ReturnDay"/>.</summary>
public sealed record Pilgrimage(int Person, int Site, int ReturnDay);
