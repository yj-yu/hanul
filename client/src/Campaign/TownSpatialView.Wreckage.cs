using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal sealed partial class BattleCart
    {
        private static readonly Lazy<DeliveryPart> BareWreck = new(() => Wreckage(false));
        private static readonly Lazy<DeliveryPart> LoadedWreck = new(() => Wreckage(true));

        // The broken wheel, torn sash and spill replace the ordinary axle
        // as one draw and one pick surface in the battle and on both roads.
        private static DeliveryPart Wreckage(bool salvage)
        {
            using var wreck = FieldSurface();
            using var wheel = BuildWatchAxle(broken: true);
            wreck.AppendFrom(wheel, 0, Transform3D.Identity);

            // Drape the pennant over the high rail. Its first fold follows
            // the overturned bed and the two ripped ends hang towards the road.
            using var pieces = FieldSurface();
            var bed = WreckPose();
            Vector3 Rail(float x) => bed * new Vector3(x, 11.25f, -7.24f);
            var left = Rail(1.6f);
            var right = Rail(7.55f);
            Color red = new("#f74133"), hem = new("#ffbe59"), shade = new("#aa2034");
            var tuck = new Vector3(0, -.38f, -3);
            ColoredQuad(pieces, left, right, left + tuck, right + tuck, shade);
            var fold = new Vector3(-.55f, -2.66f, 1.19f);
            ColoredQuad(pieces, left, right, left + fold, right + fold, red);
            left += fold;
            right += fold;
            var trim = new Vector3(-.14f, -.95f, .14f);
            ColoredQuad(pieces, left, right, left + trim, right + trim, hem);
            left += trim;
            right += trim;
            var middle = left.Lerp(right, .54f) + Vector3.Back * .53f;
            ColoredQuad(pieces, left, middle, left + new Vector3(-1, -9, 1),
                middle + new Vector3(-1.6f, -7, .8f), red);
            ColoredQuad(pieces, middle, right, middle + new Vector3(.52f, -4.7f, 1.24f),
                right + new Vector3(-.3f, -6.4f, .84f), shade);

            // Ground space, within the checked footprint of the cart.
            RackBox(pieces, new(4.4f, .45f, 8.2f), new(6.4f, 1.3f, 1.56f), new("#512838"));
            RackBox(pieces, new(4.4f, 1.06f, 8.2f), new(5.83f, .39f, 1.21f), new("#d78a48"));
            RackBox(pieces, new(2.28f, .71f, 10.22f), new(1.08f, 1.11f, 4.97f), new("#c46d38"));
            if (salvage)
            {
                // A tied sack lies at the other end. Remove its bright
                // trail when the same bed is revisited after gathering.
                ReadOnlySpan<Vector2> grain = [new(-3, 8), new(-5, 8.8f), new(-6.45f, 10.2f),
                    new(-4.2f, 10.7f), new(-2, 10), new(-7.7f, 12.34f), new(-.6f, 12.56f)];
                for (int i = 0; i < grain.Length; i++)
                    RackBox(pieces, new(grain[i].X, .36f, grain[i].Y), new(1.32f, .98f, 1.66f),
                        (i & 1) == 0 ? new("#ffec99") : new("#ffae43"));
            }
            pieces.GenerateNormals();
            using var debris = pieces.Commit();
            var axle = bed.TranslatedLocal(Vector3.Up * WatchWheelRadius);
            wreck.AppendFrom(debris, 0, axle.AffineInverse());
            return PickableCartPart(FinishFieldSurface(wreck, RackMaterial(.46f)));
        }
    }
}
