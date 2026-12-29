using System.Numerics;
using Hanul.Client.Campaign;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FieldWaypointSelectionTests
{
    [Fact]
    public void ReachedCornersSelectTheNextSegmentInTheSameUpdate()
    {
        Vector2 position = new(10f, 20f);
        Vector2 next = new(10f, 26f);
        Vector2 final = new(16f, 26f);
        Vector2? target = position;
        var pending = new Queue<Vector2>(new[] { position, position + new Vector2(0.005f, 0f), next, final });

        Assert.False(FieldWaypointSelection.SkipReached(position, ref target, pending, Vector2.DistanceSquared));
        Assert.Equal<Vector2?>(next, target);
        Assert.Equal(final, Assert.Single(pending));
        Assert.False(FieldWaypointSelection.SkipReached(position, ref target, pending, Vector2.DistanceSquared));
        Assert.Equal<Vector2?>(next, target);
        Assert.Equal(final, Assert.Single(pending));
    }

    [Fact]
    public void FinalArrivalIsReportedOnlyOnceEvenWithDuplicatePoints()
    {
        Vector2 position = new(10f, 20f);
        Vector2? target = position;
        var pending = new Queue<Vector2>(new[] { position, position });

        Assert.True(FieldWaypointSelection.SkipReached(position, ref target, pending, Vector2.DistanceSquared));
        Assert.Null(target);
        Assert.Empty(pending);
        Assert.False(FieldWaypointSelection.SkipReached(position, ref target, pending, Vector2.DistanceSquared));
    }

    [Fact]
    public void SingleFinalTargetIsNotClearedUntilReached()
    {
        Vector2 position = Vector2.Zero;
        Vector2? target = new Vector2(0.02f, 0f);
        var pending = new Queue<Vector2>();

        Assert.False(FieldWaypointSelection.SkipReached(position, ref target, pending, Vector2.DistanceSquared));
        Assert.Equal<Vector2?>(new Vector2(0.02f, 0f), target);
        Assert.True(FieldWaypointSelection.SkipReached(new Vector2(0.02f, 0f), ref target, pending, Vector2.DistanceSquared));
        Assert.Null(target);
    }

    [Fact]
    public void MissingTargetDoesNotConsumeTheQueueOrReportArrival()
    {
        Vector2? target = null;
        var pending = new Queue<Vector2>(new[] { Vector2.One });

        Assert.False(FieldWaypointSelection.SkipReached(Vector2.Zero, ref target, pending, Vector2.DistanceSquared));
        Assert.Null(target);
        Assert.Equal(Vector2.One, Assert.Single(pending));
    }

    private sealed class Route
    {
        public Func<Vector2, float> Speed { get; init; } = _ => 52f;
        public Func<Vector2, Vector2, bool> CanWalk { get; init; } = (_, _) => true;
        public List<(Vector2 From, Vector2 To, bool Corner)> Legs { get; } = new();
    }

    private static FieldWaypointSelection.RouteResult Advance(Route route, ref Vector2 position,
        ref Vector2? target, Queue<Vector2> pending, float seconds, out float travelled) =>
        FieldWaypointSelection.Advance(ref position, ref target, pending, seconds, route,
            Vector2.DistanceSquared,
            static (a, b, distance) => a + (b - a) * (distance / Vector2.Distance(a, b)),
            static (r, at) => r.Speed(at), static (r, a, b) => r.CanWalk(a, b),
            static (r, a, b, corner) => r.Legs.Add((a, b, corner)), out travelled);

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void LocalRouteSpendsOneSecondOfWalkingAcrossCorners(int fps)
    {
        var route = new Route();
        Vector2 position = Vector2.Zero;
        Vector2? target = new Vector2(2f, 0f);
        var pending = new Queue<Vector2>(new[] { new Vector2(2f, 10f), new Vector2(100f, 10f) });
        float total = 0f;
        for (int i = 0; i < fps; i++)
        {
            Assert.Equal(FieldWaypointSelection.RouteResult.Pending,
                Advance(route, ref position, ref target, pending, 1f / fps, out float travelled));
            total += travelled;
        }

        Assert.InRange(total, 51.98f, 52.02f);
        Assert.InRange(position.X, 41.98f, 42.02f);
        Assert.Equal(10f, position.Y);
        Assert.Contains(route.Legs, leg => leg.Corner && leg.To == new Vector2(2f, 0f));
        Assert.Contains(route.Legs, leg => leg.Corner && leg.To == new Vector2(2f, 10f));
        Assert.All(route.Legs, leg => Assert.True(leg.From.X == leg.To.X || leg.From.Y == leg.To.Y));
    }

    [Fact]
    public void RemainingFrameTimeUsesTheNextLegsSpeed()
    {
        var route = new Route { Speed = at => at.X < 2f ? 20f : 10f };
        Vector2 position = Vector2.Zero;
        Vector2? target = new Vector2(2f, 0f);
        var pending = new Queue<Vector2>(new[] { new Vector2(2f, 10f) });

        Assert.Equal(FieldWaypointSelection.RouteResult.Pending,
            Advance(route, ref position, ref target, pending, 0.2f, out float travelled));
        Assert.Equal(2f, position.X);
        Assert.InRange(position.Y, 0.9999f, 1.0001f);
        Assert.InRange(travelled, 2.9999f, 3.0001f);
    }

    [Fact]
    public void BlockedSecondLegPreservesOnlyTheAcceptedMovement()
    {
        var route = new Route { CanWalk = (from, to) => from.Y == to.Y };
        Vector2 position = Vector2.Zero;
        Vector2? target = new Vector2(2f, 0f);
        var pending = new Queue<Vector2>(new[] { new Vector2(2f, 10f) });

        Assert.Equal(FieldWaypointSelection.RouteResult.Blocked,
            Advance(route, ref position, ref target, pending, 0.2f, out float travelled));
        Assert.Equal(new Vector2(2f, 0f), position);
        Assert.Equal(2f, travelled);
        Assert.True(Assert.Single(route.Legs).Corner);
        Assert.Equal<Vector2?>(new Vector2(2f, 10f), target);
    }

    [Fact]
    public void DuplicateCornersAndFinalArrivalNeverOvershootOrRepeat()
    {
        var route = new Route();
        Vector2 position = Vector2.Zero;
        Vector2? target = position;
        var corner = new Vector2(2f, 0f);
        var final = new Vector2(2f, 2f);
        var pending = new Queue<Vector2>(new[] { position, corner, corner, final, final });

        Assert.Equal(FieldWaypointSelection.RouteResult.Arrived,
            Advance(route, ref position, ref target, pending, 1f, out float travelled));
        Assert.Equal(final, position);
        Assert.Equal(4f, travelled);
        Assert.Null(target);
        Assert.Empty(pending);
        Assert.Equal(2, route.Legs.Count);
        Assert.Equal(FieldWaypointSelection.RouteResult.Pending,
            Advance(route, ref position, ref target, pending, 1f, out travelled));
        Assert.Equal(0f, travelled);
        Assert.Equal(2, route.Legs.Count);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    public void InvalidOrEmptyFrameDoesNotMoveAnUnreachedRoute(float seconds)
    {
        var route = new Route();
        Vector2 position = Vector2.Zero;
        Vector2? target = Vector2.One;
        var pending = new Queue<Vector2>();
        Assert.Equal(FieldWaypointSelection.RouteResult.Pending,
            Advance(route, ref position, ref target, pending, seconds, out float travelled));
        Assert.Equal(Vector2.Zero, position);
        Assert.Equal<Vector2?>(Vector2.One, target);
        Assert.Equal(0f, travelled);
        Assert.Empty(route.Legs);
    }

    [Fact]
    public void BlockedRouteCountsOnlyCompletedLegsTowardsFootContact()
    {
        var corner = new Vector2(6f, 0f);
        var stop = new Vector2(6f, 6f);
        var blocked = new Vector2(18f, 6f);
        var route = new Route { CanWalk = (_, to) => to != blocked };
        Vector2 position = Vector2.Zero;
        Vector2? target = corner;
        var pending = new Queue<Vector2>(new[] { stop, blocked });

        Assert.Equal(FieldWaypointSelection.RouteResult.Blocked,
            Advance(route, ref position, ref target, pending, 1f, out float travelled));
        Assert.Equal(stop, position);
        Assert.Equal<Vector2?>(blocked, target);
        Assert.Equal(new[] { corner, stop }, route.Legs.Select(leg => leg.To).ToArray());
        Assert.Equal(12f, travelled);

        // The straight line to the stop would miss the contact at the turn's end.
        float chordPhase = 0f;
        float phase = 0f;
        Assert.False(FieldStepCadence.Advance(ref chordPhase, position.Length(), onLand: true));
        Assert.True(FieldStepCadence.Advance(ref phase, travelled, onLand: true));
        Assert.Equal(12f, phase);
        Assert.Equal(FieldWaypointSelection.RouteResult.Blocked,
            Advance(route, ref position, ref target, pending, 1f, out travelled));
        Assert.Equal(0f, travelled);
        Assert.False(FieldStepCadence.Advance(ref phase, travelled, onLand: true));
        Assert.Equal(12f, phase);
    }

    [Fact]
    public void LocalRouteWiringRetainsPerLegCollisionTrailAndSingleFrameStride()
    {
        string move = ClientSource.CampaignMethod("FieldView.cs", "private void MoveHero(");
        Assert.Contains("else if (_walkTo.HasValue)\n        {\n            if (!travelling && _way < 0)", move);
        Assert.Contains("if (IncomingGate?.Exit != null && UseSpatial && !_spatialDirty) return;\n                WalkLocalFieldRoute(delta);\n                return;", move);

        string local = ClientSource.CampaignMethod("FieldView.cs", "private void WalkLocalFieldRoute(");
        Assert.Contains("FieldWaypointSelection.Advance(ref _hero, ref _walkTo, _exitSteps, delta, this,", local);
        Assert.Contains("static (a, b, distance) => a.MoveToward(b, distance)", local);
        Assert.Contains("static (view, at) => view.LocalRoutePace(at)", local);
        Assert.Contains("static (view, a, b) => view.CanWalkStraight(a, b)", local);
        Assert.Contains("static (view, a, b, corner) => view.RecordLocalFieldLeg(a, b, corner)", local);
        Assert.Contains("_moving = travelled > 0.001f;\n        if (_moving)\n        {\n            _localRouteTravelled = travelled;", local);
        Assert.Contains("AdvanceFieldStride(travelled);", local);
        Assert.Equal(2, local.Split("AdvanceFieldStride(", StringSplitOptions.None).Length);
        Assert.Contains("RouteResult.Blocked)\n        {\n            CancelFieldWalk();", local);
        Assert.Contains("else if (result == FieldWaypointSelection.RouteResult.Arrived)", local);
        Assert.Contains("Arrived();", local);

        string pace = ClientSource.CampaignMethod("FieldView.cs", "private float LocalRoutePace(");
        Assert.Contains("NearRoad(at, 8) ? 1.25f : 1f", pace);
        Assert.Contains("return pace * _run!.Time.LocalWalkMultiplier * Footing(at);", pace);
        string leg = ClientSource.CampaignMethod("FieldView.cs", "private void RecordLocalFieldLeg(");
        Assert.Contains("Vector2 movement = to - from;", leg);
        Assert.Contains("FaceTravel(movement);", leg);
        Assert.Contains("RecordFieldTrailLeg(_trail, from, to, corner);", leg);
        string trail = ClientSource.CampaignMethod("FieldView.cs", "private static void RecordFieldTrailLeg(");
        Assert.Contains("FieldFollowerMotion.RecordLocalLeg(trail, from, to, corner, static (a, b) => a.DistanceSquaredTo(b))", trail);
        Assert.DoesNotContain("AdvanceFieldStride(", pace + leg + trail);
    }

    [Fact]
    public void LocalTrailKeepsNearCornersWithoutDuplicatingAStop()
    {
        var trail = new List<Vector2>();
        var foot = Vector2.Zero;
        var turn = new Vector2(6, 0);
        FieldFollowerMotion.RecordLocalLeg(trail, foot, turn, false, Vector2.DistanceSquared);
        Assert.Equal(foot, Assert.Single(trail));
        FieldFollowerMotion.RecordLocalLeg(trail, turn, turn, true, Vector2.DistanceSquared);
        FieldFollowerMotion.RecordLocalLeg(trail, turn, turn, true, Vector2.DistanceSquared);
        FieldFollowerMotion.RecordLocalLeg(trail, turn, turn + Vector2.UnitY, true, Vector2.DistanceSquared);
        Assert.Equal(new[] { turn + Vector2.UnitY, turn, foot }, trail);
    }

    [Fact]
    public void FortyFirstFootprintDropsOnlyTheOldestAndFitsTheSavedColumn()
    {
        Assert.Equal(40, SavedEscortPost.MaxTrail);
        var trail = new List<Vector2>(SavedEscortPost.MaxTrail);
        for (int i = 0; i < 40; i++)
        {
            FieldFollowerMotion.RecordLocalLeg(trail, new Vector2(i * 7, 0), new Vector2((i + 1) * 7, 0),
                false, Vector2.DistanceSquared);
        }
        Assert.Equal(Enumerable.Range(1, 40).Reverse().Select(i => new Vector2(i * 7, 0)), trail);
        Assert.Equal(40, trail.Capacity);
    }

    [Fact]
    public void FieldMovementRetainsManualCancellationCollisionAndMeasuredStride()
    {
        string move = ClientSource.CampaignMethod("FieldView.cs", "private void MoveHero(");
        string manual = move.Split("else if (_walkTo.HasValue)", StringSplitOptions.None)[0];
        Assert.Contains("Vector2 move = travelling ? Vector2.Zero : ManualDirection();", manual);
        Assert.Contains("if (move == Vector2.Zero && !travelling && _walkTo == null)\n            {\n                StepBeyondGate();\n                return;", manual);
        Assert.Contains("bool manualLocal = !travelling && _way < 0 && !_sea && move != Vector2.Zero;", manual);
        Assert.Contains("InterruptFieldWalk();", manual);
        Assert.DoesNotContain("SkipReached", manual);
        Assert.Contains("if (FieldWaypointSelection.SkipReached(_hero, ref _walkTo, _exitSteps,", move);
        Assert.Contains("Arrived();\n            }\n            else if (_walkTo is { } target)\n            {\n                move = (target - _hero).Normalized();", move);
        Assert.Contains("if (manualLocal) next = PassHaltedCart(from, next);\n        if (travelling || CanWalkStraight(_hero, next))", move);
        Assert.Contains("else if (_walkTo is null && next.X != _hero.X && CanWalkStraight(_hero, new Vector2(next.X, _hero.Y)))", move);
        Assert.Contains("else if (_walkTo is null && next.Y != _hero.Y && CanWalkStraight(_hero, new Vector2(_hero.X, next.Y)))", move);
        Assert.Contains("else\n        {\n            CancelFieldWalk();\n            _moving = false;\n            return;\n        }", move);
        Assert.Contains("Vector2 travelled = _hero - from;\n        _moving = travelled.LengthSquared() > 0.000001f;", move);
        Assert.Contains("FaceTravel(travelled);\n        AdvanceFieldStride(travelled.Length());", move);
        string interrupt = ClientSource.CampaignMethod("FieldView.Navigation.cs", "private void InterruptFieldWalk(");
        Assert.Contains("if (_rallyWalk != null && _onTownRoad && _walkTo.HasValue) HaltRallyWalk();\n        else CancelFieldWalk();", interrupt);
        string halt = ClientSource.CampaignMethod("FieldView.Rally.cs", "private void HaltRallyWalk(");
        Assert.Contains("CaptureRallyTrail();\n            _waitingCart = (offer, _hero);\n            _rallyWalk = null;", halt);
        Assert.EndsWith("}\n        CancelFieldWalk();\n    }", halt);
        string cancel = ClientSource.CampaignMethod("FieldView.Navigation.cs", "private void CancelFieldWalk(");
        Assert.DoesNotContain("_waitingCart =", cancel);
        Assert.Contains("_onTownRoad = false;", cancel);
        Assert.Contains("_crossingPorters = false;", cancel);
        Assert.Contains("_walkTo = null;", cancel);
        Assert.Contains("_exitSteps.Clear();", cancel);
        Assert.Contains("_fieldArrival = null;", cancel);
        Assert.Contains("_pendingBeast = null;", cancel);
        Assert.Contains("_pendingNode = null;", cancel);
    }
}
