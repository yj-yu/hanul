using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float RiverRoadTop = .36f, RiverRoadBottom = FieldRiverChannel.WaterLevel - .5f;
    private const int RiverRoadStep = 4, RiverRoadMargin = 32;
    private readonly record struct BankCourse(float Left, float Right, float Level);
    private BankCourse[][]? _riverRoadBed;

    // Each course is level across the track but can slope along it.
    // Sample the same two edges and grade used by the surface triangles.
    private float RiverRoadLevel(Vector2 at)
    {
        if (_riverRoadBed is not { } banks) return float.NegativeInfinity;
        float y = (at.Y + RiverRoadMargin) / RiverRoadStep;
        if (y < 0f || y >= banks[0].Length - 1) return float.NegativeInfinity;
        int i = (int)y;
        foreach (var rows in banks)
        {
            BankCourse a = rows[i], b = rows[i + 1];
            if (at.X >= Mathf.Lerp(a.Left, b.Left, y - i) && at.X < Mathf.Lerp(a.Right, b.Right, y - i))
                return Mathf.Lerp(a.Level, b.Level, y - i);
        }
        return float.NegativeInfinity;
    }

    internal bool OnRiverRoadBed(Vector2 at) => RiverRoadLevel(at) > FieldRiverChannel.WaterLevel;

    private float RiverRoadHit(Vector3 origin, Vector3 direction, float nearest)
    {
        if (_riverRoadBed is not { } banks) return nearest;
        float entry = (RiverRoadTop - origin.Y) / direction.Y;
        if (entry >= nearest) return nearest;
        float exit = Mathf.Min(nearest, (FieldRiverChannel.WaterLevel - origin.Y) / direction.Y);
        float start = FieldLocal(origin).Y + RiverRoadMargin, step = FieldLocal(direction).Y;
        float first = start + step * entry, last = start + step * exit;
        int low = Math.Max(0, Mathf.FloorToInt(Mathf.Min(first, last) / RiverRoadStep));
        int high = Math.Min(banks[0].Length - 2, Mathf.FloorToInt(Mathf.Max(first, last) / RiverRoadStep));
        foreach (var rows in banks)
        for (int i = low; i <= high; i++)
        {
            BankCourse a = rows[i], b = rows[i + 1];
            if (Mathf.Max(a.Level, b.Level) <= FieldRiverChannel.WaterLevel) continue;
            float grade = (b.Level - a.Level) / RiverRoadStep;
            float rate = direction.Y - grade * step;
            if (rate >= -0.0001f) continue;
            float offset = start - i * RiverRoadStep;
            float hit = (a.Level - origin.Y + grade * offset) / rate;
            if (hit < 0f || hit > exit || hit >= nearest) continue;
            float t = (offset + step * hit) / RiverRoadStep;
            // Roundoff can put a hit on a shared edge just outside both
            // courses. Keep the edge, without extrapolating its width.
            if (t < -.0001f || t > 1.0001f) continue;
            t = Mathf.Clamp(t, 0f, 1f);
            float x = origin.X + direction.X * hit;
            if (x >= Mathf.Lerp(a.Left, b.Left, t) && x < Mathf.Lerp(a.Right, b.Right, t)) nearest = hit;
        }
        return nearest;
    }

    internal void AddRiverRoadBed(FieldRiverChannel river, int height, Func<Vector2, float> roadDistanceSquared)
    {
        using var stone = FieldSurface();
        bool built = false;
        BankCourse[][] banks = [Bank(-1), Bank(1)];
        if (!built) return;
        AddFieldSurface(stone, RoadMaterial("#665e54", TerrainMaterial.Granite, .68f));
        _riverRoadBed = banks;
        ClearActorGroundCache();
        InvalidateCameraGround();

        BankCourse[] Bank(int side)
        {
            var rows = new BankCourse[1 + (height + 2 * RiverRoadMargin) / RiverRoadStep];
            for (int i = 0; i < rows.Length; i++)
            {
                float y = i * RiverRoadStep - RiverRoadMargin;
                float half = river.HalfWidthAt(y);
                float edge = river.CentreAt(y) + side * half;
                float gap = Mathf.Sqrt(roadDistanceSquared(new Vector2(edge + side * 5f, y)));
                // Keep the vertical face entirely over water. The width across
                // the narrowest reach still leaves room for the channel.
                float outer = Mathf.Clamp(gap - 5.5f, -half * .43f, -.35f);
                float back = edge + side * 12f; // BankRun peaks at 11.4.
                float front = edge + side * outer;
                float level = gap <= 7.5f && y >= 0f && y <= height ? RiverRoadTop : RiverRoadBottom;
                rows[i] = new(Mathf.Min(back, front), Mathf.Max(back, front), level);
            }

            // Sink the ends into the natural bank, at most one unit down
            // every four along the river. No exposed step on the dry side.
            for (int i = 1; i < rows.Length; i++)
                rows[i] = rows[i] with { Level = Mathf.Max(rows[i].Level, rows[i - 1].Level - 1f) };
            for (int i = rows.Length - 2; i >= 0; i--)
                rows[i] = rows[i] with { Level = Mathf.Max(rows[i].Level, rows[i + 1].Level - 1f) };
            for (int i = 1; i < rows.Length; i++)
                Join(rows[i - 1], rows[i], i * RiverRoadStep - RiverRoadMargin, side < 0);
            return rows;
        }

        void Join(BankCourse a, BankCourse b, float y, bool west)
        {
            if (Mathf.Max(a.Level, b.Level) <= FieldRiverChannel.WaterLevel) return;
            built = true;
            float last = y - RiverRoadStep;
            float slope = (b.Level - a.Level) / (RiverRoadStep * DepthScale);
            stone.SetNormal(new Vector3(0f, 1f, -slope).Normalized());
            Cap(a.Left, last, a.Level);
            Cap(a.Right, last, a.Level);
            Cap(b.Left, y, b.Level);
            Cap(b.Left, y, b.Level);
            Cap(a.Right, last, a.Level);
            Cap(b.Right, y, b.Level);

            var start = west ? new Vector2(a.Right, last) : new Vector2(b.Left, y);
            var end = west ? new Vector2(b.Right, y) : new Vector2(a.Left, last);
            stone.SetNormal(Vector3.Up.Cross(Spatial(end - start)).Normalized());
            Face(start, west ? a.Level : b.Level);
            Face(end, west ? b.Level : a.Level);
            Face(start, RiverRoadBottom);
            Face(start, RiverRoadBottom);
            Face(end, west ? b.Level : a.Level);
            Face(end, RiverRoadBottom);
        }

        void Cap(float x, float y, float rise)
        {
            stone.SetUV(new Vector2(x, y));
            stone.AddVertex(Spatial(new Vector2(x, y), rise));
        }

        void Face(Vector2 at, float rise)
        {
            stone.SetUV(new Vector2(at.Y, -rise));
            stone.AddVertex(Spatial(at, rise));
        }
    }
}
