using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float IrrigatedPaddyLevel = 0.54f;

    private static void AddIrrigatedPaddy(Rect2 bed, uint seed, SurfaceTool earth, SurfaceTool wet,
        SurfaceTool water, List<Transform3D> channels, List<Transform3D> hatches)
    {
        const int southEdge = 4;
        Vector2[] rim = BedCorners(bed, seed);
        float inletX = Mathf.Clamp(bed.Position.X + bed.Size.X * (0.29f + seed % 5 * 0.092f),
            rim[southEdge + 1].X + 4.4f, rim[southEdge].X - 4.4f);
        Vector2 gate = new(inletX, bed.End.Y - 0.15f);
        Vector2[] innerToe = BedCorners(bed.Grow(-2.75f), seed);
        for (int edge = 0; edge < rim.Length; edge++)
        {
            int next = (edge + 1) % rim.Length;
            Vector2 start = rim[edge];
            Vector2 end = rim[next];
            int segments = Mathf.CeilToInt(start.DistanceTo(end) / 5.6f);
            var stops = new List<float>(segments + 6);
            for (int segment = 0; segment <= segments; segment++)
            {
                stops.Add(segment / (float)segments);
            }
            if (edge == southEdge)
            {
                foreach (float offset in new[] { -3.6f, -1.7f, 1.7f, 3.6f })
                {
                    float stop = (inletX + offset - start.X) / (end.X - start.X);
                    if (stop > 0f && stop < 1f && stops.All(t => Mathf.Abs(t - stop) > 0.001f))
                    {
                        stops.Add(stop);
                    }
                }
                stops.Sort();
            }

            for (int section = 1; section < stops.Count; section++)
            {
                var a = Station(stops[section - 1]);
                var b = Station(stops[section]);
                PaddyStrip(earth, a.Base, 0.12f, b.Base, 0.12f, a.Ledge, a.Height * 0.43f, b.Ledge, b.Height * 0.43f);
                PaddyStrip(earth, a.Ledge, a.Height * 0.43f, b.Ledge, b.Height * 0.43f, a.Crest, a.Height, b.Crest, b.Height);
                PaddyStrip(earth, a.Crest, a.Height, b.Crest, b.Height, a.Inner, a.Height * 0.83f, b.Inner, b.Height * 0.83f);
                PaddyStrip(wet, a.Inner, a.Height * 0.83f, b.Inner, b.Height * 0.83f, a.Toe, 0.20f, b.Toe, 0.20f);
            }

            (Vector2 Base, Vector2 Ledge, Vector2 Crest, Vector2 Inner, Vector2 Toe, float Height) Station(float at)
            {
                Vector2 foot = start.Lerp(end, at);
                Vector2 toe = innerToe[edge].Lerp(innerToe[next], at);
                float irregular = Mathf.Sin(foot.X * 0.75f + foot.Y * 0.49f + seed % 91);
                float height = 2.45f + irregular * 0.53f;
                if (edge == southEdge)
                {
                    float open = Mathf.SmoothStep(1.7f, 3.6f, Mathf.Abs(foot.X - inletX));
                    height = Mathf.Lerp(0.22f, height, open);
                }
                return (foot, foot.Lerp(toe, 0.23f), foot.Lerp(toe, 0.42f + irregular * 0.11f),
                    foot.Lerp(toe, 0.68f), toe, height);
            }
        }

        Vector2[] waterline = BedCorners(bed.Grow(-1.55f), seed);
        Vector2[] deeper = BedCorners(bed.Grow(-5.1f), seed);
        for (int edge = 0; edge < waterline.Length; edge++)
        {
            int next = (edge + 1) % waterline.Length;
            WaterQuad(waterline[edge], 0f, waterline[next], 0f, deeper[edge], 1f, deeper[next], 1f);
            PaddyWaterPoint(water, bed.GetCenter(), 1f);
            PaddyWaterPoint(water, deeper[edge], 1f);
            PaddyWaterPoint(water, deeper[next], 1f);
        }

        // The visible downhill cut widens at the gate and tapers into the verge inside the existing lot.
        Vector2 pool = new(inletX, waterline[southEdge].Y);
        Vector2 apron = gate + Vector2.Down * 1.35f;
        Vector2 tail = gate + new Vector2(seed % 2 == 0 ? 0.56f : -0.56f, 2.45f);
        WaterQuad(pool + Vector2.Left * 1.55f, 0f, pool + Vector2.Right * 1.55f, 0f,
            apron + Vector2.Left * 1.38f, 0.62f, apron + Vector2.Right * 1.38f, 0.62f);
        WaterQuad(apron + Vector2.Left * 1.38f, 0.62f, apron + Vector2.Right * 1.38f, 0.62f,
            tail + Vector2.Left * 0.34f, 0f, tail + Vector2.Right * 0.34f, 0f);

        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 near = gate + Vector2.Right * (side * 1.50f);
            Vector2 reach = apron + Vector2.Right * (side * 1.38f);
            Vector2 tip = tail + Vector2.Right * (side * 0.34f);
            Vector2 shoulder = Vector2.Right * (side * 1.05f);
            PaddyStrip(wet, near, 0.68f, reach, 0.68f, near + shoulder, 0.08f, reach + shoulder, 0.08f);
            PaddyStrip(wet, reach, 0.68f, tip, 0.55f, reach + shoulder, 0.08f, tip + shoulder * 0.25f, 0.08f);

            Vector2 foot = gate + new Vector2(side * 1.87f, 0f);
            channels.Add(PlotTransform(foot, Deck + 0.59f, new Vector3(0.95f, 1.10f, DepthScale * 3.5f)));
            hatches.Add(PlotTransform(foot, Deck + 2.35f, new Vector3(0.71f, 4.7f, 0.84f)));
        }
        hatches.Add(PlotTransform(gate, Deck + 4.55f, new Vector3(4.7f, 0.75f, 0.95f)));
        hatches.Add(PlotTransform(gate + Vector2.Up * 0.24f, Deck + 2.66f, new Vector3(0.60f, 3.3f, 0.72f)));
        hatches.Add(PlotTransform(gate + Vector2.Up * 0.16f, Deck + 1.61f, new Vector3(2.84f, 1.78f, 0.53f)));

        void WaterQuad(Vector2 a, float ad, Vector2 b, float bd, Vector2 c, float cd, Vector2 d, float dd)
        {
            if ((b - a).Cross(c - a) < 0f)
            {
                (b, c) = (c, b);
                (bd, cd) = (cd, bd);
            }
            PaddyWaterPoint(water, a, ad);
            PaddyWaterPoint(water, b, bd);
            PaddyWaterPoint(water, c, cd);
            PaddyWaterPoint(water, b, bd);
            PaddyWaterPoint(water, d, dd);
            PaddyWaterPoint(water, c, cd);
        }
    }

    private static void PaddyWaterPoint(SurfaceTool surface, Vector2 at, float depth)
    {
        surface.SetColor(new Color(depth, 1f, 0f));
        FieldVertex(surface, at, Deck + IrrigatedPaddyLevel);
    }

    private static void PaddyStrip(SurfaceTool surface, Vector2 a, float ah, Vector2 b, float bh,
        Vector2 c, float ch, Vector2 d, float dh)
    {
        if ((b - a).Cross(c - a) < 0f)
        {
            (b, c) = (c, b);
            (bh, ch) = (ch, bh);
        }
        Point(a, ah);
        Point(b, bh);
        Point(c, ch);
        Point(b, bh);
        Point(d, dh);
        Point(c, ch);

        void Point(Vector2 at, float height)
        {
            surface.SetUV(at);
            surface.AddVertex(Spatial(at, Deck + height));
        }
    }
}
