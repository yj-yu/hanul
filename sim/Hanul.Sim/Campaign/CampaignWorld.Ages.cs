using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>What a place left by a past age is.</summary>
public enum AgeSiteKind : byte
{
    /// <summary>The broken seat of a court of that age.</summary>
    Ruin,

    /// <summary>The barrow of a person of renown, often with the relic they bore.</summary>
    Tomb,

    /// <summary>A field where that age fought its bloodiest battles, walked by the restless dead.</summary>
    Field,

    /// <summary>A surviving inscription at the place a decision was reached.</summary>
    Inscription,

    /// <summary>A place a witnessed decision established elsewhere on the land.</summary>
    Memorial,
}

/// <summary>
/// A site a past age left in this world: which age (an index into the legacy's ages), what it is, which court, person or
/// field of that age it remembers, and the relic of that age lying at its heart (an index into the age's relics, or -1).
/// </summary>
public sealed record AgeSite(int Site, int Age, AgeSiteKind Kind, int Entry, int Relic)
{
    public ContentId? Outcome { get; init; }
}

/// <summary>
/// 천추사 in the world: when a world is made with the annals of past games (<see cref="CampaignSetup.Legacy"/>), the
/// newest ages leave their marks on the land. A court's seat becomes a ruin, a hero's last place a barrow holding the
/// relic they bore, a bloody field a haunt of the restless dead. These are ordinary sites of the wide world (found,
/// rumoured and delved the usual way) appended after the world's own, so a world without a legacy is unchanged and
/// nothing here draws from the world's or exploration's random streams. A relic brought out of a heart comes back into
/// the world with half the renown it had and a line in its history saying which age it came from.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>The newest ages that leave sites; older ones live on only in the annals.</summary>
    public const int AgesThatMarkTheLand = 6;

    /// <summary>Ordinary sites the past may leave in one world, apart from authored memorials.</summary>
    public const int MaxAgeSites = 32;

    /// <summary>Barrows, ruins and fields one age leaves at most.</summary>
    public const int TombsPerAge = 3;

    public const int RuinsPerAge = 3;

    public const int FieldsPerAge = 2;

    /// <summary>Renown a relic keeps of what it had in its own age, in percent.</summary>
    public const int RelicRenownKept = 50;

    public static readonly ContentId AgeRuinKind = ContentId.Parse("core:sitekind/age_ruin");

    public static readonly ContentId AgeTombKind = ContentId.Parse("core:sitekind/age_tomb");

    public static readonly ContentId AgeFieldKind = ContentId.Parse("core:sitekind/age_field");
    public static readonly ContentId AgeInscriptionKind = ContentId.Parse("core:sitekind/zz_age_inscription");

    private const ulong AgeSalt = 0xA6E5_0F_C0FF_EE01UL;

    private const uint AgeSnapshotTag = 0x5345_4741; // AGES
    private const int OriginalAgeSnapshotVersion = 1;
    private const int SharedInscriptionVersion = 2;
    private const int MemorialSnapshotVersion = 3;
    private const int MemorialRitesSnapshotVersion = 4;
    private const int MemorialCareSnapshotVersion = 5;

    public const int SilentMemorialCalm = 6;
    public const int PrayerMemorialCalm = 3;
    public const int PrayerMemorialPiety = 4;
    public const int MemorialCareSilver = 4;
    public const int MemorialCareRepute = 3;
    private const int MaxAgeMemorials = 8;

    private sealed record MemorialPlacement(int Age, int Entry, ContentId Outcome, ContentId Region);

    private WorldLegacy? _legacy;
    private byte[]? _legacyBytes;
    private bool _sharedInscriptionLayout;
    private readonly List<AgeSite> _ageSites = new();
    private readonly List<MemorialPlacement> _ageMemorials = new();
    [Flags]
    private enum MemorialVisit : byte
    {
        None = 0,
        Silent = 1,
        Prayed = 2,
        Tended = 4,
    }

    private readonly Dictionary<(int Hero, int Site), MemorialVisit> _memorialRites = new();
    private Dictionary<int, SagaRoadMeal>? _ageRoadMeals;
    private readonly List<(int Item, int Age, int Relic)> _ageRelics = new();
    private int _ownSites = -1;
    private ulong _ageSeed;
    private int[][] _ownSitesIn = Array.Empty<int[]>();

    /// <summary>The annals this world was made with, or null.</summary>
    public WorldLegacy? Legacy => _legacy;

    /// <summary>Places of the past ages, in site order.</summary>
    public IReadOnlyList<AgeSite> AgeSites => _ageSites;

    /// <summary>The past age's mark this site is, or null for a site of the world's own.</summary>
    public AgeSite? AgeSiteOf(Site site)
    {
        ArgumentNullException.ThrowIfNull(site);
        if (_ownSites < 0 || site.Id < _ownSites)
        {
            return null;
        }

        int at = site.Id - _ownSites;
        return at < _ageSites.Count ? _ageSites[at] : null;
    }

    /// <summary>The age a site, relic or record belongs to.</summary>
    public AgeRecord? AgeOf(int age) => _legacy is not null && age >= 0 && age < _legacy.Ages.Count ? _legacy.Ages[age] : null;

    /// <summary>Decisions displayed on this marker, newest age first.</summary>
    public IEnumerable<(AgeRecord Age, AgeDecision Decision)> InscribedDecisions(AgeSite mark)
    {
        if (_legacy is null || mark.Kind != AgeSiteKind.Inscription || AgeOf(mark.Age) is not { } first
            || (uint)mark.Entry >= (uint)first.Decisions.Count || (uint)mark.Site >= (uint)_sites.Count)
        {
            yield break;
        }

        ContentId region = first.Decisions[mark.Entry].Region;
        int oldest = KindOf(_sites[mark.Site]).Id == AgeInscriptionKind
            ? Math.Max(0, _legacy.Ages.Count - AgesThatMarkTheLand)
            : mark.Age;
        for (int i = mark.Age; i >= oldest; i--)
        {
            AgeRecord age = _legacy.Ages[i];
            foreach (AgeDecision decision in age.Decisions)
            {
                if (decision.Region == region)
                {
                    yield return (age, decision);
                }
            }
        }
    }

    public SagaMemorial? MemorialOf(AgeSite mark) => mark.Kind == AgeSiteKind.Memorial && mark.Outcome is { } outcome
        && Content.TryGetSagaBeat(outcome, out SagaBeatDef? beat) ? beat?.AnnalsEcho?.Memorial : null;

    /// <summary>Whether the hero prayed or kept silence at this memorial, null until they pay their respects.</summary>
    public bool? MemorialPrayerOf(Character hero, int site)
    {
        MemorialVisit visit = _memorialRites.GetValueOrDefault((hero.Id, site));
        return (visit & (MemorialVisit.Silent | MemorialVisit.Prayed)) switch
        {
            MemorialVisit.Silent => false,
            MemorialVisit.Prayed => true,
            _ => null,
        };
    }

    public bool MemorialTendedBy(Character hero, int site) =>
        (_memorialRites.GetValueOrDefault((hero.Id, site)) & MemorialVisit.Tended) != 0;

    public string? MemorialRiteObstacle(Character hero, int site, bool prayer = false, bool tend = false)
    {
        if (ExplorerOf(hero.Id) is not { } explorer || (uint)site >= (uint)_sites.Count
            || AgeSiteOf(_sites[site])?.Kind != AgeSiteKind.Memorial)
        {
            return "place";
        }

        if (LifeStateObstacle(hero) is { } obstacle)
        {
            return obstacle;
        }

        if (LocationOf(hero) != _sites[site].Region)
        {
            return "far";
        }

        if (explorer.DelveSite >= 0)
        {
            return "delving";
        }

        if (explorer.Sites[site] != SiteKnowledge.Visited)
        {
            return "unread";
        }

        if (tend)
        {
            if (MemorialTendedBy(hero, site))
            {
                return "honored";
            }

            return hero.Silver < MemorialCareSilver ? "personalSilver" : null;
        }

        if (MemorialPrayerOf(hero, site) is not null)
        {
            return "honored";
        }

        return prayer && FaithOf(hero) < 0 ? "faith" : null;
    }

    private void HonorMemorialCommanded(HonorMemorialCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || (command.Prayer && command.Tend) || MemorialRiteObstacle(hero, command.Site, command.Prayer, command.Tend) is not null)
        {
            return;
        }

        int region = _sites[command.Site].Region;
        var key = (hero.Id, command.Site);
        MemorialVisit visit = _memorialRites.GetValueOrDefault(key);
        if (command.Tend)
        {
            _memorialRites[key] = visit | MemorialVisit.Tended;
            hero.Silver -= MemorialCareSilver;
            AddRepute(hero, region, MemorialCareRepute);
        }
        else
        {
            _memorialRites[key] = visit | (command.Prayer ? MemorialVisit.Prayed : MemorialVisit.Silent);
            AddStress(hero, -(command.Prayer ? PrayerMemorialCalm : SilentMemorialCalm));
            if (command.Prayer)
            {
                AddPiety(hero, PrayerMemorialPiety);
            }
        }

        AddJournal(ExplorerOf(hero.Id)!, JournalKind.MemorialHonored, region, command.Site,
            command.Tend ? 2 : command.Prayer ? 1 : 0);
    }

    private bool VisitedAgeMemorial(Character hero, int region, IReadOnlyList<ContentId> outcomes, bool? prayer, bool tended) =>
        ExplorerOf(hero.Id) is { } explorer && _ageSites.Any(mark => mark.Kind == AgeSiteKind.Memorial
            && mark.Outcome is { } outcome && outcomes.Contains(outcome)
            && _sites[mark.Site].Region == region && explorer.Sites[mark.Site] == SiteKnowledge.Visited
            && (prayer is null || MemorialPrayerOf(hero, mark.Site) == prayer)
            && (!tended || MemorialTendedBy(hero, mark.Site)));

    private void ChooseAgeMemorials()
    {
        _ageMemorials.Clear();
        if (_legacy is null || SiteKindIndex(AgeInscriptionKind) < 0)
        {
            return;
        }

        var outcomes = Content.Saga.Where(beat => beat.AnnalsEcho?.Memorial is not null).ToArray();
        var seen = new HashSet<(ContentId Region, ContentId Beat)>();
        int oldest = Math.Max(0, _legacy.Ages.Count - AgesThatMarkTheLand);
        for (int age = _legacy.Ages.Count - 1; age >= oldest && _ageMemorials.Count < MaxAgeMemorials; age--)
        {
            IReadOnlyList<AgeDecision> decisions = _legacy.Ages[age].Decisions;
            for (int entry = 0; entry < decisions.Count && _ageMemorials.Count < MaxAgeMemorials; entry++)
            {
                AgeDecision choice = decisions[entry];
                if (choice.Echo is null || !seen.Add((choice.Region, choice.Beat)))
                {
                    continue;
                }

                SagaBeatDef? outcome = outcomes.FirstOrDefault(beat => beat.AnnalsEcho!.Beat == choice.Beat
                    && (choice.EchoBeat is { } recorded ? beat.Id == recorded : beat.AnnalsEcho.Text == choice.Echo));
                if (outcome?.AnnalsEcho?.Memorial is { } memorial)
                {
                    ContentId placement = memorial.Region ?? choice.Region;
                    if (_regionIndex.TryGetValue(placement, out int region) && !_regionData[region].IsSea)
                    {
                        _ageMemorials.Add(new MemorialPlacement(age, entry, outcome.Id, placement));
                    }
                }
            }
        }
    }

    /// <summary>The inscription's archived decision behind a recorded scene.</summary>
    public (AgeRecord Age, AgeDecision Decision)? SagaInscriptionSource(int entryIndex)
    {
        SagaEntry entry = _sagaLog[entryIndex];
        SagaCondition when = _beatDefs[entry.Beat].When;
        return when.ReadInscription is { } outcome
            ? ReadAgeInscriptionSource(entry.Hero, entry.Region, outcome, when.InscriptionChoiceGroup)
            : null;
    }

    private bool ReadAgeInscription(Character hero, int region, ContentId outcome, IReadOnlyList<ContentId> choices) =>
        ReadAgeInscriptionSource(hero.Id, region, outcome, choices).HasValue;

    private (AgeRecord Age, AgeDecision Decision)? ReadAgeInscriptionSource(
        int hero, int region, ContentId outcome, IReadOnlyList<ContentId> choices)
    {
        if (_ageSites.Count == 0 || ExplorerOf(hero) is not { } explorer)
        {
            return null;
        }

        foreach (AgeSite mark in _ageSites)
        {
            Site site = _sites[mark.Site];
            if (mark.Kind == AgeSiteKind.Inscription && site.Region == region && KindOf(site).Id == AgeInscriptionKind
                && explorer.Sites[mark.Site] == SiteKnowledge.Visited)
            {
                return RegionalLegacySource(_regionData[region].Id, outcome, choices);
            }
        }

        return null;
    }

    private bool HasRegionalLegacyOutcome(ContentId region, ContentId outcome) =>
        RegionalLegacySource(region, outcome).HasValue;

    private (AgeRecord Age, AgeDecision Decision)? RegionalLegacySource(
        ContentId region, ContentId outcome, IReadOnlyList<ContentId>? choices = null)
    {
        if (_legacy is null)
        {
            return null;
        }

        int beat = BeatIndex(outcome);
        if (beat < 0 || SagaBeats[beat].AnnalsEcho is not { } echo)
        {
            return null;
        }

        int oldest = Math.Max(0, _legacy.Ages.Count - AgesThatMarkTheLand);
        for (int i = _legacy.Ages.Count - 1; i >= oldest; i--)
        {
            AgeRecord age = _legacy.Ages[i];
            for (int entry = age.Decisions.Count - 1; entry >= 0; entry--)
            {
                AgeDecision decision = age.Decisions[entry];
                if (decision.Region != region || decision.Echo is null
                    || (choices is { Count: > 0 } ? !choices.Contains(decision.Beat) : decision.Beat != echo.Beat))
                {
                    continue;
                }

                // Old annals can match by the witnessed words they stored before outcome IDs.
                bool matches = decision.Beat == echo.Beat
                    && (decision.EchoBeat is { } recorded ? recorded == outcome : decision.Echo == echo.Text);
                return matches ? (age, decision) : null;
            }
        }

        return null;
    }

    /// <summary>The past age and relic this item came out of, or null for a piece of this world's own making.</summary>
    public (AgeRecord Age, AgeRelic Relic)? AgeRelicOf(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        foreach ((int id, int age, int relic) in _ageRelics)
        {
            if (id == item.Id && AgeOf(age) is { } record && relic >= 0 && relic < record.Relics.Count)
            {
                return (record, record.Relics[relic]);
            }
        }

        return null;
    }

    /// <summary>Called once from the constructor, right after the world's own sites are scattered.</summary>
    private void InitAges(WorldLegacy? legacy, ulong seed)
    {
        _ownSites = _sites.Count;
        _ownSitesIn = new int[_sitesIn.Length][];
        for (int r = 0; r < _sitesIn.Length; r++)
        {
            _ownSitesIn[r] = _sitesIn[r];
        }

        _legacyBytes = legacy is { Ages.Count: > 0 } ? legacy.ToBytes() : null;
        _legacy = _legacyBytes is not null ? WorldLegacy.FromBytes(_legacyBytes) : null;
        _sharedInscriptionLayout = _legacy is not null;
        _ageSeed = seed;
        ChooseAgeMemorials();
        PlaceAgeSites(seed);
    }

    private bool HasRoadMealGrain(int region, SagaRoadMeal meal) => _regions[region].Food >= meal.Reserve + meal.Grain;

    /// <summary>The inherited custom that can supply departing travelers in this region.</summary>
    public SagaRoadMeal? AgeRoadMealAt(int region)
    {
        if (_legacy is null)
        {
            return null;
        }

        if (_ageRoadMeals is null)
        {
            _ageRoadMeals = new Dictionary<int, SagaRoadMeal>();
            int oldest = Math.Max(0, _legacy.Ages.Count - AgesThatMarkTheLand);
            ILookup<ContentId, SagaBeatDef> outcomes = SagaBeats.Where(beat => beat.AnnalsEcho?.RoadMeal is not null)
                .ToLookup(beat => beat.AnnalsEcho!.Beat);
            var seen = new HashSet<(int Region, ContentId Beat)>();
            // Later witnessed customs take precedence when a town has inherited more than one kitchen.
            for (int age = _legacy.Ages.Count - 1; age >= oldest; age--)
            {
                IReadOnlyList<AgeDecision> decisions = _legacy.Ages[age].Decisions;
                for (int i = decisions.Count - 1; i >= 0; i--)
                {
                    AgeDecision decision = decisions[i];
                    if (decision.Echo is null || !_regionIndex.TryGetValue(decision.Region, out int site) || _sea[site]
                        || _ageRoadMeals.ContainsKey(site) || !seen.Add((site, decision.Beat)))
                    {
                        continue;
                    }

                    foreach (SagaBeatDef outcome in outcomes[decision.Beat])
                    {
                        SagaAnnalsEcho echo = outcome.AnnalsEcho!;
                        SagaRoadMeal meal = echo.RoadMeal!;
                        if ((meal.Region is null || meal.Region == decision.Region)
                            && (decision.EchoBeat is { } recorded ? recorded == outcome.Id : decision.Echo == echo.Text))
                        {
                            _ageRoadMeals.Add(site, meal);
                            break;
                        }
                    }
                }
            }
        }

        return _ageRoadMeals.GetValueOrDefault(region);
    }

    /// <summary>Lays the newest ages over the land: barrows of their people, ruins of their seats, haunted fields.</summary>
    private void PlaceAgeSites(ulong seed)
    {
        // Back to the world's own sites first (a loaded snapshot may carry other annals than the setup had).
        if (_sites.Count > _ownSites)
        {
            _sites.RemoveRange(_ownSites, _sites.Count - _ownSites);
        }

        for (int r = 0; r < _sitesIn.Length; r++)
        {
            _sitesIn[r] = _ownSitesIn[r];
        }

        _ageSites.Clear();
        _ageRoadMeals = null;
        if (_legacy is null)
        {
            return;
        }

        int ruinKind = SiteKindIndex(AgeRuinKind);
        int tombKind = SiteKindIndex(AgeTombKind);
        int fieldKind = SiteKindIndex(AgeFieldKind);
        int inscriptionKind = SiteKindIndex(AgeInscriptionKind);
        if (ruinKind < 0 || tombKind < 0 || fieldKind < 0)
        {
            return;
        }

        var marked = new HashSet<int>();
        var inscribed = new HashSet<int>();
        var added = new List<int>[_sitesIn.Length];
        int newest = _legacy.Ages.Count - 1;
        int oldest = Math.Max(0, newest - AgesThatMarkTheLand + 1);
        HashSet<ContentId>? witnessedRegions = _sharedInscriptionLayout ? _legacy.Ages.Skip(oldest)
            .SelectMany(age => age.Decisions).Where(decision => decision.Echo is not null).Select(decision => decision.Region)
            .ToHashSet() : null;
        for (int a = newest; a >= oldest && _ageSites.Count < MaxAgeSites; a--)
        {
            AgeRecord age = _legacy.Ages[a];
            var rng = new DeterministicRandom(seed ^ AgeSalt ^ (0x9E37_79B9_7F4A_7C15UL * (ulong)(age.Number + 1)));
            var placedRelics = new HashSet<int>();

            int tombs = 0;
            for (int p = 0; p < age.People.Count && tombs < TombsPerAge; p++)
            {
                AgePerson person = age.People[p];
                if (Place(AgeSiteKind.Tomb, tombKind, a, p, person.Region, person.Relic, rng))
                {
                    tombs++;
                    if (person.Relic >= 0)
                    {
                        placedRelics.Add(person.Relic);
                    }
                }
            }

            int ruins = 0;
            for (int i = 0; i < age.Realms.Count && ruins < RuinsPerAge; i++)
            {
                int relic = NextRelic(age, placedRelics);
                if (Place(AgeSiteKind.Ruin, ruinKind, a, i, age.Realms[i].Seat, relic, rng))
                {
                    ruins++;
                    if (relic >= 0)
                    {
                        placedRelics.Add(relic);
                    }
                }
            }

            int fields = 0;
            for (int i = 0; i < age.Fields.Count && fields < FieldsPerAge; i++)
            {
                int relic = NextRelic(age, placedRelics);
                if (Place(AgeSiteKind.Field, fieldKind, a, i, age.Fields[i].Region, relic, rng))
                {
                    fields++;
                    if (relic >= 0)
                    {
                        placedRelics.Add(relic);
                    }
                }
            }

            for (int i = 0; i < age.Decisions.Count && _ageSites.Count < MaxAgeSites; i++)
            {
                ContentId region = age.Decisions[i].Region;
                // Old campaigns keep their existing ruin or stone kind, including sites already being delved.
                bool hasEcho = witnessedRegions?.Contains(region)
                    ?? age.Decisions.Any(decision => decision.Region == region && decision.Echo is not null);
                Place(AgeSiteKind.Inscription, hasEcho && inscriptionKind >= 0 ? inscriptionKind : ruinKind, a, i, region, -1, rng);
            }
        }

        var memorialRandom = new DeterministicRandom(seed ^ AgeSalt ^ 0x4D454D4F5249414CUL);
        foreach (MemorialPlacement memorial in _ageMemorials)
        {
            int r = _regionIndex[memorial.Region];
            (int x, int y) = SiteOffset(memorialRandom);
            int site = AddSite(r, inscriptionKind, -1, -1, x, y);
            (added[r] ??= new List<int>()).Add(site);
            _ageSites.Add(new AgeSite(site, memorial.Age, AgeSiteKind.Memorial, memorial.Entry, -1) { Outcome = memorial.Outcome });
        }

        for (int r = 0; r < added.Length; r++)
        {
            if (added[r] is { } list)
            {
                _sitesIn[r] = _ownSitesIn[r].Concat(list).ToArray();
            }
        }

        bool Place(AgeSiteKind kind, int kindIndex, int age, int entry, ContentId region, int relic, DeterministicRandom rng)
        {
            HashSet<int> occupied = kind == AgeSiteKind.Inscription ? inscribed : marked;
            if (_ageSites.Count >= MaxAgeSites || region.Value is null || !_regionIndex.TryGetValue(region, out int r)
                || _regionData[r].IsSea || !occupied.Add(r))
            {
                return false;
            }

            (int x, int y) = SiteOffset(rng);
            int id = AddSite(r, kindIndex, -1, -1, x, y);
            (added[r] ??= new List<int>()).Add(id);
            _ageSites.Add(new AgeSite(id, age, kind, entry, relic));
            return true;
        }
    }

    /// <summary>The age's next relic not yet laid anywhere, or -1.</summary>
    private static int NextRelic(AgeRecord age, HashSet<int> placed)
    {
        for (int i = 0; i < age.Relics.Count; i++)
        {
            if (!placed.Contains(i) && !age.People.Any(p => p.Relic == i))
            {
                return i;
            }
        }

        return -1;
    }

    private int SiteKindIndex(ContentId id)
    {
        for (int k = 0; k < _siteKindDefs.Length; k++)
        {
            if (_siteKindDefs[k].Id == id)
            {
                return k;
            }
        }

        return -1;
    }

    /// <summary>
    /// At the heart of a place of a past age: its relic comes back into the world in the hero's hands, if its kind is
    /// still known and not already in this world. Returns whether a relic was found (the heart then gives no other piece).
    /// </summary>
    private bool TakeAgeRelic(Character hero, Site site)
    {
        if (AgeSiteOf(site) is not { Relic: >= 0 } mark || AgeOf(mark.Age) is not { } age || mark.Relic >= age.Relics.Count)
        {
            return false;
        }

        if (_ageRelics.Any(r => r.Age == mark.Age && r.Relic == mark.Relic))
        {
            return false;
        }

        AgeRelic relic = age.Relics[mark.Relic];
        if (relic.Def.Value is null || !_content.TryGetItem(relic.Def, out ItemDef? def) || def is null || (def.Unique && Exists(def.Id)))
        {
            return false;
        }

        Item item = Forge(def, null);
        item.Renown = Math.Max(0, (int)((long)relic.Renown * RelicRenownKept / 100) - BaseRenown(def));
        item.Marks.Add(new ItemMark(Day, ItemMarkKind.FromPastAge, age.Number));
        _ageRelics.Add((item.Id, mark.Age, mark.Relic));
        GiveTo(item, hero);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AgeRelicFound, site.Region, -1, -1, hero.Faction, hero.Id, Value: item.Id, Amount: age.Number));
        return true;
    }

    // ---------------------------------------------------------------- hash and snapshot

    private void WriteAgesHash(StateHasher hasher)
    {
        if (_legacyBytes is null)
        {
            return;
        }

        hasher.Add(AgeSnapshotTag);
        hasher.Add(_legacyBytes);
        if (_sharedInscriptionLayout)
        {
            hasher.Add(SharedInscriptionVersion);
        }
        if (_ageMemorials.Count > 0)
        {
            hasher.Add(MemorialSnapshotVersion);
            hasher.Add(_ageMemorials.Count);
            foreach (MemorialPlacement memorial in _ageMemorials)
            {
                hasher.Add(memorial.Age);
                hasher.Add(memorial.Entry);
                hasher.Add(memorial.Outcome.Value);
                hasher.Add(memorial.Region.Value);
            }
        }

        hasher.Add(_ageRelics.Count);
        foreach ((int item, int age, int relic) in _ageRelics)
        {
            hasher.Add(item);
            hasher.Add(age);
            hasher.Add(relic);
        }

        WriteMemorialRitesHash(hasher);
    }

    private void WriteMemorialRitesHash(StateHasher hasher)
    {
        if (_memorialRites.Count == 0)
        {
            return;
        }

        int version = MemorialVisitSnapshotVersion;
        hasher.Add(version);
        hasher.Add(_memorialRites.Count);
        foreach (var rite in _memorialRites)
        {
            hasher.Add(rite.Key.Hero);
            hasher.Add(rite.Key.Site);
            hasher.Add(MemorialVisitByte(rite.Value, version));
        }
    }

    private int MemorialVisitSnapshotVersion => _memorialRites.Values.Any(visit => (visit & MemorialVisit.Tended) != 0)
        ? MemorialCareSnapshotVersion : MemorialRitesSnapshotVersion;

    private static byte MemorialVisitByte(MemorialVisit visit, int version) => version == MemorialCareSnapshotVersion
        ? (byte)visit : (byte)(visit == MemorialVisit.Prayed ? 1 : 0);

    private void SaveAges(SimWriter writer)
    {
        if (_legacyBytes is null)
        {
            return;
        }

        var block = new SimWriter();
        int version = _memorialRites.Count > 0 ? MemorialVisitSnapshotVersion
            : _ageMemorials.Count > 0 ? MemorialSnapshotVersion
            : _sharedInscriptionLayout ? SharedInscriptionVersion : OriginalAgeSnapshotVersion;
        block.WriteInt32(version);
        block.WriteBytes(_legacyBytes);
        block.WriteInt32(_ageRelics.Count);
        foreach ((int item, int age, int relic) in _ageRelics)
        {
            block.WriteInt32(item);
            block.WriteInt32(age);
            block.WriteInt32(relic);
        }

        if (version >= MemorialSnapshotVersion)
        {
            block.WriteInt32(_ageMemorials.Count);
            foreach (MemorialPlacement memorial in _ageMemorials)
            {
                block.WriteInt32(memorial.Age);
                block.WriteInt32(memorial.Entry);
                block.WriteString(memorial.Outcome.Value);
                block.WriteString(memorial.Region.Value);
            }
        }

        if (version >= MemorialRitesSnapshotVersion)
        {
            block.WriteInt32(_memorialRites.Count);
            foreach (var rite in _memorialRites)
            {
                block.WriteInt32(rite.Key.Hero);
                block.WriteInt32(rite.Key.Site);
                block.WriteByte(MemorialVisitByte(rite.Value, version));
            }
        }

        writer.WriteUInt32(AgeSnapshotTag);
        writer.WriteBytes(block.ToArray());
    }

    /// <summary>Restores the annals before reading site state. Older saves go directly to the site count.</summary>
    private void LoadAges(SimReader reader)
    {
        _legacy = null;
        _legacyBytes = null;
        _sharedInscriptionLayout = false;
        _ageRelics.Clear();
        _ageMemorials.Clear();
        _memorialRites.Clear();
        if (reader.TryReadTag(AgeSnapshotTag))
        {
            var block = new SimReader(reader.ReadBytes());
            int version = block.ReadInt32();
            if (version is not (OriginalAgeSnapshotVersion or SharedInscriptionVersion or MemorialSnapshotVersion or MemorialRitesSnapshotVersion or MemorialCareSnapshotVersion))
            {
                throw new InvalidDataException("Unknown campaign annals snapshot version.");
            }
            _sharedInscriptionLayout = version >= SharedInscriptionVersion;

            _legacyBytes = block.ReadBytes();
            _legacy = WorldLegacy.FromBytes(_legacyBytes);
            int count = block.ReadInt32();
            if (_legacy.Ages.Count == 0 || count < 0 || count > _items.Count)
            {
                throw new InvalidDataException("Invalid annals or past-age relic count in campaign snapshot.");
            }

            var mapped = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                int item = block.ReadInt32();
                int age = block.ReadInt32();
                int relic = block.ReadInt32();
                if (!mapped.Add(item) || AgeOf(age) is not { } record || relic < 0 || relic >= record.Relics.Count)
                {
                    throw new InvalidDataException("Invalid past-age relic in campaign snapshot.");
                }

                _ageRelics.Add((item, age, relic));
            }

            if (version >= MemorialSnapshotVersion)
            {
                int memorials = block.ReadInt32();
                if (memorials is < 1 or > MaxAgeMemorials || SiteKindIndex(AgeInscriptionKind) < 0)
                {
                    throw new InvalidDataException("Invalid memorial count or site type in campaign snapshot.");
                }

                var placements = new HashSet<(int Age, int Entry)>();
                for (int i = 0; i < memorials; i++)
                {
                    int age = block.ReadInt32();
                    int entry = block.ReadInt32();
                    ContentId outcome = ContentId.Parse(block.ReadString());
                    ContentId place = ContentId.Parse(block.ReadString());
                    if (!placements.Add((age, entry)) || AgeOf(age) is not { } record || (uint)entry >= (uint)record.Decisions.Count
                        || !_regionIndex.TryGetValue(place, out int region) || _regionData[region].IsSea)
                    {
                        throw new InvalidDataException("Invalid memorial placement in campaign snapshot.");
                    }

                    _ageMemorials.Add(new MemorialPlacement(age, entry, outcome, place));
                }
            }

            if (version >= MemorialRitesSnapshotVersion)
            {
                int rites = block.ReadInt32();
                if (rites < 1 || rites > block.Remaining / 9)
                {
                    throw new InvalidDataException("Invalid memorial rite count in campaign snapshot.");
                }

                for (int i = 0; i < rites; i++)
                {
                    int hero = block.ReadInt32();
                    int site = block.ReadInt32();
                    MemorialVisit visit = version == MemorialCareSnapshotVersion
                        ? (MemorialVisit)block.ReadByte()
                        : block.ReadBool() ? MemorialVisit.Prayed : MemorialVisit.Silent;
                    const MemorialVisit ritesOnly = MemorialVisit.Prayed | MemorialVisit.Silent;
                    const MemorialVisit allowed = ritesOnly | MemorialVisit.Tended;
                    if (hero < 0 || site < 0 || visit == MemorialVisit.None || (visit & ~allowed) != 0
                        || (visit & ritesOnly) == ritesOnly || !_memorialRites.TryAdd((hero, site), visit))
                    {
                        throw new InvalidDataException("Invalid memorial rite in campaign snapshot.");
                    }
                }
            }

            if (!block.EndOfData)
            {
                throw new InvalidDataException("Unexpected data in the campaign annals snapshot.");
            }
        }

        PlaceAgeSites(_ageSeed);
        if (_memorialRites.Keys.Any(rite => CharacterById(rite.Hero) is null || (uint)rite.Site >= (uint)_sites.Count
            || AgeSiteOf(_sites[rite.Site])?.Kind != AgeSiteKind.Memorial))
        {
            throw new InvalidDataException("Unknown hero or site in campaign memorial rites.");
        }
    }
}
