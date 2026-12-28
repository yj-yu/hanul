using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The same entrance is seen in reverse on the homebound leg. All headlands
    // stay off the sailing line, including on a curved or almost N/S channel.
    internal void BuildPassage(FieldVoyage leg)
    {
        using var stone = FieldSurface();
        using var surf = FieldSurface();
        bool outbound = leg.From != leg.Sea;
        var random = new Random(unchecked(Math.Min(leg.From, leg.To) * 18257 + Math.Max(leg.From, leg.To)));
        Vector3 Channel(float along, float off)
        {
            float t = outbound ? along : 1f - along;
            var point = leg.Position(t);
            var tangent = leg.Heading(t);
            Vector2 bank = new Vector2(tangent.X, tangent.Y * DepthScale).Normalized().Rotated(Mathf.Pi * .5f);
            return Spatial(new Vector2(point.X, point.Y)) + new Vector3(bank.X, 0, bank.Y) * (outbound ? off : -off);
        }

        void Headland(float along, float off, float radius, float height, bool trees)
        {
            Vector3 foot = Channel(along, off);
            Reef(stone, surf, foot, radius, height, trees, random);
            for (int i = 0; i < (trees ? 5 : 2); i++)
            {
                float a = (float)random.NextDouble() * Mathf.Tau;
                float inset = radius * (1.06f + .36f * (float)random.NextDouble());
                Vector3 shelf = foot + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * inset;
                float span = radius * (.13f + .20f * (float)random.NextDouble());
                Reef(stone, surf, shelf, span, i % 3 == 0 ? span * 1.05f : span * .34f, false, random);
            }
        }

        bool betweenSeas = leg.BetweenSeas;
        if (!betweenSeas)
        {
            Headland(-.04f, -94, 46f, 22f, true);
            Headland(.07f, 125, 51f, 32f, true);
            var pier = Channel(.02f, -47);
            Reef(stone, surf, pier, 13f, 4f, false, random);
            PlantGateLight(pier + Vector3.Up * 4f, Vector2.Right, true);
            Headland(.27f, 78, 17f, 15f, false);
        }
        Headland(.34f, -123, 45f, 28f, true);
        Headland(.50f, 160, 57f, 37f, true);
        Headland(.63f, -72, 14f, 11f, false);
        Headland(.75f, 96, 25f, 20f, true);
        Headland(.89f, -137, 42f, 24f, true);
        Headland(1.09f, 74, 16f, 9f, false);
        FinishSeamarks(stone, surf);
    }

    private void FinishSeamarks(SurfaceTool stone, SurfaceTool surf)
    {
        stone.GenerateNormals();
        _fortifications.AddChild(new MeshInstance3D
        {
            Name = "SeaStacks",
            Mesh = FinishFieldSurface(stone, RackMaterial(.13f)),
            CastShadow = GameOptions.LowGraphics ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
        });
        var foam = RackMaterial(.23f);
        foam.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        foam.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled;
        AddFieldSurface(surf, foam);
    }

    // Each ring has its own uneven edge. The waterline, wash and foam all
    // use the same contour, so the glints do not slide over a rock on orbit.
    private static void Reef(SurfaceTool stone, SurfaceTool surf, Vector3 foot, float radius, float height, bool grass, Random random)
    {
        int edges = grass ? 13 : 7;
        Span<Vector3> bank = stackalloc Vector3[edges];
        float axis = (float)random.NextDouble() * Mathf.Tau;
        for (int i = 0; i < edges; i++)
        {
            float angle = axis + i * Mathf.Tau / edges;
            bank[i] = new Vector3(Mathf.Cos(angle), 0f, .81f * Mathf.Sin(angle)) * (radius * (.83f + .27f * (float)random.NextDouble()));
        }
        float lip = Math.Min(2.6f, height * .2f);
        Vector3 top = foot + Vector3.Up * height;
        for (int i = 0; i < edges; i++)
        {
            Vector3 a = bank[i], b = bank[(i + 1) % edges];
            Color shade = new Color("#4c5965").Lerp(new Color("#939184"), (float)random.NextDouble());
            Band(1f, -1f, .97f, height * .21f, new Color("#374c52"));
            Band(.97f, height * .21f, .78f, height - lip, shade);
            Band(.78f, height - lip, .735f, height, grass ? new Color("#819449") : shade.Lightened(.09f));
            stone.SetColor(grass ? new Color("#789253") : shade);
            stone.AddVertex(top + a * .735f);
            stone.AddVertex(top + b * .735f);
            stone.AddVertex(top);

            surf.SetNormal(Vector3.Up);
            Wash(.89f, 1.6f, .05f, new Color("#33b3a4", .54f), new Color("#4aa9a6", 0f));
            if (i % 4 != 1)
                Wash(1.02f, 1.04f + 1.6f / radius, .14f, new Color("#ddffdf", .66f), new Color("#ade9d6", .04f));

            void Band(float lower, float bottom, float upper, float high, Color color)
            {
                Vector3 floor = foot + Vector3.Up * bottom, rim = foot + Vector3.Up * high;
                ColoredQuad(stone, floor + a * lower, floor + b * lower, rim + a * upper, rim + b * upper, color);
            }

            void Wash(float inner, float outer, float level, Color near, Color far)
            {
                Vector3 o = foot + Vector3.Up * level;
                surf.SetColor(near);
                surf.AddVertex(o + a * inner);
                surf.AddVertex(o + b * inner);
                surf.SetColor(far);
                surf.AddVertex(o + a * outer);
                surf.AddVertex(o + a * outer);
                surf.SetColor(near);
                surf.AddVertex(o + b * inner);
                surf.SetColor(far);
                surf.AddVertex(o + b * outer);
            }
        }

        if (!grass) return;
        for (int i = 0; i < 5; i++)
        {
            Vector3 root = top + bank[i * 2] * .51f;
            float size = .6f + .64f * (float)random.NextDouble();
            CapePine(stone, root, size, axis + i * .71f);
        }
    }

    private static void CapePine(SurfaceTool mesh, Vector3 root, float size, float angle)
    {
        RackBox(mesh, root + Vector3.Up * (10f * size), new Vector3(2.2f, 21f, 2.2f) * size, new Color("#493e36"), -.12f);
        for (int tier = 0; tier < 3; tier++)
        {
            Vector3 at = root + new Vector3(1.1f + tier, 8f + tier * 6f, 0f) * size;
            float radius = (10f - tier * 2f) * size;
            for (int i = 0; i < 7; i++)
            {
                Vector3 a = Rim(i), b = Rim((i + 1) % 7);
                Vector3 crown = at + Vector3.Up * (tier == 2 ? 10f : 7f) * size;
                ColoredQuad(mesh, at + a, at + b, crown + a * .2f, crown + b * .2f,
                    tier == 0 ? new Color("#1d4844") : tier == 1 ? new Color("#256453") : new Color("#54834e"));
            }
            Vector3 Rim(int i)
            {
                float theta = angle + tier * .46f + i * Mathf.Tau / 7;
                return new Vector3(Mathf.Cos(theta), (i % 3) * .1f, Mathf.Sin(theta)) * radius;
            }
        }
    }
}
