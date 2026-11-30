using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignTownHarmonyTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    private static CampaignWorld Border(ulong seed = 7) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));

    private static int Structure(CampaignWorld world, string name) => world.StructureIndexOf(ContentId.Parse($"core:structure/{name}"));

    [Fact]
    public void EveryStructureNamesWhatItLikesAndEveryTargetExists()
    {
        foreach (StructureDef def in Content.Value.Structures)
        {
            Assert.NotEmpty(def.Harmony);
            foreach (HarmonyRule rule in def.Harmony)
            {
                Assert.NotEqual(0, rule.Points);
                if (rule.With.Contains(':'))
                {
                    Assert.Contains(Content.Value.Structures, s => s.Id.Value == rule.With);
                }
            }
        }
    }

    [Fact]
    public void TownsThatGrewByThemselvesSitNearTheBaselineAndLendNoOrder()
    {
        CampaignWorld world = Border();
        int towns = 0;
        int sum = 0;
        for (int r = 0; r < world.Regions.Count; r++)
        {
            if (world.RegionData(r).IsSea)
            {
                continue;
            }

            TownHarmonyScore score = world.TownHarmony(r);
            Assert.True(score.Lots > 0);
            sum += score.Average;
            towns++;
            Assert.Equal(0, world.TownOrder(r));
            Assert.Equal(0, world.OrderBreakdownOf(r).Town);
        }

        int mean = sum / towns;
        Assert.InRange(mean, TownHarmonyScore.Baseline - 12, TownHarmonyScore.Baseline + 12);
    }

    [Fact]
    public void ALotsHarmonyIsItsOwnLikingsAndNeighboursJudgeItToo()
    {
        CampaignWorld world = Border();
        int seat = world.CapitalOf(0);
        TownPlan plan = world.TownPlanOf(seat);
        int[] occupied = plan.Occupancy(world.StructureList);
        TownLot tavern = plan.Lots.First(l => world.StructureList[l.Structure].Venue == "tavern");
        List<HarmonyLink> links = world.HarmonyAt(plan, occupied, tavern.Structure, tavern.X, tavern.Y, tavern.Facing, tavern.Id);
        Assert.Equal(links.Where(l => !l.Theirs).Sum(l => l.Points), world.LotHarmony(plan, occupied, tavern));
        Assert.All(links, l => Assert.True(l.Feature is not null || plan.LotById(l.Lot) is not null));
        Assert.All(links.Where(l => l.Feature is null), l => Assert.NotEqual(tavern.Id, l.Lot));
        Assert.Equal(links.Sum(l => l.Points), world.HarmonyDelta(plan, occupied, tavern.Structure, tavern.X, tavern.Y, tavern.Facing, tavern.Id));
    }

    [Fact]
    public void AnArrangedTownLendsItsHarmonyToOrderAndGrowth()
    {
        var sim = new Simulation<CampaignWorld>(Border());
        CampaignWorld world = sim.World;
        int seat = world.CapitalOf(0);
        world.Factions[0].Silver = 5000;
        int well = Structure(world, "well");
        TownPlan before = world.TownPlanOf(seat);
        int[] occupied = before.Occupancy(world.StructureList);

        // Put a well where it is happiest.
        (int Delta, int X, int Y) best = (int.MinValue, 0, 0);
        for (int y = 0; y < before.Height; y++)
        {
            for (int x = 0; x < before.Width; x++)
            {
                if (world.BuildObstacle(0, seat, well, x, y, Facing.South) is null)
                {
                    int delta = world.HarmonyDelta(before, occupied, well, x, y, Facing.South);
                    if (delta > best.Delta)
                    {
                        best = (delta, x, y);
                    }
                }
            }
        }

        Assert.True(best.Delta > 0, "no spot pleased a well");
        sim.Submit(new BuildInTownCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Region = seat, Structure = world.StructureList[well].Id, X = best.X, Y = best.Y, Facing = Facing.South });
        sim.Step();
        TownPlan kept = world.KeptTownPlan(seat)!;
        Assert.NotNull(kept);
        TownHarmonyScore score = world.HarmonyOf(kept);
        Assert.Equal(score.Order, world.TownOrder(seat));
        Assert.Equal(score.Order, world.OrderBreakdownOf(seat).Town);
        Assert.Equal(score.Growth, world.TownGrowth(seat));
        Assert.InRange(score.Order, -6, 8);
    }
}
