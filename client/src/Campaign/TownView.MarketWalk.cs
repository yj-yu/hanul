using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private void PrepareMarketWalk(TownSpatialView view, Vector2I door, Vector2 outward, List<Vector2I> path)
    {
        // PathTo with free paving follows the same neighbours as WalkTo.
        // Keep the bend around the stand instead of ending on its blocked tile.
        var points = new Vector2[path.Count + 1];
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 offset = (Vector2)((i == 0 ? door : path[i - 1]) - door);
            if (!view.MarketPaving(RoomExitPoint, offset.Dot(outward.Orthogonal()), offset.Dot(outward),
                    outward, out points[i])) return;
        }
        view.SetMarketPath(points);
    }

    // The two side streets deliberately exclude the central crossing.
    // The visitor waiting at this very door occupies the crossing itself.
    private Npc? AtOurDoor => _hostTrip is { Walker: var npc, Path.Count: 0 } trip
        && _inside is { Door: { } door } place && place.Venue == trip.Venue
        && npc.Path == trip.Path && (!npc.Indoors || npc.Dining)
        && npc.Position.DistanceSquaredTo(TileCentre(door)) <= 2 * Tile * Tile
        && (npc.Position - TileCentre(door)).Dot(DoorOutward(place)) >= 0f ? npc : null;

    private bool TryMarketPoint(Vector2 streetFeet, out Vector2 roomFeet)
    {
        if (_inside is not { Door: { } door } hall || _roomSpatial == null)
            return TryLanePoint(streetFeet, out roomFeet);
        if (hall.Venue != "market")
        {
            var step = DoorOutward(hall);
            var across = step.Orthogonal();
            var local = (streetFeet - TileCentre(door)) / Tile;
            // The returning worker is already on a new route. Keep the
            // same projected crossing until the side lane takes over.
            bool crossing = hall.Venue == "tavern" && (BowlAtThreshold(streetFeet)
                || _hostTrip is { Returning: true, Walker: var diner } && streetFeet == diner.Position)
                && Mathf.Abs(local.Dot(across)) <= 1f
                && local.Dot(step) is >= -.5f and <= 2.5f;
            if (!crossing && (AtOurDoor is not { } guest || streetFeet != guest.Position
                && (!CarriesTablewareOrRice(guest) || streetFeet != _riceRestFeet)))
                return _openSquare ? ProjectSquare(streetFeet, out roomFeet) : TryLanePoint(streetFeet, out roomFeet);
            // Keep a narrow dead end inside the actual paved shoulder.
            roomFeet = _roomSpatial.DoorstepPoint(RoomExitPoint, local.Dot(across), local.Dot(step));
            return true;
        }

        Vector2 outward = DoorOutward(hall);
        Vector2 offset = (streetFeet - TileCentre(door)) / Tile;
        roomFeet = default;
        float along = offset.Dot(outward.Orthogonal());
        return _roomSpatial.MarketPaving(RoomExitPoint, along, offset.Dot(outward), outward, out roomFeet);
    }

    private bool OnOrdinaryRoute(Npc npc) => npc != _cartPorter && npc.Id != _roomPartner?.Person.Id
        && npc != _gateHost && !npc.OnNewsRoute && !npc.BringingNews && !npc.CarriesNewsLight
        && !InWatch(npc) && npc != _hearthNeighbour
        && npc != _streetMeeting?.Left && npc != _streetMeeting?.Right
        && npc != _fishVisit?.Cook && npc != _fishVisit?.Guest
        && npc != _lanternWalk?.Bearer && npc != _lanternWalk?.Table?.Guest;

    private bool CanWaitForVisitor(Npc npc) => npc.Role == NpcRole.Folk && !npc.Indoors && !npc.Homeward
        && !npc.AtWork && !npc.PaidMarketShift && (!DueAtWork(npc) || HasBasket(npc) || HasWarmBowl(npc)) && OnOrdinaryRoute(npc);

    // A walker who stops for us can leave room for both faces. Use the street
    // lens even on the step out of a hall, before the street is visible again.
    private const float MeetingGap = 19f;
    private Npc? _lastVisitor;

    private bool WithinMeetingGap(Npc npc) =>
        npc.Position.DistanceSquaredTo(_hero) < (MeetingGap + 2f) * (MeetingGap + 2f)
        && CanWaitForVisitor(npc) && OpenHostLane(npc.Position, _hero);

    private Vector2 MeetingPoint(Vector2 origin, Npc? npc)
    {
        Vector2 fallback = origin.MoveToward(_hero, 7f);
        if (HeroBlocked(fallback) || FindNearbyDoor(fallback) != null)
            fallback = TileCentre(TileOf(origin));
        if (npc != null && !CanWaitForVisitor(npc)) return fallback;

        var space = new MeetingSpace(this, origin, npc);
        Vector2 approach = origin.DirectionTo(_hero);
        Vector2 best = fallback;
        float bestScore = float.NegativeInfinity;
        // Sample only on a deliberate click. A tight alley can use the inner ring.
        for (int i = 0; i < 24; i++)
        {
            Vector2 offset = i < 16
                ? Vector2.FromAngle(Mathf.Tau * i / 16f) * MeetingGap
                : Vector2.FromAngle(Mathf.Tau * (i - 16) / 8f) * 11.5f;
            Vector2 point = origin + offset;
            if (!OpenHostLane(origin, point) || IsTownExit(TileOf(point)) || FindNearbyDoor(point) != null
                || _board?.DistanceTo(point) < 14f || _deliveryAt?.DistanceTo(point) < 16f
                || _npcs.Exists(n => n != npc && !n.Indoors && n.Position.DistanceSquaredTo(point) < 9 * 9)) continue;
            Vector2 gap = space.FaceGap(point);
            // Prefer a side-by-side view on the approach side, not a walk through the speaker.
            float score = Mathf.Abs(gap.X) - .7f * Mathf.Abs(gap.Y) - .15f * _hero.DistanceTo(point)
                + Mathf.Min(0f, offset.Dot(approach)) - space.Obstruction(point, gap);
            if (score <= bestScore) continue;
            bestScore = score;
            best = point;
        }
        return best;
    }

    // Calling from the steps, following news and clicking on the street
    // all wait for the same walker and use the same arrival checks.
    private void ApproachResident(Npc npc, List<Vector2>? route = null)
    {
        if (npc.Indoors || !_npcs.Contains(npc) || (npc.Id >= 0 && !ResidentStillHere(npc))) return;
        _pendingNpc = npc;
        if (route != null) _walkPath.AddRange(route);
        else WalkTo(MeetingPoint(npc.Position, npc));
        LightResidentWalk();
    }

    // A meeting can start or end off centre. Keep the tile centre at a
    // tight corner if going straight would clip the hero's feet on a wall.
    private void LightResidentWalk()
    {
        if (_walkPath.Count == 0) return;
        if (!OpenHostLane(_hero, _walkPath[0]))
            _walkPath.Insert(0, TileCentre(TileOf(_hero)));
        if (_walkPath.Count > 1 && !OpenHostLane(_walkPath[^2], _walkPath[^1]))
            _walkPath.Insert(_walkPath.Count - 1, TileCentre(TileOf(_walkPath[^1])));
        LightStreetWalk();
    }

    // Work, market walks and the trip home keep the same pace on both
    // sides of the door. Do not run proximity triggers with indoor feet.
    private void StepStreetOutside(float delta)
    {
        // A manual step through a nearby door can end the welcome before
        // the next outdoor frame has a chance to release the guide.
        if (_gateHost is { } host) FinishWelcome(host);
        CheckHostTrip();
        bool dark = Daylight.IsNight(Hour);
        RefreshStallStock();
        UpdateStallQueue(_stall, _basket.Shortage, delta);
        foreach (var npc in _npcs)
        {
            if (npc == _cartPorter)
            {
                npc.Moving = false;
                if (StepCartPorter(npc, delta)) continue;
            }
            if (npc.InWorkshop || npc.Dining || !OnOrdinaryRoute(npc)) continue;
            if (npc == _exitCrossing.Resident && CarriesDishes(npc)) { npc.Moving = false; continue; }
            npc.Moving = false;
            npc.SaidFor -= delta;
            if (StepDelivery(npc, delta) || StepOrdinaryFolk(npc, delta, dark) || npc.Indoors) continue;
            if (npc == _exitCrossing.Resident && CanWaitForVisitor(npc)) continue;
            if (StepSearchShift(npc, delta) || WalkToGate(npc, delta)) continue;
            if (npc.Wait > 0f) npc.Wait -= delta;
            else if (npc.Path.Count > 0)
            {
                WalkNpcRoute(npc, NpcSpeed * (npc.Id < 0 ? 1f : .8f) * delta);
                if (npc == _hostTrip?.Walker && npc.Path.Count == 0) RestAfterWalk(npc);
            }
        }
    }
}

internal sealed partial class TownSpatialView
{
    internal Vector2 DoorstepPoint(Vector2 origin, float across, float forward)
    {
        float x = across * LaneStride;
        float room = LaneReach(Math.Sign(x)) - 7f;
        float z = (StreetStart + StreetEnd) * .5f + Mathf.Clamp((forward - .5f) * 12f, -LaneShoulder, LaneShoulder);
        return origin + new Vector2(Mathf.Clamp(x, -room, room), z / DepthScale);
    }

    internal bool MarketPaving(Vector2 origin, float across, float forward, Vector2 outward, out Vector2 at)
    {
        at = default;
        float x = across * LaneStride;
        if (forward is < -1.5f or > 2.5f || Mathf.Abs(x) > LaneReach(Math.Sign(x)) - 7f) return false;
        // The queue stands south of the stall even when the doorway faces
        // north. Fold that shoulder towards the viewer, clear of the awning.
        float z = (StreetStart + StreetEnd) * .5f;
        float depth = outward.Y < 0f ? -forward : forward;
        z += Mathf.Clamp(depth * LaneShoulder, -LaneShoulder, LaneShoulder);
        at = origin + new Vector2(x, z / DepthScale);
        return true;
    }

    internal bool AtMarketLanding(Vector2 pointer)
    {
        if (_marketPavers.Count == 0 || !CastRoomSteps(pointer, out Vector3 hit, out float distance)
            || BehindShutters(pointer, distance)) return false;
        Vector2 door = new(_roomBounds.GetCenter().X, _roomBounds.End.Y);
        Vector3 end = Spatial(_marketPavers[^1].At - door);
        return new Vector2(hit.X - end.X, hit.Z - end.Z).LengthSquared() < 10f * 10f;
    }
}
