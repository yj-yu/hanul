using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignKaramsarAshesTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<ContentDatabase> OldContent = new(() => ContentDatabase.Load(
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).StartsWith("zz_karamsar_ashes", StringComparison.Ordinal))
            .Where(CampaignStarWellWarningTests.IsBeforeLettersFile)
            .Select(CampaignStarWellWarningTests.BeforeLettersFile)));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Decision = Beat("03_well");

    [Theory]
    [InlineData(0, "seals", "beltasar", false)]
    [InlineData(1, "keeper", "safigan", false)]
    [InlineData(1, "keeper", "safigan", true)]
    [InlineData(2, "filed", "nurdos", false)]
    public void BothTestimoniesLeadToAWellDecisionAndTheWritMustActuallyArrive(int option, string route, string destination, bool missDeadline)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, Scenario, 932);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(OldContent.Value, Scenario, 932));
        int capital = Region(world, "mirzavan");
        int spring = Region(world, "nurdos");
        int seal = Region(world, "beltasar");
        int rope = Region(world, "safigan");
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        hero.Region = capital;
        hero.Silver = 300;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        RideTo(world, hero, spring);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        WaitDay(world);
        Assert.True(Entry(world, id, Beat("01_jar")) >= 0);
        RideTo(world, hero, seal);
        WaitDay(world);
        Assert.True(Entry(world, id, Beat("02_seal")) >= 0);
        RideTo(world, hero, capital);
        WaitDay(world);
        Assert.Equal(-1, Entry(world, id, Decision));
        RideTo(world, hero, rope);
        WaitDay(world);
        Assert.True(Entry(world, id, Beat("02_rope")) >= 0);
        RideTo(world, hero, capital);
        WaitDay(world);
        int entry = Entry(world, id, Decision);
        Assert.True(entry >= 0);
        int day = world.SagaLog[entry].Day;
        int sponsor = world.SagaLog[entry].Court;
        Assert.Equal(world.Regions[capital].Owner, sponsor);
        world.Factions[sponsor].Silver = 100;
        world.RealmOf(capital).Order = 50;

        Choose(world, player, entry, option);
        Assert.Equal(option, world.SagaChosen(entry));
        Assert.Equal(100 - (option == 0 ? 42 : option == 1 ? 68 : 0), world.Factions[sponsor].Silver);
        Assert.Equal(50 + (option == 0 ? 5 : option == 1 ? 9 : 0), world.RealmOf(capital).Order);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        string ending = "05_" + route;
        int to = Region(world, destination);

        if (option < 2)
        {
            WaitDay(world);
            ContentId quest = ContentId.Parse("core:quest/zz_karamsar_ashes_" + route);
            ContentId lore = ContentId.Parse("core:lore/zz_karamsar_ashes_" + route);
            Mission mission = Assert.Single(world.Missions, contract => contract.Quest == quest);
            Assert.Equal(to, mission.Region);
            Assert.Equal(id, mission.OfferedTo);
            world.Advance(new SimCommand[] { new TakeMissionCommand
            {
                Tick = world.Tick, PlayerId = player, Sequence = 0, MissionId = mission.Id, CharacterId = id
            } });
            Assert.Equal(MissionState.Taken, mission.State);
            world = Reload(world, setup);
            hero = world.CharacterById(id)!;
            mission = Assert.Single(world.Missions, contract => contract.Quest == quest);
            if (missDeadline)
            {
                int offerDay = world.SagaLog[Entry(world, id, Beat("04_" + route))].Day;
                AdvanceTo(world, mission.DueDay + 2);
                Assert.NotEqual(MissionState.Taken, mission.State);
                Assert.False(world.KnowsLore(world.LoreIndex(lore), -1, id));
                RideTo(world, hero, to);
                AdvanceTo(world, offerDay + 49);
                Assert.Equal(-1, Entry(world, id, Beat(ending)));
                ending = "05_late_" + route;
            }
            else
            {
                RideTo(world, hero, to);
                WaitDay(world);
                Assert.Equal(MissionState.Done, mission.State);
                Assert.True(world.KnowsLore(world.LoreIndex(lore), -1, id));
                Assert.Equal(-1, Entry(world, id, Beat(ending)));
                AdvanceTo(world, day + 20);
            }
        }
        else
        {
            RideTo(world, hero, to);
            AdvanceTo(world, day + 20);
        }

        int aftermath = Entry(world, id, Beat(ending));
        Assert.True(aftermath >= 0);
        Assert.Equal(to, world.SagaLog[aftermath].Region);
        AgeRecord age = WorldLegacy.Record(world, "karamsar-ashes", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Beat(ending), Assert.Single(age.Decisions, record => record.Beat == Decision).EchoBeat);

        int famineOption = option == 0 ? 3 : option == 2 ? 1 : missDeadline ? 2 : 0;
        PlayFamine(world, setup, id, famineOption);
    }

    private static void PlayFamine(CampaignWorld world, CampaignSetup setup, int heroId, int option)
    {
        Character hero = world.CharacterById(heroId)!;
        int capital = Region(world, "mirzavan");
        int well = Region(world, "beltasar");
        int spring = Region(world, "nurdos");
        ContentId decision = Beat("grain_01_famine");
        ContentId famine = ContentId.Parse("core:hardship/famine");
        Assert.Equal(-1, Entry(world, heroId, decision));
        RideTo(world, hero, capital);
        Assert.Equal(-1, Entry(world, heroId, decision));
        int hardshipDef = Enumerable.Range(0, world.HardshipList.Count).Single(index => world.HardshipList[index].Id == famine);
        world.BreakOut(capital, hardshipDef);
        Assert.True(world.SuffersHardship(capital, famine));
        WaitDay(world);
        int question = Entry(world, heroId, decision);
        Assert.True(question >= 0);
        SagaEntry entry = world.SagaLog[question];
        IReadOnlyList<SagaOption> options = world.SagaBeats[entry.Beat].Options;
        Assert.Equal(option == 3, world.SagaChoiceKnown(entry, options[3]));
        int court = world.Regions[capital].Owner;
        Assert.Equal(court, entry.Court);
        world.Regions[capital].Food = 39;
        world.Factions[court].Silver = option == 3 ? 33 : 51;
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(entry, options[0]));
        Assert.Equal("silver", world.SagaChoiceObstacle(entry, options[1]));
        Assert.Equal(option == 3 ? "silver" : "evidence", world.SagaChoiceObstacle(entry, options[3]));
        Assert.Null(world.SagaChoiceObstacle(entry, options[2]));
        int openingFood = 40;
        int openingSilver = option == 3 ? 34 : 52;
        world.Regions[capital].Food = openingFood;
        world.Factions[court].Silver = openingSilver;
        world.RealmOf(capital).Order = 50;
        Hardship before = Assert.Single(world.HardshipsIn(capital), hardship => hardship.Def == hardshipDef);
        Choose(world, CampaignWorld.HeroPlayerId(heroId), question, option);
        Assert.Equal(option, world.SagaChosen(question));
        SagaRegionalJudgment? terms = options[option].RegionalJudgment;
        Assert.Equal(openingFood - (terms?.Grain ?? 0), world.Regions[capital].Food);
        Assert.Equal(openingSilver - (terms?.Cost ?? 0), world.Factions[court].Silver);
        Assert.Equal(50 + (terms?.Order ?? 0), world.RealmOf(capital).Order);
        Hardship after = Assert.Single(world.HardshipsIn(capital), hardship => hardship.Def == hardshipDef);
        Assert.Equal(before.Until - (terms?.ReliefDays ?? 0), after.Until);
        Assert.Equal(option == 2 ? before.Relieved : court, after.Relieved);

        int destination = option == 3 ? well : capital;
        string[] outcomes = ["grain_02_seed", "grain_02_bought", "grain_02_pots", "grain_02_ladles"];
        ContentId result = Beat(outcomes[option]);
        var visit = new SagaVisit(question, destination, entry.Day + 17);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Contains(visit, world.PromisedSagaVisits(heroId));
        RideTo(world, hero, spring);
        AdvanceTo(world, visit.EarliestDay);
        Assert.Equal(-1, Entry(world, heroId, result));
        RideTo(world, hero, destination);
        WaitDay(world);
        Assert.True(Entry(world, heroId, result) >= 0);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(heroId));
        Assert.Single(outcomes, candidate => Entry(world, heroId, Beat(candidate)) >= 0);

        AgeRecord age = WorldLegacy.Record(world, "mirzavan-famine", Scenario.Value, heroId, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(result, Assert.Single(age.Decisions, item => item.Beat == decision).EchoBeat);

        PlayHarvest(world, setup, heroId, question, Entry(world, heroId, result), option);
    }

    private static void PlayHarvest(CampaignWorld world, CampaignSetup setup, int heroId, int famineEntry, int invitation, int relief)
    {
        int capital = Region(world, "mirzavan");
        int spring = Region(world, "nurdos");
        string[] claims = ["seed", "bought", "pots", "ladles"];
        ContentId hearing = Beat("grain_04_harvest");
        ContentId claim = Beat("grain_03_claim_" + claims[relief]);
        SagaVisit appointment = Assert.Single(world.PromisedSagaVisits(heroId), visit => visit.SourceEntry == invitation);
        Assert.Equal(capital, appointment.Region);
        Assert.Equal("autumn", world.SeasonOf(appointment.EarliestDay).Season?.Id);
        Assert.True(appointment.EarliestDay >= world.SagaLog[famineEntry].Day + 36);
        Assert.Equal(-1, Entry(world, heroId, hearing));

        Character hero = world.CharacterById(heroId)!;
        RideTo(world, hero, spring);
        if (relief == 3)
        {
            AdvanceTo(world, appointment.EarliestDay);
        }
        else
        {
            AdvanceToCalendarDay(world, appointment.EarliestDay);
        }
        Assert.Equal(-1, Entry(world, heroId, claim));
        if (relief == 1)
        {
            // A missed autumn hearing moves to the next harvest, including after loading the game.
            int winter = DayInSeason(world, "winter", world.Day);
            AdvanceToCalendarDay(world, winter);
            world = Reload(world, setup);
            hero = world.CharacterById(heroId)!;
            RideTo(world, hero, capital);
            WaitDay(world);
            Assert.Equal(-1, Entry(world, heroId, hearing));
            appointment = Assert.Single(world.PromisedSagaVisits(heroId), visit => visit.SourceEntry == invitation);
            Assert.Equal(DayInSeason(world, "autumn", world.Day), appointment.EarliestDay);
            Assert.Equal(-1, Entry(world, heroId, claim));
            AdvanceToCalendarDay(world, appointment.EarliestDay);
        }
        else
        {
            RideTo(world, hero, capital);
        }
        WaitDay(world);

        Assert.True(Entry(world, heroId, claim) >= 0);
        Assert.Single(claims, other => Entry(world, heroId, Beat("grain_03_claim_" + other)) >= 0);
        int question = Entry(world, heroId, hearing);
        Assert.True(question >= 0);
        SagaEntry entry = world.SagaLog[question];
        IReadOnlyList<SagaOption> options = world.SagaBeats[entry.Beat].Options;
        Assert.Equal(new[] { 0, 1, relief + 2 }, Enumerable.Range(0, options.Count)
            .Where(index => world.SagaChoiceKnown(entry, options[index])).ToArray());
        Assert.DoesNotContain(world.PromisedSagaVisits(heroId), visit => visit.SourceEntry == invitation);

        PlayHarvestAnswer(world, setup, heroId, question, relief + 2);
        if (relief == 0)
        {
            PlayHarvestAnswer(world, setup, heroId, question, 0);
            PlayHarvestAnswer(world, setup, heroId, question, 1);
        }
    }

    private static void PlayHarvestAnswer(CampaignWorld unanswered, CampaignSetup setup, int heroId, int question, int answer)
    {
        CampaignWorld world = Reload(unanswered, setup);
        Character hero = world.CharacterById(heroId)!;
        SagaEntry entry = world.SagaLog[question];
        int capital = entry.Region;
        int sponsor = entry.Court;
        SagaOption option = world.SagaBeats[entry.Beat].Options[answer];
        SagaRegionalJudgment? terms = option.RegionalJudgment;
        if (terms is { Cost: > 0 })
        {
            world.Factions[sponsor].Silver = terms.Cost - 1;
            Assert.Equal("silver", world.SagaChoiceObstacle(entry, option));
        }
        world.Factions[sponsor].Silver = 50;
        if (terms is { Grain: > 0 })
        {
            world.Regions[capital].Food = terms.Grain + terms.GrainReserve - 1;
            Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(entry, option));
        }
        world.Regions[capital].Food = 40;
        world.RealmOf(capital).Order = 50;
        Assert.Null(world.SagaChoiceObstacle(entry, option));
        Choose(world, CampaignWorld.HeroPlayerId(heroId), question, answer);
        Assert.Equal(answer, world.SagaChosen(question));
        Assert.Equal(50 - (terms?.Cost ?? 0), world.Factions[sponsor].Silver);
        Assert.Equal(40 - (terms?.Grain ?? 0), world.Regions[capital].Food);
        Assert.Equal(50 + (terms?.Order ?? 0), world.RealmOf(capital).Order);

        var winter = new SagaVisit(question, answer == 5 ? Region(world, "beltasar") : capital,
            DayInSeason(world, "winter", entry.Day + 16));
        Assert.Contains(winter, world.PromisedSagaVisits(heroId));
        int spring = Region(world, "nurdos");
        RideTo(world, hero, spring);
        if (answer == 5)
        {
            AdvanceTo(world, winter.EarliestDay);
        }
        else
        {
            AdvanceToCalendarDay(world, winter.EarliestDay);
        }
        string[] endings = ["households", "reserve", "seed", "ox", "glean", "both"];
        ContentId result = Beat("grain_05_winter_" + endings[answer]);
        Assert.Equal(-1, Entry(world, heroId, result));
        ContentId winterLetters = ContentId.Parse(WinterNoticeEvidence);
        Assert.False(world.KnowsLore(world.LoreIndex(winterLetters), -1, heroId));
        RideTo(world, hero, winter.Region);
        WaitDay(world);
        Assert.True(Entry(world, heroId, result) >= 0);
        Assert.Single(endings, candidate => Entry(world, heroId, Beat("grain_05_winter_" + candidate)) >= 0);
        CampaignWorld savedWinter = Reload(world, setup);
        Assert.False(savedWinter.KnowsLore(savedWinter.LoreIndex(winterLetters), -1, heroId));
        if (answer == 5)
        {
            TryTheSpringKitchen(Reload(savedWinter, setup), setup, heroId);
            TakeTheWitnessedWinterToTheArchive(savedWinter, heroId, winterLetters);
        }
        Assert.DoesNotContain(world.PromisedSagaVisits(heroId), visit => visit.SourceEntry == question);
        AgeRecord age = WorldLegacy.Record(world, "mirzavan-harvest", Scenario.Value, heroId, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(result, Assert.Single(age.Decisions, item => item.Beat == Beat("grain_04_harvest")).EchoBeat);
    }

    private static void TryTheSpringKitchen(CampaignWorld world, CampaignSetup setup, int heroId)
    {
        ContentId question = Beat("grain_06_spring_kitchen");
        int beltasar = Region(world, "beltasar");
        int nurdos = Region(world, "nurdos");

        Assert.Equal(-1, Entry(world, heroId, question));
        Assert.Null(world.RoadMealAt(beltasar));
        int winter = Entry(world, heroId, Beat("grain_05_winter_both"));
        var spring = new SagaVisit(winter, beltasar, DayInSeason(world, "spring", world.Day));
        Assert.Contains(spring, world.PromisedSagaVisits(heroId));
        RideTo(world, world.CharacterById(heroId)!, nurdos);
        AdvanceToCalendarDay(world, spring.EarliestDay);
        Assert.Equal(-1, Entry(world, heroId, question));
        RideTo(world, world.CharacterById(heroId)!, beltasar);
        WaitDay(world);
        int choice = Entry(world, heroId, question);
        Assert.True(choice >= 0);
        Assert.DoesNotContain(spring, world.PromisedSagaVisits(heroId));
        SagaEntry offered = world.SagaLog[choice];
        int player = CampaignWorld.HeroPlayerId(heroId);

        string[] endings = ["homes", "small_shelf", "open_shelf"];
        for (int option = 0; option < endings.Length; option++)
        {
            CampaignWorld branch = Reload(world, setup);
            Character hero = branch.CharacterById(heroId)!;
            var options = branch.SagaBeats[offered.Beat].Options;
            branch.Factions[offered.Court].Silver = 14;
            Assert.Null(branch.SagaChoiceObstacle(offered, options[0]));
            Assert.Equal("silver", branch.SagaChoiceObstacle(offered, options[1]));
            branch.Factions[offered.Court].Silver = 29;
            Assert.Null(branch.SagaChoiceObstacle(offered, options[1]));
            Assert.Equal("silver", branch.SagaChoiceObstacle(offered, options[2]));
            branch.Factions[offered.Court].Silver = 50;
            Choose(branch, player, choice, option);
            Assert.Equal(option, branch.SagaChosen(choice));
            Assert.Equal(50 - option * 15, branch.Factions[offered.Court].Silver);

            var appointment = new SagaVisit(choice, beltasar, offered.Day + 12);
            RideTo(branch, hero, nurdos);
            AdvanceToCalendarDay(branch, appointment.EarliestDay);
            Assert.Contains(appointment, branch.PromisedSagaVisits(heroId));
            Assert.Null(branch.RoadMealAt(beltasar));

            RideTo(branch, hero, beltasar);
            WaitDay(branch);
            ContentId outcome = Beat("grain_07_" + endings[option]);
            Assert.True(Entry(branch, heroId, outcome) >= 0);
            Assert.Single(endings, suffix => Entry(branch, heroId, Beat("grain_07_" + suffix)) >= 0);
            Assert.DoesNotContain(appointment, branch.PromisedSagaVisits(heroId));

            branch = Reload(branch, setup);
            hero = branch.CharacterById(heroId)!;
            AgeRecord age = WorldLegacy.Record(branch, "beltasar-kitchen", Scenario.Value, heroId,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(outcome, Assert.Single(age.Decisions, item => item.Beat == question).EchoBeat);
            var legacy = new WorldLegacy(new[] { age });
            CampaignWorld successor = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes())));
            Assert.Null(branch.AgeRoadMealAt(beltasar));
            if (option == 0)
            {
                Assert.Null(branch.RoadMealAt(beltasar));
                Assert.Null(successor.RoadMealAt(beltasar));
                continue;
            }

            SagaRoadMeal meal = Assert.IsType<SagaRoadMeal>(branch.RoadMealAt(beltasar));
            Assert.Equal(meal, successor.RoadMealAt(beltasar));
            Assert.Null(branch.RoadMealAt(nurdos));
            Assert.Equal(option == 1 ? 26 : 38, meal.Reserve);
            Assert.Equal(option == 1, meal.OnlyWithoutSilver);
            branch.Advance(new SimCommand[] { new ClaimHeroCommand
            {
                Tick = branch.Tick, PlayerId = player, Sequence = 0, CharacterId = heroId, Needs = true
            } });
            DailyRecord daily = Assert.IsType<DailyRecord>(branch.DailyOf(heroId));
            daily.Rations = 0;
            branch.Regions[beltasar].Food = meal.Reserve + meal.Grain;
            hero.Silver = CampaignWorld.MealPrice;
            Assert.Equal(option == 2 ? 1 : 0, Assert.IsType<RoadDepartureQuote>(branch.QuoteRoadDeparture(hero, nurdos)).GivenRations);
            hero.Silver = 0;
            branch.Regions[beltasar].Food--;
            Assert.Equal(0, Assert.IsType<RoadDepartureQuote>(branch.QuoteRoadDeparture(hero, nurdos)).GivenRations);
            branch.Regions[beltasar].Food++;
            daily.Rations = 1;
            Assert.Equal(0, Assert.IsType<RoadDepartureQuote>(branch.QuoteRoadDeparture(hero, nurdos)).GivenRations);
            daily.Rations = 0;
            RoadDepartureQuote quote = Assert.IsType<RoadDepartureQuote>(branch.QuoteRoadDeparture(hero, nurdos));
            Assert.Equal(1, quote.GivenRations);
            Assert.Equal(meal.Place, quote.GivenRationSource);

            branch.ClearEvents();
            branch.Advance(new SimCommand[] { new TravelCommand
            {
                Tick = branch.Tick, PlayerId = player, Sequence = 1, Region = nurdos
            } });
            CampaignEvent evt = Assert.Single(branch.Events, item => item.Kind == CampaignEventKind.RoadMealGiven);
            Assert.Equal(heroId, evt.CharacterA);
            Assert.Equal(meal.Place, evt.RoadMealSource);
            Assert.Equal(1, daily.Rations);
            Assert.Equal(meal.Reserve, branch.Regions[beltasar].Food);
        }
    }

    private static void TakeTheWitnessedWinterToTheArchive(CampaignWorld world, int heroId, ContentId witness)
    {
        ContentId funeral = ContentId.Parse("core:saga/zz_two_bells_01_funeral");
        ContentId hearing = ContentId.Parse(WinterNoticeHearing);
        Character hero = world.CharacterById(heroId)!;
        int archive = Region(world, "taegyeong");
        int pass = Region(world, "baramjae");

        // Place this full-campaign traveler near the funeral. Their witnessed winter came from the normal journey.
        hero.Region = pass;
        WaitDay(world);
        int funeralEntry = Entry(world, heroId, funeral);
        Assert.True(funeralEntry >= 0);
        if (world.SagaChosen(funeralEntry) < 0)
        {
            Choose(world, CampaignWorld.HeroPlayerId(heroId), funeralEntry, 1);
        }
        Assert.Equal(-1, Entry(world, heroId, hearing));
        Assert.False(world.KnowsLore(world.LoreIndex(witness), -1, heroId));
        RideTo(world, hero, archive);
        WaitDay(world);
        Assert.True(Entry(world, heroId, hearing) >= 0);
        Assert.True(world.KnowsLore(world.LoreIndex(witness), -1, heroId));
    }

    // Advance through the real day transition without simulating every unrelated day on calendar-only branches.
    private static void AdvanceToCalendarDay(CampaignWorld world, int day)
    {
        if (world.Day < day)
        {
            typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, day * CampaignWorld.TicksPerDay - 1);
            AdvanceTo(world, day);
        }
    }

    private static int DayInSeason(CampaignWorld world, string season, int fromDay)
        => Enumerable.Range(fromDay, world.DaysPerYear).First(day => world.SeasonOf(day).Season?.Id == season);

    internal const string WinterNoticeEvidence = "core:lore/zz_two_bells_harvest_letters";
    internal const string WinterNoticeHearing = "core:saga/zz_two_bells_03_harvest_notice";

    internal static bool IsBeforeHarvestTermsFile(string path)
        => Path.GetFileName(path) != "zz_two_bells_03_harvest_notice.json" && IsBeforeHarvestTermsOutcome(path);

    internal static bool IsBeforeHarvestTermsOutcome(string path)
    {
        string name = Path.GetFileName(path);
        return !name.StartsWith("zz_two_bells_harvest_0", StringComparison.Ordinal)
            && !name.StartsWith("zz_two_bells_harvest_1", StringComparison.Ordinal)
            && !name.StartsWith("zz_two_bells_harvest_2", StringComparison.Ordinal)
            && !name.StartsWith("zz_two_bells_harvest_3", StringComparison.Ordinal)
            && !name.StartsWith("zz_two_bells_harvest_4", StringComparison.Ordinal);
    }

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_karamsar_ashes_" + suffix);
    private static int Region(CampaignWorld world, string suffix) => world.RegionIndexOf(ContentId.Parse("core:region/" + suffix));
    private static int Entry(CampaignWorld world, int hero, ContentId beat)
        => Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(
            i => world.SagaLog[i].Hero == hero && world.SagaLog[i].Beat == world.BeatIndex(beat), -1);
    private static void Choose(CampaignWorld world, int player, int entry, int option)
        => world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = option } });
    private static void WaitDay(CampaignWorld world) => AdvanceTo(world, world.Day + 1);

    private static void AdvanceTo(CampaignWorld world, int day)
    {
        while (world.Day < day)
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
