using System.Diagnostics;
using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

/// <summary>Great battles (대군 전투): thousands a side, laid out sanely, exact on replay and cheap enough to run on a modest machine.</summary>
public sealed class GrandBattleTests
{
    private const ulong Seed = 77;
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Jargai = ContentId.Parse("core:culture/jargai");
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private readonly ITestOutputHelper _output;

    public GrandBattleTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void AGreatBattleFieldsThousandsASideInsideTheField()
    {
        BattleSetup setup = BattleSetup.Grand(Content.Value, Seed, Hanmoe, Jargai);
        var world = BattleWorld.Create(setup);

        Assert.Equal(BattleSetup.GrandFieldSize, world.FieldSize);
        foreach (int side in new[] { 0, 1 })
        {
            Assert.Equal(4 * 2 * (120 + 120 + 80 + 60), world.Squads.Where(s => s.Side == side).Sum(s => s.SoldierCount));
        }

        foreach (Squad squad in world.Squads)
        {
            int x = (int)squad.Anchor.X.ToDouble();
            int y = (int)squad.Anchor.Y.ToDouble();
            Assert.InRange(x, 0, world.FieldSize);
            Assert.InRange(y, 0, world.FieldSize);
        }

        // Each side stays on its own half until the armies march.
        Assert.All(world.Squads.Where(s => s.Side == 0), s => Assert.True(s.Anchor.X.ToDouble() < world.FieldSize / 2.0));
        Assert.All(world.Squads.Where(s => s.Side == 1), s => Assert.True(s.Anchor.X.ToDouble() > world.FieldSize / 2.0));
    }

    [Fact]
    public void FiveCorpsInThreeLinesHaveRoomForMoreThanTenThousandSoldiers()
    {
        BattleSetup setup = BattleSetup.Grand(Content.Value, Seed, Hanmoe, Jargai, corps: 5, lines: 3, terrain: Terrain.River);
        var world = BattleWorld.Create(setup);

        Assert.Equal(500, world.FieldSize);
        Assert.Equal(11400, world.Soldiers.Length);
        Assert.Equal(60, world.Squads.Count(squad => squad.Side == 0));
        Assert.Equal(60, world.Squads.Count(squad => squad.Side == 1));
        foreach (ref readonly Soldier soldier in world.Soldiers)
        {
            Assert.InRange(soldier.Position.X.ToDouble(), 0, world.FieldSize - 1.0);
            Assert.InRange(soldier.Position.Y.ToDouble(), 0, world.FieldSize - 1.0);
        }
    }

    [Fact]
    public void AGreatBattleReplaysExactly()
    {
        Assert.Equal(Run(300).Hash, Run(300).Hash);
    }

    [Fact]
    public void AGreatBattleRunsWellInsideTheTickBudget()
    {
        // A tick lasts 50 ms of game time. Thousands of men must cost a small part of it, so the battle keeps up on a
        // modest machine with the drawing still to do. The budget is generous for slow CI runners.
        Run(40);
        (ulong _, double perTick) = Run(400);
        _output.WriteLine($"great battle: {perTick:0.00} ms per tick");
        Assert.True(perTick < 30.0, $"a great battle took {perTick:0.00} ms per tick");
    }

    private static (ulong Hash, double MillisecondsPerTick) Run(int ticks)
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Grand(Content.Value, Seed, Hanmoe, Jargai)));
        var left = new BattleAi(0, playerId: 0, Seed);
        var right = new BattleAi(1, playerId: 1, Seed ^ 1);
        var clock = Stopwatch.StartNew();
        for (int tick = 0; tick < ticks && !sim.World.IsOver; tick++)
        {
            foreach (SimCommand command in left.Think(sim.World))
            {
                sim.Submit(command);
            }

            foreach (SimCommand command in right.Think(sim.World))
            {
                sim.Submit(command);
            }

            sim.Step();
        }

        return (sim.LastHash, clock.Elapsed.TotalMilliseconds / Math.Max(1, ticks));
    }
}
