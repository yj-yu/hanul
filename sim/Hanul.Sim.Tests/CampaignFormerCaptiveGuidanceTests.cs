using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignFormerCaptiveGuidanceTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFormerCaptiveTravelsToASecondRegionAndRevealsAMarchableRouteOnceAcrossSaveAndLoad(bool guideArrivesLast)
    {
        var test = Start();
        AssertMemory(test.World, test.Hero, MemoryKind.ReleasedCaptive, test.Captive, test.Prison);
        AssertMemory(test.World, test.Captive, MemoryKind.ReleasedBy, test.Hero, test.Prison);
        Assert.Equal(RegionKnowledge.Unknown, test.World.ExplorerOf(test.Hero)!.Regions[test.Target]);

        CampaignWorld restored = Reload(test.World, test.Setup);
        CampaignEvent before = ReachAndReadAdvice(test.World, test, guideArrivesLast);
        CampaignEvent after = ReachAndReadAdvice(restored, test, guideArrivesLast);
        Assert.Equal(before, after);
        Assert.Equal(Hash(test.World), Hash(restored));
        Assert.Equal(test.Hero, after.CharacterB);
        Assert.Equal(test.Captive, after.CharacterA);
        Assert.Equal(test.Meeting, after.Region);
        Assert.Equal(test.Target, after.Value);
        Assert.Equal(test.Via, after.Amount);
        Assert.Equal(RegionKnowledge.Known, restored.ExplorerOf(test.Hero)!.Regions[after.Value]);
        AssertMemory(restored, test.Hero, MemoryKind.CaptiveAdviceReceived, test.Captive, test.Meeting);
        AssertMemory(restored, test.Captive, MemoryKind.CaptiveAdviceGiven, test.Hero, test.Meeting);

        restored = Reload(restored, test.Setup);
        March(restored, test.Army, test.Via);
        AdvanceUntil(restored, () => WithArmyAt(restored, test.Army, test.Via), 10);
        March(restored, test.Army, test.Target);
        AdvanceUntil(restored, () => WithArmyAt(restored, test.Army, test.Target), 12);
        Assert.Equal(RegionKnowledge.Visited, restored.ExplorerOf(test.Hero)!.Regions[test.Target]);
        AssertMemory(restored, test.Hero, MemoryKind.CaptiveAdviceReceived, test.Captive, test.Meeting);
        Assert.DoesNotContain(restored.Events, IsAdvice);
    }

    [Theory]
    [InlineData("same place")]
    [InlineData("same day")]
    [InlineData("in transit")]
    [InlineData("grudge")]
    [InlineData("already charted")]
    [InlineData("recaptured")]
    [InlineData("dead")]
    public void AReunionDoesNotProduceUnwarrantedAdvice(string barrier)
    {
        var test = Start();
        CampaignWorld world = test.World;
        Character guide = world.CharacterById(test.Captive)!;
        Explorer explorer = world.ExplorerOf(test.Hero)!;
        int place = barrier == "same place" ? test.Prison : test.Meeting;
        Army army = world.ArmyById(test.Army)!;
        army.Node = place;
        guide.Region = place;

        switch (barrier)
        {
            case "same place":
                break;
            case "same day":
                Advance(world);
                Assert.Equal(0, world.Day);
                Assert.DoesNotContain(world.Events, IsAdvice);
                return;
            case "in transit":
                guide.TravelTo = test.Via;
                guide.ArriveTick = world.Tick + CampaignWorld.TicksPerDay * 7;
                break;
            case "grudge":
                guide.ChangeRelation(test.Hero, -150);
                break;
            case "already charted":
                Array.Fill(explorer.Regions, RegionKnowledge.Known);
                break;
            case "recaptured":
                world.Capture(guide, 1, place);
                Assert.DoesNotContain(world.SoulOf(test.Captive)!.Memories, memory => memory.Kind == MemoryKind.ReleasedBy);
                world.Advance(new SimCommand[]
                {
                    new PrisonerCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, CharacterId = guide.Id, Fate = PrisonerFate.Release },
                });
                Assert.Equal(CharacterPost.Drifter, guide.Post);
                break;
            case "dead":
                world.Die(guide, world.Day, CampaignEventKind.CharacterDied, -1);
                break;
        }

        AdvanceUntil(world, () => world.Day >= 3, 3);
        Assert.DoesNotContain(world.Events, IsAdvice);
        Assert.DoesNotContain(world.SoulOf(test.Hero)!.Memories, memory => memory.Kind == MemoryKind.CaptiveAdviceReceived);
        if (barrier is "same place" or "in transit" or "recaptured" or "dead")
        {
            Assert.Equal(-1, MorningEntry(world, test.Hero, "01_bell"));
        }
    }

    [Theory]
    [InlineData(0, "02_dawn", 14)]
    [InlineData(1, "02_tools", 9)]
    [InlineData(2, "02_own_time", 9)]
    public void AReunionOffersThreeWaysToRestoreTheFormerPrisonersTime(int option, string ending, int delay)
    {
        Scenario test = Start();
        CampaignWorld world = test.World;
        ReachAndReadAdvice(world, test, guideArrivesLast: option == 1);
        AdvanceUntil(world, () => MorningEntry(world, test.Hero, "01_bell") >= 0, 3);
        world = Reload(world, test.Setup);
        int question = MorningEntry(world, test.Hero, "01_bell");
        SagaEntry scene = world.SagaLog[question];
        Assert.Equal(test.Captive, scene.Subject);
        Assert.Equal(test.Meeting, scene.Region);
        Assert.Equal(0, scene.Court);
        Character hero = world.CharacterById(test.Hero)!;
        Character guest = world.CharacterById(test.Captive)!;
        var answers = world.SagaBeats[scene.Beat].Options;
        hero.Silver = 11;
        world.Factions[0].Silver = 23;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(scene, answers[1]));
        Assert.Equal("silver", world.SagaChoiceObstacle(scene, answers[0]));
        hero.Silver = 20;
        world.Factions[0].Silver = 30;
        world.RealmOf(test.Meeting).Order = 60;
        int relation = guest.RelationWith(hero.Id);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[]
        {
            new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = option },
        });
        Assert.Equal(option, world.SagaChosen(question));
        Assert.Equal(option == 0 ? 6 : 30, world.Factions[0].Silver);
        Assert.Equal(option == 0 ? 65 : 60, world.RealmOf(test.Meeting).Order);
        Assert.Equal(option == 1 ? 8 : 20, hero.Silver);
        Assert.Equal(Math.Min(100, relation + new[] { 6, 12, 2 }[option]), guest.RelationWith(hero.Id));
        var visit = new SagaVisit(question, test.Meeting, scene.Day + delay);
        Assert.Contains(visit, world.PromisedSagaVisits(hero.Id));

        March(world, test.Army, test.Via);
        AdvanceUntil(world, () => WithArmyAt(world, test.Army, test.Via), 10);
        AdvanceUntil(world, () => world.Day >= visit.EarliestDay, delay);
        Assert.Equal(-1, MorningEntry(world, hero.Id, ending));
        March(world, test.Army, test.Meeting);
        AdvanceUntil(world, () => MorningEntry(world, hero.Id, ending) >= 0, 10);
        SagaEntry conclusion = world.SagaLog[MorningEntry(world, hero.Id, ending)];
        Assert.Equal(guest.Id, conclusion.Subject);
        Assert.Equal(test.Meeting, conclusion.Region);
        AgeRecord age = WorldLegacy.Record(world, "unreckoned-morning", "core:scenario/border_war", hero.Id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(ContentId.Parse("core:saga/zz_unreckoned_morning_" + ending),
            Assert.Single(age.Decisions, decision => decision.Beat == world.SagaBeats[scene.Beat].Id).EchoBeat);
    }

    [Theory]
    [InlineData(0, "02_dawn", 14, "02_relief", 42, 5)]
    [InlineData(1, "02_tools", 9, "02_board", 27, 3)]
    [InlineData(2, "02_own_time", 9, "02_roster", 0, 0)]
    public void AFormerCaptivesDawnChangesTheSluiceWorksAndItsFirstDraw(
        int choice, string morningEnding, int morningDelay, string workEnding, int cost, int days)
    {
        Scenario test = Start(openRestoration: true);
        CampaignWorld world = test.World;
        ReachAndReadAdvice(world, test, guideArrivesLast: false);
        int heroId = test.Hero;
        int player = CampaignWorld.HeroPlayerId(heroId);
        AdvanceUntil(world, () => MorningEntry(world, heroId, "01_bell") >= 0, 3);
        int reunion = MorningEntry(world, heroId, "01_bell");
        world.CharacterById(heroId)!.Silver = 20;
        world.Factions[0].Silver = 100;
        Answer(reunion, choice);
        AdvanceUntil(world, () => MorningEntry(world, heroId, morningEnding) >= 0, morningDelay + 1);

        int funeralTown = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int worksite = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int archive = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        Assert.All(new[] { funeralTown, worksite, archive }, region => Assert.True(region >= 0));
        // Keep the courier route open before the hero visits the court that will sponsor construction.
        foreach (int region in new[] { funeralTown, archive })
        {
            world.ForceCapture(region, 0);
        }
        March(world, test.Army, funeralTown);
        AdvanceUntil(world, () => WithArmyAt(world, test.Army, funeralTown), 15);
        AdvanceUntil(world, () => BellsEntry("01_funeral") >= 0, 2);
        Answer(BellsEntry("01_funeral"), 1);
        AdvanceUntil(world, () => BellsEntry("02_sealed_names") >= 0, 19);
        Mission sealedRoll = Assert.Single(world.Missions, mission =>
            mission.Quest == ContentId.Parse("core:quest/zz_two_bells_sealed_roll") && mission.OfferedTo == heroId);
        world.Advance(new SimCommand[] { new TakeMissionCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, MissionId = sealedRoll.Id, CharacterId = heroId,
        } });
        March(world, test.Army, archive);
        AdvanceUntil(world, () => sealedRoll.State == MissionState.Done, 17);
        // Visit Taegyeong in a personal capacity so its own court sponsors the work.
        Character visitor = world.CharacterById(heroId)!;
        world.ArmyById(test.Army)!.General = -1;
        visitor.Army = -1;
        visitor.Faction = -1;
        visitor.Post = CharacterPost.Drifter;
        visitor.Region = archive;
        CampaignTestTravel.RideTo(world, visitor, worksite);
        AdvanceUntil(world, () => BellsEntry("04_restoration") >= 0, 40);
        Answer(BellsEntry("04_restoration"), 1);

        int sponsor = world.SagaLog[BellsEntry("04_restoration")].Court;
        Assert.Equal(worksite, world.CapitalOf(sponsor));
        int building = Enumerable.Range(0, world.BuildingList.Count).First(i =>
            world.BuildingList[i].Wonder && world.BuildingList[i].Culture == world.Factions[sponsor].Culture);
        BuildingDef project = world.BuildingList[building];
        int doctrine = world.DoctrineIndexOf(project.Doctrine!.Value);
        world.RealmOfFaction(sponsor).Known[doctrine] = true;
        world.RealmOfFaction(sponsor).Doctrines.Add(doctrine);
        world.RealmOf(worksite).Buildings.Clear();
        world.RealmOf(worksite).Development = 10;
        world.Factions[sponsor].Silver = 50_000;
        world.Advance(new SimCommand[] { new BuildCommand
        {
            Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = worksite, Building = project.Id,
        } });
        int planned = world.BuildDays(sponsor, building);
        Assert.Equal(planned, world.RealmOf(worksite).ProjectDays);
        AdvanceUntil(world, () => world.RealmOf(worksite).ProjectDays == planned - 17, 18);
        Assert.Equal(-1, BellsEntry("watch_01_signal"));

        world = Reload(world, test.Setup);
        AdvanceUntil(world, () => BellsEntry("watch_01_signal") >= 0, 2);
        int hearing = BellsEntry("watch_01_signal");
        SagaEntry scene = world.SagaLog[hearing];
        Assert.Equal(worksite, scene.Region);
        Assert.Equal(planned - 18, world.RealmOf(worksite).ProjectDays);
        SagaBeatDef beat = world.SagaBeats[scene.Beat];
        Assert.Equal(beat.RememberedChoice!.Passages[choice].Text, world.SagaNarration(hearing));
        Assert.Equal(choice == 0, world.SagaChoiceKnown(scene, beat.Options[0]));
        Assert.Equal(choice == 1, world.SagaChoiceKnown(scene, beat.Options[1]));
        Assert.True(world.SagaChoiceKnown(scene, beat.Options[2]));

        if (cost > 0)
        {
            world.Factions[sponsor].Silver = cost - 1;
            Assert.Equal("silver", world.SagaChoiceObstacle(scene, beat.Options[choice]));
        }
        world.Factions[sponsor].Silver = 100;
        Answer(hearing, choice);
        Assert.Equal(100 - cost, world.Factions[sponsor].Silver);
        Assert.Equal(planned - 18 + days, world.RealmOf(worksite).ProjectDays);
        Assert.Equal(-1, BellsEntry("watch_" + workEnding));
        AdvanceUntil(world, () => BellsEntry("watch_" + workEnding) >= 0, planned + days);
        Assert.Contains(building, world.RealmOf(worksite).Buildings);
        foreach (string other in new[] { "02_relief", "02_board", "02_roster" }.Where(ending => ending != workEnding))
        {
            Assert.Equal(-1, BellsEntry("watch_" + other));
        }
        AgeRecord chronicle = WorldLegacy.Record(world, "sluice-bell", "core:scenario/border_war", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Bells("watch_" + workEnding),
            Assert.Single(chronicle.Decisions, item => item.Beat == Bells("watch_01_signal")).EchoBeat);

        void Answer(int entry, int option)
        {
            Assert.True(world.SagaWaits(entry));
            world.Advance(new SimCommand[] { new ChooseSagaCommand
            {
                Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = option,
            } });
            Assert.Equal(option, world.SagaChosen(entry));
        }

        int BellsEntry(string stage)
        {
            int index = world.BeatIndex(Bells(stage));
            return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i =>
                world.SagaLog[i].Beat == index && world.SagaLog[i].Hero == heroId, -1);
        }

        static ContentId Bells(string stage) => ContentId.Parse("core:saga/zz_two_bells_" + stage);
    }

    private static int MorningEntry(CampaignWorld world, int hero, string stage)
    {
        int beat = world.BeatIndex(ContentId.Parse("core:saga/zz_unreckoned_morning_" + stage));
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i =>
            world.SagaLog[i].Beat == beat && world.SagaLog[i].Hero == hero, -1);
    }

    private static CampaignEvent ReachAndReadAdvice(CampaignWorld world, Scenario test, bool guideArrivesLast)
    {
        Character guide = world.CharacterById(test.Captive)!;
        guide.TravelTo = test.Meeting;
        guide.ArriveTick = world.Tick + world.TravelTicks(test.Prison, test.Meeting)
            + (guideArrivesLast ? CampaignWorld.TicksPerDay * 2 : 0);
        March(world, test.Army, test.Meeting);
        AdvanceUntil(world, () => world.Events.Any(IsAdvice), 7);
        Assert.True(WithArmyAt(world, test.Army, test.Meeting));
        Assert.Equal(test.Meeting, guide.Region);
        Assert.Equal(-1, guide.TravelTo);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Arrived && e.CharacterA == test.Captive && e.Region == test.Meeting);
        return Assert.Single(world.Events, IsAdvice);
    }

    private static bool WithArmyAt(CampaignWorld world, int army, int region) =>
        world.ArmyById(army) is { State: ArmyState.Idle } host && host.Node == region;

    private static void March(CampaignWorld world, int army, int region) =>
        world.Advance(new SimCommand[]
        {
            new ArmyMoveCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = army, Target = world.RegionData(region).Id },
        });

    private static bool IsAdvice(CampaignEvent e) => e.Kind == CampaignEventKind.CaptiveRoadAdvice;

    private static void AssertMemory(CampaignWorld world, int person, MemoryKind kind, int other, int place) =>
        Assert.Single(world.SoulOf(person)!.Memories, memory => memory.Kind == kind && memory.Other == other && memory.Region == place);

    private static Scenario Start(bool openRestoration = false)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 611, Hanmoe, Cheonwon);
        if (openRestoration)
        {
            setup = new CampaignSetup(setup.Content, setup.Seed, setup.Factions, setup.Armies, setup.Regions,
                setup.LevyPercent, setup.Calendar, setup.StartSeason, setup.Drifters)
            {
                Wars = setup.Wars,
                Victory = setup.Victory with { MinDay = 1000 },
            };
        }

        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.RulerOf(0)!;
        Army army = world.Armies.First(a => a.IsAlive && a.Faction == 0);
        Character guide = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Army < 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        var route = (from start in Enumerable.Range(0, world.RegionCount)
                     where !world.IsSea(start)
                     from meeting in world.LinksOf(start)
                     where !world.IsSea(meeting)
                     from via in world.LinksOf(meeting)
                     where !world.IsSea(via) && via != start
                     from target in world.LinksOf(via)
                     where !world.IsSea(target) && target != start && !world.LinksOf(start).Contains(target)
                         && target != meeting && !world.LinksOf(meeting).Contains(target)
                     orderby world.LinkLength(start, meeting) + world.LinkLength(meeting, via) + world.LinkLength(via, target)
                     select (start, meeting, via, target)).First();

        int prison = route.start;
        foreach (int region in new[] { prison, route.meeting, route.via, route.target })
        {
            world.Regions[region].Owner = 0;
        }
        foreach (Army other in world.Armies.Where(a => a.Faction == 1))
        {
            other.Node = world.CapitalOf(1);
        }
        army.Node = prison;
        army.EdgeFrom = prison;
        if (world.CharacterById(army.General) is { } prior && prior.Id != hero.Id)
        {
            prior.Army = -1;
        }
        hero.Army = army.Id;
        army.General = hero.Id;
        world.Capture(guide, 0, prison);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id },
            new PrisonerCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, CharacterId = guide.Id, Fate = PrisonerFate.Release },
        });
        Assert.Equal(CharacterPost.Drifter, guide.Post);
        guide.ChangeRelation(hero.Id, 50);
        // Isolate the route from unrelated fog changes. All other regions on this fixture map are charted.
        Array.Fill(world.ExplorerOf(hero.Id)!.Regions, RegionKnowledge.Known);
        world.ExplorerOf(hero.Id)!.Regions[route.target] = RegionKnowledge.Unknown;
        return new Scenario(setup, world, hero.Id, guide.Id, army.Id, prison, route.meeting, route.via, route.target);
    }

    private static void Advance(CampaignWorld world) => world.Advance(Array.Empty<SimCommand>());

    private static void AdvanceUntil(CampaignWorld world, Func<bool> done, int days)
    {
        int stop = world.Tick + CampaignWorld.TicksPerDay * days;
        while (!done() && world.Tick < stop)
        {
            Advance(world);
        }
        Assert.True(done(), $"Condition not reached at tick {world.Tick} (day {world.Day}).");
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        var reader = new SimReader(writer.WrittenMemory);
        restored.Load(reader);
        Assert.True(reader.EndOfData);
        Assert.Equal(Hash(world), Hash(restored));
        return restored;
    }

    private sealed record Scenario(CampaignSetup Setup, CampaignWorld World, int Hero, int Captive, int Army, int Prison, int Meeting, int Via, int Target);
}
