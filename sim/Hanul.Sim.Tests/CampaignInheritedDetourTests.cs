using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignInheritedDetourTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Archive = ContentId.Parse("core:region/taegyeong");
    private static readonly ContentId Hearing = Story("11_detour");

    [Theory]
    [InlineData("notice", 0, "packed", "dolgol")]
    [InlineData("notice", 1, "record", "baeksugwan")]
    [InlineData("baeksu", 2, "evening", "baeksugwan")]
    [InlineData("baram", 3, "banks", "baramjae")]
    public void TheLatestWitnessedPromiseMattersOnlyWhenTheIceRoadCloses(string precedent, int pick, string result, string place)
    {
        AgeDecision design = Decision("04_restoration", 4, "01_notice");
        AgeDecision commissioned = precedent == "baeksu"
            ? Decision("11_central_commission", 6, "02_baeksugwan") with { EchoBeat = null }
            : Decision("11_shared_commission", 8, "02_baramjae");
        var legacy = new WorldLegacy(new[]
        {
            PriorAge(1, precedent == "notice" ? [design] : [design, commissioned]),
            PriorAge(2, design with { Echo = null, EchoBeat = null }),
        });
        CampaignSetup setup = Setup().WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()));
        CampaignWorld world = CampaignWorld.Create(setup);
        int archive = world.RegionIndexOf(Archive);
        int pass = Region(world, "baeksugwan");
        int across = Region(world, "baramjae");
        Character hero = Claim(world, archive);
        int heroId = hero.Id;
        string[] notices = ["notice", "baeksu", "baram"];
        WaitDay(world);
        Assert.All(notices, other => Assert.Equal(-1, Entry(world, heroId, Story("10_" + other))));
        var stone = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Inscription && world.Sites[site.Site].Region == archive);
        Assert.Equal(SiteKnowledge.Found, world.ExplorerOf(heroId)!.Sites[stone.Site]);
        world.Advance(new SimCommand[]
        {
            new ExploreSiteCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(heroId), Sequence = 0, Site = stone.Site, Press = true },
        });
        WaitDay(world);
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(heroId)!.Sites[stone.Site]);
        Assert.True(Entry(world, heroId, Story("10_" + precedent)) >= 0);
        Assert.Single(notices, candidate => Entry(world, heroId, Story("10_" + candidate)) >= 0);

        int winter = Enumerable.Range(world.Day, world.DaysPerYear)
            .First(day => world.SeasonOf(day) is { Season.Id: "winter", Day: 0 });
        JumpToMorning(world, winter);
        RideTo(world, hero, pass);
        WaitDay(world);
        Assert.Equal("winter", world.SeasonalCrossingSeason(pass, across));
        Assert.True(world.IsIceRoad(pass, across));
        Assert.True(world.IsIceRoad(across, pass));
        Assert.DoesNotContain(across, world.LinksOf(pass));
        Assert.Contains(across, world.TravelLinksOf(pass));
        Assert.Equal(0, world.SeasonalCrossingDaysUntilOpen(pass, across));
        Assert.Null(world.TravelObstacle(hero, across));
        Assert.Equal(-1, Entry(world, heroId, Hearing));

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        JumpToMorning(world, winter + CampaignWorld.SeasonalEbbDays);
        Assert.Equal("seasonal_crossing", world.TravelObstacle(hero, across));
        WaitDay(world);
        int question = Entry(world, heroId, Hearing);
        Assert.True(question >= 0);
        SagaEntry entry = world.SagaLog[question];
        IReadOnlyList<SagaOption> options = world.SagaBeats[entry.Beat].Options;
        int owner = world.Regions[pass].Owner;
        Assert.Equal(owner, entry.Court);
        Assert.Equal(precedent == "notice" ? new[] { 0, 1 } : new[] { 0, 1, pick },
            Enumerable.Range(0, options.Count).Where(index => world.SagaChoiceKnown(entry, options[index])));
        world.Regions[pass].Food = 33;
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(entry, options[0]));
        world.Regions[pass].Food = 34;
        world.Factions[owner].Silver = 17;
        if (pick >= 2)
        {
            Assert.Equal("silver", world.SagaChoiceObstacle(entry, options[pick]));
        }
        world.Factions[owner].Silver = 30;
        world.RealmOf(pass).Order = 50;

        var terms = options[pick].RegionalJudgment;
        Assert.Null(world.SagaChoiceObstacle(entry, options[pick]));
        world.Advance(new SimCommand[]
        {
            new ChooseSagaCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(heroId), Sequence = 0, Entry = question, Option = pick },
        });
        Assert.Equal(pick, world.SagaChosen(question));
        Assert.Equal(34 - (terms?.Grain ?? 0), world.Regions[pass].Food);
        Assert.Equal(30 - (terms?.Cost ?? 0), world.Factions[owner].Silver);
        Assert.Equal(50 + (terms?.Order ?? 0), world.RealmOf(pass).Order);

        int destination = Region(world, place);
        ContentId ending = Story("12_" + result);
        var visit = new SagaVisit(question, destination, entry.Day + 12, FromRegion: pick == 0 ? pass : -1);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Contains(visit, world.PromisedSagaVisits(heroId));
        RideTo(world, hero, destination);
        Assert.Equal(-1, Entry(world, heroId, ending));
        JumpToMorning(world, visit.EarliestDay);
        if (pick == 0)
        {
            WaitDay(world);
            Assert.Equal(-1, Entry(world, heroId, ending));
            RideTo(world, hero, pass);
            RideTo(world, hero, destination);
        }
        WaitDay(world);
        Assert.True(Entry(world, heroId, ending) >= 0);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(heroId));
        AgeRecord archived = WorldLegacy.Record(world, "ice-detour", "core:scenario/border_war", heroId, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(ending, Assert.Single(archived.Decisions, decision => decision.Beat == Hearing).EchoBeat);
        VerifyInheritedMeals(archived, pick == 0);
    }

    [Fact]
    public void ClosingTheIceRoadWithoutReadingAPrecedentDoesNotOpenTheHearing()
    {
        CampaignSetup setup = Setup().WithLegacy(new WorldLegacy(new[] { PriorAge(1, Decision("04_restoration", 4, "01_notice")) }));
        CampaignWorld world = CampaignWorld.Create(setup);
        int pass = Region(world, "baeksugwan");
        int across = Region(world, "baramjae");
        Character traveler = Claim(world, pass);
        Assert.Equal("seasonal_crossing", world.TravelObstacle(traveler, across));
        Assert.Null(world.TravelObstacle(traveler, Region(world, "dolgol")));
        WaitDay(world);
        Assert.Equal(-1, Entry(world, traveler.Id, Hearing));
    }

    private static void VerifyInheritedMeals(AgeRecord age, bool expected)
    {
        CampaignWorld successor = CampaignWorld.Create(Setup().WithLegacy(WorldLegacy.FromBytes(new WorldLegacy(new[] { age }).ToBytes())));
        int pass = Region(successor, "baeksugwan");
        if (!expected)
        {
            Assert.Null(successor.AgeRoadMealAt(pass));
            return;
        }

        SagaRoadMeal meal = Assert.IsType<SagaRoadMeal>(successor.AgeRoadMealAt(pass));
        Character traveler = Claim(successor, pass, needs: true);
        DailyRecord daily = successor.DailyOf(traveler.Id)!;
        traveler.Silver = 0;
        daily.Rations = 0;
        int detour = Region(successor, "dolgol");
        successor.Regions[pass].Food = meal.Grain + meal.Reserve - 1;
        Assert.Equal(0, successor.QuoteRoadDeparture(traveler, detour)!.Value.Rations);
        successor.Regions[pass].Food++;
        Assert.Equal(1, successor.QuoteRoadDeparture(traveler, detour)!.Value.Rations);
        successor.Advance(new SimCommand[]
        {
            new TravelCommand { Tick = successor.Tick, PlayerId = CampaignWorld.HeroPlayerId(traveler.Id), Sequence = 0, Region = detour },
        });
        Assert.Contains(successor.Events, entry => entry.Kind == CampaignEventKind.RoadMealGiven && entry.CharacterA == traveler.Id);
        Assert.Equal(meal.Reserve, successor.Regions[pass].Food);
        Assert.Equal(1, daily.Rations);
    }

    private static CampaignSetup Setup() => CampaignSetup.BorderWar(Content.Value, 711,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));

    private static Character Claim(CampaignWorld world, int home, bool needs = false)
    {
        Character traveler = world.People.First(person => world.MayTravel(person) && person.IsAdultAt(world.Day, world.DaysPerYear));
        traveler.Region = home;
        traveler.Silver = 50;
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(traveler.Id), Sequence = 0, CharacterId = traveler.Id, Needs = needs },
        });
        return traveler;
    }

    private static AgeDecision Decision(string source, int option, string ending)
    {
        ContentId beat = ContentId.Parse("core:saga/zz_two_bells_" + source);
        ContentId outcome = Story(ending);
        Assert.True(Content.Value.TryGetSagaBeat(beat, out SagaBeatDef? question));
        Assert.True(Content.Value.TryGetSagaBeat(outcome, out SagaBeatDef? witnessed));
        return new AgeDecision(beat, Archive, question!.Names, question.Options[option].Names, witnessed!.AnnalsEcho!.Text, outcome);
    }

    private static AgeRecord PriorAge(int number, params AgeDecision[] decisions) => new(number, $"ice-{number}", "core:scenario/border_war", 100,
        AgeEnding.Heavenspire, new LocalizedText { Ko = "", En = "" }, Array.Empty<AgeRealm>(), Array.Empty<AgePerson>(),
        Array.Empty<AgeRelic>(), Array.Empty<AgeField>()) { Decisions = decisions };

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        loaded.Load(new SimReader(writer.WrittenMemory));
        return loaded;
    }

    private static void JumpToMorning(CampaignWorld world, int day)
        => typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, day * CampaignWorld.TicksPerDay);

    private static void WaitDay(CampaignWorld world)
    {
        int day = world.Day;
        while (world.Day == day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static int Entry(CampaignWorld world, int hero, ContentId id) => Enumerable.Range(0, world.SagaLog.Count)
        .FirstOrDefault(index => world.SagaLog[index].Hero == hero && world.SagaLog[index].Beat == world.BeatIndex(id), -1);

    private static ContentId Story(string suffix) => ContentId.Parse("core:saga/zz_two_bells_harvest_" + suffix);
    private static int Region(CampaignWorld world, string id) => world.RegionIndexOf(ContentId.Parse("core:region/" + id));
}
