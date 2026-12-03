using System.Text;
using System.Text.Json.Nodes;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignYunhaeTideTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<ContentDatabase> BeforeTides = new(() => ContentDatabase.Load(
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).StartsWith("zz_yunhae_tide", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_yunhae_refuge", StringComparison.Ordinal))
            .Select(BeforeTideFile)));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Heard = Beat("01_bell");
    private static readonly ContentId Hearing = Beat("02_line");
    private static readonly ContentId Marks = Beat("03_marks");
    private static readonly ContentId Lamps = Beat("03_lamps");

    [Theory]
    [InlineData(0, "sunkencourt")]
    [InlineData(1, "coralisle")]
    public void TideVisitsAndChoiceSurviveAnOlderSaveAndLeadToDifferentSettlements(int option, string aftermathRegion)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, Scenario, 932);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(BeforeTides.Value, Scenario, 932));
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int heroId = hero.Id;
        int player = CampaignWorld.HeroPlayerId(heroId);
        int isle = Region(world, "sunkenisle");
        int throneRegion = Region(world, "oldkingstead");
        hero.Region = throneRegion;
        hero.Silver = 300;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = heroId } });
        RideTo(world, hero, isle);

        int bell = Landmark(world, "bell_under_the_tide");
        int throne = Landmark(world, "throne_of_yunhae");
        SetTide(world, low: true);
        Assert.Null(world.ExploreObstacle(hero, bell));
        if (option == 1)
        {
            Explore(world, player, bell);
        }

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        if (option == 0)
        {
            AdvanceDays(world, world.Day + 1);
            Assert.Equal(-1, Entry(world, heroId, Heard));
            SetTide(world, low: true);
            Assert.Equal("flood", world.ExploreObstacle(hero, bell));
            Explore(world, player, bell);
            Assert.NotEqual(SiteKnowledge.Visited, world.ExplorerOf(heroId)!.Sites[bell]);
            SetTide(world, low: false);
            Assert.Null(world.ExploreObstacle(hero, bell));
            Explore(world, player, bell);
        }

        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(heroId)!.Sites[bell]);
        AdvanceDays(world, world.Day + 1);
        Assert.True(Entry(world, heroId, Heard) >= 0);
        RideTo(world, hero, throneRegion);
        SetTide(world, low: false);
        Assert.Equal("tide", world.ExploreObstacle(hero, throne));
        Explore(world, player, throne);
        Assert.NotEqual(SiteKnowledge.Visited, world.ExplorerOf(heroId)!.Sites[throne]);

        SetTide(world, low: true);
        Explore(world, player, throne);
        Assert.Equal(throne, world.ExplorerOf(heroId)!.DelveSite);
        AdvanceDays(world, world.Day + 1);
        Assert.Equal(-1, Entry(world, heroId, Hearing));
        world = Reload(world, setup);
        Explore(world, player, throne, press: false);
        Assert.Equal(-1, world.ExplorerOf(heroId)!.DelveSite);

        AdvanceDays(world, world.Day + 1);
        int hearing = Entry(world, heroId, Hearing);
        Assert.True(hearing >= 0);
        int hearingDay = world.SagaLog[hearing].Day;
        hero = world.CharacterById(heroId)!;
        int silver = hero.Silver;
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = hearing, Option = option } });
        Assert.Equal(option, world.SagaChosen(hearing));
        Assert.Equal(silver - (option == 0 ? 40 : 20), hero.Silver);
        world = Reload(world, setup);

        int destination = Region(world, aftermathRegion);
        RideTo(world, world.CharacterById(heroId)!, destination);
        AdvanceDays(world, hearingDay + 18);
        Assert.Equal(-1, Entry(world, heroId, Marks));
        Assert.Equal(-1, Entry(world, heroId, Lamps));
        AdvanceDays(world, hearingDay + 21);
        ContentId result = option == 0 ? Marks : Lamps;
        int aftermath = Entry(world, heroId, result);
        Assert.True(aftermath >= 0);
        Assert.Equal(destination, world.SagaLog[aftermath].Region);
        Assert.Equal(-1, Entry(world, heroId, option == 0 ? Lamps : Marks));

        AgeRecord age = WorldLegacy.Record(world, "yunhae", Scenario.Value, heroId, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision recorded = Assert.Single(age.Decisions, decision => decision.Beat == Hearing);
        Assert.Equal(result, recorded.EchoBeat);
        Assert.Equal(world.SagaBeats[world.BeatIndex(result)].AnnalsEcho!.Text, recorded.Echo);

        AssertInheritedShelter(setup, age with { Decisions = new[] { recorded } }, option);
    }

    private static void AssertInheritedShelter(CampaignSetup setup, AgeRecord age, int oldOption)
    {
        if (oldOption == 1)
        {
            // Elders' accounts saved before stable outcome IDs still unlock the inherited road.
            age = age with { Decisions = age.Decisions.Select(decision => decision with { EchoBeat = null }).ToArray() };
        }

        var legacy = WorldLegacy.FromBytes(new WorldLegacy(new[] { age }).ToBytes());
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(legacy));
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int heroId = hero.Id;
        int player = CampaignWorld.HeroPlayerId(heroId);
        int throne = Region(world, "oldkingstead");
        int flats = Region(world, "ebbtideflats");
        hero.Region = Region(world, "sunkenisle");
        hero.Silver = 300;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = heroId } });
        RideTo(world, hero, throne);
        AgeSite inscription = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Inscription
            && world.Sites[site.Site].Region == throne);
        Assert.Equal(age.Decisions[0], Assert.Single(world.InscribedDecisions(inscription)).Decision);
        ContentId inherited = Beat(oldOption == 0 ? "04_marks" : "04_lamps");
        ContentId other = Beat(oldOption == 0 ? "04_lamps" : "04_marks");
        AdvanceDays(world, world.Day + 1);
        Assert.Equal(-1, Entry(world, heroId, inherited));
        Assert.Equal(-1, Entry(world, heroId, other));
        Explore(world, player, inscription.Site);
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(heroId)!.Sites[inscription.Site]);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        AdvanceDays(world, world.Day + 1);
        Assert.True(Entry(world, heroId, inherited) >= 0);
        Assert.Equal(-1, Entry(world, heroId, other));

        ContentId door = Beat("06_door");
        RideTo(world, hero, flats);
        AdvanceDays(world, world.Day + 1);
        Assert.Equal(-1, Entry(world, heroId, door));
        int witness = Region(world, oldOption == 0 ? "sunkencourt" : "coralisle");
        RideTo(world, hero, witness);
        AdvanceDays(world, world.Day + 1);
        Assert.True(Entry(world, heroId, Beat(oldOption == 0 ? "05_marks" : "05_lamps")) >= 0);
        RideTo(world, hero, flats);
        AdvanceDays(world, world.Day + 1);
        int hearing = Entry(world, heroId, door);
        Assert.True(hearing >= 0);
        Assert.True(world.KnowsLore(world.LoreIndex(ContentId.Parse("core:lore/zz_yunhae_tide_refuge")), -1, heroId));
        int day = world.SagaLog[hearing].Day;

        int option = 1 - oldOption;
        int silver = hero.Silver;
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Entry = hearing, Option = option } });
        Assert.Equal(option, world.SagaChosen(hearing));
        Assert.Equal(silver - (option == 0 ? 30 : 12), hero.Silver);
        RideTo(world, hero, Region(world, "sunkenisle"));
        AdvanceDays(world, day + 15);
        ContentId result = Beat(option == 0 ? "07_open" : "07_watch");
        ContentId excluded = Beat(option == 0 ? "07_watch" : "07_open");
        Assert.Equal(-1, Entry(world, heroId, result));
        world = Reload(world, setup);
        AdvanceDays(world, day + 18);
        Assert.True(Entry(world, heroId, result) >= 0);
        Assert.Equal(-1, Entry(world, heroId, excluded));
        AgeRecord later = WorldLegacy.Record(world, "yunhae-refuge", Scenario.Value, heroId, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision history = Assert.Single(later.Decisions, decision => decision.Beat == door);
        Assert.Equal(result, history.EchoBeat);
        Assert.Equal(world.SagaBeats[world.BeatIndex(result)].AnnalsEcho!.Text, history.Echo);

        AssertInheritedObservance(setup, age, later with { Decisions = new[] { history } }, option);
    }

    private static void AssertInheritedObservance(CampaignSetup scenario, AgeRecord first, AgeRecord second, int option)
    {
        // Join shortly before the observances so this regression can cover a full three-age journey.
        Calendar calendar = scenario.Calendar!;
        int autumn = Enumerable.Range(0, calendar.Seasons.Count).Single(index => calendar.Seasons[index].Id == "autumn");
        var setup = new CampaignSetup(scenario.Content, scenario.Seed, scenario.Factions, scenario.Armies,
            scenario.Regions, scenario.LevyPercent, calendar, startSeason: autumn, drifters: scenario.Drifters);
        var legacy = WorldLegacy.FromBytes(new WorldLegacy(new[] { first, second }).ToBytes());
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(legacy));
        int home = Region(world, "ebbtideflats");
        int neighbor = Region(world, "sunkenisle");
        string route = option == 0 ? "open" : "watch";
        string alternate = option == 0 ? "watch" : "open";
        ContentId festivalId = ContentId.Parse("core:festival/zz_yunhae_refuge_" + route);
        FestivalDef rite = Assert.Single(world.LocalObservancesAt(home)).Festival;
        Assert.Equal(festivalId, rite.Id);
        Assert.Empty(world.LocalObservancesAt(neighbor));
        CampaignWorld withoutSecondAge = CampaignWorld.Create(setup.WithLegacy(new WorldLegacy(new[] { first })));
        Assert.Empty(withoutSecondAge.LocalObservancesAt(home));
        int festival = Enumerable.Range(0, world.FestivalDefs.Count).Single(i => world.FestivalDefs[i] == rite);
        int date = Assert.Single(Enumerable.Range(0, world.DaysPerYear), day => world.FestivalsOn(day).Contains(festival));
        Assert.Contains(festival, world.FestivalsOn(date + world.DaysPerYear));

        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        hero.Region = neighbor;
        hero.Silver = 3000;
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id, Needs = true
        } });
        RideTo(world, hero, home);
        AgeSite marker = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Inscription && world.Sites[site.Site].Region == home);
        Assert.Equal(second.Decisions[0], Assert.Single(world.InscribedDecisions(marker)).Decision);
        Explore(world, player, marker.Site);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        int closeOfDate = (date + 1) * CampaignWorld.TicksPerDay;
        AdvanceToTick(world, closeOfDate - 1);

        ContentId scene = Beat("08_" + route);
        ContentId absent = Beat("08_" + alternate);
        Assert.Equal(-1, Entry(world, id, scene));
        Assert.Equal(-1, Entry(world, id, absent));
        world.DailyOf(id)!.Rations = 1;
        world.RealmOf(home).Order = 50;
        if (option == 0)
        {
            CampaignWorld near = Reload(world, setup);
            near.DailyOf(id)!.Rations = CampaignWorld.MaxRations - 1;
            near.Advance(Array.Empty<SimCommand>());
            Assert.Equal(CampaignWorld.MaxRations, near.DailyOf(id)!.Rations);

            CampaignWorld away = Reload(world, setup);
            away.CharacterById(id)!.Region = neighbor;
            away.Advance(Array.Empty<SimCommand>());
            Assert.Equal(1, away.DailyOf(id)!.Rations);
            Assert.Equal(-1, Entry(away, id, scene));
        }

        world.ClearEvents();
        world.Advance(Array.Empty<SimCommand>());
        CampaignEvent held = Assert.Single(world.Events, entry => entry.Kind == CampaignEventKind.FestivalKept && entry.Value == festival);
        Assert.Equal(home, held.Region);
        Assert.Equal(option == 0 ? 3 : 1, world.DailyOf(id)!.Rations);
        if (option == 1)
        {
            Assert.InRange(world.RealmOf(home).Order, 53, 57);
        }

        Assert.True(Entry(world, id, scene) >= 0);
        Assert.Equal(-1, Entry(world, id, absent));
        world = Reload(world, setup);
        Assert.Equal(option == 0 ? 3 : 1, world.DailyOf(id)!.Rations);
        Assert.True(Entry(world, id, scene) >= 0);
    }

    private static void AdvanceToTick(CampaignWorld world, int tick)
    {
        while (world.Tick < tick)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static ContentFile BeforeTideFile(string path)
    {
        string relative = Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/');
        byte[] bytes = File.ReadAllBytes(path);
        if (relative is "core/landmarks/bell_under_the_tide.json" or "core/landmarks/throne_of_yunhae.json")
        {
            JsonObject landmark = JsonNode.Parse(bytes)!.AsObject();
            Assert.True(landmark.Remove("tide"));
            bytes = Encoding.UTF8.GetBytes(landmark.ToJsonString());
        }

        return new ContentFile(relative, bytes);
    }

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_yunhae_tide_" + suffix);
    private static int Region(CampaignWorld world, string id) => world.RegionIndexOf(ContentId.Parse("core:region/" + id));
    private static int Landmark(CampaignWorld world, string id)
        => Assert.Single(world.Sites, site => world.LandmarkOf(site)?.Id == ContentId.Parse("core:landmark/" + id)).Id;

    private static int Entry(CampaignWorld world, int hero, ContentId id)
        => Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(
            i => world.SagaLog[i].Hero == hero && world.SagaLog[i].Beat == world.BeatIndex(id), -1);

    private static void Explore(CampaignWorld world, int player, int site, bool press = true)
        => world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Site = site, Press = press } });

    private static void AdvanceDays(CampaignWorld world, int goal)
    {
        while (world.Day < goal)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static void SetTide(CampaignWorld world, bool low)
    {
        bool Open(int tick) => low ? world.IsLowTide(tick) : world.IsHighTide(tick);
        if (Open(world.Tick))
        {
            return;
        }

        int target = world.NextTideChange(world.Tick, low);
        Assert.False(Open(target - 1));
        Assert.True(Open(target));
        while (world.Tick < target)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.ToArray()));
        return restored;
    }
}
