using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client;

public partial class BattleRelief
{
    private TownSpatialView.BattleCart? _grainCart;

    // The cart is stationary for this battle. Bind the axle once to the same
    // ground projection as the walls, including the lift when the lens tilts.
    internal void ShowGrainCart(Vector2 feet, int sacks, bool threatened, bool lost)
    {
        const float scale = 2.05f;
        if (_grainCart == null)
        {
            RegisterReliefCover(feet);
            var road = CreateGroundedRoot();
            _grainCart = new(road);
            const float halfAxle = TownSpatialView.BattleCart.HalfAxle * scale;
            var wheel = Vector2.Down * (halfAxle / MeshStretch);
            float near = HeightAt(feet + wheel), far = HeightAt(feet - wheel);
            float elevation = (near + far) * .5f;
            var track = Vector2.Right * halfAxle;
            float rise = HeightAt(feet + track) - HeightAt(feet - track);
            Vector3 axle = new Vector3(0, near - far, 2 * halfAxle).Normalized();
            Vector3 up = axle.Cross(new Vector3(2 * halfAxle, rise, 0)).Normalized();
            var axes = new Basis(up.Cross(axle), up, axle).ScaledLocal(Vector3.One * scale);
            var rest = new Transform3D(axes, RestGroundPosition(feet, elevation));
            var pose = new GroundedTransform(rest, elevation);
            _groundedModels[road].Pieces.Add((_grainCart.Root, pose));
            _grainCart.Root.Transform = Lift(pose);
        }
        if (!_grainCart.Update(sacks, threatened, lost)) return;
        // A plane through the axle can sink into either triangle under the
        // wheels. Put the contact patch on the ground itself, in cart units.
        if (_terrain.MaterialOverride is ShaderMaterial material)
        {
            float rim = TownSpatialView.BattleCart.HalfAxle;
            material.SetShaderParameter("cart_bed", new Vector4(feet.X, feet.Y, 1f / scale, lost ? -rim : rim));
        }
        RefreshTerrain();
    }
}
