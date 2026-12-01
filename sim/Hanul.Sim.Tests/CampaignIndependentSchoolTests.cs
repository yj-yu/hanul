using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignIndependentSchoolTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId SchoolStructure = ContentId.Parse("core:structure/school");
    private static readonly ContentId SchoolVenture = ContentId.Parse("core:venture/village_school");

    [Fact]
    public void AFormerDiscipleTeachesOneAdultAtAnArrivedSchoolAndBothRememberItAcrossReload()
    {
        Fixture state = Prepare(true, true);
        CampaignWorld world = state.World;
        CampaignWorld copy = Reload(world, state.Setup);
        CampaignEvent lesson = Finish(world, state);
        Assert.Equal(lesson, Finish(copy, state));
        Assert.Equal(Hash(world), Hash(copy));
        copy = Reload(copy, state.Setup);
        var remembered = copy.SchoolLessonAt(state.School)!.Value;
        Assert.Equal(state.Teacher, remembered.Teacher);
        Assert.Equal(state.Student, remembered.Student);
        Assert.Equal(Ability.Wisdom, remembered.Ability);
        Assert.Contains(copy.SoulOf(state.Teacher)!.Memories, m => m.Kind == MemoryKind.IndependentLessonGiven && m.Other == state.Student);
        Assert.Contains(copy.SoulOf(state.Student)!.Memories, m => m.Kind == MemoryKind.LearnedAtIndependentSchool && m.Other == state.Teacher);

        copy.ClearEvents();
        AdvanceUntil(copy, () => copy.Day >= 7, 8);
        Assert.DoesNotContain(copy.Events, IsLesson);
        Assert.Equal(state.Teacher, copy.SchoolLessonAt(state.School)?.Teacher);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void NeitherAnUntaughtFormerCompanionNorAPupilWithoutAnActualArrivalCanOpenTheClass(bool teach, bool ride)
    {
        Fixture state = Prepare(teach, ride);
        CampaignWorld world = state.World;
        Character pupil = world.CharacterById(state.Teacher)!;
        if (!ride)
        {
            pupil.Region = state.School; // Co-location alone cannot fabricate the prior independent ride.
        }
        AdvanceUntil(world, () => world.Day >= 4, 5);
        Assert.DoesNotContain(world.Events, IsLesson);
        Assert.Null(world.SchoolLessonAt(state.School));
    }

    [Fact]
    public void ARealSchoolVentureGainsOneSeatWhenItHasRoom()
    {
        Fixture state = Prepare(true, true);
        CampaignWorld world = state.World;
        Character student = world.CharacterById(state.Student)!;
        Venture school = world.Found(student, world.VentureList.First(v => v.Id == SchoolVenture));
        AdvanceUntil(world, () => !world.IsBusy(student), 1);
        CampaignEvent result = Finish(world, state);
        Assert.Equal(1, result.Amount);
        Assert.True(school.Members > 0);
    }

    private static CampaignEvent Finish(CampaignWorld world, Fixture state)
    {
        Character teacher = world.CharacterById(state.Teacher)!;
        Character learner = world.CharacterById(state.Student)!;
        int before = learner.Get(Ability.Wisdom);
        AdvanceUntil(world, () => world.Events.Any(IsLesson), 5);
        CampaignEvent result = Assert.Single(world.Events, IsLesson);
        Assert.Equal(state.Teacher, result.CharacterA);
        Assert.Equal(state.Student, result.CharacterB);
        Assert.Equal(state.School, result.Region);
        Assert.Equal((int)Ability.Wisdom, result.Value);
        Assert.Equal(before + 1, learner.Get(Ability.Wisdom));
        Assert.Equal(-1, teacher.Follows);
        Assert.Equal(-1, teacher.Faction);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Arrived && e.CharacterA == state.Teacher && e.Region == state.School);
        return result;
    }

    private static Fixture Prepare(bool teach, bool ride)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 653, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        int schoolStructure = world.StructureIndexOf(SchoolStructure);
        var route = (from school in Enumerable.Range(0, world.RegionCount)
                     where !world.IsSea(school) && world.TownPlanOf(school).Lots.Any(lot => lot.Structure == schoolStructure)
                     from origin in world.LinksOf(school)
                     where !world.IsSea(origin)
                     orderby world.LinkLength(school, origin), school, origin
                     select (school, origin)).First();

        Character[] people = world.People.Where(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.IsAdultAt(0, world.DaysPerYear)).Take(3).ToArray();
        Character master = people[0], pupil = people[1], student = people[2];
        master.Region = pupil.Region = route.origin;
        student.Region = route.school;
        int player = CampaignWorld.HeroPlayerId(master.Id);
        master.Silver = 500;
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            master.Set((Ability)a, 50);
            pupil.Set((Ability)a, 50);
            student.Set((Ability)a, 50);
        }

        master.Set(Ability.Wisdom, 95);
        pupil.Set(Ability.Wisdom, 75);
        student.Set(Ability.Wisdom, 30);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = master.Id } });
        pupil.Post = CharacterPost.Companion;
        pupil.Follows = master.Id;
        pupil.Loyalty = 80;
        world.Advance(new SimCommand[] { new TakeDiscipleCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = pupil.Id } });
        if (teach)
        {
            Assert.Null(world.TeachObstacle(master));
            world.Advance(new SimCommand[] { new TeachCommand { Tick = world.Tick, PlayerId = player, Sequence = 0 } });
            Assert.Equal(76, pupil.Get(Ability.Wisdom));
        }

        world.Advance(new SimCommand[] { new DismissCompanionCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = pupil.Id } });
        Assert.Equal(CharacterPost.Drifter, pupil.Post);
        Assert.Equal(-1, pupil.Follows);
        Assert.Null(world.SchoolLessonAt(route.school));
        foreach (Character resident in world.People.Where(p => p.Id != pupil.Id && p.Region == route.school))
        {
            Soul soul = world.SoulOf(resident.Id)!;
            soul.RestUntil = world.Day + 5;
            soul.Aim = -1;
            soul.Facets[(int)Facet.Curiosity] = (sbyte)(resident.Id == student.Id ? 80 : -100);
        }
        world.SoulOf(pupil.Id)!.RestUntil = world.Day + 5;
        if (ride)
        {
            pupil.TravelTo = route.school;
            pupil.ArriveTick = world.Tick + world.TravelTicks(route.origin, route.school);
        }

        world.ClearEvents();
        return new Fixture(setup, world, pupil.Id, student.Id, route.school);
    }

    private static bool IsLesson(CampaignEvent e) => e.Kind == CampaignEventKind.IndependentSchoolLessonHeld;

    private static void AdvanceUntil(CampaignWorld world, Func<bool> done, int days)
    {
        int until = world.Tick + days * CampaignWorld.TicksPerDay;
        while (!done() && world.Tick < until)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.True(done(), $"No result by day {world.Day}, tick {world.Tick}.");
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        var reader = new SimReader(writer.WrittenMemory);
        loaded.Load(reader);
        Assert.True(reader.EndOfData);
        Assert.Equal(Hash(world), Hash(loaded));
        return loaded;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        world.WriteHash(hash);
        return hash.Finish();
    }

    private sealed record Fixture(CampaignSetup Setup, CampaignWorld World, int Teacher, int Student, int School);
}
