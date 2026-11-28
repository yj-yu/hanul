using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Coarse guards against the simulation favouring one side or one culture for structural reasons.</summary>
public class BalanceTests
{
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData("core:culture/hanmoe")]
    [InlineData("core:culture/cheonwon")]
    [InlineData("core:culture/amanagi")]
    public void MirrorMatchWinsAreSplitBetweenSides(string cultureId)
    {
        ContentId culture = ContentId.Parse(cultureId);
        const int seeds = 12;
        int[] wins = new int[3];
        int decided = 0;
        for (ulong seed = 1; seed <= seeds; seed++)
        {
            BattleWorld world = RunAi(seed, culture, culture, SimClock.BattleTicks(240));
            if (world.IsOver)
            {
                decided++;
                wins[world.Winner]++;
            }
        }

        Assert.True(decided >= seeds - 2, $"only {decided} of {seeds} mirror battles finished in four minutes");
        Assert.True(wins[0] >= 3 && wins[1] >= 3, $"side bias: left {wins[0]}, right {wins[1]}, draws {wins[2]}");
    }

    [Fact]
    public void ABattleEndsWithSurvivorsNotMutualAnnihilation()
    {
        BattleWorld world = RunAi(5, Hanmoe, Hanmoe, SimClock.BattleTicks(300));
        Assert.True(world.IsOver);
        int survivors = world.AliveCount(world.Winner);
        Assert.True(survivors * 10 >= world.Soldiers.Length / 2, $"winner kept only {survivors} soldiers");
    }

    private static BattleWorld RunAi(ulong seed, ContentId left, ContentId right, int maxTicks)
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, seed, left, right)));
        var ais = new[] { new BattleAi(0, 0, seed ^ 0xA1), new BattleAi(1, 1, seed ^ 0xB2) };
        for (int tick = 0; tick < maxTicks && !sim.World.IsOver; tick++)
        {
            foreach (BattleAi ai in ais)
            {
                foreach (SimCommand command in ai.Think(sim.World))
                {
                    sim.Submit(command);
                }
            }

            sim.Step();
        }

        return sim.World;
    }
}
