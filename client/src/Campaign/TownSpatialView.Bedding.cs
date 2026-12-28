using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MeshInstance3D? _sleepMat;
    private MeshInstance3D? _matSleeper;
    private ArrayMesh? _foldedBedding, _tuckedBedding, _restingTraveller;
    private (Vector2 Feet, bool Outside, bool Occupied)? _beddingPose;

    // Feet denotes the centre of the mat, with the head on the negative X
    // side. The same room can show its empty quilt before and after a stay.
    internal void ShowBedding(Vector2? feet, bool outside, bool occupied = true)
    {
        if (feet is not { } at)
        {
            if (_beddingPose.HasValue && AttachedToField(_sleepMat)) _sleepMat!.Hide();
            _beddingPose = null;
            return;
        }

        // The street and room builders remove their own children on a change
        // of venue. Retain only the immutable meshes across those rebuilds.
        if (!AttachedToField(_sleepMat))
        {
            _sleepMat = new MeshInstance3D { Name = "QuiltedMat" };
            _fortifications.AddChild(_sleepMat);
            // SleepingTraveller has its own pillow and looks towards +Z.
            // Centre its quilt, including the tucked arm, on the woven base.
            _matSleeper = new MeshInstance3D
            {
                Name = "RestingTraveller",
                Position = new Vector3(.85f, .42f, -1.65f),
            };
            _sleepMat.AddChild(_matSleeper);
            Vector3 scale = new(31f / _contactMesh.Size.X, 1f, 17f / _contactMesh.Size.Y);
            _sleepMat.AddChild(new MeshInstance3D
            {
                Mesh = _contactMesh,
                Scale = scale,
                Position = Vector3.Up * .15f - _contactMesh.CenterOffset * scale,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        else if (_beddingPose == (at, outside, occupied)) return;

        _sleepMat!.Mesh = occupied
            ? (_tuckedBedding ??= WeaveBedding(true))
            : (_foldedBedding ??= WeaveBedding(false));
        _matSleeper!.Visible = occupied;
        if (occupied) _matSleeper.Mesh = _restingTraveller ??= SleepingTraveller();
        _sleepMat.Transform = BeddingFrame(at, outside);
        _sleepMat.Show();
        _beddingPose = (at, outside, occupied);
    }

    private Transform3D BeddingFrame(Vector2 at, bool outside)
    {
        if (!outside) return new Transform3D(Basis.Identity, Spatial(at, RoomStepHeight(at)));
        if (_townGround != null && !TryTownBridgeHeight(at, out _))
            return new Transform3D(Basis.Identity, Spatial(at, Deck));

        // The centre follows the same surface as the walker. Sample its
        // shoulders only on placement, including a bridge's raised deck.
        Vector3 Foot(Vector2 point) => _townGround != null && !TryTownBridgeHeight(point, out _)
            ? Spatial(point, Deck) : GroundSpatial(point);
        Vector3 along = (Foot(at + Vector2.Right * 8f) - Foot(at - Vector2.Right * 8f)).Normalized();
        Vector3 across = Foot(at + Vector2.Down * 3f) - Foot(at - Vector2.Down * 3f);
        Vector3 up = across.Cross(along).Normalized();
        return new Transform3D(new Basis(along, up, along.Cross(up)), Foot(at));
    }

    // A single opaque, vertex-coloured surface takes the room's lamplight
    // or street sun. The cloth stays legible even with shadows disabled.
    private static ArrayMesh WeaveBedding(bool occupied)
    {
        using var cloth = FieldSurface();
        Color reed = new("#c69358"), rush = new("#805038"), binding = new("#472c32");
        Color indigo = new("#314466"), blue = new("#38747d"), silk = new("#529a96");
        Color gold = new("#eeb96d"), ivory = new("#ffe0a7");
        RackBox(cloth, new(0, .19f, 0), new(21f, .54f, 11.2f), rush);
        RackBox(cloth, new(0, .52f, 0), new(20.6f, .2f, 10.8f), reed);
        for (int end = -1; end <= 1; end += 2)
        {
            RackBox(cloth, new(end * 9.91f, .50f, 0), new(.53f, .45f, 11.1f), binding);
            RackBox(cloth, new(end * 9.46f, .62f, 0), new(.27f, .17f, 10.8f), gold);
        }

        // The bolster has a dark lip where its cloth meets the rush mat.
        RackBox(cloth, new(-5.35f, .79f, 0), new(7.15f, .40f, 6.93f), indigo);
        RackBox(cloth, new(-5.35f, 1.07f, 0), new(6.80f, .42f, 6.48f), gold);
        if (!occupied)
        {
            RackBox(cloth, new(-5.35f, 1.51f, 0), new(6.19f, .61f, 5.85f), ivory);
            RackBox(cloth, new(-5.35f, 1.88f, 0), new(5.75f, .21f, 5.30f), new Color("#ffedc5"));
        }
        for (int side = -1; side <= 1; side += 2)
            RackBox(cloth, new(-5.35f, 1.24f, side * 3.04f), new(6.75f, .33f, .45f), blue);

        // Leave the face and the amber collar exposed. The raised quilt
        // falls from the shoulders to the knees, then turns over the toes.
        ReadOnlySpan<float> x = [-1.19f, -.41f, .14f, 1.56f, 3.28f, 4.98f, 6.26f, 7.74f, 8.24f, 8.88f];
        ReadOnlySpan<float> ridge = occupied
            ? [5.20f, 5.64f, 5.51f, 5.67f, 5.62f, 5.38f, 4.89f, 3.66f, 3.37f, 1.14f]
            : [1.96f, 2.13f, 2.09f, 1.66f, 1.69f, 1.68f, 1.69f, 1.65f, 1.58f, .98f];
        ReadOnlySpan<float> z = [-4.62f, -4.1f, -3.06f, -1.53f, 0f, 1.53f, 3.06f, 4.1f, 4.62f];
        ReadOnlySpan<float> loft = [.08f, .47f, .96f, .992f, 1f, .992f, .96f, .47f, .08f];
        for (int i = 0; i + 1 < x.Length; i++)
        {
            for (int j = 0; j + 1 < z.Length; j++)
            {
                Vector3 a = Corner(x[i], ridge[i], z[j], loft[j]);
                Vector3 b = Corner(x[i + 1], ridge[i + 1], z[j], loft[j]);
                Vector3 c = Corner(x[i], ridge[i], z[j + 1], loft[j + 1]);
                Vector3 d = Corner(x[i + 1], ridge[i + 1], z[j + 1], loft[j + 1]);
                Color swatch = i is 1 or 7 ? gold : i == 0 ? ivory : j is 0 or 7 || i == 8 ? indigo
                    : (i + j) % 2 == 0 ? blue : silk;
                ColoredQuad(cloth, a, b, c, d, swatch);
                if (i == 0) Edge(a, c, indigo);
                if (i == x.Length - 2) Edge(d, b, binding);
                if (j == 0) Edge(b, a, binding);
                if (j == z.Length - 2) Edge(c, d, binding);
            }
        }
        cloth.GenerateNormals();
        return FinishFieldSurface(cloth, FabricMaterial());

        static Vector3 Corner(float x, float top, float z, float loft) =>
            new(x, .79f + (top - .79f) * loft, z);

        void Edge(Vector3 from, Vector3 to, Color dye) =>
            ColoredQuad(cloth, from, to, new(from.X, .58f, from.Z), new(to.X, .58f, to.Z), dye);
    }
}
