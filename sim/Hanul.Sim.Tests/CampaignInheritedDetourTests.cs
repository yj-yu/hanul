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

    [Theory]
    [InlineData(0, "stores")]
    [InlineData(2, "pots")]
    public void WartimeKitchenChoicesRespectBothTheMarketAndTheStores(int option, string outcome)
    {
        var (setup, world, hero, question, _, _) = WartimeKitchen();
        int pass = Region(world, "baeksugwan");
        int sender = Region(world, "dolgol");
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int keeper = world.Regions[pass].Owner;
        var hearing = world.SagaLog[question];
        var choices = world.SagaBeats[hearing.Beat].Options;
        world.Regions[pass].Food = 19;
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(hearing, choices[0]));
        world.Regions[pass].Food = 20;
        Assert.Null(world.SagaChoiceObstacle(hearing, choices[0]));

        hero.Faction = keeper;
        Assert.Equal("reliefNeutral", world.SagaChoiceObstacle(hearing, choices[1]));
        hero.Faction = -1;
        world.CityAt(pass)!.Peril = 2;
        Assert.Equal("reliefBorder", world.SagaChoiceObstacle(hearing, choices[1]));
        world.CityAt(pass)!.Peril = 0;
        Assert.Null(world.SagaChoiceObstacle(hearing, choices[1]));
        int rice = world.CommodityIndexOf(ContentId.Parse("core:commodity/rice"));
        SetMarketFood(world, pass, rice, 10_000);
        Assert.Equal("reliefBorder", world.SagaChoiceObstacle(hearing, choices[1]));
        SetMarketFood(world, pass, rice, 0);

        world.RealmOf(pass).Order = 50;
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = option } });
        Assert.Equal(option, world.SagaChosen(question));
        Assert.Equal(option == 0 ? 14 : 20, world.Regions[pass].Food);
        Assert.Equal(option == 0 ? 54 : 50, world.RealmOf(pass).Order);
        Assert.Equal(WartimeTradeClosure.HostileCourts, world.TradeWarClosureBetween(sender, pass));

        var visit = new SagaVisit(question, pass, hearing.Day + 12);
        world = Reload(world, setup);
        Assert.Contains(visit, world.PromisedSagaVisits(hero.Id));
        ContentId ending = Story("23_" + outcome);
        Assert.Equal(-1, Entry(world, hero.Id, ending));
        JumpToMorning(world, visit.EarliestDay);
        WaitDay(world);
        Assert.True(Entry(world, hero.Id, ending) >= 0);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(hero.Id));
        Assert.Equal(ending, WartimeEcho(world, hero.Id));
    }

    [Fact]
    public void OnlyUnloadedEscortedReliefFulfilsTheWartimePromiseAcrossASave()
    {
        var (setup, world, hero, question, pass, supply) = WartimeKitchen();
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        int rice = world.CommodityIndexOf(ContentId.Parse("core:commodity/rice"));
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = 1 } });
        Assert.Equal(1, world.SagaChosen(question));
        Assert.Null(WartimeEcho(world, id));
        RideTo(world, hero, supply);
        WaitDay(world);
        Assert.True(Entry(world, id, Story("22_wagon")) >= 0);
        SetMarketFood(world, supply, rice, 30_000);
        SetMarketFood(world, pass, rice, 0);
        world.Ways[world.WayBetween(supply, pass)].Camp = 0;
        FrontierReliefWagonQuote offer = Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, pass, 3));
        int purse = hero.Silver;
        world.Advance(new SimCommand[] { new SendFrontierReliefWagonCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Offer = offer } });
        Passer wagon = Assert.Single(world.Passers, item => world.PasserKindOf(item).Role == "relief");
        Assert.Equal(purse - offer.Silver, hero.Silver);
        Assert.Equal(27_000, world.CityAt(supply)!.Stock[rice]);
        world.Advance(new SimCommand[] { new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Region = pass } });
        Assert.Null(world.PasserObstacle(hero, wagon.Id, PasserAct.Escort));
        world.Advance(new SimCommand[] { new MeetPasserCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Passer = wagon.Id, Act = PasserAct.Escort } });
        Assert.Equal(id, wagon.Escort);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Equal(id, world.PasserById(wagon.Id)!.Escort);

        CampaignWorld atGate = Reload(world, setup);
        Character arriving = atGate.CharacterById(id)!;
        arriving.ArriveTick = atGate.Tick;
        LandWagon(atGate, wagon.Id);
        Assert.Equal(3_000, atGate.CityAt(pass)!.Stock[rice]);
        Assert.Equal(3, atGate.GratitudeOf(id, pass));
        Assert.Null(WartimeEcho(atGate, id));
        atGate.Advance([]);
        Assert.Equal(pass, arriving.Region);
        Assert.Equal(Story("23_delivery"), WartimeEcho(atGate, id));

        int arrivalDeadline = world.Day + 3;
        while (hero.TravelTo >= 0 && world.Day < arrivalDeadline)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.Equal(-1, hero.TravelTo);
        Assert.Equal(pass, hero.Region);
        Assert.Null(WartimeEcho(world, id));

        CampaignWorld turnedBack = Reload(world, setup);
        turnedBack.CityAt(pass)!.Peril = 2;
        LandWagon(turnedBack, wagon.Id);
        Assert.Null(WartimeEcho(turnedBack, id));
        Assert.Equal(0, turnedBack.CityAt(pass)!.Stock[rice]);
        Assert.Equal(30_000, turnedBack.CityAt(supply)!.Stock[rice]);

        CampaignWorld unescorted = Reload(world, setup);
        unescorted.PasserById(wagon.Id)!.Escort = -1;
        LandWagon(unescorted, wagon.Id);
        Assert.Equal(3_000, unescorted.CityAt(pass)!.Stock[rice]);
        Assert.Null(WartimeEcho(unescorted, id));

        LandWagon(world, wagon.Id);
        Assert.Equal(3_000, world.CityAt(pass)!.Stock[rice]);
        Assert.Equal(3, world.GratitudeOf(id, pass));
        Assert.Equal(WartimeTradeClosure.HostileCourts, world.TradeWarClosureBetween(supply, pass));
        Assert.Equal(Story("23_delivery"), WartimeEcho(world, id));
        Assert.Equal(Story("23_delivery"), WartimeEcho(Reload(world, setup), id));
    }

    [Theory]
    [InlineData(0, "receipt")]
    [InlineData(1, "kitchen")]
    [InlineData(2, "terms")]
    public void ReturningResidentIsNamedInTheHearingAndItsAccountingAfterReload(int option, string outcome)
    {
        var (setup, world, hero, pantry, pass, sender) = WartimeKitchen();
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int court = world.Regions[pass].Owner;
        int rice = world.CommodityIndexOf(ContentId.Parse("core:commodity/rice"));
        var hearing = Story("30_homecoming");

        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = pantry, Option = 2 } });
        int kitchenDay = world.SagaLog[pantry].Day;
        world = Reload(world, setup);
        JumpToMorning(world, kitchenDay + 12);
        WaitDay(world);
        Assert.True(Entry(world, hero.Id, Story("23_pots")) >= 0);
        Assert.Equal(-1, Entry(world, hero.Id, hearing));

        int refuge = world.LinksOf(pass).First(region => region != sender && world.CityAt(region) is not null
            && world.TradeWarClosureBetween(pass, region) == WartimeTradeClosure.None);
        foreach (City city in world.Cities)
        {
            SetMarketFood(world, city.Region, rice, 0);
        }
        SetMarketFood(world, refuge, rice, 30_000);

        Character resident = world.People.First(person => person.Id != hero.Id && world.MayTravel(person)
            && person.Follows < 0 && person.Spouse < 0 && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear) && world.SoulOf(person.Id) is not null);
        resident.Region = pass;
        resident.TravelTo = -1;
        var migrate = typeof(CampaignWorld).GetMethod("MarketMigrationDaily", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var evaluate = typeof(CampaignWorld).GetMethod("SagaDaily", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        migrate.Invoke(world, null);
        Assert.Equal(refuge, resident.TravelTo);
        resident.ArriveTick = world.Tick;
        world.Advance(Array.Empty<SimCommand>());
        Assert.Equal(refuge, resident.Region);
        evaluate.Invoke(world, null);
        Assert.Equal(-1, Entry(world, hero.Id, hearing));

        SetMarketFood(world, pass, rice, 30_000);
        migrate.Invoke(world, null);
        Assert.Equal(pass, resident.TravelTo);
        evaluate.Invoke(world, null);
        Assert.Equal(-1, Entry(world, hero.Id, hearing));
        resident.ArriveTick = world.Tick;
        world.Advance(Array.Empty<SimCommand>());
        Assert.Contains(world.SoulOf(resident.Id)!.Memories, memory => memory.Kind == MemoryKind.ReturnedAfterMarketRecovery && memory.Region == pass);
        evaluate.Invoke(world, null);

        int question = Entry(world, hero.Id, hearing);
        Assert.True(question >= 0);
        Assert.Equal(resident.Id, world.SagaLog[question].Subject);
        Assert.Equal(court, world.SagaLog[question].Court);
        world = Reload(world, setup);
        SagaEntry entry = world.SagaLog[question];
        Assert.Equal(resident.Id, entry.Subject);

        var choices = world.SagaBeats[entry.Beat].Options;
        world.Factions[court].Silver = 64;
        Assert.Equal("silver", world.SagaChoiceObstacle(entry, choices[0]));
        world.Factions[court].Silver = 70;
        world.Regions[pass].Food = 23;
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(entry, choices[1]));
        world.Regions[pass].Food = 24;
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = option } });
        Assert.Equal(option, world.SagaChosen(question));
        Assert.Equal(option == 0 ? 5 : 70, world.Factions[court].Silver);
        Assert.Equal(option == 1 ? 16 : 24, world.Regions[pass].Food);

        ContentId ending = Story("31_" + outcome);
        var visit = new SagaVisit(question, pass, entry.Day + 13);
        Assert.Contains(visit, world.PromisedSagaVisits(hero.Id));
        Assert.Equal(-1, Entry(world, hero.Id, ending));
        world = Reload(world, setup);
        world.CharacterById(resident.Id)!.Region = refuge;
        JumpToMorning(world, visit.EarliestDay - 1);
        evaluate.Invoke(world, null);
        Assert.Equal(-1, Entry(world, hero.Id, ending));
        JumpToMorning(world, visit.EarliestDay);
        WaitDay(world);

        int accounting = Entry(world, hero.Id, ending);
        Assert.True(accounting >= 0);
        Assert.Equal(resident.Id, world.SagaLog[accounting].Subject);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(hero.Id));
        CampaignWorld restored = Reload(world, setup);
        SagaEntry restoredAccount = restored.SagaLog[accounting];
        Assert.Equal(resident.Id, restoredAccount.Subject);
        Assert.NotNull(restored.SagaBeats[restoredAccount.Beat].SubjectGreeting);
        AgeRecord age = WorldLegacy.Record(restored, "homecoming", "core:scenario/border_war", hero.Id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(ending, Assert.Single(age.Decisions, decision => decision.Beat == hearing).EchoBeat);
        CheckRestorationHousingTerms(restored, setup, hero.Id, option);
    }

    private static void CheckRestorationHousingTerms(CampaignWorld world, CampaignSetup setup, int heroId, int precedent)
    {
        const System.Reflection.BindingFlags methods = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var fire = typeof(CampaignWorld).GetMethod("FireBeat", methods)!;
        var evaluate = typeof(CampaignWorld).GetMethod("SagaDaily", methods)!;
        var hearing = Story("34_work_register");
        var design = ContentId.Parse("core:saga/zz_two_bells_04_restoration");
        int seat = Region(world, "taegyeong");
        int sponsor = world.Regions[seat].Owner;
        int player = CampaignWorld.HeroPlayerId(heroId);
        Character hero = world.CharacterById(heroId)!;
        hero.Region = seat;
        hero.TravelTo = -1;
        fire.Invoke(world, new object[] { world.BeatIndex(design), sponsor, hero, seat });
        int designEntry = Entry(world, heroId, design);
        Choose(world, designEntry, 0);
        Assert.Equal(0, world.SagaChosen(designEntry));
        evaluate.Invoke(world, null);
        Assert.Equal(-1, Entry(world, heroId, hearing));

        BuildingDef project = world.BuildingList.First(building => building.Wonder && building.Culture == world.Factions[sponsor].Culture);
        int building = Enumerable.Range(0, world.BuildingList.Count).Single(index => world.BuildingList[index].Id == project.Id);
        int doctrine = world.DoctrineIndexOf(project.Doctrine!.Value);
        world.RealmOfFaction(sponsor).Known[doctrine] = true;
        world.RealmOfFaction(sponsor).Doctrines.Add(doctrine);
        world.RealmOf(seat).Buildings.Clear();
        world.RealmOf(seat).Development = 10;
        world.Factions[sponsor].Silver = 5_000;
        Assert.Equal(BuildCheck.Ok, world.CanBuild(sponsor, seat, building));
        world.Advance(new SimCommand[] { new BuildCommand { Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = seat, Building = project.Id } });
        Assert.Equal(building, world.RealmOf(seat).Project);
        evaluate.Invoke(world, null);
        int question = Entry(world, heroId, hearing);
        Assert.True(question >= 0);
        world = Reload(world, setup);
        SagaEntry entry = world.SagaLog[question];
        var options = world.SagaBeats[entry.Beat].Options;
        Assert.Equal(sponsor, entry.Court);
        Assert.Equal(seat, entry.Region);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(i == precedent ? null : "evidence", world.SagaChoiceObstacle(entry, options[i]));
        }

        SagaConstructionTrial trial = Assert.IsType<SagaConstructionTrial>(options[precedent].ConstructionTrial);
        int days = world.RealmOf(seat).ProjectDays;
        int silver = world.Factions[sponsor].Silver;
        world.Factions[sponsor].Silver = trial.Cost - 1;
        Choose(world, question, precedent);
        Assert.Equal(-1, world.SagaChosen(question));
        Assert.Equal(days, world.RealmOf(seat).ProjectDays);
        world.Factions[sponsor].Silver = silver;

        CampaignWorld filed = Reload(world, setup);
        Choose(filed, question, 3);
        Assert.Equal(days, filed.RealmOf(seat).ProjectDays);
        Assert.Equal(silver, filed.Factions[sponsor].Silver);
        Witness(filed, "35_claims");

        Choose(world, question, precedent);
        Assert.Equal(days + trial.Days, world.RealmOf(seat).ProjectDays);
        Assert.Equal(silver - trial.Cost, world.Factions[sponsor].Silver);
        Witness(Reload(world, setup), new[] { "35_assessment", "35_hearth", "35_rent" }[precedent]);

        void Choose(CampaignWorld current, int scene, int option) =>
            current.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = current.Tick, PlayerId = player, Sequence = 0, Entry = scene, Option = option } });

        void Witness(CampaignWorld current, string suffix)
        {
            ContentId outcome = Story(suffix);
            var visit = new SagaVisit(question, seat, entry.Day + 16);
            Assert.Contains(visit, current.PromisedSagaVisits(heroId));
            JumpToMorning(current, visit.EarliestDay - 1);
            evaluate.Invoke(current, null);
            Assert.Equal(-1, Entry(current, heroId, outcome));
            JumpToMorning(current, visit.EarliestDay);
            evaluate.Invoke(current, null);
            Assert.True(Entry(current, heroId, outcome) >= 0);
            Assert.DoesNotContain(visit, current.PromisedSagaVisits(heroId));
            AgeRecord annals = WorldLegacy.Record(current, "works-housing", "core:scenario/border_war", heroId,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(outcome, Assert.Single(annals.Decisions, item => item.Beat == hearing).EchoBeat);
            if (suffix != "35_claims" || precedent == 0)
            {
                CheckInheritedHousingRegister(setup, annals, suffix);
            }
        }
    }

    private static void CheckInheritedHousingRegister(CampaignSetup setup, AgeRecord preceding, string inherited)
    {
        var archived = new WorldLegacy();
        archived.Add(preceding);
        WorldLegacy history = WorldLegacy.FromBytes(archived.ToBytes());
        CampaignSetup successor = setup.WithLegacy(history);
        CampaignWorld world = CampaignWorld.Create(successor);
        int archive = world.RegionIndexOf(Archive);
        int riverside = Region(world, "baramjae");
        Character hero = Claim(world, archive);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        ContentId hearing = Story("41_where_they_sleep");
        string[] readings = ["assessment", "hearth", "rent", "claims"];
        Assert.All(readings, outcome => Assert.Equal(-1, Entry(world, hero.Id, Story("40_register_" + outcome))));
        var stone = Assert.Single(world.AgeSites, candidate =>
            candidate.Kind == AgeSiteKind.Inscription && world.Sites[candidate.Site].Region == archive);
        world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Site = stone.Site, Press = true } });
        WaitDay(world);
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(hero.Id)!.Sites[stone.Site]);
        Assert.Equal(inherited, "35_" + Assert.Single(readings, outcome => Entry(world, hero.Id, Story("40_register_" + outcome)) >= 0));

        world = Reload(world, successor);
        RideTo(world, world.CharacterById(hero.Id)!, riverside);
        var evaluate = typeof(CampaignWorld).GetMethod("SagaDaily", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        int winter = Enumerable.Range(world.Day, world.DaysPerYear + 1)
            .First(day => world.SeasonOf(day) is { Season.Id: "winter", Day: 0 });
        JumpToMorning(world, winter);
        evaluate.Invoke(world, null);
        Assert.Equal(-1, Entry(world, hero.Id, hearing));
        int spring = Enumerable.Range(winter + 1, world.DaysPerYear)
            .First(day => world.SeasonOf(day) is { Season.Id: "spring", Day: 0 });
        JumpToMorning(world, spring);
        evaluate.Invoke(world, null);
        int question = Entry(world, hero.Id, hearing);
        Assert.True(question >= 0);
        world = Reload(world, successor);

        int option = inherited == "35_assessment" ? 0 : inherited == "35_hearth" ? 1 : 2;
        SagaEntry entry = world.SagaLog[question];
        var options = world.SagaBeats[entry.Beat].Options;
        world.Factions[entry.Court].Silver = 51;
        Assert.Equal("silver", world.SagaChoiceObstacle(entry, options[0]));
        world.Regions[riverside].Food = 33;
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(entry, options[1]));
        world.Factions[entry.Court].Silver = 62;
        world.Regions[riverside].Food = 34;
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = option } });
        Assert.Equal(option, world.SagaChosen(question));
        Assert.Equal(option == 0 ? 10 : 62, world.Factions[entry.Court].Silver);
        Assert.Equal(option == 1 ? 24 : 34, world.Regions[riverside].Food);

        ContentId ending = Story(new[] { "42_room", "42_meal", "42_witness" }[option]);
        var visit = new SagaVisit(question, riverside, entry.Day + 12);
        Assert.Contains(visit, world.PromisedSagaVisits(hero.Id));
        JumpToMorning(world, visit.EarliestDay);
        evaluate.Invoke(world, null);
        Assert.True(Entry(world, hero.Id, ending) >= 0);

        AgeRecord record = WorldLegacy.Record(world, "river-lodging", "core:scenario/border_war", hero.Id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(ending, Assert.Single(record.Decisions, decision => decision.Beat == hearing).EchoBeat);
        history.Add(record);
        WorldLegacy continued = WorldLegacy.FromBytes(history.ToBytes());
        CampaignWorld later = CampaignWorld.Create(setup.WithLegacy(continued));
        Assert.Equal(option == 0, later.AgeSites.Any(site => site.Kind == AgeSiteKind.Memorial && site.Outcome == ending
            && later.Sites[site.Site].Region == riverside));
    }

    private static (CampaignSetup Setup, CampaignWorld World, Character Hero, int Question, int Pass, int Supply) WartimeKitchen()
    {
        AgeDecision hosting = Decision("harvest_11_detour", 0, "12_packed") with
        {
            Region = ContentId.Parse("core:region/baeksugwan"),
        };
        CampaignSetup setup = Setup().WithLegacy(new WorldLegacy(new[] { PriorAge(1, hosting) }));
        CampaignWorld world = CampaignWorld.Create(setup);
        int pass = Region(world, "baeksugwan");
        int supply = Region(world, "dolgol");
        var hero = Claim(world, pass);
        int heroId = hero.Id;
        int player = CampaignWorld.HeroPlayerId(heroId);
        int rice = world.CommodityIndexOf(ContentId.Parse("core:commodity/rice"));
        int owner = world.Regions[pass].Owner;
        int other = world.Regions[supply].Owner;
        ContentId hearing = Story("21_wartime");

        world.SetStance(owner, other, Stance.War);
        SetMarketFood(world, pass, rice, 0);
        world.Regions[pass].Food = 20;
        WaitDay(world);
        Assert.Equal(-1, Entry(world, heroId, hearing));
        world.SetStance(owner, other, Stance.Peace);
        var marker = Assert.Single(world.AgeSites, item => item.Kind == AgeSiteKind.Inscription && world.Sites[item.Site].Region == pass);
        world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Site = marker.Site, Press = true } });
        WaitDay(world);
        Assert.True(Entry(world, heroId, Story("20_kitchen")) >= 0);
        Assert.Equal(-1, Entry(world, heroId, hearing));

        world.SetStance(owner, other, Stance.War);
        SetMarketFood(world, pass, rice, 1_000_000);
        foreach (int food in Enumerable.Range(0, world.CommodityList.Count)
            .Where(index => world.CommodityList[index].Kind is CommodityKind.Food or CommodityKind.Staple))
        {
            world.CityAt(pass)!.Stock[food] = 1_000_000;
        }
        world.Regions[pass].Food = 20;
        Assert.False(world.MarketFoodAt(pass).InCrisis);
        // Exercise the scene's check before another market day changes the controlled stock.
        var evaluate = typeof(CampaignWorld).GetMethod("SagaDaily", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        evaluate.Invoke(world, null);
        Assert.Equal(-1, Entry(world, heroId, hearing));

        SetMarketFood(world, pass, rice, 0);
        world.Regions[pass].Food = 100;
        Assert.True(world.MarketFoodAt(pass).InCrisis);
        evaluate.Invoke(world, null);
        Assert.Equal(-1, Entry(world, heroId, hearing));
        SetMarketFood(world, pass, rice, 0);
        world.Regions[pass].Food = 20;
        WaitDay(world);
        int question = Entry(world, heroId, hearing);
        Assert.True(question >= 0);
        Assert.Equal(owner, world.SagaLog[question].Court);
        return (setup, world, hero, question, pass, supply);
    }

    private static void SetMarketFood(CampaignWorld world, int region, int rice, long stock)
    {
        City city = world.CityAt(region)!;
        city.Peril = 0;
        Array.Clear(city.Stock);
        Array.Clear(city.Desired);
        city.Stock[rice] = stock;
        city.Desired[rice] = 10_000;
    }

    private static void LandWagon(CampaignWorld world, int wagon)
    {
        world.PasserById(wagon)!.Arrive = world.Tick;
        typeof(CampaignWorld).GetMethod("ArrivePassers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(world, null);
    }

    private static ContentId? WartimeEcho(CampaignWorld world, int hero)
    {
        AgeRecord age = WorldLegacy.Record(world, "wartime-kitchen", "core:scenario/border_war", hero,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        return Assert.Single(age.Decisions, item => item.Beat == Story("21_wartime")).EchoBeat;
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
