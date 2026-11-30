using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

/// <summary>
/// A distant battle fought as a smaller field must tell the same story as the full fight: the same winner almost
/// always and losses of the same size, or courts far from the player would rise and fall by a different rule.
/// </summary>
public sealed class ScaledBattleTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private readonly ITestOutputHelper _output;

    public ScaledBattleTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void AScaledFieldPicksTheSameWinnerAsTheFullOne()
    {
        int compared = 0;
        int agreed = 0;
        double lossError = 0;
        // Sixteen battles from each of nine wars: a narrower sample swings with whatever changes the first week of a war
        // (six wars measured 82% before the faiths came in and 75% after, with no change to how battles are fought).
        ulong[] seeds = { 2, 7, 13, 21, 34, 55, 89, 144, 233 };
        foreach (ulong seed in seeds)
        {
            int cap = compared + 16;
            CampaignSetup setup = CampaignSetup.WorldWar(Content.Value, seed);
            var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
            CampaignWorld world = simulation.World;
            var commanders = Enumerable.Range(0, world.Factions.Count).Select(f => new CampaignAi(f, f)).ToList();
            int sequence = 0;
            for (int ran = 0; ran < 8 * CampaignWorld.TicksPerDay && compared < cap; ran++)
            {
                foreach (PendingBattle pending in world.PendingBattles.ToList())
                {
                    BattleResultCommand full = CampaignBattles.FightHeadless(world, pending, 6000, -1, sequence++);
                    BattleResultCommand scaled = CampaignBattles.FightScaledHeadless(world, pending, 4, 6000, -1, sequence);
                    compared++;
                    agreed += full.Winner == scaled.Winner ? 1 : 0;
                    int fullLoss = Losses(world, pending.ArmyA, full.SurvivorsA) + Losses(world, pending.ArmyB, full.SurvivorsB);
                    int scaledLoss = Losses(world, pending.ArmyA, scaled.SurvivorsA) + Losses(world, pending.ArmyB, scaled.SurvivorsB);
                    int men = world.ArmyById(pending.ArmyA)!.Strength + world.ArmyById(pending.ArmyB)!.Strength;
                    lossError += Math.Abs(fullLoss - scaledLoss) / (double)Math.Max(1, men);
                    simulation.Submit(full);
                }

                foreach (CampaignAi ai in commanders)
                {
                    foreach (SimCommand command in ai.Think(world))
                    {
                        simulation.Submit(command);
                    }
                }

                simulation.Advance();
                world.ClearEvents();
            }
        }

        _output.WriteLine($"compared {compared}, same winner {agreed}, mean loss error {lossError / Math.Max(1, compared):P1} of the men");
        Assert.True(compared >= 120, $"only {compared} battles");
        // Measured at 81% on this sample; the misses are draws against a weak side that the small field calls a win.
        Assert.True(agreed * 100 >= compared * 78, $"same winner in {agreed} of {compared}");
        Assert.True(lossError / compared < 0.12, $"mean loss error {lossError / compared:P1}");
    }

    private static int Losses(CampaignWorld world, int armyId, IReadOnlyList<int> survivors)
    {
        Army army = world.ArmyById(armyId)!;
        return army.Strength - survivors.Sum();
    }
}
