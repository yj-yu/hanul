using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private WatchCart? _fieldCart;
    private BattleCart? _fieldWreck;

    internal static float FieldWheelTravel(Vector2 movement) => WatchWheelTravel(movement);

    internal void ShowFieldCart(Vector2? feet, Vector2 heading, int sacks, float distance) =>
        ShowCart(ref _fieldCart, feet, heading, sacks, distance, field: true);

    internal bool HitsFieldCart(Vector2 screen) => HitsCart(_fieldCart, screen, field: true);

    internal bool LevelWreckGround(Vector2 centre, Vector2 foot) =>
        Mathf.Abs(GroundActorSpatial(foot).Y - GroundActorSpatial(centre).Y) <= 4f;

    internal void ShowFieldWreck(Vector2? feet, Vector2 heading, bool salvage = false)
    {
        if (_fieldWreck is { } old && (!AttachedToField(old.Root) || old.Root.IsQueuedForDeletion()))
            _fieldWreck = null;
        if (RoomView || feet is not { } at)
        {
            if (_fieldWreck is { Root.Visible: true } parked)
            {
                parked.Root.Hide();
                RefreshFieldPicture();
            }
            return;
        }

        if (_fieldWreck == null)
        {
            _fieldWreck = new BattleCart(_fortifications);
            _fieldWreck.Root.Name = "FieldWreck";
            // The shade follows the road grade while the bed lies on its side.
            _fieldWreck.Root.AddChild(new MeshInstance3D
            {
                Mesh = _contactMesh, Position = new(2f, .42f, 0), Scale = new(2.12f, 1, 2.08f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        var root = _fieldWreck.Root;
        if (heading.IsZeroApprox()) heading = Vector2.Right;
        var pose = FieldCartPose(at, new Basis(Vector3.Up, TravelYaw(heading)));
        bool changed = _fieldWreck.Update(0, threatened: false, lost: true, salvage: salvage);
        if (!changed && root.Transform == pose && root.Visible) return;
        root.Transform = pose;
        root.Show();
        RefreshFieldPicture();
    }

    // A state change can replace the cart or the searcher between two idle
    // Light frames. Refresh the picture when their pick targets change.
    internal void RefreshFieldPicture()
    {
        if (Visible && _viewport.RenderTargetUpdateMode == SubViewport.UpdateMode.Disabled)
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    internal bool HitsFieldWreck(Vector2 screen, bool cachedOnly = false)
    {
        if (!Visible || RoomView || _fieldWreck == null || !new Rect2(Vector2.Zero, RenderSize).HasPoint(screen))
            return false;
        var (pixel, camera, ray) = StreetRay(screen);
        return FieldWreckDepth(camera, ray, CameraFar) is { } depth
            && !SearchLightDepth(camera, ray, depth).HasValue
            && !FieldCartObscured(camera, ray, pixel, depth, cachedOnly: cachedOnly);
    }

    private bool FieldWreckInFront(Transform3D camera, Vector3 ray, float depth) =>
        FieldWreckDepth(camera, ray, depth).HasValue;

    private float? FieldWreckDepth(Transform3D camera, Vector3 ray, float far) =>
        _fieldWreck is { } wreck && AttachedToField(wreck.Root)
            ? wreck.Hit(camera.Origin, ray, -camera.Basis.Z, CameraNear, far)
            : null;

    private Vector3 CartGround(Vector2 at, ForkRim? rim, float above = 0f) =>
        rim == null ? GroundActorSpatial(at, above) : Spatial(at, rim.Height(at) + above);

    private Transform3D FieldCartPose(Vector2 at, Basis axes, ForkRim? rim = null)
    {
        // The axle sits between the two contact patches. Sample the bed
        // fore and aft for pitch, independently of the puller's footing.
        Vector2 track = GroundOffset(axes.Z) * WatchWheelOffset;
        Vector2 along = GroundOffset(axes.X) * WatchWheelOffset;
        float left = CartGround(at - track, rim).Y;
        float right = CartGround(at + track, rim).Y;
        float rise = CartGround(at + along, rim).Y - CartGround(at - along, rim).Y;
        float pitch = Grade(2f * rise, WatchWheelOffset);
        float bank = Grade(2f * (left - right) * Mathf.Cos(pitch), WatchWheelOffset);
        var slope = axes * new Basis(Vector3.Back, pitch) * new Basis(Vector3.Right, bank);
        var centre = CartGround(at, rim);
        // Keep the axle clear of a raised centre line on a narrow bridge.
        centre.Y = Mathf.Max((left + right) * .5f, centre.Y - WatchWheelRadius * .5f);
        return new(slope, centre);
    }

    private bool FieldCartObscured(Transform3D camera, Vector3 ray, Vector2 pixel, float nearest,
        bool exactGate = false, bool cachedOnly = false)
    {
        // Field actors can be staged after the hero. Test only the ink of
        // closer frames, including the puller between the two handles.
        for (int i = 0; i < _visibleBillboards; i++)
        {
            var sprite = _billboards[i];
            float depth = (camera.Origin - sprite.Feet).Dot(camera.Basis.Z);
            if (depth <= CameraNear || depth >= nearest) continue;
            Vector3 gap = camera.Origin + ray * depth - sprite.Feet;
            Vector2 point = new Vector2(gap.Dot(camera.Basis.X), -gap.Dot(camera.Basis.Y)) / sprite.PixelSize;
            Vector2 at = point - sprite.Offset + sprite.Source.Size * .5f;
            // A transition can retreat to the gate instead of fetching a new
            // mask from the GPU. A real click still tests the exact outline.
            if (cachedOnly && sprite.Sheet is { } sheet && new Rect2(Vector2.Zero, sprite.Source.Size).HasPoint(at)
                && !DeliveryMasks.TryGetValue(sheet, out _)) return true;
            if (StreetInk(sprite, at)) return true;
        }

        if (exactGate)
        {
            // An open market's bounding box can enclose a visible sleeve.
            // Use the same cutouts and foreground models as a roof click.
            var pick = new FieldPickRay(camera.Origin, ray, CameraFar);
            float reach = nearest;
            // Only a guest's ink seen through the opened lintel may pass
            // its broad box. The lamp sits a quarter unit ahead of the hand.
            float gateCut = 0f;
            if (_streetSight is { Guest.W: > 0 } sight)
            {
                var guest = new Vector3(sight.Guest.X, sight.Guest.Y, sight.Guest.Z);
                float depth = (camera.Origin - guest).Dot(camera.Basis.Z);
                if (Mathf.Abs(depth - nearest) < .5f)
                {
                    var (wall, gallery) = StreetCutaway(camera, ray, pixel);
                    gateCut = Mathf.Min(wall, gallery);
                }
            }
            GateRoofAt(pick, ref reach, gateCut);
            if (reach < nearest || HitsGateLight(pick, nearest)) return true;
        }
        else if (HasFieldGate)
        {
            var from = camera.Origin + ray * CameraNear;
            var to = camera.Origin + ray * nearest;
            foreach (var (box, _) in _gateRoofs)
                if (box.IntersectsSegment(from, to)) return true;
        }
        Vector3 ground = GroundActorSpatial(FieldPointer(pixel / _renderDensity));
        return (camera.Origin - ground).Dot(camera.Basis.Z) <= nearest;
    }
}
