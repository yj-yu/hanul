using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed partial class CampaignTwoBellsTests
{
    [Theory]
    [InlineData(711, 0, 0)]
    [InlineData(713, 0, 1)]
    [InlineData(1794, 1, 0)]
    [InlineData(1795, 1, 1)]
    public void EitherLetterMemorialCanLeadToAWorkingAndInheritedFerryKitchen(int seed, int inheritedAnswer, int kitchenAnswer)
    {
        CampaignSetup setup = Setup((ulong)seed);
        (CampaignWorld earlier, Character earlierHero) = Start(setup);
        const string family = "inherited_families_";
        string source = family + "04_reply";
        string legacyEnding = family + (inheritedAnswer == 0 ? "05_ferry_reply" : "05_rope_reply");
        SagaBeatDef oldChoice = earlier.SagaBeats.Single(beat => beat.Id == Id("saga", source));
        SagaBeatDef oldEnding = earlier.SagaBeats.Single(beat => beat.Id == Id("saga", legacyEnding));
        var ferryId = ContentId.Parse("core:region/baeksugwan");
        var homeId = ContentId.Parse("core:region/baramjae");
        ContentId memorialRegion = inheritedAnswer == 0 ? ferryId : homeId;
        var speakers = new PlainLegacyNames(Content.Value);
        AgeRecord memory = WorldLegacy.Record(earlier, "ferry-letters", CampaignSetup.BorderWarScenario.Value,
            earlierHero.Id, AgeEnding.LaidDown, speakers) with
        {
            Decisions = [new AgeDecision(oldChoice.Id, ferryId, oldChoice.Names,
                oldChoice.Options[inheritedAnswer].Names, oldEnding.AnnalsEcho!.Text, oldEnding.Id)],
        };
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(new WorldLegacy([memory]).ToBytes()));
        (CampaignWorld world, Character hero) = Start(inherited, needs: true);
        int id = hero.Id;
        int memorialTown = world.RegionIndexOf(memorialRegion);
        int ferry = world.RegionIndexOf(ferryId);
        string remembered = family + (inheritedAnswer == 0 ? "06_read_token" : "06_read_slip");
        string otherMemory = family + (inheritedAnswer == 0 ? "06_read_slip" : "06_read_token");
        const string question = family + "07_rice_accounts";
        if (hero.Region != memorialTown)
            RideTo(world, hero, memorialTown);
        Assert.Equal(-1, Entry(world, remembered, hero));
        Assert.Equal(-1, Entry(world, question, hero));
        AgeSite memorial = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Memorial && site.Outcome == oldEnding.Id);
        ReadMemorial(world, hero, memorial.Site);
        AdvanceUntil(world, () => Entry(world, remembered, hero) >= 0, world.Day + 4);
        Assert.Equal(-1, Entry(world, otherMemory, hero));
        if (hero.Region != ferry)
            RideTo(world, hero, ferry);
        AdvanceUntil(world, () => Entry(world, question, hero) >= 0, world.Day + 4);
        int hearing = Entry(world, question, hero);
        SagaEntry invitation = world.SagaLog[hearing];
        Assert.Equal(ferry, invitation.Region);
        Assert.Equal(world.Regions[ferry].Owner, invitation.Court);
        Assert.Null(world.RoadMealAt(ferry));
        world.Factions[invitation.Court].Silver = 23;
        Assert.Equal("silver", world.SagaChoiceObstacle(invitation, world.SagaBeats[invitation.Beat].Options[0]));
        Assert.Null(world.SagaChoiceObstacle(invitation, world.SagaBeats[invitation.Beat].Options[1]));
        world.Factions[invitation.Court].Silver = 24;
        Answer(world, hero, hearing, kitchenAnswer);
        Assert.Equal(kitchenAnswer == 0 ? 0 : 24, world.Factions[invitation.Court].Silver);
        int day = invitation.Day + (kitchenAnswer == 0 ? 5 : 10);
        Assert.Contains(new SagaVisit(hearing, ferry, day), world.PromisedSagaVisits(id));

        world = Reload(world, inherited);
        hero = world.CharacterById(id)!;
        AdvanceUntil(world, () => world.Day >= day - 1, day);
        Assert.Null(world.RoadMealAt(ferry));
        string ending = family + (kitchenAnswer == 0 ? "08_market_pot" : "08_small_pot");
        string otherEnding = family + (kitchenAnswer == 0 ? "08_small_pot" : "08_market_pot");
        AdvanceUntil(world, () => Entry(world, ending, hero) >= 0, day + 4);
        Assert.Equal(-1, Entry(world, otherEnding, hero));
        Assert.DoesNotContain(new SagaVisit(hearing, ferry, day), world.PromisedSagaVisits(id));

        SagaRoadMeal meal = Assert.IsType<SagaRoadMeal>(world.RoadMealAt(ferry));
        Assert.Equal(kitchenAnswer == 1, meal.OnlyWithoutSilver);
        Assert.Equal(kitchenAnswer == 0 ? (4, 34) : (2, 30), (meal.Grain, meal.Reserve));
        AgeRecord record = WorldLegacy.Record(world, "ferry-grain", CampaignSetup.BorderWarScenario.Value, id, AgeEnding.LaidDown, speakers);
        Assert.Contains(record.Decisions, item => item.Beat == Id("saga", question) && item.EchoBeat == Id("saga", ending));
        CampaignSetup next = setup.WithLegacy(WorldLegacy.FromBytes(new WorldLegacy([memory, record]).ToBytes()));
        Assert.Equal(meal, CampaignWorld.Create(next).AgeRoadMealAt(ferry));

        world = Reload(world, inherited);
        hero = world.CharacterById(id)!;
        Assert.Equal(meal, world.RoadMealAt(ferry));
        CheckFerryKitchenShortage(Reload(world, inherited), inherited, id, ferry, meal, kitchenAnswer, inheritedAnswer, invitation.Day, speakers);

        WaitForWake(world, hero);
        DailyRecord daily = Assert.IsType<DailyRecord>(world.DailyOf(id));
        daily.Rations = 0;
        hero.Silver = 20;
        int destination = world.LinksOf(ferry).First(candidate => !world.IsSea(candidate) && world.QuoteRoadDeparture(hero, candidate).HasValue);
        world.Regions[ferry].Food = meal.Reserve + meal.Grain;
        Assert.Equal(kitchenAnswer == 0 ? 1 : 0, world.QuoteRoadDeparture(hero, destination)!.Value.GivenRations);
        hero.Silver = 0;
        world.Regions[ferry].Food--;
        Assert.Equal(0, world.QuoteRoadDeparture(hero, destination)!.Value.GivenRations);
        world.Regions[ferry].Food++;
        Assert.Equal(1, world.QuoteRoadDeparture(hero, destination)!.Value.GivenRations);
        world.ClearEvents();
        world.Advance([new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 1, Region = destination }]);
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.RoadMealGiven && item.RoadMealSource == meal.Place);
        Assert.Equal(meal.Reserve, world.Regions[ferry].Food);
        Assert.Equal(1, daily.Rations);
    }

    private static void CheckFerryKitchenShortage(CampaignWorld world, CampaignSetup setup, int id, int ferry,
        SagaRoadMeal meal, int kitchenAnswer, int answer, int openingDay, PlainLegacyNames speakers)
    {
        const string question = "inherited_families_09_empty_pot";
        string outcome = answer == 0 ? "inherited_families_10_shared_bowls" : "inherited_families_10_bakers_mark";
        string other = answer == 0 ? "inherited_families_10_bakers_mark" : "inherited_families_10_shared_bowls";
        Character hero = world.CharacterById(id)!;
        Assert.True(world.FoodCap(ferry) >= meal.Reserve + meal.Grain);
        world.Regions[ferry].Food = world.FoodCap(ferry);
        int stockedDay = Math.Max(openingDay + 11, world.Day + 1);
        AdvanceUntil(world, () => world.Day >= stockedDay, stockedDay + 1);
        Assert.Equal(-1, Entry(world, question, hero));

        int deadline = world.Day + 3;
        while (Entry(world, question, hero) < 0 && world.Day < deadline)
        {
            world.Regions[ferry].Food = 0;
            world.Advance([]);
        }

        int hearing = Entry(world, question, hero);
        Assert.True(hearing >= 0, "The kitchen the hero opened ran out of usable grain.");
        SagaEntry entry = world.SagaLog[hearing];
        Assert.Equal(ferry, entry.Region);
        Assert.Contains(kitchenAnswer == 0 ? "큰 솥" : "주머니가 빈", world.SagaNarration(hearing).Ko);

        DailyRecord pack = Assert.IsType<DailyRecord>(world.DailyOf(id));
        pack.Rations = 1;
        Assert.Equal("packedRations", world.SagaChoiceObstacle(entry, world.SagaBeats[entry.Beat].Options[0]));
        Assert.Null(world.SagaChoiceObstacle(entry, world.SagaBeats[entry.Beat].Options[1]));
        pack.Rations = 3;
        Answer(world, hero, hearing, answer);
        Assert.Equal(answer == 0 ? 1 : 3, pack.Rations);

        int returnDay = entry.Day + (answer == 0 ? 2 : 5);
        Assert.Contains(new SagaVisit(hearing, ferry, returnDay), world.PromisedSagaVisits(id));
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Equal(answer, world.SagaChosen(hearing));
        AdvanceUntil(world, () => world.Day >= returnDay - 1, returnDay);
        Assert.Equal(-1, Entry(world, outcome, hero));
        AdvanceUntil(world, () => Entry(world, outcome, hero) >= 0, returnDay + 4);
        Assert.Equal(-1, Entry(world, other, hero));
        Assert.Equal(meal, world.RoadMealAt(ferry));

        AgeRecord record = WorldLegacy.Record(world, "cold-ferry-kitchen", CampaignSetup.BorderWarScenario.Value, id,
            AgeEnding.LaidDown, speakers);
        Assert.Contains(record.Decisions, item => item.Beat == Id("saga", question) && item.EchoBeat == Id("saga", outcome));
        CampaignSetup next = setup.WithLegacy(WorldLegacy.FromBytes(new WorldLegacy([record]).ToBytes()));
        Assert.Contains(CampaignWorld.Create(next).AgeSites, site => site.Kind == AgeSiteKind.Memorial
            && site.Outcome == Id("saga", outcome));
    }


    [Theory]
    [InlineData(0, 0, 0, "public", "signed", 10, 12, 0, 0)]
    [InlineData(0, 1, 1, "public", "margin", -6, 10, 0, 1)]
    [InlineData(1, 1, 0, "sealed", "key", 12, 14, 1, 0)]
    [InlineData(1, 0, 1, "sealed", "seal", -4, 12, 1, 1)]
    [InlineData(0, 0, 0, "public", "signed", 10, 12, 1, 1)]
    [InlineData(0, 1, 1, "public", "margin", -6, 10, 1, 0)]
    [InlineData(1, 1, 0, "sealed", "key", 12, 14, 0, 1)]
    [InlineData(1, 0, 1, "sealed", "seal", -4, 12, 0, 0)]
    public void TheSameWitnessRemembersTheFuneralAndTheNextAgeCanReadTheirAccount(
        int funeralAnswer, int design, int reply, string funeralPath, string ending, int relation, int fee,
        int inheritedAnswer, int ferryAnswer)
    {
        CampaignSetup border = Setup(711);
        var setup = new CampaignSetup(border.Content, border.Seed, border.Factions, [], border.Regions,
            calendar: border.Calendar)
        {
            Wars = "none",
            Victory = border.Victory with { WonderDays = 6, ConquestPercent = 100, Prosperity = 10000 },
        };
        (CampaignWorld world, Character hero) = Start(setup);
        int id = hero.Id;
        int town = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int capital = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int player = CampaignWorld.HeroPlayerId(id);
        AdvanceUntil(world, () => Entry(world, "01_funeral", hero) >= 0, 7);
        Answer(world, hero, Entry(world, "01_funeral", hero), funeralAnswer);
        string contract = funeralAnswer == 0 ? "public_roll" : "sealed_roll";
        AdvanceUntil(world, () => world.Missions.Any(m => m.Quest == Id("quest", contract)), 28);
        Mission courier = Assert.Single(world.Missions, m => m.Quest == Id("quest", contract));
        world.Advance([new TakeMissionCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, MissionId = courier.Id, CharacterId = id,
        }]);
        Assert.Equal(MissionState.Taken, courier.State);
        RideTo(world, hero, courier.Region);
        AdvanceUntil(world, () => courier.State == MissionState.Done, world.Day + 2);
        RideTo(world, hero, capital);
        AdvanceUntil(world, () => Entry(world, "04_restoration", hero) >= 0, 60);
        int hearing = Entry(world, "04_restoration", hero);
        int sponsor = world.SagaLog[hearing].Court;
        Answer(world, hero, hearing, design);

        int seat = world.CapitalOf(sponsor);
        int building = Enumerable.Range(0, world.BuildingList.Count).First(b =>
            world.BuildingList[b].Wonder && world.BuildingList[b].Culture == world.Factions[sponsor].Culture);
        BuildingDef project = world.BuildingList[building];
        int doctrine = world.DoctrineIndexOf(project.Doctrine!.Value);
        world.RealmOfFaction(sponsor).Known[doctrine] = true;
        world.RealmOfFaction(sponsor).Doctrines.Add(doctrine);
        world.RealmOf(seat).Buildings.Clear();
        world.RealmOf(seat).Development = 10;
        world.Factions[sponsor].Silver = 5000;
        Assert.Equal(BuildCheck.Ok, world.CanBuild(sponsor, seat, building));
        world.Advance([new BuildCommand
        {
            Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = seat, Building = project.Id,
        }]);
        Assert.True(world.RealmOf(seat).ProjectDays > 0);

        string first = "witness_01_" + funeralPath;
        string other = "witness_01_" + (funeralAnswer == 0 ? "sealed" : "public");
        RideTo(world, hero, town);
        Assert.Equal(-1, Entry(world, first, hero));
        AdvanceUntil(world, () => world.RealmOf(seat).Buildings.Contains(building), world.Day + project.Days + 12);
        Assert.Equal(-1, world.Victor);
        Assert.Equal(-1, Entry(world, first, hero));
        var priorRelations = world.People.ToDictionary(person => person.Id, person => person.RelationWith(id));
        AdvanceUntil(world, () => world.Victor >= 0, world.Day + 8);
        Assert.Equal(sponsor, world.Victor);
        Assert.Equal(VictoryKind.Heavenspire, world.VictoryKind);
        AdvanceUntil(world, () => Entry(world, first, hero) >= 0, world.Day + 3);
        Assert.Equal(-1, Entry(world, other, hero));
        int meeting = Entry(world, first, hero);
        SagaEntry entry = world.SagaLog[meeting];
        Character witness = Assert.IsType<Character>(world.CharacterById(entry.Subject));
        Assert.NotEqual(id, witness.Id);
        Assert.Equal(town, world.LocationOf(witness));
        int before = witness.RelationWith(id);
        Assert.Equal(priorRelations.GetValueOrDefault(witness.Id) + (funeralAnswer == 0 ? -3 : 4), before);

        WorldLegacy atVictory = new([WorldLegacy.Record(world, "returned-witness", CampaignSetup.BorderWarScenario.Value,
            id, AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value))]);
        Assert.DoesNotContain(atVictory.Ages[0].Decisions, record => record.Beat == Id("saga", first));
        Answer(world, hero, meeting, reply);
        Assert.Equal(Math.Clamp(before + relation, -100, 100), witness.RelationWith(id));
        int witnessId = witness.Id;
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        witness = world.CharacterById(witnessId)!;
        Assert.Equal(Math.Clamp(before + relation, -100, 100), witness.RelationWith(id));

        string outcome = "witness_02_" + ending;
        int day = entry.Day + (reply == 0 ? 9 : 12);
        SagaVisit promised = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == meeting);
        Assert.Equal(day, promised.EarliestDay);
        AdvanceUntil(world, () => world.Day >= day - 1, day);
        Assert.Equal(-1, Entry(world, outcome, hero));
        if (funeralAnswer == 0 && reply == 0)
        {
            // Hold this witness away for a day so another townsfolk cannot substitute at the reunion.
            witness.Region = capital;
            AdvanceUntil(world, () => world.Day > day, day + 2);
            Assert.Equal(-1, Entry(world, outcome, hero));
            witness.Region = town;
        }
        AdvanceUntil(world, () => Entry(world, outcome, hero) >= 0, world.Day + 4);
        SagaEntry reunion = world.SagaLog[Entry(world, outcome, hero)];
        Assert.Equal(witnessId, reunion.Subject);
        CheckGreetingTones(world, setup, reunion, witness, id);

        AgeRecord finished = WorldLegacy.Record(world, "returned-witness", CampaignSetup.BorderWarScenario.Value,
            id, AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value));
        AgeDecision account = Assert.Single(finished.Decisions, record => record.Beat == Id("saga", first));
        Assert.Equal(Id("saga", outcome), account.EchoBeat);
        Assert.Equal(ContentId.Parse("core:region/baramjae"), account.Region);
        WorldLegacy legacy = WorldLegacy.FromBytes(new WorldLegacy([finished]).ToBytes());
        CampaignSetup next = setup.WithLegacy(legacy);
        (CampaignWorld successor, Character heir) = Start(next);
        int heirId = heir.Id;
        string inheritance = "witness_03_" + ending;
        AdvanceUntil(successor, () => successor.Day >= 2, 3);
        Assert.Equal(-1, Entry(successor, inheritance, heir));
        AgeSite inscription = Assert.Single(successor.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription
            && successor.Sites[mark.Site].Region == town);
        Assert.Contains(successor.InscribedDecisions(inscription), mark => mark.Decision == account);
        ReadMemorial(successor, heir, inscription.Site);
        successor = Reload(successor, next);
        heir = successor.CharacterById(heirId)!;
        AdvanceUntil(successor, () => Entry(successor, inheritance, heir) >= 0, successor.Day + 3);
        Assert.Single(new[] { "signed", "margin", "key", "seal" }, mark => Entry(successor, "witness_03_" + mark, heir) >= 0);
        int inheritedChoice = Entry(successor, inheritance, heir);
        SagaEntry inherited = successor.SagaLog[inheritedChoice];
        heir.Silver = fee - 1;
        Assert.Equal("personalSilver", successor.SagaChoiceObstacle(inherited, successor.SagaBeats[inherited.Beat].Options[0]));
        heir.Silver = fee + 5;
        Answer(successor, heir, inheritedChoice, inheritedAnswer);
        Assert.Equal(inheritedAnswer == 0 ? 5 : fee + 5, heir.Silver);
        CheckFerryAppeal(successor, next, heir, inheritedChoice, inheritedAnswer, ferryAnswer);
    }

    private static void CheckFerryAppeal(CampaignWorld world, CampaignSetup setup, Character hero, int source,
        int inheritedAnswer, int answer)
    {
        const string paid = "witness_04_paid";
        const string spoken = "witness_04_spoken";
        bool hasCopy = inheritedAnswer == 0;
        string hearing = hasCopy ? paid : spoken;
        string outcome = (hasCopy, answer) switch
        {
            (true, 0) => "witness_05_paid_copy",
            (true, _) => "witness_05_paid_reading",
            (false, 0) => "witness_05_spoken_wages",
            _ => "witness_05_spoken_sealed",
        };
        int harbour = world.RegionIndexOf(ContentId.Parse("core:region/maenaru"));
        int original = world.LocationOf(hero);
        Assert.Equal(harbour, Assert.Single(world.PromisedSagaVisits(hero.Id), visit => visit.SourceEntry == source).Region);
        Assert.Equal(-1, Entry(world, hearing, hero));

        RideTo(world, hero, harbour);
        AdvanceUntil(world, () => Entry(world, hearing, hero) >= 0, world.Day + 4);
        Assert.Equal(-1, Entry(world, hasCopy ? spoken : paid, hero));
        int meeting = Entry(world, hearing, hero);
        SagaEntry lodged = world.SagaLog[meeting];
        Character clerk = Assert.IsType<Character>(world.CharacterById(lodged.Subject));
        Assert.Equal(harbour, world.LocationOf(clerk));
        Assert.NotEqual(hero.Id, clerk.Id);
        int before = clerk.RelationWith(hero.Id);
        SagaBeatDef def = world.SagaBeats[lodged.Beat];
        Assert.True(lodged.Court >= 0);
        int personalCost = hasCopy && answer == 0 ? 8 : 0;
        int treasuryCost = !hasCopy && answer == 0 ? 24 : 0;
        if (personalCost > 0)
        {
            hero.Silver = personalCost - 1;
            Assert.Equal("personalSilver", world.SagaChoiceObstacle(lodged, def.Options[answer]));
        }

        if (treasuryCost > 0)
        {
            world.Factions[lodged.Court].Silver = treasuryCost - 1;
            Assert.Equal("silver", world.SagaChoiceObstacle(lodged, def.Options[answer]));
        }

        hero.Silver = personalCost + 20;
        world.Factions[lodged.Court].Silver = treasuryCost + 100;
        world.RealmOf(harbour).Order = 55;
        Answer(world, hero, meeting, answer);
        Assert.Equal(20, hero.Silver);
        Assert.Equal(100, world.Factions[lodged.Court].Silver);
        Assert.Equal(55 + (answer == 0 ? 3 : 0), world.RealmOf(harbour).Order);
        int change = hasCopy ? (answer == 0 ? 7 : -2) : (answer == 0 ? 9 : 4);
        Assert.Equal(Math.Clamp(before + change, -100, 100), clerk.RelationWith(hero.Id));

        int heroId = hero.Id;
        int clerkId = clerk.Id;
        int wait = hasCopy ? (answer == 0 ? 6 : 9) : (answer == 0 ? 7 : 12);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        clerk = world.CharacterById(clerkId)!;
        SagaVisit appointment = Assert.Single(world.PromisedSagaVisits(hero.Id), visit => visit.SourceEntry == meeting);
        Assert.Equal(harbour, appointment.Region);
        Assert.Equal(lodged.Day + wait, appointment.EarliestDay);
        AdvanceUntil(world, () => world.Day >= appointment.EarliestDay - 1, appointment.EarliestDay);
        Assert.Equal(-1, Entry(world, outcome, hero));

        clerk.Region = original;
        clerk.TravelTo = clerk.ArriveTick = -1;
        AdvanceUntil(world, () => world.Day > appointment.EarliestDay, appointment.EarliestDay + 2);
        Assert.Equal(-1, Entry(world, outcome, hero));
        clerk.Region = harbour;
        clerk.TravelTo = clerk.ArriveTick = -1;
        AdvanceUntil(world, () => Entry(world, outcome, hero) >= 0, world.Day + 4);
        SagaEntry returned = world.SagaLog[Entry(world, outcome, hero)];
        Assert.Equal(clerkId, returned.Subject);
        CheckGreetingTones(world, setup, returned, clerk, heroId);

        AgeRecord record = WorldLegacy.Record(world, "ferry-appeal", CampaignSetup.BorderWarScenario.Value,
            heroId, AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value));
        AgeDecision decision = Assert.Single(record.Decisions, item => item.Beat == Id("saga", hearing));
        Assert.Equal(Id("saga", outcome), decision.EchoBeat);
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(new WorldLegacy([record]).ToBytes()));
        CampaignWorld next = CampaignWorld.Create(inherited);
        AgeSite mark = Assert.Single(next.AgeSites, item => item.Kind == AgeSiteKind.Memorial && item.Outcome == decision.EchoBeat);
        Assert.Equal(harbour, next.Sites[mark.Site].Region);
        Assert.NotNull(next.MemorialOf(mark));
    }

    private static void CheckGreetingTones(CampaignWorld world, CampaignSetup setup, SagaEntry reunion, Character witness, int heroId)
    {
        SagaBeatDef reunionBeat = world.SagaBeats[reunion.Beat];
        LocalizedText ordinaryGreeting = Assert.IsType<LocalizedText>(reunionBeat.SubjectGreeting);
        SagaSubjectGreetingTone tones = Assert.IsType<SagaSubjectGreetingTone>(reunionBeat.SubjectGreetingTone);
        Assert.NotNull(tones.Guarded);
        Assert.NotNull(tones.Trusted);
        Assert.NotEqual(tones.Guarded, tones.Trusted);
        Assert.Equal(ordinaryGreeting, reunionBeat.SubjectGreetingFor(-19));
        Assert.Equal(ordinaryGreeting, reunionBeat.SubjectGreetingFor(19));
        int personalRegard = witness.RelationWith(heroId);
        witness.ChangeRelation(heroId, -20 - personalRegard);
        Assert.Equal(tones.Guarded, reunionBeat.SubjectGreetingFor(witness.RelationWith(heroId)));
        witness.ChangeRelation(heroId, 40);
        CampaignWorld laterMeeting = Reload(world, setup);
        Assert.Contains(reunion, laterMeeting.SagaLog);
        Character sameWitness = laterMeeting.CharacterById(witness.Id)!;
        Assert.Equal(tones.Trusted, laterMeeting.SagaBeats[reunion.Beat].SubjectGreetingFor(sameWitness.RelationWith(heroId)));
        witness.ChangeRelation(heroId, personalRegard - witness.RelationWith(heroId));
    }
}
