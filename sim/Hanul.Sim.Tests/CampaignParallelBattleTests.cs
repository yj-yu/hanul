using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignParallelBattleTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void BattlesFoughtSideBySideEndExactlyAsWhenFoughtOneByOne()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, ContentId.Parse("core:scenario/world_war"), 7)));
        CampaignWorld world = simulation.World;
        var commanders = new List<CampaignAi>();
        for (int f = 0; f < world.Factions.Count; f++)
        {
            commanders.Add(new CampaignAi(f, f));
        }

        int sequence = 0;
        int compared = 0;
        for (int tick = 0; tick < 90 * CampaignWorld.TicksPerDay && compared < 3; tick++)
        {
            IReadOnlyList<PendingBattle> pending = world.PendingBattles.ToList();
            if (pending.Count > 0)
            {
                IReadOnlyList<BattleResultCommand> together = CampaignBattles.FightAllHeadless(world, pending, 6000, -1, sequence);
                Assert.Equal(pending.Count, together.Count);
                for (int i = 0; i < pending.Count; i++)
                {
                    BattleResultCommand alone = CampaignBattles.FightHeadless(world, pending[i], 6000, -1, sequence + i);
                    Assert.Equal(alone.BattleId, together[i].BattleId);
                    Assert.Equal(alone.Sequence, together[i].Sequence);
                    Assert.Equal(alone.Winner, together[i].Winner);
                    Assert.Equal(alone.SurvivorsA, together[i].SurvivorsA);
                    Assert.Equal(alone.SurvivorsB, together[i].SurvivorsB);
                }

                if (pending.Count > 1)
                {
                    compared++;
                }

                foreach (BattleResultCommand result in together)
                {
                    simulation.Submit(result);
                    sequence++;
                }
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
        }

        Assert.True(compared > 0, "No tick held two battles at once; the test saw nothing side by side.");
    }
}
