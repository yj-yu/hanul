using System.Text.Json;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content.Json;
using Hanul.Sim.Hashing;

namespace Hanul.Sim.Content;

/// <summary>A content file as bytes plus its path relative to the content root, e.g. core/units/hanmoe_archer.json.</summary>
public readonly record struct ContentFile(string RelativePath, ReadOnlyMemory<byte> Bytes);

/// <summary>Thrown when a content pack is malformed or references something that does not exist.</summary>
public sealed class ContentException : Exception
{
    public ContentException(string path, string message)
        : base($"{path}: {message}")
    {
        Path = path;
    }

    public string Path { get; }
}

/// <summary>
/// All loaded packs, indexed by id and iterated in sorted id order. Server and clients must load the same
/// files; <see cref="Fingerprint"/> lets them check that cheaply before a battle starts, and
/// <see cref="Version"/> is written into replays so an old replay can name the content it needs.
/// </summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, UnitType> _units = new();
    private readonly SortedDictionary<ContentId, Culture> _cultures = new();
    private readonly SortedDictionary<ContentId, Region> _regions = new();
    private readonly SortedDictionary<ContentId, Scenario> _scenarios = new();
    private readonly SortedDictionary<ContentId, Calendar> _calendars = new();
    private readonly SortedDictionary<ContentId, Folk> _peoples = new();
    private readonly SortedDictionary<ContentId, ItemDef> _items = new();
    private readonly SortedDictionary<ContentId, ItemSetDef> _itemSets = new();
    private readonly SortedDictionary<ContentId, BackgroundDef> _backgrounds = new();
    private readonly SortedDictionary<ContentId, OathDef> _oaths = new();
    private readonly SortedDictionary<ContentId, SkillPathDef> _skillPaths = new();
    private readonly SortedDictionary<ContentId, AchievementDef> _achievements = new();
    private readonly SortedDictionary<ContentId, FestivalDef> _festivals = new();
    private readonly SortedDictionary<ContentId, FeastDef> _feasts = new();
    private readonly SortedDictionary<ContentId, StoryDef> _stories = new();
    private readonly SortedDictionary<ContentId, LegendDef> _legends = new();
    private readonly SortedDictionary<ContentId, CardRivalDef> _cardRivals = new();
    private readonly SortedDictionary<ContentId, WantedDef> _wanted = new();
    private readonly SortedDictionary<ContentId, BreedDef> _breeds = new();
    private readonly SortedDictionary<ContentId, OmenDef> _omens = new();
    private readonly SortedDictionary<ContentId, DojoDef> _dojos = new();
    private readonly SortedDictionary<ContentId, FowlDef> _fowls = new();
    private readonly SortedDictionary<ContentId, WrestlerDef> _wrestlers = new();
    private readonly SortedDictionary<ContentId, PoemDef> _poems = new();
    private readonly SortedDictionary<ContentId, CampGameDef> _campGames = new();
    private readonly SortedDictionary<ContentId, ProclamationDef> _proclamations = new();
    private readonly SortedDictionary<ContentId, RevelDef> _revels = new();
    private readonly SortedDictionary<ContentId, KindnessDef> _kindnesses = new();
    private readonly SortedDictionary<ContentId, RiteDef> _rites = new();
    private readonly SortedDictionary<ContentId, TreasureDef> _treasures = new();
    private readonly SortedDictionary<ContentId, QuarryDef> _quarries = new();
    private readonly SortedDictionary<ContentId, FeastIncidentDef> _feastIncidents = new();
    private readonly SortedDictionary<ContentId, MonsterDef> _monsters = new();
    private readonly SortedDictionary<ContentId, Continent> _continents = new();
    private readonly SortedDictionary<ContentId, Good> _goods = new();
    private readonly SortedDictionary<ContentId, CourtEventDef> _courtEvents = new();
    private readonly SortedDictionary<ContentId, BloodTraitDef> _bloodTraits = new();
    private readonly SortedDictionary<ContentId, QuestDef> _quests = new();
    private readonly List<PackManifest> _packs = new();

    private ContentDatabase()
    {
    }

    public IReadOnlyList<PackManifest> Packs => _packs;

    /// <summary>Pack ids and content versions, e.g. <c>core@1+frostsea@3</c>.</summary>
    public string Version => string.Join("+", _packs.Select(p => $"{p.Id}@{p.ContentVersion}"));

    /// <summary>xxHash64 over every file (sorted path, then bytes).</summary>
    public ulong Fingerprint { get; private set; }

    // Alternative lessons add campaign choices. Existing battle snapshots already carry each general's full skill data.
    internal ulong FingerprintBeforePracticeAlternatives { get; private set; }

    public IEnumerable<UnitType> Units => _units.Values;

    public IEnumerable<Culture> Cultures => _cultures.Values;

    public UnitType GetUnit(ContentId id) =>
        _units.TryGetValue(id, out UnitType? unit) ? unit : throw new KeyNotFoundException($"Unknown unit {id}.");

    public bool TryGetUnit(ContentId id, out UnitType? unit) => _units.TryGetValue(id, out unit);

    public Culture GetCulture(ContentId id) =>
        _cultures.TryGetValue(id, out Culture? culture) ? culture : throw new KeyNotFoundException($"Unknown culture {id}.");

    public bool TryGetCulture(ContentId id, out Culture? culture) => _cultures.TryGetValue(id, out culture);

    /// <summary>Campaign regions in ascending id order; the campaign world numbers them in this order.</summary>
    public IEnumerable<Region> Regions => _regions.Values;

    public Region GetRegion(ContentId id) =>
        _regions.TryGetValue(id, out Region? region) ? region : throw new KeyNotFoundException($"Unknown region {id}.");

    public bool TryGetRegion(ContentId id, out Region? region) => _regions.TryGetValue(id, out region);

    /// <summary>The regions a scenario plays on, in ascending id order: its list, else the regions of its continents, else all.</summary>
    public IReadOnlyList<Region> RegionsOf(Scenario scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        if (scenario.Regions is { } listed)
        {
            return listed.Select(GetRegion).OrderBy(r => r.Id).ToList();
        }

        if (scenario.Continents is { } continents)
        {
            return _regions.Values.Where(r => r.Continent is { } c && continents.Contains(c)).ToList();
        }

        return _regions.Values.ToList();
    }

    /// <summary>Landmasses and oceans in ascending id order.</summary>
    public IEnumerable<Continent> Continents => _continents.Values;

    public Continent GetContinent(ContentId id) =>
        _continents.TryGetValue(id, out Continent? continent) ? continent : throw new KeyNotFoundException($"Unknown continent {id}.");

    /// <summary>Trade goods in ascending id order.</summary>
    public IEnumerable<Good> Goods => _goods.Values;

    public Good GetGood(ContentId id) =>
        _goods.TryGetValue(id, out Good? good) ? good : throw new KeyNotFoundException($"Unknown good {id}.");

    /// <summary>Campaign scenarios in ascending id order.</summary>
    public IEnumerable<Scenario> Scenarios => _scenarios.Values;

    public Scenario GetScenario(ContentId id) =>
        _scenarios.TryGetValue(id, out Scenario? scenario) ? scenario : throw new KeyNotFoundException($"Unknown scenario {id}.");

    public bool TryGetScenario(ContentId id, out Scenario? scenario) => _scenarios.TryGetValue(id, out scenario);

    /// <summary>Calendars in ascending id order; a scenario that names none runs on the first.</summary>
    public IEnumerable<Calendar> Calendars => _calendars.Values;

    public Calendar GetCalendar(ContentId id) =>
        _calendars.TryGetValue(id, out Calendar? calendar) ? calendar : throw new KeyNotFoundException($"Unknown calendar {id}.");

    public bool TryGetCalendar(ContentId id, out Calendar? calendar) => _calendars.TryGetValue(id, out calendar);

    /// <summary>Units of one culture in ascending id order.</summary>
    public IReadOnlyList<UnitType> UnitsOf(ContentId culture) =>
        _units.Values.Where(u => u.Culture == culture).ToList();

    /// <summary>The peoples (맥겨레) in sorted id order.</summary>
    public IEnumerable<Folk> Peoples => _peoples.Values;

    public Folk GetPeople(ContentId id) =>
        _peoples.TryGetValue(id, out Folk? people) ? people : throw new KeyNotFoundException($"Unknown people {id}.");

    public bool TryGetPeople(ContentId id, out Folk? people) => _peoples.TryGetValue(id, out people);

    /// <summary>Whether an id names a people rather than a culture; a unit's <see cref="UnitType.Culture"/> may be either.</summary>
    public bool IsPeople(ContentId id) => _peoples.ContainsKey(id);

    /// <summary>The kinds of item in sorted id order; the campaign draws loot and heirlooms from this list.</summary>
    public IEnumerable<ItemDef> Items => _items.Values;

    public IEnumerable<ItemSetDef> ItemSets => _itemSets.Values;

    /// <summary>Backgrounds of the road, in id order.</summary>
    public IEnumerable<BackgroundDef> Backgrounds => _backgrounds.Values;

    public bool TryGetBackground(ContentId id, out BackgroundDef? background) => _backgrounds.TryGetValue(id, out background);

    /// <summary>Culture skill paths and signature techniques, in id order.</summary>
    public IReadOnlyList<SkillPathDef> SkillPathList => _skillPathList ??= _skillPaths.Values.ToList();

    internal IReadOnlyList<SkillPathDef> CultureSkillPaths => _cultureSkillPaths ??=
        SkillPathList.Where(path => !path.TechniqueOnly).ToList();

    private List<SkillPathDef>? _skillPathList;
    private List<SkillPathDef>? _cultureSkillPaths;

    /// <summary>Oaths a hero may swear, in id order.</summary>
    public IEnumerable<OathDef> Oaths => _oaths.Values;

    public bool TryGetOath(ContentId id, out OathDef? oath) => _oaths.TryGetValue(id, out oath);

    /// <summary>Achievements remembered across campaigns, in id order.</summary>
    public IEnumerable<AchievementDef> Achievements => _achievements.Values;

    /// <summary>Festivals courts keep through the year, in id order.</summary>
    public IEnumerable<FestivalDef> Festivals => _festivals.Values;

    /// <summary>Wordings of courts' wanted notices, in id order.</summary>
    public IEnumerable<WantedDef> Wanted => _wanted.Values;

    /// <summary>The horse lines, in id order.</summary>
    public IEnumerable<BreedDef> Breeds => _breeds.Values;

    /// <summary>The fortunes tellers read, in id order.</summary>
    public IEnumerable<OmenDef> Omens => _omens.Values;

    /// <summary>The game courts hunt, in id order.</summary>
    public IEnumerable<QuarryDef> Quarries => _quarries.Values;

    /// <summary>The training halls a hero may study at, in id order.</summary>
    public IEnumerable<DojoDef> Dojos => _dojos.Values;

    /// <summary>The fighting-cock lines of the town cockpits, in id order.</summary>
    public IEnumerable<FowlDef> Fowls => _fowls.Values;

    /// <summary>The town wrestling champions, in id order.</summary>
    public IEnumerable<WrestlerDef> Wrestlers => _wrestlers.Values;

    /// <summary>The themes of the court poetry gatherings, in id order.</summary>
    public IEnumerable<PoemDef> Poems => _poems.Values;

    /// <summary>The games generals hold in camp between battles, in id order.</summary>
    public IEnumerable<CampGameDef> CampGames => _campGames.Values;

    /// <summary>War proclamations generals read to their armies, in id order.</summary>
    public IEnumerable<ProclamationDef> Proclamations => _proclamations.Values;

    /// <summary>Customs for sharing the spoils of a won battle, in id order.</summary>
    public IEnumerable<RevelDef> Revels => _revels.Values;

    /// <summary>Good turns heroes do for towns, in id order.</summary>
    public IEnumerable<KindnessDef> Kindnesses => _kindnesses.Values;

    /// <summary>Memorial rites for haunted battlefields, in id order.</summary>
    public IEnumerable<RiteDef> Rites => _rites.Values;

    /// <summary>The hidden treasures whose torn maps heroes piece together, in id order.</summary>
    public IEnumerable<TreasureDef> Treasures => _treasures.Values;

    /// <summary>Tavern card players, in id order.</summary>
    public IEnumerable<CardRivalDef> CardRivals => _cardRivals.Values;

    /// <summary>Companions' pasts that surface once they trust the hero, in id order.</summary>
    public IEnumerable<StoryDef> Stories => _stories.Values;

    /// <summary>Kinds of legend people may have told about themselves, in id order.</summary>
    public IEnumerable<LegendDef> Legends => _legends.Values;


    /// <summary>Feasts courts throw, in id order.</summary>
    public IEnumerable<FeastDef> Feasts => _feasts.Values;

    /// <summary>Things that befall a guest at a feast, in id order.</summary>
    public IEnumerable<FeastIncidentDef> FeastIncidents => _feastIncidents.Values;

    /// <summary>Beasts that may settle in the wild lands, in id order.</summary>
    public IEnumerable<MonsterDef> Monsters => _monsters.Values;

    public bool TryGetItemSet(ContentId id, out ItemSetDef? set) => _itemSets.TryGetValue(id, out set);

    public ItemDef GetItem(ContentId id) =>
        _items.TryGetValue(id, out ItemDef? item) ? item : throw new KeyNotFoundException($"Unknown item {id}.");

    public bool TryGetItem(ContentId id, out ItemDef? item) => _items.TryGetValue(id, out item);

    /// <summary>Court events in id order.</summary>
    public IEnumerable<CourtEventDef> CourtEvents => _courtEvents.Values;

    public CourtEventDef GetCourtEvent(ContentId id) =>
        _courtEvents.TryGetValue(id, out CourtEventDef? def) ? def : throw new KeyNotFoundException($"Unknown court event {id}.");

    public bool TryGetCourtEvent(ContentId id, out CourtEventDef? def) => _courtEvents.TryGetValue(id, out def);

    /// <summary>Blood traits in id order.</summary>
    public IEnumerable<BloodTraitDef> BloodTraits => _bloodTraits.Values;

    /// <summary>Quests of the road in id order.</summary>
    public IEnumerable<QuestDef> Quests => _quests.Values;

    public QuestDef GetQuest(ContentId id) =>
        _quests.TryGetValue(id, out QuestDef? def) ? def : throw new KeyNotFoundException($"Unknown quest {id}.");

    public bool TryGetQuest(ContentId id, out QuestDef? def) => _quests.TryGetValue(id, out def);

    /// <summary>Loads every pack folder (any folder holding pack.json) under <paramref name="contentRoot"/>.</summary>
    public static ContentDatabase LoadDirectory(string contentRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(contentRoot);
        string root = System.IO.Path.GetFullPath(contentRoot);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Content root '{root}' does not exist.");
        }

        var files = new List<ContentFile>();
        foreach (string packDir in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
        {
            if (!File.Exists(System.IO.Path.Combine(packDir, "pack.json")))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(packDir, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string relative = System.IO.Path.GetRelativePath(root, file).Replace('\\', '/');
                files.Add(new ContentFile(relative, File.ReadAllBytes(file)));
            }
        }

        return Load(files);
    }

    /// <summary>Loads packs from in-memory files; the entry point for embedded content and tests.</summary>
    public static ContentDatabase Load(IEnumerable<ContentFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        List<ContentFile> sorted = files.OrderBy(f => f.RelativePath, StringComparer.Ordinal).ToList();

        var db = new ContentDatabase();
        var hasher = new StateHasher();
        var beforePracticeAlternatives = new StateHasher();
        var manifests = new Dictionary<string, PackManifest>(StringComparer.Ordinal);

        foreach (ContentFile file in sorted)
        {
            hasher.Add(file.RelativePath);
            hasher.Add(file.Bytes.Span);
            if (PathParts(file.RelativePath) is not [_, "skillpaths", _] || !Parse<SkillPathDef>(file).PracticeAlternative)
            {
                beforePracticeAlternatives.Add(file.RelativePath);
                beforePracticeAlternatives.Add(file.Bytes.Span);
            }
            if (PathParts(file.RelativePath) is [_, "pack.json"])
            {
                PackManifest manifest = Parse<PackManifest>(file);
                string folder = PathParts(file.RelativePath)[0];
                if (manifest.Id != folder)
                {
                    throw new ContentException(file.RelativePath, $"pack id '{manifest.Id}' must match its folder '{folder}'.");
                }

                manifests.Add(folder, manifest);
            }
        }

        db.Fingerprint = hasher.Finish();
        db.FingerprintBeforePracticeAlternatives = beforePracticeAlternatives.Finish();

        foreach (PackManifest manifest in manifests.Values.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            foreach (string dependency in manifest.Dependencies)
            {
                if (!manifests.ContainsKey(dependency))
                {
                    throw new ContentException($"{manifest.Id}/pack.json", $"depends on missing pack '{dependency}'.");
                }
            }

            db._packs.Add(manifest);
        }

        foreach (ContentFile file in sorted)
        {
            string[] parts = PathParts(file.RelativePath);
            if (parts.Length != 3 || !manifests.TryGetValue(parts[0], out PackManifest? pack))
            {
                continue;
            }

            string fileName = System.IO.Path.GetFileNameWithoutExtension(parts[2]);
            switch (parts[1])
            {
                case "cultures":
                {
                    Culture culture = Parse<Culture>(file);
                    CheckId(file, culture.Id, pack.Namespace, "culture", fileName);
                    if (!db._cultures.TryAdd(culture.Id, culture))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate culture id {culture.Id}.");
                    }

                    break;
                }

                case "units":
                {
                    UnitType unit = Parse<UnitType>(file);
                    CheckId(file, unit.Id, pack.Namespace, "unit", fileName);
                    if (!db._units.TryAdd(unit.Id, unit))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate unit id {unit.Id}.");
                    }

                    break;
                }

                case "regions":
                {
                    Region region = Parse<Region>(file);
                    CheckId(file, region.Id, pack.Namespace, "region", fileName);
                    if (!db._regions.TryAdd(region.Id, region))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate region id {region.Id}.");
                    }

                    break;
                }

                case "scenarios":
                {
                    Scenario scenario = Parse<Scenario>(file);
                    CheckId(file, scenario.Id, pack.Namespace, "scenario", fileName);
                    if (!db._scenarios.TryAdd(scenario.Id, scenario))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate scenario id {scenario.Id}.");
                    }

                    break;
                }

                case "calendars":
                {
                    Calendar calendar = Parse<Calendar>(file);
                    CheckId(file, calendar.Id, pack.Namespace, "calendar", fileName);
                    if (!db._calendars.TryAdd(calendar.Id, calendar))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate calendar id {calendar.Id}.");
                    }

                    break;
                }

                case "peoples":
                {
                    Folk people = Parse<Folk>(file);
                    CheckId(file, people.Id, pack.Namespace, "people", fileName);
                    if (!db._peoples.TryAdd(people.Id, people))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate people id {people.Id}.");
                    }

                    break;
                }

                case "continents":
                {
                    Continent continent = Parse<Continent>(file);
                    CheckId(file, continent.Id, pack.Namespace, "continent", fileName);
                    if (!db._continents.TryAdd(continent.Id, continent))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate continent id {continent.Id}.");
                    }

                    break;
                }

                case "goods":
                {
                    Good good = Parse<Good>(file);
                    CheckId(file, good.Id, pack.Namespace, "good", fileName);
                    if (good.Value < 0)
                    {
                        throw new ContentException(file.RelativePath, "a good cannot be worth less than nothing.");
                    }

                    if (!db._goods.TryAdd(good.Id, good))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate good id {good.Id}.");
                    }

                    break;
                }

                case "items":
                {
                    ItemDef item = Parse<ItemDef>(file);
                    CheckId(file, item.Id, pack.Namespace, "item", fileName);
                    if (!db._items.TryAdd(item.Id, item))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate item id {item.Id}.");
                    }

                    break;
                }

                case "skillpaths":
                {
                    SkillPathDef path = Parse<SkillPathDef>(file);
                    CheckId(file, path.Id, pack.Namespace, "skillpath", fileName);
                    SkillPathRank r = path.PerRank;
                    if (Math.Abs(r.Power) > 15 || Math.Abs(r.Radius) > 15 || Math.Abs(r.Cooldown) > 15 || Math.Abs(r.Duration) > 25 || Math.Abs(r.Stamina) > 25)
                    {
                        throw new ContentException(file.RelativePath, "a skill path may move a number at most 15% a rank (25% for duration and stamina).");
                    }

                    if (!db._skillPaths.TryAdd(path.Id, path))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate skill path id {path.Id}.");
                    }

                    break;
                }

                case "oaths":
                {
                    OathDef oath = Parse<OathDef>(file);
                    CheckId(file, oath.Id, pack.Namespace, "oath", fileName);
                    foreach (string key in oath.Abilities.Keys.Concat(oath.Reward.Keys))
                    {
                        if (key is not ("valour" or "wisdom" or "command" or "governance" or "charm"))
                        {
                            throw new ContentException(file.RelativePath, $"oath names unknown ability {key}.");
                        }
                    }

                    if (oath.Kind is OathKind.Victories or OathKind.Renown && oath.Goal <= 0)
                    {
                        throw new ContentException(file.RelativePath, "an oath to win or to make a name needs a goal.");
                    }

                    if (oath.RewardPiety is < 0 or > 100 || oath.ReliefGiftFood is < 0 or > 60
                        || (oath.Kind == OathKind.ReliefDelivery && oath.ReliefGiftFood == 0)
                        || (oath.Kind != OathKind.ReliefDelivery && oath.ReliefGiftFood != 0))
                    {
                        throw new ContentException(file.RelativePath, "invalid oath piety reward or relief gift.");
                    }

                    if (!db._oaths.TryAdd(oath.Id, oath))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate oath id {oath.Id}.");
                    }

                    break;
                }

                case "monsters":
                {
                    MonsterDef monster = Parse<MonsterDef>(file);
                    CheckId(file, monster.Id, pack.Namespace, "monster", fileName);
                    foreach (string terrain in monster.Terrains)
                    {
                        if (!Enum.TryParse(terrain, ignoreCase: true, out Terrain _) || int.TryParse(terrain, out _))
                        {
                            throw new ContentException(file.RelativePath, $"monster settles on unknown terrain {terrain}.");
                        }
                    }

                    if (monster.Might < 1 || monster.Ravage < 0 || monster.Bounty < 0 || monster.Days < 1)
                    {
                        throw new ContentException(file.RelativePath, "a monster needs might and days from 1 and no negative ravage or bounty.");
                    }

                    if (!db._monsters.TryAdd(monster.Id, monster))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate monster id {monster.Id}.");
                    }

                    break;
                }

                case "festivals":
                {
                    FestivalDef festival = Parse<FestivalDef>(file);
                    CheckId(file, festival.Id, pack.Namespace, "festival", fileName);
                    if (festival.Contest is not (null or "valour" or "wisdom" or "command" or "governance" or "charm"))
                    {
                        throw new ContentException(file.RelativePath, $"festival contest names unknown ability {festival.Contest}.");
                    }

                    if (festival.Day < 1 || festival.Cost < 0 || festival.Purse < 0 || festival.Calm < 0)
                    {
                        throw new ContentException(file.RelativePath, "a festival needs a day from 1 and no negative cost, purse or calm.");
                    }

                    if (!db._festivals.TryAdd(festival.Id, festival))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate festival id {festival.Id}.");
                    }

                    break;
                }

                case "wanted":
                {
                    WantedDef notice = Parse<WantedDef>(file);
                    CheckId(file, notice.Id, pack.Namespace, "wanted", fileName);
                    if (notice.RewardPercent < 100 || notice.Days <= 0)
                    {
                        throw new ContentException(file.RelativePath, "a wanted notice offers at least the plain bounty (rewardPercent from 100) for some days.");
                    }

                    if (!db._wanted.TryAdd(notice.Id, notice))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate wanted notice id {notice.Id}.");
                    }

                    break;
                }

                case "treasures":
                {
                    TreasureDef treasure = Parse<TreasureDef>(file);
                    CheckId(file, treasure.Id, pack.Namespace, "treasure", fileName);
                    if (treasure.Pieces is < 2 or > 5 || treasure.Silver is < 0 or > 5000)
                    {
                        throw new ContentException(file.RelativePath, "a treasure map tears into 2 to 5 pieces and hides 0 to 5000 silver.");
                    }

                    if (!db._treasures.TryAdd(treasure.Id, treasure))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate treasure id {treasure.Id}.");
                    }

                    break;
                }

                case "poems":
                {
                    PoemDef poem = Parse<PoemDef>(file);
                    CheckId(file, poem.Id, pack.Namespace, "poem", fileName);
                    if (poem.Difficulty is < 0 or > 30 || poem.Mood is not ("war" or "court" or "nature" or "love"))
                    {
                        throw new ContentException(file.RelativePath, "a poetry theme needs difficulty 0 to 30 and a mood of war, court, nature or love.");
                    }

                    if (!db._poems.TryAdd(poem.Id, poem))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate poetry theme id {poem.Id}.");
                    }

                    break;
                }

                case "rites":
                {
                    RiteDef rite = Parse<RiteDef>(file);
                    CheckId(file, rite.Id, pack.Namespace, "rite", fileName);
                    if (rite.Cost is < 10 or > 80 || rite.Bloom is < 20 or > 60)
                    {
                        throw new ContentException(file.RelativePath, "a memorial rite needs a cost of 10 to 80 and bloom of 20 to 60 days.");
                    }

                    if (!db._rites.TryAdd(rite.Id, rite))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate memorial rite id {rite.Id}.");
                    }

                    break;
                }

                case "kindnesses":
                {
                    KindnessDef kindness = Parse<KindnessDef>(file);
                    CheckId(file, kindness.Id, pack.Namespace, "kindness", fileName);
                    if (kindness.Cost < 1 || kindness.Gratitude is < 2 or > 20)
                    {
                        throw new ContentException(file.RelativePath, "a good turn needs a cost of at least 1 and gratitude 2 to 20.");
                    }

                    if (!db._kindnesses.TryAdd(kindness.Id, kindness))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate good turn id {kindness.Id}.");
                    }

                    break;
                }

                case "revels":
                {
                    RevelDef revel = Parse<RevelDef>(file);
                    CheckId(file, revel.Id, pack.Namespace, "revel", fileName);
                    if (revel.Keep is < 0 or > 100 || revel.Morale is < -10 or > 20 || revel.Fatigue is < 0 or > 15)
                    {
                        throw new ContentException(file.RelativePath, "a spoils custom needs keep 0 to 100, morale -10 to 20 and fatigue 0 to 15.");
                    }

                    if (!db._revels.TryAdd(revel.Id, revel))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate spoils custom id {revel.Id}.");
                    }

                    break;
                }

                case "proclamations":
                {
                    ProclamationDef proclamation = Parse<ProclamationDef>(file);
                    CheckId(file, proclamation.Id, pack.Namespace, "proclamation", fileName);
                    if (proclamation.Morale is < 3 or > 12 || proclamation.Recruits is < 0 or > 10 || proclamation.Cost < 0)
                    {
                        throw new ContentException(file.RelativePath, "a war proclamation needs morale 3 to 12, recruits 0 to 10 and a cost of at least 0.");
                    }

                    if (!db._proclamations.TryAdd(proclamation.Id, proclamation))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate war proclamation id {proclamation.Id}.");
                    }

                    break;
                }

                case "campgames":
                {
                    CampGameDef game = Parse<CampGameDef>(file);
                    CheckId(file, game.Id, pack.Namespace, "campgame", fileName);
                    if (game.Morale is < 5 or > 30 || game.Fatigue is < 0 or > 30 || game.Cost < 0
                        || game.Ability is not ("valour" or "wisdom" or "command" or "governance" or "charm"))
                    {
                        throw new ContentException(file.RelativePath, "a camp game needs morale 5 to 30, fatigue 0 to 30, a cost of at least 0 and one of the five abilities.");
                    }

                    if (!db._campGames.TryAdd(game.Id, game))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate camp game id {game.Id}.");
                    }

                    break;
                }

                case "wrestlers":
                {
                    WrestlerDef wrestler = Parse<WrestlerDef>(file);
                    CheckId(file, wrestler.Id, pack.Namespace, "wrestler", fileName);
                    if (wrestler.Strength is < 20 or > 70 || wrestler.Prize <= 0)
                    {
                        throw new ContentException(file.RelativePath, "a wrestling champion needs strength 20 to 70 and a positive prize.");
                    }

                    if (!db._wrestlers.TryAdd(wrestler.Id, wrestler))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate wrestling champion id {wrestler.Id}.");
                    }

                    break;
                }

                case "fowls":
                {
                    FowlDef fowl = Parse<FowlDef>(file);
                    CheckId(file, fowl.Id, pack.Namespace, "fowl", fileName);
                    if (fowl.Power is < 10 or > 80 || fowl.Growth is < 0 or > 40 || fowl.Price <= 0)
                    {
                        throw new ContentException(file.RelativePath, "a fighting-cock line needs strength 10 to 80, growth 0 to 40 and a positive price.");
                    }

                    if (!db._fowls.TryAdd(fowl.Id, fowl))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate fighting-cock line id {fowl.Id}.");
                    }

                    break;
                }

                case "dojos":
                {
                    DojoDef dojo = Parse<DojoDef>(file);
                    CheckId(file, dojo.Id, pack.Namespace, "dojo", fileName);
                    if (dojo.Fee <= 0 || dojo.Days is < 1 or > 30 || dojo.Gain is < 1 or > 5 || dojo.Cap is < 20 or > 100 || dojo.Stress is < -20 or > 20
                        || dojo.Ability is not ("valour" or "wisdom" or "command" or "governance" or "charm"))
                    {
                        throw new ContentException(file.RelativePath, "a training hall teaches one of the five abilities for a positive fee over 1 to 30 days, raising it 1 to 5 up to a cap of 20 to 100, with stress -20 to 20.");
                    }

                    if (!db._dojos.TryAdd(dojo.Id, dojo))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate training hall id {dojo.Id}.");
                    }

                    break;
                }

                case "quarries":
                {
                    QuarryDef quarry = Parse<QuarryDef>(file);
                    CheckId(file, quarry.Id, pack.Namespace, "quarry", fileName);
                    if (quarry.Difficulty <= 0 || quarry.Fame < 0 || quarry.Silver < 0 || quarry.Danger is < 0 or > 30)
                    {
                        throw new ContentException(file.RelativePath, "a quarry needs a positive difficulty, no negative renown or silver, and danger 0 to 30.");
                    }

                    if (!db._quarries.TryAdd(quarry.Id, quarry))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate quarry id {quarry.Id}.");
                    }

                    break;
                }

                case "omens":
                {
                    OmenDef omen = Parse<OmenDef>(file);
                    CheckId(file, omen.Id, pack.Namespace, "omen", fileName);
                    if (omen.Days is < 1 or > 60 || omen.CardEdge is < -2 or > 2 || omen.Race is < -20 or > 20 || omen.Story is < -20 or > 20 || omen.Stress is < -20 or > 20)
                    {
                        throw new ContentException(file.RelativePath, "a fortune holds 1 to 60 days, bends cards by -2 to 2, races and stories by -20 to 20 and stress by -20 to 20.");
                    }

                    if (!db._omens.TryAdd(omen.Id, omen))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate fortune id {omen.Id}.");
                    }

                    break;
                }

                case "breeds":
                {
                    BreedDef breed = Parse<BreedDef>(file);
                    CheckId(file, breed.Id, pack.Namespace, "breed", fileName);
                    if (breed.Speed is < 0 or > 100 || breed.Stamina is < 0 or > 100 || breed.Price <= 0)
                    {
                        throw new ContentException(file.RelativePath, "a horse line needs speed and stamina 0 to 100 and a positive price.");
                    }

                    if (!db._breeds.TryAdd(breed.Id, breed))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate horse line id {breed.Id}.");
                    }

                    break;
                }

                case "card_rivals":
                {
                    CardRivalDef rival = Parse<CardRivalDef>(file);
                    CheckId(file, rival.Id, pack.Namespace, "rival", fileName);
                    if (rival.Skill is < 0 or > 4 || rival.Stake <= 0 || rival.Fame < 0)
                    {
                        throw new ContentException(file.RelativePath, "a card player needs skill 0 to 4, a positive stake and no negative fame.");
                    }

                    if (!db._cardRivals.TryAdd(rival.Id, rival))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate card player id {rival.Id}.");
                    }

                    break;
                }

                case "legends":
                {
                    LegendDef legend = Parse<LegendDef>(file);
                    CheckId(file, legend.Id, pack.Namespace, "legend", fileName);
                    if (legend.Ability is not ("valour" or "wisdom" or "command" or "governance" or "charm"))
                    {
                        throw new ContentException(file.RelativePath, $"legend grows with unknown ability {legend.Ability}.");
                    }

                    if (legend.Cost < 0 || legend.MinFame < 0 || legend.Strength < 0 || legend.SpreadDays < 1 || legend.Regions < 2
                        || legend.FameEvery < 0 || legend.PrestigeEvery < 0 || legend.CompleteFame < 0 || legend.CompletePrestige < 0)
                    {
                        throw new ContentException(file.RelativePath, "a legend's numbers are never negative, it spreads at least every day and reaches at least two towns.");
                    }

                    if (!db._legends.TryAdd(legend.Id, legend))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate legend id {legend.Id}.");
                    }

                    break;
                }

                case "stories":
                {
                    StoryDef story = Parse<StoryDef>(file);
                    CheckId(file, story.Id, pack.Namespace, "story", fileName);
                    if (story.Ability is not ("valour" or "wisdom" or "command" or "governance" or "charm"))
                    {
                        throw new ContentException(file.RelativePath, $"story tests unknown ability {story.Ability}.");
                    }

                    if (story.Cost < 0 || story.Loyalty < 0 || story.Growth < 0 || story.Fame < 0 || story.Refusal < 0 || story.FailStress < 0)
                    {
                        throw new ContentException(file.RelativePath, "a story's cost, loyalty, growth, fame, refusal and stress are never negative.");
                    }

                    if (!db._stories.TryAdd(story.Id, story))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate story id {story.Id}.");
                    }

                    break;
                }

                case "feasts":
                {
                    FeastDef feast = Parse<FeastDef>(file);
                    CheckId(file, feast.Id, pack.Namespace, "feast", fileName);
                    if (feast.ToastAbility is not ("valour" or "wisdom" or "command" or "governance" or "charm"))
                    {
                        throw new ContentException(file.RelativePath, $"feast toast names unknown ability {feast.ToastAbility}.");
                    }

                    if (feast.Cost < 0 || feast.Calm < 0 || feast.Fame < 0 || feast.Honour < 0 || feast.Snub < 0 || feast.ToastLoyalty < 0 || feast.ToastStress < 0)
                    {
                        throw new ContentException(file.RelativePath, "a feast's cost, calm, fame, honour, snub and toast numbers are never negative.");
                    }

                    if (!db._feasts.TryAdd(feast.Id, feast))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate feast id {feast.Id}.");
                    }

                    break;
                }

                case "incidents":
                {
                    FeastIncidentDef incident = Parse<FeastIncidentDef>(file);
                    CheckId(file, incident.Id, pack.Namespace, "incident", fileName);
                    if (!db._feastIncidents.TryAdd(incident.Id, incident))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate feast incident id {incident.Id}.");
                    }

                    break;
                }

                case "achievements":
                {
                    AchievementDef achievement = Parse<AchievementDef>(file);
                    CheckId(file, achievement.Id, pack.Namespace, "achievement", fileName);
                    if (!Enum.TryParse(achievement.Event, ignoreCase: false, out Campaign.CampaignEventKind _) || int.TryParse(achievement.Event, out _))
                    {
                        throw new ContentException(file.RelativePath, $"achievement counts unknown event {achievement.Event}.");
                    }

                    if (achievement.Count <= 0 || achievement.Silver < 0)
                    {
                        throw new ContentException(file.RelativePath, "an achievement needs a positive count and no negative silver.");
                    }

                    if (!db._achievements.TryAdd(achievement.Id, achievement))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate achievement id {achievement.Id}.");
                    }

                    break;
                }

                case "backgrounds":
                {
                    BackgroundDef background = Parse<BackgroundDef>(file);
                    CheckId(file, background.Id, pack.Namespace, "background", fileName);
                    if (background.Growth is not ("valour" or "wisdom" or "command" or "governance" or "charm"))
                    {
                        throw new ContentException(file.RelativePath, $"background grows unknown ability {background.Growth}.");
                    }

                    if (!db._backgrounds.TryAdd(background.Id, background))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate background id {background.Id}.");
                    }

                    break;
                }

                case "itemsets":
                {
                    ItemSetDef set = Parse<ItemSetDef>(file);
                    CheckId(file, set.Id, pack.Namespace, "itemset", fileName);
                    if (!db._itemSets.TryAdd(set.Id, set))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate item set id {set.Id}.");
                    }

                    break;
                }

                case "bloodlines":
                {
                    BloodTraitDef blood = Parse<BloodTraitDef>(file);
                    CheckId(file, blood.Id, pack.Namespace, "blood", fileName);
                    if (!db._bloodTraits.TryAdd(blood.Id, blood))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate blood trait id {blood.Id}.");
                    }

                    break;
                }

                case "events":
                {
                    CourtEventDef courtEvent = Parse<CourtEventDef>(file);
                    CheckId(file, courtEvent.Id, pack.Namespace, "event", fileName);
                    if (!db._courtEvents.TryAdd(courtEvent.Id, courtEvent))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate court event id {courtEvent.Id}.");
                    }

                    break;
                }

                case "quests":
                {
                    QuestDef quest = Parse<QuestDef>(file);
                    CheckId(file, quest.Id, pack.Namespace, "quest", fileName);
                    if (!db._quests.TryAdd(quest.Id, quest))
                    {
                        throw new ContentException(file.RelativePath, $"duplicate quest id {quest.Id}.");
                    }

                    break;
                }

                default:
                    db.LoadRealm(file, parts[1], pack.Namespace, fileName);
                    break;
            }
        }

        db.Validate();
        return db;
    }

    private static void ValidateGeneral(Culture culture)
    {
        GeneralArchetype? general = culture.General;
        if (general is null)
        {
            return;
        }

        if (general.Hp <= 0 || general.Speed.Sign <= 0 || general.Reach.Sign <= 0 || general.Stamina <= 0)
        {
            throw new ContentException(culture.Id.Value, "general hp, speed, reach and stamina must be positive.");
        }

        if (general.Skills.Count > GeneralArchetype.MaxSkills)
        {
            throw new ContentException(culture.Id.Value, $"a general has at most {GeneralArchetype.MaxSkills} skills.");
        }

        for (int i = 0; i < general.Skills.Count; i++)
        {
            GeneralSkill skill = general.Skills[i];
            if (skill.Cooldown <= 0 || skill.Radius.Sign <= 0 || skill.Stamina < 0 || skill.Power < 0 || skill.Duration < 0)
            {
                throw new ContentException(culture.Id.Value, $"skill {skill.Id} needs a positive cooldown and radius and no negative numbers.");
            }

            for (int j = 0; j < i; j++)
            {
                if (general.Skills[j].Id == skill.Id)
                {
                    throw new ContentException(culture.Id.Value, $"duplicate skill id {skill.Id}.");
                }
            }
        }
    }

    private void Validate()
    {
        var techniqueIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (SkillPathDef path in _skillPaths.Values)
        {
            if (path.PracticeAlternative && !path.TechniqueOnly)
                throw new ContentException(path.Id.Value, "an alternate practice path must be technique-only.");

            if (path.Technique is not { } technique)
            {
                if (path.TechniqueOnly)
                    throw new ContentException(path.Id.Value, "a technique-only path requires a signature technique.");

                continue;
            }

            GeneralSkill skill = technique.Skill;
            if (!TryGetSkill(technique.PracticeSkill, out _)
                || technique.RequiredLevel is < 1 or > Campaign.People.LifeRecord.MaxLevel
                || string.IsNullOrWhiteSpace(skill.Id) || !techniqueIds.Add(skill.Id)
                || skill.Cooldown <= 0 || skill.Radius.Sign <= 0 || skill.Stamina is < 0 or > 100
                || skill.Power < 0 || skill.Duration < 0
                || (skill.Kind is GeneralSkillKind.Bind or GeneralSkillKind.Fog or GeneralSkillKind.Bulwark
                    or GeneralSkillKind.BreakCharge) && skill.Duration == 0
                || skill.Kind == GeneralSkillKind.FieldAid && skill.Power == 0)
            {
                throw new ContentException(path.Id.Value, "invalid training technique, practice requirement, or duplicate technique id.");
            }
        }

        foreach (BloodTraitDef blood in _bloodTraits.Values)
        {
            ValidateBloodTrait(blood);
        }

        foreach (CourtEventDef courtEvent in _courtEvents.Values)
        {
            ValidateCourtEvent(courtEvent);
            foreach (CourtEventOption option in courtEvent.Options)
            {
                if (option.Next is not { } next)
                {
                    continue;
                }

                if (!_courtEvents.TryGetValue(next.Event, out CourtEventDef? step))
                {
                    throw new ContentException(courtEvent.Id.Value, $"leads on to unknown event {next.Event}.");
                }

                if (next.Event == courtEvent.Id || next.Days < 1 || next.Odds is < 1 or > 100)
                {
                    throw new ContentException(courtEvent.Id.Value, "a follow-up must be another event, at least a day on, at odds 1..100.");
                }

                if ((step.Subject == CourtEventSubject.Road) != (courtEvent.Subject == CourtEventSubject.Road))
                {
                    throw new ContentException(courtEvent.Id.Value, $"cannot lead between the road and the court ({next.Event}).");
                }

                if ((step.Other is "displaced" or "shared_shift" or "road_food" or "road_greeting" or "road_directions" or "house_favor" or "house_crown" or "house_feud" or "house_aid" or "house_truce_review" or "house_memorial" or "house_pact_review" or CampaignWorld.HouseMediationMeeting) || (step.Other == "same_traveller" && courtEvent.Other is null))
                {
                    throw new ContentException(courtEvent.Id.Value, $"cannot carry a traveler into {next.Event} without a named source.");
                }
            }
        }

        foreach (MonsterDef monster in _monsters.Values)
        {
            if (monster.Trophy is { } trophy && !_items.ContainsKey(trophy))
            {
                throw new ContentException(monster.Id.Value, $"leaves an unknown trophy {trophy}.");
            }
        }

        foreach (WantedDef notice in _wanted.Values)
        {
            foreach (ContentId culture in notice.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(notice.Id.Value, $"is posted by unknown culture {culture}.");
                }
            }
        }

        foreach (TreasureDef treasure in _treasures.Values)
        {
            foreach (ContentId culture in treasure.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(treasure.Id.Value, $"is hidden in the lands of unknown culture {culture}.");
                }
            }

            if (treasure.Item is { } item && !_items.ContainsKey(item))
            {
                throw new ContentException(treasure.Id.Value, $"hides unknown item {item}.");
            }
        }

        foreach (PoemDef poem in _poems.Values)
        {
            foreach (ContentId culture in poem.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(poem.Id.Value, $"is set at the courts of unknown culture {culture}.");
                }
            }
        }

        foreach (RiteDef rite in _rites.Values)
        {
            foreach (ContentId culture in rite.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(rite.Id.Value, $"is held in the lands of unknown culture {culture}.");
                }
            }
        }

        foreach (KindnessDef kindness in _kindnesses.Values)
        {
            foreach (ContentId culture in kindness.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(kindness.Id.Value, $"is done in the towns of unknown culture {culture}.");
                }
            }
        }

        foreach (RevelDef revel in _revels.Values)
        {
            foreach (ContentId culture in revel.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(revel.Id.Value, $"is kept by the armies of unknown culture {culture}.");
                }
            }
        }

        foreach (ProclamationDef proclamation in _proclamations.Values)
        {
            foreach (ContentId culture in proclamation.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(proclamation.Id.Value, $"is proclaimed by the generals of unknown culture {culture}.");
                }
            }
        }

        foreach (CampGameDef game in _campGames.Values)
        {
            foreach (ContentId culture in game.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(game.Id.Value, $"is played by the armies of unknown culture {culture}.");
                }
            }
        }

        foreach (WrestlerDef wrestler in _wrestlers.Values)
        {
            foreach (ContentId culture in wrestler.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(wrestler.Id.Value, $"wrestles in the towns of unknown culture {culture}.");
                }
            }
        }

        foreach (FowlDef fowl in _fowls.Values)
        {
            foreach (ContentId culture in fowl.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(fowl.Id.Value, $"is sold in the markets of unknown culture {culture}.");
                }
            }
        }

        foreach (DojoDef dojo in _dojos.Values)
        {
            if (dojo.Curriculum is { } course && (!_skills.ContainsKey(course.Skill) || course.Points is < 1 or > 30))
                throw new ContentException(dojo.Id.Value, "curriculum must teach an existing skill and award 1 to 30 practice points.");

            foreach (ContentId culture in dojo.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(dojo.Id.Value, $"stands in the towns of unknown culture {culture}.");
                }
            }
        }

        foreach (QuarryDef quarry in _quarries.Values)
        {
            foreach (ContentId culture in quarry.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(quarry.Id.Value, $"is hunted by unknown culture {culture}.");
                }
            }
        }

        foreach (OmenDef omen in _omens.Values)
        {
            foreach (ContentId culture in omen.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(omen.Id.Value, $"is read by the tellers of unknown culture {culture}.");
                }
            }
        }

        foreach (BreedDef breed in _breeds.Values)
        {
            foreach (ContentId culture in breed.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(breed.Id.Value, $"is sold at the fairs of unknown culture {culture}.");
                }
            }
        }

        foreach (CardRivalDef rival in _cardRivals.Values)
        {
            foreach (ContentId culture in rival.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(rival.Id.Value, $"sits at the tables of unknown culture {culture}.");
                }
            }
        }

        foreach (StoryDef story in _stories.Values)
        {
            foreach (ContentId background in story.Backgrounds)
            {
                if (!_backgrounds.ContainsKey(background))
                {
                    throw new ContentException(story.Id.Value, $"belongs to unknown background {background}.");
                }
            }

            if (story.Follows is { } before && (before == story.Id || !_stories.ContainsKey(before)))
            {
                throw new ContentException(story.Id.Value, $"follows unknown story {before}.");
            }
        }

        foreach (FeastDef feast in _feasts.Values)
        {
            foreach (ContentId culture in feast.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(feast.Id.Value, $"is thrown by unknown culture {culture}.");
                }
            }
        }

        foreach (FestivalDef festival in _festivals.Values)
        {
            foreach (ContentId culture in festival.Cultures)
            {
                if (!_cultures.ContainsKey(culture))
                {
                    throw new ContentException(festival.Id.Value, $"is kept by unknown culture {culture}.");
                }
            }

            if (festival.Observance is { } observance && (!_regions.TryGetValue(observance.Region, out Region? site) || site.IsSea
                || !_saga.TryGetValue(observance.Outcome, out SagaBeatDef? outcome) || outcome.AnnalsEcho is null
                || festival.Contest is not null || festival.Cultures.Count > 0 || observance.Order is < -12 or > 12
                || observance.Rations is < 0 or > Campaign.CampaignWorld.MaxRations || (observance.CurrentAge && outcome.Scope != SagaScope.Hero)))
            {
                throw new ContentException(festival.Id.Value, "a local observance needs a land region and witnessed outcome, with local order from -12 to 12 and travel rations from 0 to 6.");
            }

            if (festival.Observance is { Route: { } route } marking)
            {
                Region origin = _regions[marking.Region];
                if (!_regions.TryGetValue(route.To, out Region? destination) || destination.IsSea || origin.Id == destination.Id
                    || route.TimePercent is < ObservanceRoute.MinTimePercent or > ObservanceRoute.MaxTimePercent
                    || (!origin.Neighbours.Any(link => link.Region == route.To)
                        && !origin.SeasonalLinks.Any(link => link.Region == route.To && link.Season == festival.Season)
                        && !destination.SeasonalLinks.Any(link => link.Region == origin.Id && link.Season == festival.Season)))
                {
                    throw new ContentException(festival.Id.Value, "an observance's route markings need a land link open in its season and a time percent from 75 to 99.");
                }
            }

            if (_calendars.Count > 0 && !_calendars.Values.Any(c => c.Seasons.Any(season => season.Id == festival.Season && festival.Day <= season.Days)))
            {
                throw new ContentException(festival.Id.Value, $"falls on day {festival.Day} of {festival.Season}, which no calendar has.");
            }
        }

        ValidateRealm();
        ValidateLife();
        ValidateExplore();
        ValidateManor();
        ValidateTown();
        ValidateCity();
        ValidateSouls();
        ValidateSaga();
        foreach (QuestDef quest in _quests.Values)
        {
            if (quest.ForeignDestination && (!quest.Story || quest.Kind != QuestKind.Courier))
            {
                throw new ContentException(quest.Id.Value, "a foreign destination belongs to a story courier.");
            }

            if (quest.DestinationTollWrit && (!quest.Story || quest.Kind != QuestKind.Courier || quest.ForeignDestination))
            {
                throw new ContentException(quest.Id.Value, "a toll writ belongs to a story courier with a domestic destination.");
            }

            if (quest.DestinationLostLore is { } lost && (!quest.DestinationTollWrit || !_lore.ContainsKey(lost)))
            {
                throw new ContentException(quest.Id.Value, "a lost destination record requires a toll writ and known lore.");
            }

            if (quest.Kind == QuestKind.Escort && quest.NeedsMen <= 0)
            {
                throw new ContentException(quest.Id.Value, "an escort needs men; set needsMen.");
            }

            if (quest.Kind != QuestKind.Escort && quest.NeedsMen > 0)
            {
                throw new ContentException(quest.Id.Value, "only an escort needs men.");
            }

            if (quest.Ability is { } ability && ability is not ("valour" or "wisdom" or "command" or "governance" or "charm"))
            {
                throw new ContentException(quest.Id.Value, $"unknown ability '{ability}'.");
            }

            if (quest.Culture is { } questCulture && !_cultures.ContainsKey(questCulture))
            {
                throw new ContentException(quest.Id.Value, $"unknown culture {questCulture}.");
            }

            if (quest.RewardItem is { } prize && !_items.ContainsKey(prize))
            {
                throw new ContentException(quest.Id.Value, $"rewards unknown item {prize}.");
            }

            foreach (ContentId lore in quest.RewardLore)
            {
                if (!_lore.ContainsKey(lore))
                {
                    throw new ContentException(quest.Id.Value, $"rewards unknown lore {lore}.");
                }
            }

            foreach (QuestFollowUp next in quest.FollowUps)
            {
                if (next.Quest == quest.Id)
                {
                    throw new ContentException(quest.Id.Value, "a quest cannot follow itself.");
                }

                if (!_quests.ContainsKey(next.Quest))
                {
                    throw new ContentException(quest.Id.Value, $"follows unknown quest {next.Quest}.");
                }

                if (next.Odds < 1 || next.Odds > 100)
                {
                    throw new ContentException(quest.Id.Value, $"follow-up odds {next.Odds} are not in 1..100.");
                }
            }
        }

        foreach (ItemDef item in _items.Values)
        {
            if (item.Culture is { } origin && !_cultures.ContainsKey(origin))
            {
                throw new ContentException(item.Id.Value, $"references unknown culture {origin}.");
            }

            if (item.Tier < ItemDef.MinTier || item.Tier > ItemDef.MaxTier)
            {
                throw new ContentException(item.Id.Value, $"tier {item.Tier} is outside {ItemDef.MinTier}..{ItemDef.MaxTier}.");
            }

            if (item.Slot == ItemSlot.Treasure && (item.HpPercent != 0 || item.AttackPercent != 0 || item.Defense != 0 || item.SpeedPercent != 0))
            {
                throw new ContentException(item.Id.Value, "a treasure is kept, not worn, so it carries no battle numbers.");
            }

            if (item.Set is { } setId && (!_itemSets.ContainsKey(setId) || item.Slot == ItemSlot.Treasure))
            {
                throw new ContentException(item.Id.Value, $"belongs to unknown set {setId}, or is a treasure, which is never worn.");
            }
        }

        foreach (ItemSetDef set in _itemSets.Values)
        {
            int pieces = _items.Values.Count(i => i.Set == set.Id);
            int last = 1;
            foreach (ItemSetBonus bonus in set.Bonuses)
            {
                if (bonus.Count <= last || bonus.Count > pieces)
                {
                    throw new ContentException(set.Id.Value, $"bonus counts must rise from 2 and stay within its {pieces} pieces.");
                }

                last = bonus.Count;
            }
        }

        foreach (UnitType unit in _units.Values)
        {
            if (!_cultures.ContainsKey(unit.Culture) && !_peoples.ContainsKey(unit.Culture))
            {
                throw new ContentException(unit.Id.Value, $"references unknown culture or people {unit.Culture}.");
            }

            if (unit.Stats.Range.Sign <= 0 || unit.Stats.Speed.Sign <= 0)
            {
                throw new ContentException(unit.Id.Value, "range and speed must be positive.");
            }

            if (unit.Sprite.Scale is < 1 or > 3)
            {
                throw new ContentException(unit.Id.Value, "sprite scale must be 1, 2 or 3.");
            }

            if (unit.Spell is UnitSpell spell
                && (spell.Range.Sign <= 0 || spell.Radius.Sign <= 0 || spell.Power <= 0 || spell.Cooldown <= 0 || spell.Windup < 1 || spell.Duration < 0))
            {
                throw new ContentException(unit.Id.Value, "a spell needs positive range, radius, power and cooldown, and a wind-up of at least one tick.");
            }
        }

        foreach (Folk people in _peoples.Values)
        {
            if (UnitTraitNames.Parse(new[] { people.Trait }) == UnitTraits.None)
            {
                throw new ContentException(people.Id.Value, $"names unknown trait '{people.Trait}'.");
            }

            if (people.Bands.Count == 0)
            {
                throw new ContentException(people.Id.Value, "fields no bands.");
            }

            foreach (MercenaryBand band in people.Bands)
            {
                if (!_units.TryGetValue(band.Unit, out UnitType? unit))
                {
                    throw new ContentException(people.Id.Value, $"lists unknown unit {band.Unit}.");
                }

                if (unit.Culture != people.Id)
                {
                    throw new ContentException(people.Id.Value, $"band {band.Unit} belongs to {unit.Culture}.");
                }

                if ((unit.Traits & UnitTraitNames.Parse(new[] { people.Trait })) == 0)
                {
                    throw new ContentException(people.Id.Value, $"band {band.Unit} lacks the trait {people.Trait}.");
                }

                if (band.Size <= 0)
                {
                    throw new ContentException(people.Id.Value, $"band {band.Unit} has no size.");
                }
            }

            foreach (string cultureId in people.Standing.Keys)
            {
                if (!_cultures.ContainsKey(ContentId.Parse(cultureId)))
                {
                    throw new ContentException(people.Id.Value, $"standing names unknown culture {cultureId}.");
                }
            }
        }

        foreach (Region region in _regions.Values)
        {
            foreach (ContentId peopleId in region.Peoples)
            {
                if (!_peoples.ContainsKey(peopleId))
                {
                    throw new ContentException(region.Id.Value, $"names unknown people {peopleId}.");
                }
            }
        }

        foreach (Culture culture in _cultures.Values)
        {
            ValidateGeneral(culture);
            foreach (ContentId unitId in culture.Units)
            {
                if (!_units.TryGetValue(unitId, out UnitType? unit))
                {
                    throw new ContentException(culture.Id.Value, $"lists unknown unit {unitId}.");
                }

                if (unit.Culture != culture.Id)
                {
                    throw new ContentException(culture.Id.Value, $"unit {unitId} belongs to {unit.Culture}.");
                }
            }
        }

        foreach (Region region in _regions.Values)
        {
            ValidateRegion(region);
        }

        foreach (Calendar calendar in _calendars.Values)
        {
            ValidateCalendar(calendar);
        }

        foreach (Scenario scenario in _scenarios.Values)
        {
            ValidateScenario(scenario);
        }
    }

    /// <summary>A calendar needs at least one season, each lasting a day or more, with a positive march factor and an id of its own.</summary>
    private static void ValidateCalendar(Calendar calendar)
    {
        if (calendar.Seasons.Count == 0)
        {
            throw new ContentException(calendar.Id.Value, "has no seasons.");
        }

        for (int i = 0; i < calendar.Seasons.Count; i++)
        {
            Season season = calendar.Seasons[i];
            if (season.Days <= 0)
            {
                throw new ContentException(calendar.Id.Value, $"season {season.Id} must last at least a day.");
            }

            if (season.March.Sign <= 0 || season.FoodUse.Sign < 0 || season.Harvest.Sign < 0)
            {
                throw new ContentException(calendar.Id.Value, $"season {season.Id} needs a positive march factor and no negative food use or harvest.");
            }

            if (season.Weather is { } odds && (odds.Clear < 0 || odds.Rain < 0 || odds.Fog < 0 || odds.Snow < 0))
            {
                throw new ContentException(calendar.Id.Value, $"season {season.Id} has negative weather odds.");
            }

            for (int j = 0; j < i; j++)
            {
                if (calendar.Seasons[j].Id == season.Id)
                {
                    throw new ContentException(calendar.Id.Value, $"names season {season.Id} twice.");
                }
            }
        }
    }

    /// <summary>A scenario's regions and cultures must exist, be listed once, and every faction needs a capital in play.</summary>
    private static void ValidateCourtEvent(CourtEventDef def)
    {
        if (def.Options.Count == 0 || def.Weight <= 0)
        {
            throw new ContentException(def.Id.Value, "a court event needs a positive weight and at least one option.");
        }

        if (def.Other is not null and not "rival" and not "friend" and not "displaced" and not "shared_shift" and not "road_food" and not "road_greeting" and not "road_directions" and not "same_traveller" and not "house_favor" and not "house_crown" and not "house_feud" and not "house_aid" and not "house_truce_review" and not "house_memorial" and not "house_pact_review" and not CampaignWorld.HouseMediationMeeting)
        {
            throw new ContentException(def.Id.Value, $"unknown event participant '{def.Other}'.");
        }

        if (def.Other is "displaced" or "shared_shift" or "road_food" or "road_greeting" or "road_directions" or "same_traveller"
            && (def.Subject != CourtEventSubject.Road || def.Artifact || def.ChainOnly != (def.Other == "same_traveller")))
        {
            throw new ContentException(def.Id.Value, "a memory-based meeting starts a road event and the same traveler continues one.");
        }

        bool houseMatter = def.Other is "house_favor" or "house_crown" or "house_feud" or "house_aid" or "house_truce_review" or "house_memorial" or "house_pact_review" or CampaignWorld.HouseMediationMeeting;
        if (houseMatter && (def.Subject != (def.Other == "house_crown" ? CourtEventSubject.Ruler : CourtEventSubject.Anyone)
            || def.Artifact || def.Dilemma || def.ChainOnly))
        {
            throw new ContentException(def.Id.Value, "a house meeting must be drawn from its own family history.");
        }

        foreach (string trait in def.RequiresTraits)
        {
            CheckTraitName(def, trait);
        }

        if (def.Dilemma && (def.Subject != CourtEventSubject.Ruler || def.ChainOnly || def.Cooldown < 30))
        {
            throw new ContentException(def.Id.Value, "a dilemma befalls the ruler, is drawn on its own and waits at least 30 days before coming again.");
        }

        foreach (CourtEventOption option in def.Options)
        {
            foreach (string trait in option.Traits.Keys)
            {
                CheckTraitName(def, trait);
            }

            foreach (string trait in option.Against)
            {
                CheckTraitName(def, trait);
            }

            if (houseMatter && option.Effects.Count + option.Failure.Count > 1)
            {
                throw new ContentException(def.Id.Value, "a house meeting option can settle only one matter at a time.");
            }

            foreach (CourtEffect effect in option.Effects.Concat(option.Failure))
            {
                bool validHouseEffect = effect.Kind switch
                {
                    CourtEffectKind.HousePact => def.Other is "house_favor" or "house_crown" or "house_pact_review" && effect.Amount == 0,
                    CourtEffectKind.HouseRepayment => def.Other == "house_favor" && effect.Amount > 0,
                    CourtEffectKind.HouseAid => def.Other == "house_aid" && effect.Amount > 0,
                    CourtEffectKind.HouseReconciliation or CourtEffectKind.HouseTruce =>
                        def.Other is "house_feud" or "house_truce_review" or "house_memorial" && effect.Amount == 0,
                    CourtEffectKind.HouseRetaliation => def.Other is "house_feud" or "house_memorial" && effect.Amount == 0,
                    CourtEffectKind.HouseMemorial => def.Other == "house_memorial" && effect.Amount == 0,
                    CourtEffectKind.HouseMediation => def.Other is "house_feud" or CampaignWorld.HouseMediationMeeting && effect.Amount == 0,
                    _ => !houseMatter,
                };
                if (!validHouseEffect)
                {
                    throw new ContentException(def.Id.Value, "the effect must match the kind of house meeting.");
                }

                if (effect.Kind == CourtEffectKind.Ability && !Enum.TryParse<Hanul.Sim.Campaign.People.Ability>(effect.Ability, ignoreCase: true, out _))
                {
                    throw new ContentException(def.Id.Value, $"unknown ability '{effect.Ability}'.");
                }

                if (effect.Kind == CourtEffectKind.ShareMarketShift && (def.Other != "same_traveller"
                    || effect.Amount != 0 || option.Check is not null || option.Effects.Count != 1 || option.Failure.Count != 0
                    || def.Options.All(choice => choice.Effects.Any(item => item.Kind == CourtEffectKind.ShareMarketShift))))
                {
                    throw new ContentException(def.Id.Value, "a shared market shift needs the same traveler, a single unconditional effect, and another choice.");
                }

                if (effect.Kind is CourtEffectKind.MarkPublicWell or CourtEffectKind.ArrangeTeaRest
                    && (def.Subject != CourtEventSubject.Road || def.Other != "road_directions" || effect.Amount != 0))
                {
                    throw new ContentException(def.Id.Value, "a roadside rest stop needs a reunion with a road guide.");
                }

                if (effect.Kind == CourtEffectKind.ArrangeRoadRestFollowUp
                    && (def.Subject != CourtEventSubject.Road || def.Other != "same_traveller" || !def.ChainOnly
                        || effect.Amount is < (int)RoadRestArrangement.WellCare or > (int)RoadRestArrangement.TeaWelcome
                        || option.Check is not null
                        || def.Options.SelectMany(choice => choice.Effects).Any(candidate =>
                            candidate.Kind == CourtEffectKind.ArrangeRoadRestFollowUp
                            && CampaignWorld.ArrangementPlace((RoadRestArrangement)candidate.Amount)
                                != CampaignWorld.ArrangementPlace((RoadRestArrangement)effect.Amount))))
                {
                    throw new ContentException(def.Id.Value, "a roadside arrangement needs a follow-up with the same traveller and kind of shelter.");
                }

                if (effect.Kind is CourtEffectKind.PayRoadMealForward or CourtEffectKind.ShareRoadMealForward
                    && (def.Subject != CourtEventSubject.Road || def.Other != "same_traveller" || !def.ChainOnly
                        || effect.Amount != 0 || option.Check is not null || option.Effects.Count != 1 || option.Failure.Count != 0
                        || def.Options.All(choice => choice.Effects.Any(item => item.Kind is CourtEffectKind.PayRoadMealForward or CourtEffectKind.ShareRoadMealForward))))
                {
                    throw new ContentException(def.Id.Value, "a meal for a guest needs the same traveller, a single unconditional effect, and another choice.");
                }

                if (effect.Kind == CourtEffectKind.ReceiveOtherSilver && (def.Other is null || effect.Amount <= 0))
                {
                    throw new ContentException(def.Id.Value, "taking silver needs a named payer and a positive amount.");
                }

                if ((effect.Kind == CourtEffectKind.RelationOther) && def.Other is null)
                {
                    throw new ContentException(def.Id.Value, "a relation_other effect needs the event to name an other.");
                }

                if (effect.Kind == CourtEffectKind.Approval && effect.Bloc is not ("nobles" or "literati" or "merchants" or "commoners" or "soldiers"))
                {
                    throw new ContentException(def.Id.Value, $"an approval effect names an estate, not '{effect.Bloc}'.");
                }
            }
        }
    }

    private void ValidateBloodTrait(BloodTraitDef def)
    {
        foreach (string ability in def.Abilities.Keys.Concat(def.Aptitudes.Keys))
        {
            if (!Enum.TryParse<Hanul.Sim.Campaign.People.Ability>(ability, ignoreCase: true, out _) || int.TryParse(ability, out _))
            {
                throw new ContentException(def.Id.Value, $"unknown ability '{ability}'.");
            }
        }

        if (def.Upgrade is { } upgrade && (!_bloodTraits.TryGetValue(upgrade, out BloodTraitDef? higher) || higher.Group != def.Group || higher.Tier <= def.Tier))
        {
            throw new ContentException(def.Id.Value, $"the upgrade {upgrade} must be a higher blood trait of the same group.");
        }

        if (def.BirthOdds is < 0 or > 1000 || def.CarrierOdds is < 0 or > 1000 || def.MutationOdds is < 0 or > 10000 || def.UpgradeOdds is < 0 or > 100 || def.Twins is < 0 or > 100)
        {
            throw new ContentException(def.Id.Value, "odds out of range.");
        }
    }

    private static void CheckTraitName(CourtEventDef def, string trait)
    {
        if (!Enum.TryParse<Hanul.Sim.Campaign.People.CharacterTrait>(trait, ignoreCase: true, out _) || int.TryParse(trait, out _))
        {
            throw new ContentException(def.Id.Value, $"unknown trait '{trait}'.");
        }
    }

    private void ValidateScenario(Scenario scenario)
    {
        if (scenario.MinorLords is { } minor
            && (minor.PerCulture is < 0 or > 4 || minor.RegionsPerLord < 1 || minor.Holds is < 1 or > 4
                || !minor.Names.Ko.Contains("{0}", StringComparison.Ordinal) || !minor.Names.En.Contains("{0}", StringComparison.Ordinal)))
        {
            throw new ContentException(scenario.Id.Value, "minorLords needs perCulture 0-4, regionsPerLord 1+, holds 1-4 and names with {0}.");
        }

        if (scenario.OpeningRegency is { } opening
            && (!_cultures.ContainsKey(opening.Culture)
                || (scenario.Factions is { } factions && !factions.Contains(opening.Culture))
                || !RegionsOf(scenario).Any(region => region.Capital && region.Culture == opening.Culture)
                || !_eras.Values.Any(era => era.Year == opening.Year)
                || opening.Rule is not (Campaign.RegencyRule.Family or Campaign.RegencyRule.Temple or Campaign.RegencyRule.Council)
                || opening.Heir.Age is < 1 or >= Campaign.People.Character.AdultAge
                || opening.Regent.Age is < Campaign.People.Character.AdultAge or > 75
                || string.IsNullOrWhiteSpace(opening.Heir.Given) || string.IsNullOrWhiteSpace(opening.Heir.Family)
                || string.IsNullOrWhiteSpace(opening.Regent.Given) || string.IsNullOrWhiteSpace(opening.Regent.Family)
                || !Enum.IsDefined(opening.Heir.Sex) || !Enum.IsDefined(opening.Regent.Sex)))
        {
            throw new ContentException(scenario.Id.Value, "an opening regency needs a known year, native court, minor heir and adult regent.");
        }

        if (scenario.FrontierArmies < 0)
        {
            throw new ContentException(scenario.Id.Value, "frontierArmies cannot be negative.");
        }

        if (scenario.Levy is < 0 or > 100)
        {
            throw new ContentException(scenario.Id.Value, "levy must be a percentage.");
        }

        if (scenario.Calendar is { } calendarId && !_calendars.ContainsKey(calendarId))
        {
            throw new ContentException(scenario.Id.Value, $"names unknown calendar {calendarId}.");
        }

        if (scenario.Season is { } seasonId)
        {
            Calendar? calendar = scenario.Calendar is { } named ? _calendars[named] : _calendars.Values.FirstOrDefault();
            if (calendar is null || calendar.IndexOf(seasonId) < 0)
            {
                throw new ContentException(scenario.Id.Value, $"opens in season '{seasonId}', which its calendar does not have.");
            }
        }

        if (scenario.Continents is { } continents)
        {
            foreach (ContentId continent in continents)
            {
                if (!_continents.ContainsKey(continent))
                {
                    throw new ContentException(scenario.Id.Value, $"names unknown continent {continent}.");
                }
            }
        }

        if (scenario.Regions is { } listedRegions)
        {
            foreach (ContentId id in listedRegions)
            {
                if (!_regions.ContainsKey(id))
                {
                    throw new ContentException(scenario.Id.Value, $"lists unknown region {id}.");
                }
            }
        }

        IReadOnlyList<ContentId> inPlay = RegionsOf(scenario).Select(r => r.Id).ToList();
        if (inPlay.Count == 0)
        {
            throw new ContentException(scenario.Id.Value, "has no regions in play.");
        }

        for (int i = 0; i < inPlay.Count; i++)
        {
            if (!_regions.ContainsKey(inPlay[i]))
            {
                throw new ContentException(scenario.Id.Value, $"lists unknown region {inPlay[i]}.");
            }

            for (int j = 0; j < i; j++)
            {
                if (inPlay[j] == inPlay[i])
                {
                    throw new ContentException(scenario.Id.Value, $"lists region {inPlay[i]} twice.");
                }
            }
        }

        if (scenario.Factions is null)
        {
            return;
        }

        for (int i = 0; i < scenario.Factions.Count; i++)
        {
            ContentId culture = scenario.Factions[i];
            if (!_cultures.ContainsKey(culture))
            {
                throw new ContentException(scenario.Id.Value, $"fields unknown culture {culture}.");
            }

            for (int j = 0; j < i; j++)
            {
                if (scenario.Factions[j] == culture)
                {
                    throw new ContentException(scenario.Id.Value, $"fields {culture} twice.");
                }
            }

            if (!inPlay.Any(r => _regions[r].Capital && _regions[r].Culture == culture))
            {
                throw new ContentException(scenario.Id.Value, $"fields {culture}, which holds no capital among its regions.");
            }
        }
    }

    /// <summary>A region's culture must exist and every link must be listed from both ends with the same road flag.</summary>
    private void ValidateRegion(Region region)
    {
        if (!_cultures.ContainsKey(region.Culture))
        {
            throw new ContentException(region.Id.Value, $"references unknown culture {region.Culture}.");
        }

        if (region.City.Walls < 0 || region.Food < 0)
        {
            throw new ContentException(region.Id.Value, "walls and food cannot be negative.");
        }

        if (region.Continent is { } continent && !_continents.ContainsKey(continent))
        {
            throw new ContentException(region.Id.Value, $"lies on unknown continent {continent}.");
        }

        foreach (ContentId good in region.Goods)
        {
            if (!_goods.ContainsKey(good))
            {
                throw new ContentException(region.Id.Value, $"produces unknown good {good}.");
            }
        }

        if (region.IsSea && (region.Capital || region.Port || region.Goods.Count > 0 || region.Peoples.Count > 0))
        {
            throw new ContentException(region.Id.Value, "a sea region has no capital, harbour, goods or villages.");
        }

        if (!region.IsSea && (region.Closed.Count > 0 || region.OpensDay != 0))
        {
            throw new ContentException(region.Id.Value, "only a sea region closes with the seasons or opens late.");
        }

        for (int i = 0; i < region.Neighbours.Count; i++)
        {
            RegionLink link = region.Neighbours[i];
            if (link.Region == region.Id)
            {
                throw new ContentException(region.Id.Value, "links to itself.");
            }

            if (!_regions.TryGetValue(link.Region, out Region? other))
            {
                throw new ContentException(region.Id.Value, $"links to unknown region {link.Region}.");
            }

            for (int j = 0; j < i; j++)
            {
                if (region.Neighbours[j].Region == link.Region)
                {
                    throw new ContentException(region.Id.Value, $"links to {link.Region} twice.");
                }
            }

            RegionLink? back = other.Neighbours.FirstOrDefault(l => l.Region == region.Id);
            if (back is null)
            {
                throw new ContentException(region.Id.Value, $"links to {link.Region}, which does not link back.");
            }

            if (back.Road != link.Road)
            {
                throw new ContentException(region.Id.Value, $"road flag to {link.Region} differs from the link back.");
            }

            if (region.IsSea != other.IsSea && !(region.IsSea ? other.Port : region.Port))
            {
                throw new ContentException(region.Id.Value, $"links land and sea at {link.Region}, but the land end has no harbour.");
            }

            if ((region.IsSea || other.IsSea) && link.Road)
            {
                throw new ContentException(region.Id.Value, $"a sea lane to {link.Region} cannot be a road.");
            }
        }
    }

    private static T Parse<T>(ContentFile file)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(file.Bytes.Span, ContentJson.Options)
                ?? throw new ContentException(file.RelativePath, "file is empty.");
        }
        catch (JsonException ex)
        {
            throw new ContentException(file.RelativePath, ex.Message);
        }
    }

    private static void CheckId(ContentFile file, ContentId id, string ns, string category, string fileName)
    {
        if (id.Namespace != ns)
        {
            throw new ContentException(file.RelativePath, $"id {id} must use the pack namespace '{ns}'.");
        }

        if (id.Category != category)
        {
            throw new ContentException(file.RelativePath, $"id {id} must be in category '{category}'.");
        }

        if (id.Name != fileName)
        {
            throw new ContentException(file.RelativePath, $"file must be named '{id.Name}.json' to match id {id}.");
        }
    }

    private static string[] PathParts(string relativePath) => relativePath.Split('/');
}
