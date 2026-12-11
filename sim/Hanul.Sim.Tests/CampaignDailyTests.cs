using System.Linq;
using Hanul.Shared.Presentation;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The made hero and the daily life: a setup becomes the same person every time, a free hero eats and sleeps on their
/// own when they have silver, sleeps rough and frets when they have none, and lodging, dining and sleeping are commands
/// with obstacles. The state round-trips through save and load.
/// </summary>
public sealed class CampaignDailyTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    private static HeroSetup Setup(int silver = HeroSetup.StartingSilver) => new()
    {
        GivenName = "서리",
        FamilyName = "달내",
        Culture = Cheonwon,
        Sex = Sex.Female,
        Age = 19,
        Abilities = new[] { 70, 45, 55, 30, 50 },
        TraitA = CharacterTrait.Brave,
        TraitB = CharacterTrait.Wanderer,
        Silver = silver,
    };

    [Fact]
    public void TheSetupHeroStandsInTheWorldAsMadeAndTwoWorldsFromItHashAlike()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 11, Hanmoe, Cheonwon).WithHero(Setup());
        CampaignWorld world = CampaignWorld.Create(setup);
        Assert.True(world.CreatedHero >= 0, "no hero was made");
        Character hero = world.CharacterById(world.CreatedHero)!;
        Assert.Equal("서리", hero.GivenName);
        Assert.Equal("달내", hero.FamilyName);
        Assert.Equal(Cheonwon, hero.Culture);
        Assert.Equal(Sex.Female, hero.Sex);
        Assert.Equal(19, hero.AgeAt(world.Day, world.DaysPerYear));
        Assert.Equal(CharacterPost.Drifter, hero.Post);
        Assert.Equal(-1, hero.Faction);
        Assert.Equal(70, hero.Get(Ability.Valour));
        Assert.Equal(30, hero.Get(Ability.Governance));
        Assert.Equal(CharacterTrait.Brave, hero.TraitA);
        Assert.Equal(CharacterTrait.Wanderer, hero.TraitB);
        Assert.Equal(HeroSetup.StartingSilver, hero.Silver);
        Assert.True(hero.Region >= 0 && world.RegionData(hero.Region).Culture == Cheonwon, "the hero does not start on their culture's land");
        Assert.True(hero.House >= 0 && world.Houses[hero.House].Name == "달내", "the hero has no house of their name");
        Assert.Equal(hero.Region, world.HomeOf(hero));
        WorldInvariants.Check(world, world.Day);

        Assert.Equal(Hash(world), Hash(CampaignWorld.Create(setup)));
        Assert.NotEqual(Hash(world), Hash(CampaignWorld.Create(setup.WithHero(null))));

        HeroSetup origin = Setup() with { Origin = world.RegionData(0).Id };
        CampaignWorld placed = CampaignWorld.Create(setup.WithHero(origin));
        Assert.Equal(0, placed.CharacterById(placed.CreatedHero)!.Region);
    }

    [Fact]
    public void ASetupThatBreaksTheRulesIsRefused()
    {
        ContentDatabase content = Content.Value;
        Assert.Null(Setup().Validate(content));
        Assert.Equal("name", (Setup() with { GivenName = " " }).Validate(content));
        Assert.Equal("points", (Setup() with { Abilities = new[] { 85, 85, 85, 85, 85 } }).Validate(content));
        Assert.Equal("abilities", (Setup() with { Abilities = new[] { 90, 10, 10, 10, 10 } }).Validate(content));
        Assert.Equal("age", (Setup() with { Age = 12 }).Validate(content));
        Assert.Equal("traits", (Setup() with { TraitB = CharacterTrait.Brave }).Validate(content));
        Assert.Equal("culture", (Setup() with { Culture = ContentId.Parse("core:culture/nowhere") }).Validate(content));
        Assert.Throws<ArgumentException>(() => CampaignWorld.Create(CampaignSetup.BorderWar(content, 1, Hanmoe, Cheonwon).WithHero(Setup() with { Age = 9 })));
    }

    [Fact]
    public void AFreeHeroWithSilverEatsWhenHungryAndTurnsInAtNightUnderARoof()
    {
        Simulation<CampaignWorld> simulation = Border(21, Setup());
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        int silver = hero.Silver;

        // Through the first evening: they get hungry, buy a meal, and at the bed hour pay for a room and sleep.
        while (world.HourOfDay != CampaignWorld.BedHour + 1)
        {
            simulation.Step();
        }

        DailyRecord record = world.DailyOf(hero.Id)!;
        Assert.True(record.Meals >= 1, "the hero never ate");
        Assert.True(world.IsAsleep(hero), "the hero is not asleep after the bed hour");
        Assert.False(record.RoughSleep, "the hero slept rough with silver in their purse");
        Assert.True(world.IsBusy(hero), "sleep does not keep the hero busy");
        Assert.Equal("asleep", world.DailyObstacle(hero));
        Assert.True(hero.Silver < silver, "sleep and meals cost nothing");
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Slept && e.CharacterA == hero.Id && e.Value == 1);
        int tired = record.Fatigue;

        while (world.IsAsleep(hero))
        {
            simulation.Step();
        }

        Assert.True(record.Fatigue < tired, "a night's sleep did not rest the hero");
        Assert.Equal(6, world.HourOfDay);
        Assert.Null(world.DailyObstacle(hero));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.WokeUp && e.CharacterA == hero.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ABrokeHeroSleepsRoughGoesHungryAndFrets()
    {
        Simulation<CampaignWorld> simulation = Border(22, Setup(silver: 0));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        hero.Fame = 5;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        // Driven from the family home too: nowhere to sleep but the street.
        world.DailyOf(hero.Id)!.Home = -1;
        int stress = hero.Stress;
        for (int day = 0; day < 4; day++)
        {
            // Whatever copper the day brings is gone again: a beggar's purse.
            StepDays(simulation, 1);
            hero.Silver = 0;
        }

        DailyRecord record = world.DailyOf(hero.Id)!;
        Assert.True(record.Meals <= 1, $"a penniless hero ate {record.Meals} times");
        Assert.True(record.RoughNights >= 3, $"only {record.RoughNights} rough nights in four days");
        Assert.Equal(CampaignWorld.MaxNeed, record.Hunger);
        Assert.True(record.StarvingDays >= 2, "the hunger never became starving");
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Hungry && e.CharacterA == hero.Id && e.Value == 1);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Hungry && e.CharacterA == hero.Id && e.Value == 2);
        Assert.Equal(1, world.Events.Count(e => e.Kind == CampaignEventKind.Hungry && e.CharacterA == hero.Id && e.Value == 2 && e.Tick < world.Tick - CampaignWorld.TicksPerDay));
        Assert.True(hero.Stress > stress, "going hungry under the sky did not weigh on the hero");
        Assert.True(hero.Fame < 5, "starving in the street cost no face");
        Assert.Equal(0, hero.Silver);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void LodgingDiningAndSleepingAreCommandsWithObstacles()
    {
        Simulation<CampaignWorld> simulation = Border(23, Setup());
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        int where = world.LocationOf(hero);
        int price = world.InnPrice(where);
        int silver = hero.Silver;

        Submit(simulation, hero, ref sequence, (t, p, q) => new LodgeCommand { Tick = t, PlayerId = p, Sequence = q, Nights = 3 });
        DailyRecord record = world.DailyOf(hero.Id)!;
        Assert.Equal(silver - price * 3, hero.Silver);
        Assert.Equal(where, record.LodgedRegion);
        Assert.Equal(world.Day + 2, record.LodgedUntilDay);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Lodged && e.Amount == 3);

        record.Hunger = 80;
        hero.Stress = 10;
        silver = hero.Silver;
        Submit(simulation, hero, ref sequence, (t, p, q) => new DineCommand { Tick = t, PlayerId = p, Sequence = q });
        Assert.Equal(0, record.Hunger);
        Assert.Equal(8, hero.Stress);
        Assert.Equal(silver - CampaignWorld.DinnerPrice, hero.Silver);
        Assert.Equal("busy", world.DailyObstacle(hero));
        while (world.IsBusy(hero))
        {
            simulation.Step();
        }

        record.Fatigue = 50;
        Submit(simulation, hero, ref sequence, (t, p, q) => new SleepCommand { Tick = t, PlayerId = p, Sequence = q, Hours = 4 });
        Assert.True(world.IsAsleep(hero), "the hero did not lie down");
        Assert.False(record.RoughSleep, "the paid room was not used");
        Assert.Equal("asleep", world.DineObstacle(hero));
        silver = hero.Silver;
        Submit(simulation, hero, ref sequence, (t, p, q) => new DineCommand { Tick = t, PlayerId = p, Sequence = q });
        Assert.Equal(silver, hero.Silver);
        while (world.IsAsleep(hero))
        {
            simulation.Step();
        }

        Assert.True(record.Fatigue < 50, "four hours of sleep rested nothing");

        hero.Silver = 0;
        Assert.Equal("silver", world.DineObstacle(hero));
        Assert.Equal("silver", world.LodgeObstacle(hero, 1));
        Assert.Equal("nights", world.LodgeObstacle(hero, 0));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroAtTheHeadOfAnArmyFeelsNoNeeds()
    {
        Simulation<CampaignWorld> simulation = Border(24, Setup(silver: 400));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        StepDays(simulation, 1);
        while (world.IsAsleep(hero))
        {
            simulation.Step();
        }

        int region = hero.Region;
        UnitType unit = world.RecruitsOf(region).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();
        world.Regions[region].Recruits = 40;
        hero.Silver = Math.Max(hero.Silver, CampaignWorld.RecruitPrice(unit) * 10 + 50);
        Assert.Null(world.RaiseObstacle(hero, unit.Id, 10));
        Submit(simulation, hero, ref sequence, (t, p, q) => new RaiseBandCommand { Tick = t, PlayerId = p, Sequence = q, CharacterId = hero.Id, Unit = unit.Id, Count = 10 });
        Assert.Equal(CharacterPost.Captain, hero.Post);
        Assert.Equal("army", world.DailyObstacle(hero));

        DailyRecord record = world.DailyOf(hero.Id)!;
        record.Hunger = 90;
        record.Fatigue = 90;
        StepDays(simulation, 1);
        Assert.Equal(0, record.Hunger);
        Assert.Equal(0, record.Fatigue);
        Assert.False(world.IsAsleep(hero), "the camp put the captain to sleep");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TheDailyLifeSurvivesSaveAndLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 25, Hanmoe, Cheonwon).WithHero(Setup());
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        Submit(simulation, hero, ref sequence, (t, p, q) => new LodgeCommand { Tick = t, PlayerId = p, Sequence = q, Nights = 2 });
        StepDays(simulation, 2);
        Assert.True(world.DailyOf(hero.Id)!.Nights >= 2, "no nights were slept");

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.CreatedHero, restored.CreatedHero);
        Assert.Equal(world.DailyOf(hero.Id)!.Fatigue, restored.DailyOf(hero.Id)!.Fatigue);

        restored.DailyOf(hero.Id)!.Hunger++;
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    [Fact]
    public void AMadeHeroLivesASeasonAndAWorldLoadedHalfwayWalksTheSameRoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 26, Hanmoe, Cheonwon).WithHero(Setup(silver: 60));
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        StepDays(simulation, 45);
        WorldInvariants.Check(world, world.Day);

        // A save taken halfway through, loaded into a fresh world, must walk on to the same day 90 as the unbroken run.
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        var resumed = new Simulation<CampaignWorld>(restored);
        StepDays(simulation, 45);
        StepDays(resumed, 45);
        Assert.Equal(Hash(world), Hash(restored));
        WorldInvariants.Check(world, world.Day);

        DailyRecord record = world.DailyOf(hero.Id)!;
        Assert.True(record.Nights >= 60, $"only {record.Nights} nights slept in 90 days");
        Assert.True(record.Meals >= 30, $"only {record.Meals} meals in 90 days");
        Assert.InRange(record.Hunger, 0, CampaignWorld.MaxNeed);
        Assert.InRange(record.Fatigue, 0, CampaignWorld.MaxNeed);
        Assert.True(hero.Silver >= 0, "the purse went negative");
    }

    [Fact]
    public void ARulerOrAGeneralOfTheWorldCanBePlayedWithNeedsAndTheWorldKeepsItsShape()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 25, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Character ruler = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Ruler);
        Character general = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General && p.Faction != ruler.Faction);
        int sequence = 0;
        Claim(simulation, ruler, ref sequence);
        Claim(simulation, general, ref sequence);
        Assert.NotNull(world.DailyOf(ruler.Id));
        StepDays(simulation, 30);
        Assert.True(world.IsHero(ruler.Id) && world.IsHero(general.Id));
        if (ruler.IsAlive)
        {
            Assert.Equal(CharacterPost.Ruler, ruler.Post);
        }

        WorldInvariants.Check(world, world.Day);
        ulong before = Hash(world);
        var copy = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 25, Hanmoe, Cheonwon)));
        int again = 0;
        Claim(copy, copy.World.CharacterById(ruler.Id)!, ref again);
        Claim(copy, copy.World.CharacterById(general.Id)!, ref again);
        StepDays(copy, 30);
        Assert.Equal(before, Hash(copy.World));
    }

    private static Simulation<CampaignWorld> Border(ulong seed, HeroSetup hero) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon).WithHero(hero)));

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    public void AnInnStopCanReplaceALongerRoadCampAndTheRiderLeavesAfterWaking(int hours)
    {
        var simulation = Border(32, Setup());
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        while (world.HourOfDay < 16)
            simulation.Advance();

        var road = (from place in world.LandRegions.Where(world.HasTown)
                    from next in world.LinksOf(place)
                    let ticks = world.RideTicks(hero, place, next)
                    where !world.IsSea(next) && ticks > 12 * CampaignWorld.TicksPerHour && ticks <= 19 * CampaignWorld.TicksPerHour
                    select (From: place, To: next)).First();
        hero.Region = road.From;
        world.Ways[world.WayBetween(road.From, road.To)].Camp = 0;
        DailyRecord daily = world.DailyOf(hero.Id)!;
        daily.Fatigue = CampaignWorld.SleepyFatigue + 20;
        daily.Home = road.From;
        Assert.Equal(0, world.ForecastRoadInnStop(hero, [road.To], 0)?.Silver);
        daily.Home = -1;
        hero.Silver = 0;
        Assert.Null(world.ForecastRoadInnStop(hero, [road.To], 0));
        hero.Silver = 50;
        int before = world.Tick;
        ulong hash = Hash(world);
        var direct = world.ForecastPinnedRoad(hero, [road.To], 0, world.Tick)!.Value;
        var shortRest = Assert.IsType<RoadInnStop>(world.ForecastRoadInnStop(hero, [road.To], 0, hours: 2));
        var regularRest = Assert.IsType<RoadInnStop>(world.ForecastRoadInnStop(hero, [road.To], 0));
        var longRest = Assert.IsType<RoadInnStop>(world.ForecastRoadInnStop(hero, [road.To], 0, hours: 8));
        var stop = Assert.IsType<RoadInnStop>(world.ForecastRoadInnStop(hero, [road.To], 0, hours));
        Assert.Equal(hours, stop.Hours);
        Assert.Equal(world.InnPrice(road.From), stop.Silver);
        Assert.Equal(stop.Silver, shortRest.Silver);
        Assert.Null(world.ForecastRoadInnStop(hero, [road.To], 0, hours: 0));
        Assert.Null(world.ForecastRoadInnStop(hero, [road.To], 0, hours: 17));
        Assert.NotNull(direct.FirstCamp);
        Assert.NotNull(shortRest.NextLegCamp);
        Assert.Null(regularRest.NextLegCamp);
        Assert.Null(longRest.NextLegCamp);
        Assert.True(regularRest.TravelTicks < direct.Ticks);
        Assert.True(regularRest.TravelTicks < shortRest.TravelTicks);
        Assert.True(regularRest.TravelTicks < longRest.TravelTicks);
        Assert.True(longRest.FatigueAfter < regularRest.FatigueAfter);
        Assert.Equal(hash, Hash(world));

        Submit(simulation, hero, ref sequence, (t, p, q) => new SleepCommand
        {
            Tick = t, PlayerId = p, Sequence = q, Hours = stop.Hours,
        });
        Assert.Equal(stop.Wake, daily.SleepUntil);
        Assert.Equal(50 - stop.Silver, hero.Silver);
        Assert.Equal("asleep", world.TravelObstacle(hero, road.To));
        Submit(simulation, hero, ref sequence, (t, p, q) => new TravelCommand
        {
            Tick = t, PlayerId = p, Sequence = q, Region = road.To,
        });
        Assert.True(hero.TravelTo < 0);
        while (world.Tick < stop.Wake)
            simulation.Advance();
        Assert.Equal(stop.FatigueAfter, daily.Fatigue);
        Assert.Null(world.TravelObstacle(hero, road.To));
        int arrivalAtWake = world.Tick + world.RideTicks(hero, road.From, road.To);
        // The road can change overnight, so the last quote uses conditions at departure.
        Assert.InRange(Math.Abs(arrivalAtWake - (before + stop.TravelTicks!.Value)), 0, CampaignWorld.TicksPerHour - 1);
        Submit(simulation, hero, ref sequence, (t, p, q) => new TravelCommand
        {
            Tick = t, PlayerId = p, Sequence = q, Region = road.To,
        });
        Assert.Equal(arrivalAtWake, hero.ArriveTick);
    }

    [Theory]
    [InlineData(RoadRestStopKind.PublicWell, false)]
    [InlineData(RoadRestStopKind.TeaHouse, true)]
    public void ARecordedRestStopChangesThePinnedJourneyWithoutPayingAnInn(RoadRestStopKind kind, bool campsAfterRest)
    {
        var simulation = Border(32, Setup());
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        while (world.HourOfDay < 16)
            simulation.Advance();

        var road = (from place in world.LandRegions.Where(world.HasTown)
                    from next in world.LinksOf(place)
                    let ticks = world.RideTicks(hero, place, next)
                    where !world.IsSea(next) && ticks > 12 * CampaignWorld.TicksPerHour && ticks <= 19 * CampaignWorld.TicksPerHour
                    select (From: place, To: next)).First();
        hero.Region = road.From;
        hero.Silver = 0;
        world.Ways[world.WayBetween(road.From, road.To)].Camp = 0;
        DailyRecord daily = world.DailyOf(hero.Id)!;
        daily.Fatigue = CampaignWorld.SleepyFatigue + 9;
        daily.Home = daily.LodgedRegion = -1;
        var stop = new RoadRestStop(road.From, kind);
        int[] route = [road.To];
        Assert.Null(world.ForecastRoadRestStop(hero, stop, route, 0));
        world.ExplorerOf(hero.Id)!.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopRecorded, road.From, -1, (int)kind));
        Assert.Null(world.ForecastRoadInnStop(hero, route, 0));
        ulong before = Hash(world);
        PinnedRoadForecast direct = Assert.IsType<PinnedRoadForecast>(world.ForecastPinnedRoad(hero, route, 0, world.Tick));
        RoadInnStop quoted = Assert.IsType<RoadInnStop>(world.ForecastRoadRestStop(hero, stop, route, 0));
        Assert.Equal(before, Hash(world));
        Assert.Equal(stop, quoted.RecordedStop);
        Assert.Equal(0, quoted.Silver);
        Assert.NotNull(direct.FirstCamp);
        Assert.Equal(campsAfterRest, quoted.NextLegCamp.HasValue);
        if (!campsAfterRest)
            Assert.True(quoted.TravelTicks < direct.Ticks);
        Assert.Null(world.ForecastRoadRestStop(hero, stop, route, 1));

        Submit(simulation, hero, ref sequence, (tick, player, order) => new RestAtRoadStopCommand
        {
            Tick = tick, PlayerId = player, Sequence = order, Stop = stop,
        });
        Assert.Equal(quoted.Wake, daily.SleepUntil);
        Assert.Equal("asleep", world.TravelObstacle(hero, road.To));
        while (world.Tick < quoted.Wake)
            simulation.Advance();
        Assert.Equal(quoted.FatigueAfter, daily.Fatigue);
        Assert.Equal(0, hero.Silver);
        Assert.Null(world.ForecastRoadRestStop(hero, stop, route, 0));
        Assert.Equal(campsAfterRest, world.ForecastRoadCamp(hero, road.To).HasValue);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void CampProvisionAdviceCountsMealsBeforeBedtimeAndCanStockTheSaddlebag(bool kitchen, bool buy)
    {
        Simulation<CampaignWorld> simulation = Border(32, Setup());
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        while (world.HourOfDay < 15)
            simulation.Step();

        DailyRecord daily = world.DailyOf(hero.Id)!;
        daily.Fatigue = CampaignWorld.SleepyFatigue;
        daily.Hunger = CampaignWorld.AutoMealHunger;
        daily.Rations = 0;
        hero.Silver = 50;
        var road = (from place in world.LandRegions.Where(world.HasTown)
                    from next in world.LinksOf(place)
                    let ticks = world.RideTicks(hero, place, next)
                    where !world.IsSea(next) && ticks > 12 * CampaignWorld.TicksPerHour
                        && ticks <= 19 * CampaignWorld.TicksPerHour
                    select (From: place, To: next)).First();
        hero.Region = road.From;
        int way = world.WayBetween(road.From, road.To);
        world.Ways[way].Camp = 0;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.Journal.Add(new JournalEntry(world.Day, JournalKind.BanditReport, road.From, -1, way));

        if (kitchen)
        {
            var kitchens = (Dictionary<int, SagaRoadMeal>)typeof(CampaignWorld)
                .GetField("_sagaRoadMeals", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .GetValue(world)!;
            kitchens[road.From] = new SagaRoadMeal(2, 0);
            world.Regions[road.From].Food = 140;
        }

        var quote = Assert.IsType<RoadDepartureQuote>(world.QuoteRoadDeparture(hero, road.To));
        Assert.Equal(1, quote.Rations);
        Assert.Equal(kitchen ? 1 : 0, quote.GivenRations);
        Assert.Equal(kitchen ? 0 : 1, quote.BoughtRations);

        ulong before = Hash(world);
        var empty = Assert.IsType<RoadCampSupplies>(world.ForecastRoadCampSupplies(hero, road.To));
        Assert.Equal(0, empty.RationsAtBedtime);
        Assert.Equal(2, empty.CanBuyBeforeLeaving);
        Assert.Equal(1, empty.MoreMealsNeeded);
        Assert.True(empty.TheftRisk);
        Assert.Equal(world.Day, empty.BanditReportDay);
        Assert.Equal(before, Hash(world));

        if (buy)
        {
            Submit(simulation, hero, ref sequence, (t, p, q) => new PackCommand
            {
                Tick = t, PlayerId = p, Sequence = q, Meals = empty.CanBuyBeforeLeaving,
            });
            var packed = Assert.IsType<RoadCampSupplies>(world.ForecastRoadCampSupplies(hero, road.To));
            Assert.Equal(1, packed.RationsAtBedtime);
            Assert.False(packed.TheftRisk);
            Assert.Equal(0, packed.CanBuyBeforeLeaving);
            Assert.Equal(0, packed.MoreMealsNeeded);
        }
        explorer.Journal.Add(new JournalEntry(world.Day, JournalKind.BanditCampCleared, road.From, -1, way));
        Assert.Null(world.ForecastRoadCampSupplies(hero, road.To)?.BanditReportDay);

        Submit(simulation, hero, ref sequence, (t, p, q) => new TravelCommand { Tick = t, PlayerId = p, Sequence = q, Region = road.To });
        Assert.Equal(kitchen && !buy, world.Events.Any(e => e.Kind == CampaignEventKind.RoadMealGiven));
        int expected = buy ? 1 : 0;
        Assert.Equal(expected, world.ForecastRoadCampSupplies(hero, road.To)?.RationsAtBedtime);
        while (world.HourOfDay < CampaignWorld.BedHour)
            simulation.Step();
        Assert.NotNull(world.RoadRestUntil(hero));
        Assert.Equal(expected, daily.Rations);
        Assert.Equal(!buy, daily.RoughSleep);
    }

    [Fact]
    public void ARealRoadCampKeepsTheRiderInPlaceAndContinuesAfterReload()
    {
        Simulation<CampaignWorld> simulation = Border(32, Setup());
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        while (world.HourOfDay < CampaignWorld.BedHour - 1)
        {
            simulation.Step();
        }

        int from = hero.Region;
        int next = world.LinksOf(from).Where(region => !world.IsSea(region))
            .OrderByDescending(region => world.RideTicks(hero, from, region)).First();
        world.Ways[world.WayBetween(from, next)].Camp = 0;
        DailyRecord daily = world.DailyOf(hero.Id)!;
        daily.Fatigue = 0;
        Assert.Null(world.ForecastRoadCamp(hero, next));
        daily.Fatigue = CampaignWorld.SleepyFatigue - CampaignWorld.FatiguePerHour;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Array.Clear(explorer.Regions);
        explorer.Regions[from] = RegionKnowledge.Visited;
        explorer.Regions[next] = RegionKnowledge.Known;
        ulong beforeAdvice = Hash(world);
        RoadCampForecast forecast = Assert.IsType<RoadCampForecast>(world.ForecastRoadCamp(hero, next));
        RoadItinerary advice = Assert.Single(world.RoadItineraries(hero, next));
        Assert.Equal(forecast, advice.FirstCamp);
        Assert.Equal(world.RideTicks(hero, from, next) + forecast.RestTicks, advice.TravelTicks);
        Assert.Equal(beforeAdvice, Hash(world));
        Submit(simulation, hero, ref sequence, (t, p, q) => new TravelCommand { Tick = t, PlayerId = p, Sequence = q, Region = next });
        Assert.Equal(next, hero.TravelTo);
        Assert.Equal(forecast, world.ForecastRoadCamp(hero));
        Assert.True(MapWalkDistance.ShouldWalkOnLand(true, world.IsHalted(hero), world.RoadRestUntil(hero).HasValue));
        int originalArrival = hero.ArriveTick;
        while (world.HourOfDay < CampaignWorld.BedHour)
        {
            simulation.Step();
        }

        int wake = Assert.IsType<int>(world.RoadRestUntil(hero));
        Assert.Equal(forecast.Bedtime, world.Tick);
        Assert.Equal(forecast.Wake, wake);
        int progress = Assert.IsType<int>(world.RecordedRoadProgress(hero));
        Assert.True(wake > world.Tick);
        Assert.False(world.IsHalted(hero));
        Assert.False(MapWalkDistance.ShouldWalkOnLand(true, world.IsHalted(hero), world.RoadRestUntil(hero).HasValue));
        Assert.Null(world.ForecastRoadCamp(hero));

        var save = new SimWriter();
        world.Save(save);
        Simulation<CampaignWorld> replay = Border(32, Setup());
        replay.World.Load(new SimReader(save.WrittenMemory));
        Character restored = replay.World.CharacterById(hero.Id)!;
        Assert.Equal(wake, replay.World.RoadRestUntil(restored));
        Assert.False(MapWalkDistance.ShouldWalkOnLand(true, replay.World.IsHalted(restored), replay.World.RoadRestUntil(restored).HasValue));
        while (world.Tick < wake)
        {
            simulation.Step();
            replay.Step();
            if (world.Tick < wake)
            {
                Assert.Equal(progress, world.RecordedRoadProgress(hero));
            }
        }

        Assert.Equal(originalArrival + CampaignWorld.NightHours * CampaignWorld.TicksPerHour, hero.ArriveTick);
        Assert.Equal(hero.ArriveTick, restored.ArriveTick);
        Assert.Equal(from, hero.Region);
        Assert.Null(world.RoadRestUntil(hero));
        Assert.True(MapWalkDistance.ShouldWalkOnLand(true, world.IsHalted(hero), world.RoadRestUntil(hero).HasValue));
        Assert.Equal(Hash(world), Hash(replay.World));

        for (int i = 0; i < CampaignWorld.TicksPerHour; i++)
        {
            simulation.Step();
            replay.Step();
        }
        Assert.True(world.RecordedRoadProgress(hero) > progress);
        Assert.Equal(Hash(world), Hash(replay.World));

        ulong beforeActiveForecast = Hash(world);
        RoadCampForecast second = Assert.IsType<RoadCampForecast>(world.ForecastRoadCamp(hero));
        Assert.Equal(second, replay.World.ForecastRoadCamp(restored));
        Assert.Equal(beforeActiveForecast, Hash(world));
        while (world.Tick < second.Bedtime)
        {
            simulation.Advance();
        }
        Assert.Equal(second.Wake, world.RoadRestUntil(hero));
        Assert.Null(world.ForecastRoadCamp(hero));

        int deadline = hero.ArriveTick + second.RestTicks;
        while (hero.TravelTo >= 0 && world.Tick <= deadline)
        {
            simulation.Advance();
        }
        Assert.Equal(-1, hero.TravelTo);
        Assert.Equal(next, hero.Region);
        Assert.Null(world.ForecastRoadCamp(hero));
    }

    [Theory]
    [InlineData(19UL)]
    [InlineData(71UL)]
    public void TravellersCanKeepRidingOrRestoreTheCampAfterReload(ulong seed)
    {
        var (setup, simulation, hero) = BeforeARoadCamp(seed);
        CampaignWorld world = simulation.World;
        int sequence = 10;
        RoadCampChoices original = Assert.IsType<RoadCampChoices>(world.QuoteRoadCampChoices(hero));
        RoadCampForecast forecast = Assert.IsType<RoadCampForecast>(original.RegularCamp);
        Assert.NotNull(original.FatigueIfPressingOn);
        int destination = hero.TravelTo;
        int direct = hero.ArriveTick;
        Assert.Equal(direct - world.Tick + forecast.RestTicks, world.ForecastPinnedRoad(hero, [destination], 0, world.Tick)!.Value.Ticks);

        Submit(simulation, hero, ref sequence, (tick, player, order) => new ChooseRoadCampCommand
        {
            Tick = tick, PlayerId = player, Sequence = order, Way = original.Way,
            Departure = original.Departure - 1, Choice = RoadCampChoice.RidePastBedtime, Bedtime = forecast.Bedtime,
        });
        Assert.False(world.RoadCampDeferred(hero));
        Submit(simulation, hero, ref sequence, (tick, player, order) => new ChooseRoadCampCommand
        {
            Tick = tick, PlayerId = player, Sequence = order, Way = original.Way,
            Departure = original.Departure, Choice = RoadCampChoice.RidePastBedtime, Bedtime = forecast.Bedtime,
        });
        Assert.True(world.RoadCampDeferred(hero));
        Assert.Equal(direct - world.Tick, world.ForecastPinnedRoad(hero, [destination], 0, world.Tick)!.Value.Ticks);

        var snapshot = new SimWriter();
        world.Save(snapshot);
        var second = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        second.World.Load(new SimReader(snapshot.WrittenMemory));
        Character restored = second.World.CharacterById(hero.Id)!;
        Assert.Equal(Hash(world), Hash(second.World));
        RoadCampChoices afterReload = Assert.IsType<RoadCampChoices>(second.World.QuoteRoadCampChoices(restored));
        Assert.Equal(forecast.Bedtime, afterReload.DeferredBedtime);
        Assert.Equal(forecast, afterReload.RestoredCamp);
        Submit(second, restored, ref sequence, (tick, player, order) => new ChooseRoadCampCommand
        {
            Tick = tick, PlayerId = player, Sequence = order, Way = original.Way,
            Departure = original.Departure, Choice = RoadCampChoice.RestoreBedtime, Bedtime = forecast.Bedtime,
        });
        Assert.Equal(forecast, second.World.ForecastRoadCamp(restored));

        while (world.Tick < forecast.Bedtime)
            simulation.Step();
        while (second.World.Tick < forecast.Bedtime)
            second.Step();
        Assert.Null(world.RoadRestUntil(hero));
        Assert.Equal(forecast.Wake, second.World.RoadRestUntil(restored));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RodePastBedtime && e.CharacterA == hero.Id
            && e.Amount == CampaignWorld.RoadPressOnStress);
        Assert.DoesNotContain(second.World.Events, e => e.Kind == CampaignEventKind.RodePastBedtime && e.CharacterA == hero.Id);
        while (world.Tick <= direct)
            simulation.Step();
        Assert.Equal(destination, hero.Region);
        Assert.False(world.RoadCampDeferred(hero));
        Assert.Equal(0, world.RecentRoadLegs(hero.Id).First().HaltedTicks);
    }

    [Theory]
    [InlineData(21UL, true)]
    [InlineData(73UL, false)]
    public void AShortCampKeepsTheTravelProgressWhileFatigueFalls(ulong seed, bool packed)
    {
        var (setup, simulation, hero) = BeforeARoadCamp(seed);
        CampaignWorld world = simulation.World;
        DailyRecord needs = world.DailyOf(hero.Id)!;
        needs.Rations = packed ? 2 : 0;
        needs.Hunger = 0;
        needs.Fatigue = 64;
        RoadCampChoices choices = Assert.IsType<RoadCampChoices>(world.QuoteRoadCampChoices(hero));
        ShortRoadCamp plan = Assert.IsType<ShortRoadCamp>(choices.ShortCamp);
        Assert.Equal(!packed, plan.Rough);
        Assert.Equal(needs.Fatigue - 4 * (packed ? CampaignWorld.RestPerHour : CampaignWorld.RoughRestPerHour), plan.FatigueAfter);
        int progress = world.RecordedRoadProgress(hero)!.Value;
        int sequence = 10;
        Submit(simulation, hero, ref sequence, (tick, player, order) => new ChooseRoadCampCommand
        {
            Tick = tick, PlayerId = player, Sequence = order, Way = choices.Way,
            Departure = choices.Departure, Choice = RoadCampChoice.RestNow,
        });
        Assert.Equal(plan.Wake, world.RoadRestUntil(hero));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ShortRoadCamp && e.CharacterA == hero.Id);
        Assert.Null(world.QuoteRoadCampChoices(hero));

        var snapshot = new SimWriter();
        world.Save(snapshot);
        var replay = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        replay.World.Load(new SimReader(snapshot.WrittenMemory));
        Character restored = replay.World.CharacterById(hero.Id)!;
        while (world.Tick < plan.Wake)
        {
            simulation.Step();
            replay.Step();
            if (world.Tick < plan.Wake)
                Assert.Equal(progress, world.RecordedRoadProgress(hero));
        }
        Assert.Equal(plan.FatigueAfter, needs.Fatigue);
        Assert.Null(world.RoadRestUntil(hero));
        Assert.Equal(plan.Arrive, hero.ArriveTick + (world.ForecastRoadCamp(hero)?.RestTicks ?? 0));
        Assert.Equal(Hash(world), Hash(replay.World));
        Assert.Equal(restored.ArriveTick, hero.ArriveTick);
    }

    private static (CampaignSetup Setup, Simulation<CampaignWorld> Simulation, Character Hero) BeforeARoadCamp(ulong seed)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, CampaignSetup.DefaultScenario, seed).WithHero(Setup());
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        while (world.Tick < (CampaignWorld.BedHour - 4) * CampaignWorld.TicksPerHour + 2)
            simulation.Step();

        var leg = (from origin in world.LandRegions
                   from destination in world.LinksOf(origin)
                   let way = world.WayBetween(origin, destination)
                   where way >= 0 && !world.IsSea(destination) && !world.WildOf(world.Ways[way]).Tidal
                       && world.EstimateRoadLegTicks(hero, origin, destination, world.Tick) is int ticks
                       && ticks >= 10 * CampaignWorld.TicksPerHour && ticks <= 18 * CampaignWorld.TicksPerHour
                   select (Origin: origin, Destination: destination, Way: way)).First();
        hero.Region = leg.Origin;
        world.Ways[leg.Way].Camp = 0;
        world.DailyOf(hero.Id)!.Fatigue = 41;
        Submit(simulation, hero, ref sequence, (tick, player, order) =>
            new TravelCommand { Tick = tick, PlayerId = player, Sequence = order, Region = leg.Destination });
        Assert.Equal(leg.Destination, hero.TravelTo);
        return (setup, simulation, hero);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ATravellerCanRestAboardAndDisembarkWithoutStoppingTheBoat(bool landfallBeforeWake, bool legacySleepTimer)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, ContentId.Parse("core:scenario/five_continents"), 701);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Faction < 0 && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        int harbour = world.RegionIndexOf(ContentId.Parse("core:region/namapalace"));
        int sea = world.RegionIndexOf(ContentId.Parse("core:region/sea_blue_dawn_sea"));
        hero.Region = landfallBeforeWake ? sea : harbour;
        int destination = landfallBeforeWake ? harbour : sea;
        int departureHour = landfallBeforeWake ? 11 : CampaignWorld.BedHour - 1;
        while (world.HourOfDay < departureHour)
        {
            simulation.Advance();
        }
        DailyRecord daily = world.DailyOf(hero.Id)!;
        daily.Fatigue = CampaignWorld.SleepyFatigue - CampaignWorld.FatiguePerHour;
        Submit(simulation, hero, ref sequence, (t, p, q) => new TravelCommand { Tick = t, PlayerId = p, Sequence = q, Region = destination });
        Assert.Equal(destination, hero.TravelTo);
        int arrival = hero.ArriveTick;
        world.ClearEvents();
        while (world.HourOfDay < CampaignWorld.BedHour)
        {
            simulation.Advance();
        }

        int wake = Assert.IsType<int>(world.SeaRestUntil(hero));
        Assert.Equal(landfallBeforeWake, arrival < wake);
        Assert.Null(world.RoadRestUntil(hero));
        Assert.False(world.IsBusy(hero));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RestedAfloat && e.CharacterA == hero.Id);
        Assert.DoesNotContain(world.Events, e => e.CharacterA == hero.Id
            && e.Kind is CampaignEventKind.Camped or CampaignEventKind.Robbed);
        int progress = Assert.IsType<int>(world.RecordedRoadProgress(hero));
        int fatigue = daily.Fatigue;
        if (legacySleepTimer)
        {
            world.LifeOrNew(hero).BusyUntil = wake;
        }

        var save = new SimWriter();
        world.Save(save);
        var loaded = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        loaded.World.Load(new SimReader(save.WrittenMemory));
        Character restored = loaded.World.CharacterById(hero.Id)!;
        Assert.Equal(wake, loaded.World.SeaRestUntil(restored));
        Assert.Equal(legacySleepTimer, loaded.World.IsBusy(restored));
        Assert.Equal(Hash(world), Hash(loaded.World));
        for (int i = 0; i < CampaignWorld.TicksPerHour; i++)
        {
            loaded.Advance();
        }
        Assert.Equal(arrival, restored.ArriveTick);
        Assert.True(loaded.World.RecordedRoadProgress(restored) > progress);
        Assert.True(loaded.World.DailyOf(hero.Id)!.Fatigue < fatigue);

        while (restored.TravelTo >= 0 && loaded.World.Tick <= arrival)
        {
            loaded.Advance();
        }
        Assert.Equal(arrival + 1, loaded.World.Tick);
        Assert.Equal(destination, restored.Region);
        Assert.Null(loaded.World.SeaRestUntil(restored));
        Assert.False(loaded.World.IsAsleep(restored));
        Assert.False(loaded.World.IsBusy(restored));
    }

    [Fact]
    public void AHeroRidingOutPacksRoadFoodEatsFromTheBagAndCampsAtNight()
    {
        Simulation<CampaignWorld> simulation = Border(31, Setup());
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        DailyRecord record = world.DailyOf(hero.Id)!;

        // Ride out in the morning with a full purse: the saddlebag is filled for the way.
        while (world.HourOfDay != 8)
        {
            simulation.Step();
        }

        // A companion rides along: the nights at the fire draw the two together.
        Character fellow = world.People.First(c => c.IsAlive && c.Id != hero.Id && c.Post == CharacterPost.Drifter && c.IsAdultAt(world.Day, world.DaysPerYear));
        fellow.Post = CharacterPost.Companion;
        fellow.Follows = hero.Id;
        fellow.Region = hero.Region;
        int warmth = hero.RelationWith(fellow.Id);

        int silver = hero.Silver;
        int next = world.LinksOf(hero.Region)[0];
        Submit(simulation, hero, ref sequence, (t, p, q) => new TravelCommand { Tick = t, PlayerId = p, Sequence = q, Region = next });
        Assert.Equal(next, hero.TravelTo);
        int hours = world.TravelHoursLeft(hero);
        int wanted = Math.Min(CampaignWorld.MaxRations, hours / CampaignWorld.HoursPerRation + 1);
        Assert.Equal(wanted, record.Rations);
        Assert.Equal(silver - wanted * CampaignWorld.MealPrice, hero.Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Packed && e.CharacterA == hero.Id && e.Amount == wanted && e.Value == next);

        // Hands cannot fill the bag on the road; back in a town they can, up to its size.
        Assert.Equal("travel", world.PackObstacle(hero));
        int before = record.Rations;
        Submit(simulation, hero, ref sequence, (t, p, q) => new PackCommand { Tick = t, PlayerId = p, Sequence = q, Meals = 2 });
        Assert.Equal(before, record.Rations);

        // On the road the bag feeds them and nothing is bought; a night on the road is a camp, not a collapse.
        int meals = record.Meals;
        int rations = record.Rations;
        int purse = hero.Silver;
        int camps = 0;
        while (hero.TravelTo >= 0)
        {
            simulation.Step();
            if (world.Events.Any(e => e.Kind == CampaignEventKind.Camped && e.CharacterA == hero.Id))
            {
                camps++;
                Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Camped && e.CharacterA == hero.Id && e.Amount == 1);
            }
        }

        Assert.True(hero.Silver >= purse, "the hero paid for food on the road");
        Assert.Equal(warmth + camps * CampaignWorld.CampfireWarmth, hero.RelationWith(fellow.Id));
        Assert.Equal(meals + (rations - record.Rations), record.Meals);
        Assert.True(record.Hunger < CampaignWorld.MaxNeed, "the hero starved on the road with food in the bag");
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.Collapsed && e.CharacterA == hero.Id);
        Assert.True(hours < CampaignWorld.BedHour || camps >= 1, $"a {hours}-hour ride passed the bed hour without a camp");

        while (world.IsAsleep(hero) || world.IsBusy(hero))
        {
            simulation.Step();
        }

        int bag = record.Rations;
        int coins = hero.Silver;
        Submit(simulation, hero, ref sequence, (t, p, q) => new PackCommand { Tick = t, PlayerId = p, Sequence = q, Meals = CampaignWorld.MaxRations + 3 });
        Assert.Equal(CampaignWorld.MaxRations, record.Rations);
        Assert.Equal(coins - (CampaignWorld.MaxRations - bag) * CampaignWorld.MealPrice, hero.Silver);
        Assert.Equal("full", world.PackObstacle(hero));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Packed && e.CharacterA == hero.Id && e.Value == -1 && e.Amount == CampaignWorld.MaxRations - bag);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroBuysAHouseInAnotherTownAndSleepsThereForNothing()
    {
        Simulation<CampaignWorld> simulation = Border(41, Setup(silver: 400));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        DailyRecord record = world.DailyOf(hero.Id)!;
        Assert.Equal("home", world.HomeObstacle(hero));

        // Ride to the next town and buy a house there: the home moves, the price is paid, and buying again is refused.
        int next = world.LinksOf(hero.Region)[0];
        Submit(simulation, hero, ref sequence, (t, p, q) => new TravelCommand { Tick = t, PlayerId = p, Sequence = q, Region = next });
        Assert.Equal("travel", world.HomeObstacle(hero));
        while (hero.Region != next || world.IsAsleep(hero) || world.IsBusy(hero))
        {
            simulation.Step();
        }

        // A spouse left behind in the first town: the drifter they wed moves into the new house.
        Character spouse = world.People.First(c => c.IsAlive && c.Id != hero.Id && c.Post == CharacterPost.Drifter && c.Spouse < 0 && c.Army < 0 && c.TravelTo < 0 && c.IsAdultAt(world.Day, world.DaysPerYear) && world.LocationOf(c) != next);
        hero.Spouse = spouse.Id;
        spouse.Spouse = hero.Id;
        int regard = hero.RelationWith(spouse.Id);

        int price = world.HomePrice(next);
        int silver = hero.Silver;
        Assert.Null(world.HomeObstacle(hero));
        Submit(simulation, hero, ref sequence, (t, p, q) => new BuyHomeCommand { Tick = t, PlayerId = p, Sequence = q });
        Assert.Equal(next, world.HomeOf(hero));
        Assert.Equal(next, world.LocationOf(spouse));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FamilyMovedIn && e.CharacterA == hero.Id && e.CharacterB == spouse.Id);
        Assert.Equal(silver - price, hero.Silver);
        Assert.Equal("home", world.HomeObstacle(hero));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HomeBought && e.CharacterA == hero.Id && e.Region == next && e.Amount == price);

        // The night there costs nothing, is not rough, and one's own bed eases the mind.
        hero.Stress = 20;
        while (!world.IsAsleep(hero))
        {
            simulation.Step();
        }

        Assert.False(record.RoughSleep);
        Assert.NotEqual(next, record.LodgedRegion);
        Assert.True(hero.Stress <= 20 - CampaignWorld.HomeComfort - CampaignWorld.FamilyComfort, $"a night at home with family left stress at {hero.Stress}");
        Assert.Equal(regard + CampaignWorld.CampfireWarmth, hero.RelationWith(spouse.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FamilyEvening && e.CharacterA == hero.Id && e.Amount == 1);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void HomeEveningListsAndWelcomesOnlyAvailableFamilyMembers()
    {
        Simulation<CampaignWorld> simulation = Border(147, Setup());
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        int home = hero.Region;
        int next = world.LinksOf(home)[0];
        Character[] family = world.People.Where(c => c.IsAlive && c.Id != hero.Id && c.Army < 0
            && c.Post == CharacterPost.Drifter && c.TravelTo < 0).Take(3).ToArray();
        Character guest = family[0];
        Character traveller = family[1];
        Character captive = family[2];
        hero.Spouse = guest.Id;
        guest.Spouse = hero.Id;
        guest.Region = traveller.Region = captive.Region = home;
        traveller.Mother = captive.Mother = hero.Id;
        traveller.TravelTo = next;
        traveller.ArriveTick = world.Tick + CampaignWorld.TicksPerDay;
        captive.Post = CharacterPost.Prisoner;
        Span<int> guests = stackalloc int[2];
        Assert.Equal(1, world.FamilyAtHome(hero, guests));
        Assert.Equal(guest.Id, guests[0]);
        Assert.Equal(1, world.FamilyAtHome(hero, Span<int>.Empty));

        int guestRegard = guest.RelationWith(hero.Id);
        int travelRegard = traveller.RelationWith(hero.Id);
        int captiveRegard = captive.RelationWith(hero.Id);
        Submit(simulation, hero, ref sequence, (t, p, q) =>
            new SleepCommand { Tick = t, PlayerId = p, Sequence = q, Hours = CampaignWorld.NightHours });
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FamilyEvening && e.CharacterA == hero.Id && e.Amount == 1);
        Assert.Equal(guestRegard + CampaignWorld.CampfireWarmth, guest.RelationWith(hero.Id));
        Assert.Equal(travelRegard, traveller.RelationWith(hero.Id));
        Assert.Equal(captiveRegard, captive.RelationWith(hero.Id));
    }

    [Fact]
    public void AHungryOrWearyHeroFightsWeakerAndAFedRestedOneAtFullStrength()
    {
        Simulation<CampaignWorld> simulation = Border(61, Setup(silver: 900));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        DailyRecord record = world.DailyOf(hero.Id)!;
        Assert.Equal(100, world.ConditionPercent(hero));

        UnitType unit = world.RecruitsOf(hero.Region).Where(u => u.Role is UnitRole.Infantry or UnitRole.Spear).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();
        world.Regions[hero.Region].Recruits = Math.Max(world.Regions[hero.Region].Recruits, 30);
        Submit(simulation, hero, ref sequence, (t, p, q) => new RaiseBandCommand { Tick = t, PlayerId = p, Sequence = q, CharacterId = hero.Id, Unit = unit.Id, Count = 30 });
        Army band = world.ArmyById(hero.Army)!;
        GeneralStats fresh = world.GeneralStatsFor(band);

        record.Hunger = CampaignWorld.HungryHunger;
        Assert.Equal(100 - CampaignWorld.ConditionPenalty, world.ConditionPercent(hero));
        GeneralStats hungry = world.GeneralStatsFor(band);
        Assert.True(hungry.Hp < fresh.Hp && hungry.Attack < fresh.Attack, "hunger left the general as strong as before");
        Assert.Equal(fresh.Defense, hungry.Defense);

        record.Hunger = CampaignWorld.MaxNeed;
        record.Fatigue = CampaignWorld.CollapseFatigue;
        Assert.Equal(100 - 4 * CampaignWorld.ConditionPenalty, world.ConditionPercent(hero));
        GeneralStats spent = world.GeneralStatsFor(band);
        Assert.True(spent.Attack < hungry.Attack, "starving and spent fought as well as merely hungry");
        Assert.Equal(fresh.Attack * (100 - 4 * CampaignWorld.ConditionPenalty) / 100, spent.Attack);

        // A general who is nobody's played hero never pays: the rule reaches only those who live the days.
        Character other = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General && p.Id != hero.Id);
        Assert.Equal(100, world.ConditionPercent(other));
    }

    [Fact]
    public void ADayOfDrillSeasonsSomeGreenMenAndTiresTheHero()
    {
        Simulation<CampaignWorld> simulation = Border(63, Setup(silver: 900));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        Assert.Equal("band", world.DrillObstacle(hero));

        UnitType unit = world.RecruitsOf(hero.Region).Where(u => u.Role is UnitRole.Infantry or UnitRole.Spear).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();
        world.Regions[hero.Region].Recruits = Math.Max(world.Regions[hero.Region].Recruits, 30);
        Submit(simulation, hero, ref sequence, (t, p, q) => new RaiseBandCommand { Tick = t, PlayerId = p, Sequence = q, CharacterId = hero.Id, Unit = unit.Id, Count = 30 });
        Army band = world.ArmyById(hero.Army)!;
        Assert.Equal(0, band.Squads[0].Veterans);
        Assert.Null(world.DrillObstacle(hero));

        DailyRecord record = world.DailyOf(hero.Id)!;
        int fatigue = record.Fatigue;
        Submit(simulation, hero, ref sequence, (t, p, q) => new DrillCommand { Tick = t, PlayerId = p, Sequence = q });
        Assert.Equal(3, band.Squads[0].Veterans);
        Assert.Equal(30, band.Squads[0].Count);
        Assert.True(record.Fatigue > fatigue, "the drill ground did not tire the hero");
        Assert.Equal(world.Day, record.DrilledDay);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Drilled && e.ArmyA == band.Id && e.CharacterA == hero.Id && e.Amount == 3);

        // Once a day, and the veterans go to the field with the band.
        Assert.Equal("drilled", world.DrillObstacle(hero));
        Submit(simulation, hero, ref sequence, (t, p, q) => new DrillCommand { Tick = t, PlayerId = p, Sequence = q });
        Assert.Equal(3, band.Squads[0].Veterans);
        Assert.Equal(new List<int> { 3 }, CampaignBattles.Veterans(band, 1));

        // Too tired to drill; rested, the next day seasons a tenth of the green men again.
        record.Fatigue = CampaignWorld.WearyFatigue;
        Assert.Equal("weary", world.DrillObstacle(hero));
        record.Fatigue = 0;
        simulation.Run(CampaignWorld.TicksPerDay);
        record.Fatigue = 0;
        Assert.Null(world.DrillObstacle(hero));
        Submit(simulation, hero, ref sequence, (t, p, q) => new DrillCommand { Tick = t, PlayerId = p, Sequence = q });
        Assert.Equal(5, band.Squads[0].Veterans);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 63, Hanmoe, Cheonwon).WithHero(Setup(silver: 900)));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.Day, restored.DailyOf(hero.Id)!.DrilledDay);
    }

    [Fact]
    public void AFamousCaptainsRestingBandDrawsVolunteersAndANamelessOneDoesNot()
    {
        Simulation<CampaignWorld> simulation = Border(64, Setup(silver: 900));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        UnitType unit = world.RecruitsOf(hero.Region).Where(u => u.Role is UnitRole.Infantry or UnitRole.Spear).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();
        int home = hero.Region;
        world.Regions[home].Recruits = Math.Max(world.Regions[home].Recruits, 40);
        Submit(simulation, hero, ref sequence, (t, p, q) => new RaiseBandCommand { Tick = t, PlayerId = p, Sequence = q, CharacterId = hero.Id, Unit = unit.Id, Count = 10 });
        Army band = world.ArmyById(hero.Army)!;

        // Nobody has heard of the captain: forty days bring nobody.
        hero.Fame = 0;
        simulation.Run(CampaignWorld.TicksPerDay * 40);
        hero.Silver = 900;
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.VolunteersJoined);
        Assert.Equal(10, band.Strength);

        // A renowned one draws men from the town's recruits, a few at a time, with the band's own unit.
        hero.Fame = 100;
        int recruits = world.Regions[home].Recruits;
        int joined = 0;
        for (int day = 0; day < 60 && joined == 0; day++)
        {
            hero.Silver = 900;
            simulation.Run(CampaignWorld.TicksPerDay);
            joined = world.Events.Where(e => e.Kind == CampaignEventKind.VolunteersJoined && e.ArmyA == band.Id && e.CharacterA == hero.Id).Sum(e => e.Amount);
        }

        Assert.True(joined is >= 1 and <= CampaignWorld.MaxVolunteers, $"volunteers {joined}");
        Assert.Equal(10 + joined, band.Strength);
        Assert.Equal(recruits - joined, world.Regions[home].Recruits);
        Assert.Single(band.Squads);
        Assert.Equal(0, band.Squads[0].Veterans);
    }

    private static void Claim(Simulation<CampaignWorld> simulation, Character hero, ref int sequence)
    {
        Submit(simulation, hero, ref sequence, (t, p, q) => new ClaimHeroCommand { Tick = t, PlayerId = p, Sequence = q, CharacterId = hero.Id, Needs = true });
        Assert.True(simulation.World.IsHero(hero.Id));
    }

    private static void Submit(Simulation<CampaignWorld> simulation, Character hero, ref int sequence, Func<int, int, int, SimCommand> make)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(make(world.Tick, CampaignWorld.HeroPlayerId(hero.Id), sequence++));
        simulation.Step();
    }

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
