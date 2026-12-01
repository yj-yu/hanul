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

    private static (CampaignSetup Setup, CampaignWorld World, Character Parent, Character Child) Family()
    {
        for (ulong seed = 1; seed <= 25; seed++)
        {
            CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon);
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
