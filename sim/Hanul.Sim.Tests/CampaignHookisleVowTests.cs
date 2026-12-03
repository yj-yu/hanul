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

        CheckMissingCrew(Reload(world, setup), setup, id, hook, ash, allAnswers: answer == 1);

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

    private static void CheckMissingCrew(CampaignWorld world, CampaignSetup setup, int id, int hook, int ash, bool allAnswers)
    {
        Character hero = world.CharacterById(id)!;
        int player = CampaignWorld.HeroPlayerId(id);
        RideTo(world, hero, hook);
        AdvanceTo(world, (world.Day + 1) * CampaignWorld.TicksPerDay);
        int request = Entry(world, id, "06_missing_crew");
        Assert.True(request >= 0);
        SagaVisit ebb = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == request);
        Assert.Equal(new SagaVisit(request, hook, world.Day, Tide: "low"), ebb);
        if (!allAnswers)
        {
            return;
        }

        CampaignWorld wrongTide = Reload(world, setup);
        Survey(wrongTide, high: true, ebb, expected: false);
        Assert.Equal(-1, Entry(wrongTide, id, "07_hook_ebb"));
        Assert.Contains(wrongTide.PromisedSagaVisits(id), visit => visit.SourceEntry == request);
        Survey(world, high: false, ebb, expected: true);
        int ebbEntry = Entry(world, id, "07_hook_ebb");
        Assert.True(ebbEntry >= 0);
        Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.SourceEntry == request);

        world = Reload(world, setup);
        SagaVisit flood = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == ebbEntry);
        Assert.Equal(new SagaVisit(ebbEntry, ash, world.Day, Tide: "high"), flood);
        Assert.False(world.CanSurveySagaVisit(id, flood));
        hero = world.CharacterById(id)!;
        RideTo(world, hero, ash);
        wrongTide = Reload(world, setup);
        Survey(wrongTide, high: false, flood, expected: false);
        Assert.Equal(-1, Entry(wrongTide, id, "08_ash_flood"));
        Assert.Equal(-1, Entry(world, id, "09_missing_roll"));
        Survey(world, high: true, flood, expected: true);
        Assert.True(Entry(world, id, "08_ash_flood") >= 0);
        Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.SourceEntry == ebbEntry);
        AdvanceTo(world, (world.Day + 1) * CampaignWorld.TicksPerDay);
        int hearingIndex = Entry(world, id, "09_missing_roll");
        Assert.True(hearingIndex >= 0);
        SagaEntry hearing = world.SagaLog[hearingIndex];
        string[] endings = ["10_waiting_grain", "10_next_crew", "10_landing_light"];

        for (int option = 0; option < endings.Length; option++)
        {
            CampaignWorld branch = Reload(world, setup);
            Character visitor = branch.CharacterById(id)!;
            var options = branch.SagaBeats[hearing.Beat].Options;
            branch.Regions[ash].Food = 27;
            Assert.Equal("judgmentGrain", branch.SagaChoiceObstacle(hearing, options[0]));
            visitor.Silver = 20;
            Assert.Equal("personalSilver", branch.SagaChoiceObstacle(hearing, options[1]));
            branch.Regions[ash].Food = 28;
            visitor.Silver = 30;
            branch.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = branch.Tick, PlayerId = player, Sequence = 1, Entry = hearingIndex, Option = option } });
            Assert.Equal(option, branch.SagaChosen(hearingIndex));
            Assert.Equal(option == 0 ? 20 : 28, branch.Regions[ash].Food);
            Assert.Equal(option == 1 ? 9 : 30, visitor.Silver);
            int destination = option == 1 ? hook : ash;
            var visit = new SagaVisit(hearingIndex, destination, hearing.Day + 12, FromRegion: option == 1 ? ash : -1);
            Assert.Contains(visit, branch.PromisedSagaVisits(id));
            branch = Reload(branch, setup);
            visitor = branch.CharacterById(id)!;

            if (option == 1)
            {
                RideTo(branch, visitor, hook);
            }
            AdvanceTo(branch, visit.EarliestDay * CampaignWorld.TicksPerDay);
            Assert.Equal(-1, Entry(branch, id, endings[option]));
            AdvanceTo(branch, (visit.EarliestDay + 1) * CampaignWorld.TicksPerDay);
            if (option == 1)
            {
                Assert.Equal(-1, Entry(branch, id, endings[option]));
                RideTo(branch, visitor, ash);
                RideTo(branch, visitor, hook);
                AdvanceTo(branch, (branch.Day + 1) * CampaignWorld.TicksPerDay);
            }

            Assert.True(Entry(branch, id, endings[option]) >= 0);
            Assert.DoesNotContain(visit, branch.PromisedSagaVisits(id));
            AgeRecord annals = Record(branch, id);
            Assert.Equal(Beat(endings[option]), Assert.Single(annals.Decisions, item => item.Beat == Beat("09_missing_roll")).EchoBeat);
        }

        void Survey(CampaignWorld current, bool high, SagaVisit visit, bool expected)
        {
            int deadline = current.Tick + 2 * CampaignWorld.TicksPerDay;
            Character traveler = current.CharacterById(id)!;
            bool Ready() => (high ? current.IsHighTide(current.Tick) : current.IsLowTide(current.Tick))
                && current.SearchObstacle(traveler) is null;
            while (!Ready() && current.Tick < deadline)
            {
                current.Advance(Array.Empty<SimCommand>());
            }
            Assert.True(Ready(), $"Survey blocked on day {current.Day}: {current.SearchObstacle(traveler)}, tide {current.Tide}");
            Assert.Equal(expected, current.CanSurveySagaVisit(id, visit));
            current.Advance(new SimCommand[] { new SearchRegionCommand { Tick = current.Tick, PlayerId = player, Sequence = 0 } });
        }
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
