using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignHookisleVowTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hookisle = ContentId.Parse("core:region/hookisle");
    private static readonly ContentId Ashisle = ContentId.Parse("core:region/ashisle");
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Festival = ContentId.Parse("core:festival/zz_ashisle_buried_incense");

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheCoastalVowLeavesDifferentPracticesForTheNextAge(int answer)
    {
        CampaignSetup setup = Setup();
        CampaignWorld world = CampaignWorld.Create(setup);
        int hook = world.RegionIndexOf(Hookisle);
        int ash = world.RegionIndexOf(Ashisle);
        Assert.Empty(world.LocalObservancesAt(ash));
        Assert.Null(world.AgeRoadMealAt(ash));

        Character hero = Claim(world, hook);
        int id = hero.Id;
        AdvanceTo(world, 75 * CampaignWorld.TicksPerDay);
        Assert.Equal(-1, Entry(world, id, "01_notice"));
        AdvanceTo(world, 77 * CampaignWorld.TicksPerDay);
        Assert.True(Entry(world, id, "01_notice") >= 0);
        Assert.Equal(-1, Entry(world, id, "02_vow"));
        RideTo(world, hero, ash);
        AdvanceTo(world, (world.Day + 2) * CampaignWorld.TicksPerDay);
        int question = Entry(world, id, "02_vow");
        SagaEntry offered = world.SagaLog[question];
        Assert.True(world.SagaWaits(question));

        int sponsor = world.Regions[ash].Owner;
        IReadOnlyList<SagaOption> options = world.SagaBeats[offered.Beat].Options;
        world.Factions[sponsor].Silver = 27;
        Assert.Equal("silver", world.SagaChoiceObstacle(offered, options[0]));
        Assert.Null(world.SagaChoiceObstacle(offered, options[1]));
        world.Factions[sponsor].Silver = 100;
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 1, Entry = question, Option = answer
        } });
        Assert.Equal(answer, world.SagaChosen(question));
        Assert.Equal(answer == 0 ? 72 : 100, world.Factions[sponsor].Silver);

        AgeRecord unwitnessed = Record(world, id);
        CampaignWorld unfinished = CampaignWorld.Create(setup.WithLegacy(new WorldLegacy(new[] { unwitnessed })));
        Assert.Empty(unfinished.LocalObservancesAt(ash));
        Assert.Null(unfinished.AgeRoadMealAt(ash));
        Assert.DoesNotContain(unfinished.AgeSites, mark => mark.Kind == AgeSiteKind.Memorial);

        var visit = new SagaVisit(question, ash, offered.Day + 16);
        world = Reload(world, setup);
        Assert.Contains(visit, world.PromisedSagaVisits(id));
        AdvanceTo(world, visit.EarliestDay * CampaignWorld.TicksPerDay);
        string followUp = answer == 0 ? "03_burial" : "03_landing";
        Assert.Equal(-1, Entry(world, id, followUp));
        AdvanceTo(world, (visit.EarliestDay + 1) * CampaignWorld.TicksPerDay);
        Assert.True(Entry(world, id, followUp) >= 0);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(id));
        Assert.Equal(-1, Entry(world, id, answer == 0 ? "03_landing" : "03_burial"));
        AgeRecord completed = Record(world, id);
        Assert.Equal(Beat(followUp), Assert.Single(completed.Decisions, decision => decision.Beat == Beat("02_vow")).EchoBeat);

        var legacy = new WorldLegacy(new[] { completed });
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()));
        CampaignWorld successor = CampaignWorld.Create(inherited);
        Character visitor = Claim(successor, ash);
        int visitorId = visitor.Id;
        AgeSite memorial = Assert.Single(successor.AgeSites, marker => marker.Kind == AgeSiteKind.Memorial);
        Assert.Equal(Beat(followUp), memorial.Outcome);
        Assert.Equal(ash, successor.Sites[memorial.Site].Region);
        string inheritedBeat = answer == 0 ? "04_burial_read" : "04_landing_read";
        AdvanceTo(successor, 2 * CampaignWorld.TicksPerDay);
        Assert.Equal(-1, Entry(successor, visitorId, inheritedBeat));

        int dawn = successor.Day + 1;
        while (successor.ExploreObstacle(visitor, memorial.Site) is not null && successor.Day < dawn)
        {
            successor.Advance(Array.Empty<SimCommand>());
        }
        Assert.Null(successor.ExploreObstacle(visitor, memorial.Site));
        successor.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = successor.Tick, PlayerId = CampaignWorld.HeroPlayerId(visitorId), Sequence = 1, Site = memorial.Site, Press = true
        } });
        Assert.Equal(SiteKnowledge.Visited, successor.ExplorerOf(visitorId)!.Sites[memorial.Site]);
        AdvanceTo(successor, (successor.Day + 1) * CampaignWorld.TicksPerDay);
        Assert.True(Entry(successor, visitorId, inheritedBeat) >= 0);
        Assert.Equal(-1, Entry(successor, visitorId, answer == 0 ? "04_landing_read" : "04_burial_read"));
        successor = Reload(successor, inherited);

        if (answer == 0)
        {
            Assert.Null(successor.AgeRoadMealAt(ash));
            Assert.Equal(Festival, Assert.Single(successor.LocalObservancesAt(ash)).Festival.Id);
            SagaVisit ceremony = Assert.Single(successor.PromisedSagaVisits(visitorId), pending => pending.Festival >= 0);
            Assert.Equal(Festival, successor.FestivalDefs[ceremony.Festival].Id);
            AdvanceTo(successor, (ceremony.EarliestDay + 1) * CampaignWorld.TicksPerDay - 1);
            Assert.Equal(-1, Entry(successor, visitorId, "05_burial_observed"));
            successor.Factions[successor.Regions[ash].Owner].Silver = 1000;
            successor.ClearEvents();
            successor.Advance(Array.Empty<SimCommand>());
            Assert.Contains(successor.Events, entry => entry.Kind == CampaignEventKind.FestivalKept && entry.Value == ceremony.Festival);
            Assert.True(Entry(successor, visitorId, "05_burial_observed") >= 0);
            return;
        }

        Assert.Empty(successor.LocalObservancesAt(ash));
        SagaRoadMeal meal = Assert.IsType<SagaRoadMeal>(successor.AgeRoadMealAt(ash));
        successor.CharacterById(visitorId)!.Silver = 0;
        successor.DailyOf(visitorId)!.Rations = 0;
        successor.Regions[ash].Food = meal.Grain + meal.Reserve;
        successor.ClearEvents();
        successor.Advance(new SimCommand[] { new TravelCommand
        {
            Tick = successor.Tick, PlayerId = CampaignWorld.HeroPlayerId(visitorId), Sequence = 2, Region = hook
        } });
        Assert.Contains(successor.Events, entry => entry.Kind == CampaignEventKind.RoadMealGiven && entry.CharacterA == visitorId);
        Assert.Equal(meal.Reserve, successor.Regions[ash].Food);
    }

    private static CampaignSetup Setup()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup full = CampaignSetup.FromScenario(content, Scenario, 811);
        ContentId culture = ContentId.Parse("core:culture/black_sails");
        FactionSetup host = full.Factions.Single(faction => faction.Culture == culture) with
        {
            Seat = Hookisle, Holds = new[] { Hookisle, Ashisle }
        };
        return new CampaignSetup(content, full.Seed, new[] { host }, Array.Empty<ArmyPlacement>(),
            full.Regions.Where(region => region.Id == Hookisle || region.Id == Ashisle).ToArray(),
            calendar: full.Calendar, drifters: 2);
    }

    private static Character Claim(CampaignWorld world, int region)
    {
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = region;
        hero.Silver = 300;
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true
        } });
        return hero;
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var save = new SimWriter();
        world.Save(save);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(save.WrittenMemory));
        return copy;
    }

    private static AgeRecord Record(CampaignWorld world, int hero) =>
        WorldLegacy.Record(world, "coastal-vow", Scenario.ToString(), hero, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));

    private static void AdvanceTo(CampaignWorld world, int tick)
    {
        while (world.Tick < tick)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_hookisle_vow_" + suffix);

    private static int Entry(CampaignWorld world, int hero, string suffix)
    {
        int beat = world.BeatIndex(Beat(suffix));
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Beat == beat && world.SagaLog[index].Hero == hero, -1);
    }
}
