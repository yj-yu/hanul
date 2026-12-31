using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignTurnBackTests
{
    private static readonly ContentDatabase Content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
    private static readonly ContentId Home = ContentId.Parse("core:region/misttower");
    private static readonly ContentId Lake = ContentId.Parse("core:region/starlake");
    private static readonly ContentId Town = ContentId.Parse("core:region/lanterncity");

    [Fact]
    public void AnExplicitReturnRetracesTheCurrentLinkEvenWhenTheQuickestRouteFromTheFarEndIsADetour()
    {
        CampaignWorld world = MarchToLake();
        Army army = world.Armies[0];
        int home = world.RegionIndexOf(Home);
        int lake = world.RegionIndexOf(Lake);
        int town = world.RegionIndexOf(Town);
        var order = new ArmyMoveCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, ArmyId = army.Id, Target = Home };
        world.Advance([order]);
        Assert.Equal((home, lake), (army.EdgeFrom, army.EdgeTo));
        Assert.Equal(new[] { town, home }, army.Path);

        Assert.True(world.CanTurnMarchBack(army));
        var back = Assert.IsType<ArmyMarchForecast>(world.ForecastMarch(army, [home], newOrder: true));
        var preview = Assert.IsType<MarchBriefing>(world.PlanMarch(army, home, directReturn: true));
        Assert.Equal(home, Assert.Single(preview.Path));
        Assert.Equal(back.ArrivalTick, preview.Arrival);
        Assert.Equal(new[] { lake, town, home }, world.PlanMarch(army, home)!.Path);
        var remaining = army.Progress;
        world.Advance([order with { Tick = world.Tick, Sequence = 2, FixedPath = [home] }]);
        Assert.Equal((lake, home), (army.EdgeFrom, army.EdgeTo));
        Assert.Equal(home, Assert.Single(army.Path));
        Assert.Equal(remaining - world.MarchPerTick(army, lake, home), world.LinkLength(lake, home) - army.Progress);
        while (world.Tick < back.ArrivalTick)
        {
            Assert.Equal(-1, army.Node);
            world.Advance([]);
        }
        Assert.Equal(home, army.Node);
        Assert.Equal(ArmyState.Idle, army.State);
        Assert.False(world.CanTurnMarchBack(army));
    }

    [Fact]
    public void AFixedRouteOnTheMoveCanOnlyNameTheCurrentOrigin()
    {
        CampaignWorld world = MarchToLake();
        Army army = world.Armies[0];
        int home = world.RegionIndexOf(Home);
        int lake = world.RegionIndexOf(Lake);
        int town = world.RegionIndexOf(Town);
        var order = new ArmyMoveCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, ArmyId = army.Id, Target = Home, FixedPath = [home] };
        world.Advance([
            order with { Target = Town },
            order with { Sequence = 2, Via = Town },
            order with { Sequence = 3, Target = Town, FixedPath = [town] },
            order with { Sequence = 4, Target = Town, FixedPath = [home, town] },
        ]);
        Assert.Equal((home, lake), (army.EdgeFrom, army.EdgeTo));
        Assert.Equal(lake, Assert.Single(army.Path));

        army.Ships = 1;
        Assert.False(world.CanTurnMarchBack(army));
        world.Advance([order with { Tick = world.Tick, Sequence = 5 }]);
        Assert.Equal((home, lake), (army.EdgeFrom, army.EdgeTo));
    }

    private static CampaignWorld MarchToLake()
    {
        ContentId culture = Content.GetRegion(Home).Culture;
        var setup = new CampaignSetup(Content, 1,
            [new FactionSetup(culture, Content.GetCulture(culture).Names)],
            [new ArmyPlacement(0, Home, CampaignSetup.StandardArmy(Content, culture, 1))],
            [Content.GetRegion(Home), Content.GetRegion(Town), Content.GetRegion(Lake)]);
        CampaignWorld world = CampaignWorld.Create(setup);
        world.Advance([new ArmyMoveCommand { Tick = 0, PlayerId = 0, Sequence = 0, ArmyId = world.Armies[0].Id, Target = Lake }]);
        return world;
    }
}
