using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class RegionalBattlefieldTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void CampaignArmiesKeepTheSameGroundAcrossLiveScaledAndLaterEncounters()
    {
        ContentDatabase content = Content.Value;
        var world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 42, ContentId.Parse("core:culture/hanmoe"),
            ContentId.Parse("core:culture/cheonwon")));
        Army mine = world.Armies.First(a => !a.Militia);
        Army foe = world.Armies.First(a => !a.Militia && a.Faction != mine.Faction);
        int river = Enumerable.Range(0, world.Regions.Count).First(r =>
            world.RegionData(r).Terrain == Terrain.River && world.WallsOf(r) < CampaignBattles.TownSiegeWalls);
        mine.Node = foe.Node = river;
        var waiting = new PendingBattle(1, mine.Id, foe.Id, river, 720);
        BattleSetup live = CampaignBattles.Setup(world, waiting, CampaignBattles.SeedFor(world.Seed, waiting));
        var later = waiting with { Id = 2, Tick = 8640 };
        ulong laterSeed = CampaignBattles.SeedFor(world.Seed, later);
        Assert.Equal(live.Field.Checksum, CampaignBattles.Setup(world, later, laterSeed, armyBOnLeft: true).Field.Checksum);
        Assert.Equal(live.Field.Checksum, CampaignBattles.ScaledSetup(world, later, laterSeed, 4).Field.Checksum);
        Assert.NotEqual(live.Seed, laterSeed);
        Assert.True(live.Field.Count(Ground.Ford) > 0);
    }

    [Fact]
    public void RoadApproachesJoinAcrossTheRiverAndFollowTheMap()
    {
        ContentDatabase content = Content.Value;
        Region west = content.GetRegion(ContentId.Parse("core:region/nakunseong"));
        Region east = content.Regions.First(r => !r.IsSea && r.Position.X > west.Position.X + 12);
        var position = new MapPoint((west.Position.X + east.Position.X) / 2, Math.Max(west.Position.Y, east.Position.Y) + 40);
        Region at = west with
        {
            Terrain = Terrain.River,
            Position = position,
            Neighbours = [new RegionLink { Region = east.Id, Road = true }, new RegionLink { Region = west.Id, Road = true }],
        };

        Battlefield field = Battlefield.GenerateRegional(9, at, content);
        Assert.Equal(field.Checksum, Battlefield.GenerateRegional(9, at with { Neighbours = at.Neighbours.Reverse().ToArray() }, content).Checksum);
        Assert.Contains(Enumerable.Range(0, 100), y => field.At(0, y) == Ground.Road);
        Assert.Contains(Enumerable.Range(0, 100), y => field.At(199, y) == Ground.Road);
        Assert.Contains(Enumerable.Range(40, 60), y => Enumerable.Range(86, 28).All(x => field.At(x, y) is Ground.Road or Ground.Ford));
        Assert.Equal(0, Battlefield.GenerateRegional(9, at with { Neighbours = [] }, content).Count(Ground.Road));
    }

    [Fact]
    public void FarmsteadsHaveBoundedFootprintsAndKeepTheirTacticsAfterSerialization()
    {
        ContentDatabase content = Content.Value;
        Region origin = content.Regions.First(r => !r.IsSea && r.Terrain == Terrain.Plain && r.Neighbours.Any(l => l.Road));
        Battlefield field = Enumerable.Range(1, 12)
            .Select(seed => Battlefield.GenerateRegional((ulong)seed, origin, content))
            .First(candidate => candidate.Count(Ground.Hamlet) > 0);

        int cells = field.Count(Ground.Hamlet);
        int plot = Battlefield.HamletPlotSize;
        Assert.Contains(cells, new[] { 5 * plot * plot, 10 * plot * plot });
        Assert.Equal(cells / (5 * plot * plot) * 33, field.Count(Ground.Courtyard));
        Assert.False(field.HasWalls);
        Assert.False(Battlefield.AllowsCharge(Ground.Hamlet));
        Assert.Equal(Fix64.FromFraction(5, 6), Battlefield.CoverFactor(Ground.Open, Ground.Hamlet));
        Assert.Equal(Fix64.One, Battlefield.CoverFactor(Ground.Hamlet, Ground.Hamlet));
        Assert.True(Battlefield.SpeedFactor(Ground.Hamlet, mounted: true) < Battlefield.SpeedFactor(Ground.Hamlet, mounted: false));
        Assert.True(FieldPaths.IsBad(Ground.Hamlet, mounted: true));
        Assert.False(FieldPaths.IsBad(Ground.Hamlet, mounted: false));

        var writer = new SimWriter();
        field.Write(writer);
        Battlefield restored = Battlefield.Read(new SimReader(writer.WrittenMemory));
        Assert.Equal(field.Checksum, restored.Checksum);
        Assert.Equal(cells, restored.Count(Ground.Hamlet));
        Assert.Equal(0, Battlefield.GenerateRegional(11, origin with { Neighbours = [] }, content).Count(Ground.Hamlet));
    }

    [Fact]
    public void InfantryCanTakeCoverAtAFieldWallWhileCavalryFindsTheGap()
    {
        const int size = 40;
        const int wallY = 20;
        var cells = new byte[size * size];
        for (int x = 10; x < 31; x++)
        {
            if (x is < 24 or > 27)
            {
                cells[wallY * size + x] = (byte)Ground.StoneBank;
            }
        }

        Battlefield field = Battlefield.FromCells(size, Terrain.Plain, cells);
        var paths = new FieldPaths(field);
        FixVec2 from = FixVec2.FromInts(19, 16);
        FixVec2 to = FixVec2.FromInts(19, 24);
        Assert.True(paths.LineIsClear(from, to, mounted: false));
        Assert.False(paths.LineIsClear(from, to, mounted: true));
        var route = new List<FixVec2>();
        Assert.True(paths.Find(from, to, mounted: true, route));
        Assert.Contains(route, point => point.X >= Fix64.FromInt(24));
        foreach (FixVec2 leg in route)
        {
            Assert.True(paths.LineIsClear(from, leg, mounted: true));
            from = leg;
        }

        Assert.False(field.HasWalls);
        Assert.False(Battlefield.AllowsCharge(Ground.StoneBank));
        Assert.Equal(Fix64.FromFraction(2, 3), Battlefield.CoverFactor(Ground.Open, Ground.StoneBank));
        Assert.Equal(Fix64.One, Battlefield.CoverFactor(Ground.StoneBank, Ground.StoneBank));
        Assert.Equal(Fix64.FromFraction(3, 4), Battlefield.SpeedFactor(Ground.StoneBank, mounted: false));
        Assert.Equal(Fix64.Half, Battlefield.SpeedFactor(Ground.StoneBank, mounted: true));
    }

    [Fact]
    public void RegionalFieldsHaveBoundariesAndReedyBanksWithoutChangingTheFord()
    {
        ContentDatabase content = Content.Value;
        Region plain = content.GetRegion(ContentId.Parse("core:region/geonjeongju"));
        Battlefield boundary = Battlefield.GenerateRegional(211, plain, content);
        Assert.True(boundary.Count(Ground.StoneBank) >= 4);
        Assert.False(boundary.HasWalls);

        Region river = content.GetRegion(ContentId.Parse("core:region/cheonghahyeon"));
        Battlefield wet = Battlefield.GenerateRegional(211, river, content);
        Assert.True(wet.Count(Ground.Marsh) > 80);
        Assert.True(wet.Count(Ground.Ford) > 0);
        Assert.Contains(Enumerable.Range(30, 140), y =>
            Enumerable.Range(86, 28).All(x => wet.At(x, y) is Ground.Road or Ground.Ford));
    }

    [Fact]
    public void RockFacesBlockDirectMovementAndLetOrdersLeadAroundEitherEnd()
    {
        const int size = 200;
        var cells = new byte[size * size];
        for (int y = 92; y < 108; y++)
        {
            for (int x = 76; x < 80; x++)
            {
                cells[y * size + x] = (byte)Ground.Cliff;
            }
        }

        Battlefield field = Battlefield.FromCells(size, Terrain.Mountain, cells);
        Assert.True(field.HasCliffs);
        Assert.False(field.HasWalls);
        var paths = new FieldPaths(field);
        FixVec2 near = FixVec2.FromInts(70, 100);
        FixVec2 otherSide = FixVec2.FromInts(87, 100);
        var route = new List<FixVec2>();
        foreach (bool mounted in new[] { false, true })
        {
            Assert.False(paths.LineIsClear(near, otherSide, mounted));
            Assert.True(paths.Find(near, otherSide, mounted, route));
            Assert.False(paths.Find(near, FixVec2.FromInts(78, 100), mounted, new List<FixVec2>()));
            FixVec2 last = near;
            foreach (FixVec2 waypoint in route)
            {
                Assert.True(paths.CliffsClear(last, waypoint));
                last = waypoint;
            }
        }

        ContentDatabase content = Content.Value;
        var standard = BattleSetup.Skirmish(content, 42, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        var setup = new BattleSetup(content, 42, standard.Armies[0], standard.Armies[1], standard.Generals, field: field);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        BattleWorld world = sim.World;
        FixVec2 beside = world.MarchDestination(FixVec2.FromInts(77, 100), near);
        Assert.Equal(Ground.Open, field.At(beside));
        Assert.True(beside.X < Fix64.FromInt(76));
        sim.Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.MoveTo, TargetPosition = otherSide });
        for (int tick = 0; tick < 650; tick++)
        {
            sim.Submit(new GeneralInputCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, GeneralId = 0, Move = FixVec2.UnitX, Aim = FixVec2.UnitX });
            sim.Advance();
            Assert.NotEqual(Ground.Cliff, field.At(world.Generals[0].Position));
            Assert.NotEqual(Ground.Cliff, field.At(world.Squads[0].Anchor));
        }

        Assert.Equal(otherSide, world.Squads[0].Anchor);
        Assert.True(world.Generals[0].Position.X < Fix64.FromInt(76));
        Assert.True(world.Generals[0].Position.X > Fix64.FromInt(75));
        foreach (ref readonly Soldier soldier in world.Soldiers)
        {
            Assert.NotEqual(Ground.Cliff, field.At(soldier.Position));
        }
    }

    [Fact]
    public void MountainRegionsPutBrokenCliffsAboveOpenValleyRoutes()
    {
        ContentDatabase content = Content.Value;
        Region region = content.GetRegion(ContentId.Parse("core:region/brimstonewilds"));
        Battlefield field = Battlefield.GenerateRegional(211, region, content);
        Assert.InRange(field.Count(Ground.Cliff), 8, 180);
        Assert.Equal(0, Battlefield.GenerateRegional(211, region with { Terrain = Terrain.Plain }, content).Count(Ground.Cliff));
        Assert.Equal(0, Battlefield.Generate(211, Terrain.Mountain).Count(Ground.Cliff));
    }

    [Fact]
    public void RegionalRiverReadsItsValleyAndKeepsTheCrossingWalkable()
    {
        ContentDatabase content = Content.Value;
        Region river = content.GetRegion(ContentId.Parse("core:region/cheonghahyeon"));
        Region highland = content.Regions.First(r => r.Terrain == Terrain.Mountain && !r.IsSea);
        Region lowland = content.Regions.First(r => r.Terrain == Terrain.Plain && !r.IsSea);
        Battlefield gorge = Battlefield.GenerateRegional(211, river with
        {
            Neighbours = [new RegionLink { Region = highland.Id, Road = true }],
        }, content);
        Region basin = river with { Neighbours = [new RegionLink { Region = lowland.Id, Road = true }] };
        Battlefield floodplain = Battlefield.GenerateRegional(211, basin, content);
        Assert.True(floodplain.Count(Ground.Water) > gorge.Count(Ground.Water) * 2);
        Assert.Equal(floodplain.Checksum, Battlefield.GenerateRegional(211, basin, content).Checksum);

        foreach (Battlefield field in new[] { gorge, floodplain })
        {
            Assert.True(field.Count(Ground.Ford) > 0);
            var paths = new FieldPaths(field);
            var route = new List<FixVec2>();
            FixVec2 from = FixVec2.FromInts(65, 100);
            FixVec2 to = FixVec2.FromInts(135, 100);
            Assert.True(paths.Find(from, to, mounted: true, route));
            Assert.Equal(to, route[^1]);
            foreach (FixVec2 leg in route)
            {
                Assert.True(paths.LineIsClear(from, leg, mounted: true));
                from = leg;
            }
            Assert.All(Enumerable.Range(0, field.Size), y =>
                Assert.Contains(Enumerable.Range(84, 32), x => field.At(x, y) is Ground.Water or Ground.Ford));
        }
    }

    [Fact]
    public void ShoreExpandsIntoTidalFlatsWhereItMeetsARiver()
    {
        ContentDatabase content = Content.Value;
        Region sea = content.Regions.First(r => r.IsSea);
        Region river = content.Regions.First(r => r.Terrain == Terrain.River && !r.IsSea);
        Region coast = content.Regions.First(r => r.Terrain == Terrain.Coast && !r.IsSea) with
        {
            Position = new MapPoint(sea.Position.X + 20, sea.Position.Y),
            Neighbours = [new RegionLink { Region = sea.Id }],
        };
        Battlefield bay = Battlefield.GenerateRegional(42, coast, content);
        Battlefield estuary = Battlefield.GenerateRegional(42, coast with
        {
            Neighbours = [new RegionLink { Region = sea.Id }, new RegionLink { Region = river.Id, Road = true }],
        }, content);

        Assert.True(estuary.Count(Ground.Ford) > bay.Count(Ground.Ford) * 2);
        Assert.True(estuary.Count(Ground.Road) > 0);
        for (int y = 0; y < estuary.Size; y++)
        {
            Assert.Equal(Ground.Water, estuary.At(0, y));
            Assert.DoesNotContain(Enumerable.Range(28, 172), x => estuary.At(x, y) is Ground.Water or Ground.Ford);
        }
    }

    [Fact]
    public void MapWaterOrientsTheCoastAndRegionalMountainsHaveUsableDryDeploymentZones()
    {
        ContentDatabase content = Content.Value;
        Region sea = content.Regions.First(r => r.IsSea);
        Region baseRegion = content.Regions.First(r => r.Terrain == Terrain.Coast && !r.IsSea);
        Region coast = baseRegion with
        {
            Position = new MapPoint(sea.Position.X - 30, sea.Position.Y),
            Neighbours = [new RegionLink { Region = sea.Id, Road = true }],
        };
        Battlefield beach = Battlefield.GenerateRegional(17, coast, content);
        Assert.All(Enumerable.Range(0, beach.Size), y => Assert.Equal(Ground.Water, beach.At(199, y)));
        Assert.Equal(0, beach.Count(Ground.Road));
        Assert.NotEqual(beach.Checksum, Battlefield.GenerateRegional(17, coast with { Id = sea.Id }, content).Checksum);

        Battlefield mountain = Battlefield.GenerateRegional(17, coast with { Terrain = Terrain.Mountain }, content);
        Assert.True(mountain.Count(Ground.Hill) > 3000);
        foreach (int startX in new[] { 58, 118 })
        {
            for (int y = 62; y <= 138; y++)
            {
                for (int x = startX; x <= startX + 24; x++)
                {
                    Assert.True(mountain.At(x, y) is Ground.Open or Ground.Road or Ground.Hill);
                }
            }
        }
    }
}
