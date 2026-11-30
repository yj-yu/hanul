using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Map pieces at the card table: a hero with an unfinished map may stake a piece instead of silver; a win takes a piece,
/// a loss gives up one of the thinnest map and silver never moves; a hero with no piece is refused; staked games stay
/// deterministic and survive save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignCardPieceTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AStakedPieceIsWonOrLostAndSilverNeverMoves()
    {
        Simulation<CampaignWorld> simulation = Border(131);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int region = world.LocationOf(hero);
        Assert.True(world.RivalAt(region, world.Day) >= 0, "no card table where the hero stands");
        bool won = false;
        bool lost = false;
        for (int day = 0; day < 80 && !(won && lost); day++)
        {
            if (world.ThinnestMap(hero.Id) is null)
            {
                Assert.NotNull(world.GainMapPiece(hero, world.LocationOf(hero), bought: false));
            }

            if (world.CardPieceObstacle(hero) is null)
            {
                int pieces = world.MapsOf(hero.Id).Sum(m => m.Pieces);
                int silver = hero.Silver;
                int before = world.Events.Count;
                world.PlayCards(hero, CardTactic.Steady, stakePiece: true);
                var fresh = world.Events.Skip(before).ToList();
                Assert.Equal(silver, hero.Silver);
                if (fresh.Any(e => e.Kind == CampaignEventKind.MapPieceLostAtCards))
                {
                    lost = true;
                    Assert.Equal(pieces - 1, world.MapsOf(hero.Id).Sum(m => m.Pieces));
                }
                else if (fresh.Any(e => e.Kind == CampaignEventKind.MapPieceWonAtCards))
                {
                    won = true;
                    Assert.Equal(pieces + 1, world.MapsOf(hero.Id).Sum(m => m.Pieces));
                    Assert.Contains(fresh, e => e.Kind == CampaignEventKind.MapPieceWonAtCards && e.ArmyB == 1);
                }

                Assert.DoesNotContain(fresh, e => e.Kind is CampaignEventKind.CardsWon or CampaignEventKind.CardsLost);
            }

            StepDays(simulation, 1);
        }

        Assert.True(won, "never won a staked piece");
        Assert.True(lost, "never lost a staked piece");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroWithNoPieceCannotStakeOneAndThrowInsFollowTheDay()
    {
        Simulation<CampaignWorld> simulation = Border(132);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        Assert.Equal("nopiece", world.CardPieceObstacle(hero));
        hero.Silver = 0;
        world.GainMapPiece(hero, world.LocationOf(hero), bought: false);
        Assert.Null(world.CardPieceObstacle(hero));
        int hits = Enumerable.Range(0, CampaignWorld.PieceThrowInEvery * 10).Count(d => world.ThrowsInPiece(hero.Id, 2, d));
        Assert.Equal(10, hits);
        Assert.Equal(world.ThrowsInPiece(hero.Id, 2, 7), world.ThrowsInPiece(hero.Id, 2, 7));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void StakedGamesAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 133, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            simulation.World.GainMapPiece(hero, simulation.World.LocationOf(hero), bought: false);
            simulation.Submit(new PlayCardsCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Tactic = CardTactic.Bold, StakePiece = true });
            StepDays(simulation, 2);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.TreasureMaps, restored.TreasureMaps);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    private static Character Claim(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && !world.IsSea(p.Region)
            && world.Regions[p.Region].Owner >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear) && world.RivalAt(p.Region, world.Day) >= 0);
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
