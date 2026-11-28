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

    /// <summary>
    /// Every culture fights itself from both start sides. Pooled over the cultures the split must stay
    /// near even; a lopsided result means the simulation favours one side for structural reasons, as it
    /// did before squad anchors were snapshotted at tick start (48:80 over 128 battles).
    /// </summary>
    [Fact]
    public void MirrorMatchWinsAreSplitBetweenSides()
    {
        const int seedsPerCulture = 12;
        int[] wins = new int[3];
        int battles = 0;
        int decided = 0;
        foreach (Culture culture in Content.Value.Cultures.OrderBy(c => c.Id.ToString(), StringComparer.Ordinal))
        {
            for (ulong seed = 1; seed <= seedsPerCulture; seed++)
            {
                BattleWorld world = RunAi(seed, culture.Id, culture.Id, SimClock.BattleTicks(240));
                battles++;
                if (world.IsOver)
                {
                    decided++;
                    wins[world.Winner]++;
                }
            }
        }

        Assert.True(decided >= battles - battles / 12, $"only {decided} of {battles} mirror battles finished in four minutes");
        int floor = battles / 3;
        Assert.True(wins[0] >= floor && wins[1] >= floor, $"side bias: left {wins[0]}, right {wins[1]}, draws {wins[2]} of {battles}");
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
