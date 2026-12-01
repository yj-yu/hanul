using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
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

        // A camp halfway through the siege has built a ram and a tower.
        world.Regions[town].CapturingFaction = raider.Faction;
        world.Regions[town].CaptureTicks = world.CaptureTicksRequired(town) / 2;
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
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(29)]
    public void ReinforcementsInterruptTheCampWithoutDiscardingItsCompletedEngines(int seed)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, (ulong)seed, Hanmoe, Cheonwon));
        int town = Enumerable.Range(0, world.Regions.Count)
            .First(r => world.Regions[r].Owner == 0 && world.WallsOf(r) >= CampaignBattles.TownSiegeWalls);
        Army holder = world.Armies.First(a => a.IsAlive && a.Faction == 0 && !a.Militia);
        Army raider = world.Armies.First(a => a.IsAlive && a.Faction == 1 && !a.Militia);
        world.Regions[town].Recruits = 0;
        foreach (Army army in world.Armies.Where(a => a.Node == town && a.Id != raider.Id))
        {
            army.Node = Enumerable.Range(0, world.Regions.Count).First(r => r != town && world.Regions[r].Owner == 0);
        }

        raider.Node = town;
        raider.State = ArmyState.Idle;
        var simulation = new Simulation<CampaignWorld>(world);
        int quarter = world.CaptureTicksRequired(town) / 4;
        simulation.Run(quarter - 1);
        Assert.Equal(SiegeKit.ForDays(1), CampaignBattles.KitFor(world, town, raider.Id));
        simulation.Step();
        Assert.Equal(1, CampaignBattles.KitFor(world, town, raider.Id).Rams);
        Assert.Equal(0, CampaignBattles.KitFor(world, town, raider.Id).Towers);
        simulation.Run(quarter * 2);
        Assert.Equal(quarter * 3, world.Regions[town].CaptureTicks);
        Assert.Equal(2, CampaignBattles.KitFor(world, town, raider.Id).Towers);

        holder.Node = town;
        simulation.Run(3);
        PendingBattle battle = Assert.Single(world.PendingBattles, b => b.Region == town);
        Assert.Equal(quarter * 3, world.Regions[town].CaptureTicks);
        Assert.Equal(0, world.Regions[town].Owner);
        Assert.Equal(2, CampaignBattles.Setup(world, battle, (ulong)seed,
            armyBOnLeft: CampaignBattles.AssaultFromB(world, battle)).Kit.Towers);
    }

    [Theory]
    [InlineData(50, 79, 2, SiegeCrewLimit.None)]
    [InlineData(49, 79, 1, SiegeCrewLimit.Rations)]
    [InlineData(50, 80, 1, SiegeCrewLimit.Fatigue)]
    [InlineData(49, 80, 0, SiegeCrewLimit.RationsAndFatigue)]
    public void HungryOrExhaustedArmiesFieldFewerSiegeTowers(
        int rationsPercent, int fatigue, int expectedTowers, SiegeCrewLimit expectedLimit)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        int town = Enumerable.Range(0, world.Regions.Count)
            .First(r => world.Regions[r].Owner == 0 && world.WallsOf(r) >= CampaignBattles.TownSiegeWalls);
        Army holder = world.Armies.First(a => a.IsAlive && a.Faction == 0 && !a.Militia);
        Army raider = world.Armies.First(a => a.IsAlive && a.Faction == 1 && !a.Militia);
        holder.Node = town;
        raider.Food = Fix64.FromInt(rationsPercent) / Fix64.FromInt(100);
        raider.Fatigue = Fix64.FromInt(fatigue);
        var battle = new PendingBattle(9999, raider.Id, holder.Id, town, world.Tick);
        world.Regions[town].CapturingFaction = raider.Faction;
        world.Regions[town].CaptureTicks = world.CaptureTicksRequired(town) * 3 / 4;
        SiegeKit built = new(Rams: 1, Towers: 2, Ladders: 6);

        Assault assault = Assert.IsType<Assault>(CampaignBattles.AssaultOf(world, battle));

        Assert.Equal(expectedLimit, assault.CrewLimit);
        Assert.Equal(built with { Towers = expectedTowers }, assault.Kit);
        Assert.Equal(assault.Kit, CampaignBattles.Setup(world, battle, 77).Kit);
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

    [Theory]
    [InlineData(Terrain.Hills, true, false, true)]
    [InlineData(Terrain.Mountain, false, false, false)]
    [InlineData(Terrain.River, false, true, false)]
    [InlineData(Terrain.Coast, true, true, false)]
    [InlineData(Terrain.Plain, true, false, false)]
    public void ManorWorksFollowTheLandAndKeepTheBuiltGateAndTowers(
        Terrain terrain, bool stone, bool wet, bool ridge)
    {
        var defense = new ManorDefense(Enclosed: true, Ring: 30, StoneRing: stone, Towers: 4,
            Gates: 1, GateStrength: 175, Inside: 25, Soldiers: 0, Men: 0);
        SiegeWorks works = CampaignBattles.ManorWorks(defense, terrain);
        Assert.Equal(new SiegeWorks((stone ? 3 : 2) + (ridge ? 1 : 0), 4, 175, 3, wet, ridge), works);

        var attackers = new[] { (ContentId.Parse("core:unit/hanmoe_infantry"), 30) };
        var defenders = new[] { (ContentId.Parse("core:unit/cheonwon_infantry"), 30) };
        BattleSetup setup = BattleSetup.ManorSiege(Content.Value, 7, Hanmoe, attackers, Cheonwon, defenders,
            works, terrain, kit: SiegeKit.ForDays(5));
        Assert.Equal(BattleWorld.GateMaxHp * 175 / 100, setup.GateHp);
        Assert.Equal(2 * works.GateHalfWidth * works.Thickness, setup.Field.Count(Ground.Gate));
        if (wet)
        {
            int dryApproach = BattleSetup.SiegeWallX - 1;
            Ground north = setup.Field.At(dryApproach, 77);
            Ground south = setup.Field.At(dryApproach, 123);
            Assert.True(north == Ground.Water || south == Ground.Water);
            Assert.NotEqual(north, south);
        }

        if (ridge)
        {
            BattleWorld world = BattleWorld.Create(setup);
            int northWidth = world.WallInsideX(76) - world.WallFaceX(76);
            int southWidth = world.WallInsideX(124) - world.WallFaceX(124);
            Assert.Equal(3, Math.Min(northWidth, southWidth));
            Assert.Equal(4, Math.Max(northWidth, southWidth));
        }
    }

    [Theory]
    [InlineData(Terrain.Hills, 2)]
    [InlineData(Terrain.Mountain, 3)]
    public void AnUplandTownHasOneFasterTowerCrossingAndKeepsItsGatehouseDepth(Terrain terrain, int walls)
    {
        var attackers = new[] { (ContentId.Parse("core:unit/hanmoe_infantry"), 30) };
        var defenders = new[] { (ContentId.Parse("core:unit/cheonwon_infantry"), 30) };
        SiegeWorks works = CampaignBattles.TownWorks(walls, terrain);
        BattleWorld world = BattleWorld.Create(BattleSetup.ManorSiege(Content.Value, 7, Hanmoe, attackers, Cheonwon, defenders,
            works, terrain, kit: SiegeKit.ForDays(5)));
        const int north = 76;
        const int south = 124;
        int northWidth = world.WallInsideX(north) - world.WallFaceX(north);
        int southWidth = world.WallInsideX(south) - world.WallFaceX(south);
        Assert.Equal(works.Thickness - 1, Math.Min(northWidth, southWidth));
        Assert.Equal(works.Thickness, Math.Max(northWidth, southWidth));
        Assert.Equal(works.Thickness, world.WallInsideX(100) - world.WallFaceX(100));
        Assert.Equal(2, world.PosternRows.Count);

        SiegeEngine tower = Assert.Single(world.Engines, engine => engine.Kind == SiegeEngineKind.Tower);
        int thin = northWidth < southWidth ? north : south;
        int thick = thin == north ? south : north;
        int thinInner = world.WallInsideX(thin);
        Assert.False(world.InsideWalls(FixVec2.FromInts(thinInner - 1, thin)));
        Assert.True(world.InsideWalls(FixVec2.FromInts(thinInner, thin)));
        Assert.False(world.InsideWalls(FixVec2.FromInts(thinInner, thick)));
        Assert.True(world.InsideWalls(FixVec2.FromInts(world.WallInsideX(thick), thick)));
        Assert.True(world.TryEngineDock(tower, thin, out _));
        Assert.True(world.TryEngineDock(tower, thick, out _));
        Squad infantry = world.Squads[0];
        Fix64 thinTime = Assert.IsType<Fix64>(SiegeOrders.EstimateTowerCrossingSeconds(world, infantry, thin, damaged: false));
        Fix64 thickTime = Assert.IsType<Fix64>(SiegeOrders.EstimateTowerCrossingSeconds(world, infantry, thick, damaged: false));
        Assert.True(thinTime < thickTime);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void AThinnerCurtainFollowsTheRidgeOnEitherFlank(int side)
    {
        const int size = 200;
        const int wall = BattleSetup.SiegeWallX;
        int ridgeRow = size / 2 + side * 24;
        byte[] cells = Battlefield.Flat(size).Cells.ToArray();
        Array.Fill(cells, (byte)Ground.Hill, ridgeRow * size + wall - 13, 3);
        Battlefield field = Battlefield.FromCells(size, Terrain.Hills, cells);
        Battlefield castle = Battlefield.WithWorks(field, wall, 3, 4, 4, ridgeCurtain: true);

        Assert.Equal(Ground.Open, castle.At(wall + 3, ridgeRow));
        Assert.Equal(Ground.Wall, castle.At(wall + 3, size - ridgeRow));
        Assert.Equal(Ground.Gate, castle.At(wall + 3, size / 2));
    }

    [Fact]
    public void AReinforcedFlankDoesNotMoveTheGateCentreOrOpenRowsInsideTheWalls()
    {
        const int size = 200;
        const int wall = BattleSetup.SiegeWallX;
        const int reinforcedRow = 76;
        const int openRow = 80;
        Battlefield field = Battlefield.WithWall(Battlefield.Flat(size), wall);
        byte[] cells = field.Cells.ToArray();
        cells[reinforcedRow * size + wall + 2] = (byte)Ground.Wall;
        Array.Fill(cells, (byte)Ground.Open, openRow * size + wall, 2);
        Battlefield castle = Battlefield.FromCells(size, Terrain.Hills, cells);
        BattleSetup template = BattleSetup.Siege(Content.Value, 7, Hanmoe, Cheonwon);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 7, template.Armies[0], template.Armies[1], field: castle));

        Assert.Equal(FixVec2.FromInts(wall + 1, size / 2), world.GateCentre);
        Assert.False(world.InsideWalls(FixVec2.FromInts(wall + 2, reinforcedRow)));
        Assert.True(world.InsideWalls(FixVec2.FromInts(wall + 3, reinforcedRow)));
        Assert.False(world.InsideWalls(FixVec2.FromInts(wall + 3, openRow)));
    }

    [Theory]
    [InlineData(Terrain.River)]
    [InlineData(Terrain.Coast)]
    public void AWatersideTownOffersAShallowApproachAndKeepsTheGateRoadOpen(Terrain terrain)
    {
        var attackers = new[] { (Content.Value.UnitsOf(Hanmoe)[0].Id, 30) };
        var defenders = new[] { (Content.Value.UnitsOf(Cheonwon)[0].Id, 30) };
        SiegeWorks works = CampaignBattles.TownWorks(3, terrain);
        BattleSetup setup = BattleSetup.ManorSiege(Content.Value, 7, Hanmoe, attackers, Cheonwon, defenders, works,
            terrain, kit: SiegeKit.ForDays(5));
        BattleWorld world = BattleWorld.Create(setup);
        int apron = BattleSetup.SiegeWallX - 2;
        SiegeEngine tower = Assert.Single(world.Engines, engine => engine.Kind == SiegeEngineKind.Tower);
        SiegeEngine ram = Assert.Single(world.Engines, engine => engine.Kind == SiegeEngineKind.Ram);
        bool north = terrain == Terrain.River || world.Field.At(apron - 5, 0) == Ground.Water;
        int direction = north ? -1 : 1;
        int floodedRow = 100 + direction * 24;
        int fordRow = 100 + direction * 29;
        Assert.Equal(Ground.Water, world.Field.At(apron, floodedRow));
        Assert.Equal(Ground.Ford, world.Field.At(apron, fordRow));
        Assert.NotEqual(Ground.Water, world.Field.At(apron, 100));
        Assert.False(world.TryEngineDock(tower, floodedRow, out _));
        Assert.True(world.TryEngineDock(tower, fordRow, out _));
        Assert.True(world.EngineHasRoute(ram));
        if (!north)
        {
            Assert.True(world.EngineHasRoute(tower));
            return;
        }

        Assert.False(world.EngineHasRoute(tower));
        var ai = new BattleAi(0, 0, 9);
        List<SimCommand> commands = ai.Think(world);
        SiegeEngineOrderCommand order = Assert.Single(commands.OfType<SiegeEngineOrderCommand>(), command => command.EngineId == tower.Id);
        Assert.NotEqual(floodedRow, order.Row);
        world.Advance(commands);
        Assert.True(world.EngineHasRoute(tower));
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
