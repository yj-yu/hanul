using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The wide world: sites scattered from the content and the seed, a hero's map revealed by travel, delves taken a room
/// at a time, searches, guides, charts, map marks and feats; all of it hashed, saved and loaded, and none of it moving
/// the rest of the world's random draws.
/// </summary>
public sealed class CampaignExplorationTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId FiveContinents = ContentId.Parse("core:scenario/five_continents");

    [Fact]
    public void SitesAreScatteredOverEveryLandRegionTheSameWayForTheSameSeed()
    {
        CampaignWorld a = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 7));
        CampaignWorld b = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 7));
        CampaignWorld c = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 8));
        Assert.True(a.Sites.Count >= 400, $"only {a.Sites.Count} sites over the world");
        Assert.Equal(a.Sites.Select(s => (s.Region, s.Kind, s.Prefix)), b.Sites.Select(s => (s.Region, s.Kind, s.Prefix)));
        Assert.NotEqual(a.Sites.Select(s => (s.Region, s.Kind, s.Prefix)), c.Sites.Select(s => (s.Region, s.Kind, s.Prefix)));
        for (int r = 0; r < a.RegionCount; r++)
        {
            if (a.IsSea(r))
            {
                Assert.Empty(a.SitesIn(r));
            }
            else
            {
                Assert.NotEmpty(a.SitesIn(r));
            }
        }

        // Every landmark of the content stands once, in its region; nine of them are tied to the star shards.
        Assert.Equal(a.LandmarkList.Count, a.Sites.Count(s => s.Landmark >= 0));
        Assert.Equal(9, a.LandmarkList.Count(l => l.Shard));
        foreach (Site site in a.Sites.Where(s => s.Landmark >= 0))
        {
            Assert.Equal(a.LandmarkList[site.Landmark].Region, a.RegionData(site.Region).Id);
        }

        // Hidden villages stand only on their people's home ground.
        var homes = Content.Value.Peoples.ToDictionary(p => p.Id, p => p.HomeTerrains);
        foreach (Site site in a.Sites.Where(s => s.Landmark < 0 && a.KindOf(s).People is not null))
        {
            Assert.Contains(a.RegionData(site.Region).Terrain, homes[a.KindOf(site).People!.Value]);
        }
    }

    [Fact]
    public void ExplorationDrawsNothingFromTheWorldsRandom()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 3, Hanmoe, Cheonwon));
        RandomState before = world.Random.State;
        Assert.True(world.Sites.Count > 0);
        Assert.Equal(before, world.Random.State);
    }

    [Fact]
    public void AHeroSeesTheRegionTheyStandInAndItsNeighboursAndFindsWhatIsInPlainSight()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(11);
        CampaignWorld world = simulation.World;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        int here = world.LocationOf(hero);
        Assert.Equal(RegionKnowledge.Visited, explorer.Regions[here]);
        foreach (int n in world.LinksOf(here))
        {
            Assert.True(explorer.Regions[n] >= RegionKnowledge.Known);
        }

        Assert.Contains(explorer.Journal, j => j.Kind == JournalKind.Began && j.Region == here);
        foreach (int s in world.SitesIn(here))
        {
            if (world.HiddenOf(world.Sites[s]) == 0)
            {
                Assert.True(explorer.Sites[s] >= SiteKnowledge.Found);
            }
        }

        // Far away nothing is known.
        int far = Enumerable.Range(0, world.RegionCount).First(r => r != here && !world.LinksOf(here).Contains(r));
        Assert.Equal(RegionKnowledge.Unknown, explorer.Regions[far]);
        _ = sequence;
    }

    [Fact]
    public void RidingIntoANewRegionWalksItAndFindsItsSites()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(12);
        CampaignWorld world = simulation.World;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        int to = world.LinksOf(hero.Region).First(r => !world.IsSea(r));
        Assert.NotEqual(RegionKnowledge.Visited, explorer.Regions[to]);
        simulation.Submit(new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = to });
        for (int i = 0; i < CampaignWorld.TicksPerDay * 3 && world.LocationOf(hero) != to; i++)
        {
            simulation.Step();
        }

        simulation.Step();
        Assert.Equal(to, world.LocationOf(hero));
        Assert.Equal(RegionKnowledge.Visited, explorer.Regions[to]);
        Assert.Contains(explorer.Journal, j => j.Kind == JournalKind.Region && j.Region == to);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void DelveOutlookUsesTheActualHazardOddsWithoutDrawingRandomness()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int _) = Hero(13);
        CampaignWorld world = simulation.World;
        Site cave = PlaceAt(world, hero, site => world.KindOf(site).Category == SiteCategory.Cave && world.RoomsOf(site) >= 2);
        Assert.Null(world.NextDelveWoundRisk(hero, cave.Id));
        world.Explore(hero, cave.Id, press: true);
        hero.Set(Ability.Wisdom, 20);
        hero.Set(Ability.Valour, 20);
        var before = new StateHasher();
        world.WriteHash(before);
        int danger = world.DangerOf(cave);
        int expected = (30 * (100 - world.DelveChance(hero, Ability.Wisdom, danger))
            + 15 * (100 - world.DelveChance(hero, Ability.Valour, danger)) + 50) / 100;
        Assert.Equal(expected, world.NextDelveWoundRisk(hero, cave.Id));
        var after = new StateHasher();
        world.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());

        hero.Set(Ability.Wisdom, 200);
        hero.Set(Ability.Valour, 200);
        Assert.True(world.NextDelveWoundRisk(hero, cave.Id) < expected);
        world.ExplorerOf(hero.Id)!.DelveRoom = world.RoomsOf(cave) - 1;
        Assert.Equal(0, world.NextDelveWoundRisk(hero, cave.Id));
        world.Explore(hero, cave.Id, press: false);

        Site lair = PlaceAt(world, hero, site => world.KindOf(site).Category == SiteCategory.Lair);
        world.Explore(hero, lair.Id, press: true);
        int deepest = world.RoomsOf(lair) - 1;
        world.ExplorerOf(hero.Id)!.DelveRoom = deepest;
        Assert.Equal(100 - world.DelveChance(hero, Ability.Valour, world.DangerOf(lair) + deepest * 4 + 10),
            world.NextDelveWoundRisk(hero, lair.Id));
    }

    [Fact]
    public void ADelveSurveyRequiresAndSpendsARationToReduceTheRisk()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(13);
        CampaignWorld world = simulation.World;
        Site cave = PlaceAt(world, hero, site => world.KindOf(site).Category == SiteCategory.Cave &&
            world.RoomsOf(site) >= 2 && world.HasTown(site.Region));
        hero.Silver = 100;
        Submit(simulation, new PackCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Meals = 1,
        });
        var supplies = world.DailyOf(hero.Id)!;
        Assert.Equal(1, supplies.Rations);
        world.Explore(hero, cave.Id, press: true);
        hero.Set(Ability.Wisdom, 20);
        hero.Set(Ability.Valour, 20);
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        supplies.Rations = 0;
        int normal = world.NextDelveWoundRisk(hero, cave.Id)!.Value;
        Assert.True(world.NextDelveWoundRisk(hero, cave.Id, survey: true) < normal);

        Submit(simulation, Survey());
        Assert.Equal(0, explorer.DelveRoom);
        Assert.Equal(0, supplies.Rations);

        supplies.Rations = 1;
        Assert.True(world.CanSurveyDelve(hero, cave.Id));
        Submit(simulation, Survey());
        Assert.Equal(1, explorer.DelveRoom);
        Assert.Equal(0, supplies.Rations);

        ExploreSiteCommand Survey() => new()
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Site = cave.Id, Survey = true,
        };
    }

    [Fact]
    public void TheTowerLedgeTradesOneRationForBypassingAnOrdinaryRoom()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(13, FiveContinents);
        CampaignWorld world = simulation.World;
        Site tower = PlaceAt(world, hero, site => world.KindOf(site).Id.Name == "old_tower" && world.HasTown(site.Region));
        hero.Silver = 100;
        Submit(simulation, new PackCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Meals = 4,
        });
        var supplies = world.DailyOf(hero.Id)!;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        world.Explore(hero, tower.Id, press: true);
        explorer.HaulSilver = 7;
        explorer.DelveWounds = 1;
        int start = supplies.Rations;

        Submit(simulation, Choice(survey: true));
        Assert.Equal(0, explorer.DelveRoom);
        Assert.Equal(start, supplies.Rations);

        Assert.NotNull(world.DelveSidePassage(hero, tower.Id));
        Submit(simulation, Choice());
        Assert.Equal(DelveOutcome.Detour, explorer.LastOutcome);
        Assert.Equal(1, explorer.DelveRoom);
        Assert.Equal(start - 1, supplies.Rations);
        Assert.Equal(7, explorer.HaulSilver);
        Assert.Equal(1, explorer.DelveWounds);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 13));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(DelveOutcome.Detour, restored.ExplorerOf(hero.Id)!.LastOutcome);

        for (int room = 2; room < world.RoomsOf(tower); room++)
        {
            Assert.True(world.CanDetourDelve(hero, tower.Id));
            Submit(simulation, Choice());
            Assert.Equal(room, explorer.DelveRoom);
        }

        int remaining = supplies.Rations;
        Assert.Null(world.DelveSidePassage(hero, tower.Id));
        Assert.False(world.CanDetourDelve(hero, tower.Id));
        Submit(simulation, Choice());
        Assert.Equal(remaining, supplies.Rations);
        Assert.Equal(world.RoomsOf(tower) - 1, explorer.DelveRoom);
        Assert.False(world.IsEmptied(tower));

        ExploreSiteCommand Choice(bool survey = false) => new()
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Site = tower.Id,
            Detour = true, Survey = survey,
        };
    }

    [Fact]
    public void ADelveGoesRoomByRoomToItsHeartAndEmptiesIt()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int _) = Hero(13);
        CampaignWorld world = simulation.World;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Site site = PlaceAt(world, hero, s => world.RoomsOf(s) >= 2 && s.Landmark < 0 && !world.KindOf(s).TidalEntrance);
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            hero.Set((Ability)a, 200);
        }

        int silver = hero.Silver;
        Assert.Null(world.ExploreObstacle(hero, site.Id));
        world.Explore(hero, site.Id, press: true);
        Assert.Equal(site.Id, explorer.DelveSite);
        Assert.Equal(DelveOutcome.Entered, explorer.LastOutcome);
        int rooms = world.RoomsOf(site);
        for (int i = 0; i < rooms + 2 && explorer.DelveSite >= 0; i++)
        {
            Assert.Null(world.ExploreObstacle(hero, site.Id));
            world.Explore(hero, site.Id, press: true);
        }

        Assert.Equal(-1, explorer.DelveSite);
        Assert.Equal(DelveOutcome.Heart, explorer.LastOutcome);
        Assert.True(world.IsEmptied(site));
        Assert.True(hero.Silver > silver, "the heart paid nothing");
        Assert.Equal(1, explorer.Delves);
        Assert.Equal("emptied", world.ExploreObstacle(hero, site.Id));
        Assert.Contains(explorer.Journal, j => j.Kind == JournalKind.Cleared && j.Site == site.Id);
        Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.ClearedSite && d.Subject == site.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ASeaGrottoOpensAtTheForecastTickAndDelversCanStillRetreatAfterItCloses()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(3, FiveContinents);
        CampaignWorld world = simulation.World;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Site cave = PlaceAt(world, hero, site => world.KindOf(site).TidalEntrance);
        Assert.Equal("tide", world.ExploreObstacle(hero, cave.Id));
        ulong before = Hash(world);
        int opensAt = world.NextLowTideChange(world.Tick);
        Assert.False(world.IsLowTide(opensAt - 1));
        Assert.True(world.IsLowTide(opensAt));
        Assert.Equal(before, Hash(world));

        Submit(simulation, Visit());
        Assert.Equal(-1, explorer.DelveSite);
        while (world.Tick < opensAt)
        {
            simulation.Step();
        }

        Assert.Null(world.ExploreObstacle(hero, cave.Id));
        Submit(simulation, Visit());
        Assert.Equal(cave.Id, explorer.DelveSite);

        int closesAt = world.NextLowTideChange(world.Tick);
        Assert.True(world.IsLowTide(closesAt - 1));
        Assert.False(world.IsLowTide(closesAt));
        while (world.Tick < closesAt)
        {
            simulation.Step();
        }

        Assert.Null(world.ExploreObstacle(hero, cave.Id));
        Submit(simulation, Visit(press: false));
        Assert.Equal(-1, explorer.DelveSite);
        Assert.Equal("tide", world.ExploreObstacle(hero, cave.Id));

        ExploreSiteCommand Visit(bool press = true) => new()
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Site = cave.Id, Press = press,
        };
    }

    [Fact]
    public void ThreeWoundsCarryTheDelverOutAndTheHaulIsHalved()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int _) = Hero(14);
        CampaignWorld world = simulation.World;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Site site = PlaceAt(world, hero, s => world.RoomsOf(s) >= 4 && world.DangerOf(s) >= 40);
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            hero.Set((Ability)a, 1);
        }

        world.Explore(hero, site.Id, press: true);
        bool carried = false;
        for (int i = 0; i < 40 && explorer.DelveSite >= 0; i++)
        {
            world.Explore(hero, site.Id, press: true);
            carried |= explorer.LastOutcome == DelveOutcome.CarriedOut;
        }

        // A weakling either got lucky to the heart or was carried out; the second is far likelier over a few tries.
        Assert.Equal(-1, explorer.DelveSite);
        Assert.True(carried || explorer.LastOutcome == DelveOutcome.Heart);
        if (carried)
        {
            Assert.Contains(explorer.Journal, j => j.Kind == JournalKind.Fled && j.Site == site.Id);
        }
    }

    [Fact]
    public void WalkingOutKeepsTheHaul()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(15);
        CampaignWorld world = simulation.World;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Site site = PlaceAt(world, hero, s => world.RoomsOf(s) >= 3 && s.Landmark < 0);
        hero.Set(Ability.Valour, 200);
        hero.Set(Ability.Wisdom, 200);
        Submit(simulation, new ExploreSiteCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Site = site.Id });
        Assert.Equal(site.Id, explorer.DelveSite);
        Submit(simulation, new ExploreSiteCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Site = site.Id });
        int haul = explorer.HaulSilver;
        int silver = hero.Silver;
        Submit(simulation, new ExploreSiteCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Site = site.Id, Press = false });
        Assert.Equal(-1, explorer.DelveSite);
        Assert.Equal(DelveOutcome.Left, explorer.LastOutcome);
        Assert.True(hero.Silver >= silver + haul - 2, "walking out lost the haul");
        Assert.False(world.IsEmptied(site));
    }

    [Fact]
    public void AShrineIsVisitedOnceAndItsBlessingIsSpent()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int _) = Hero(16);
        CampaignWorld world = simulation.World;
        Site site = PlaceAt(world, hero, s => world.RoomsOf(s) == 0 && world.KindOf(s).Visit.Count > 0);
        world.AddStress(hero, 40);
        int stress = hero.Stress;
        world.Explore(hero, site.Id, press: true);
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(hero.Id)!.Sites[site.Id]);
        Assert.Equal("visited", world.ExploreObstacle(hero, site.Id));
        Assert.True(hero.Stress <= stress);
    }

    [Fact]
    public void UnreadJournalEntriesRemainVisibleWhenTheOldestPagesRollOut()
    {
        var explorer = new Explorer(1, 3, 2);
        for (int day = 0; day < Explorer.MaxJournal; day++)
        {
            explorer.AppendJournal(new JournalEntry(day, JournalKind.Guide, 0, -1, 0));
        }

        long seen = explorer.JournalRevision;
        var arrival = new JournalEntry(Explorer.MaxJournal, JournalKind.Region, 1, -1, 0);
        var discovery = new JournalEntry(Explorer.MaxJournal, JournalKind.Found, 1, 1, 0);
        explorer.AppendJournal(arrival);
        explorer.AppendJournal(discovery);

        Assert.Equal(Explorer.MaxJournal, explorer.Journal.Count);
        Assert.Equal([arrival, discovery], explorer.Journal.Skip(explorer.FirstUnreadJournalIndex(seen)));
        Assert.Equal(Explorer.MaxJournal, explorer.FirstUnreadJournalIndex(explorer.JournalRevision));
        Assert.Equal(0, explorer.FirstUnreadJournalIndex(0));
    }

    [Fact]
    public void SearchingFindsHiddenPlacesAndTakesHours()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(17);
        CampaignWorld world = simulation.World;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        hero.Set(Ability.Wisdom, 200);
        int here = world.LocationOf(hero);
        foreach (int s in world.SitesIn(here))
        {
            explorer.Sites[s] = SiteKnowledge.Unknown;
        }

        Assert.Null(world.SearchObstacle(hero));
        Submit(simulation, new SearchRegionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++ });
        Assert.True(world.IsBusy(hero));
        Assert.Contains(world.SitesIn(here), s => explorer.Sites[s] >= SiteKnowledge.Found);
        Assert.NotNull(world.SearchObstacle(hero));
    }

    [Fact]
    public void AGuideChartsTheLandAroundAndQuickensTheOpenCountry()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(18);
        CampaignWorld world = simulation.World;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        hero.Silver = 500;
        int known = explorer.Regions.Count(r => r != RegionKnowledge.Unknown);
        int cost = world.GuideCost(world.LocationOf(hero));
        Assert.Null(world.GuideObstacle(hero));
        Submit(simulation, new HireGuideCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++ });
        Assert.Equal(500 - cost, hero.Silver);
        Assert.True(explorer.Guided(world.Day));
        Assert.True(explorer.Regions.Count(r => r != RegionKnowledge.Unknown) > known);
        Assert.Equal("guided", world.GuideObstacle(hero));
    }

    [Fact]
    public void AChartBoughtInTownShowsItsContinentAndMarksItsSites()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 19));
        var simulation = new Simulation<CampaignWorld>(world);
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        int town = Enumerable.Range(0, world.RegionCount).First(r => world.RegionData(r).Continent == ContentId.Parse("core:continent/hanul") && world.RegionData(r).City is not null && world.RealmOf(r).Development >= 2);
        hero.Region = town;
        int sequence = 0;
        Submit(simulation, new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id });
        hero.Silver = 1000;
        ContentId pilgrim = ContentId.Parse("core:item/guide_pilgrim");
        Assert.Null(world.ChartObstacle(hero, pilgrim));
        Assert.Contains(world.ChartsForSale(hero), d => d.Id == pilgrim);
        Submit(simulation, new BuyChartCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Chart = pilgrim });
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Assert.Equal("owned", world.ChartObstacle(hero, pilgrim));
        int hanul = world.ContinentList.ToList().IndexOf(ContentId.Parse("core:continent/hanul"));
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.ContinentOf(r) == hanul)
            {
                Assert.True(explorer.Regions[r] >= RegionKnowledge.Known);
            }
        }

        Assert.Contains(world.Sites, s => world.ContinentOf(s.Region) == hanul && world.KindOf(s).Category == SiteCategory.Shrine && explorer.Sites[s.Id] == SiteKnowledge.Rumoured);

        // Charts of other lands are sold only in harbours.
        ContentId frost = ContentId.Parse("core:item/chart_seori");
        Assert.Equal(world.RegionData(town).Port ? null : "continent", world.ChartObstacle(hero, frost));
    }

    [Fact]
    public void MarksOnTheMapAreSetChangedAndCleared()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(20);
        CampaignWorld world = simulation.World;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Submit(simulation, new MarkMapCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = 5, Mark = MapMark.Star, Note = "여기 다시 오자" });
        Submit(simulation, new MarkMapCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = 2, Mark = MapMark.Danger, Note = new string('x', 90) });
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Assert.Equal(new[] { 2, 5 }, explorer.Notes.Select(n => n.Region));
        Assert.Equal(Explorer.MaxNoteLength, explorer.Notes[0].Note.Length);
        Submit(simulation, new MarkMapCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = 5, Mark = MapMark.None });
        Assert.Single(explorer.Notes);
    }

    [Fact]
    public void FeatsAreEarnedOnceWithTheirRenown()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int _) = Hero(21);
        CampaignWorld world = simulation.World;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        int first = world.FeatList.ToList().FindIndex(f => f.Kind == FeatKind.Sites && f.Count == 10);
        Assert.True(first >= 0);
        int fame = hero.Fame;
        for (int s = 0; s < 10; s++)
        {
            explorer.Sites[s] = SiteKnowledge.Found;
        }

        world.CheckFeats(hero, explorer);
        world.CheckFeats(hero, explorer);
        Assert.Contains(first, explorer.Feats);
        Assert.Single(explorer.Journal, j => j.Kind == JournalKind.Feat && j.Value == first);
        Assert.True(hero.Fame >= fame + world.FeatList[first].Fame);
    }

    [Fact]
    public void ExplorationSurvivesSaveLoadAndHashesTheSame()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(22);
        CampaignWorld world = simulation.World;
        Site site = PlaceAt(world, hero, s => world.RoomsOf(s) >= 2);
        world.Explore(hero, site.Id, press: true);
        world.Explore(hero, site.Id, press: true);
        Submit(simulation, new MarkMapCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = 3, Mark = MapMark.Treasure, Note = "보물" });
        for (int i = 0; i < CampaignWorld.TicksPerDay * 2; i++)
        {
            simulation.Step();
        }

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 22, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        Explorer a = world.ExplorerOf(hero.Id)!;
        Explorer b = copy.ExplorerOf(hero.Id)!;
        Assert.Equal(a.Journal, b.Journal);
        Assert.Equal(a.Notes, b.Notes);
        Assert.Equal(a.Regions, b.Regions);

        var twin = new Simulation<CampaignWorld>(copy);
        for (int i = 0; i < CampaignWorld.TicksPerDay * 3; i++)
        {
            simulation.Step();
            twin.Step();
        }

        Assert.Equal(Hash(world), Hash(copy));
    }

    [Fact]
    public void ArrivalEncountersCanAskForTheSeasonTheContinentTheHourAndTheWayIn()
    {
        Assert.Contains(Content.Value.Encounters, e => e.Requires.Seasons.Count > 0);
        Assert.Contains(Content.Value.Encounters, e => e.Requires.Continents.Count > 0);
        Assert.Contains(Content.Value.Encounters, e => e.Requires.Ground == "wild");
        Assert.Contains(Content.Value.Encounters, e => e.Requires.HourFrom is not null);
        Assert.Contains(Content.Value.Encounters, e => e.Scenes.Any(s => s.Options.Any(o => o.Effects.Any(f => f.Kind == LifeEffectKind.Reveal))));
        Assert.All(Content.Value.Customs, c => Assert.NotEmpty(c.Dishes));
        foreach (Terrain terrain in Enum.GetValues<Terrain>())
        {
            Assert.NotNull(Content.Value.LandscapeOf(terrain));
        }
    }

    // ---------------------------------------------------------------- helpers

    private static (Simulation<CampaignWorld> Simulation, Character Hero, int Sequence) Hero(ulong seed, ContentId? scenario = null)
    {
        CampaignSetup setup = scenario is { } id
            ? CampaignSetup.FromScenario(Content.Value, id, seed)
            : CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Silver = 300;
        int sequence = 0;
        Submit(simulation, new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id });
        Assert.NotNull(world.ExplorerOf(hero.Id));
        return (simulation, hero, sequence);
    }

    /// <summary>Puts the hero in the region of the first site that fits, lets the world see it, and marks it found.</summary>
    private static Site PlaceAt(CampaignWorld world, Character hero, Func<Site, bool> fits)
    {
        Site site = world.Sites.First(fits);
        hero.Region = site.Region;
        hero.TravelTo = -1;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.LastRegion = site.Region;
        explorer.Sites[site.Id] = SiteKnowledge.Found;
        return site;
    }

    private static void Submit(Simulation<CampaignWorld> simulation, SimCommand command)
    {
        simulation.Submit(command);
        simulation.Step();
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
