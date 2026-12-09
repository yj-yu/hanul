using Hanul.Client.Campaign;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The hero's month: the year falls into twelve months, a played hero's plan of three parts of the day is carried out on
/// its own, attending court needs a court and pays merit, calling on people grows acquaintances, skipped parts are
/// counted with their reason, the month closes into a ledger, and plan and ledger survive save, load and hashing.
/// </summary>
public sealed class CampaignAgendaTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Study = ContentId.Parse("core:activity/study");

    private static HeroSetup Setup() => new()
    {
        GivenName = "다온",
        FamilyName = "솔내",
        Culture = Cheonwon,
        Sex = Sex.Male,
        Age = 20,
        Abilities = new[] { 55, 50, 45, 55, 45 },
        TraitA = CharacterTrait.Brave,
        TraitB = CharacterTrait.Wanderer,
        Silver = 400,
    };

    [Fact]
    public void TheYearHasTwelveMonthsAndEachEndsWithALedgerForThePlayedHero()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(301);
        CampaignWorld world = simulation.World;
        Assert.Equal(world.DaysPerYear / 12, world.MonthDays);
        var seen = new HashSet<int>();
        for (int day = 0; day < world.DaysPerYear; day++)
        {
            seen.Add(world.MonthOfYear(day));
            Assert.True(world.MonthStart(day) <= day && day < world.MonthStart(day) + world.MonthDays, $"day {day} is outside its month");
            Assert.Equal(world.MonthOfYear(day), world.MonthOfYear(day + world.DaysPerYear));
            Assert.Equal(world.YearOf(day) + 1, world.YearOf(day + world.DaysPerYear));
        }

        Assert.Equal(12, seen.Count);
        (Season? season, int inSeason) = world.SeasonOf(world.MonthStart(world.MonthDays * 2));
        Assert.True(season is not null && inSeason % world.MonthDays == 0, "a month does not start on a third of a season");
        Assert.NotNull(world.AgendaOf(hero.Id));
        Assert.Null(world.AgendaOf(hero.Id)!.Last);

        StepToNextMonth(simulation);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MonthBegan && e.CharacterA == hero.Id && e.Value == world.MonthIndex(world.Day));
        Assert.Equal(world.Day, world.MonthStart(world.Day));
        MonthReport report = world.AgendaOf(hero.Id)!.Last!;
        Assert.Equal(world.MonthIndex(world.Day) - 1, report.Month);
        Assert.Equal(Character.AbilityCount, report.Abilities.Count);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void APlanOfStudyIsCarriedOutDayByDayAndRaisesTheHeroesLearning()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(302);
        CampaignWorld world = simulation.World;
        int wisdom = hero.Wisdom;
        int silver = hero.Silver;
        Submit(simulation, hero, ref sequence, (t, p, q) => new SetAgendaCommand
        {
            Tick = t, PlayerId = p, Sequence = q,
            Slots = new[] { new AgendaSlot(AgendaKind.Activity, Study), AgendaSlot.Free, new AgendaSlot(AgendaKind.Rest) },
        });
        Assert.Equal(AgendaKind.Activity, world.AgendaOf(hero.Id)!.Slots[0].Kind);
        Assert.Equal(AgendaKind.None, world.AgendaOf(hero.Id)!.Slots[1].Kind);
        StepToNextMonth(simulation);
        StepToNextMonth(simulation);

        MonthReport report = world.AgendaOf(hero.Id)!.Last!;
        Assert.True(report.Done >= world.MonthDays, $"the plan was carried out only {report.Done} times in a month");
        Assert.True(hero.Wisdom > wisdom || world.SkillLevel(hero.Id, world.SkillIndex(ContentId.Parse("core:skill/letters"))) > 0, "a month of study taught nothing");
        Assert.True(hero.Silver < silver, "study cost nothing");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void APartStillBusyWithTheOneBeforeStartsLaterInsteadOfBeingLost()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(307);
        CampaignWorld world = simulation.World;
        var chores = new AgendaSlot(AgendaKind.Activity, ContentId.Parse("core:activity/tavern_chores"));
        Submit(simulation, hero, ref sequence, (t, p, q) => new SetAgendaCommand { Tick = t, PlayerId = p, Sequence = q, Slots = new[] { chores, chores, new AgendaSlot(AgendaKind.Rest) } });
        StepToNextMonth(simulation);
        StepToNextMonth(simulation);
        MonthReport report = world.AgendaOf(hero.Id)!.Last!;
        // Six hours of chores from eight run past the afternoon's one o'clock start; the afternoon starts at two instead.
        Assert.True(report.Done >= world.MonthDays * 3 - 2, $"only {report.Done} of {world.MonthDays * 3} parts were done ({report.Skipped} skipped: {string.Join(",", world.AgendaOf(hero.Id)!.PartWhy.Select(CampaignWorld.SkipCode))}; by part {string.Join(",", report.Done)})");
    }

    [Fact]
    public void AttendingCourtNeedsACourtAndPaysMeritAndAStipendToTheSworn()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(303);
        CampaignWorld world = simulation.World;
        var serve = new AgendaSlot(AgendaKind.Serve);
        Assert.Equal("court", world.AgendaObstacle(hero, serve));
        Assert.Equal(HeroStanding.Drifter, world.StandingOf(hero));

        int court = world.Regions[hero.Region].Owner;
        Assert.True(court >= 0, "the hero does not start in held land");
        Submit(simulation, hero, ref sequence, (t, p, q) => new EnterServiceCommand { Tick = t, PlayerId = p, Sequence = q, Faction = court });
        Assert.Equal(court, hero.Faction);
        Assert.Equal(HeroStanding.Retainer, world.StandingOf(hero));
        Assert.Null(world.AgendaObstacle(hero, serve));

        Submit(simulation, hero, ref sequence, (t, p, q) => new SetAgendaCommand { Tick = t, PlayerId = p, Sequence = q, Slots = new[] { serve } });
        int merit = hero.Merit;
        StepDays(simulation, world.MonthDays);
        Assert.True(world.AgendaOf(hero.Id)!.Served > 0 || world.AgendaOf(hero.Id)!.Last!.Served > 0, "the hero never attended court");
        Assert.True(hero.Merit >= merit + world.MonthDays - 2, $"a month at court earned only {hero.Merit - merit} merit");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void RoutineAdviceOnlySchedulesCourtAttendanceInTheServedCourtsLand()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(308);
        CampaignWorld world = simulation.World;
        Assert.DoesNotContain(HeroAgendaAdvice.Recommend(world, hero), slot => slot.Kind == AgendaKind.Serve);

        int court = world.Regions[hero.Region].Owner;
        Assert.True(court >= 0);
        Submit(simulation, hero, ref sequence, (t, p, q) => new EnterServiceCommand { Tick = t, PlayerId = p, Sequence = q, Faction = court });
        Assert.Equal(court, hero.Faction);
        Assert.Equal(AgendaKind.Serve, HeroAgendaAdvice.Recommend(world, hero)[0].Kind);

        int home = hero.Region;
        hero.Region = world.Regions.Select((region, i) => (region, i)).First(entry => entry.region.Owner >= 0 && entry.region.Owner != court).i;
        Assert.DoesNotContain(HeroAgendaAdvice.Recommend(world, hero), slot => slot.Kind == AgendaKind.Serve);

        hero.Region = home;
        Assert.Equal(AgendaKind.Serve, HeroAgendaAdvice.Recommend(world, hero)[0].Kind);
        hero.Post = CharacterPost.Ruler;
        Assert.DoesNotContain(HeroAgendaAdvice.Recommend(world, hero), slot => slot.Kind == AgendaKind.Serve);
    }

    [Fact]
    public void CallingOnPeopleGrowsAcquaintancesOnBothSides()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(304);
        CampaignWorld world = simulation.World;
        List<Character> callable = world.CallablePeople(hero);
        Assert.NotEmpty(callable);
        Submit(simulation, hero, ref sequence, (t, p, q) => new SetAgendaCommand
        {
            Tick = t, PlayerId = p, Sequence = q,
            Slots = new[] { AgendaSlot.Free, new AgendaSlot(AgendaKind.Visit), AgendaSlot.Free },
        });
        StepToNextMonth(simulation);
        MonthReport report = world.AgendaOf(hero.Id)!.Last!;
        Assert.NotEmpty(report.Met);
        Character met = world.CharacterById(report.Met[0])!;
        Assert.True(hero.RelationWith(met.Id) > 0, "the call left no warmth");
        Assert.True(met.RelationWith(hero.Id) > 0, "the one called on did not warm to the hero");
    }

    [Fact]
    public void APartOfTheDaySpentOnTheRoadIsSkippedAndCounted()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(305);
        CampaignWorld world = simulation.World;
        Submit(simulation, hero, ref sequence, (t, p, q) => new SetAgendaCommand
        {
            Tick = t, PlayerId = p, Sequence = q,
            Slots = new[] { new AgendaSlot(AgendaKind.Rest), new AgendaSlot(AgendaKind.Rest), new AgendaSlot(AgendaKind.Rest) },
        });
        int far = world.Regions.Select((r, i) => i).Where(i => i != hero.Region && world.TravelObstacle(hero, i) is null).Last();
        Submit(simulation, hero, ref sequence, (t, p, q) => new TravelCommand { Tick = t, PlayerId = p, Sequence = q, Region = far });
        Assert.True(hero.TravelTo >= 0, "the hero did not set out");
        StepDays(simulation, 1);
        HeroAgenda agenda = world.AgendaOf(hero.Id)!;
        Assert.True(agenda.Skipped > 0, "nothing was skipped on the road");
        Assert.Equal("travel", CampaignWorld.SkipCode(agenda.LastSkip));
    }

    [Fact]
    public void ThePlanAndTheLedgerSurviveSaveAndLoadAndTwoRunsHashAlike()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(306);
        CampaignWorld world = simulation.World;
        (Simulation<CampaignWorld> twin, Character twinHero, int twinSequence) = Start(306);
        foreach ((Simulation<CampaignWorld> sim, Character h, int seq) in new[] { (simulation, hero, sequence), (twin, twinHero, twinSequence) })
        {
            int s = seq;
            Submit(sim, h, ref s, (t, p, q) => new SetAgendaCommand
            {
                Tick = t, PlayerId = p, Sequence = q,
                Slots = new[] { new AgendaSlot(AgendaKind.Activity, Study), new AgendaSlot(AgendaKind.Visit), new AgendaSlot(AgendaKind.Rest) },
            });
            StepToNextMonth(sim);
            StepDays(sim, 3);
        }

        Assert.Equal(Hash(world), Hash(twin.World));
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(Setup(306));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.AgendaOf(hero.Id)!.Last, restored.AgendaOf(hero.Id)!.Last, new ReportComparer());
        Assert.Equal(world.AgendaOf(hero.Id)!.Slots, restored.AgendaOf(hero.Id)!.Slots);

        restored.AgendaOf(hero.Id)!.Done++;
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    private sealed class ReportComparer : IEqualityComparer<MonthReport?>
    {
        public bool Equals(MonthReport? x, MonthReport? y) =>
            x is not null && y is not null && x with { Abilities = Array.Empty<int>(), Met = Array.Empty<int>() } == y with { Abilities = Array.Empty<int>(), Met = Array.Empty<int>() }
            && x.Abilities.SequenceEqual(y.Abilities) && x.Met.SequenceEqual(y.Met);

        public int GetHashCode(MonthReport? obj) => obj?.Month ?? 0;
    }

    private static CampaignSetup Setup(ulong seed) => CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon).WithHero(Setup());

    private static (Simulation<CampaignWorld> Simulation, Character Hero, int Sequence) Start(ulong seed)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(Setup(seed)));
        Character hero = simulation.World.CharacterById(simulation.World.CreatedHero)!;
        int sequence = 0;
        Submit(simulation, hero, ref sequence, (t, p, q) => new ClaimHeroCommand { Tick = t, PlayerId = p, Sequence = q, CharacterId = hero.Id, Needs = true });
        return (simulation, hero, sequence);
    }

    private static void Submit(Simulation<CampaignWorld> simulation, Character hero, ref int sequence, Func<int, int, int, SimCommand> make)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(make(world.Tick, CampaignWorld.HeroPlayerId(hero.Id), sequence++));
        simulation.Step();
    }

    private static void StepToNextMonth(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        int month = world.MonthIndex(world.Day);
        while (world.MonthIndex(world.Day) == month)
        {
            simulation.Step();
        }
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
