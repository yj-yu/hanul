using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public class BattleAiTests
{
    private const ulong Seed = 99;
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void AiVersusAiIsDeterministicAndFinishes()
    {
        List<ulong> a = RunAiBattle(Seed, 4000);
        List<ulong> b = RunAiBattle(Seed, 4000);
        Assert.Equal(a, b);
    }

    [Fact]
    public void AiOrdersEverySquadToAttackAndMovesItsGeneral()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        var ai = new BattleAi(1, playerId: 1, Seed);
        General general = sim.World.Generals[1];
        var start = general.Position;

        // Every squad has been ordered forward once the staggered start is over.
        for (int tick = 0; tick < BattleAi.StaggerTicks + 2 * SimClock.BattleTicksPerSecond; tick++)
        {
            foreach (SimCommand command in ai.Think(sim.World))
            {
                sim.Submit(command);
            }

            sim.Step();
        }

        foreach (Squad squad in sim.World.Squads)
        {
            if (squad.Side == 1)
            {
                Assert.Equal(SquadOrderKind.Attack, squad.Order);
            }
        }

        Assert.NotEqual(start, general.Position);

        // The player's side received no orders and still holds.
        foreach (Squad squad in sim.World.Squads)
        {
            if (squad.Side == 0)
            {
                Assert.Equal(SquadOrderKind.Hold, squad.Order);
            }
        }
    }

    [Fact]
    public void AiStopsIssuingCommandsWhenTheBattleIsOver()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        var left = new BattleAi(0, 0, Seed);
        var right = new BattleAi(1, 1, Seed + 1);
        int ticks = 0;
        while (!sim.World.IsOver && ticks < SimClock.BattleTicks(900))
        {
            foreach (SimCommand c in left.Think(sim.World))
            {
                sim.Submit(c);
            }

            foreach (SimCommand c in right.Think(sim.World))
            {
                sim.Submit(c);
            }

            sim.Step();
            ticks++;
        }

        Assert.True(sim.World.IsOver, "AI battle did not finish within 15 minutes of game time");
        Assert.Empty(left.Think(sim.World));
        Assert.Empty(right.Think(sim.World));
    }

    private static List<ulong> RunAiBattle(ulong seed, int ticks)
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, seed, Hanmoe, Cheonwon)));
        var ais = new[] { new BattleAi(0, 0, seed), new BattleAi(1, 1, seed + 1) };
        var hashes = new List<ulong>(ticks);
        for (int tick = 0; tick < ticks; tick++)
        {
            foreach (BattleAi ai in ais)
            {
                foreach (SimCommand command in ai.Think(sim.World))
                {
                    sim.Submit(command);
                }
            }

            hashes.Add(sim.Step());
        }

        return hashes;
    }
}
