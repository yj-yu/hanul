using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddTravelBankLandmarks(float width, Func<float, float> shoreY, Func<Vector2, bool> canPlace,
        List<Transform3D> stone, List<(Vector2 Feet, float Height, uint Seed)> willows)
    {
        foreach ((float reach, bool pair) in new[] { (0.062f, true), (0.277f, false), (0.427f, true), (0.939f, false) })
        {
            float along = width * reach;
            uint seed = TownGround.Hash((int)along, (int)width, 4387);
            float height = 29f + seed % 8;
            Vector2 root = BankPoint(along, 8.1f + (seed >> 7) % 3);
            if (!Fits(root, height * 0.95f))
            {
                continue;
            }
            willows.Add((root, height, seed));

            // A pair at the entrance and midstream still leaves gaps to see the water.
            if (pair)
            {
                float youngHeight = 19f + (seed >> 12) % 6;
                Vector2 young = BankPoint(along + 25f + seed % 7, 5.3f);
                if (Fits(young, youngHeight * 0.95f))
                {
                    willows.Add((young, youngHeight, seed ^ 0x8a4du));
                }
            }
        }

        var timber = new List<Transform3D>();
        foreach (float reach in new[] { 0.116f, 0.849f })
        {
            float x = width * reach;
            Vector2 shore = BankPoint(x, 0f);
            if (!Fits(shore, 14.7f))
            {
                continue;
            }

            // Rotate the boards and piers to the local tangent, with the low steps on the land side.
            var alongBank = new Vector2(8f, shoreY(x + 4f) - shoreY(x - 4f)).Normalized();
            Vector2 inland = new(-alongBank.Y, alongBank.X);
            float angle = -Mathf.Atan2(alongBank.Y * DepthScale, alongBank.X);
            float span = reach < 0.5f ? 14.2f : 12.3f;
            float deck = Mathf.Max(TravelChannelLevel + 2.7f, FieldSurfaceLevel(shore + inland * 5.5f) + 1.25f);
            for (int i = 0; i < 7; i++)
            {
                float widthBias = i % 3 == 2 ? -0.64f : i % 3 == 1 ? 0.44f : 0f;
                Vector2 at = shore + inland * (3.4f - i * 1.56f) + alongBank * (i % 2 == 0 ? 0.16f : -0.12f);
                timber.Add(Placed(at, deck + 0.31f, new Vector3(span + widthBias, 0.62f, 1.43f * DepthScale)));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 edge = alongBank * (span * 0.395f * side);
                TimberPost(shore + edge - inland * 4.75f, TravelChannelLevel - 0.92f);
                Vector2 landPost = shore + edge + inland * 3.25f;
                TimberPost(landPost, FieldSurfaceLevel(landPost) - 0.38f);
                stone.Add(FieldTransform(shore + edge + inland * 4.9f, 0.78f,
                    new Vector3(4.2f, 1.65f, 4.9f), angle + side * 0.27f));
            }
            stone.Add(FieldTransform(shore + inland * 6.4f, 0.94f,
                new Vector3(span * 0.85f, 1.9f, 4.25f), angle));
            stone.Add(FieldTransform(shore + inland * 8.2f + alongBank * 0.6f, 0.51f,
                new Vector3(span * 0.54f, 1.03f, 3.45f), angle - 0.10f));

            if (reach < 0.5f)
            {
                Vector2 shelter = shore + inland * 15f + alongBank * 8f;
                if (Fits(shelter, 13f))
                {
                    AddFerryPavilion(shelter, angle);
                }
            }

            Transform3D Placed(Vector2 at, float y, Vector3 size) =>
                new(new Basis(Vector3.Up, angle).ScaledLocal(size), Spatial(at, y));

            void TimberPost(Vector2 at, float buried)
            {
                float top = deck + 1.81f;
                timber.Add(Placed(at, (buried + top) * 0.5f, new Vector3(1.20f, top - buried, 1.15f)));
                timber.Add(Placed(at, top + 0.13f, new Vector3(1.42f, 0.33f, 1.37f)));
            }
        }
        if (timber.Count > 0)
        {
            Material material = WeatheredTimber() ?? FieldMaterial(new Color("#926b48"));
            AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = material }, timber);
        }

        Vector2 BankPoint(float x, float margin) => new(x, shoreY(x) + margin);

        bool Fits(Vector2 at, float radius)
        {
            if (!canPlace(at))
            {
                return false;
            }
            // Probe beyond the silhouette as well as its centre to keep branches and board ends off the road.
            const int probes = 16;
            for (int i = 0; i < probes; i++)
            {
                if (!canPlace(at + Vector2.FromAngle(i * Mathf.Tau / probes) * (radius + 4f)))
                {
                    return false;
                }
            }
            return true;
        }
    }

    private void AddFerryPavilion(Vector2 at, float yaw)
    {
        const float scale = 1.85f;
        const string path = "res://assets/town/outdoors/ferry-pavilion.glb";
        if (PropMeshes.LoadGlb(path) is not { } mesh)
        {
            return;
        }
        if (mesh.SurfaceGetMaterial(0) is BaseMaterial3D paint)
        {
            paint.VertexColorUseAsAlbedo = true;
        }

        var facing = new Basis(Vector3.Up, yaw);
        Vector3 centre = Spatial(at);
        Vector2[] piers =
        [
            Pier(-5.1f, -2.85f), Pier(5.1f, -2.85f), Pier(-5.1f, 2.85f), Pier(5.1f, 2.85f),
        ];
        float floor = piers.Max(FieldSurfaceLevel);
        _fortifications.AddChild(new MeshInstance3D
        {
            Name = "FerryPavilion",
            Mesh = mesh,
            Position = Spatial(at, floor + 0.18f),
            Rotation = Vector3.Up * yaw,
            Scale = Vector3.One * scale,
        });

        var foundations = new List<Transform3D>(piers.Length);
        foreach (Vector2 pier in piers)
        {
            float ground = FieldSurfaceLevel(pier);
            float height = floor - ground + 0.9f;
            Basis footing = facing.ScaledLocal(new Vector3(1.8f, height, 1.8f));
            foundations.Add(new Transform3D(footing, Spatial(pier, ground + height * 0.5f - 0.35f)));
        }
        AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#77715d")) }, foundations);

        Vector2 Pier(float x, float z)
        {
            Vector3 foot = centre + facing * new Vector3(x * scale, 0f, z * scale);
            return new Vector2(foot.X, foot.Z / DepthScale);
        }
    }
}
