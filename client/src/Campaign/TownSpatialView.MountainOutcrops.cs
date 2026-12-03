using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddRegionalAlpineLedges(List<Vector2> anchors, Func<Vector2, bool> canPlace)
    {
        var seams = new List<Transform3D>();
        var tussocks = new List<Transform3D>();
        foreach (Vector2 anchor in anchors)
        {
            uint roll = TownGround.Hash((int)anchor.X, (int)anchor.Y, 7319);
            float yaw = 0.58f + (roll % 29 - 14f) * 0.059f;
            Vector2 axis = new(Mathf.Cos(yaw), -Mathf.Sin(yaw) / DepthScale);
            float width = 19f + (roll >> 8) % 13;
            float height = 5f + (roll >> 14) % 6;
            seams.Add(FieldTransform(anchor, -0.23f, new Vector3(width, height, width * 0.69f), yaw));
            Vector2 foot = anchor + axis * (width * 0.43f);
            if (canPlace(foot))
            {
                seams.Add(FieldTransform(foot, -0.48f, new Vector3(width * 0.52f, height * 0.61f, width * 0.45f), yaw - 0.15f));
            }
            for (int i = 0; i < 5; i++)
            {
                uint detail = TownGround.Hash(i, (int)anchor.X, roll);
                float turn = detail % 71 * 0.138f;
                Vector2 point = anchor + Vector2.FromAngle(turn) * (13f + (detail >> 9) % 11);
                if (canPlace(point))
                {
                    float size = 3.2f + (detail >> 17) % 5 * 0.68f;
                    tussocks.Add(FieldTransform(point, -0.13f, new Vector3(size, size * 0.79f, size), turn));
                }
            }
        }

        AddFieldInstances(MountainSlateSlab(CliffRock("#626c59").SurfaceGetMaterial(0)!), seams);
        AddFieldInstances(GrassTuft("#758653"), tussocks, castShadows: false);
    }

    private void AddMountainPassOutcrops(FieldRelief relief, int width)
    {
        var beds = new List<Transform3D>();
        var shelves = new List<Transform3D>();
        var scree = new List<Transform3D>();
        var boulders = new List<Transform3D>();
        float valley = relief.ValleySide;
        for (int reach = -144; reach < width + 153; reach += 83)
        {
            uint sample = TownGround.Hash(reach, Mathf.RoundToInt(relief.TrailY(reach)), 3871);
            float x = reach + (sample % 51) - 25f;
            if (sample % 7 == 0 || Mathf.Abs(x - 271f) < 38f || Mathf.Abs(x - (width - 271f)) < 38f)
            {
                continue;
            }

            float length = 36f + (sample >> 6) % 43;
            float height = 11f + (sample >> 12) % 10;
            float shoulder = 46f + (sample >> 18) % 14;
            float trailY = relief.TrailY(x);
            float yaw = -Mathf.Atan2((relief.TrailY(x + 10f) - relief.TrailY(x - 10f)) * DepthScale, 20f);
            float skew = ((int)((sample >> 24) % 21) - 10) * 0.031f;
            Vector2 anchor = new(x, trailY - valley * shoulder);

            // One broad exposed bed is backed into the slope. The shorter slabs run along the same bedding.
            beds.Add(FieldTransform(anchor, height * 0.13f,
                new Vector3(length, height, 24f + length * 0.13f), yaw + skew));
            Vector2 upper = anchor + new Vector2(length * 0.12f, -valley * 9f);
            shelves.Add(FieldTransform(upper, height * 0.43f,
                new Vector3(length * 0.79f, height * 0.62f, 24f), yaw + skew - 0.13f));
            if ((sample & 3) != 0)
            {
                Vector2 toe = anchor + new Vector2(-length * 0.26f, valley * 11f);
                shelves.Add(FieldTransform(toe, height * 0.06f,
                    new Vector3(length * 0.52f, height * 0.52f, 15f), yaw + skew + 0.22f));
            }

            for (int fragment = 0; fragment < 3; fragment++)
            {
                uint chip = TownGround.Hash(reach, fragment, sample);
                float chipSize = 4f + (chip >> 8) % 5;
                float atX = x + (int)(chip % 49) - 24f;
                Vector2 at = new(atX, relief.TrailY(atX) - valley * (31f + (chip >> 15) % 8));
                bool bulky = fragment == 0 && (sample & 4) != 0;
                Vector3 scale = bulky
                    ? new Vector3(chipSize * 1.4f, chipSize * 0.69f, chipSize)
                    : new Vector3(chipSize, chipSize * 0.36f, chipSize * 0.8f);
                (bulky ? boulders : scree).Add(FieldTransform(at, -0.22f, scale, chip % 67 * 0.092f));
            }
        }

        ArrayMesh bed = MountainSlateSlab(CliffRock("#636a63").SurfaceGetMaterial(0)!);
        ArrayMesh shelf = MountainSlateSlab(CliffRock("#817a6b").SurfaceGetMaterial(0)!);
        AddFieldInstances(bed, beds);
        AddFieldInstances(shelf, shelves);
        AddFieldInstances(PropMeshes.Load("battlefield-slate", FieldMaterial(new Color("#767366"))) ?? shelf,
            scree, castShadows: false);
        AddFieldInstances(PropMeshes.Load("battlefield-boulder", FieldMaterial(new Color("#666a63"))) ?? shelf,
            boulders);
    }

    private static ArrayMesh MountainSlateSlab(Material material)
    {
        Vector2[] outline =
        {
            new(0.54f, -0.08f), new(0.38f, 0.43f), new(-0.12f, 0.45f),
            new(-0.59f, 0.18f), new(-0.43f, -0.42f), new(0.16f, -0.44f),
        };
        float[] ledge = { 0.23f, 0.41f, 0.57f, 0.38f, 0.19f, 0.49f };
        var surface = FieldSurface();
        surface.SetSmoothGroup(uint.MaxValue);
        for (int i = 0; i < outline.Length; i++)
        {
            int next = (i + 1) % outline.Length;
            Vector3 a = Edge(i, -0.47f, 0.93f, 0f);
            Vector3 b = Edge(next, -0.47f, 0.93f, 0f);
            Vector3 c = Edge(i, ledge[i], 1f, -0.065f);
            Vector3 d = Edge(next, ledge[next], 1f, -0.065f);
            Vector3 e = Edge(i, ledge[i] + 0.07f, 0.62f, -0.12f);
            Vector3 f = Edge(next, ledge[next] + 0.07f, 0.62f, -0.12f);
            Triangle(a, c, b);
            Triangle(b, c, d);
            Triangle(c, e, d);
            Triangle(d, e, f);
            Triangle(new Vector3(-0.16f, 0.59f, 0.03f), e, f);
        }

        surface.GenerateNormals();
        return FinishFieldSurface(surface, material);

        Vector3 Edge(int i, float height, float scale, float shift) =>
            new(outline[i].X * scale + shift, height, outline[i].Y * scale);

        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
        }
    }
}
