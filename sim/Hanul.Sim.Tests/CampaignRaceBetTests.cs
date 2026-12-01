using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Race bets: odds follow the field's form, a hero at a court seat stakes on a runner of its next race and is paid when
/// it wins or loses the stake when it does not, the rules refuse bets away from a seat or twice, and a standing bet
/// survives save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignRaceBetTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void TheOddsFollowTheFieldsForm()
    {
        CampaignWorld world = Border(101).World;
        int day = world.NextRaceDay(0, world.Day);
        Assert.True(day > world.Day);
        var field = world.RaceFieldOf(0, day);
        Assert.Equal(CampaignWorld.RaceField, field.Count);
        for (int i = 0; i < field.Count; i++)
        {
            int better = field.Count(r => CampaignWorld.RunnerForm(r) > CampaignWorld.RunnerForm(field[i]));
            Assert.Equal(CampaignWorld.FavouriteOdds + (better * CampaignWorld.LongshotStep), world.RaceOdds(0, day, i));
        }

        Assert.Equal(0, world.RaceOdds(0, day, field.Count));
    }

    [Fact]
    public void AStakeOnTheWinnerPaysItsOddsAndAStakeOnALoserIsLost()
    {
        foreach (bool onWinner in new[] { true, false })
        {
            Simulation<CampaignWorld> simulation = Border(102);
            CampaignWorld world = simulation.World;
            Character hero = Claim(simulation);
            hero.Region = world.CapitalOf(0);
            hero.Silver = 1000;
            Assert.Equal(0, world.SeatCourtOf(hero));
            int day = world.NextRaceDay(0, world.Day);
            var field = world.RaceFieldOf(0, day);
            int[] scores = Enumerable.Range(0, field.Count).Select(i => CampaignWorld.RaceScore(field[i].Speed, field[i].Stamina, day, 1000 + i)).ToArray();
            int winner = Array.IndexOf(scores, scores.Max());
            int runner = onWinner ? winner : (winner + 1) % field.Count;
            int stake = 40;

            simulation.Submit(new BetOnRaceCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Runner = runner, Stake = stake });
            simulation.Step();
            RaceBet bet = world.RaceBetOf(hero.Id)!;
            Assert.NotNull(bet);
            Assert.Equal(day, bet.Day);
            Assert.Equal(1000 - stake, hero.Silver);
            Assert.Equal("placed", world.RaceBetObstacle(hero, runner, stake));

            while (world.Day <= day)
            {
                StepDays(simulation, 1);
            }

            Assert.Null(world.RaceBetOf(hero.Id));
            if (onWinner)
            {
                CampaignEvent won = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.RaceBetWon && e.CharacterA == hero.Id);
                Assert.Equal(stake * world.RaceOdds(0, day, runner) / 100, won.Amount);
                Assert.Equal(runner, won.Value);
            }
            else
            {
                CampaignEvent lost = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.RaceBetLost && e.CharacterA == hero.Id);
                Assert.Equal(stake, lost.Amount);
                Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.RaceBetWon);
            }

            WorldInvariants.Check(world, world.Day);
        }
    }

    [Fact]
    public void BetsAreTakenOnlyAtASeatWithinTheStakeLimits()
    {
        Simulation<CampaignWorld> simulation = Border(103);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 1000;
        hero.Region = Enumerable.Range(0, world.RegionCount).First(r => !world.IsSea(r) && Enumerable.Range(0, world.Factions.Count).All(f => world.CapitalOf(f) != r));
        Assert.Equal("place", world.RaceBetObstacle(hero, 0, 20));
        hero.Region = world.CapitalOf(1);
        Assert.Null(world.RaceBetObstacle(hero, 0, 20));
        Assert.Equal("stake", world.RaceBetObstacle(hero, 0, CampaignWorld.MinRaceBet - 1));
        Assert.Equal("stake", world.RaceBetObstacle(hero, 0, CampaignWorld.MaxRaceBet + 1));
        Assert.Equal("runner", world.RaceBetObstacle(hero, CampaignWorld.RaceField, 20));
        hero.Silver = 10;
        Assert.Equal("silver", world.RaceBetObstacle(hero, 0, 20));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ATravellerCannotBetAtTheDepartureSeatUntilReturning()
    {
        Simulation<CampaignWorld> simulation = Border(103);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int origin = world.CapitalOf(0);
        hero.Region = origin;
        hero.Silver = 1000;
        const int stake = 20;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Assert.Equal(0, world.SeatCourtOf(hero));
        Assert.Null(world.RaceBetObstacle(hero, 0, stake));

        // Keep the departure region while in transit, without unrelated road encounters.
        hero.TravelTo = world.LinksOf(origin)[0];
        hero.ArriveTick = world.Tick + CampaignWorld.TicksPerDay;
        Assert.Equal(origin, world.LocationOf(hero));
        Assert.Equal(-1, world.SeatCourtOf(hero));
        Assert.Equal("place", world.RaceBetObstacle(hero, 0, stake));

        world.ClearEvents();
        simulation.Submit(new BetOnRaceCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Runner = 0, Stake = stake });
        simulation.Step();
        Assert.Null(world.RaceBetOf(hero.Id));
        Assert.Equal(1000, hero.Silver);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.RaceBetPlaced && e.CharacterA == hero.Id);

        simulation.Submit(new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Region = origin });
        simulation.Step();
        Assert.Equal(-1, hero.TravelTo);
        Assert.Equal(0, world.SeatCourtOf(hero));
        Assert.Null(world.RaceBetObstacle(hero, 0, stake));
        simulation.Submit(new BetOnRaceCommand { Tick = world.Tick, PlayerId = player, Sequence = 3, Runner = 0, Stake = stake });
        simulation.Step();
        Assert.NotNull(world.RaceBetOf(hero.Id));
        Assert.Equal(1000 - stake, hero.Silver);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.RaceBetPlaced && e.CharacterA == hero.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AStandingBetIsDeterministicAndSurvivesSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 104, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            CampaignWorld world = simulation.World;
            Character hero = Claim(simulation);
            hero.Region = world.CapitalOf(0);
            hero.Silver = 500;
            simulation.Submit(new BetOnRaceCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Runner = 1, Stake = 30 });
            simulation.Step();
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Single(one.World.RaceBets);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.RaceBets[0], restored.RaceBets[0]);
        WorldInvariants.Check(one.World, one.World.Day);
    }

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
