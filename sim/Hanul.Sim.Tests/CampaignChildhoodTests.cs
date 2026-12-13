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
        Assert.Equal(child.BirthDay + CampaignWorld.SecondChildhoodAge * world.DaysPerYear,
            world.ChildhoodStageEndDay(child));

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
        AtDay(world, world.ChildhoodStageEndDay(child));
        Assert.Equal(child.BirthDay + Character.AdultAge * world.DaysPerYear, world.ChildhoodStageEndDay(child));
        AddFamine(world, seat);
        Relieve(world, court, seat);
        ChildhoodEpisode second = Assert.Single(world.ChildhoodOf(childId), episode => episode.Stage == 1);
        Assert.Equal(ChildhoodResponse.HearThem, world.PriorChildhoodLesson(second)?.Response);
        Assert.Equal(CampaignWorld.HearChildHours, world.ChildhoodLessonHours(second, parentId, ChildhoodResponse.HearThem));
        Assert.Equal(CampaignWorld.ResponsibilityHours, world.ChildhoodLessonHours(second, other.Id, ChildhoodResponse.GiveResponsibility));
        int followupHours = world.ChildhoodLessonHours(second, parentId, ChildhoodResponse.GiveResponsibility);
        Assert.Equal(CampaignWorld.ResponsibilityHours - 1, followupHours);
        int teachingTick = world.Tick;
        Teach(world, court, childId, 1, ChildhoodResponse.GiveResponsibility);
        Assert.Equal(teachingTick + followupHours * CampaignWorld.TicksPerHour, world.LifeOf(parentId)!.BusyUntil);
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

    [Theory]
    [InlineData(false, ChildhoodResponse.HearThem)]
    [InlineData(true, ChildhoodResponse.GiveResponsibility)]
    public void AChildCanLearnFromBothAccountsOfTheParentsPeace(bool continents, ChildhoodResponse response)
    {
        var (setup, world, parent, child) = Family(acrossContinents: continents);
        Character spouse = world.CharacterById(child.Father == parent.Id ? child.Mother : child.Father)!;
        int childId = child.Id, parentId = parent.Id;
        int town = parent.Region;
        parent.Spouse = spouse.Id;
        spouse.Spouse = parentId;
        spouse.Army = -1;
        spouse.TravelTo = -1;
        spouse.Region = world.LandRegions.First(region => region != town);
        parent.Silver = 40;
        world.SoulOf(parentId)!.Remember(new Memory(world.Day, MemoryKind.MarriedUnderHousePeace, spouse.Id, town, world.Day - 1));
        world.SoulOf(spouse.Id)!.Remember(new Memory(world.Day, MemoryKind.MarriedUnderHousePeace, parentId, town, world.Day - 1));

        int lessonDay = (Math.Max(7, child.BirthDay + 14 * world.DaysPerYear) + 6) / 7 * 7;
        RunChildhoodDay(world, lessonDay);
        ChildhoodEpisode ledger = Assert.Single(world.ChildhoodOf(childId));
        Assert.Equal(ChildhoodExample.HouseholdLedger, ledger.Example);

        spouse.Region = town;
        RunChildhoodDay(world, lessonDay + 7);
        ChildhoodEpisode lesson = Assert.Single(world.ChildhoodOf(childId));
        Assert.Equal((1, ChildhoodExample.HousePeace), (lesson.Stage, lesson.Example));

        world = Reload(world, setup);
        child = world.CharacterById(childId)!;
        parent = world.CharacterById(parentId)!;
        world.Advance([new ChildhoodLessonCommand
        {
            Tick = world.Tick, PlayerId = parent.Faction, Sequence = 0, Child = childId, Stage = 1,
            Response = response, ExpectedExample = ChildhoodExample.HouseholdLedger,
        }]);
        Assert.Equal(lesson, Assert.Single(world.ChildhoodOf(childId)));

        world.Advance([new ChildhoodLessonCommand
        {
            Tick = world.Tick, PlayerId = parent.Faction, Sequence = 1, Child = childId, Stage = 1,
            Response = response, ExpectedExample = ChildhoodExample.HousePeace,
        }]);
        Assert.Equal(response, Assert.Single(world.ChildhoodOf(childId)).Response);
        bool entrusted = response == ChildhoodResponse.GiveResponsibility;
        Assert.Equal(40 - (entrusted ? CampaignWorld.ResponsibilitySilver : 0), parent.Silver);

        world = Reload(world, setup);
        child = world.CharacterById(childId)!;
        int adultDay = child.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adultDay);
        world.PeopleDaily(adultDay);
        Assert.Contains(world.SoulOf(childId)!.Memories, memory => memory.Other == parentId
            && memory.Kind == (entrusted ? MemoryKind.ChildhoodTrusted : MemoryKind.ChildhoodHeard)
            && memory.Value == (int)ChildhoodExample.HousePeace);
        if (entrusted)
            Assert.Equal(6, world.LifeOf(childId)!.Practice[world.ChildhoodPracticeSkill(ChildhoodExample.HousePeace)]);
        parent = world.CharacterById(parentId)!;
        string reply = entrusted ? "m_childhood_house_peace_trusted" : "m_childhood_house_peace_heard";
        Assert.Equal(reply, FreeTalk.Answer(world, "past", child, parent)?.Reply.Id.Name);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.ChildhoodApplied && e.CharacterB == childId);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void TheHouseholdLedgerOffersAChoiceAndStillMattersAtAdulthood(bool autonomous, bool responsibility)
    {
        var (setup, world, parent, child) = Family(acrossContinents: autonomous);
        void CallDaily() => typeof(CampaignWorld).GetMethod("ChildhoodDaily", System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance)!.Invoke(world, new object[] { world.Day });
        if (autonomous)
        {
            int town = parent.Region;
            parent = world.People.First(p => p.IsAlive && p.Sex == Sex.Male && p.Post == CharacterPost.Courtier
                && p.IsAdultAt(world.Day, world.DaysPerYear) && p.HeldBy < 0 && p.Army < 0);
            Character mother = world.People.First(p => p.IsAlive && p.Sex == Sex.Female && p.Post == CharacterPost.Courtier
                && p.IsAdultAt(world.Day, world.DaysPerYear) && p.House != parent.House);
            parent.Region = town;
            mother.Region = world.LandRegions.First(region => region != town);
            child = (Character)typeof(CampaignWorld).GetMethod("NewChild", System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Instance)!.Invoke(world, new object[] { parent, mother, child.BirthDay, parent.Faction, town })!;
            typeof(CampaignWorld).GetMethod("EnsureSouls", System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Instance)!.Invoke(world, null);
            if (world.SoulOf(parent.Id) is { } soul)
            {
                soul.Facets[(int)Facet.Honor] = 40;
                soul.Facets[(int)Facet.Compassion] = -40;
            }
            parent.Raise(Ability.Governance, 100);
            parent.Raise(Ability.Wisdom, -100);
        }
        parent.Silver = 40;
        int childId = child.Id, parentId = parent.Id;
        int ledgerDay = Math.Max(7, child.BirthDay + 10 * world.DaysPerYear);
        ledgerDay = (ledgerDay + 6) / 7 * 7;
        AtDay(world, ledgerDay);
        child.TravelTo = parent.Region;
        CallDaily();
        Assert.Empty(world.ChildhoodOf(childId));
        child.TravelTo = -1;
        CallDaily();
        Assert.Equal(ChildhoodExample.HouseholdLedger, Assert.Single(world.ChildhoodOf(childId)).Example);
        Assert.Equal(ChildhoodResponse.Unresolved, Assert.Single(world.ChildhoodOf(childId)).Response);

        world = Reload(world, setup);
        parent = world.CharacterById(parentId)!;
        child = world.CharacterById(childId)!;
        AtDay(world, ledgerDay + 7);
        CallDaily();
        if (!autonomous)
        {
            Assert.Equal(ChildhoodResponse.Unresolved, Assert.Single(world.ChildhoodOf(childId)).Response);
            Teach(world, parent.Faction, childId, 0, ChildhoodResponse.HearThem);
        }
        ChildhoodEpisode lesson = Assert.Single(world.ChildhoodOf(childId));
        Assert.Equal(parentId, lesson.Teacher);
        Assert.Equal(responsibility ? ChildhoodResponse.GiveResponsibility : ChildhoodResponse.HearThem, lesson.Response);
        Assert.Equal(40 - (responsibility ? CampaignWorld.ResponsibilitySilver : 0), parent.Silver);
        CallDaily();
        Assert.Equal(lesson, Assert.Single(world.ChildhoodOf(childId)));

        world = Reload(world, setup);
        child = world.CharacterById(childId)!;
        int adultDay = child.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adultDay);
        world.PeopleDaily(adultDay);
        Assert.NotEqual(CharacterPost.Child, child.Post);
        Assert.Contains(world.SoulOf(childId)!.Memories, memory => memory.Other == parentId
            && memory.Kind == (responsibility ? MemoryKind.ChildhoodTrusted : MemoryKind.ChildhoodHeard)
            && memory.Value == (int)ChildhoodExample.HouseholdLedger);
        if (responsibility)
            Assert.Equal(6, world.LifeOf(childId)!.Practice[world.SkillIndex(ContentId.Parse("core:skill/trade"))]);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.ChildhoodApplied && e.CharacterB == childId);
    }

    [Theory]
    [InlineData(ChildhoodResponse.HearThem, false, false)]
    [InlineData(ChildhoodResponse.GiveResponsibility, true, false)]
    [InlineData(ChildhoodResponse.GiveResponsibility, false, true)]
    public void AFormerPupilCanPassTheParentsLessonToAYoungerSibling(
        ChildhoodResponse response, bool acrossContinents, bool npcReunion)
    {
        var (setup, world, parent, elder) = Family(acrossContinents);
        int town = parent.Region, court = parent.Faction;
        int parentId = parent.Id, elderId = elder.Id;
        parent.Silver = 100;
        world.Factions[court].Silver = 5000;
        AddFamine(world, town);
        Relieve(world, court, town);
        ChildhoodEpisode elderLesson = Assert.Single(world.ChildhoodOf(elderId));
        Teach(world, court, elderId, elderLesson.Stage, response);
        Assert.Equal(parentId, Assert.Single(world.ChildhoodOf(elderId)).Teacher);

        int adulthood = elder.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adulthood);
        world.PeopleDaily(adulthood);
        Assert.NotEqual(CharacterPost.Child, elder.Post);
        parent.Region = elder.Region = town;
        Character father = world.CharacterById(elder.Father)!;
        Character mother = world.CharacterById(elder.Mother)!;
        var younger = (Character)typeof(CampaignWorld).GetMethod("NewChild", System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance)!.Invoke(world,
            new object[] { father, mother, world.Day - 9 * world.DaysPerYear, court, town })!;
        typeof(CampaignWorld).GetMethod("EnsureSouls", System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance)!.Invoke(world, null);
        int youngerId = younger.Id;
        AddFamine(world, town);
        Relieve(world, court, town);
        var lesson = Assert.Single(world.ChildhoodOf(youngerId));
        elder.Silver = 50;
        younger.ChangeRelation(elderId, 20 - younger.RelationWith(elderId));
        elder.ChangeRelation(youngerId, 20 - elder.RelationWith(youngerId));
        elder.ChangeRelation(parentId, 20 - elder.RelationWith(parentId));
        var sibling = Assert.Single(world.SiblingChildhoodLessons(parent, lesson), offer => offer.Teacher == elderId);
        Assert.Equal((elderLesson.Stage, response), (sibling.SourceStage, sibling.Response));
        int purse = parent.Silver;
        int theirBond = younger.RelationWith(elderId);
        int parentBond = younger.RelationWith(parentId);

        var request = new ChildhoodLessonCommand
        {
            Tick = world.Tick, PlayerId = court, Sequence = 0, Child = youngerId, Stage = lesson.Stage,
            Response = response, SiblingLesson = sibling,
        };
        elder.Region = world.LandRegions.First(region => region != town);
        world.Advance([request]);
        Assert.Equal(ChildhoodResponse.Unresolved, Assert.Single(world.ChildhoodOf(youngerId)).Response);
        elder.Region = town;
        world.Advance([request with { Tick = world.Tick }]);
        var taught = Assert.Single(world.ChildhoodOf(youngerId));
        Assert.Equal((elderId, response), (taught.Teacher, taught.Response));
        Assert.Equal(purse, parent.Silver);
        Assert.Equal(parentBond, younger.RelationWith(parentId));
        Assert.Equal(theirBond + (response == ChildhoodResponse.HearThem ? 8 : 3), younger.RelationWith(elderId));
        Assert.False(world.IsBusy(parent));
        Assert.True(world.IsBusy(elder));
        Assert.Equal(50 - (response == ChildhoodResponse.GiveResponsibility ? CampaignWorld.ResponsibilitySilver : 0), elder.Silver);
        Assert.Empty(world.SiblingChildhoodLessons(parent, lesson));

        world = Reload(world, setup);
        younger = world.CharacterById(youngerId)!;
        elder = world.CharacterById(elderId)!;
        Assert.Equal(taught, Assert.Single(world.ChildhoodOf(youngerId)));
        AtDay(world, younger.BirthDay + Character.AdultAge * world.DaysPerYear);
        world.PeopleDaily(world.Day);
        var memoryKind = response == ChildhoodResponse.HearThem ? MemoryKind.ChildhoodHeard : MemoryKind.ChildhoodTrusted;
        Assert.Contains(world.SoulOf(youngerId)!.Memories, memory => memory.Kind == memoryKind && memory.Other == elderId);
        string replyId = response == ChildhoodResponse.HearThem ? "m_childhood_heard" : "m_childhood_trusted";
        var reply = world.Content.Replies.First(item => item.Id.Name == replyId);
        Assert.True(Replies.Fits(world, reply, "chat", true, younger, elder));
        Assert.False(Replies.Fits(world, reply, "chat", true, younger, world.CharacterById(parentId)!));
        Assert.Contains(world.Events, entry => entry.Kind == CampaignEventKind.ChildhoodApplied
            && entry.CharacterA == elder.Id && entry.CharacterB == youngerId);

        AtDay(world, world.Day + 30);
        elder.Region = younger.Region = town;
        elder.TravelTo = younger.TravelTo = -1;
        elder.ChangeRelation(younger.Id, 24 - elder.RelationWith(younger.Id));
        younger.ChangeRelation(elder.Id, 23 - younger.RelationWith(elder.Id));
        Assert.Equal(SiblingReunionChoice.None, world.SharedSiblingLesson(elder, younger)?.Reunion);
        Assert.True(world.CanRevisitSiblingLesson(younger, elder));
        SiblingReunionChoice expected = response == ChildhoodResponse.GiveResponsibility
            ? SiblingReunionChoice.WorkTogether : SiblingReunionChoice.Remember;
        younger.Set(Ability.Governance, Character.MaxAbility - 5);
        int governance = younger.Governance + (expected == SiblingReunionChoice.WorkTogether ? CampaignWorld.SiblingWorkGovernance : 0);
        int elderGovernance = elder.Governance;
        if (npcReunion)
        {
            world.Meet(elder, younger, town, forced: false);
        }
        else
        {
            int player = CampaignWorld.HeroPlayerId(youngerId);
            world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = youngerId }]);
            // A stranded family visit can gain a charted approach through a nearby road.
            {
                younger.Post = CharacterPost.Drifter;
                younger.Faction = -1;
                int destination = world.LinksOf(town).First(next => !world.IsSea(next) && world.IsRoad(town, next)
                    && world.ForecastPinnedRoad(younger, [next], 0, world.Tick + CampaignWorld.TicksPerHour * CampaignWorld.AskSiblingRoadHours) is not null);
                elder.Region = destination;
                Explorer explorer = world.ExplorerOf(youngerId)!;
                explorer.Regions[destination] = RegionKnowledge.Unknown;
                Assert.Empty(world.RoadItineraries(younger, destination));
                Assert.Equal(new[] { destination }, world.SiblingRoadDirections(younger, elder, destination));
                Assert.Equal(RegionKnowledge.Unknown, explorer.Regions[destination]);

                Ask(town);
                Assert.Equal(RegionKnowledge.Unknown, explorer.Regions[destination]);
                Ask(destination);
                Assert.Equal(RegionKnowledge.Known, explorer.Regions[destination]);
                Assert.True(world.IsBusy(younger));
                Assert.NotEmpty(world.RoadItineraries(younger, destination));
                Assert.Equal(SiblingReunionChoice.None, world.SharedSiblingLesson(younger, elder)?.Reunion);
                Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SiblingRoadDirections
                    && e.CharacterA == youngerId && e.CharacterB == elderId && e.Value == destination && e.Amount == 1);
                Assert.Equal(RegionKnowledge.Known, Reload(world, setup).ExplorerOf(youngerId)!.Regions[destination]);
                world.LifeOrNew(younger).BusyUntil = world.Tick;

                void Ask(int expectedTown) => world.Advance([new AskSiblingRoadCommand
                {
                    Tick = world.Tick, PlayerId = player, Sequence = 0, Sibling = elderId, Destination = expectedTown,
                }]);
            }
            elder.Region = world.LandRegions.First(region => region != town);
            Revisit(expected);
            Assert.Equal(SiblingReunionChoice.None, world.SharedSiblingLesson(younger, elder)?.Reunion);
            elder.Region = town;
            younger.ChangeRelation(elder.Id, -younger.RelationWith(elder.Id));
            Revisit(SiblingReunionChoice.WorkTogether);
            Assert.Equal(SiblingReunionChoice.None, world.SharedSiblingLesson(younger, elder)?.Reunion);
            younger.ChangeRelation(elder.Id, 23 - younger.RelationWith(elder.Id));
            int prestige = world.HouseOf(younger)!.Prestige;
            Revisit(expected);
            int change = expected == SiblingReunionChoice.WorkTogether ? 2 : 6;
            Assert.Equal(23 + change, younger.RelationWith(elder.Id));
            Assert.Equal(24 + change, elder.RelationWith(younger.Id));
            Assert.Equal(prestige + (expected == SiblingReunionChoice.WorkTogether ? 1 : 0), world.HouseOf(younger)!.Prestige);

            void Revisit(SiblingReunionChoice choice) => world.Advance([new RevisitSiblingLessonCommand
            {
                Tick = world.Tick, PlayerId = player, Sequence = 0, Sibling = elderId, Choice = choice,
            }]);
        }

        Assert.Equal(governance, younger.Governance);
        Assert.Equal(elderGovernance, elder.Governance);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SiblingLessonReunion
            && e.CharacterA == elderId && e.CharacterB == youngerId && e.Amount == (int)expected);
        world = Reload(world, setup);
        younger = world.CharacterById(youngerId)!;
        elder = world.CharacterById(elderId)!;
        AtDay(world, world.Day + 30);
        Assert.Equal(expected, world.SharedSiblingLesson(younger, elder)?.Reunion);
        Assert.Equal(governance, younger.Governance);
        Assert.False(world.CanRevisitSiblingLesson(younger, elder));
    }

    [Theory]
    [InlineData(ChildhoodExample.Smithing, "smithing")]
    [InlineData(ChildhoodExample.WaterJourney, "letters")]
    [InlineData(ChildhoodExample.HouseholdLedger, "trade")]
    public void SharedWorkAfterARoadsideReunionPractisesTheLearnersSkillOnce(ChildhoodExample example, string skillName)
    {
        var (setup, world, father, _, elder, younger) = FamilyWithGrownSibling(acrossContinents: true);
        int learner = younger.Id;
        int teacher = elder.Id;
        AtDay(world, younger.BirthDay + Character.AdultAge * world.DaysPerYear);
        world.PeopleDaily(world.Day);
        AtDay(world, world.Day + 30);
        younger.House = world.Houses[0].Id;
        elder.Region = younger.Region;
        elder.TravelTo = younger.TravelTo = -1;
        elder.ChangeRelation(learner, 30 - elder.RelationWith(learner));
        younger.ChangeRelation(teacher, 30 - younger.RelationWith(teacher));
        var episodes = (List<ChildhoodEpisode>)typeof(CampaignWorld).GetField("_childhood",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(world)!;
        episodes.Add(new ChildhoodEpisode(learner, father.Id, younger.Region, world.Day - 180, 1, example,
            ChildhoodResponse.GiveResponsibility, Teacher: teacher, Reunion: SiblingReunionChoice.RememberOnRoad));

        // The hero can be either sibling. Only the sibling who received the lesson gains practice.
        int player = CampaignWorld.HeroPlayerId(teacher);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = teacher }]);
        int skill = world.SkillIndex(ContentId.Parse("core:skill/" + skillName));
        Assert.True(skill >= 0);
        int practiceBefore = world.LifeOrNew(younger).Practice[skill];
        int elderBefore = world.LifeOrNew(elder).Practice[skill];
        var command = new RevisitSiblingLessonCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Sibling = learner, Choice = SiblingReunionChoice.WorkTogether,
        };
        Assert.True(world.IsHero(teacher));
        Assert.True(world.HasTown(younger.Region));
        Assert.NotEqual(CharacterPost.Child, younger.Post);
        Assert.True(world.CanRevisitSiblingLesson(elder, younger));
        world.Advance([command]);
        Assert.Equal(SiblingReunionChoice.WorkTogether, world.SharedSiblingLesson(elder, younger)?.Reunion);
        Assert.Equal(practiceBefore + CampaignWorld.SiblingWorkPractice, world.LifeOf(learner)!.Practice[skill]);
        Assert.Equal(elderBefore, world.LifeOf(teacher)!.Practice[skill]);

        world = Reload(world, setup);
        AtDay(world, world.Day + 1);
        world.Advance([command with { Tick = world.Tick, Sequence = 2 }]);
        Assert.Equal(practiceBefore + CampaignWorld.SiblingWorkPractice, world.LifeOf(learner)!.Practice[skill]);
        Assert.False(world.CanRevisitSiblingLesson(world.CharacterById(teacher)!, world.CharacterById(learner)!));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AdultSiblingsCanContinueTwoDifferentChildhoodLessons(bool acrossContinents, bool autonomous)
    {
        var (setup, world, father, _, elder, younger) = FamilyWithGrownSibling(acrossContinents);
        int town = younger.Region, learner = younger.Id, teacher = elder.Id;
        AtDay(world, younger.BirthDay + Character.AdultAge * world.DaysPerYear);
        world.PeopleDaily(world.Day);
        AtDay(world, world.Day + 30);
        younger.House = world.Houses[0].Id;
        elder.Region = younger.Region = town;
        elder.TravelTo = younger.TravelTo = -1;
        elder.ChangeRelation(learner, 30 - elder.RelationWith(learner));
        younger.ChangeRelation(teacher, 30 - younger.RelationWith(teacher));
        younger.Stress = 24;
        var lessons = (List<ChildhoodEpisode>)typeof(CampaignWorld).GetField("_childhood",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(world)!;
        var listening = new ChildhoodEpisode(learner, father.Id, town, world.Day - 720, 0, ChildhoodExample.Relief,
            ChildhoodResponse.HearThem, Teacher: teacher, Reunion: SiblingReunionChoice.Remember);
        var smithing = new ChildhoodEpisode(learner, father.Id, town, world.Day - 180, 1, ChildhoodExample.Smithing,
            ChildhoodResponse.GiveResponsibility, Teacher: teacher);
        lessons.Add(listening);
        lessons.Add(smithing);
        int skill = world.SkillIndex(ContentId.Parse("core:skill/smithing"));
        int practice = world.LifeOrNew(younger).Practice[skill];
        int player = CampaignWorld.HeroPlayerId(learner);

        Assert.Equal(new[] { smithing, listening }, world.RevisitableSiblingLessons(younger, elder));
        if (autonomous)
        {
            typeof(CampaignWorld).GetMethod("EnsureSouls",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(world, null);
            world.Meet(elder, younger, town, forced: false);
            Assert.Equal(listening with { Reunion = SiblingReunionChoice.SeekCounsel }, world.ChildhoodOf(learner).First());
            Assert.Equal(smithing, world.PendingSiblingLesson(younger, elder));
            AtDay(world, world.Day + 2);
            world.Meet(elder, younger, town, forced: false);
        }
        else
        {
            world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = learner }]);
            Revisit(smithing, SiblingReunionChoice.Remember);
            AtDay(world, world.Day + 1);
            Revisit(smithing, SiblingReunionChoice.WorkTogether);
            Assert.Equal(practice, world.LifeOf(learner)!.Practice[skill]);
            Revisit(smithing with { Reunion = SiblingReunionChoice.Remember }, SiblingReunionChoice.WorkTogether);
            Assert.Equal(listening, world.PendingSiblingLesson(younger, elder));
            AtDay(world, world.Day + 1);
            Revisit(listening, SiblingReunionChoice.SeekCounsel);
        }
        Assert.Equal(practice + CampaignWorld.SiblingWorkPractice, world.LifeOf(learner)!.Practice[skill]);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SiblingLessonReunion
            && e.CharacterB == learner && e.Amount == (int)SiblingReunionChoice.SeekCounsel);
        world = Reload(world, setup);
        younger = world.CharacterById(learner)!;
        elder = world.CharacterById(teacher)!;
        AtDay(world, world.Day + 1);
        Assert.Equal(new[] { SiblingReunionChoice.SeekCounsel, SiblingReunionChoice.WorkTogether },
            world.ChildhoodOf(learner).Select(lesson => lesson.Reunion));
        Assert.Null(world.PendingSiblingLesson(younger, elder));
        Assert.Empty(world.RevisitableSiblingLessons(younger, elder));

        void Revisit(ChildhoodEpisode lesson, SiblingReunionChoice choice) => world.Advance([new RevisitSiblingLessonCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = world.Tick, Sibling = teacher, Choice = choice, ExpectedLesson = lesson,
        }]);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void AdultSiblingsFillAnAutonomousHouseholdsGapAfterParentsHaveTimeToReturn(
        bool acrossContinents, bool parentReturns, bool claimParent)
    {
        var (setup, world, father, mother, elder, younger) = FamilyWithGrownSibling(acrossContinents);
        int town = younger.Region;
        int away = world.LandRegions.First(region => region != town);
        int start = ((world.Day + 6) / 7) * 7;
        RunChildhoodDay(world, start);
        var lesson = Assert.Single(world.ChildhoodOf(younger.Id));
        Assert.Equal(ChildhoodResponse.Unresolved, lesson.Response);

        if (claimParent)
        {
            world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(father.Id),
                Sequence = 0, CharacterId = father.Id }]);
            Assert.True(world.IsHero(father.Id));
        }

        father.Region = mother.Region = away;
        RunChildhoodDay(world, start + 7);
        Assert.Equal(ChildhoodResponse.Unresolved, Assert.Single(world.ChildhoodOf(younger.Id)).Response);
        if (parentReturns)
            mother.Region = town;
        world = Reload(world, setup);
        father = world.CharacterById(father.Id)!;
        mother = world.CharacterById(mother.Id)!;
        elder = world.CharacterById(elder.Id)!;
        younger = world.CharacterById(younger.Id)!;
        RunChildhoodDay(world, start + 14);

        var outcome = Assert.Single(world.ChildhoodOf(younger.Id));
        if (claimParent)
        {
            Assert.Equal(ChildhoodResponse.Unresolved, outcome.Response);
            return;
        }

        Assert.Equal(parentReturns ? mother.Id : elder.Id, outcome.Teacher);
        Assert.Equal(ChildhoodResponse.HearThem, outcome.Response);
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.ChildhoodDiscussed
            && item.CharacterA == outcome.Teacher && item.CharacterB == younger.Id);
        RunChildhoodDay(world, start + 21);
        Assert.Equal(outcome, Assert.Single(world.ChildhoodOf(younger.Id)));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void AListeningLessonCanHelpAdultSiblingsUnderStressAfterTheyHaveReunited(bool acrossContinents, bool bothStressed)
    {
        var (setup, world, father, mother, elder, younger) = FamilyWithGrownSibling(acrossContinents);
        int town = younger.Region, elderId = elder.Id, youngerId = younger.Id;
        int away = world.LandRegions.First(region => region != town);
        int start = ((world.Day + 6) / 7) * 7;
        RunChildhoodDay(world, start);
        father.Region = mother.Region = away;
        RunChildhoodDay(world, start + 14);

        var taught = Assert.IsType<ChildhoodEpisode>(world.SharedSiblingLesson(younger, elder));
        Assert.Equal(ChildhoodResponse.HearThem, taught.Response);
        Assert.False(world.CanRevisitSiblingLesson(younger, elder));

        int adulthood = younger.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adulthood);
        world.PeopleDaily(adulthood);
        elder.Region = younger.Region = town;
        elder.TravelTo = younger.TravelTo = -1;
        AtDay(world, adulthood + 2);
        int player = CampaignWorld.HeroPlayerId(youngerId);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = youngerId }]);
        elder.ChangeRelation(youngerId, 20 - elder.RelationWith(youngerId));
        younger.ChangeRelation(elderId, 20 - younger.RelationWith(elderId));
        elder.Stress = younger.Stress = 0;

        Revisit(SiblingReunionChoice.SeekCounsel);
        Assert.Equal(SiblingReunionChoice.None, world.SharedSiblingLesson(younger, elder)?.Reunion);
        Revisit(SiblingReunionChoice.Remember);
        Assert.Equal(SiblingReunionChoice.Remember, world.SharedSiblingLesson(younger, elder)?.Reunion);
        Assert.False(world.CanRevisitSiblingLesson(younger, elder));

        AtDay(world, world.Day + 1);
        elder.Stress = bothStressed ? 18 : 7;
        younger.Stress = 22;
        elder.ChangeRelation(youngerId, -elder.RelationWith(youngerId));
        Assert.False(world.CanRevisitSiblingLesson(younger, elder));
        elder.ChangeRelation(youngerId, 20);
        Assert.True(world.CanRevisitSiblingLesson(younger, elder));
        world = Reload(world, setup);
        younger = world.CharacterById(youngerId)!;
        elder = world.CharacterById(elderId)!;
        int youngerRegard = younger.RelationWith(elderId), elderRegard = elder.RelationWith(youngerId);
        int prestige = world.HouseOf(younger)!.Prestige;

        elder.Region = away;
        Revisit(SiblingReunionChoice.SeekCounsel);
        Assert.Equal(22, younger.Stress);
        elder.Region = town;
        Revisit(SiblingReunionChoice.SeekCounsel);
        Assert.Equal(14, younger.Stress);
        Assert.Equal(bothStressed ? 10 : 7, elder.Stress);
        Assert.Equal(youngerRegard + CampaignWorld.SiblingCounselRegard, younger.RelationWith(elderId));
        Assert.Equal(elderRegard + CampaignWorld.SiblingCounselRegard, elder.RelationWith(youngerId));
        Assert.Equal(prestige, world.HouseOf(younger)!.Prestige);
        Assert.True(world.IsBusy(younger));
        Assert.True(world.IsBusy(elder));

        world = Reload(world, setup);
        younger = world.CharacterById(youngerId)!;
        elder = world.CharacterById(elderId)!;
        AtDay(world, world.Day + 1);
        Assert.Equal(SiblingReunionChoice.SeekCounsel, world.SharedSiblingLesson(younger, elder)?.Reunion);
        Assert.False(world.CanRevisitSiblingLesson(younger, elder));
        Revisit(SiblingReunionChoice.SeekCounsel);
        Assert.Equal(14, younger.Stress);

        void Revisit(SiblingReunionChoice choice) => world.Advance([new RevisitSiblingLessonCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, Sibling = elderId, Choice = choice,
        }]);
    }

    [Theory]
    [InlineData(false, false, 0)]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 0)]
    public void ATrustedAdultSiblingCanStartTheFirstLedgerLessonWhenParentsLiveElsewhere(
        bool acrossContinents, bool parentReturns, int stage)
    {
        int normalAge = (stage == 0 ? CampaignWorld.FirstChildhoodAge : CampaignWorld.SecondChildhoodAge) + 2;
        var (setup, world, father, mother, elder, younger) = FamilyWithGrownSibling(acrossContinents, normalAge);
        int town = younger.Region;
        int away = world.LandRegions.First(region => region != town);
        father.Region = mother.Region = away;
        int normalStart = ((world.Day + 6) / 7) * 7;

        RunChildhoodDay(world, normalStart);
        Assert.Empty(world.ChildhoodOf(younger.Id));
        int olderAge = ((younger.BirthDay + (normalAge + 1) * world.DaysPerYear + 6) / 7) * 7;
        younger.ChangeRelation(elder.Id, -younger.RelationWith(elder.Id));
        RunChildhoodDay(world, olderAge);
        Assert.Empty(world.ChildhoodOf(younger.Id));

        younger.ChangeRelation(elder.Id, 25);
        if (parentReturns)
            mother.Region = town;
        int relation = younger.RelationWith(elder.Id);
        RunChildhoodDay(world, olderAge + 7);
        var lesson = Assert.Single(world.ChildhoodOf(younger.Id));
        Assert.Equal((stage, ChildhoodExample.HouseholdLedger, town), (lesson.Stage, lesson.Example, lesson.Region));
        if (parentReturns)
        {
            Assert.Equal(mother.Id, lesson.Witness);
            Assert.Equal(ChildhoodResponse.Unresolved, lesson.Response);
            return;
        }

        Assert.Equal((elder.Id, elder.Id, ChildhoodResponse.HearThem), (lesson.Witness, lesson.Teacher, lesson.Response));
        Assert.Equal(relation + 8, younger.RelationWith(elder.Id));
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.ChildhoodDiscussed
            && item.CharacterA == elder.Id && item.CharacterB == younger.Id);
        Assert.DoesNotContain(world.Events, item => item.Kind == CampaignEventKind.ChildhoodWitnessed && item.CharacterB == younger.Id);

        world = Reload(world, setup);
        Assert.Equal(lesson, Assert.Single(world.ChildhoodOf(younger.Id)));
        RunChildhoodDay(world, olderAge + 14);
        Assert.Equal(lesson, Assert.Single(world.ChildhoodOf(younger.Id)));
    }

    [Fact]
    public void AnUnansweredHouseholdLedgerCanGiveWayToARealEvent()
    {
        var (_, world, parent, child) = Family();
        int lessonDay = (Math.Max(7, child.BirthDay + 10 * world.DaysPerYear) + 6) / 7 * 7;
        AtDay(world, lessonDay);
        typeof(CampaignWorld).GetMethod("ChildhoodDaily", System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance)!.Invoke(world, new object[] { world.Day });
        Assert.Equal(ChildhoodExample.HouseholdLedger, Assert.Single(world.ChildhoodOf(child.Id)).Example);
        world.Factions[parent.Faction].Silver = 5000;
        AddFamine(world, parent.Region);
        Relieve(world, parent.Faction, parent.Region);
        Assert.Equal(ChildhoodExample.Relief, Assert.Single(world.ChildhoodOf(child.Id)).Example);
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

    [Theory]
    [InlineData(ChildhoodResponse.HearThem, 0)]
    [InlineData(ChildhoodResponse.HearThem, 1)]
    [InlineData(ChildhoodResponse.GiveResponsibility, 0)]
    [InlineData(ChildhoodResponse.GiveResponsibility, 1)]
    public void AChildAtTheSmithyLearnsFromRealWorkAndCanCarryTheTradeIntoAdulthood(ChildhoodResponse response, int choice)
    {
        (CampaignSetup setup, CampaignWorld world, Character parent, Character child) = Family();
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
        Teach(world, parent.Faction, child.Id, 0, response);
        Assert.Equal(response, Assert.Single(world.ChildhoodOf(child.Id)).Response);
        int smithing = world.SkillIndex(ContentId.Parse("core:skill/smithing"));
        int before = world.SkillLevel(child.Id, smithing);
        int adult = child.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adult);
        world.PeopleDaily(adult);
        if (response == ChildhoodResponse.GiveResponsibility)
        {
            Assert.True(world.SkillLevel(child.Id, smithing) > before);
        }

        VerifyHeirAtSmithy(world, setup, parent, child, episode.Region, response, choice, smithing);
    }

    private static void VerifyHeirAtSmithy(CampaignWorld world, CampaignSetup setup, Character parent, Character child, int smithy,
        ChildhoodResponse response, int choice, int smithing)
    {
        int heir = child.Id;
        int teacher = parent.Id;
        int teacherPlayer = CampaignWorld.HeroPlayerId(teacher);
        int player = CampaignWorld.HeroPlayerId(heir);
        int nearby = world.LinksOf(smithy).First(region => !world.IsSea(region));
        child.Region = nearby;
        child.Army = -1;
        child.Faction = -1;
        child.Post = CharacterPost.Drifter;
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = teacherPlayer, Sequence = 0, CharacterId = teacher },
            new NameSuccessorCommand { Tick = world.Tick, PlayerId = teacherPlayer, Sequence = 1, CharacterId = heir },
            new RetireCommand { Tick = world.Tick, PlayerId = teacherPlayer, Sequence = 2 },
        });
        Assert.True(world.IsHero(heir));
        Assert.Equal(2, world.GenerationOf(heir));
        string branch = response == ChildhoodResponse.HearThem ? "heard" : "trusted";
        string opening = "01_" + branch;
        AdvanceToDay(world, world.Day + 2);
        Assert.Equal(-1, Entry(opening));
        world = Reload(world, setup);
        child = world.CharacterById(heir)!;
        CampaignTestTravel.RideTo(world, child, smithy);
        AdvanceToDay(world, world.Day + 2);
        int question = Entry(opening);
        Assert.True(question >= 0);
        Choose(world, player, question, choice);
        Assert.Equal(teacher, world.SagaLog[question].Subject);
        ContentId craft = ContentId.Parse("core:activity/zz_heirs_smithy_" + branch);
        ActivityDef activity = world.ActivityList.Single(item => item.Id == craft);
        string outcome = "02_" + branch + (choice == 0 ? "_work" : "_later");
        int date = world.SagaLog[question].Day + (choice == 1 ? 7 : branch == "heard" ? 3 : 4);
        SagaVisit visit = Assert.Single(world.PromisedSagaVisits(heir), item => item.SourceEntry == question);
        Assert.Equal(smithy, visit.Region);
        Assert.Equal(date, visit.EarliestDay);
        Assert.Equal(choice == 0 ? craft : (ContentId?)null, visit.Activity);
        Assert.Equal("storyActivity", world.ActivityObstacle(child, activity));

        CampaignTestTravel.RideTo(world, child, nearby);
        AdvanceToDay(world, Math.Max(world.Day, date + 1));
        Assert.Equal(-1, Entry(outcome));
        Assert.Equal("storyActivity", world.ActivityObstacle(child, activity));
        world = Reload(world, setup);
        child = world.CharacterById(heir)!;
        CampaignTestTravel.RideTo(world, child, smithy);
        AdvanceToDay(world, world.Day + 2);
        if (choice == 0)
        {
            Assert.Equal(-1, Entry(outcome));
            WaitUntilFree();
            child.Silver = activity.Cost - 1;
            Assert.Equal("silver", world.ActivityObstacle(child, activity));
            child.Silver = 100;
            child.Raise(Ability.Valour, 100);
            int practiceBefore = world.LifeOf(heir)!.Practice[smithing];
            int reputation = world.ReputeHere(child);
            for (int retry = 0; retry < 4 && Entry(outcome) < 0; retry++)
            {
                Assert.Null(world.ActivityObstacle(child, activity));
                int before = child.Silver;
                world.Advance(new SimCommand[] { new DoActivityCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Activity = craft } });
                Assert.Equal(before - activity.Cost, child.Silver);
                Assert.True(world.IsBusy(child));
                if (Entry(outcome) < 0)
                {
                    WaitUntilFree();
                }
            }

            Assert.True(world.LifeOf(heir)!.Practice[smithing] >= practiceBefore + 4);
            Assert.Equal(reputation + (branch == "heard" ? 4 : 5), world.ReputeHere(child));
        }

        Assert.True(Entry(outcome) >= 0);
        Assert.DoesNotContain(world.PromisedSagaVisits(heir), item => item.SourceEntry == question);
        Assert.Equal("storyActivity", world.ActivityObstacle(child, activity));
        AgeRecord age = WorldLegacy.Record(world, "smithy-heir", "core:scenario/border_war", heir,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Story(outcome), Assert.Single(age.Decisions, item => item.Beat == Story(opening)).EchoBeat);

        VerifyWorkshopWaterway(world, setup, heir, workedAtSmithy: choice == 0);

        int Entry(string stage)
        {
            int beat = world.BeatIndex(Story(stage));
            return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
                world.SagaLog[index].Hero == heir && world.SagaLog[index].Beat == beat, -1);
        }

        void WaitUntilFree()
        {
            int end = world.Tick + world.BusyHoursLeft(child) * CampaignWorld.TicksPerHour;
            while (world.Tick < end && world.IsBusy(child))
            {
                world.Advance(Array.Empty<SimCommand>());
            }
        }

        static ContentId Story(string stage) => ContentId.Parse("core:saga/zz_heirs_smithy_" + stage);
    }

    private static void VerifyWorkshopWaterway(CampaignWorld world, CampaignSetup setup, int heir, bool workedAtSmithy)
    {
        int player = CampaignWorld.HeroPlayerId(heir);
        int capital = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int pass = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        int village = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        Character witness = world.CharacterById(heir)!;
        // The funeral and evidence are covered by CampaignTwoBellsTests. Start here with the sealed testimony in hand.
        witness.Region = village;
        AdvanceToDay(world, world.Day + 2);
        int funeral = RestorationEntry(world, heir, "01_funeral");
        Assert.True(funeral >= 0);
        Choose(world, player, funeral, 1);
        AtDay(world, world.SagaLog[funeral].Day + 19);
        AdvanceToDay(world, world.Day + 1);
        Assert.True(RestorationEntry(world, heir, "02_sealed_names") >= 0);
        world.TeachLore(-1, heir, world.LoreIndex(ContentId.Parse("core:lore/zz_two_bells_sealed_evidence")), village);

        witness.Region = capital;
        AtDay(world, world.SagaLog[funeral].Day + 37);
        AdvanceToDay(world, world.Day + 1);
        int restoration = RestorationEntry(world, heir, "04_restoration");
        Assert.True(restoration >= 0);
        Choose(world, player, restoration, 1);
        int sponsor = world.SagaLog[restoration].Court;
        BuildingDef project = world.BuildingList.Single(item => item.Wonder && item.Culture == world.Factions[sponsor].Culture);
        int building = Enumerable.Range(0, world.BuildingList.Count).Single(i => world.BuildingList[i].Id == project.Id);
        int doctrine = world.DoctrineIndexOf(project.Doctrine!.Value);
        world.RealmOfFaction(sponsor).Known[doctrine] = true;
        world.RealmOfFaction(sponsor).Doctrines.Add(doctrine);
        world.RealmOf(capital).Buildings.Clear();
        world.RealmOf(capital).Development = 10;
        world.Factions[sponsor].Silver = 50_000;
        world.Advance(new SimCommand[] { new BuildCommand
        {
            Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = capital, Building = project.Id,
        } });
        Assert.Equal(building, world.RealmOf(capital).Project);
        Assert.Equal(-1, Entry(world, "01_stop"));
        Assert.True(world.CanHurry(sponsor, capital));
        world.Advance(new SimCommand[] { new HurryBuildCommand
        {
            Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = capital,
        } });
        AdvanceToDay(world, world.Day + 3);
        Assert.Contains(building, world.RealmOf(capital).Buildings);
        Assert.Equal(workedAtSmithy, Entry(world, "01_stop") >= 0);

        int shortage = world.HardshipList.ToList().FindIndex(item => item.Id.Name == "zzz_workshop_spillway_closed");
        int hearing = Entry(world, "02_key");
        if (!workedAtSmithy)
        {
            Assert.Equal(-1, hearing);
            Assert.DoesNotContain(world.Hardships, item => item.Def == shortage);
            return;
        }

        Assert.True(hearing >= 0);
        Assert.Equal(sponsor, world.SagaLog[hearing].Court);
        Hardship original = Assert.Single(world.Hardships, item => item.Def == shortage && item.Region == capital);
        Assert.Equal(18, original.Until - original.Since);
        Assert.True(world.HardshipPrices(capital) >= 112);
        int famine = world.HardshipList.ToList().FindIndex(item => item.Id.Name == "famine");
        var hardships = Assert.IsType<List<Hardship>>(world.Hardships);
        hardships.RemoveAll(item => item.Def == famine && item.Region == capital);
        var unrelated = new Hardship(famine, capital, world.Day, world.Day + 50);
        hardships.Add(unrelated);
        ContentId work = ContentId.Parse("core:activity/zzz_workshop_spillway_refit");
        ActivityDef repair = world.ActivityList.Single(item => item.Id == work);
        string[] endings = ["04_shared", "04_court", "04_wait"];
        for (int answer = 0; answer < endings.Length; answer++)
        {
            CampaignWorld path = Reload(world, setup);
            Character hero = path.CharacterById(heir)!;
            Assert.Equal("storyActivity", path.ActivityObstacle(hero, repair));
            path.Factions[sponsor].Silver = 31;
            Assert.Equal("silver", path.SagaChoiceObstacle(path.SagaLog[hearing], path.SagaBeats[path.SagaLog[hearing].Beat].Options[1]));
            path.Factions[sponsor].Silver = 100;
            Choose(path, player, hearing, answer);
            Assert.Equal(answer == 1 ? 68 : 100, path.Factions[sponsor].Silver);
            if (answer == 0)
            {
                Assert.Contains(path.PromisedSagaVisits(heir), visit => visit.SourceEntry == hearing && visit.Activity == work);
                hero.Silver = 100;
                hero.Raise(Ability.Valour, 100);
                for (int attempt = 0; attempt < 4 && Entry(path, "03_trial") < 0; attempt++)
                {
                    while (path.IsBusy(hero))
                    {
                        path.Advance(Array.Empty<SimCommand>());
                    }

                    Assert.Null(path.ActivityObstacle(hero, repair));
                    int silver = hero.Silver;
                    path.Advance(new SimCommand[] { new DoActivityCommand
                    {
                        Tick = path.Tick, PlayerId = player, Sequence = 0, Activity = work,
                    } });
                    Assert.Equal(silver - repair.Cost, hero.Silver);
                    while (path.IsBusy(hero))
                    {
                        path.Advance(Array.Empty<SimCommand>());
                    }
                }

                Assert.True(Entry(path, "03_trial") >= 0);
                Assert.Equal("storyActivity", path.ActivityObstacle(hero, repair));
            }
            else
            {
                Assert.Equal("storyActivity", path.ActivityObstacle(hero, repair));
            }

            int shortened = answer == 0 ? 13 : answer == 1 ? 12 : 0;
            Assert.Equal(original.Until - shortened, Assert.Single(path.Hardships, item => item.Def == shortage).Until);
            Assert.Contains(unrelated, path.Hardships);
            Assert.All(endings, ending => Assert.Equal(-1, Entry(path, ending)));

            path = Reload(path, setup);
            hero = path.CharacterById(heir)!;
            CampaignTestTravel.RideTo(path, hero, pass);
            AdvanceToDay(path, Math.Max(path.Day + 1, path.SagaLog[hearing].Day + 11));
            Assert.True(Entry(path, endings[answer]) >= 0);
            Assert.Single(endings, ending => Entry(path, ending) >= 0);
            Assert.Equal(pass, path.SagaLog[Entry(path, endings[answer])].Region);
            AgeRecord record = WorldLegacy.Record(path, "spillway", "core:scenario/border_war", heir,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(Beat(endings[answer]), Assert.Single(record.Decisions, choice => choice.Beat == Beat("02_key")).EchoBeat);
        }

        int Entry(CampaignWorld current, string stage)
        {
            int beat = current.BeatIndex(Beat(stage));
            return Enumerable.Range(0, current.SagaLog.Count).FirstOrDefault(i =>
                current.SagaLog[i].Hero == heir && current.SagaLog[i].Beat == beat, -1);
        }

        static ContentId Beat(string stage) => ContentId.Parse("core:saga/zzz_workshop_spillway_" + stage);
    }

    [Theory]
    [InlineData(ChildhoodResponse.HearThem, 0)]
    [InlineData(ChildhoodResponse.HearThem, 1)]
    [InlineData(ChildhoodResponse.GiveResponsibility, 0)]
    [InlineData(ChildhoodResponse.GiveResponsibility, 1)]
    public void AnActualWaterCrossingCanBecomeAChildhoodLesson(ChildhoodResponse response, int choice)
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

        VerifyCrossingSuccession(restored, setup, teacher, grown, arrival, response, choice);
    }

    private static void VerifyCrossingSuccession(CampaignWorld world, CampaignSetup setup, Character teacher, Character heir,
        int shore, ChildhoodResponse response, int choice)
    {
        int teacherId = teacher.Id;
        int heirId = heir.Id;
        int elderPlayer = CampaignWorld.HeroPlayerId(teacherId);
        int heirPlayer = CampaignWorld.HeroPlayerId(heirId);
        // Put the grown heir on the neighboring road before the handover so they must return to the old shore.
        int nearby = world.LinksOf(shore).First(region => !world.IsSea(region));
        heir.Region = nearby;
        heir.Army = -1;
        heir.Post = CharacterPost.Drifter;
        heir.Faction = -1;
        world.Advance(new SimCommand[] { new NameSuccessorCommand
        {
            Tick = world.Tick, PlayerId = elderPlayer, Sequence = 2, CharacterId = heirId,
        } });
        Assert.Equal(heirId, world.NamedSuccessorOf(teacherId));
        world.Advance(new SimCommand[] { new RetireCommand { Tick = world.Tick, PlayerId = elderPlayer, Sequence = 3 } });
        Assert.True(world.IsHero(heirId));
        Assert.Equal(2, world.GenerationOf(heirId));

        world = Reload(world, setup);
        heir = world.CharacterById(heirId)!;
        string branch = response == ChildhoodResponse.HearThem ? "heard" : "trusted";
        string other = branch == "heard" ? "trusted" : "heard";
        string opening = "01_" + branch;
        AdvanceToDay(world, world.Day + 2);
        Assert.Equal(-1, Entry(opening));
        Assert.Equal(-1, Entry("01_" + other));
        CampaignTestTravel.RideTo(world, heir, shore);
        AdvanceToDay(world, world.Day + 2);
        int hearing = Entry(opening);
        Assert.True(hearing >= 0);
        Assert.Equal(-1, Entry("01_" + other));
        SagaEntry question = world.SagaLog[hearing];
        Assert.Equal(teacherId, question.Subject);
        Assert.Equal(shore, question.Region);
        int cost = branch == "heard" ? 18 : 14;
        heir.Silver = cost - 1;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(question, world.SagaBeats[question.Beat].Options[0]));
        heir.Silver = 30;
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = heirPlayer, Sequence = 0, Entry = hearing, Option = choice,
        } });
        Assert.Equal(choice, world.SagaChosen(hearing));
        Assert.Equal(choice == 0 ? 30 - cost : 30, heir.Silver);
        int promised = question.Day + (branch == "heard" ? 11 : 9);
        Assert.Contains(new SagaVisit(hearing, shore, promised), world.PromisedSagaVisits(heirId));
        Assert.Null(world.RoadMealAt(shore));
        CampaignTestTravel.RideTo(world, heir, nearby);
        AdvanceToDay(world, Math.Max(world.Day, promised + 1));
        string outcome = "02_" + branch + (choice == 0 ? "_kitchen" : "_witness");
        Assert.Equal(-1, Entry(outcome));
        Assert.Null(world.RoadMealAt(shore));
        CampaignTestTravel.RideTo(world, heir, shore);
        AdvanceToDay(world, world.Day + 2);
        Assert.Equal(teacherId, world.SagaLog[Entry(outcome)].Subject);
        AgeRecord age = WorldLegacy.Record(world, "the-old-crossing", "core:scenario/five_continents", heirId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Story(outcome), Assert.Single(age.Decisions, item => item.Beat == Story(opening)).EchoBeat);

        var history = WorldLegacy.FromBytes(new WorldLegacy(new[] { age }).ToBytes());
        CampaignWorld later = CampaignWorld.Create(setup.WithLegacy(history));
        world = Reload(world, setup);
        if (choice != 0)
        {
            Assert.Null(world.RoadMealAt(shore));
            Assert.Null(later.AgeRoadMealAt(shore));
            return;
        }

        SagaRoadMeal meal = Assert.IsType<SagaRoadMeal>(world.RoadMealAt(shore));
        Assert.Equal(meal, later.AgeRoadMealAt(shore));
        Assert.Equal(response == ChildhoodResponse.GiveResponsibility, meal.OnlyWithoutSilver);
        Character traveler = world.People.First(person => !world.IsHero(person.Id) && world.MayTravel(person));
        traveler.Region = shore;
        int travelerPlayer = CampaignWorld.HeroPlayerId(traveler.Id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = travelerPlayer, Sequence = 0, CharacterId = traveler.Id, Needs = true,
        } });
        CampaignTestTravel.WaitForWake(world, traveler);
        // The kitchen closes during fighting. Test eligibility at a quiet landing.
        foreach (Army army in world.Armies.Where(army => army.Node == shore))
        {
            army.Node = nearby;
        }

        world.DailyOf(traveler.Id)!.Rations = 0;
        traveler.Silver = 10;
        world.Regions[shore].Food = meal.Reserve + meal.Grain;
        Assert.Equal(meal.OnlyWithoutSilver ? 0 : 1, world.QuoteRoadDeparture(traveler, nearby)!.Value.GivenRations);
        traveler.Silver = 0;
        world.Regions[shore].Food--;
        Assert.Equal(0, world.QuoteRoadDeparture(traveler, nearby)!.Value.GivenRations);
        world.Regions[shore].Food++;
        Assert.Equal(1, world.QuoteRoadDeparture(traveler, nearby)!.Value.GivenRations);
        world.Advance(new SimCommand[] { new TravelCommand
        {
            Tick = world.Tick, PlayerId = travelerPlayer, Sequence = 0, Region = nearby,
        } });
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RoadMealGiven && e.CharacterA == traveler.Id);
        Assert.Equal(meal.Reserve, world.Regions[shore].Food);
        VerifyRestorationKitchen(world, setup, heirId, shore, fileReport: branch == "trusted");

        int Entry(string stage)
        {
            int beat = world.BeatIndex(Story(stage));
            return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
                world.SagaLog[index].Beat == beat && world.SagaLog[index].Hero == heirId, -1);
        }

        static ContentId Story(string stage) => ContentId.Parse("core:saga/zz_heirs_crossing_" + stage);
    }

    private static void VerifyRestorationKitchen(CampaignWorld world, CampaignSetup setup, int hero, int shore, bool fileReport)
    {
        const string hearing = "kitchen_01_ration_roll";
        ContentId receipt = ContentId.Parse("core:lore/zz_two_bells_kitchen_receipt");
        int player = CampaignWorld.HeroPlayerId(hero);
        Character heir = world.CharacterById(hero)!;
        Assert.Equal(-1, RestorationEntry(world, hero, hearing));
        int baramjae = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int capital = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        // Isolate the new decisions from long journeys and the previously tested sealed-roll contract.
        heir.Region = baramjae;
        AdvanceToDay(world, world.Day + 2);
        int funeral = RestorationEntry(world, hero, "01_funeral");
        Assert.True(funeral >= 0);
        Choose(world, player, funeral, 1);
        AtDay(world, world.SagaLog[funeral].Day + 19);
        AdvanceToDay(world, world.Day + 1);
        Assert.True(RestorationEntry(world, hero, "02_sealed_names") >= 0);
        int testimony = world.LoreIndex(ContentId.Parse("core:lore/zz_two_bells_sealed_evidence"));
        world.TeachLore(-1, hero, testimony, baramjae);
        heir.Region = capital;
        AtDay(world, world.SagaLog[funeral].Day + 37);
        AdvanceToDay(world, world.Day + 1);
        int restoration = RestorationEntry(world, hero, "04_restoration");
        Assert.True(restoration >= 0, $"Restoration missing at day {world.Day}, victor {world.Victor}");
        Choose(world, player, restoration, 1);

        SagaRoadMeal meal = Assert.IsType<SagaRoadMeal>(world.RoadMealAt(shore));
        world.Regions[shore].Food = meal.Reserve + meal.Grain + 15;
        heir.Region = shore;
        AdvanceToDay(world, world.Day + 1);
        Assert.Equal(-1, RestorationEntry(world, hero, hearing));
        heir.Region = world.LinksOf(shore).First(region => !world.IsSea(region));
        world.Regions[shore].Food = meal.Reserve - 4;
        AdvanceToDay(world, world.Day + 1);
        Assert.Equal(-1, RestorationEntry(world, hero, hearing));
        heir.Region = shore;
        world.Regions[shore].Food = meal.Reserve - 4;
        AdvanceToDay(world, world.Day + 1);
        int pending = RestorationEntry(world, hero, hearing);
        Assert.True(pending >= 0);
        SagaEntry scene = world.SagaLog[pending];
        Assert.Equal(shore, scene.Region);
        Assert.Equal(world.Regions[shore].Owner, scene.Court);
        Assert.True(scene.Court >= 0);
        world = Reload(world, setup);

        if (!fileReport)
        {
            SagaOption order = world.SagaBeats[scene.Beat].Options[0];
            world.Factions[scene.Court].Silver = 31;
            Assert.Equal("silver", world.SagaChoiceObstacle(scene, order));
            world.Factions[scene.Court].Silver = 60;
            Choose(world, player, pending, 0);
            Assert.Equal(28, world.Factions[scene.Court].Silver);
            Assert.Contains(new SagaVisit(pending, shore, scene.Day + 12), world.PromisedSagaVisits(hero));
            AtDay(world, scene.Day + 11);
            Assert.Equal(-1, RestorationEntry(world, hero, "kitchen_02_grain_arrived"));
            world.Regions[shore].Food = meal.Reserve - 10;
            AdvanceToDay(world, scene.Day + 13);
            Assert.True(RestorationEntry(world, hero, "kitchen_02_grain_arrived") >= 0);
            Assert.True(world.Regions[shore].Food >= meal.Reserve + meal.Grain);
            Assert.DoesNotContain(world.Missions, m => m.Quest == ContentId.Parse("core:quest/zz_two_bells_kitchen_dispatch"));
            return;
        }

        Choose(world, player, pending, 1);
        Assert.Contains(new SagaVisit(pending, shore, scene.Day + 6), world.PromisedSagaVisits(hero));
        AtDay(world, scene.Day + 6);
        AdvanceToDay(world, world.Day + 1);
        Mission sheets = Assert.Single(world.Missions, m => m.Quest == ContentId.Parse("core:quest/zz_two_bells_kitchen_dispatch"));
        Assert.Equal(hero, sheets.OfferedTo);
        Assert.Equal(capital, sheets.Region);
        world.Advance(new SimCommand[] { new TakeMissionCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, MissionId = sheets.Id, CharacterId = hero,
        } });
        Assert.Equal(MissionState.Taken, sheets.State);
        Assert.False(world.KnowsLore(world.LoreIndex(receipt), -1, hero));

        int patron = world.SagaLog[restoration].Court;
        Assert.Equal(capital, world.CapitalOf(patron));
        int building = Enumerable.Range(0, world.BuildingList.Count).First(i =>
            world.BuildingList[i].Wonder && world.BuildingList[i].Culture == world.Factions[patron].Culture);
        BuildingDef project = world.BuildingList[building];
        int doctrine = world.DoctrineIndexOf(project.Doctrine!.Value);
        world.RealmOfFaction(patron).Known[doctrine] = true;
        world.RealmOfFaction(patron).Doctrines.Add(doctrine);
        world.RealmOf(capital).Buildings.Clear();
        world.RealmOf(capital).Development = 10;
        world.Factions[patron].Silver = 50_000;
        world.Advance(new SimCommand[] { new BuildCommand
        {
            Tick = world.Tick, PlayerId = patron, Sequence = 0, Region = capital, Building = project.Id,
        } });
        Assert.Equal(building, world.RealmOf(capital).Project);
        int started = world.Day;
        heir = world.CharacterById(hero)!;
        heir.Region = world.LinksOf(capital).First(region => !world.IsSea(region));
        CampaignTestTravel.RideTo(world, heir, capital);
        AdvanceToDay(world, started + 5);
        Assert.Equal(MissionState.Done, sheets.State);
        Assert.True(world.KnowsLore(world.LoreIndex(receipt), -1, hero));
        Assert.Equal(-1, RestorationEntry(world, hero, "kitchen_03_workroll"));

        CampaignWorld late = Reload(world, setup);
        AtDay(late, late.Day + 1);
        late.RealmOf(capital).ProjectDays = 1;
        AdvanceToDay(late, late.Day + 1);
        Assert.True(RestorationEntry(late, hero, "kitchen_05_late_report") >= 0);
        Assert.Equal(-1, RestorationEntry(late, hero, "kitchen_03_workroll"));
        AdvanceToDay(world, started + 7);
        int charter = RestorationEntry(world, hero, "kitchen_03_workroll");
        Assert.True(charter >= 0);
        int remaining = world.RealmOf(capital).ProjectDays;
        world.Factions[patron].Silver = 100;
        for (int answer = 0; answer < 2; answer++)
        {
            CampaignWorld path = Reload(world, setup);
            Choose(path, player, charter, answer);
            Assert.Equal(answer == 0 ? 76 : 100, path.Factions[patron].Silver);
            Assert.Equal(remaining + (answer == 0 ? 3 : 0), path.RealmOf(capital).ProjectDays);
            string result = answer == 0 ? "kitchen_04_days_paid" : "kitchen_04_line_left";
            string other = answer == 0 ? "kitchen_04_line_left" : "kitchen_04_days_paid";
            Assert.Equal(-1, RestorationEntry(path, hero, result));
            AtDay(path, path.Day + 1);
            path.RealmOf(capital).ProjectDays = 1;
            AdvanceToDay(path, path.Day + 1);
            Assert.True(RestorationEntry(path, hero, result) >= 0);
            Assert.Equal(-1, RestorationEntry(path, hero, other));
            Assert.Equal(-1, RestorationEntry(path, hero, "kitchen_05_late_report"));
        }
    }

    private static int RestorationEntry(CampaignWorld world, int hero, string stage)
    {
        int beat = world.BeatIndex(ContentId.Parse("core:saga/zz_two_bells_" + stage));
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Hero == hero && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Choose(CampaignWorld world, int player, int entry, int option)
    {
        Assert.True(world.SagaWaits(entry));
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = option,
        } });
        Assert.Equal(option, world.SagaChosen(entry));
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
        Assert.Equal(witness.Id, seen.Witness);
        Assert.Contains(seen, world.ChildhoodLessonsFor(otherId));
        Assert.Null(world.ChildhoodLessonObstacle(other, seen, ChildhoodResponse.GiveResponsibility));
        LifeRecord childLife = world.LifeOrNew(child);
        childLife.JailedUntil = world.Tick + CampaignWorld.TicksPerHour;
        Assert.Equal("family_apart", world.ChildhoodLessonObstacle(other, seen, ChildhoodResponse.HearThem));
        childLife.JailedUntil = -1;

        int hero = CampaignWorld.HeroPlayerId(otherId);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = hero, Sequence = 0, CharacterId = otherId },
        });
        Teach(world, hero, child.Id, seen.Stage, ChildhoodResponse.GiveResponsibility);
        Teach(world, witness.Faction, child.Id, seen.Stage, ChildhoodResponse.HearThem);
        ChildhoodEpisode taught = Assert.Single(world.ChildhoodOf(child.Id));
        Assert.Equal(witness.Id, taught.Witness);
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

    [Theory]
    [InlineData(ChildhoodResponse.HearThem, 0)]
    [InlineData(ChildhoodResponse.HearThem, 1)]
    [InlineData(ChildhoodResponse.GiveResponsibility, 0)]
    [InlineData(ChildhoodResponse.GiveResponsibility, 1)]
    public void AHouseholdLedgerLeadsToTheChosenWorkAfterTheHeirReturns(ChildhoodResponse response, int choice)
    {
        var (setup, world, parent, child) = Family();
        int home = parent.Region, parentId = parent.Id, heir = child.Id;
        int elderPlayer = CampaignWorld.HeroPlayerId(parentId), player = CampaignWorld.HeroPlayerId(heir);
        int nearby = world.LinksOf(home).First(region => !world.IsSea(region));
        string branch = response == ChildhoodResponse.HearThem ? "heard" : "trusted";
        ContentId opening = Ledger("01_" + branch);
        ContentId pot = Ledger("02_" + branch + "_pot");
        ContentId audit = Ledger("02_" + branch + "_audit");
        ContentId activityId = ContentId.Parse(branch == "heard" ? "core:activity/zzzz_heirs_ledger_audit"
            : "core:activity/zzzz_heirs_ledger_audit_trusted");
        ActivityDef activity = world.ActivityList.Single(item => item.Id == activityId);

        int ledgerDay = (Math.Max(7, child.BirthDay + 10 * world.DaysPerYear) + 6) / 7 * 7;
        AtDay(world, ledgerDay);
        typeof(CampaignWorld).GetMethod("ChildhoodDaily", System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance)!.Invoke(world, new object[] { world.Day });
        Assert.Equal(ChildhoodExample.HouseholdLedger, Assert.Single(world.ChildhoodOf(heir)).Example);
        parent.Silver = 80;
        Teach(world, parent.Faction, heir, 0, response);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = elderPlayer, Sequence = 1, CharacterId = parentId }]);
        int adultDay = child.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adultDay);
        world.PeopleDaily(adultDay);
        world.Advance([new NameSuccessorCommand { Tick = world.Tick, PlayerId = elderPlayer, Sequence = 2, CharacterId = heir }]);
        world.Advance([new RetireCommand { Tick = world.Tick, PlayerId = elderPlayer, Sequence = 3 }]);
        Assert.True(world.IsHero(heir));

        child.Region = nearby;
        AdvanceToDay(world, adultDay + 1);
        Assert.Equal(-1, Entry(opening));
        child.Region = home;
        AdvanceToDay(world, adultDay + 3);
        int question = Entry(opening);
        Assert.True(question >= 0);
        SagaEntry entry = world.SagaLog[question];
        Assert.Equal((parentId, home), (entry.Subject, entry.Region));
        Assert.Equal(-1, Entry(Ledger(branch == "heard" ? "01_trusted" : "01_heard")));
        int cost = branch == "heard" ? 14 : 16;
        child.Silver = cost - 1;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(entry, world.SagaBeats[entry.Beat].Options[0]));
        child.Silver = 50;
        Choose(world, player, question, choice);
        Assert.Equal(50 - (choice == 0 ? cost : 0), child.Silver);

        world = Reload(world, setup);
        child = world.CharacterById(heir)!;
        SagaVisit promise = Assert.Single(world.PromisedSagaVisits(heir), visit => visit.SourceEntry == question);
        Assert.Equal(home, promise.Region);
        Assert.Equal(entry.Day + (choice == 1 ? 4 : branch == "heard" ? 5 : 6), promise.EarliestDay);
        Assert.Equal(choice == 1 ? activityId : (ContentId?)null, promise.Activity);
        Assert.Null(world.RoadMealAt(home));

        child.Region = nearby;
        AdvanceToDay(world, promise.EarliestDay + 1);
        Assert.Equal(-1, Entry(pot));
        Assert.Equal(-1, Entry(audit));
        Assert.Equal("storyActivity", world.ActivityObstacle(child, activity));
        child.Region = home;
        AdvanceToDay(world, world.Day + 1);

        ContentId result = choice == 0 ? pot : audit;
        if (choice == 1)
        {
            Assert.Equal(-1, Entry(result));
            child.Raise(Ability.Governance, 100);
            int trade = world.SkillIndex(ContentId.Parse("core:skill/trade"));
            int practice = world.LifeOf(heir)?.Practice[trade] ?? 0;
            for (int attempt = 0; attempt < 6 && Entry(result) < 0; attempt++)
            {
                // Keep unrelated town encounters from deciding this activity test.
                Assert.IsType<List<ActiveEncounter>>(world.ActiveEncounters).RemoveAll(encounter => encounter.Person == heir);
                world.LifeOrNew(child).BusyUntil = world.Tick;
                Assert.Null(world.ActivityObstacle(child, activity));
                world.Advance([new DoActivityCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Activity = activityId }]);
                Assert.True(world.IsBusy(child));
                AdvanceToDay(world, world.Day + 1);
            }
            Assert.True(world.LifeOf(heir)!.Practice[trade] >= practice + 3);
            Assert.Null(world.RoadMealAt(home));
        }
        else
        {
            SagaRoadMeal kitchen = Assert.IsType<SagaRoadMeal>(world.RoadMealAt(home));
            Assert.Equal((2, 28), (kitchen.Grain, kitchen.Reserve));
        }

        int resolved = Entry(result);
        Assert.True(resolved >= 0);
        Assert.Equal(parentId, world.SagaLog[resolved].Subject);
        Assert.Equal(-1, Entry(choice == 0 ? audit : pot));
        Assert.DoesNotContain(world.PromisedSagaVisits(heir), visit => visit.SourceEntry == question);
        AgeRecord age = WorldLegacy.Record(world, "ledger-heir", "core:scenario/border_war", heir,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(result, Assert.Single(age.Decisions, decision => decision.Beat == opening).EchoBeat);

        static ContentId Ledger(string suffix) => ContentId.Parse("core:saga/zzzz_heirs_ledger_" + suffix);
        int Entry(ContentId beat) => Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Beat == world.BeatIndex(beat) && world.SagaLog[index].Hero == heir, -1);
    }

    [Theory]
    [InlineData(ChildhoodResponse.HearThem, 0, false)]
    [InlineData(ChildhoodResponse.HearThem, 1, true)]
    [InlineData(ChildhoodResponse.GiveResponsibility, 0, true)]
    [InlineData(ChildhoodResponse.GiveResponsibility, 1, false)]
    public void AnHeirCanUseBothHouseAccountsWhenTheyReturnHome(ChildhoodResponse response, int choice, bool continents)
    {
        var (setup, world, parent, child) = Family(acrossContinents: continents);
        Character spouse = world.CharacterById(child.Father == parent.Id ? child.Mother : child.Father)!;
        int home = parent.Region, parentId = parent.Id, heir = child.Id;
        int elderPlayer = CampaignWorld.HeroPlayerId(parentId), player = CampaignWorld.HeroPlayerId(heir);
        int nearby = world.LinksOf(home).First(region => !world.IsSea(region));
        bool listened = response == ChildhoodResponse.HearThem;
        string branch = listened ? "heard" : "trusted";
        ContentId opening = Beat("01_" + branch);
        ContentId ending = Beat("02_" + branch + (choice == 0 ? "_public" : "_private"));
        ContentId alternative = Beat("02_" + branch + (choice == 0 ? "_private" : "_public"));
        int lore = world.LoreIndex(ContentId.Parse("core:lore/house_peace_two_copies"));

        parent.Spouse = spouse.Id;
        spouse.Spouse = parentId;
        spouse.Army = -1;
        spouse.TravelTo = -1;
        spouse.Region = home;
        parent.Silver = 80;
        world.SoulOf(parentId)!.Remember(new Memory(world.Day, MemoryKind.MarriedUnderHousePeace, spouse.Id, home, world.Day - 1));
        world.SoulOf(spouse.Id)!.Remember(new Memory(world.Day, MemoryKind.MarriedUnderHousePeace, parentId, home, world.Day - 1));
        int lessonDay = (Math.Max(7, child.BirthDay + 14 * world.DaysPerYear) + 6) / 7 * 7;
        RunChildhoodDay(world, lessonDay);
        Assert.Equal(ChildhoodExample.HousePeace, Assert.Single(world.ChildhoodOf(heir)).Example);
        Teach(world, parent.Faction, heir, 1, response);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = elderPlayer, Sequence = 1, CharacterId = parentId }]);
        int adulthood = child.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adulthood);
        world.PeopleDaily(adulthood);
        world.Advance([new NameSuccessorCommand { Tick = world.Tick, PlayerId = elderPlayer, Sequence = 2, CharacterId = heir }]);
        world.Advance([new RetireCommand { Tick = world.Tick, PlayerId = elderPlayer, Sequence = 3 }]);
        Assert.True(world.IsHero(heir));
        Assert.Equal(-1, Entry(opening));

        child.Region = nearby;
        AdvanceToDay(world, adulthood + 1);
        Assert.Equal(-1, Entry(opening));
        child.Region = home;
        AdvanceToDay(world, adulthood + 3);
        int question = Entry(opening);
        Assert.True(question >= 0);
        SagaEntry first = world.SagaLog[question];
        Assert.Equal((parentId, home), (first.Subject, first.Region));
        Assert.Equal(-1, Entry(Beat(listened ? "01_trusted" : "01_heard")));
        Assert.False(world.KnowsLore(lore, -1, heir));

        int cost = listened ? 12 : 8;
        child.Silver = cost - 1;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(first, world.SagaBeats[first.Beat].Options[0]));
        child.Silver = 50;
        Choose(world, player, question, choice);
        Assert.Equal(50 - (choice == 0 ? cost : 0), child.Silver);

        world = Reload(world, setup);
        child = world.CharacterById(heir)!;
        var promise = Assert.Single(world.PromisedSagaVisits(heir), visit => visit.SourceEntry == question);
        Assert.Equal((home, first.Day + (choice == 0 ? 3 : listened ? 4 : 2)), (promise.Region, promise.EarliestDay));
        child.Region = nearby;
        AdvanceToDay(world, promise.EarliestDay + 1);
        Assert.Equal(-1, Entry(ending));
        world.RealmOf(home).Order = 42;
        CampaignWorld withoutVisit = Reload(world, setup);
        child.Region = home;
        int tick = world.Tick;
        while (Entry(ending) < 0 && world.Tick < tick + CampaignWorld.TicksPerDay)
        {
            world.Advance([]);
            withoutVisit.Advance([]);
        }

        int resolution = Entry(ending);
        Assert.True(resolution >= 0);
        Assert.Equal(-1, Entry(alternative));
        Assert.Equal((parentId, home), (world.SagaLog[resolution].Subject, world.SagaLog[resolution].Region));
        Assert.Equal(choice == 1, world.KnowsLore(lore, -1, heir));
        Assert.Equal(choice == 0 ? 4 : 0, world.RealmOf(home).Order - withoutVisit.RealmOf(home).Order);
        Assert.DoesNotContain(world.PromisedSagaVisits(heir), visit => visit.SourceEntry == question);
        AgeRecord age = WorldLegacy.Record(world, "peace-heir", "core:scenario/border_war", heir,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(ending, Assert.Single(age.Decisions, decision => decision.Beat == opening).EchoBeat);

        static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zzzz_heirs_house_peace_" + suffix);
        int Entry(ContentId beat) => Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Beat == world.BeatIndex(beat) && world.SagaLog[index].Hero == heir, -1);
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

    private static (CampaignSetup Setup, CampaignWorld World, Character Father, Character Mother, Character Elder,
        Character Younger) FamilyWithGrownSibling(bool acrossContinents, int youngerAge = 10)
    {
        var (setup, world, ruler, _) = Family(acrossContinents);
        int town = ruler.Region;
        Character father = world.People.First(person => person.IsAlive && person.Sex == Sex.Male
            && person.Post == CharacterPost.Courtier && person.HeldBy < 0 && person.Army < 0
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        Character mother = world.People.First(person => person.IsAlive && person.Sex == Sex.Female
            && person.Post == CharacterPost.Courtier && person.HeldBy < 0 && person.Army < 0
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        father.Region = mother.Region = town;
        father.Silver = 0;
        mother.Silver = 0;
        var makeChild = typeof(CampaignWorld).GetMethod("NewChild", System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance)!;
        var childhoodDay = typeof(CampaignWorld).GetMethod("ChildhoodDaily", System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance)!;

        Character NewChild(int age) => (Character)makeChild.Invoke(world,
            new object[] { father, mother, world.Day - age * world.DaysPerYear, father.Faction, town })!;
        Character elder = NewChild(10);
        RunChildhoodDay(world, 7);
        RunChildhoodDay(world, 14);
        var oldLesson = Assert.Single(world.ChildhoodOf(elder.Id));
        Assert.Equal(ChildhoodResponse.HearThem, oldLesson.Response);
        Assert.Contains(oldLesson.Teacher, new[] { father.Id, mother.Id });

        int adulthood = elder.BirthDay + Character.AdultAge * world.DaysPerYear;
        AtDay(world, adulthood);
        world.PeopleDaily(adulthood);
        Assert.NotEqual(CharacterPost.Child, elder.Post);
        father.Region = mother.Region = elder.Region = town;
        father.TravelTo = mother.TravelTo = elder.TravelTo = -1;
        var younger = NewChild(youngerAge);
        elder.ChangeRelation(younger.Id, 20 - elder.RelationWith(younger.Id));
        elder.ChangeRelation(oldLesson.Teacher, 20 - elder.RelationWith(oldLesson.Teacher));
        return (setup, world, father, mother, elder, younger);
    }

    private static void RunChildhoodDay(CampaignWorld world, int day)
    {
        AtDay(world, day);
        typeof(CampaignWorld).GetMethod("ChildhoodDaily", System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance)!.Invoke(world, new object[] { day });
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
