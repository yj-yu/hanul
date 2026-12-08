using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public class FormationAndGridTests
{
    [Fact]
    public void LineFormationIsThreeRanksDeep()
    {
        int width = FormationLayout.WidthFor(FormationKind.Line, 60);
        Assert.Equal(20, width);

        FixVec2 first = FormationLayout.LocalSlot(FormationKind.Line, width, 0);
        FixVec2 last = FormationLayout.LocalSlot(FormationKind.Line, width, 19);
        FixVec2 secondRank = FormationLayout.LocalSlot(FormationKind.Line, width, 20);

        Assert.Equal(Fix64.Zero, first.X);
        Assert.Equal(Fix64.FromFraction(-19, 2), first.Y);
        Assert.Equal(Fix64.FromFraction(19, 2), last.Y);
        Assert.Equal(Fix64.FromInt(-1), secondRank.X);
        Assert.Equal(first.Y, secondRank.Y);
    }

    [Fact]
    public void OtherFormationsHaveExpectedWidths()
    {
        Assert.Equal(4, FormationLayout.WidthFor(FormationKind.Column, 60));
        Assert.Equal(8, FormationLayout.WidthFor(FormationKind.Square, 60));
        Assert.Equal(20, FormationLayout.WidthFor(FormationKind.Loose, 60));
        Assert.Equal(Fix64.FromInt(2), FormationLayout.Spacing(FormationKind.Loose));
        Assert.Equal(1, FormationLayout.WidthFor(FormationKind.Line, 1));
        Assert.Equal(FixVec2.Zero, FormationLayout.LocalSlot(FormationKind.Line, 1, 0));
    }

    [Fact]
    public void RotationTurnsTheFrontTowardTheFacing()
    {
        FixVec2 local = FormationLayout.LocalSlot(FormationKind.Line, 20, 20);
        Fix64 cos = Fix64.Cos(Fix64.Pi);
        Fix64 sin = Fix64.Sin(Fix64.Pi);
        FixVec2 rotated = FormationLayout.Rotate(local, cos, sin);

        // Facing -x: the second rank (local x = -1) stands at +x.
        Assert.InRange(rotated.X.ToDouble(), 0.999, 1.001);
        Assert.InRange(rotated.Y.ToDouble(), 9.499, 9.501);
    }

    [Fact]
    public void GridReturnsNeighboursInCellThenIdOrder()
    {
        var soldiers = new Soldier[5];
        soldiers[0] = Alive(0, 10, 10);
        soldiers[1] = Alive(1, 11, 10);
        soldiers[2] = Alive(2, 150, 150);
        soldiers[3] = Alive(3, 10, 11);
        soldiers[4] = Alive(4, 12, 12);
        soldiers[4].State = SoldierState.Dead;

        var grid = new SpatialGrid(200, 4, soldiers.Length);
        grid.Rebuild(soldiers);

        var results = new List<int>();
        grid.Query(FixVec2.FromInts(10, 10), Fix64.FromInt(1), results);
        Assert.Equal(new[] { 0, 1, 3 }, results);

        results.Clear();
        grid.Query(FixVec2.FromInts(199, 199), Fix64.FromInt(60), results);
        Assert.Equal(new[] { 2 }, results);

        results.Clear();
        grid.Query(FixVec2.FromInts(-50, -50), Fix64.FromInt(5), results);
        Assert.Empty(results);
    }

    [Fact]
    public void EnemyCandidatesSkipOnlyFriendlyCellsAndPreserveOrderAfterRebuild()
    {
        Soldier[] soldiers =
        {
            Alive(0, 5, 10),
            Alive(1, 10, 10),
            Alive(2, 10, 11),
            Alive(3, 13, 10),
        };
        soldiers[2].Side = 1;
        soldiers[3].Side = 2;

        var grid = new SpatialGrid(32, 4, soldiers.Length);
        var results = new List<int> { 99 };
        FixVec2 centre = FixVec2.FromInts(10, 10);
        Fix64 radius = Fix64.FromInt(6);
        grid.Rebuild(soldiers);
        grid.QueryEnemyCandidates(centre, radius, 0, results);
        Assert.Equal(new[] { 99, 1, 2, 3 }, results);

        soldiers[2].State = SoldierState.Dead;
        grid.Rebuild(soldiers);
        results.Clear();
        grid.QueryEnemyCandidates(centre, radius, 0, results);
        Assert.Equal(new[] { 3 }, results);

        results.Clear();
        grid.QueryEnemyCandidates(centre, radius, 256, results);
        Assert.Equal(new[] { 0, 1, 3 }, results);
    }

    [Fact]
    public void EnemyRowBoundsKeepMixedCellsAndForgetDeadOrMovedSoldiers()
    {
        Soldier[] soldiers = [Alive(0, 1, 9), Alive(1, 9, 10), Alive(2, 9, 11), Alive(3, 22, 10)];
        soldiers[2].Side = 1;
        soldiers[3].Side = 2;
        var grid = new SpatialGrid(32, 4, soldiers.Length, trimEnemyQueries: true);
        grid.Rebuild(soldiers);

        Assert.Equal((2, 5), Bounds(2, side: 0));
        Assert.Equal((0, 5), Bounds(2, side: 1));
        Assert.Equal((3, 5), Bounds(2, side: 1, first: 3));
        Assert.Equal((0, 7), Bounds(2, side: 2));

        soldiers[2].State = SoldierState.Dead;
        soldiers[3].Position = FixVec2.FromInts(31, 31);
        grid.Rebuild(soldiers);

        var empty = Bounds(2, side: 0);
        Assert.True(empty.First > empty.Last);
        Assert.Equal((0, 2), Bounds(2, side: 1));
        Assert.Equal((7, 7), Bounds(7, side: 0));
        Assert.Equal((7, 7), Bounds(7, side: 1));

        (int First, int Last) Bounds(int row, int side, int first = 0, int last = 7)
        {
            grid.LimitEnemyColumns(row, side, ref first, ref last);
            return (first, last);
        }
    }

    [Theory]
    [InlineData(1, 8, 0)]
    [InlineData(1, 9, 1)]
    [InlineData(1, 2, 4)]
    [InlineData(0, -20, 0)]
    [InlineData(7, 40, 0)]
    public void GridCellLowerBoundIncludesSharedEdgesAndClampedCoordinates(int cell, int coordinate, int expected)
    {
        var grid = new SpatialGrid(32, 4, 0);
        Assert.Equal(Fix64.FromInt(expected), grid.CellAxisDistanceSquared(Fix64.FromInt(coordinate), cell));
    }

    private static Soldier Alive(int id, int x, int y) => new()
    {
        Id = id,
        Position = FixVec2.FromInts(x, y),
        State = SoldierState.Fighting,
        TargetId = -1,
    };
}
