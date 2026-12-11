using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Training halls: a hero pays a hall of the town where they stand, stays its days and comes out with the hall's ability
/// raised; courses grow dearer, longer and thinner as the student rises and stop at the master's cap; leaving the town
/// forfeits the course; a course under way survives save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignDojoTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AHeroWhoStaysTheCourseComesOutWithTheHallsAbilityRaised()
    {
        Simulation<CampaignWorld> simulation = Border(101);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int region = world.LocationOf(hero);
        int dojo = world.DojosAt(region)[0];
        DojoDef def = world.DojoDefs[dojo];
        Ability ability = CampaignWorld.DojoAbility(def);
        hero.Set(ability, 30);
        hero.Silver = 1000;
        int fee = CampaignWorld.DojoFee(hero, def);
        int days = CampaignWorld.DojoDays(hero, def);
        Assert.Equal(def.Gain, CampaignWorld.DojoGain(hero, def));

        simulation.Submit(new TrainAtDojoCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Dojo = dojo });
        simulation.Step();
        Assert.Equal(1000 - fee, hero.Silver);
        DojoCourse course = world.CourseOf(hero.Id)!;
        Assert.NotNull(course);
        Assert.Equal(world.Day + days, course.DueDay);
        Assert.Equal("busy", world.DojoObstacle(hero, dojo));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TrainingBegun && e.CharacterA == hero.Id && e.Value == dojo && e.Amount == days);

        int completion = course.DueDay * CampaignWorld.TicksPerDay;
        while (world.Tick < completion - 1)
        {
            simulation.Step();
        }
        Assert.Equal(course, world.CourseOf(hero.Id));
        simulation.Step();
        Assert.Equal(completion, world.Tick);
        Assert.Null(world.CourseOf(hero.Id));
        CampaignEvent done = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.TrainingCompleted && e.CharacterA == hero.Id);
        Assert.Equal(dojo, done.Value);
        Assert.InRange(done.Amount, def.Gain, def.Gain + 1);
        Assert.Equal(30 + done.Amount, hero.Get(ability));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void CoursesGrowDearerLongerAndThinnerAndStopAtTheMastersCap()
    {
        CampaignWorld world = Border(102).World;
        Character person = world.People.First(p => p.IsAlive);
        foreach (DojoDef def in world.DojoDefs)
        {
            Ability ability = CampaignWorld.DojoAbility(def);
            person.Set(ability, 10);
            int lowFee = CampaignWorld.DojoFee(person, def);
            int lowDays = CampaignWorld.DojoDays(person, def);
            Assert.Equal(def.Gain, CampaignWorld.DojoGain(person, def));
            person.Set(ability, def.Cap - 5);
            Assert.True(CampaignWorld.DojoFee(person, def) > lowFee, $"{def.Id} is no dearer higher up");
            Assert.True(CampaignWorld.DojoDays(person, def) >= lowDays, $"{def.Id} is shorter higher up");
            Assert.Equal(1, CampaignWorld.DojoGain(person, def));
            person.Set(ability, def.Cap);
            Assert.Equal(0, CampaignWorld.DojoGain(person, def));
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void EveryHeldTownHasAHallAndAHeroCannotEnrolBeyondTheCapOrWithoutSilver()
    {
        Simulation<CampaignWorld> simulation = Border(103);
        CampaignWorld world = simulation.World;
        for (int r = 0; r < world.RegionCount; r++)
        {
            bool held = !world.IsSea(r) && world.Regions[r].Owner >= 0;
            Assert.Equal(held, world.DojosAt(r).Count > 0);
        }

        Character hero = Claim(simulation);
        int dojo = world.DojosAt(world.LocationOf(hero))[0];
        DojoDef def = world.DojoDefs[dojo];
        hero.Set(CampaignWorld.DojoAbility(def), def.Cap);
        hero.Silver = 1000;
        Assert.Equal("taught", world.DojoObstacle(hero, dojo));
        hero.Set(CampaignWorld.DojoAbility(def), 20);
        hero.Silver = 0;
        Assert.Equal("silver", world.DojoObstacle(hero, dojo));
        Assert.Equal("place", world.DojoObstacle(hero, -1));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void LeavingTheTownForfeitsTheCourse()
    {
        Simulation<CampaignWorld> simulation = Border(104);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int region = world.LocationOf(hero);
        int dojo = world.DojosAt(region)[0];
        DojoDef def = world.DojoDefs[dojo];
        hero.Set(CampaignWorld.DojoAbility(def), 20);
        hero.Silver = 1000;
        world.BeginCourse(hero, dojo);
        hero.Region = world.LinksOf(region).First(r => !world.IsSea(r));
        StepDays(simulation, 1);
        Assert.Null(world.CourseOf(hero.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TrainingAbandoned && e.CharacterA == hero.Id && e.Value == dojo);
        Assert.Equal(20, hero.Get(CampaignWorld.DojoAbility(def)));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ATravellerCannotUseTheHallBehindThemOrFinishTheCourseOnTheRoad()
    {
        Simulation<CampaignWorld> simulation = Border(106);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int from = hero.Region;
        int dojo = world.DojosAt(from)[0];
        Ability ability = CampaignWorld.DojoAbility(world.DojoDefs[dojo]);
        hero.Set(ability, 20);
        hero.Silver = 1000;
        world.BeginCourse(hero, dojo);

        int to = world.LinksOf(from).First(region => !world.IsSea(region) && world.WayBetween(from, region) >= 0);
        int midnight = CampaignWorld.TicksPerDay;
        while (world.Tick < midnight - CampaignWorld.TicksPerHour / 2)
        {
            simulation.Step();
        }
        world.Ways[world.WayBetween(from, to)].Camp = 0;
        simulation.Submit(new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Region = to });
        simulation.Step();
        Assert.Equal(to, hero.TravelTo);
        Assert.Equal(from, hero.Region);
        Assert.Equal("travel", world.DojoObstacle(hero, dojo));
        Assert.Equal("travel", world.HallChallengeObstacle(hero, dojo));

        while (world.Tick <= midnight)
        {
            simulation.Step();
        }
        Assert.Equal(from, hero.Region);
        Assert.Equal(to, hero.TravelTo);
        Assert.Null(world.CourseOf(hero.Id));
        Assert.Equal(20, hero.Get(ability));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TrainingAbandoned && e.CharacterA == hero.Id && e.Value == dojo);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AConfirmedDepartureEndsTrainingOnlyIfTheHeroCanLeave()
    {
        Simulation<CampaignWorld> simulation = Border(106);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int from = hero.Region;
        int dojo = world.DojosAt(from)[0];
        hero.Silver = 1000;
        DojoCourse course = world.BeginCourse(hero, dojo);
        int paid = hero.Silver;
        Submit(from);
        Assert.Equal(course, world.CourseOf(hero.Id));
        Assert.DoesNotContain(world.Events, item => item.Kind == CampaignEventKind.TrainingAbandoned);

        int to = world.LinksOf(from).First(region => !world.IsSea(region) && world.WayBetween(from, region) >= 0);
        world.Ways[world.WayBetween(from, to)].Camp = 0;
        Submit(to);
        Assert.Equal(to, hero.TravelTo);
        Assert.Null(world.CourseOf(hero.Id));
        Assert.True(hero.Silver <= paid);
        Assert.Single(world.Events, item => item.Kind == CampaignEventKind.TrainingAbandoned && item.CharacterA == hero.Id);

        void Submit(int destination)
        {
            simulation.Submit(new TravelCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1,
                Region = destination, AbandonTraining = true,
            });
            simulation.Step();
        }
    }

    [Fact]
    public void AStudentCanFindAUsefulNewTeacherOnlyAlongKnownRoads()
    {
        Simulation<CampaignWorld> simulation = Border(107);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int from = hero.Region;
        int to = world.LinksOf(from).First(region => !world.IsSea(region) && world.WayBetween(from, region) >= 0);
        world.Regions[from].Owner = 0;
        world.Regions[to].Owner = 1;
        hero.Set(Ability.Command, 30);
        Explorer chart = world.ExplorerOf(hero.Id)!;
        Array.Clear(chart.Regions);
        chart.Regions[from] = RegionKnowledge.Visited;
        Assert.Empty(world.DojosByRoad(hero, Ability.Command));

        chart.Regions[to] = RegionKnowledge.Known;
        ulong before = Hash(world);
        DojoJourney offer = Assert.Single(world.DojosByRoad(hero, Ability.Command));
        Assert.Equal(to, offer.Region);
        Assert.Equal(ContentId.Parse("core:dojo/cheonwon_war_college"), world.DojoDefs[offer.Dojo].Id);
        Assert.Equal(world.RoadItineraries(hero, to)[0].TravelTicks, offer.TravelTicks);
        Assert.Equal(before, Hash(world));
        Assert.Empty(world.DojosByRoad(hero, Ability.Valour)); // The ordinary local halls need no journey.

        DojoDef hall = world.DojoDefs[offer.Dojo];
        hero.Set(Ability.Command, hall.Cap);
        Assert.Contains(world.DojosByRoad(hero, Ability.Command), entry => entry.Dojo == offer.Dojo);
        HeroLife(world, hero).Practice[world.SkillIndex(hall.Curriculum!.Skill)] = LifeRecord.LevelPractice[LifeRecord.MaxLevel];
        Assert.Empty(world.DojosByRoad(hero, Ability.Command));
    }

    [Theory]
    [InlineData(107UL)]
    [InlineData(149UL)]
    public void AStudentSeesTheAffordableBranchWhenATollPricesOutTheClosestSchool(ulong seed)
    {
        Simulation<CampaignWorld> simulation = Border(seed);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int from = world.LandRegions.First(region => world.LinksOf(region).Count(next => world.WayBetween(region, next) >= 0
            && !world.IsSea(next)) >= 2);
        int[] twoTowns = world.LinksOf(from).Where(next => !world.IsSea(next) && world.WayBetween(from, next) >= 0).Take(2).ToArray();
        hero.Region = from;
        hero.Set(Ability.Command, 30);
        world.Regions[from].Owner = 0;
        Explorer chart = world.ExplorerOf(hero.Id)!;
        Array.Clear(chart.Regions);
        chart.Regions[from] = RegionKnowledge.Visited;
        foreach (int town in twoTowns)
        {
            world.Regions[town].Owner = 1;
            chart.Regions[town] = RegionKnowledge.Known;
        }
        foreach (Way way in world.Ways)
            way.Toll = 0;
        int school = world.DojoIndexOf(ContentId.Parse("core:dojo/cheonwon_war_college"));
        long start = CampaignWorld.TicksPerDay - CampaignWorld.TicksPerHour;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, (int)start);
        DojoDef hall = world.DojoDefs[school];
        hero.Silver = CampaignWorld.DojoFee(hero, hall);
        var fast = world.KnownRoadTravelEstimates(hero);
        int near = twoTowns.OrderBy(town => fast[town].Ticks).ThenBy(town => town).First();
        int farther = twoTowns.Single(town => town != near);
        Way gate = world.Ways[world.WayBetween(from, near)];
        gate.Paved = true;
        gate.TollBy = 1;
        gate.Toll = 2;
        ulong before = Hash(world);

        DojoJourney[] offers = world.DojosByRoad(hero, Ability.Command).Where(entry => entry.Dojo == school).ToArray();
        Assert.Equal(new[] { farther, near }, offers.Select(entry => entry.Region));
        DojoJourney affordable = offers[0], closest = offers[1];
        Assert.Equal(0, affordable.GateToll);
        Assert.Equal(6, closest.GateToll);
        Assert.Equal(hero.Silver, affordable.TotalSilver);
        Assert.Equal(6, closest.SilverShortfall(hero.Silver));
        Assert.Equal(world.RoadItineraries(hero, near)[0].GateToll, closest.GateToll);
        Assert.Equal(before, Hash(world));

        hero.Silver += closest.GateToll;
        Assert.Equal(new[] { near, farther }, world.DojosByRoad(hero, Ability.Command)
            .Where(offer => offer.Dojo == school).Select(offer => offer.Region));
        hero.Silver -= closest.GateToll;

        int arrivalTick = (int)(start + affordable.TravelTicks);
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, arrivalTick);
        hero.Region = affordable.Region;
        DojoCourse course = world.BeginCourse(hero, school);
        Assert.Equal(affordable.CourseDays, course.DueDay - course.StartDay);
        Assert.Equal((long)course.DueDay * CampaignWorld.TicksPerDay, start + affordable.CompletionTicks);
        Assert.Equal(0, hero.Silver);
    }

    [Fact]
    public void ACourseUnderWayIsDeterministicAndSurvivesSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 105, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            hero.Silver = 1000;
            int dojo = simulation.World.DojosAt(simulation.World.LocationOf(hero))[0];
            hero.Set(CampaignWorld.DojoAbility(simulation.World.DojoDefs[dojo]), 60);
            simulation.Submit(new TrainAtDojoCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Dojo = dojo });
            StepDays(simulation, 2);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        int heroId = one.World.People.First(p => one.World.IsHero(p.Id)).Id;
        Assert.NotNull(one.World.CourseOf(heroId));
        Assert.Equal(one.World.CourseOf(heroId), restored.CourseOf(heroId));
        WorldInvariants.Check(one.World, one.World.Day);
    }

    [Theory]
    [InlineData(201UL, "hanmoe_mountain_hall", "fierce", 0, false)]
    [InlineData(377UL, "cheonwon_war_college", "bannerwise", 1, false)]
    [InlineData(509UL, "hanmoe_mountain_hall", "fierce", 0, true)]
    public void ACompletedCurriculumCanTeachATechniqueThroughAnExistingSavedCourse(
        ulong seed, string school, string signature, int faction, bool abandon)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Region = world.CapitalOf(faction);
        int index = world.DojoIndexOf(ContentId.Parse($"core:dojo/{school}"));
        DojoDef hall = world.DojoDefs[index];
        Assert.Contains(index, world.DojosAt(hero.Region));
        DojoCurriculum curriculum = hall.Curriculum!;
        SkillPathDef path = Content.Value.SkillPathList.Single(option => option.Id.Name == signature);
        Soul soul = world.SoulOf(hero.Id)!;
        Array.Fill(soul.Facets, (sbyte)0);
        soul.Facets[(int)path.Facet] = 95;
        int skill = world.SkillIndex(curriculum.Skill);
        int requirement = LifeRecord.LevelPractice[path.Technique!.RequiredLevel];
        HeroLife(world, hero).Practice[skill] = requirement - curriculum.Points;
        int before = HeroLife(world, hero).Practice[skill];
        Assert.False(world.KnowsTechnique(hero, path.Id));

        Ability ability = CampaignWorld.DojoAbility(hall);
        hero.Set(ability, hall.Cap);
        hero.Silver = 1_000;
        Assert.Equal(0, CampaignWorld.DojoGain(hero, hall));
        Assert.Equal(new DojoPractice(skill, curriculum.Points), world.DojoPracticeOf(hero, hall));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        simulation.Submit(new TrainAtDojoCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Dojo = index });
        simulation.Step();
        DojoCourse course = Assert.IsType<DojoCourse>(world.CourseOf(hero.Id));
        Assert.Equal(before, HeroLife(world, hero).Practice[skill]);

        var save = new SimWriter();
        world.Save(save);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(save.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        simulation = new Simulation<CampaignWorld>(restored);
        hero = restored.CharacterById(hero.Id)!;
        if (abandon)
        {
            hero.Region = restored.LinksOf(course.Region).First(region => !restored.IsSea(region));
            StepDays(simulation, 1);
            Assert.Equal(before, HeroLife(restored, hero).Practice[skill]);
            Assert.False(restored.KnowsTechnique(hero, path.Id));
            Assert.Null(restored.CourseOf(hero.Id));
            return;
        }

        int end = course.DueDay * CampaignWorld.TicksPerDay;
        while (restored.Tick < end)
            simulation.Step();
        Assert.Equal(hall.Cap, hero.Get(ability));
        Assert.Equal(requirement, HeroLife(restored, hero).Practice[skill]);
        Assert.True(restored.KnowsTechnique(hero, path.Id));
        CampaignEvent receipt = Assert.Single(restored.Events, entry => entry.Kind == CampaignEventKind.TrainingCompleted);
        Assert.Equal(new DojoPractice(skill, curriculum.Points), receipt.DojoPractice);
        Assert.Equal(0, receipt.Amount);
        Assert.Contains(restored.Events, entry => entry.Kind == CampaignEventKind.GeneralTechniqueLearned
            && entry.TechniqueName == path.Technique.Skill.Names);
        Assert.Equal(0, HeroLife(restored, hero).Practice.Where((_, i) => i != skill).Sum());

        GeneralTraining learned = restored.GeneralTrainingForPractice(hero, curriculum.Skill)!;
        Assert.Equal(learned.Signature, receipt.TechniqueLearned);
        Assert.Null(receipt.TechniqueAdvance);
        restored.ClearEvents();
        HeroLife(restored, hero).Practice[skill] = learned.NextPractice - 1;
        simulation.Submit(new TrainAtDojoCommand { Tick = restored.Tick, PlayerId = player, Sequence = 2, Dojo = index });
        simulation.Step();
        DojoCourse second = Assert.IsType<DojoCourse>(restored.CourseOf(hero.Id));
        while (restored.Day < second.DueDay)
            simulation.Step();
        GeneralTraining advanced = restored.GeneralTrainingForPractice(hero, curriculum.Skill)!;
        Assert.True(advanced.Signature.Rank > learned.Signature.Rank);
        CampaignEvent advancedReceipt = Assert.Single(restored.Events, entry => entry.Kind == CampaignEventKind.TrainingCompleted);
        Assert.Null(advancedReceipt.TechniqueLearned);
        Assert.Equal(new TechniqueAdvance(learned.Signature, advanced.Signature), advancedReceipt.TechniqueAdvance);
        Assert.Contains(restored.Events, entry => entry.Kind == CampaignEventKind.GeneralTechniqueAdvanced
            && entry.TechniqueAdvance?.Current.Rank == advanced.Signature.Rank);
        WorldInvariants.Check(restored, restored.Day);
    }

    private static LifeRecord HeroLife(CampaignWorld world, Character hero) =>
        world.LifeOf(hero.Id) ?? (LifeRecord)typeof(CampaignWorld).GetMethod("Life",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(world, [hero])!;

    private static Character Claim(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && !world.IsSea(p.Region)
            && world.Regions[p.Region].Owner >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id });
        simulation.Step();
        return hero;
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
