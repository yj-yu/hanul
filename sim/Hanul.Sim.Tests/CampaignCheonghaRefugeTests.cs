using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignCheonghaRefugeTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Cheongha = Region("cheonghahyeon");
    private static readonly ContentId Taegyeong = Region("taegyeong");
    private static readonly ContentId Baeksu = Region("baeksugwan");
    private static readonly ContentId Breach = ContentId.Parse("core:hardship/zz_cheongha_broken_bell");
    private static readonly ContentId Receipt = ContentId.Parse("core:lore/zz_cheongha_relief_receipt");

    [Theory]
    [InlineData(0, true, "grain", 0)]
    [InlineData(1, true, "delivery", 1)]
    [InlineData(1, false, "delayed", 0)]
    [InlineData(2, true, "rooms", 1)]
    public void TheFloodReliefChangesTheHouseholdsLaterDecision(int answer, bool carry, string aftermath, int shelter)
    {
        CampaignSetup setup = Setup();
        CampaignWorld world = CampaignWorld.Create(setup);
        int town = world.RegionIndexOf(Cheongha);
        int seat = world.RegionIndexOf(Taegyeong);
        int court = world.Regions[town].Owner;
        int summer = Enumerable.Range(45, world.DaysPerYear * 2).First(day => world.SeasonOf(day).Season?.Id == "summer");

        if (answer == 0)
        {
            CampaignWorld withoutWork = CampaignWorld.Create(setup);
            SkipToDay(withoutWork, summer);
            withoutWork.Advance(Array.Empty<SimCommand>());
            Assert.False(withoutWork.SuffersHardship(town, Breach));
        }

        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = town;
        hero.Silver = 250;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });

        int tower = Enumerable.Range(0, world.BuildingList.Count).Single(index =>
            world.BuildingList[index].Wonder && world.BuildingList[index].Culture == world.Factions[court].Culture);
        BuildingDef work = world.BuildingList[tower];
        int doctrine = Enumerable.Range(0, world.DoctrineList.Count).Single(index => world.DoctrineList[index].Id == work.Doctrine);
        world.RealmOfFaction(court).Known[doctrine] = true;
        world.RealmOf(seat).Development = 8;
        world.Factions[court].Silver = 2500;
        Assert.Equal(BuildCheck.Ok, world.CanBuild(court, seat, tower));
        world.Advance(new SimCommand[] { new BuildCommand { Tick = world.Tick, PlayerId = court, Sequence = 0, Region = seat, Building = work.Id } });
        TickUntil(world, () => world.RealmOf(seat).Buildings.Contains(tower), work.Days + 1);
        if (world.Day < summer)
        {
            SkipToDay(world, summer);
        }

        ContentId opening = Beat("02_shelter");
        TickUntil(world, () => Entry(world, id, opening) >= 0, 3);
        int def = Enumerable.Range(0, world.HardshipList.Count).Single(index => world.HardshipList[index].Id == Breach);
        Hardship flooded = Assert.Single(world.HardshipsIn(town), item => item.Def == def);
        Assert.True(world.SuffersHardship(town, Breach));
        Assert.True(world.HardshipFood(town) < 100);
        int question = Entry(world, id, opening);
        var options = world.SagaBeats[world.SagaLog[question].Beat].Options;
        world.Regions[town].Food = 27;
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(world.SagaLog[question], options[0]));
        int treasury = world.Factions[court].Silver;
        world.Factions[court].Silver = 37;
        Assert.Equal("silver", world.SagaChoiceObstacle(world.SagaLog[question], options[1]));
        world.Factions[court].Silver = treasury;
        world.Regions[town].Food = 40;
        world.RealmOf(town).Order = 50;
        Answer(world, id, question, answer);
        Assert.Equal(answer == 0 ? 30 : 40, world.Regions[town].Food);
        Assert.Equal(answer == 0 ? 54 : 50, world.RealmOf(town).Order);
        Assert.Equal(flooded.Until - (answer == 0 ? 5 : 0), Assert.Single(world.HardshipsIn(town), item => item.Def == def).Until);

        ContentId delivered = Beat("03_delivery");
        if (answer == 1 && carry)
        {
            Mission mission = Assert.Single(world.Missions, item => item.Kind == MissionKind.DeliverRelief && item.ReliefCrisis == Breach);
            Assert.Equal(town, mission.Region);
            Assert.Equal(id, mission.OfferedTo);
            Assert.True(mission.Public);
            Assert.Equal(MissionState.Open, mission.State);
            RideTo(world, hero, seat);
            Assert.Null(world.TakeObstacle(hero, mission));
            world.Advance(new SimCommand[] { new TakeMissionCommand
            {
                Tick = world.Tick, PlayerId = player, Sequence = 3, CharacterId = id, MissionId = mission.Id
            } });
            world = Reload(world, setup);
            hero = world.CharacterById(id)!;
            Assert.Equal(MissionState.Taken, world.MissionById(mission.Id)!.State);
            Assert.Equal(-1, Entry(world, id, delivered));
            Assert.False(world.KnowsLore(world.LoreIndex(Receipt), -1, id));
            RideTo(world, hero, town);
            Assert.Equal(MissionState.Done, world.MissionById(mission.Id)!.State);
            Assert.True(Entry(world, id, delivered) >= 0);
            Assert.True(world.KnowsLore(world.LoreIndex(Receipt), -1, id));
            var relieved = Assert.Single(world.HardshipsIn(town), item => item.Def == def);
            Assert.Equal(court, relieved.Relieved);
            Assert.True(relieved.Until < flooded.Until);
        }
        else
        {
            Assert.Equal(-1, Entry(world, id, delivered));
            Assert.False(world.KnowsLore(world.LoreIndex(Receipt), -1, id));
        }

        int laterDay = world.SagaLog[question].Day + (carry ? 16 : 30);
        if (world.Day < laterDay)
        {
            SkipToDay(world, laterDay);
        }
        ContentId hearing = Beat("04_key");
        TickUntil(world, () => Entry(world, id, hearing) >= 0, 3);
        ContentId response = Beat("03_" + aftermath);
        Assert.True(Entry(world, id, response) >= 0);
        Assert.Equal(!carry, Entry(world, id, Beat("03_delayed")) >= 0);
        int decision = Entry(world, id, hearing);
        SagaEntry offer = world.SagaLog[decision];
        var plans = world.SagaBeats[offer.Beat].Options;
        world.Factions[court].Silver = 23;
        Assert.Equal("silver", world.SagaChoiceObstacle(offer, plans[0]));
        world.Factions[court].Silver = 80;
        world.RealmOf(town).Order = 50;
        Answer(world, id, decision, shelter);
        Assert.Equal(shelter == 0 ? 56 : 80, world.Factions[court].Silver);
        Assert.Equal(shelter == 0 ? 54 : 50, world.RealmOf(town).Order);

        var visit = new SagaVisit(decision, town, offer.Day + 14);
        world = Reload(world, setup);
        Assert.Contains(visit, world.PromisedSagaVisits(id));
        SkipToDay(world, visit.EarliestDay);
        ContentId conclusion = Beat(shelter == 0 ? "05_paid_rooms" : "05_neighbor_doors");
        Assert.Equal(-1, Entry(world, id, conclusion));
        TickUntil(world, () => Entry(world, id, conclusion) >= 0, 1);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(id));

        AgeRecord age = WorldLegacy.Record(world, "cheongha-refuge", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(response, Assert.Single(age.Decisions, item => item.Beat == opening).EchoBeat);
        Assert.Equal(conclusion, Assert.Single(age.Decisions, item => item.Beat == hearing).EchoBeat);
        if (answer is 0 or 2)
        {
            CheckBora(world, setup, id, town, offer.Day, shelter);
        }
    }

    private static void CheckBora(CampaignWorld world, CampaignSetup setup, int id, int town, int shelterDay, int answer)
    {
        ContentId Saga(string name) => ContentId.Parse("core:saga/zz_bora_gauge_" + name);
        ContentId activity = ContentId.Parse("core:activity/zz_bora_cut_gauge");
        ActivityDef task = Assert.Single(world.ActivityList, item => item.Id == activity);
        int yard = world.RegionIndexOf(Region("dolgol"));
        int player = CampaignWorld.HeroPlayerId(id);
        Character hero = world.CharacterById(id)!;

        SkipToDay(world, shelterDay + 49);
        world.Advance(Array.Empty<SimCommand>());
        Assert.Equal(-1, Entry(world, id, Saga("02_support")));
        Assert.DoesNotContain(task, world.ActivitiesFor(hero));
        SkipToDay(world, shelterDay + 50);
        TickUntil(world, () => Entry(world, id, Saga("02_support")) >= 0, 2);
        Assert.Equal(answer == 0, Entry(world, id, Saga("01_muster")) >= 0);
        Assert.Equal(answer == 1, Entry(world, id, Saga("01_lamp")) >= 0);
        int offer = Entry(world, id, Saga("02_support"));
        SagaEntry support = world.SagaLog[offer];
        hero.Silver = 17;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(support, world.SagaBeats[support.Beat].Options[0]));
        hero.Silver = 100;
        Answer(world, id, offer, answer);
        Assert.Equal(answer == 0 ? 82 : 100, hero.Silver);
        var trip = new SagaVisit(offer, yard, support.Day + 9);
        Assert.Contains(trip, world.PromisedSagaVisits(id));

        RideTo(world, hero, yard);
        ContentId cutting = Saga("04_cutting");
        Assert.DoesNotContain(task, world.ActivitiesFor(hero));
        DoWork(world);
        Assert.Equal(-1, Entry(world, id, cutting));
        SkipToDay(world, trip.EarliestDay);
        ContentId arrival = Saga(answer == 0 ? "03_fee_arrival" : "03_work_arrival");
        TickUntil(world, () => Entry(world, id, arrival) >= 0, 2);
        Assert.DoesNotContain(trip, world.PromisedSagaVisits(id));

        if (answer == 1)
        {
            int invitation = Entry(world, id, arrival);
            world = Reload(world, setup);
            hero = world.CharacterById(id)!;
            SagaVisit work = Assert.Single(world.PromisedSagaVisits(id), item => item.SourceEntry == invitation);
            Assert.Equal(yard, work.Region);
            Assert.Equal(activity, work.Activity);
            if (world.EncounterOf(id) is { } roadside
                && world.EncounterList[roadside.Def].Id == ContentId.Parse("core:encounter/fox_maiden"))
            {
                // Leave the well before continuing to the appointment, as the player can in town.
                Assert.Equal("encounter", world.ActivityObstacle(hero, task));
                IReadOnlyList<EncounterOption> choices = world.SceneOf(roadside).Options;
                int leave = Enumerable.Range(0, choices.Count).Single(i => choices[i] is
                    { Requires: null, Check: null, Next: null, Cost: 0, Tide: null });
                world.Advance(new SimCommand[]
                {
                    new AnswerEncounterCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Option = leave },
                });
                Assert.Null(world.EncounterOf(id));
            }

            Assert.True(world.CanPerformSagaActivity(id, work), world.ActivityObstacle(hero, task));
            Assert.Contains(task, world.ActivitiesFor(hero));
            int reputation = world.ReputeIn(id, yard);
            DoWork(world);
            Assert.Equal(reputation + 2, world.ReputeIn(id, yard));
            Assert.True(Entry(world, id, cutting) >= 0);
            Assert.DoesNotContain(world.PromisedSagaVisits(id), item => item.Activity == activity);
            Assert.False(world.CanPerformSagaActivity(id, work));
            Assert.DoesNotContain(task, world.ActivitiesFor(hero));
            DoWork(world);
            Assert.Single(world.SagaLog, entry => entry.Hero == id && entry.Beat == world.BeatIndex(cutting));
            world = Reload(world, setup);
        }
        else
        {
            Assert.DoesNotContain(task, world.ActivitiesFor(hero));
            Assert.DoesNotContain(world.PromisedSagaVisits(id), item => item.Activity == activity);
        }

        SkipToDay(world, support.Day + 26);
        ContentId destination = Saga("06_destination");
        TickUntil(world, () => Entry(world, id, destination) >= 0, 2);
        Assert.Equal(answer == 1, Entry(world, id, Saga("05_work_witnessed")) >= 0);
        hero = world.CharacterById(id)!;
        hero.Silver = 100;
        int decision = Entry(world, id, destination);
        Answer(world, id, decision, answer);
        Assert.Equal(answer == 0 ? 88 : 100, hero.Silver);
        var last = new SagaVisit(decision, answer == 0 ? town : yard, world.SagaLog[decision].Day + 14);
        Assert.Contains(last, world.PromisedSagaVisits(id));
        RideTo(world, hero, last.Region);
        SkipToDay(world, last.EarliestDay);
        ContentId outcome = Saga(answer == 0 ? "07_at_landing" : "07_next_hand");
        TickUntil(world, () => Entry(world, id, outcome) >= 0, 1);
        Assert.DoesNotContain(last, world.PromisedSagaVisits(id));
        AgeRecord history = WorldLegacy.Record(world, "bora-gauge", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(answer == 0 ? arrival : Saga("05_work_witnessed"),
            Assert.Single(history.Decisions, item => item.Beat == Saga("02_support")).EchoBeat);
        Assert.Equal(outcome, Assert.Single(history.Decisions, item => item.Beat == destination).EchoBeat);

        void DoWork(CampaignWorld current) => current.Advance(new SimCommand[] { new DoActivityCommand
        {
            Tick = current.Tick, PlayerId = player, Sequence = 4, Activity = activity
        } });
    }

    private static CampaignSetup Setup()
    {
        CampaignSetup full = CampaignSetup.FromScenario(Content.Value, Scenario, 231);
        FactionSetup host = full.Factions.First(faction => faction.Culture.Name == "cheonwon") with
        {
            Seat = Taegyeong, Holds = new[] { Taegyeong, Cheongha }
        };
        FactionSetup neighbor = full.Factions.First(faction => faction.Culture.Name == "hanmoe") with
        {
            Seat = Baeksu, Holds = new[] { Baeksu, Region("dolgol") }
        };
        return new CampaignSetup(Content.Value, full.Seed, new[] { host, neighbor }, Array.Empty<ArmyPlacement>(),
            full.Regions.Where(region => region.Id == Taegyeong || region.Id == Cheongha || region.Id == Baeksu
                || region.Id == Region("dolgol")).ToArray(),
            calendar: full.Calendar, drifters: 2)
        {
            Wars = "none", Victory = new VictoryRules { ConquestPercent = 100, Prosperity = 1000, WonderDays = 1000 }
        };
    }

    private static ContentId Region(string name) => ContentId.Parse("core:region/" + name);
    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_cheongha_refuge_" + suffix);
    private static int Entry(CampaignWorld world, int hero, ContentId beat) => Enumerable.Range(0, world.SagaLog.Count)
        .FirstOrDefault(index => world.SagaLog[index].Hero == hero && world.SagaLog[index].Beat == world.BeatIndex(beat), -1);

    private static void Answer(CampaignWorld world, int hero, int entry, int option)
    {
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero), Sequence = 0, Entry = entry, Option = option
        } });
        Assert.Equal(option, world.SagaChosen(entry));
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(writer.WrittenMemory));
        return copy;
    }

    private static void SkipToDay(CampaignWorld world, int day) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, (day + 1) * CampaignWorld.TicksPerDay - 1);

    private static void TickUntil(CampaignWorld world, Func<bool> ready, int days)
    {
        int deadline = world.Tick + days * CampaignWorld.TicksPerDay;
        while (!ready() && world.Tick < deadline)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.True(ready(), $"Condition unmet on day {world.Day}");
    }
}
