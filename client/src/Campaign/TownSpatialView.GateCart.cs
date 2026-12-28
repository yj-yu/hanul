using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The field wagon has four seats for sacks. The market wagon has three
    // because its porter has already taken one through the gate.
    private WatchCart? _gateCart;
    private int _gateEscortStart, _gateEscortEnd;

    internal void BeginGateEscort() => _gateEscortStart = _gateEscortEnd = StreetSpriteCount;
    internal void EndGateEscort() => _gateEscortEnd = StreetSpriteCount;
    private Aabb _gateCartBounds;
    private (Vector2 Feet, Vector2 Heading, int Sacks, float Roll, bool Still) _gateCartPose;

    private bool OnCurrentFork(GateSurvey gate) => _shownFork is { } shown
        && _builtStreet is { } street && ReferenceEquals(street.Approach, gate)
        && shown == (gate.Fork, gate.Fork.Revision, street.Shape);

    private void HideGateCart()
    {
        _gateEscortStart = _gateEscortEnd = 0;
        if (_gateCart != null) ShowCart(ref _gateCart, null, default, 0, 0, field: true);
    }

    internal bool ShowGateCart(GateSurvey? gate, Vector2? feet, Vector2 heading, int sacks, float roll)
    {
        if (RoomView || gate == null || feet is not { } at || _gateRim == null || !OnCurrentFork(gate))
        {
            HideGateCart();
            return false;
        }

        // Both points have crossed the stretched gate axes. Renormalising
        // their difference in the town grid would change the grip's reach.
        var pose = (at, heading, sacks, roll, Ui.UiFx.Still);
        if (_gateCartPose == pose && _gateCart is { } old && AttachedToField(old.Bed)
            && !old.Bed.IsQueuedForDeletion() && old.Bed.Visible) return true;
        _gateCartPose = pose;
        ShowCart(ref _gateCart, at, heading, sacks, roll, field: true, rim: _gateRim);
        // During a camera turn most pointer rays miss the parked cart.
        // Cache a single world bound until the axle or its load changes.
        var cart = _gateCart!;
        _gateCartBounds = Bounds(cart.Bed).Merge(Bounds(cart.Axle)).Merge(Bounds(cart.Shafts));
        foreach (var bag in cart.Parcels)
            if (bag.Visible) _gateCartBounds = _gateCartBounds.Merge(Bounds(bag));
        return true;

        static Aabb Bounds(MeshInstance3D piece) => piece.GlobalTransform * piece.GetAabb();
    }

    internal bool HitsGateCart(Vector2 screen) =>
        _gateCart != null && _builtStreet?.Approach is { } gate && OnCurrentFork(gate)
        && new Rect2(Vector2.Zero, RenderSize).HasPoint(screen)
        && HitsCart(_gateCart, screen, field: false);

    // A keyboard shortcut may only target the wagon the player can see.
    // Try the bed first, then the loaded seats and hubs on either side of
    // a passing guard. Use the same cutout and depth tests as a direct click.
    internal bool GateCartInView
    {
        get
        {
            if (!Visible || RoomView || _gateCart is not { } cart || !AttachedToField(cart.Bed)
                || !cart.Bed.IsVisibleInTree() || cart.Bed.IsQueuedForDeletion()) return false;
            var world = cart.Bed.GlobalTransform;
            if (Seen(new(0, 7, 0))) return true;
            foreach (var bag in cart.Parcels)
                if (bag.Visible && Seen(bag.Position + Vector3.Up * 3f)) return true;
            return Seen(new(0, WatchWheelRadius, WatchWheelOffset))
                || Seen(new(0, WatchWheelRadius, -WatchWheelOffset));

            bool Seen(Vector3 at)
            {
                Vector3 point = world * at;
                return !_camera.IsPositionBehind(point) && HitsGateCart(ProjectToView(point));
            }
        }
    }
}
