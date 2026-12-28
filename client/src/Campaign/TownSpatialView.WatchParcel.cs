using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The market awning and the lamps above the pallet differ by several
    // stops. Use the same weave from the cart to the porter's last step.
    private static readonly Lazy<StandardMaterial3D> WatchOak = new(() => StreetWeave("#dcccd1", .81f));
    private static readonly Lazy<StandardMaterial3D> WatchStraw = new(() => StreetWeave("#d2bda3", .67f));
    private static readonly Lazy<StandardMaterial3D> WatchCord = new(() => StreetWeave("#379baf", .64f));
    private MeshInstance3D? _watchParcel;
    private int _watchStored;

    private static StandardMaterial3D StreetWeave(string colour, float light)
    {
        var material = RackMaterial(light);
        material.AlbedoColor = new Color(colour);
        return material;
    }

    private Transform3D DepotPose(Vector2 at) =>
        new(new Basis(Vector3.Up, Mathf.DegToRad(_baseCameraYaw)), GroundActorSpatial(at));

    // Fill the back row first. A delivered sack never jumps to a new seat
    // because another one arrived. Both rows rest on the same three boards.
    private static Transform3D DepotSeat(int index)
    {
        bool rear = index < 2;
        int side = (index & 1) == 0 ? -1 : 1;
        var scale = new Vector3(.71f, rear ? .84f : .56f, .54f);
        var seat = new Vector3(side * 3.77f + (rear ? -.38f : .38f), 2f, rear ? -2.49f : 2.81f);
        return new(new Basis(Vector3.Up, side * .09f).ScaledLocal(scale), seat);
    }

    internal void ShowWatchParcel(Vector2 feet, bool left, float walked, bool moving, Vector2 cart,
        Vector2 depot, float pause, int aboard, float carryTime)
    {
        if (RoomView || _watchCart is not { Bed.Visible: true } wagon || !AttachedToField(wagon.Bed)) return;
        if (_watchParcel == null || !AttachedToField(_watchParcel))
        {
            _watchParcel = new MeshInstance3D { Name = "WatchParcel", Mesh = SackPart.Value.Mesh };
            _watchParcel.SetSurfaceOverrideMaterial(0, WatchStraw.Value);
            _watchParcel.SetSurfaceOverrideMaterial(1, WatchCord.Value);
            _fortifications.AddChild(_watchParcel);
        }
        Basis camera = _camera.GlobalTransform.Basis;
        // Lift on the wagon side first. Passing the load straight to the
        // leading arm would take the knot across the guard's face. Cradle it
        // below both elbows on the walk, then reach towards the stack.
        Vector3 span = Spatial(depot - cart);
        float across = span.IsZeroApprox() ? (left ? -1f : 1f)
            : Mathf.Clamp(2f * span.Normalized().Dot(camera.X), -1f, 1f);
        float reach = Ui.UiFx.Still ? 0f : Mathf.SmoothStep(.46f, .91f, carryTime);
        float arm = .5f + across * (reach - .5f);
        var grip = new DeliveryGrip(feet, true, walked, moving, .8f);
        Vector3 first = CarriedSack(grip, camera, out float rollLeft);
        Vector3 other = CarriedSack(grip with { Left = false }, camera, out float rollRight);
        float cradle = 4f * arm * (1f - arm);
        Vector3 hand = first.Lerp(other, arm) + (camera.Z * 1.4f - camera.Y * 1.7f) * cradle;
        float roll = Mathf.Lerp(rollLeft, rollRight, arm);
        var facing = new Basis(Vector3.Up, Mathf.Atan2(camera.Z.X, camera.Z.Z));
        var pose = new Transform3D(new Basis(camera.Z, roll) * facing.ScaledLocal(Vector3.One * grip.Scale), hand);
        if (!Ui.UiFx.Still)
        {
            // The unloaded slot is invisible but still has the exact cart
            // transform. Carry that single parcel through the two short arcs.
            float take = Mathf.SmoothStep(0f, .24f, carryTime);
            if (take < 1f && (uint)aboard < (uint)wagon.Parcels.Length)
            {
                pose = (wagon.Bed.Transform * wagon.Parcels[aboard].Transform).InterpolateWith(pose, take);
                pose.Origin += Vector3.Up * (13f * take * (1f - take));
            }
            if (pause > 0f)
            {
                float down = Mathf.SmoothStep(.02f, .33f, pause);
                pose = pose.InterpolateWith(DepotPose(depot) * DepotSeat(Math.Min(_watchStored, 3)), down);
                pose.Origin += Vector3.Up * (7f * down * (1f - down));
            }
        }
        if (_watchParcel.Transform != pose) _watchParcel.Transform = pose;
        if (!_watchParcel.Visible) _watchParcel.Show();
        AddContact(FieldLocal(pose.Origin), scale: .58f);
    }
}
