using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddFarmland(IReadOnlyList<Prop> plots, Material stone, Material wood)
    {
        if (plots.Count == 0)
        {
            return;
        }

        var ground = FieldSurface();
        var banks = FieldSurface();
        var water = FieldSurface();
        var planted = new List<Transform3D>();
        var grain = new List<Transform3D>();
        var greens = new List<Transform3D>();
        var hatches = new List<Transform3D>();
        var channels = new List<Transform3D>();
        var trees = new List<(Vector2 Feet, float Height, uint Seed)>();
        bool hasBed = false;
        bool hasRice = false;

        foreach (Prop plot in plots)
        {
            Rect2 bed = plot.Lot is { } lot ? lot.Grow(-2.9f) : new Rect2(plot.Feet + new Vector2(-13f, -24f), new Vector2(26f, 21f));
            if (bed.Size.X < 8f || bed.Size.Y < 8f)
            {
                continue;
            }
            hasBed = true;
            string kind = plot.Name;
            bool flooded = kind == "ok_rice";
            bool grainCrop = kind is "ok_wheat" or "ok_millet";
            bool orchard = kind is "ok_apples" or "ok_mulberry";
            float lip = flooded ? 0.83f : 0.47f;
            uint seed = TownGround.Hash((int)bed.Position.X, (int)bed.Position.Y, 609);
            Polygon(ground, BedCorners(bed, seed), bed.GetCenter(), Deck + 0.12f);
            if (flooded)
            {
                hasRice = true;
                Rect2 shallow = bed.Grow(-1.9f);
                Polygon(water, BedCorners(shallow, seed), shallow.GetCenter(), Deck + 0.33f, shore: true);
            }

            Vector2[] rim = BedCorners(bed, seed);
            Vector2[] inside = BedCorners(bed.Grow(-2.1f), seed);
            for (int edge = 0; edge < rim.Length; edge++)
            {
                int next = (edge + 1) % rim.Length;
                Ridge(rim[edge], rim[next], inside[edge], inside[next], lip);
            }

            if (orchard)
            {
                for (float y = bed.Position.Y + 6.2f; y < bed.End.Y - 3f; y += 12.5f)
                {
                    for (float x = bed.Position.X + 6.2f; x < bed.End.X - 3f; x += 12.5f)
                    {
                        uint branch = TownGround.Hash((int)x, (int)y, seed);
                        trees.Add((new Vector2(x, y), 11f + branch % 8, branch));
                    }
                }
                continue;
            }

            if (flooded)
            {
                Vector2 inlet = new(bed.Position.X + bed.Size.X * (0.25f + seed % 5 * 0.10f), bed.Position.Y + 1.4f);
                channels.Add(PlotTransform(inlet, Deck + 0.50f, new Vector3(4.8f, 1.1f, 4.2f * DepthScale)));
                hatches.Add(PlotTransform(inlet + new Vector2(-1.3f, 0.7f), Deck + 1.06f, new Vector3(0.65f, 1.1f, 2.8f)));
                hatches.Add(PlotTransform(inlet + new Vector2(1.3f, 0.7f), Deck + 1.06f, new Vector3(0.65f, 1.1f, 2.8f)));
                hatches.Add(PlotTransform(inlet, Deck + 1.56f, new Vector3(3.8f, 0.5f, 1.8f)));
            }

            bool across = bed.Size.Y >= bed.Size.X - 5f;
            float xSpan = across ? bed.Size.X : bed.Size.Y;
            float ySpan = across ? bed.Size.Y : bed.Size.X;
            Vector2 RowPoint(float x, float y) => bed.Position + (across ? new Vector2(x, y) : new Vector2(y, x));
            float rowGap = flooded ? 4.5f : 4.8f;
            float gap = flooded ? 4.4f : 3.9f;
            for (float x = 4f; x < xSpan - 2.5f; x += rowGap)
            {
                float lean = (TownGround.Hash((int)x, (int)ySpan, seed) % 6 - 2.5f) * 0.11f;
                if (!flooded)
                {
                    Ridge(RowPoint(x - 1.3f, 3f), RowPoint(x - 1.3f + lean, ySpan - 2.5f),
                        RowPoint(x + 1.3f, 3f), RowPoint(x + 1.3f + lean, ySpan - 2.5f), 0.38f);
                }
                for (float y = 4.0f; y < ySpan - 2.8f; y += gap)
                {
                    uint detail = TownGround.Hash((int)(x * 9f), (int)(y * 7f), seed);
                    float shift = (detail % 7 - 3f) * 0.16f;
                    Vector2 at = RowPoint(x + shift + lean * y / ySpan, y + shift * 0.29f);
                    float height = (grainCrop ? 2.4f : flooded ? 2.88f : 1.65f) + detail % 9 * 0.125f;
                    float spread = flooded ? 1.58f : grainCrop ? 1.27f : 1.62f;
                    var transform = PlotTransform(at, Deck + (flooded ? 0.33f : 0.42f),
                        new Vector3(spread, height, spread), detail % 14 * 0.448f);
                    (flooded ? planted : grainCrop ? grain : greens).Add(transform);
                }
            }
        }

        if (!hasBed)
        {
            return;
        }
        AddFieldSurface(ground, RoadMaterial("#726049", TerrainMaterial.HeadlandSoil, 0.33f));
        AddFieldSurface(banks, RoadMaterial("#776641", TerrainMaterial.Silt, 0.30f));
        if (hasRice)
        {
            AddFieldSurface(water, WaterMaterial(new Color("#487670"), hasShore: true));
        }
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = stone }, channels);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = wood }, hatches);
        AddFieldInstances(CropCluster(FoliageMaterial(new Color("#688848"), seasonal: true)), planted, castShadows: false);
        AddFieldInstances(CropCluster(FoliageMaterial(new Color("#ae9958"), seasonal: true), ripe: true), grain, castShadows: false);
        AddFieldInstances(CropCluster(FoliageMaterial(new Color("#4c743e"), seasonal: true), wide: true), greens, castShadows: false);
        AddBroadleafTrees(trees, wood, onField: false);

        void Ridge(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float height)
        {
            // The top is narrow and the sides meet the soil without a hard vertical box edge.
            Vector2 insideA = a.Lerp(c, 0.28f);
            Vector2 insideB = b.Lerp(d, 0.28f);
            Vector2 insideC = a.Lerp(c, 0.67f);
            Vector2 insideD = b.Lerp(d, 0.67f);
            Strip(a, b, insideA, insideB, 0.16f, height);
            Strip(insideA, insideB, insideC, insideD, height, height);
            Strip(insideC, insideD, c, d, height, 0.16f);
        }

        void Strip(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float low, float high)
        {
            if ((b - a).Cross(c - a) >= 0)
            {
                FieldVertex(banks, a, Deck + low);
                FieldVertex(banks, b, Deck + low);
                FieldVertex(banks, c, Deck + high);
                FieldVertex(banks, b, Deck + low);
                FieldVertex(banks, d, Deck + high);
                FieldVertex(banks, c, Deck + high);
            }
            else
            {
                FieldVertex(banks, a, Deck + low);
                FieldVertex(banks, c, Deck + high);
                FieldVertex(banks, b, Deck + low);
                FieldVertex(banks, b, Deck + low);
                FieldVertex(banks, c, Deck + high);
                FieldVertex(banks, d, Deck + high);
            }
        }
    }

    private static Vector2[] BedCorners(Rect2 bounds, uint seed)
    {
        Vector2 a = bounds.Position;
        Vector2 b = bounds.End;
        float cut = Mathf.Min(2.15f + seed % 7 * 0.24f, Mathf.Min(bounds.Size.X, bounds.Size.Y) * 0.25f);
        return new[]
        {
            a + new Vector2(cut, 0f), new Vector2(b.X - cut * 0.63f, a.Y),
            new Vector2(b.X, a.Y + cut * 0.84f), b - new Vector2(0f, cut),
            b - new Vector2(cut * 0.86f, 0f), new Vector2(a.X + cut * 0.56f, b.Y),
            new Vector2(a.X, b.Y - cut * 0.75f), a + new Vector2(0f, cut * 0.72f),
        };
    }

    private static void Polygon(SurfaceTool surface, Vector2[] corners, Vector2 centre, float height, bool shore = false)
    {
        for (int i = 0; i < corners.Length; i++)
        {
            if (shore) surface.SetColor(Colors.Red);
            FieldVertex(surface, centre, height);
            if (shore) surface.SetColor(Colors.Black);
            FieldVertex(surface, corners[i], height);
            if (shore) surface.SetColor(Colors.Black);
            FieldVertex(surface, corners[(i + 1) % corners.Length], height);
        }
    }

    private static Transform3D PlotTransform(Vector2 at, float height, Vector3 scale, float yaw = 0f) =>
        new(new Basis(Vector3.Up, yaw).ScaledLocal(scale), Spatial(at, height));

    private static ArrayMesh CropCluster(Material material, bool wide = false, bool ripe = false)
    {
        var surface = FieldSurface();
        surface.SetMaterial(material);
        for (int i = 0; i < 5; i++)
        {
            float yaw = i * Mathf.Tau / 5f;
            Vector3 forward = new(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
            Vector3 cross = new(-forward.Z, 0f, forward.X);
            float spread = wide ? 0.72f : 0.53f;
            float end = 0.86f + (i % 3) * 0.057f;
            Vector3 top = forward * spread + Vector3.Up * end;
            Vector3 mid = forward * spread * 0.58f + Vector3.Up * 0.54f;
            float width = wide ? 0.24f : 0.10f;
            Vector3 left = mid + cross * width;
            Vector3 right = mid - cross * width;
            AddQuad(surface, Vector3.Zero, left, right, top, flip: false);
            AddQuad(surface, Vector3.Zero, left, right, top, flip: true);
            if (ripe)
            {
                Vector3 foot = top - Vector3.Up * 0.15f;
                Vector3 tip = top + Vector3.Up * 0.13f;
                Vector3 seed = top - forward * 0.04f;
                AddQuad(surface, foot, seed + cross * 0.095f, seed - cross * 0.095f, tip, flip: false);
                AddQuad(surface, foot, seed + cross * 0.095f, seed - cross * 0.095f, tip, flip: true);
            }
        }
        surface.GenerateNormals();
        return surface.Commit();
    }
}
