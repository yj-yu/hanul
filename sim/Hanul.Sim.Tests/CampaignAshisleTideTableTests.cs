using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignAshisleTideTableTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<ContentDatabase> BeforeTideSurvey = new(() => ContentDatabase.Load(
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).StartsWith("zz_ashisle_tide_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_ashisle_roll_", StringComparison.Ordinal))
            .Select(path => new ContentFile(Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/'), File.ReadAllBytes(path)))
            .Where(file => CampaignKaramsarAshesTests.IsBeforeHarvestTermsFile(file.RelativePath))
            .Where(file => CampaignAshisleRestorationTests.IsBeforeInheritedTableChoicesFile(file.RelativePath))
            .Select(CampaignAshisleRestorationTests.WithoutInheritedTableChoices)));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Ashisle = ContentId.Parse("core:region/ashisle");
    private static readonly ContentId Hookisle = ContentId.Parse("core:region/hookisle");
    private static readonly ContentId BlackVale = ContentId.Parse("core:region/black_vale");

    [Theory]
    [InlineData(0, "03_landing")]
    [InlineData(1, "03_burial")]
    public void TheRestoredSkyNeedsBothActualTidesBeforeAshisleChoosesItsTable(int answer, string inherited)
    {
        CampaignSetup setup = Setup(Content.Value, inherited);
        CampaignWorld world = CampaignWorld.Create(Setup(BeforeTideSurvey.Value, inherited));
        int shore = world.RegionIndexOf(Ashisle);
        int harbour = world.RegionIndexOf(Hookisle);
        int rivalSeat = world.RegionIndexOf(BlackVale);
        int sponsor = world.Regions[shore].Owner;
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = shore;
        hero.Silver = 300;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });

        AgeSite memorial = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Memorial);
        Visit(world, hero, memorial.Site);
        TickUntil(world, () => world.Day >= 2, 3);
        Assert.True(Entry(world, id, "core:saga/zz_hookisle_vow_04_" + (answer == 0 ? "landing_read" : "burial_read")) >= 0);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(id)!.Sites[memorial.Site]);
        Assert.Equal(-1, Entry(world, id, Tide("01_request").Value));

        CampaignWorld conquered = Reload(world, setup);
        conquered.ForceCapture(rivalSeat, sponsor);
        TickUntil(conquered, () => conquered.VictoryKind == VictoryKind.Conquest, 2);
        TickUntil(conquered, () => conquered.Day >= world.Day + 2, 3);
        Assert.Equal(-1, Entry(conquered, id, Tide("01_request").Value));

        ContentId haven = ContentId.Parse("core:building/black_haven");
        int building = world.BuildingIndexOf(haven);
        ContentId doctrine = world.BuildingList[building].Doctrine!.Value;
        int doctrineIndex = Enumerable.Range(0, world.DoctrineList.Count).Single(i => world.DoctrineList[i].Id == doctrine);
        world.RealmOfFaction(sponsor).Known[doctrineIndex] = true;
        world.Factions[sponsor].Silver = 2000;
        Assert.Equal(BuildCheck.Ok, world.CanBuild(sponsor, harbour, building));
        world.Advance(new SimCommand[] { new BuildCommand
        {
            Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = harbour, Building = haven
        } });
        TickUntil(world, () => world.RealmOf(harbour).Buildings.Contains(building), 56);
        TickUntil(world, () => world.VictoryKind == VictoryKind.Heavenspire, 4);
        TickUntil(world, () => Entry(world, id, Tide("01_request").Value) >= 0, 3);
        Assert.Equal(-1, Entry(world, id, Tide("02_comparison").Value));

        TickUntil(world, () => world.IsLowTide(world.Tick) && world.SearchObstacle(hero) is null, 2);
        Assert.Equal(-1, Entry(world, id, Tide("01_ebb").Value));
        Search(world, player);
        Assert.True(Entry(world, id, Tide("01_ebb").Value) >= 0);
        int nextDay = world.Day + 1;
        TickUntil(world, () => world.Day >= nextDay, 2);
        Assert.Equal(-1, Entry(world, id, Tide("01_flood").Value));
        Assert.Equal(-1, Entry(world, id, Tide("02_comparison").Value));

        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        TickUntil(world, () => world.IsHighTide(world.Tick) && world.SearchObstacle(hero) is null, 2);
        Search(world, player);
        Assert.True(Entry(world, id, Tide("01_flood").Value) >= 0);
        TickUntil(world, () => Entry(world, id, Tide("02_comparison").Value) >= 0, 3);
        int question = Entry(world, id, Tide("02_comparison").Value);
        Assert.True(world.SagaWaits(question));

        SagaEntry offered = world.SagaLog[question];
        int owner = world.Regions[shore].Owner;
        world.Factions[owner].Silver = 100;
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = answer
        } });
        Assert.Equal(answer, world.SagaChosen(question));
        Assert.Equal(answer == 0 ? 100 : 76, world.Factions[owner].Silver);
        var visit = new SagaVisit(question, answer == 0 ? harbour : shore, offered.Day + (answer == 0 ? 12 : 16));
        Assert.Contains(visit, world.PromisedSagaVisits(id));
        RideTo(world, hero, visit.Region);
        string outcome = answer == 0 ? "03_common" : "03_local";
        TickUntil(world, () => Entry(world, id, Tide(outcome).Value) >= 0, 22);
        Assert.Equal(-1, Entry(world, id, Tide(answer == 0 ? "03_local" : "03_common").Value));
        AgeRecord record = WorldLegacy.Record(world, "ashisle-tide", Scenario.Value, id, AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value));
        Assert.Equal(Tide(outcome), Assert.Single(record.Decisions, item => item.Beat == Tide("02_comparison")).EchoBeat);
    }

    private static CampaignSetup Setup(ContentDatabase db, string inherited)
    {
        CampaignSetup full = CampaignSetup.FromScenario(db, Scenario, 811);
        FactionSetup host = full.Factions.Single(faction => faction.Culture.Name == "black_sails") with
        {
            Seat = Hookisle, Holds = new[] { Hookisle, Ashisle }
        };
        FactionSetup rival = full.Factions.Single(faction => faction.Culture.Name == "jargai") with
        {
            Seat = BlackVale, Holds = new[] { BlackVale }
        };
        ContentId sourceId = ContentId.Parse("core:saga/zz_hookisle_vow_02_vow");
        ContentId echoId = ContentId.Parse("core:saga/zz_hookisle_vow_" + inherited);
        Assert.True(db.TryGetSagaBeat(sourceId, out SagaBeatDef? source));
        Assert.True(db.TryGetSagaBeat(echoId, out SagaBeatDef? echo));
        int option = inherited == "03_burial" ? 0 : 1;
        var decision = new AgeDecision(sourceId, Ashisle, source!.Names, source.Options[option].Names, echo!.AnnalsEcho!.Text, echoId);
        var age = new AgeRecord(1, "ashisle-test", Scenario.Value, 100, AgeEnding.LaidDown, new LocalizedText { Ko = "", En = "" },
            Array.Empty<AgeRealm>(), Array.Empty<AgePerson>(), Array.Empty<AgeRelic>(), Array.Empty<AgeField>()) { Decisions = new[] { decision } };
        var setup = new CampaignSetup(db, full.Seed, new[] { host, rival }, Array.Empty<ArmyPlacement>(),
            full.Regions.Where(region => region.Id == Ashisle || region.Id == Hookisle || region.Id == BlackVale).ToArray(),
            calendar: full.Calendar, drifters: 2)
        {
            Victory = new VictoryRules { MinDay = 1, ConquestPercent = 100, Prosperity = 1000, WonderDays = 2 }
        };
        return setup.WithLegacy(new WorldLegacy(new[] { age }));
    }

    private static void Visit(CampaignWorld world, Character hero, int site)
    {
        TickUntil(world, () => world.ExploreObstacle(hero, site) is null, 2);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, Site = site, Press = true
        } });
    }

    private static void TickUntil(CampaignWorld world, Func<bool> condition, int days)
    {
        int latest = world.Tick + days * CampaignWorld.TicksPerDay;
        while (world.Tick < latest && !condition())
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.True(condition(), $"condition unmet on day {world.Day}");
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var save = new SimWriter();
        world.Save(save);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(save.WrittenMemory));
        return copy;
    }

    private static ContentId Tide(string suffix) => ContentId.Parse("core:saga/zz_ashisle_tide_" + suffix);

    private static void Search(CampaignWorld world, int player) =>
        world.Advance(new SimCommand[] { new SearchRegionCommand { Tick = world.Tick, PlayerId = player, Sequence = 0 } });

    private static int Entry(CampaignWorld world, int hero, string name)
    {
        int beat = world.BeatIndex(ContentId.Parse(name));
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i => world.SagaLog[i].Beat == beat && world.SagaLog[i].Hero == hero, -1);
    }
}
