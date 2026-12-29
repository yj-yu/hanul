using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private int _riceCarrierSlot = -1;
    private (Npc Person, Texture2D Art, Rect2 Bounds)? _flatRiceCarrier;
    private List<Vector2I>? _riceRestRoute;
    private Vector2 _riceRestFeet;
    private Vector2 _parcelHem;
    private float _riceRestSince;

    private bool CarriesTablewareOrRice(Npc npc) => CarriesRice(npc) || CarriesDishes(npc);

    private void StageRiceCarrier(TownSpatialView? view, Node2D? flat, Npc npc, bool left, bool rear, Color lit,
        Vector2? windowFeet = null)
    {
        // A pause to talk leaves the load in their hands until the last step.
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float scale = windowFeet.HasValue ? WindowRiceScale : 1f;
        Vector2 side = (view?.RiceGroundRight ?? Vector2.Right) * (left ? -1f : 1f);
        Vector2 grip = (windowFeet ?? npc.Position) + side * (LoadReach(rear) * scale);
        float step = npc.Moving && !still ? Mathf.Sin(npc.Walked * Mathf.Tau / 24f) : 0f;
        float down = 0f;
        bool sharing = npc.Path.Count == 0 && ServingBowls(npc);
        if (npc.Path.Count == 0)
        {
            // Fix one patch of ground for this visit. The resident can bring
            // the dishes to another doorway after leaving rice at the tavern.
            if (_riceRestRoute != npc.Path)
            {
                _riceRestRoute = npc.Path;
                // The window's horizontal axis turns with the doorway.
                Vector2 across = windowFeet.HasValue && _inside is { } door ? DoorOutward(door).Orthogonal() : side;
                _riceRestFeet = RiceRestPlace(npc, across);
                // The escort's last step still uses the original resting spot.
                // Only the unfolded cloth needs a wider patch of paving.
                _parcelHem = sharing ? ParcelHem(npc, windowFeet.HasValue ? _spatial : view) : _riceRestFeet;
                _riceRestSince = npc.Moving ? _time : _time - 1f;
            }
            down = still ? 1f : Mathf.SmoothStep(0f, sharing ? .48f : .32f, _time - _riceRestSince);
            Vector2 ground = sharing ? _parcelHem : _riceRestFeet;
            if (windowFeet is { } at)
            {
                if (sharing) ground = WindowParcelHem(view!, npc, at);
                else if (!TryMarketPoint(_riceRestFeet, out ground)) ground = at + side * (10f * scale);
            }
            grip = grip.Lerp(ground, down);
        }
        else if (_hostTrip is { PickupFeet: { } pickup, PickupLeft: > 0f } trip && CarriesRice(npc))
        {
            // Lift the same measure from its last spot during the existing
            // departure pause. Stopping to talk also stops this gesture.
            float elapsed = RicePickupSeconds - trip.PickupLeft;
            down = still || GameOptions.ReduceCameraMotion
                ? (elapsed < .65f ? 1f : 0f) : 1f - Mathf.SmoothStep(.16f, 1.24f, elapsed);
            if (down > 0f)
            {
                Vector2 ground = pickup;
                if (windowFeet is { } at && !TryMarketPoint(pickup, out ground))
                    ground = at + side * (7f * scale);
                grip = grip.Lerp(ground, down);
            }
        }
        bool resting = down >= (sharing ? 1f : .85f);
        int given = resting && sharing ? BowlsGiven(npc) : -1;
        float height = given >= 0 ? ParcelHeight :
            Mathf.Lerp(HeldLoadHeight + .6f * step, sharing ? 6.5f * HeldLoadScale : 6.5f, down);
        float pass = given is 0 or 1 ? BowlPassing(npc) : -1f;
        Npc? receiver = pass >= 0f ? BowlReceiver(npc) : null;
        // An unclaimed bowl belongs to the bundle until someone lifts it.
        // Keep the cloth's own position and pick target throughout the pass.
        _passingBowl = null;
        StageRiceMeasure(view, flat, grip, height, down, resting, lit, npc, rear, windowFeet,
            receiver == null ? given : given + 1, sharing);
        if (receiver != null)
        {
            StageBowlPass(view, flat, npc, receiver, grip, given, pass, lit, windowFeet);
        }
    }

    // The front hem touches the ground. Leave room above it for both
    // rims, even if a walker is several steps nearer than the server.
    private Vector2 ParcelHem(Npc guest, TownSpatialView? street)
    {
        var origin = guest.Position;
        var across = street?.RiceGroundRight ?? Vector2.Right;
        var front = street?.StreetForeground ?? Vector2.Down;
        var hero = Inside ? _streetHero : _hero;
        Vector2 best = _riceRestFeet;
        float cost = float.PositiveInfinity;
        Consider(0, 12);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Consider(sign * 6, 11);
            Consider(sign * 12, 6);
            Consider(sign * 12, 1);
            Consider(sign * 8, 6);
        }
        return best;

        void Consider(float side, float reach)
        {
            Vector2 hem = origin + across * side + front * reach;
            Vector2 middle = hem - front * 2f;
            if (!OpenHostLane(origin, hem, true) || FindNearbyDoor(middle) != null
                || !OpenHostLane(middle, middle + across * 4f, true)
                || !OpenHostLane(middle, middle - across * 4f, true)) return;
            var screen = street?.GroundToView(hem) ?? hem;
            float score = .1f * Mathf.Abs(side) + Overlap(origin) + 2f * Overlap(hero);
            if (!Inside && _pendingNpc == guest && _walkPath.Count > 0)
                score += 2f * Overlap(_walkPath[^1]);
            foreach (var other in _npcs)
                if (other != guest && !other.Indoors) score += Overlap(other.Position);
            foreach (var route in _bowlLine)
                if (route.ReturnSlot < 0 && route.Walker.Path == route.Outward)
                    score += Overlap(TileCentre(route.Front ?? route.Stand));
            if (score >= cost) return;
            cost = score;
            best = hem;

            float Overlap(Vector2 feet)
            {
                if (feet.DistanceSquaredTo(hem) > 40 * 40) return 0f;
                var gap = street == null ? hem - feet : (screen - street.GroundToView(feet)) / street.ActorZoom;
                float extent = Mathf.Min(12f - Mathf.Abs(gap.X), Mathf.Min(9f - gap.Y, 20f + gap.Y));
                return Mathf.Max(0f, extent) + Mathf.Max(0f, 8f - feet.DistanceTo(middle));
            }
        }
    }

    private Vector2 WindowParcelHem(TownSpatialView view, Npc guest, Vector2 at)
    {
        // A distant server seen across an open court can be well past
        // the end of the near lane. Keep both on the court's projection.
        if (_openSquare && _inside?.Venue != "market" && AtOurDoor != guest)
            return ProjectSquare(_parcelHem, out var court) ? court
                : at + (at.X > RoomExitPoint.X ? Vector2.Left : Vector2.Right) * (12f * WindowRiceScale);

        // The cutaway doubles the lane width and compresses its depth.
        // Where it folds the cloth onto the guest, use the free shoulder.
        var across = DoorOutward(_inside!).Orthogonal();
        float sign = (_parcelHem - guest.Position).Dot(across) < 0 ? -1f : 1f;
        const float reach = 13f * WindowRiceScale;
        const float inset = 7f * WindowRiceScale;
        float left = RoomExitPoint.X - view.LaneReach(-1) + inset;
        float right = RoomExitPoint.X + view.LaneReach(1) - inset;
        if (TryMarketPoint(_parcelHem, out var hem) && Mathf.Abs(hem.X - at.X) >= reach - 1f
            && hem.X >= left && hem.X <= right) return hem;
        float near = Mathf.Clamp(at.X + sign * reach, left, right);
        float far = Mathf.Clamp(at.X - sign * reach, left, right);
        float x = Mathf.Abs(near - at.X) >= Mathf.Abs(far - at.X) - .1f ? near : far;
        return new Vector2(x, at.Y + 2f * WindowRiceScale);
    }

    private Vector2 RiceRestPlace(Npc npc, Vector2 side)
    {
        // Try both shoulders, then move inwards beside a wall.
        for (float reach = 10f; reach >= 4f; reach -= 3f)
        {
            Vector2 near = npc.Position + side * reach;
            Vector2 far = npc.Position - side * reach;
            if (Clear(near)) return near;
            if (Clear(far)) return far;
        }
        return npc.Position;

        bool Clear(Vector2 at)
        {
            if (!OpenHostLane(npc.Position, at, stayInside: true) || FindNearbyDoor(at) != null
                || (Inside ? _streetHero : _hero).DistanceSquaredTo(at) < 10 * 10) return false;
            foreach (var other in _npcs)
                if (other != npc && !other.Indoors && other.Position.DistanceSquaredTo(at) < 10 * 10) return false;
            return true;
        }
    }

    // Hit the pixels of the last presented frame, including at low frame
    // rates when the resident can already be a step ahead of the picture.
    private Npc? FlatRiceOwner(Vector2 screen) =>
        _flatRiceCarrier is { } frame && RiceCarrierAt(frame.Person, screen) ? frame.Person : null;

    private bool RiceCarrierAt(Npc npc, Vector2 screen)
    {
        if (Inside || Building || npc.Indoors || !CarriesTablewareOrRice(npc) || !_npcs.Contains(npc) || StreetCaptionAt(screen))
            return false;
        if (SpatialActive)
        {
            if (_riceCarrierSlot < 0) return false;
            int slot = _spatial!.StreetSpriteAt(screen, direct: true);
            return slot >= 0 && (slot == _riceCarrierSlot || slot == _passingBowl?.Slot)
                && _streetNpcSlots.GetValueOrDefault(slot) == npc && !_spatial.HitsDelivery(screen);
        }
        if (_flatRiceCarrier is not { } frame || frame.Person != npc) return false;
        Vector2 point = (screen - _world!.Position) / _zoom;
        Vector2 size = frame.Art.GetSize();
        return (FlatGearInk(frame.Art, new Rect2(Vector2.Zero, size), (point - frame.Bounds.Position) * size / frame.Bounds.Size, false)
                || _passingBowl is { } bowl && BowlInk(bowl, point))
            && FlatGearVisible(npc, point, screen);
    }
}
