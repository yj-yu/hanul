using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class MarchSearchReuseTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void RepeatedMarchAdviceTracksTheWinterCrossingAndRetreatPace()
    {
        var start = CampaignSetup.BorderWar(Content.Value, 40, ContentId.Parse("core:culture/hanmoe"),
            ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(start);
        Army army = world.Armies.First(a => a.Faction == 0);
        int source = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int target = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        var scratch = new MarchSearchWorkspace(world.RegionCount);
        int opening = Enumerable.Range(1, world.DaysPerYear).First(day => world.SeasonOf(day).Season?.Id == "winter")
            * CampaignWorld.TicksPerDay;
        var first = world.MarchTable(army, source, scratch);
        Assert.Same(first, world.MarchTable(army, source, scratch));
        Assert.NotEqual(new[] { target }, first.PathTo(target));
        int close = opening + CampaignWorld.SeasonalEbbDays * CampaignWorld.TicksPerDay;
        // In particular, check successive searches *within* winter. A crossing can become
        // unsafe mid-season even if the traveller, departure gate and walking pace are unchanged.
        foreach (int tick in new[] { opening - 1, opening, opening + 1, close - 1, close, opening, 0 })
        {
            typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, tick);
            var warm = world.MarchTable(army, source, scratch);
            Compare(world.MarchTable(army, source), warm);
            if (tick == opening)
            {
                Assert.Equal(new[] { target }, warm.PathTo(target));
            }

            if (tick == close - 1)
            {
                Assert.NotEqual(new[] { target }, warm.PathTo(target));
            }
        }

        army.GraceTicks = 45;
        Compare(world.MarchTable(army, source), world.MarchTable(army, source, scratch));
        army.GraceTicks = 0;
        Compare(world.MarchTable(army, source), world.MarchTable(army, source, scratch));
        Compare(world.MarchTable(army, target), world.MarchTable(army, target, scratch));
        CampaignWorld other = CampaignWorld.Create(start);
        Assert.NotSame(scratch.Last, other.MarchTable(other.Armies[0], target, scratch));
    }

    [Fact]
    public void SharingScratchSpaceAcrossDifferentColumnsProducesFreshPaths()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 11));
        var scratch = new MarchSearchWorkspace(world.RegionCount);
        foreach (int region in Enumerable.Range(0, world.RegionCount).Where(r => r % 11 == 0))
        {
            foreach (Army army in world.Armies)
            {
                Compare(world.MarchTable(army, region), world.MarchTable(army, region, scratch));
            }
        }
    }

    private static void Compare(MarchTable expected, MarchTable actual)
    {
        Assert.Equal(expected.From, actual.From);
        Assert.Equal(expected.Cost.ToArray(), actual.Cost.ToArray());
        Assert.Equal(expected.Previous.ToArray(), actual.Previous.ToArray());
    }
}
