using System.Runtime.InteropServices;
using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A local footstep, never an order to leave this region. This lifetime
    // ends with the current walk, including a keyboard override or a detour.
    private readonly record struct GateCrossing(GateSurvey Survey, Vector2 Target, RallyOffer? Escort = null);
    private GateCrossing? _gateCrossing;
    internal FieldView? GateField { private get; set; }

    // The automatic walk to the square is a suggestion. A delivery, a
    // conversation or another deliberate destination is not.
    private bool CanTakeGateRally(GateSurvey gate) =>
        SpatialActive && CanOpenTownGuide && AcceptsWorldInput && !_arrivalPending
        && ReferenceEquals(gate, _streetSurvey) && _gateCrossing == null
        && (_walkPath.Count == 0 || _walkingToPlaza && _firstWalkCaption != null)
        && _pendingDoor == null && _returningToLoad == null && _outboundRoad == null
        && _pausedDoor == null && _pausedContact == null && !HasDetour
        && _streetSpeaker == null && _errandWalk == null && _restPartner == null
        && !_joinLunch && !_walkingWithGuard && !_joinedWatch && _marketOrigin < 0
        && _marketReturn == null && !OnMarketWalk && _doorWorker == null && DeliveryFocus() == null
        && _run is { Hero: { } hero } run && !run.World.IsBusy(hero) && !run.World.IsWorkingMarketShift(hero);

    // Inspect the projected cart only on an actual B press. A distant
    // speck at minimum zoom should not redirect the square's shortcut.
    private bool GateRallyKeyReady(GateSurvey gate) =>
        _hero.DistanceSquaredTo(gate.Landing) < 86f * 86f && !MayArrange()
        && CanTakeGateRally(gate) && _spatial!.GateCartInView;

    private bool GateCartAt(Vector2 point) => SpatialActive && _streetSurvey != null
        && !Building && !_arrivalPending && _spatial!.HitsGateCart(point);

    private void TakeGateRally(GateSurvey gate)
    {
        if (CanTakeGateRally(gate) && WaitingGateRally(gate) is { } offer)
            StartGateCrossing(new GateCrossing(gate, default, offer));
    }

    private GateCrossing? PickRoadBeyondGate(Vector2 screen)
    {
        if (!SpatialActive || Inside || Building || _arrivalPending || _streetSurvey is not { } gate
            || _run is not { Autoplay: false, Sleeping: false, AwaitingBattle: null, HeroInCustody: false,
                Hero: { IsAlive: true, TravelTo: < 0, Army: < 0 } }
            || GateField == null || !GateField.WaitingAtGate(gate)
            || _spatial!.RoadUnderPointer(gate, screen) is not { } target
            || !GateField.CanStepOnRoad(gate, target)) return null;
        return new GateCrossing(gate, target);
    }

    private bool StartGateCrossing(GateCrossing walk, bool replaceSuggestion = false)
    {
        // Keep the landing tile for the final step. A blocked arch must
        // never redirect a click to the nearest tile on the other side.
        var at = TileOf(walk.Survey.Landing);
        var plan = walk.Survey.Plan;
        if (!plan.InBounds(at.X, at.Y) || _blocked[at.Y * plan.Width + at.X]) return false;
        if (replaceSuggestion || walk.Escort.HasValue)
        {
            // A blocked sill leaves the old path, host and camera untouched.
            var route = new List<Vector2>();
            if (!TraceWalk(walk.Survey.Landing, route)) return false;
            ClearWalk();
            _walkPath.AddRange(route);
            _walkingToPlaza = true;
            LightStreetWalk();
        }
        else if (!TraceWalk(walk.Survey.Landing, _walkPath)) return false;
        _gateCrossing = walk;
        return true;
    }

    private void FinishGateCrossing(GateCrossing walk)
    {
        var gate = walk.Survey;
        if (!ReferenceEquals(_streetSurvey, gate) || _hero.DistanceSquaredTo(gate.Landing) > 4f
            || GateField is not { } field || !field.WaitingAtGate(gate)) return;
        if (walk.Escort is { } offer)
        {
            // The field's own input becomes available only after Left has
            // resumed it. Still leave the decision to fight at the milestone.
            if (!CanTakeGateRally(gate) || WaitingGateRally(gate) != offer) return;
            Leave();
            if (!field.BeginRallyWalk(offer)) DispatchChanged();
            return;
        }
        if (!field.CanReachRoad(gate, walk.Target)) return;
        // Left resumes the field and hands off the camera synchronously.
        Leave();
        field.StepOntoRoad(gate, walk.Target);
    }
}

public partial class FieldView
{
    private bool _walkingFromGate;

    internal bool WaitingAtGate(GateSurvey gate) => Active && !Visible && !OnWay && !Peek && !InteractionOpen
        && !_postcardFrame && !_spatialDirty && !_sea && _hasTown && ReferenceEquals(_spatial?.SurveyedGate, gate)
        && _hero.DistanceSquaredTo(_gate) < Reach * Reach
        && _run is { Autoplay: false, Sleeping: false, AwaitingBattle: null, HeroInCustody: false,
            Hero: { IsAlive: true, TravelTo: < 0, Army: < 0 } hero } run && run.World.LocationOf(hero) == _region;

    internal bool CanStepOnRoad(GateSurvey gate, Vector2 point) => point.Y > gate.FieldFoot.Y + 6f
        && Walkable(point) && !IsWater(point) && !gate.NearGatePost(gate.ToTown(point), 10f)
        // The seller keeps passing parties 18 units clear. The actual
        // counter step is just inside that margin and is clear of the posts.
        && !NearGatePost(point, keepRackClear: gate.RackFoot is not { } rack || point != RackStep(rack));

    // Do not run the route planner on mouse motion. Only commit a crossing
    // after the walker has reached the sill and both paths are open.
    internal bool CanReachRoad(GateSurvey gate, Vector2 point) => CanStepOnRoad(gate, point)
        && (CanWalkStraight(_hero, point) || PlanFieldWalk(point, new Queue<Vector2>()));

    internal void StepOntoRoad(GateSurvey gate, Vector2 point)
    {
        if (!TownWalkAllowed || !ReferenceEquals(_spatial?.SurveyedGate, gate)
            || !CanStepOnRoad(gate, point)) return;
        _walkingFromGate = WalkToFieldPoint(point);
    }
}

internal sealed partial class TownSpatialView
{
    private readonly List<Vector3> _roadFaces = new();
    private TriangleMesh? _roadPick;

    private void RoadFace(Vector3 a, Vector3 b, Vector3 c)
    {
        _roadFaces.Add(a);
        _roadFaces.Add(b);
        _roadFaces.Add(c);
    }

    // The shader discards the soft shoulders and worn ends. Clip the
    // pointer mesh once to the solid wheel tracks, in the same triangles.
    // Keep a conservative margin for the shader's subpixel grass and grit.
    private void RoadInk(Vector4 a, Vector4 b, Vector4 c)
    {
        const float ink = .60f;
        if (a.W < ink && b.W < ink && c.W < ink) return;
        if (a.W >= ink && b.W >= ink && c.W >= ink)
        {
            RoadFace(Pos(a), Pos(b), Pos(c));
            return;
        }
        Span<Vector3> polygon = stackalloc Vector3[4];
        int count = 0;
        Vector4 from = c;
        for (int i = 0; i < 3; i++)
        {
            Vector4 to = i == 0 ? a : i == 1 ? b : c;
            if ((from.W >= ink) != (to.W >= ink))
                polygon[count++] = Pos(from).Lerp(Pos(to), (ink - from.W) / (to.W - from.W));
            if (to.W >= ink) polygon[count++] = Pos(to);
            from = to;
        }
        for (int i = 2; i < count; i++) RoadFace(polygon[0], polygon[i - 1], polygon[i]);

        static Vector3 Pos(Vector4 p) => new(p.X, p.Y, p.Z);
    }

    internal Vector2? RoadUnderPointer(GateSurvey gate, Vector2 screen)
    {
        if (_roadFaces.Count == 0 || _shownFork is not { } shown
            || !ReferenceEquals(shown.Fork, gate.Fork) || shown.Revision != gate.Fork.Revision
            || !gate.Fork.Overlaps(ViewToGround(screen), 28f)) return null;
        if (_roadPick == null)
        {
            var shape = new TriangleMesh();
            if (!shape.CreateFromFaces(CollectionsMarshal.AsSpan(_roadFaces)))
            {
                shape.Dispose();
                _roadFaces.Clear();
                return null;
            }
            _roadPick = shape;
        }

        var (pixel, camera, ray) = StreetRay(screen);
        using var hit = _roadPick.IntersectSegment(camera.Origin + ray * CameraNear, camera.Origin + ray * CameraFar);
        if (hit.Count == 0) return null;
        Vector3 at = hit["position"].AsVector3();
        float reach = (camera.Origin - at).Dot(camera.Basis.Z);
        if (StreetMeshInFront(camera, ray, pixel, reach) || CoversDelivery(camera.Origin, ray, reach)
            || GateStandInFront(gate, camera.Origin, at)) return null;
        return gate.ToField(new Vector2(at.X, at.Z / DepthScale));
    }

    // The cloth and the stall counter have separate materials from the
    // wall cutaway. Both occlude the road and the cart parked beyond it.
    private static bool GateStandInFront(GateSurvey gate, Vector3 eye, Vector3 at)
    {
        foreach (var stand in gate.GateStands)
        {
            var centre = Spatial(stand.Feet + Vector2.Up * 9f);
            Vector3 origin = eye - centre;
            Vector3 end = at - centre;
            if (new Aabb(-8.55f, 9.8f, -7f, 17.1f, 4f, 14.4f).IntersectsSegment(origin, end)
                || new Aabb(-7f, 0f, -2.5f, 14f, 5.7f, 5f).IntersectsSegment(origin, end)) return true;
        }
        return false;
    }
}
