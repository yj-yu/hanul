using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The speed-ups for a big world must not change a single bit of it: battles fought on several cores answer exactly
/// what they answer one after another, and a tick run without hashing leaves the hash a hashed tick would give.
/// </summary>
public sealed class ParallelSimTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void BattlesFoughtInParallelMatchBattlesFoughtInTurn()
    {
        (Simulation<CampaignWorld> simulation, List<CampaignAi> commanders) = WorldWar(5);
        CampaignWorld world = simulation.World;
        for (int ran = 0; ran < 20 * CampaignWorld.TicksPerDay && world.PendingBattles.Count == 0; ran++)
        {
            Think(simulation, commanders);
            simulation.Advance();
            world.ClearEvents();
        }

        // the first battles of the war, several copies of each fought at once
        var standing = world.PendingBattles.ToList();
        Assert.NotEmpty(standing);
        var batch = standing.Concat(standing).Concat(standing).ToList();
        IReadOnlyList<BattleResultCommand> together = CampaignBattles.FightAllHeadless(world, batch, 3000, -1, 0, parallel: true);
        for (int i = 0; i < batch.Count; i++)
        {
            BattleResultCommand alone = CampaignBattles.FightHeadless(world, batch[i], 3000, -1, i);
            Assert.Equal(alone.BattleId, together[i].BattleId);
            Assert.Equal(alone.Sequence, together[i].Sequence);
            Assert.Equal(alone.Winner, together[i].Winner);
            Assert.Equal(alone.SurvivorsA, together[i].SurvivorsA);
            Assert.Equal(alone.SurvivorsB, together[i].SurvivorsB);
        }
    }

    [Fact]
    public void TicksRunWithoutHashingEndOnTheSameHash()
    {
        (Simulation<CampaignWorld> hashed, List<CampaignAi> hashedAi) = WorldWar(9);
        (Simulation<CampaignWorld> lazy, List<CampaignAi> lazyAi) = WorldWar(9);
        for (int ran = 0; ran < 2 * CampaignWorld.TicksPerDay; ran++)
        {
            Fight(hashed, ran);
            Fight(lazy, ran);
            Think(hashed, hashedAi);
            Think(lazy, lazyAi);
            ulong step = hashed.Step();
            lazy.Advance();
            if (ran % 997 == 0)
            {
                Assert.Equal(step, lazy.LastHash);
            }

            hashed.World.ClearEvents();
            lazy.World.ClearEvents();
        }

        Assert.Equal(hashed.LastHash, lazy.LastHash);
    }

    private static (Simulation<CampaignWorld>, List<CampaignAi>) WorldWar(ulong seed)
    {
        CampaignSetup setup = CampaignSetup.WorldWar(Content.Value, seed);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var commanders = new List<CampaignAi>();
        for (int f = 0; f < simulation.World.Factions.Count; f++)
        {
            commanders.Add(new CampaignAi(f, f));
        }

        return (simulation, commanders);
    }

    private static void Fight(Simulation<CampaignWorld> simulation, int tick)
    {
        CampaignWorld world = simulation.World;
        foreach (BattleResultCommand result in CampaignBattles.FightAllHeadless(world, world.PendingBattles.ToList(), 3000, -1, 1_000_000 + (tick * 16)))
        {
            simulation.Submit(result);
        }
    }

    private static void Think(Simulation<CampaignWorld> simulation, List<CampaignAi> commanders)
    {
        foreach (CampaignAi ai in commanders)
        {
            foreach (SimCommand command in ai.Think(simulation.World))
            {
                simulation.Submit(command);
            }
        }
    }
}
