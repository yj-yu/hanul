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
        Assert.NotNull(world.SagaBeats[reunion.Beat].SubjectGreeting);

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
        Assert.NotNull(world.SagaBeats[returned.Beat].SubjectGreeting);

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
}
