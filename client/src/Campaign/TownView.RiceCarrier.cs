using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private int _riceCarrierSlot = -1;
    private (Npc Person, Texture2D Art, Rect2 Bounds)? _flatRiceCarrier;
    private List<Vector2I>? _riceRestRoute;
    private Vector2 _riceRestFeet;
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
                _riceRestSince = npc.Moving ? _time : _time - 1f;
            }
            down = still ? 1f : Mathf.SmoothStep(0f, .32f, _time - _riceRestSince);
            Vector2 ground = _riceRestFeet;
            if (windowFeet is { } at && !TryMarketPoint(_riceRestFeet, out ground))
                ground = at + side * (10f * scale);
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
        float height = Mathf.Lerp(HeldLoadHeight + .6f * step, 6.5f, down);
        bool resting = down >= .85f;
        int given = resting && ServingBowls(npc) ? BowlsGiven(npc) : -1;
        float pass = given is 0 or 1 ? BowlPassing(npc) : -1f;
        Npc? receiver = pass >= 0f ? BowlReceiver(npc) : null;
        // An unclaimed bowl belongs to the bundle until someone lifts it.
        // Keep the cloth's own position and pick target throughout the pass.
        _passingBowl = null;
        StageRiceMeasure(view, flat, grip, height, down, resting, lit, npc, rear, windowFeet,
            receiver == null ? given : given + 1);
        if (receiver != null)
        {
            StageBowlPass(view, flat, npc, receiver, grip, given, pass, lit, windowFeet);
        }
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
