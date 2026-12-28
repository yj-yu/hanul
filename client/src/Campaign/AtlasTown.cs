using Godot;

namespace Hanul.Client.Campaign;

/// <summary>South-facing settlements in atlas pixels. One opaque surface per shared silhouette.</summary>
internal static class AtlasTown
{
    internal static Mesh Build(bool seat, bool port, bool night, bool fortified = false, bool compact = false)
    {
        using var town = new StoryGeometry();
        Color ink = new("#14182b"), shade = night ? new("#33334e") : new("#5e4143");
        Color coping = night ? new("#9e9db3") : new("#eedab1");
        Color stone = night ? new("#706886") : new("#b18e6e");
        Color timber = night ? new("#ac442d") : new("#9c3524");
        Color tile = night ? new("#446685") : new("#305675");
        Color jade = night ? new("#319492") : new("#147579");
        Color clay = night ? new("#9f5244") : new("#be5030");
        Color reed = night ? new("#af7653") : new("#da9040");
        Color gold = new("#ffd17a"), light = night ? new("#fff6ad") : new("#ffe3b4");
        Color warm = night ? new("#ff9138") : timber;
        bool walled = seat || fortified;
        float x = seat ? 12 : 9, z = seat ? 8 : 6;
        float wall = seat ? 4.8f : fortified ? 4 : 1.9f;

        // A projecting plinth and inset courtyard keep the approach to the
        // south gate readable at the shallowest camera angle.
        town.Cap(new(0, .28f, 0), 2 * x + 3, 2 * z + 3, .28f, ink, ink, ink);
        town.Cap(new(0, .82f, 0), 2 * x + 1, 2 * z + 1, .54f, port ? new("#419aaf") : stone, shade, shade);
        town.Cap(new(0, .93f, -1), 2 * x - 1, 2 * z - 2, .12f, shade, stone, shade);
        town.Cap(new(0, wall, -z), 2 * x + 1, 1.7f, wall - .6f, coping, stone, shade);
        foreach (int side in new[] { -1, 1 })
        {
            town.Cap(new(side * x, wall, -.5f), 1.7f, z * 2, wall - .6f, coping, stone, shade);

            // A high watch house in the north-east beside the court standard.
            bool tower = side > 0;
            float eave = tower ? (walled ? 7 : 5.6f) : 4.5f;
            // At a distance keep one roof line above the parapet. Small
            // corner houses otherwise run into the keep and the flagpole.
            if (!compact)
                Hall(side * (x - .6f), -z + .7f, 6.7f, 5.4f, eave, eave + 2.8f, seat ? tile : walled ? clay : reed);
            if (port && side < 0) continue;
            town.Cap(new(side * x / 2, wall, z), x, 1.9f, wall - .5f, coping, stone, shade);
            if (compact) continue;
            if (walled)
                Hall(side * x, z - 1, seat ? 6.6f : 5.5f, 5, wall + 1.5f, wall + 4f, seat ? tile : clay);
            else
                Hall(side * (x - 1), z - 2, 6.5f, 5.6f, 3.6f, 6.6f, reed);
        }

        // The palace has two receding storeys. Smaller forts have one long
        // blue ridge, villages an open forecourt and low thatched wings.
        if (seat)
        {
            Hall(-1, -2, 18, 10, 7.3f, 11.5f, jade);
            Hall(-1, -2, 13, 7.4f, 14.2f, 19, jade, 8.7f);
        }
        else if (fortified) Hall(-1, -2, compact ? 16 : 13.5f, 8, 7.1f, 12.8f, tile);
        else Hall(-1, -2, compact ? 15 : 11.6f, 7.5f, 5.3f, 9.3f, clay);

        if (walled)
        {
            Hall(0, z, 8.8f, 5, wall + 1.1f, wall + 4, seat ? jade : tile);
            town.Cap(new(0, wall, z + 1.85f), 3.4f, .5f, wall, ink, ink, ink);
            town.Cap(new(0, wall - .6f, z + 2.2f), 1.7f, .3f, wall - .6f, warm, warm, ink);
        }
        else
        {
            town.Cap(new(0, 2f, z), 4, 2.2f, 1.65f, timber, timber, shade);
            town.Cap(new(0, 2.1f, z + .5f), 2, 2, 1.7f, warm, warm, shade);
        }

        if (port)
        {
            // Silhouette of the harbour boat against the open western wall.
            float pier = -.7f * x;
            town.Cap(new(pier, .97f, z), x - 2, 4, .46f, reed, shade, shade);
            town.Cap(new(pier, 1.9f, z + 2), 9.3f, 2, 1.4f, timber, ink, ink);
            town.Cap(new(pier, 12.3f, z + 2), .95f, .95f, 10.4f, ink, ink, ink);
            Vector3 a = new(pier, 11.5f, z + 2.5f), b = new(pier, 7.2f, z + 3.7f), c = new(pier, 3.3f, z + 2.65f);
            Vector3 span = Vector3.Right * 4;
            town.Face(a - span * .6f, a + span * .6f, b + span, b - span, new("#fff5cf"));
            town.Face(b - span, b + span, c + span, c - span, gold);
        }
        return town.Finish();

        void Hall(float cx, float cz, float width, float depth, float eave, float peak, Color tiles, float floor = .8f)
        {
            town.Cap(new(cx, eave, cz), width - 2, depth - 2, eave - floor, shade, timber, shade);
            int windows = width >= 10 && !compact ? 3 : 1;
            float spacing = (width - 2) / windows;
            if (compact) spacing = Math.Min(spacing, 5f);
            for (int i = 0; i < windows; ++i)
            {
                // Flush, south-facing panes. No boxes for the hidden sides.
                float pane = cx + (i - (windows - 1) * .5f) * spacing;
                float sill = Math.Max(floor, eave - 3.45f);
                Vector3 a = new(pane, sill, cz + depth / 2 - .92f);
                Vector3 span = Vector3.Right * spacing * .31f;
                Vector3 b = new(pane, eave - .8f, a.Z);
                town.Face(a - span, a + span, b + span, b - span, i == 1 ? warm : light);
            }

            // The swept corners, shaded return and bright lip are large
            // enough to survive the atlas's one-pixel roof edges.
            float half = width / 2, ridge = half * .56f;
            Color crest = seat ? gold : tiles.Lightened(.46f);
            town.Cap(new(cx, peak, cz), 2 * ridge + 1, 1.3f, 1.2f, crest, crest, shade);
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 a = new(cx, eave + .92f, cz + side * depth / 2);
                Vector3 b = new(cx, peak - .4f, cz + side * .48f);
                Vector3 corner = Vector3.Right * half;
                Vector3 centre = new(cx, eave, a.Z);
                Vector3 lip = Vector3.Down * .95f;
                Color roof = side > 0 ? tiles : tiles.Darkened(.32f);
                Vector3 cap = Vector3.Right * ridge;
                town.Face(a - corner, centre, b, b - cap, roof);
                town.Face(centre, a + corner, b + cap, b, roof);
                town.Face(a - corner, centre, centre + lip, a - corner + lip, ink);
                town.Face(centre, a + corner, a + corner + lip, centre + lip, ink);
                Vector3 end = new(cx + side * half, a.Y, cz);
                Vector3 tip = new(cx + side * ridge, b.Y, cz);
                town.Face(end + Vector3.Back * (depth / 2), end + Vector3.Forward * (depth / 2),
                    tip + Vector3.Forward * .48f, tip + Vector3.Back * .48f,
                    side < 0 ? tiles.Lightened(.26f) : tiles.Darkened(.48f));
                town.Cap(end, 1.1f, depth, .95f, tiles, ink, ink);
            }
        }
    }
}
