using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Life's works (숙원): goals beyond conquest, climbed in stages, chosen by nature or by the player, written into the book of lives.</summary>
public sealed class CampaignAspirationTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void ATravelAspirationPointsToKnownUnvisitedLandAndNeverChangesTheCampaign()
    {
        CampaignWorld world = Border(60);
        Character hero = world.People.First(person => world.MayTravel(person)
            && world.TravelLinksOf(person.Region).Any(region => !world.IsSea(region)));
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id },
        });
        world.TakeAspirationNow(hero.Id, Index(world, "world_walker"));
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        int here = world.LocationOf(hero);
        Array.Clear(explorer.Regions);
        explorer.Regions[here] = RegionKnowledge.Visited;
        Assert.Null(world.NextAspirationTravelLead(hero));

        int target = world.TravelLinksOf(here).First(region => !world.IsSea(region) && world.SeasonalCrossingSeason(here, region) is null);
        explorer.Regions[target] = RegionKnowledge.Known;
        ulong before = Hash(world);
        AspirationTravelLead lead = Assert.IsType<AspirationTravelLead>(world.NextAspirationTravelLead(hero));
        Assert.Equal(AspirationMeasure.Visited, lead.Goal.Measure);
        Assert.Equal(target, lead.Region);
        Assert.Equal(-1, lead.Site);
        Assert.Equal(-1, hero.TravelTo);
        Assert.Equal(before, Hash(world));

        explorer.Regions[target] = RegionKnowledge.Visited;
        Assert.Null(world.NextAspirationTravelLead(hero));
    }

    [Fact]
    public void ATravelGoalCanRecommendAKnownCrossingBeforeItsSeasonOpens()
    {
        ContentId scenario = ContentId.Parse("core:scenario/five_continents");
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, scenario, 73));
        int from = world.RegionIndexOf(ContentId.Parse("core:region/coralneck"));
        int to = world.RegionIndexOf(ContentId.Parse("core:region/shakadvipa"));
        Character hero = world.People.First(world.MayTravel);
        int issuer = CampaignWorld.HeroPlayerId(hero.Id);
        hero.Region = from;
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 0, CharacterId = hero.Id },
        });
        world.TakeAspirationNow(hero.Id, Index(world, "world_walker"));
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Array.Clear(explorer.Regions);
        explorer.Regions[from] = RegionKnowledge.Visited;
        explorer.Regions[to] = RegionKnowledge.Known;
        int opening = Enumerable.Range(1, world.DaysPerYear * 2)
            .First(day => world.SeasonOf(day).Season?.Id == "autumn" && world.SeasonOf(day).Day == 0) * CampaignWorld.TicksPerDay;
        var tick = typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!;
        tick.SetValue(world, opening - 1);

        RoadItinerary waiting = Assert.Single(world.RoadItineraries(hero, to));
        Assert.Equal(new RoadSeasonalWait(from, to, opening - 1, opening), waiting.FirstSeasonalWait);
        ulong before = Hash(world);
        var recommended = Assert.IsType<AspirationTravelLead>(world.NextAspirationTravelLead(hero));
        Assert.Equal(to, recommended.Region);
        Assert.Equal(AspirationMeasure.Visited, recommended.Goal.Measure);
        Assert.Equal(before, Hash(world));
        Assert.Equal(-1, hero.TravelTo);

        explorer.Regions[to] = RegionKnowledge.Unknown;
        Assert.Null(world.NextAspirationTravelLead(hero));
        explorer.Regions[to] = RegionKnowledge.Known;
        tick.SetValue(world, opening);
        RoadItinerary open = Assert.Single(world.RoadItineraries(hero, to));
        Assert.Null(open.FirstSeasonalWait);
        Assert.Equal(recommended, world.NextAspirationTravelLead(hero));
    }

    [Fact]
    public void ManyRoadsBesideConquestAreOffered()
    {
        CampaignWorld world = Border(60);
        Assert.True(world.AspirationDefs.Count >= 12);
        Assert.All(world.AspirationDefs, d => Assert.Equal(4, d.Stages.Count));
        Assert.Contains(world.AspirationDefs, d => d.For == AspirationFor.Subject);
        Assert.Contains(world.AspirationDefs, d => d.War < 0);

        // Conquest is one road: most life's works never ask for land.
        int land = world.AspirationDefs.Count(d => d.Stages.Any(s => s.Goals.Any(g => g.Measure is AspirationMeasure.Regions or AspirationMeasure.Conquests)));
        Assert.True(land * 4 < world.AspirationDefs.Count, $"{land} of {world.AspirationDefs.Count} ask for land");
    }

    [Fact]
    public void PeopleTakeUpLifesWorksByTheirNatureAndTheySurviveASave()
    {
        var simulation = new Simulation<CampaignWorld>(Border(61));
        CampaignWorld world = simulation.World;
        for (int i = 0; i < 120 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        var held = world.People.Where(p => p.IsAlive && world.AspirationOf(p.Id) >= 0).Select(p => world.AspirationOf(p.Id)).ToList();
        Assert.True(held.Count >= 5, $"only {held.Count} carry a life's work");
        Assert.True(held.Distinct().Count() >= 4, $"only {held.Distinct().Count()} kinds of life's work");
        Assert.DoesNotContain(world.People, p => world.AspirationOf(p.Id) >= 0 && !p.IsAdultAt(world.AspirationSinceOf(p.Id), world.DaysPerYear));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = Border(61);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
    }

    [Fact]
    public void AStageIsClimbedWhenItsGoalsAreMetAndTheLastOneWritesTheBookOfLives()
    {
        var simulation = new Simulation<CampaignWorld>(Border(62));
        CampaignWorld world = simulation.World;
        int name = Index(world, "name_for_the_ages");
        Character ruler = world.RulerOf(0)!;
        ruler.Fame = 0;
        world.TakeAspirationNow(ruler.Id, name);
        Assert.Equal(name, world.AspirationOf(ruler.Id));
        Assert.Contains(world.AspirationGoals(ruler), g => g.Goal.Measure == AspirationMeasure.Fame && !g.Met);

        ruler.Fame = 1000;
        House house = world.HouseOf(ruler)!;
        house.Prestige = Math.Max(house.Prestige, 500);
        for (int i = 0; i < 5 * CampaignWorld.AspirationCheckDays * CampaignWorld.TicksPerDay && world.AspirationOf(ruler.Id) >= 0; i++)
        {
            simulation.Step();
        }

        Assert.Equal(-1, world.AspirationOf(ruler.Id));
        Assert.Equal(name, world.HonourOf(ruler.Id));
        Assert.Contains(world.LifeWorks, w => w.Person == ruler.Id && w.Aspiration == name);
        Assert.Equal(3, world.Events.Count(e => e.Kind == CampaignEventKind.AspirationRose && e.CharacterA == ruler.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.AspirationFulfilled && e.CharacterA == ruler.Id && e.Value == name);

        ruler.Fame = 0;
        var age = WorldLegacy.Record(world, "completed-goal", "core:scenario/border_war", -1,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Contains(age.People, person => person.Names.Ko == ruler.Name
            && person.Honour == world.AspirationDefs[name].Stages[^1].Title);
    }

    [Fact]
    public void DeedsCountTowardTheLifesWorkTheirDoerCarries()
    {
        CampaignWorld world = Border(63);
        int sword = Index(world, "sword_saint");
        Character ruler = world.RulerOf(0)!;
        world.TakeAspirationNow(ruler.Id, sword);
        world.Record(ruler, DeedKind.WonDuel, -1);
        world.Record(ruler, DeedKind.WonTournament, -1);
        AspirationGoalState duels = world.AspirationGoals(ruler).Single(g => g.Goal.Measure == AspirationMeasure.Duels);
        Assert.Equal(1, duels.Now);

        // Taking up another road starts its count afresh.
        world.TakeAspirationNow(ruler.Id, Index(world, "great_house"));
        world.TakeAspirationNow(ruler.Id, sword);
        Assert.Equal(0, world.AspirationGoals(ruler).Single(g => g.Goal.Measure == AspirationMeasure.Duels).Now);
    }

    [Fact]
    public void TheTravelersLifeGoalCountsExistingDiscoveriesAndFitsThePlayableMap()
    {
        CampaignWorld world = Border(67);
        Character hero = world.People.First(world.MayTravel);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id },
        });
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Site[] landmarks = world.Sites.Where(site => site.Landmark >= 0).ToArray();
        Site site = landmarks.First(site => site.Region != hero.Region && explorer.Sites[site.Id] < SiteKnowledge.Found);
        int firstFinder = world.RulerOf(0)!.Id;
        site.FirstFoundBy = firstFinder;
        explorer.Sites[site.Id] = SiteKnowledge.Rumoured;
        hero.Region = site.Region;
        world.Advance(Array.Empty<SimCommand>());
        Assert.Equal(SiteKnowledge.Found, explorer.Sites[site.Id]);
        Assert.Equal(firstFinder, site.FirstFoundBy);

        int goal = Index(world, "world_walker");
        world.Advance(new SimCommand[]
        {
            new TakeAspirationCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, CharacterId = hero.Id, Aspiration = goal },
        });
        Assert.Equal(goal, world.AspirationOf(hero.Id));
        Array.Fill(explorer.Regions, RegionKnowledge.Visited);
        ReachStage(1);
        var discovered = world.AspirationGoals(hero).Single(progress => progress.Goal.Measure == AspirationMeasure.Landmarks);
        Assert.Equal(landmarks.Count(mark => explorer.Sites[mark.Id] >= SiteKnowledge.Found), discovered.Now);
        Assert.True(discovered.Met);

        ReachStage(2);
        var continental = world.AspirationGoals(hero).Single(progress => progress.Goal.Measure == AspirationMeasure.Continents);
        Assert.Equal(1, continental.Needed);
        Assert.True(continental.Met);

        foreach (Site landmark in landmarks)
        {
            explorer.Sites[landmark.Id] = SiteKnowledge.Found;
        }
        ReachStage(3);
        var last = world.AspirationGoals(hero).Single(progress => progress.Goal.Measure == AspirationMeasure.Landmarks);
        Assert.True(last.Goal.Amount > landmarks.Length);
        Assert.Equal(landmarks.Length, last.Needed);
        Assert.True(last.Met);

        void ReachStage(int stage)
        {
            int until = world.Tick + (CampaignWorld.AspirationCheckDays + 1) * CampaignWorld.TicksPerDay;
            while (world.Tick < until && world.AspirationStageOf(hero.Id) < stage)
            {
                world.Advance(Array.Empty<SimCommand>());
            }
            Assert.Equal(stage, world.AspirationStageOf(hero.Id));
        }
    }

    [Fact]
    public void ATravelingNpcCountsActualArrivalsAndRemembersThemAfterReloading()
    {
        CampaignWorld world = Border(73);
        Character wanderer = world.People.First(world.MayTravel);
        Assert.False(world.IsHero(wanderer.Id));
        int from = wanderer.Region;
        int to = world.LinksOf(from).First();
        int aim = Enumerable.Range(0, world.AimList.Count).First(index => world.AimList[index].Kind == AimKind.Wander);
        Soul soul = world.SoulOf(wanderer.Id)!;
        world.TakeAspirationNow(wanderer.Id, Index(world, "world_walker"));

        Explorer explorer = world.ExplorerOf(wanderer.Id)!;
        Assert.Equal(1, CountVisits());
        Assert.NotEqual(RegionKnowledge.Visited, explorer.Regions[to]);
        RideTo(to);
        Assert.Equal(2, CountVisits());
        RideTo(from);
        Assert.Equal(2, CountVisits());

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = Border(73);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(2, restored.AspirationGoals(restored.CharacterById(wanderer.Id)!).Single().Now);
        Assert.Equal(RegionKnowledge.Visited, restored.ExplorerOf(wanderer.Id)!.Regions[to]);

        int CountVisits() => world.AspirationGoals(wanderer).Single().Now;

        void RideTo(int destination)
        {
            soul.Aim = aim;
            soul.Target = destination;
            soul.Since = world.Day;
            int until = world.Tick + 3 * CampaignWorld.TicksPerDay;
            while (world.Tick < until && wanderer.Region != destination)
            {
                world.Advance(Array.Empty<SimCommand>());
            }
            Assert.Equal(destination, wanderer.Region);
        }
    }

    [Fact]
    public void TheCourtChoosesItsRulersLifesWorkAndOnlyWhatFitsTheirPlace()
    {
        var simulation = new Simulation<CampaignWorld>(Border(64));
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        int peace = Index(world, "bringer_of_peace");
        int folk = Index(world, "champion_of_the_folk");

        simulation.Submit(new TakeAspirationCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, CharacterId = ruler.Id, Aspiration = peace });
        simulation.Submit(new TakeAspirationCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, CharacterId = ruler.Id, Aspiration = peace });
        simulation.Step();
        Assert.Equal(peace, world.AspirationOf(ruler.Id));
        Assert.Equal(-2, world.AspirationWarOf(0));

        // A ruler cannot take up a road meant for those who do not rule.
        Assert.Equal("subject", world.AspirationObstacle(ruler, folk));
        simulation.Submit(new TakeAspirationCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, CharacterId = ruler.Id, Aspiration = folk });
        simulation.Step();
        Assert.Equal(peace, world.AspirationOf(ruler.Id));

        simulation.Submit(new TakeAspirationCommand { Tick = world.Tick, PlayerId = 0, Sequence = 2, CharacterId = ruler.Id, Aspiration = -1 });
        simulation.Step();
        Assert.Equal(-1, world.AspirationOf(ruler.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.AspirationForsaken && e.CharacterA == ruler.Id && e.Amount == 0);
    }

    [Fact]
    public void ARulersLifesWorkEndsWithTheSeat()
    {
        var simulation = new Simulation<CampaignWorld>(Border(65));
        CampaignWorld world = simulation.World;
        Character subject = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General && p.IsAdultAt(world.Day, world.DaysPerYear));
        world.TakeAspirationNow(subject.Id, Index(world, "golden_age"));
        for (int i = 0; i < (CampaignWorld.AspirationCheckDays + 1) * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.Equal(-1, world.AspirationOf(subject.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.AspirationForsaken && e.CharacterA == subject.Id && e.Amount == 1);
    }

    [Fact]
    public void LoadingSnapshotsWithoutLifeGoalsLeavesExistingStateIntact()
    {
        CampaignWorld world = Border(66);
        var oldSnapshot = new SimWriter();
        world.Save(oldSnapshot);
        ulong oldHash = Hash(world);
        Character ruler = world.RulerOf(0)!;
        int aspiration = Index(world, "sage_king");
        world.TakeAspirationNow(ruler.Id, aspiration);
        Assert.NotEqual(oldHash, Hash(world));

        var reader = new SimReader(oldSnapshot.WrittenMemory);
        world.Load(reader);

        Assert.True(reader.EndOfData);
        Assert.Equal(-1, world.AspirationOf(ruler.Id));
        Assert.Empty(world.LifeWorks);
        Assert.Equal(oldHash, Hash(world));
        var rewritten = new SimWriter();
        world.Save(rewritten);
        Assert.Equal(oldSnapshot.WrittenMemory.ToArray(), rewritten.WrittenMemory.ToArray());
    }

    [Fact]
    public void PeaceCountsFullDaysAndResetsWhenWarReturns()
    {
        CampaignSetup border = CampaignSetup.BorderWar(Content.Value, 67, Hanmoe, Cheonwon);
        var setup = new CampaignSetup(Content.Value, border.Seed, border.Factions, border.Armies, border.Regions)
        {
            Wars = "none",
        };
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        world.TakeAspirationNow(ruler.Id, Index(world, "bringer_of_peace"));

        for (int i = 0; i < 4 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.Equal(3, Assert.Single(world.AspirationGoals(ruler)).Now);
        world.DeclareWar(0, 1);
        for (int i = 0; i < CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.Equal(0, Assert.Single(world.AspirationGoals(ruler)).Now);
    }

    private static int Index(CampaignWorld world, string name) => world.AspirationDefs.ToList().FindIndex(d => d.Id.Name == name);

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
}
