using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// One court at the start: its culture and name, and for a minor lord the seat it rules from and the regions it holds
/// (a culture's main court takes every other region of its culture).
/// </summary>
public sealed record FactionSetup(ContentId Culture, LocalizedText Names, ContentId? Seat = null, IReadOnlyList<ContentId>? Holds = null)
{
    /// <summary>True for a lesser lord or free city seated away from its culture's capital.</summary>
    public bool Minor => Seat is not null;
}

/// <summary>An army placed at a region when the world starts.</summary>
public sealed record ArmyPlacement(int Faction, ContentId Region, IReadOnlyList<ArmySquad> Squads, int FoodDays = 10);

/// <summary>
/// Everything a campaign world starts from: content, seed, the regions in play, factions and where their armies stand.
/// A scenario plays on a subset of the content's regions (the border war on ten, the world war on all of them);
/// links to regions outside the set are ignored.
/// </summary>
public sealed class CampaignSetup
{
    public CampaignSetup(
        ContentDatabase content,
        ulong seed,
        IReadOnlyList<FactionSetup> factions,
        IReadOnlyList<ArmyPlacement> armies,
        IReadOnlyList<Region>? regions = null,
        int levyPercent = 0,
        Calendar? calendar = null,
        int startSeason = 0,
        int drifters = -1)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        ArgumentNullException.ThrowIfNull(factions);
        ArgumentNullException.ThrowIfNull(armies);
        if (factions.Count == 0)
        {
            throw new ArgumentException("A campaign needs at least one faction.", nameof(factions));
        }

        if (levyPercent is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(levyPercent), "The levy is a percentage.");
        }

        if (calendar is not null && (startSeason < 0 || startSeason >= calendar.Seasons.Count))
        {
            throw new ArgumentOutOfRangeException(nameof(startSeason), $"Calendar {calendar.Id} has no season {startSeason}.");
        }

        LevyPercent = levyPercent;
        Calendar = calendar;
        StartSeason = calendar is null ? 0 : startSeason;

        Regions = regions is null ? content.Regions.ToArray() : regions.OrderBy(r => r.Id).ToArray();
        if (Regions.Count == 0)
        {
            throw new ArgumentException("A campaign needs at least one region.", nameof(regions));
        }

        for (int i = 1; i < Regions.Count; i++)
        {
            if (Regions[i].Id == Regions[i - 1].Id)
            {
                throw new ArgumentException($"Region {Regions[i].Id} is listed twice.", nameof(regions));
            }
        }

        foreach (ArmyPlacement army in armies)
        {
            if (army.Faction < 0 || army.Faction >= factions.Count)
            {
                throw new ArgumentException($"Army faction {army.Faction} does not exist.", nameof(armies));
            }

            if (army.Squads.Count == 0)
            {
                throw new ArgumentException("An army needs at least one squad.", nameof(armies));
            }

            if (!Regions.Any(r => r.Id == army.Region))
            {
                throw new ArgumentException($"Army region {army.Region} is not in play.", nameof(armies));
            }
        }

        Seed = seed;
        Factions = factions;
        Armies = armies;
        Drifters = drifters < 0 ? Regions.Count : drifters;
    }

    /// <summary>People without a lord waiting in the taverns when the world starts; one per region unless told otherwise.</summary>
    public int Drifters { get; }

    public ContentDatabase Content { get; }

    public ulong Seed { get; }

    /// <summary>Regions in play, in ascending id order; the campaign world numbers them in this order.</summary>
    public IReadOnlyList<Region> Regions { get; }

    /// <summary>Share of each region's recruit cap standing ready at the start, in percent; recruits defend their region as militia.</summary>
    public int LevyPercent { get; }

    /// <summary>How the war opens (see <see cref="Scenario.Wars"/>).</summary>
    public string Wars { get; init; } = "everyone";

    /// <summary>When the campaign is won (see <see cref="VictoryRules"/>).</summary>
    public VictoryRules Victory { get; init; } = VictoryRules.Default;

    /// <summary>How hard the storyteller pushes each court (see <see cref="Campaign.Storyteller"/>).</summary>
    public Storyteller Storyteller { get; init; } = Storyteller.Balanced;

    /// <summary>The player's own person for the hero's road, made as a drifter when the world starts; null when none is asked for.</summary>
    public HeroSetup? Hero { get; init; }

    /// <summary>An optional replacement for one opening general. Becomes a normal, saved court member.</summary>
    public (int Army, HeroSetup Officer)? Commander { get; private init; }

    /// <summary>
    /// New single-player games opt into differentiated officers. Legacy replays, network setups
    /// and the bootstrap world for old saves keep their original deterministic founding rolls.
    /// Training is fully baked into the saved people and never applied on load.
    /// </summary>
    public bool OfficerTraining { get; private init; }

    public CampaignSetup WithOfficerTraining() => OfficerTraining ? this : WithOfficers(Commander);

    public CampaignSetup WithCommander(int army, HeroSetup officer)
    {
        ArgumentNullException.ThrowIfNull(officer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)army, (uint)Armies.Count);
        if (officer.Validate(Content) is not null || !Enum.IsDefined(officer.Sex)
            || !Enum.IsDefined(officer.TraitA) || !Enum.IsDefined(officer.TraitB)
            || officer.Culture != Factions[Armies[army].Faction].Culture
            || officer.Abilities.Sum() != HeroSetup.PointBudget || officer.Age < Character.AdultAge
            || officer.GivenName.Concat(officer.FamilyName).Any(c => char.IsControl(c) || char.IsSurrogate(c)))
        {
            throw new ArgumentException("Invalid opening commander.", nameof(officer));
        }

        // A draft may remain open in another view. Keep a snapshot of paid abilities and appearance.
        var copy = officer with { Abilities = officer.Abilities.ToArray(), Looks = officer.Looks?.ToArray() };
        return WithOfficers((army, copy));
    }

    private CampaignSetup WithOfficers((int Army, HeroSetup Officer)? pick) =>
        new(Content, Seed, Factions, Armies, Regions, LevyPercent, Calendar, StartSeason, Drifters)
        {
            Wars = Wars, Victory = Victory, Storyteller = Storyteller, Hero = Hero, SagaEra = SagaEra,
            SagaOff = SagaOff, SagaOn = SagaOn, Legacy = Legacy, OpeningRegency = OpeningRegency,
            Commander = pick, OfficerTraining = true,
        };

    /// <summary>The age the world opens in (see <see cref="SagaEraDef"/>); the default age when null.</summary>
    public ContentId? SagaEra { get; init; }

    /// <summary>Stories of the saga switched off for this world, beyond the ones its age keeps quiet.</summary>
    public IReadOnlyList<ContentId> SagaOff { get; init; } = Array.Empty<ContentId>();

    /// <summary>Stories switched on although the age keeps them quiet.</summary>
    public IReadOnlyList<ContentId> SagaOn { get; init; } = Array.Empty<ContentId>();

    /// <summary>The annals of the player's past games (천추사); the newest ages leave ruins, barrows and haunted fields. Null for a world with no past.</summary>
    public WorldLegacy? Legacy { get; init; }

    public OpeningRegencyDef? OpeningRegency { get; init; }

    /// <summary>The same setup with a made hero (or none) in it.</summary>
    public CampaignSetup WithHero(HeroSetup? hero) =>
        new(Content, Seed, Factions, Armies, Regions, LevyPercent, Calendar, StartSeason, Drifters)
        {
            Wars = Wars, Victory = Victory, Storyteller = Storyteller, Hero = hero, SagaEra = SagaEra, SagaOff = SagaOff, SagaOn = SagaOn,
            Legacy = Legacy, OpeningRegency = OpeningRegency, Commander = Commander, OfficerTraining = OfficerTraining,
        };

    /// <summary>The same setup opening in another age with other stories switched off or on.</summary>
    public CampaignSetup WithSaga(ContentId? era, IReadOnlyList<ContentId> off, IReadOnlyList<ContentId> on) =>
        new(Content, Seed, Factions, Armies, Regions, LevyPercent, Calendar, StartSeason, Drifters)
        {
            Wars = Wars, Victory = Victory, Storyteller = Storyteller, Hero = Hero, SagaEra = era, SagaOff = off, SagaOn = on,
            Legacy = Legacy, OpeningRegency = OpeningRegency, Commander = Commander, OfficerTraining = OfficerTraining,
        };

    /// <summary>The same setup carrying the annals of past games (or none).</summary>
    public CampaignSetup WithLegacy(WorldLegacy? legacy) =>
        new(Content, Seed, Factions, Armies, Regions, LevyPercent, Calendar, StartSeason, Drifters)
        {
            Wars = Wars, Victory = Victory, Storyteller = Storyteller, Hero = Hero, SagaEra = SagaEra, SagaOff = SagaOff, SagaOn = SagaOn,
            Legacy = legacy, OpeningRegency = OpeningRegency, Commander = Commander, OfficerTraining = OfficerTraining,
        };

    /// <summary>The calendar the seasons turn on, or null when they never change.</summary>
    public Calendar? Calendar { get; }

    /// <summary>Index of the calendar season the war opens in.</summary>
    public int StartSeason { get; }

    public IReadOnlyList<FactionSetup> Factions { get; }

    public IReadOnlyList<ArmyPlacement> Armies { get; }

    /// <summary>The ten-region vertical-slice board between Baramjae and Taegyeong.</summary>
    public static readonly ContentId BorderWarScenario = ContentId.Parse("core:scenario/border_war");

    /// <summary>The board a new game offers first: the five continents with every court and the minor lords.</summary>
    public static readonly ContentId DefaultScenario = ContentId.Parse("core:scenario/five_continents");

    /// <summary>The whole continent with every culture on the field.</summary>
    public static readonly ContentId WorldWarScenario = ContentId.Parse("core:scenario/world_war");

    /// <summary>
    /// A campaign from a content scenario: its regions are in play, every region goes to the faction of its culture,
    /// and each faction fields a full army at its capital and half-strength armies at its first frontier regions.
    /// <paramref name="factions"/> overrides the scenario's cultures (the border war takes any two). The scenario says
    /// who opens at war with whom.
    /// </summary>
    public static CampaignSetup FromScenario(ContentDatabase content, ContentId scenarioId, ulong seed, IReadOnlyList<ContentId>? factions = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        Scenario scenario = content.GetScenario(scenarioId);
        List<Region> regions = content.RegionsOf(scenario).ToList();
        IReadOnlyList<ContentId> cultures = factions
            ?? scenario.Factions
            ?? content.Cultures.Where(c => regions.Any(r => r.Capital && r.Culture == c.Id)).Select(c => c.Id).ToList();
        if (cultures.Count == 0)
        {
            throw new ArgumentException($"Scenario {scenarioId} has no culture with a capital in play.", nameof(scenarioId));
        }

        var setups = new List<FactionSetup>(cultures.Count);
        var armies = new List<ArmyPlacement>();
        for (int f = 0; f < cultures.Count; f++)
        {
            setups.Add(new FactionSetup(cultures[f], content.GetCulture(cultures[f]).Names));
            armies.AddRange(StartingArmies(content, regions, f, cultures[f], scenario.FrontierArmies));
        }

        if (scenario.MinorLords is { } minor && factions is null)
        {
            var lordLand = new HashSet<ContentId>();
            foreach (FactionSetup lord in MinorLords(content, regions, cultures, minor))
            {
                armies.Add(new ArmyPlacement(setups.Count, lord.Seat!.Value, StandardArmy(content, lord.Culture, 2)));
                setups.Add(lord);
                lordLand.UnionWith(lord.Holds!);
            }

            // A court's frontier army never starts inside a lord's land.
            armies.RemoveAll(a => !setups[a.Faction].Minor && lordLand.Contains(a.Region));
        }

        Calendar? calendar = scenario.Calendar is { } calendarId ? content.GetCalendar(calendarId) : content.Calendars.FirstOrDefault();
        int startSeason = calendar is not null && scenario.Season is { } seasonId ? Math.Max(0, calendar.IndexOf(seasonId)) : 0;
        return new CampaignSetup(content, seed, setups, armies, regions, scenario.Levy, calendar, startSeason)
        {
            Wars = scenario.Wars,
            Victory = scenario.Victory ?? VictoryRules.Default,
            OpeningRegency = scenario.OpeningRegency,
        };
    }

    /// <summary>The vertical-slice war between two cultures on the border board (both need a capital there).</summary>
    public static CampaignSetup BorderWar(ContentDatabase content, ulong seed, ContentId left, ContentId right) =>
        FromScenario(content, BorderWarScenario, seed, new[] { left, right });

    /// <summary>A playable opening of the border war. The two frontier forces meet at the ferry.
    /// The regional roster and all factions stay compatible with a regular border-war save.</summary>
    public CampaignSetup AtMaenaru()
    {
        ContentId ferry = ContentId.Parse("core:region/maenaru");
        ArmyPlacement[] armies = Armies.Select(army => Content.GetRegion(army.Region).Capital
            ? army : army with { Region = ferry }).ToArray();
        return new CampaignSetup(Content, Seed, Factions, armies, Regions, LevyPercent, Calendar, StartSeason, Drifters)
        {
            Wars = Wars, Victory = Victory, Storyteller = Storyteller, Hero = Hero, SagaEra = SagaEra, SagaOff = SagaOff, SagaOn = SagaOn,
            Legacy = Legacy, OpeningRegency = OpeningRegency, Commander = Commander, OfficerTraining = OfficerTraining,
        };
    }

    /// <summary>The whole continent: every culture that holds a capital takes the field.</summary>
    public static CampaignSetup WorldWar(ContentDatabase content, ulong seed) => FromScenario(content, WorldWarScenario, seed);

    /// <summary>A scenario id from a command-line word: "border", "world", a bare scenario name such as "five_continents", or a full id.</summary>
    public static ContentId ScenarioId(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return word switch
        {
            "border" => BorderWarScenario,
            "world" => WorldWarScenario,
            _ when !word.Contains(':', StringComparison.Ordinal) => ContentId.Parse("core:scenario/" + word),
            _ => ContentId.Parse(word),
        };
    }

    /// <summary>The faction's index in a world war, or -1 when the culture holds no capital.</summary>
    public static int FactionOf(CampaignSetup setup, ContentId culture)
    {
        ArgumentNullException.ThrowIfNull(setup);
        for (int f = 0; f < setup.Factions.Count; f++)
        {
            if (setup.Factions[f].Culture == culture)
            {
                return f;
            }
        }

        return -1;
    }

    /// <summary>
    /// Seats the scenario's minor lords: for each culture in faction order, walled towns as far (in hops) from its
    /// capital as its land allows, none touching the capital or another lord's land, each with its nearest free kin
    /// regions. Everything is ordered by hops, walls and id, so the same content always seats the same lords.
    /// </summary>
    public static IReadOnlyList<FactionSetup> MinorLords(ContentDatabase content, IReadOnlyList<Region> regions, IReadOnlyList<ContentId> cultures, MinorLordRules rules)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(cultures);
        ArgumentNullException.ThrowIfNull(rules);
        var inPlay = new Dictionary<ContentId, Region>();
        foreach (Region region in regions)
        {
            inPlay[region.Id] = region;
        }

        var lords = new List<FactionSetup>();
        var taken = new HashSet<ContentId>();
        foreach (ContentId culture in cultures)
        {
            List<Region> land = regions.Where(r => r.Culture == culture && !r.IsSea).OrderBy(r => r.Id).ToList();
            Region? capital = land.FirstOrDefault(r => r.Capital);
            int count = Math.Min(rules.PerCulture, land.Count / Math.Max(1, rules.RegionsPerLord));
            if (capital is null || count <= 0)
            {
                continue;
            }

            // Hops from the capital over the culture's own land, in a fixed breadth-first order.
            var hops = new Dictionary<ContentId, int> { [capital.Id] = 0 };
            var queue = new Queue<Region>();
            queue.Enqueue(capital);
            while (queue.Count > 0)
            {
                Region at = queue.Dequeue();
                foreach (RegionLink link in at.Neighbours.OrderBy(l => l.Region))
                {
                    if (!hops.ContainsKey(link.Region) && inPlay.TryGetValue(link.Region, out Region? next) && next.Culture == culture && !next.IsSea)
                    {
                        hops[link.Region] = hops[at.Id] + 1;
                        queue.Enqueue(next);
                    }
                }
            }

            List<Region> candidates = land
                .Where(r => hops.TryGetValue(r.Id, out int h) && h >= 2)
                .OrderByDescending(r => hops[r.Id])
                .ThenByDescending(r => r.City.Walls)
                .ThenBy(r => r.Id)
                .ToList();
            int seated = 0;
            foreach (Region seat in candidates)
            {
                if (seated >= count)
                {
                    break;
                }

                if (taken.Contains(seat.Id) || seat.Neighbours.Any(l => taken.Contains(l.Region)))
                {
                    continue;
                }

                var holds = new List<ContentId> { seat.Id };
                foreach (RegionLink link in seat.Neighbours.OrderByDescending(l => hops.TryGetValue(l.Region, out int h) ? h : -1).ThenBy(l => l.Region))
                {
                    if (holds.Count >= rules.Holds)
                    {
                        break;
                    }

                    if (hops.TryGetValue(link.Region, out int h) && h >= 2 && !taken.Contains(link.Region)
                        && !inPlay[link.Region].Neighbours.Any(l => taken.Contains(l.Region) && !holds.Contains(l.Region)))
                    {
                        holds.Add(link.Region);
                    }
                }

                foreach (ContentId held in holds)
                {
                    taken.Add(held);
                }

                LocalizedText names = new()
                {
                    Ko = string.Format(System.Globalization.CultureInfo.InvariantCulture, rules.Names.Ko, seat.Names.Ko),
                    En = string.Format(System.Globalization.CultureInfo.InvariantCulture, rules.Names.En, seat.Names.En),
                };
                lords.Add(new FactionSetup(culture, names, seat.Id, holds));
                seated++;
            }
        }

        return lords;
    }

    private static List<ArmyPlacement> StartingArmies(ContentDatabase content, IReadOnlyList<Region> regions, int faction, ContentId culture, int frontierArmies)
    {
        Region? capital = null;
        var frontiers = new List<Region>();
        foreach (Region region in regions)
        {
            if (region.Culture != culture)
            {
                continue;
            }

            if (region.Capital)
            {
                capital ??= region;
            }
            else if (frontiers.Count < frontierArmies && BordersAnotherCulture(content, region))
            {
                frontiers.Add(region);
            }
        }

        if (capital is null)
        {
            throw new ArgumentException($"Culture {culture} holds no capital region.", nameof(culture));
        }

        var armies = new List<ArmyPlacement> { new(faction, capital.Id, StandardArmy(content, culture, 1)) };
        foreach (Region frontier in frontiers)
        {
            armies.Add(new ArmyPlacement(faction, frontier.Id, StandardArmy(content, culture, 2)));
        }

        return armies;
    }

    /// <summary>The same four-squad army a skirmish fields, divided by <paramref name="divisor"/>.</summary>
    public static IReadOnlyList<ArmySquad> StandardArmy(ContentDatabase content, ContentId culture, int divisor)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (divisor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(divisor));
        }

        IReadOnlyList<UnitType> units = content.UnitsOf(culture);
        var squads = new List<ArmySquad>();
        void Add(UnitRole role, int count)
        {
            UnitType? unit = units.FirstOrDefault(u => u.Role == role);
            if (unit is not null)
            {
                squads.Add(new ArmySquad(unit.Id, Math.Max(1, count / divisor)));
            }
        }

        Add(UnitRole.Infantry, 60);
        Add(UnitRole.Spear, 60);
        Add(UnitRole.Archer, 40);
        Add(UnitRole.Cavalry, 30);
        if (squads.Count == 0)
        {
            throw new ArgumentException($"Culture {culture} has no units.", nameof(culture));
        }

        return squads;
    }

    private static bool BordersAnotherCulture(ContentDatabase content, Region region)
    {
        foreach (RegionLink link in region.Neighbours)
        {
            if (content.GetRegion(link.Region).Culture != region.Culture)
            {
                return true;
            }
        }

        return false;
    }
}
