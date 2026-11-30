using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Battles at a walled town are stormed as sieges, with the engines the besiegers had days to build.</summary>
public class CampaignSiegeTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AWalledTownIsStormedWithTheEnginesTheSiegeBuilt()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        int town = Enumerable.Range(0, world.Regions.Count)
            .First(r => world.Regions[r].Owner == 0 && world.WallsOf(r) >= CampaignBattles.TownSiegeWalls);
        Army holder = world.Armies.First(a => a.IsAlive && a.Faction == 0 && !a.Militia);
        Army raider = world.Armies.First(a => a.IsAlive && a.Faction == 1 && !a.Militia);
        holder.Node = town;
        var battle = new PendingBattle(9999, raider.Id, holder.Id, town, world.Tick);

        Assault assault = CampaignBattles.AssaultOf(world, battle)!;
        Assert.Equal(raider.Id, assault.Attacker);
        Assert.Null(assault.Manor);
        Assert.Equal(SiegeKit.ForDays(1), assault.Kit);
        BattleSetup field = CampaignBattles.Setup(world, battle, 77);
        Assert.True(field.Field.HasWalls);
        Assert.Equal(SiegeKit.ForDays(1), field.Kit);
        SiegeWorks works = CampaignBattles.TownWorks(world.WallsOf(town), world.RegionData(town).Terrain);
        Assert.Equal(works, assault.Works);
        Assert.Equal(BattleWorld.GateMaxHp * works.GatePercent / 100, field.GateHp);
        Assert.Equal(2 * works.GateHalfWidth * works.Thickness, field.Field.Count(Ground.Gate));

        // Days camped at the walls build a ram and towers.
        world.Regions[town].CapturingFaction = raider.Faction;
        world.Regions[town].CaptureTicks = 5 * CampaignWorld.TicksPerDay;
        SiegeKit kit = CampaignBattles.Setup(world, battle, 77).Kit;
        Assert.Equal(1, kit.Rams);
        Assert.Equal(1, kit.Towers);

        // The holder on the left would meet the attackers in the open; fought headless the besiegers take the left.
        var swapped = new PendingBattle(9998, holder.Id, raider.Id, town, world.Tick);
        Assert.True(CampaignBattles.AssaultFromB(world, swapped));
        Assert.False(CampaignBattles.Setup(world, swapped, 77).Field.HasWalls);
        BattleResultCommand full = CampaignBattles.FightHeadless(world, swapped, SimClock.BattleTicksPerSecond * 240, 0, 0);
        Assert.Equal(holder.Squads.Count, full.SurvivorsA.Count);
        Assert.Equal(raider.Squads.Count, full.SurvivorsB.Count);
        BattleResultCommand scaled = CampaignBattles.FightScaledHeadless(world, swapped, 4, SimClock.BattleTicksPerSecond * 240, 0, 0);
        Assert.Equal(holder.Squads.Count, scaled.SurvivorsA.Count);
        BattleResultCommand again = CampaignBattles.FightScaledHeadless(world, swapped, 4, SimClock.BattleTicksPerSecond * 240, 0, 0);
        Assert.Equal(scaled.Winner, again.Winner);
        Assert.Equal(scaled.SurvivorsA, again.SurvivorsA);
        Assert.Equal(scaled.SurvivorsB, again.SurvivorsB);
    }

    [Theory]
    [InlineData(Terrain.Hills, 4, 3)]
    [InlineData(Terrain.Forest, 3, 3)]
    [InlineData(Terrain.River, 3, 4)]
    [InlineData(Terrain.Steppe, 3, 5)]
    public void TownTerrainChangesTheWallAndGateGeometryAtTheSameWallLevel(Terrain terrain, int thickness, int gateHalfWidth)
    {
        SiegeWorks works = CampaignBattles.TownWorks(3, terrain);
        Assert.Equal(thickness, works.Thickness);
        Assert.Equal(gateHalfWidth, works.GateHalfWidth);
        Assert.Equal(CampaignBattles.TownWorks(3).GatePercent, works.GatePercent);
    }

    [Fact]
    public void APalisadeOrAnOpenFieldIsFoughtInTheOpen()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        int village = Enumerable.Range(0, world.Regions.Count)
            .First(r => world.Regions[r].Owner == 0 && world.WallsOf(r) < CampaignBattles.TownSiegeWalls);
        Army holder = world.Armies.First(a => a.IsAlive && a.Faction == 0 && !a.Militia);
        Army raider = world.Armies.First(a => a.IsAlive && a.Faction == 1 && !a.Militia);
        holder.Node = village;
        var battle = new PendingBattle(9999, raider.Id, holder.Id, village, world.Tick);

        Assert.Null(CampaignBattles.AssaultOf(world, battle));
        Assert.False(CampaignBattles.Setup(world, battle, 77).Field.HasWalls);
    }
}
