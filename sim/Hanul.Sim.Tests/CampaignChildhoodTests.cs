using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Hanul.Shared.Talk;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignChildhoodTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Grain = ContentId.Parse("core:activity/give_relief_grain");

    [Fact]
    public void TwoRealExperiencesSurviveReloadAndShapeAnAdultOnlyOnce()
    {
        (CampaignSetup setup, CampaignWorld world, Character parent, Character child) = Family();
        int parentId = parent.Id;
        int childId = child.Id;
        int court = parent.Faction;
        int seat = parent.Region;

        parent.Silver = 200;
        world.Factions[court].Silver = 5000;
        AddFamine(world, seat);
        int originalUntil = world.Hardships.Single(h => h.Region == seat).Until;
        int originalRelation = child.RelationWith(parentId);
        Relieve(world, court, seat);
        Assert.True(world.Hardships.Single(h => h.Region == seat).Until < originalUntil);
        ChildhoodEpisode first = Assert.Single(world.ChildhoodOf(childId));
        Assert.Equal(ChildhoodExample.Relief, first.Example);
        Assert.Equal(0, first.Stage);

        Relieve(world, court, seat);
        Assert.Single(world.ChildhoodOf(childId));
        Character other = world.RulerOf(1 - court)!;
        Assert.NotNull(world.ChildhoodLessonObstacle(other, first, ChildhoodResponse.HearThem));
        Teach(world, court, childId, 0, ChildhoodResponse.HearThem);
        Assert.Equal(originalRelation + 8, child.RelationWith(parentId));
        Teach(world, court, childId, 0, ChildhoodResponse.GiveResponsibility);
        Assert.Equal(200, parent.Silver);
        Assert.Equal(ChildhoodResponse.HearThem, Assert.Single(world.ChildhoodOf(childId)).Response);

        world = Reload(world, setup);
        parent = world.CharacterById(parentId)!;
        child = world.CharacterById(childId)!;
        AtDay(world, child.BirthDay + CampaignWorld.SecondChildhoodAge * world.DaysPerYear);
        AddFamine(world, seat);
        Relieve(world, court, seat);
        Assert.Equal(2, world.ChildhoodOf(childId).Count());
        Teach(world, court, childId, 1, ChildhoodResponse.GiveResponsibility);
        Assert.Equal(200 - CampaignWorld.ResponsibilitySilver, parent.Silver);

        SimWriter matured = Save(world);
        int oldEnd = matured.WrittenMemory.Span.LastIndexOf("CHLD"u8);
        Assert.True(oldEnd > 0);
        CampaignWorld baseline = CampaignWorld.Create(setup);
        baseline.Load(new SimReader(matured.WrittenMemory[..oldEnd]));
        Assert.Empty(baseline.ChildhoodOf(childId));
        world = Reload(world, setup);
        parent = world.CharacterById(parentId)!;
        child = world.CharacterById(childId)!;
        int adultDay = child.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adultDay);
        AtDay(baseline, adultDay);

        world.PeopleDaily(adultDay);
        baseline.PeopleDaily(adultDay);
        Character grown = world.CharacterById(childId)!;
        Character natural = baseline.CharacterById(childId)!;
        Assert.Equal(CharacterPost.Courtier, grown.Post);
        Assert.Equal(natural.Wisdom + 2, grown.Wisdom);
        Assert.Equal(natural.Governance + 2, grown.Governance);
        Assert.Equal(baseline.HouseOf(natural)!.Prestige + 1, world.HouseOf(grown)!.Prestige);
        Assert.Equal(2, world.Events.Count(e => e.Kind == CampaignEventKind.ChildhoodApplied && e.CharacterB == childId));
        var reply = world.Content.Replies.First(r => r.Id.Name == "m_childhood_heard");
        Assert.True(Replies.Fits(world, reply, "chat", true, grown, parent));
        Assert.Null(FreeTalk.Answer(world, "water_journey", grown, parent));
        Assert.False(Replies.Fits(world, reply, "chat", true, grown, world.RulerOf(1 - court)!));
        int wisdom = grown.Wisdom;
        AtDay(world, adultDay + world.DaysPerYear);
        world.PeopleDaily(world.Day);
        Assert.DoesNotContain(world.Events.SkipWhile(e => e.Tick < world.Tick), e => e.Kind == CampaignEventKind.ChildhoodApplied && e.CharacterB == childId);
        Assert.InRange(grown.Wisdom, wisdom, wisdom + 2);
    }

    [Fact]
    public void AnActualShortageAndAChildWhoWasPresentAreRequired()
    {
        (_, CampaignWorld world, Character parent, Character child) = Family();
        int here = parent.Region;
        var activity = world.ActivityList.Single(a => a.Id == Grain);
        parent.Silver = 200;
        world.PerformActivity(parent, activity);
        Assert.Empty(world.ChildhoodOf(child.Id));

        parent.Silver = 200;
        int away = world.LinksOf(here).First(r => !world.IsSea(r));
        child.Region = away;
        AddFamine(world, here);
        world.PerformActivity(parent, activity);
        Assert.Empty(world.ChildhoodOf(child.Id));

        child.Region = here;
        world.PerformActivity(parent, activity);
        ChildhoodEpisode example = Assert.Single(world.ChildhoodOf(child.Id));
        Assert.Equal(here, example.Region);
        Assert.Equal(ChildhoodExample.Relief, example.Example);
    }

    [Fact]
    public void AChildAtTheSmithyLearnsFromRealWorkAndCanCarryTheTradeIntoAdulthood()
    {
        (_, CampaignWorld world, Character parent, Character child) = Family();
        parent.Silver = 1000;
        parent.Raise(Ability.Valour, 100);
        var forge = world.ActivityList.Single(a => a.Id.Name == "forge_sword");
        for (int attempt = 0; attempt < 12 && !world.ChildhoodOf(child.Id).Any(); attempt++)
        {
            world.PerformActivity(parent, forge);
        }

        ChildhoodEpisode episode = Assert.Single(world.ChildhoodOf(child.Id));
        Assert.Equal(ChildhoodExample.Smithing, episode.Example);
        Assert.Equal(0, episode.Stage);
        Assert.Contains(world.Items, item => item.Owner == parent.Id && item.Def.Name == "iron_sword");
        AtDay(world, world.Day + 1);
        Teach(world, parent.Faction, child.Id, 0, ChildhoodResponse.GiveResponsibility);
        Assert.Equal(ChildhoodResponse.GiveResponsibility, Assert.Single(world.ChildhoodOf(child.Id)).Response);
        int smithing = world.SkillIndex(ContentId.Parse("core:skill/smithing"));
        int before = world.SkillLevel(child.Id, smithing);
        int adult = child.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adult);
        world.PeopleDaily(adult);
        Assert.True(world.SkillLevel(child.Id, smithing) > before);
    }

    [Theory]
    [InlineData(ChildhoodResponse.HearThem)]
    [InlineData(ChildhoodResponse.GiveResponsibility)]
    public void AnActualWaterCrossingCanBecomeAChildhoodLesson(ChildhoodResponse response)
    {
        (CampaignSetup setup, CampaignWorld world, Character parent, Character child) = Family(acrossContinents: true);
        int childId = child.Id;
        int start = world.RegionIndexOf(ContentId.Parse("core:region/coralneck"));
        int arrival = world.RegionIndexOf(ContentId.Parse("core:region/shakadvipa"));
        parent.Faction = -1;
        parent.Post = CharacterPost.Drifter;
        parent.Army = -1;
        parent.Region = start;
        parent.Silver = 200;
        child.Region = arrival;
        int player = CampaignWorld.HeroPlayerId(parent.Id);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = parent.Id },
        });
        int open = Enumerable.Range(1, world.DaysPerYear * 2)
            .First(day => world.SeasonOf(day).Season?.Id == "autumn" && world.SeasonOf(day).Day == 0);
        AtDay(world, open);

        world.Advance(new SimCommand[]
        {
            new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Region = arrival },
        });
        Assert.Equal(arrival, parent.TravelTo);
        Assert.Empty(world.ChildhoodOf(childId));

        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, parent.ArriveTick);
        world.Advance(Array.Empty<SimCommand>());
        Assert.Equal(arrival, parent.Region);
        ChildhoodEpisode episode = Assert.Single(world.ChildhoodOf(childId));
        Assert.Equal(ChildhoodExample.WaterJourney, episode.Example);

        CampaignWorld comparison = Reload(world, setup);
        Teach(world, player, childId, episode.Stage, response);
        CampaignWorld restored = Reload(world, setup);
        Assert.Equal(response, Assert.Single(restored.ChildhoodOf(childId)).Response);

        int adulthood = child.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(restored, adulthood);
        AtDay(comparison, adulthood);
        restored.PeopleDaily(adulthood);
        comparison.PeopleDaily(adulthood);

        Character grown = restored.CharacterById(childId)!;
        Character natural = comparison.CharacterById(childId)!;
        Character teacher = restored.CharacterById(parent.Id)!;
        var recall = Assert.IsType<ReplyPick>(FreeTalk.Answer(restored, "water_journey", grown, teacher));
        Assert.Equal(response == ChildhoodResponse.HearThem ? "m_water_journey_heard" : "m_water_journey_trusted", recall.Reply.Id.Name);
        Assert.Equal((int)ChildhoodExample.WaterJourney, recall.Memory?.Value);
        Assert.Equal(arrival, recall.Memory?.Region);
        FreeTalk talk = FreeTalk.For(FreeTalk.LoadTopics(RepoPaths.ContentRoot), encoder: null);
        Assert.Contains(talk.Suggest(restored, grown, teacher), topic => topic.Name == "water_journey");
        Character stranger = restored.People.First(person => person.IsAlive && person.Id != teacher.Id && person.Id != grown.Id);
        Assert.Null(FreeTalk.Answer(restored, "water_journey", grown, stranger));
        if (response == ChildhoodResponse.HearThem)
        {
            Assert.Equal(natural.Wisdom + 2, grown.Wisdom);
            Assert.Equal(comparison.SoulOf(childId)!.FacetOf(Facet.Courage) + 3, restored.SoulOf(childId)!.FacetOf(Facet.Courage));
        }
        else
        {
            int letters = restored.SkillIndex(ContentId.Parse("core:skill/letters"));
            Assert.True(restored.SkillLevel(childId, letters) > comparison.SkillLevel(childId, letters));
            Assert.Equal(comparison.HouseOf(natural)!.Prestige + 1, restored.HouseOf(grown)!.Prestige);
        }
    }

    [Fact]
    public void AnArmyPartwayToTownDoesNotPutTheParentBesideTheirChild()
    {
        (_, CampaignWorld world, Character parent, Character child) = Family();
        int here = parent.Region;
        int from = world.LinksOf(here).First(r => !world.IsSea(r));
        Army army = world.Armies.First(a => a.Faction == parent.Faction && a.IsAlive);
        parent.Army = army.Id;
        army.Node = -1;
        army.EdgeFrom = from;
        army.EdgeTo = here;
        army.Progress = world.LinkLength(from, here) * 3 / 4;
        parent.Silver = 200;
        AddFamine(world, here);
        Assert.Equal(here, world.LocationOf(parent));

        world.PerformActivity(parent, world.ActivityList.Single(a => a.Id == Grain));
        Assert.Empty(world.ChildhoodOf(child.Id));

        AtDay(world, world.Day + 1);
        army.Node = here;
        world.Factions[parent.Faction].Silver = 5000;
        Relieve(world, parent.Faction, here);
        ChildhoodEpisode episode = Assert.Single(world.ChildhoodOf(child.Id));
        army.Node = -1;
        army.EdgeFrom = from;
        army.EdgeTo = here;
        army.Progress = world.LinkLength(from, here) * 3 / 4;
        Assert.Equal("family_apart", world.ChildhoodLessonObstacle(parent, episode, ChildhoodResponse.HearThem));
    }

    [Fact]
    public void EitherParentCanTalkAboutTheSameWitnessedEventExactlyOnce()
    {
        (_, CampaignWorld world, Character witness, Character child) = Family();
        int otherId = child.Father == witness.Id ? child.Mother : child.Father;
        Character other = world.CharacterById(otherId)!;
        other.Region = witness.Region;
        other.Silver = 100;
        world.Factions[witness.Faction].Silver = 5000;
        AddFamine(world, witness.Region);
        Relieve(world, witness.Faction, witness.Region);
        ChildhoodEpisode seen = Assert.Single(world.ChildhoodOf(child.Id));
        Assert.Equal(witness.Id, seen.Parent);
        Assert.Contains(seen, world.ChildhoodLessonsFor(otherId));
        Assert.Null(world.ChildhoodLessonObstacle(other, seen, ChildhoodResponse.GiveResponsibility));

        int hero = CampaignWorld.HeroPlayerId(otherId);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = hero, Sequence = 0, CharacterId = otherId },
        });
        Teach(world, hero, child.Id, seen.Stage, ChildhoodResponse.GiveResponsibility);
        Teach(world, witness.Faction, child.Id, seen.Stage, ChildhoodResponse.HearThem);
        ChildhoodEpisode taught = Assert.Single(world.ChildhoodOf(child.Id));
        Assert.Equal(witness.Id, taught.Parent);
        Assert.Equal(otherId, taught.Teacher);
        Assert.Equal(ChildhoodResponse.GiveResponsibility, taught.Response);
        Assert.Equal(100 - CampaignWorld.ResponsibilitySilver, other.Silver);
    }

    [Theory]
    [InlineData(ChildhoodResponse.HearThem, false, 0)]
    [InlineData(ChildhoodResponse.HearThem, true, 1)]
    [InlineData(ChildhoodResponse.GiveResponsibility, false, 1)]
    [InlineData(ChildhoodResponse.GiveResponsibility, true, 0)]
    [InlineData(ChildhoodResponse.Unresolved, false, -1)]
    public void AnHeirCanPutAChildhoodLessonIntoPracticeAfterTheHandover(
        ChildhoodResponse response, bool parentDies, int choice)
    {
        (CampaignSetup setup, CampaignWorld world, Character parent, Character child) = Family();
        int parentId = parent.Id;
        int childId = child.Id;
        int here = parent.Region;
        int player = CampaignWorld.HeroPlayerId(parentId);
        int heirPlayer = CampaignWorld.HeroPlayerId(childId);
        parent.Silver = 200;
        world.Factions[parent.Faction].Silver = 5000;
        AddFamine(world, here);
        Relieve(world, parent.Faction, here);
        Assert.Equal(ChildhoodExample.Relief, Assert.Single(world.ChildhoodOf(childId)).Example);
        if (response != ChildhoodResponse.Unresolved)
        {
            Teach(world, parent.Faction, childId, 0, response);
        }

        world.Advance(new SimCommand[] { new ClaimHeroCommand
            { Tick = world.Tick, PlayerId = player, Sequence = 1, CharacterId = parentId } });
        int adulthood = child.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adulthood);
        world.PeopleDaily(adulthood);
        Assert.True(world.IsHero(parentId));
        Assert.False(world.IsHero(childId));
        world.Advance(new SimCommand[] { new NameSuccessorCommand
            { Tick = world.Tick, PlayerId = player, Sequence = 2, CharacterId = childId } });
        Assert.Equal(childId, world.NamedSuccessorOf(parentId));
        if (parentDies)
        {
            world.Die(parent, world.Day, CampaignEventKind.CharacterDied, parent.Faction);
        }
        else
        {
            world.Advance(new SimCommand[] { new RetireCommand { Tick = world.Tick, PlayerId = player, Sequence = 3 } });
        }
        Assert.True(world.IsHero(childId));
        Assert.False(world.IsHero(parentId));
        Assert.DoesNotContain(world.SagaLog, entry => world.SagaBeats[entry.Beat].Id.Name.StartsWith("zz_heirs_bowl"));

        world = Reload(world, setup);
        child = world.CharacterById(childId)!;
        child.Region = here;
        child.Silver = 200;
        AdvanceToDay(world, adulthood + 2);
        if (response == ChildhoodResponse.Unresolved)
        {
            Assert.DoesNotContain(world.SagaLog, entry => world.SagaBeats[entry.Beat].Id.Name.StartsWith("zz_heirs_bowl"));
            return;
        }

        string lesson = response == ChildhoodResponse.HearThem ? "heard" : "trusted";
        int opening = world.BeatIndex(ContentId.Parse($"core:saga/zz_heirs_bowl_01_{lesson}"));
        SagaEntry first = Assert.Single(world.SagaLog, entry => entry.Hero == childId && entry.Beat == opening);
        Assert.Equal(parentId, first.Subject);
        Assert.Equal(here, first.Region);
        int index = Enumerable.Range(0, world.SagaLog.Count).Single(i => world.SagaLog[i] == first);
        int silverBefore = child.Silver;
        int reputeBefore = world.ReputeIn(childId, here);
        int pietyBefore = world.PietyOf(child);
        world.Advance(new SimCommand[] { new ChooseSagaCommand
            { Tick = world.Tick, PlayerId = heirPlayer, Sequence = 4, Entry = index, Option = choice } });
        Assert.Equal(choice, world.SagaChosen(index));
        Assert.Equal(silverBefore - (choice == 0 ? 12 : 8), child.Silver);
        Assert.Equal(reputeBefore + (choice == 0 ? 7 : 0), world.ReputeIn(childId, here));
        Assert.Equal(pietyBefore + (choice == 1 ? 2 : 0), world.PietyOf(child));

        world = Reload(world, setup);
        child = world.CharacterById(childId)!;
        SagaVisit visit = Assert.Single(world.PromisedSagaVisits(childId), candidate => candidate.SourceEntry == index);
        Assert.Equal(here, visit.Region);
        Assert.Equal(first.Day + (choice == 0 ? 8 : 14), visit.EarliestDay);
        string result = choice == 0 ? "gate" : "ledger";
        string other = choice == 0 ? "ledger" : "gate";
        int outcome = world.BeatIndex(ContentId.Parse($"core:saga/zz_heirs_bowl_02_{lesson}_{result}"));
        int unchosen = world.BeatIndex(ContentId.Parse($"core:saga/zz_heirs_bowl_02_{lesson}_{other}"));
        AdvanceToDay(world, visit.EarliestDay - 1);
        Assert.DoesNotContain(world.SagaLog, entry => entry.Hero == childId && entry.Beat == outcome);
        child.Region = world.LinksOf(here).First(region => !world.IsSea(region));
        AdvanceToDay(world, visit.EarliestDay + 1);
        Assert.DoesNotContain(world.SagaLog, entry => entry.Hero == childId && entry.Beat == outcome);
        child.Region = here;
        AdvanceToDay(world, visit.EarliestDay + 3);
        Assert.Single(world.SagaLog, entry => entry.Hero == childId && entry.Beat == outcome);
        Assert.DoesNotContain(world.SagaLog, entry => entry.Hero == childId && entry.Beat == unchosen);
        Assert.DoesNotContain(world.PromisedSagaVisits(childId), candidate => candidate.SourceEntry == index);
    }

    private static (CampaignSetup Setup, CampaignWorld World, Character Parent, Character Child) Family(bool acrossContinents = false)
    {
        for (ulong seed = 1; seed <= 25; seed++)
        {
            CampaignSetup setup = acrossContinents
                ? CampaignSetup.FromScenario(Content.Value, ContentId.Parse("core:scenario/five_continents"), seed)
                : CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon);
            CampaignWorld world = CampaignWorld.Create(setup);
            for (int faction = 0; faction < world.Factions.Count; faction++)
            {
                Character parent = world.RulerOf(faction)!;
                Character? child = world.People.FirstOrDefault(p => p.IsAlive && (p.Father == parent.Id || p.Mother == parent.Id)
                    && world.ChildhoodStageOf(p) == 0);
                if (child is not null)
                {
                    parent.Region = world.CapitalOf(faction);
                    child.Region = parent.Region;
                    return (setup, world, parent, child);
                }
            }
        }

        throw new InvalidOperationException("No eligible household in the deterministic fixtures.");
    }

    private static void AddFamine(CampaignWorld world, int region)
    {
        List<Hardship> list = Assert.IsType<List<Hardship>>(world.Hardships);
        int famine = Enumerable.Range(0, world.HardshipList.Count).First(i => world.HardshipList[i].Id.Name == "famine");
        list.RemoveAll(h => h.Region == region);
        list.Add(new Hardship(famine, region, world.Day, world.Day + 50));
    }

    private static void Relieve(CampaignWorld world, int court, int region) =>
        world.Advance(new SimCommand[] { new ReliefCommand { Tick = world.Tick, PlayerId = court, Sequence = 0, Region = region } });

    private static void Teach(CampaignWorld world, int court, int child, int stage, ChildhoodResponse response) =>
        world.Advance(new SimCommand[] { new ChildhoodLessonCommand { Tick = world.Tick, PlayerId = court,
            Sequence = 0, Child = child, Stage = stage, Response = response } });

    private static void AdvanceToDay(CampaignWorld world, int day)
    {
        while (world.Day < day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static void AtDay(CampaignWorld world, int day) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, day * CampaignWorld.TicksPerDay);

    private static SimWriter Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer;
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        CampaignWorld restored = CampaignWorld.Create(setup);
        var reader = new SimReader(Save(world).WrittenMemory);
        restored.Load(reader);
        Assert.True(reader.EndOfData);
        var before = new StateHasher();
        var after = new StateHasher();
        world.WriteHash(before);
        restored.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());
        return restored;
    }
}
