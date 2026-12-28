using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal const float SwallowPerchHeight = 18f;
    private ArrayMesh? _swallowRoostMesh;

    internal Vector2 RoostTop(Vector2 feet) => ProjectToView(GroundActorSpatial(feet, 17f));

    // A road running across the screen can put its shoulder directly behind the walker.
    // Slide along the verge until both silhouettes read, using the starting orbit only.
    private Vector2 SwallowRoostFoot(Vector2 feet, Vector2 ahead, Func<Vector2, bool>? clear)
    {
        float yaw = Mathf.DegToRad(_baseCameraYaw);
        var right = new Vector2(Mathf.Cos(yaw), -Mathf.Sin(yaw) * DepthScale);
        var near = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw) * DepthScale);
        float ground = FieldSurfaceLevel(feet);
        Vector2 shoulder = ahead.Orthogonal();
        Vector2 best = feet + shoulder * 20f;
        float score = float.NegativeInfinity;
        foreach (int side in new[] { -1, 1 })
        {
            foreach (int shift in new[] { 0, -10, 10, -18, 18 })
            {
                Vector2 offset = shoulder * (side * 20f) + ahead * shift;
                Vector2 point = feet + offset;
                if (clear != null && !clear(point)) continue;
                float spread = Mathf.Min(24f, Mathf.Abs(right.Dot(offset)));
                float rise = Mathf.Abs(FieldSurfaceLevel(point) - ground);
                float value = spread - Mathf.Abs(shift) * 0.2f - near.Dot(offset) * 0.1f - rise;
                if (value <= score) continue;
                score = value;
                best = point;
            }
        }
        return best;
    }

    // One shared mesh for all exits. Only the paper surface responds to dusk.
    private ArrayMesh BuildSwallowRoost()
    {
        using var frame = FieldSurface();
        using var lamp = FieldSurface();
        var wood = new Color("#8a4c30");
        var lacquer = new Color("#542f2a");
        var gold = new Color("#e9ad51");
        var blue = new Color("#326180");
        var jade = new Color("#298c89");
        var rim = new Color("#1e354a");
        var stone = new Color("#787765");

        // Flattened stones bed the post into the slope. Their upper courses narrow and stagger.
        Drum(frame, new(0f, -1.8f, 0f), 2.7f, 5.2f, 4.3f, stone.Darkened(0.23f));
        Drum(frame, new(-2.5f, 0.5f, 0.3f), 1.6f, 2.9f, 3.2f, stone.Lightened(0.19f));
        Drum(frame, new(2.2f, 0.4f, -0.2f), 1.8f, 3.2f, 3.1f, stone);
        Drum(frame, new(0f, 1.8f, 0f), 1.8f, 3.4f, 2.9f, stone.Lightened(0.29f));
        Box(0f, 7.8f, 2.1f, 9.8f, 2.1f, wood);
        Box(0f, 4.6f, 2.4f, 1.5f, 2.4f, jade);
        Box(0f, 12.2f, 13f, 1.4f, 2.8f, lacquer);
        Box(0f, 12.8f, 14f, 0.65f, 6.4f, gold);

        // A gold-tipped plank points along local +X, the same tangent as the road.
        Box(3.5f, 9f, 6.7f, 2.6f, 1.3f, new Color("#dc8641"));
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float z = sign * 0.65f;
            Triangle(frame, new(6.8f, 6.8f, z), new(6.8f, 11.2f, z), new(9.6f, 9f, z), gold);
        }

        // The lamp hangs below the opposite eave. No extra point lights or screen-space glow.
        Box(-4.6f, 10.8f, 0.55f, 2.2f, 0.55f, lacquer);
        Box(-4.6f, 10f, 3.9f, 0.7f, 3.9f, rim);
        Drum(lamp, new(-4.6f, 5.8f, 0f), 4f, 2.1f, 2.1f, Colors.White);
        Box(-4.6f, 5.6f, 3.5f, 0.7f, 3.5f, lacquer);
        Box(-4.6f, 4.3f, 0.95f, 2.3f, 0.95f, new Color("#c94d37"));

        // The two slopes curl upwards at the corners. Alternate tile colours at the fold.
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = -4; i < 4; i++)
            {
                float a = i / 4f, b = (i + 1) / 4f;
                Vector3 Tile(float t, float width, float h, float depth) =>
                    new(t * width, h + t * t * 0.95f, side * depth);
                Vector3 lipA = Tile(a, 8.1f, 13.1f, 4.8f);
                Vector3 lipB = Tile(b, 8.1f, 13.1f, 4.8f);
                Vector3 midA = Tile(a, 6.2f, 14.1f, 2.6f);
                Vector3 midB = Tile(b, 6.2f, 14.1f, 2.6f);
                Color tile = (i & 1) == 0 ? blue : blue.Lightened(0.18f);
                ColoredQuad(frame, lipA, lipB, lipA + Vector3.Down * 0.8f, lipB + Vector3.Down * 0.8f, rim);
                ColoredQuad(frame, lipA, lipB, midA, midB, tile);
                ColoredQuad(frame, midA, midB, Tile(a, 4.6f, 16f, 0f), Tile(b, 4.6f, 16f, 0f), tile.Lightened(0.1f));
            }
            ColoredQuad(frame, new(side * 8.1f, 14.05f, -4.8f), new(side * 8.1f, 14.05f, 4.8f),
                new(side * 6.2f, 15.05f, -2.6f), new(side * 6.2f, 15.05f, 2.6f), blue);
            Triangle(frame, new(side * 6.2f, 15.05f, -2.6f), new(side * 6.2f, 15.05f, 2.6f),
                new(side * 4.6f, 16.95f, 0f), blue);
        }
        Box(0f, 16.4f, 10f, 1.25f, 1.7f, rim);
        Box(0f, SwallowPerchHeight - 0.5f, 5.6f, 1f, 2.6f, gold);

        frame.GenerateNormals();
        ArrayMesh mesh = FinishFieldSurface(frame, FabricMaterial());
        lamp.GenerateNormals();
        lamp.SetMaterial(_lanternPaper);
        lamp.Commit(mesh);
        return mesh;

        void Box(float x, float y, float width, float height, float depth, Color tint)
        {
            var centre = new Vector3(x, y, 0f);
            Vector3 across = Vector3.Right * (width / 2f);
            Vector3 up = Vector3.Up * (height / 2f);
            Vector3 back = Vector3.Back * (depth / 2f);
            Faces(across, up, back);
            Faces(up, back, across);
            Faces(back, across, up);
            void Faces(Vector3 normal, Vector3 u, Vector3 v)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 p = centre + normal * side;
                    ColoredQuad(frame, p - u - v, p - u + v, p + u - v, p + u + v, tint);
                }
            }
        }

        static void Drum(SurfaceTool surface, Vector3 at, float height, float x, float z, Color tint)
        {
            Vector3 top = at + Vector3.Up * height;
            Vector3 Edge(int i) => new(x * Mathf.Cos(i * Mathf.Tau / 7), 0f, z * Mathf.Sin(i * Mathf.Tau / 7));
            for (int i = 0; i < 7; i++)
            {
                Vector3 a = Edge(i), b = Edge(i + 1);
                ColoredQuad(surface, at + a, at + b, top + a * 0.8f, top + b * 0.8f, tint);
                Triangle(surface, top, top + a * 0.8f, top + b * 0.8f, tint.Lightened(0.12f));
            }
        }

        static void Triangle(SurfaceTool surface, Vector3 a, Vector3 b, Vector3 c, Color tint)
        {
            surface.SetColor(tint);
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
        }
    }
}
