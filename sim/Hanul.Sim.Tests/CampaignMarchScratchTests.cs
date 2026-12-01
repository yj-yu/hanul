using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignMarchScratchTests
{
    private static readonly ContentDatabase Content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
    private static readonly ContentId FiveContinents = ContentId.Parse("core:scenario/five_continents");

    [Fact]
    public void ReusingWorkspaceClearsBlockedRoutesAndDoesNotOverwritePublicResults()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content, FiveContinents, 1));
        Army first = world.Armies.First(a => a.Faction >= 0 && a.Node >= 0);
        Army second = world.Armies.First(a => a.Faction >= 0 && a.Node >= 0 && !world.Knows(a.Faction, first.Node));
        var scratch = new MarchSearchWorkspace(world.RegionCount);
        MarchTable retained = world.MarchTable(first, first.Node);
        var retainedCost = retained.Cost.ToArray();
        var retainedPrevious = retained.Previous.ToArray();

        MarchTable shared = world.MarchTable(first, first.Node, scratch);
        Assert.True(shared.Reaches(first.Node));
        Assert.Equal(retainedCost, shared.Cost.ToArray());
        Assert.Equal(retainedPrevious, shared.Previous.ToArray());

        MarchTable secondExpected = world.MarchTable(second, second.Node);
        shared = world.MarchTable(second, second.Node, scratch);
        Assert.False(shared.Reaches(first.Node));
        Assert.Null(shared.PathTo(first.Node));
        Assert.Equal(-1, shared.Previous[first.Node]);
        Assert.Equal(secondExpected.Cost.ToArray(), shared.Cost.ToArray());
        Assert.Equal(secondExpected.Previous.ToArray(), shared.Previous.ToArray());
        Assert.Equal(retainedCost, retained.Cost.ToArray());
        Assert.Equal(retainedPrevious, retained.Previous.ToArray());

        shared = world.MarchTable(first, first.Node, scratch);
        Assert.Equal(retainedCost, shared.Cost.ToArray());
        Assert.Equal(retainedPrevious, shared.Previous.ToArray());
    }

    [Fact]
    public void OneAiCanAlternateBetweenDifferentWorldSizesAndIndependentSeats()
    {
        CampaignWorld original = CampaignWorld.Create(CampaignSetup.FromScenario(Content, FiveContinents, 1));
        CampaignWorld another = CampaignWorld.Create(CampaignSetup.FromScenario(Content, FiveContinents, 42));
        CampaignWorld smaller = CampaignWorld.Create(CampaignSetup.WorldWar(Content, 1));
        Assert.NotEqual(original.RegionCount, smaller.RegionCount);

        int issued = 0;
        for (int seat = 0; seat < smaller.Factions.Count; seat++)
        {
            var reused = new CampaignAi(seat, seat);
            foreach (CampaignWorld world in new[] { original, another, smaller, original })
            {
                var fresh = new CampaignAi(seat, seat);
                SimCommand[] expected = fresh.Think(world).ToArray();
                SimCommand[] actual = reused.Think(world).Select((c, i) => c with { Sequence = i }).ToArray();
                Assert.Equal(expected, actual);
                issued += actual.Length;
            }
        }

        Assert.True(issued > 0);
    }

    [Fact]
    public async Task RunningIndependentCampaignsInParallelDoesNotShareMarchScratch()
    {
        ulong sequential1 = Run(1);
        ulong sequential42 = Run(42);
        Assert.NotEqual(sequential1, sequential42);
        ulong[] parallel = await Task.WhenAll(Task.Run(() => Run(1)), Task.Run(() => Run(42)), Task.Run(() => Run(1)));
        Assert.Equal(new[] { sequential1, sequential42, sequential1 }, parallel);
    }

    private static ulong Run(ulong seed)
    {
        var sim = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.FromScenario(Content, FiveContinents, seed)));
        CampaignAi[] ai = Enumerable.Range(0, sim.World.Factions.Count).Select(f => new CampaignAi(f, f)).ToArray();
        for (int tick = 0; tick < 360; tick++)
        {
            foreach (CampaignAi commander in ai)
            {
                foreach (SimCommand command in commander.Think(sim.World))
                {
                    sim.Submit(command);
                }
            }

            sim.Advance();
            sim.World.ClearEvents();
        }

        return sim.LastHash;
    }
}
