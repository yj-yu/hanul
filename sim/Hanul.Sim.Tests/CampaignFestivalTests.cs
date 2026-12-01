using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Seasonal festivals: they fall on their season's day, only their cultures keep them, a court that cannot pay skips
/// them, a kept festival costs the court and its contest goes to someone standing in the seat, and the whole run stays
/// deterministic through save and load.
/// </summary>
public sealed class CampaignFestivalTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void FestivalsFallOnTheirSeasonsDayAndOnlyTheirCulturesKeepThem()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 131, Hanmoe, Cheonwon));
        Assert.True(world.FestivalDefs.Count >= 10);
        for (int day = 0; day < world.DaysPerYear; day++)
        {
            (Season? season, int inSeason) = world.SeasonOf(day);
            foreach (int i in world.FestivalsOn(day))
            {
                Assert.Equal(world.FestivalDefs[i].Season, season!.Id);
                Assert.Equal(world.FestivalDefs[i].Day, inSeason + 1);
            }
        }

        FestivalDef everyone = world.FestivalDefs.First(d => d.Cultures.Count == 0);
        FestivalDef foreign = world.FestivalDefs.First(d => d.Cultures.Count > 0 && !d.Cultures.Contains(Hanmoe) && !d.Cultures.Contains(Cheonwon));
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.True(world.Keeps(f, everyone));
            Assert.False(world.Keeps(f, foreign));
        }

        (int next, int on) = world.NextFestival(0, world.Day);
        Assert.True(next >= 0 && on >= world.Day && on < world.Day + world.DaysPerYear);
    }

    [Fact]
    public void ACourtKeepsItsFestivalOnTheDayAndThePoorCourtSkipsIt()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 132, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        (int index, int day) = NextContest(world, 0);
        FestivalDef def = world.FestivalDefs[index];
        StepDays(simulation, day - world.Day);
        world.ClearEvents();
        // The purses are set just before the feast, so a day's income cannot fill the poor court's again.
        simulation.Run(CampaignWorld.TicksPerDay - 1);
        world.Factions[0].Silver = 1000;
        world.Factions[1].Silver = 0;
        // Light taxes keep the poor court's day of income below what the feast and its purse cost.
        world.RealmOfFaction(1).Tax = TaxLevel.Low;
        simulation.Run(1);

        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FestivalKept && e.Faction == 0 && e.Value == index && e.Amount == def.Cost);
        Assert.DoesNotContain(world.Events, e => e.Kind is CampaignEventKind.FestivalKept or CampaignEventKind.FestivalContestWon && e.Faction == 1 && e.Value == index);
        foreach (CampaignEvent won in world.Events.Where(e => e.Kind == CampaignEventKind.FestivalContestWon && e.Faction == 0))
        {
            Character winner = world.CharacterById(won.CharacterA)!;
            Assert.Equal(world.CapitalOf(0), won.Region);
            Assert.Equal(def.Purse, won.Amount);
            Assert.True(winner.IsAlive);
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ContestPlanMatchesCourtFundsAndWhetherTheActualRideBeatsTheCutoff(bool exactCutoff)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 132, Hanmoe, Cheonwon));
        (int index, int day) = NextContest(world, 0);
        Assert.Equal((index, day), world.NextFestivalContest(0, world.Day + 1));
        Assert.Null(world.FestivalContestOf(0, index, day + 1));
        var plan = Assert.IsType<FestivalContestPlan>(world.FestivalContestOf(0, index, day));
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.IsAdultAt(world.Day, world.DaysPerYear));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int origin = world.LinksOf(plan.Seat).Where(r => !world.IsSea(r)).OrderBy(r => world.RideTicks(hero, r, plan.Seat)).First();
        hero.Region = origin;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = 0, PlayerId = player, Sequence = 0, CharacterId = hero.Id } });

        world.Factions[0].Silver = plan.RequiredSilver - 1;
        Assert.Equal(FestivalHostStatus.ShortOfSilver, world.FestivalContestOf(0, index, day)!.Value.Host);
        world.Factions[0].Silver++;
        Assert.Equal(FestivalHostStatus.Funded, world.FestivalContestOf(0, index, day)!.Value.Host);
        Assert.Equal(FestivalArrivalStatus.BeforeCutoff, world.FestivalArrivalOf(hero, plan).Status);
        var fundingHash = Hash(world);
        Assert.NotNull(world.QuoteRoadDeparture(hero, plan.Seat));
        Assert.Equal(fundingHash, Hash(world));

        foreach (Character person in world.People)
        {
            person.Set(plan.Discipline, 1);
        }
        hero.Set(plan.Discipline, Character.MaxAbility);
        while (world.Day < day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        int ride = world.RideTicks(hero, origin, plan.Seat);
        int deadline = checked((int)plan.CutoffTick);
        int departure = deadline - ride - (exactCutoff ? 0 : 1);
        Assert.True(departure >= world.Tick);
        while (world.Tick < departure)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        world.Factions[0].Silver = 1_000_000;
        FestivalArrivalStatus expected = exactCutoff ? FestivalArrivalStatus.MissesCutoff : FestivalArrivalStatus.BeforeCutoff;
        Assert.Equal(expected, world.FestivalArrivalOf(hero, plan).Status);
        world.Advance(new SimCommand[] { new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Region = plan.Seat } });
        Assert.Equal(new FestivalArrivalEstimate(expected, deadline - (exactCutoff ? 0 : 1)), world.FestivalArrivalOf(hero, plan));
        while (world.Tick <= deadline)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.Equal(plan.Seat, hero.Region);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Arrived && e.CharacterA == hero.Id && e.Tick == deadline - (exactCutoff ? 0 : 1));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FestivalKept && e.Faction == 0 && e.Value == index && e.Tick == deadline);
        var winner = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.FestivalContestWon && e.Faction == 0 && e.Value == index && e.Tick == deadline);
        Assert.Equal(!exactCutoff, winner.CharacterA == hero.Id);
    }

    [Fact]
    public void AContestantsScoreIsTheirAbilityPlusABoundedFixedLuck()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 133, Hanmoe, Cheonwon));
        FestivalDef def = world.FestivalDefs.First(d => d.Contest is not null);
        Character a = world.People.First(p => p.IsAlive);
        int score = world.FestivalScore(a, def, 10);
        Assert.Equal(score, world.FestivalScore(a, def, 10));
        int ability = world.EffectiveAbility(a, def.Contest switch
        {
            "valour" => Ability.Valour,
            "wisdom" => Ability.Wisdom,
            "command" => Ability.Command,
            "governance" => Ability.Governance,
            _ => Ability.Charm,
        });
        Assert.InRange(score - ability, 0, CampaignWorld.FestivalLuck);
        Assert.InRange(score, 0, Character.MaxAbility + CampaignWorld.FestivalLuck);
    }

    [Fact]
    public void AYearOfFestivalsIsDeterministicAndSurvivesSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 134, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        (_, int day) = NextContest(one.World, 0);
        int days = day - one.World.Day + 2;
        StepDays(one, days);
        StepDays(two, days);
        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Contains(one.World.Events, e => e.Kind == CampaignEventKind.FestivalKept);

        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        WorldInvariants.Check(one.World, one.World.Day);
    }

    private static (int Index, int Day) NextContest(CampaignWorld world, int faction)
    {
        for (int day = world.Day + 1; day < world.Day + 1 + world.DaysPerYear; day++)
        {
            foreach (int i in world.FestivalsOn(day))
            {
                if (world.FestivalDefs[i].Contest is not null && world.Keeps(faction, world.FestivalDefs[i]))
                {
                    return (i, day);
                }
            }
        }

        throw new InvalidOperationException("no contest festival within a year");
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
