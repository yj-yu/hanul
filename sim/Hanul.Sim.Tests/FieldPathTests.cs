using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public class FieldPathTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Karamsar = ContentId.Parse("core:culture/karamsar");

    [Fact]
    public void AFlatFieldNeedsNoRoute()
    {
        var paths = new FieldPaths(Battlefield.Flat(200));
        Assert.True(paths.LineIsClear(FixVec2.FromInts(10, 10), FixVec2.FromInts(190, 150), mounted: true));
        var route = new List<FixVec2>();
        Assert.True(paths.Find(FixVec2.FromInts(10, 10), FixVec2.FromInts(190, 150), mounted: false, route));
        Assert.Single(route);
        Assert.Equal(FixVec2.FromInts(190, 150), route[0]);
    }

    [Fact]
    public void RoutesCrossTheRiverAtAFordAndNeverWade()
    {
        Battlefield field = Battlefield.Generate(99, Terrain.River);
        var paths = new FieldPaths(field);
        FixVec2 from = FixVec2.FromInts(70, 100);
        FixVec2 to = FixVec2.FromInts(130, 100);
        Assert.False(paths.LineIsClear(from, to, mounted: false));
        var route = new List<FixVec2>();
        Assert.True(paths.Find(from, to, mounted: false, route));
        Assert.True(route.Count >= 2, "A crossing needs at least a ford and the goal.");
        Assert.Equal(to, route[^1]);

        bool forded = false;
        FixVec2 position = from;
        foreach (FixVec2 waypoint in route)
        {
            Fix64 length = FixVec2.Distance(position, waypoint);
            int samples = System.Math.Max(1, length.FloorToInt() * 2);
            for (int i = 0; i <= samples; i++)
            {
                FixVec2 point = FixVec2.Lerp(position, waypoint, Fix64.FromFraction(i, samples));
                Ground ground = field.At(point);
                Assert.NotEqual(Ground.Water, ground);
                Assert.NotEqual(Ground.Marsh, ground);
                forded |= ground == Ground.Ford;
            }

            position = waypoint;
        }

        Assert.True(forded, "The route never touched a ford.");
    }

    [Fact]
    public void MountsSkirtWoodsThatMenWalkThrough()
    {
        Battlefield field = Battlefield.Generate(42, Terrain.Forest);
        var paths = new FieldPaths(field);
        int forestCell = -1;
        for (int i = 0; i < field.Cells.Length && forestCell < 0; i++)
        {
            if (field.Cells[i] == (byte)Ground.Forest)
            {
                forestCell = i;
            }
        }

        Assert.True(forestCell >= 0);
        FixVec2 inWoods = new(Fix64.FromInt(forestCell % field.Size) + Fix64.Half, Fix64.FromInt(forestCell / field.Size) + Fix64.Half);
        Assert.False(FieldPaths.IsBad(Ground.Forest, mounted: false));
        Assert.True(FieldPaths.IsBad(Ground.Forest, mounted: true));
        Assert.True(paths.LineIsClear(inWoods, inWoods, mounted: false));
        Assert.False(paths.LineIsClear(inWoods, inWoods, mounted: true));
        Assert.True(FieldPaths.TileCost(Ground.Water, mounted: false) > 10 * FieldPaths.TileCost(Ground.Ford, mounted: false));
    }

    [Fact]
    public void AnOrderedSquadMarchesRoundThroughTheFord()
    {
        Battlefield field = Battlefield.Generate(99, Terrain.River);
        BattleSetup setup = BattleSetup.Skirmish(Content.Value, 99, Hanmoe, Karamsar, terrain: Terrain.River);
        BattleWorld world = BattleWorld.Create(setup);
        Squad infantry = world.Squads.First(q => q.Side == 0 && world.UnitTypeOf(q).Role == UnitRole.Infantry);
        FixVec2 goal = new(Fix64.FromInt(field.Size - 40), infantry.Anchor.Y);
        var preview = new List<FixVec2>();
        var hasher = new Hanul.Sim.Hashing.StateHasher();
        world.WriteHash(hasher);
        ulong before = hasher.Finish();
        world.PreviewMarchRoute(infantry, goal, preview);
        Assert.True(preview.Count >= 2);
        Assert.Empty(infantry.Path);
        hasher.Reset();
        world.WriteHash(hasher);
        Assert.Equal(before, hasher.Finish());

        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = infantry.Id, Order = SquadOrderKind.MoveTo, TargetPosition = goal },
        });

        Assert.Equal(preview, infantry.Path);
        bool forded = false;
        int ticks = 1;
        for (; ticks < 6000 && world.Squads[infantry.Id].Order == SquadOrderKind.MoveTo; ticks++)
        {
            world.Advance(Array.Empty<SimCommand>());
            Ground footing = field.At(world.Squads[infantry.Id].Anchor);
            Assert.NotEqual(Ground.Water, footing);
            forded |= footing == Ground.Ford;
        }

        Assert.Equal(SquadOrderKind.Hold, world.Squads[infantry.Id].Order);
        Assert.True(forded, "The squad reached its goal without using a ford.");
        Assert.Empty(world.Squads[infantry.Id].Path);
    }

    [Fact]
    public void MarchPreviewShowsTheOpenEdgeButOmitsAnUnreachableCrossing()
    {
        const int size = 200;
        const int cliff = 90;
        var cells = new byte[size * size];
        for (int y = 0; y < size; y++)
        {
            cells[y * size + cliff] = (byte)Ground.Cliff;
        }

        ContentDatabase content = Content.Value;
        BattleSetup standard = BattleSetup.Skirmish(content, 42, Hanmoe, Karamsar);
        Battlefield field = Battlefield.FromCells(size, Terrain.Mountain, cells);
        BattleWorld world = BattleWorld.Create(new BattleSetup(content, 42, standard.Armies[0], standard.Armies[1],
            standard.Generals, field: field));
        Squad squad = world.Squads.First(s => s.Side == 0);
        var route = new List<FixVec2>();

        FixVec2 rock = FixVec2.FromInts(cliff, 100);
        world.PreviewMarchRoute(squad, rock, route);
        Assert.Equal(world.MarchDestination(rock, squad.Anchor), route.Last());
        Assert.Equal(Ground.Open, field.At(route.Last()));
        Assert.True(route.Last().X < Fix64.FromInt(cliff));

        FixVec2 farSide = FixVec2.FromInts(cliff + 10, 100);
        world.PreviewMarchRoute(squad, farSide, route);
        Assert.Empty(route);

        FixVec2 previousWaypoint = FixVec2.FromInts(cliff + 4, 100);
        FixVec2 originalAnchor = squad.Anchor;
        world.PreviewMarchRoute(squad, previousWaypoint, farSide, route);
        Assert.Equal(farSide, Assert.Single(route));
        Assert.Equal(originalAnchor, squad.Anchor);
        Assert.Empty(squad.Path);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(0, true)]
    public void MarchPreviewOnlyReachesTheGateWhenOpen(int gateHp, bool reachable)
    {
        ContentDatabase content = Content.Value;
        BattleSetup siege = BattleSetup.Siege(content, 7, Hanmoe, Karamsar, terrain: Terrain.Mountain);
        BattleWorld world = BattleWorld.Create(new BattleSetup(content, 7, siege.Armies[0], siege.Armies[1],
            siege.Generals, field: siege.Field) { GateHp = gateHp });
        Squad squad = world.Squads.First(s => s.Side == 0);
        squad.Anchor = world.GateCentre - FixVec2.FromInts(8, 0);
        var route = new List<FixVec2> { squad.Anchor };

        world.PreviewMarchRoute(squad, world.GateCentre, route);

        Assert.Equal(reachable ? Ground.Road : Ground.Gate, world.GroundAt(world.GateCentre));
        if (reachable)
        {
            Assert.Equal(world.GateCentre, route.Last());
        }
        else
        {
            Assert.Empty(route);
        }
    }

    [Fact]
    public void OnTheFlatFieldSquadsStillMarchStraight()
    {
        BattleSetup setup = BattleSetup.Skirmish(Content.Value, 7, Hanmoe, Karamsar);
        BattleWorld world = BattleWorld.Create(setup);
        Squad infantry = world.Squads.First(q => q.Side == 0 && world.UnitTypeOf(q).Role == UnitRole.Infantry);
        FixVec2 start = infantry.Anchor;
        FixVec2 goal = FixVec2.FromInts(150, 60);
        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = infantry.Id, Order = SquadOrderKind.MoveTo, TargetPosition = goal },
        });
        for (int tick = 0; tick < 120; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
            Assert.Empty(world.Squads[infantry.Id].Path);
            FixVec2 anchor = world.Squads[infantry.Id].Anchor;
            Fix64 cross = FixVec2.Cross(goal - start, anchor - start);
            Assert.True(Fix64.Abs(cross) < Fix64.FromInt(1), $"Left the straight line at tick {tick}: {cross}.");
        }
    }
}
