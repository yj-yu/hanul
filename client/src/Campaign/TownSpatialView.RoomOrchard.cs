using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The caller has already turned the plot into the room's local X/Z plane.
    // Keep the same tree and grain spacing when the camera turns or we return.
    private static void AddRoomOrchard(SurfaceTool batch, Rect2 footprint, StructureShape shape, TownStyleDef? style, int id,
        bool opposite = false)
    {
        float w = footprint.Size.X, d = footprint.Size.Y;
        if (w < 4f || d < 4f) return;
        Vector2 centre = footprint.GetCenter();
        uint seed = TownGround.Hash(id, (int)shape, 873);
        float sign = (seed & 16) == 0 ? 1f : -1f;
        Vector3 At(float x, float z, float y = 0f) => new(centre.X + w * x, y, centre.Y + d * z);
        // Thin shoots have a distinct straw-coloured head. Turn their
        // visible face towards the room and shorten their spread near a
        // bank, without moving the roots or crossing a neighbouring lot.
        void Sprig(float x, float z, float y, float height, Color leaf, Color head)
        {
            float clearance = Mathf.Min(w * (.5f - Mathf.Abs(x)), d * (.5f - Mathf.Abs(z)));
            float scale = Mathf.Min(1f, clearance / 1.56f);
            OrchardSprig(batch, At(x, z, y), height, sign, leaf, head, scale, opposite);
        }

        switch (shape)
        {
            case StructureShape.Tree:
                string kind = style?.Trees is { Count: > 0 } trees ? trees[(int)(seed % (uint)trees.Count)] : "oak";
                RoomTree(batch, At(0, 0), Mathf.Min(w, d), seed, kind, sign, opposite);
                break;
            case StructureShape.Garden when id < 0:
            {
                // A street planter has a single terracotta bowl, not a walled plot.
                OrchardCrown(batch, At(0, .03f, .16f), new(w * .92f, 0, d * .85f), new("#47413a"));
                OrchardCrown(batch, At(0, 0), new(w * .6f, 2.7f, d * .6f), new("#985439"), 1.3f);
                OrchardCrown(batch, At(0, 0, 2.7f), new(w * .86f, .7f, d * .86f), new("#bd7950"), 1f);
                OrchardCrown(batch, At(0, 0, 3.48f), new(w * .72f, 0, d * .72f), new("#59402c"));
                OrchardCrown(batch, At(-.16f * sign, -.08f, 3.4f), new(w * .45f, 2.5f, d * .43f), new("#637a3a"));
                OrchardCrown(batch, At(.17f * sign, -.05f, 3.4f), new(w * .4f, 1.8f, d * .46f), new("#8e9b4c"));
                OrchardCrown(batch, At(0, .17f, 3.4f), new(w * .39f, 1.45f, d * .35f), new("#496038"));
                Sprig(.06f * sign, 0, 3.4f, 2.5f, new("#657c3c"), new("#d0a450"));
                break;
            }
            case StructureShape.Garden:
            {
                // A broken line of capstones, low clipped shrubs and a lidded jar.
                Color stone = MaterialColor(style?.Colors.Wall ?? "#a19781").Lerp(new Color("#76796e"), .54f);
                float wall = Mathf.Min(5f, d * .18f);
                OrchardTier(batch, At(0, .36f), new(w * .93f, 3.5f, wall), stone.Darkened(.23f), .94f);
                for (int i = 0; i < 4; i++)
                    OrchardTier(batch, At((i - 1.5f) * .23f, .36f, 3.5f),
                        new(w * .22f, 1f + ((seed >> i) & 1) * .25f, Mathf.Min(wall + .6f, d * .27f)), stone, .93f);
                OrchardCrown(batch, At(-.25f * sign, -.11f), new(w * .4f, 6f, d * .53f), new("#476043"));
                OrchardCrown(batch, At(-.27f * sign, -.15f, 5.7f), new(w * .28f, 4f, d * .36f), new("#789353"));
                OrchardCrown(batch, At(.06f * sign, .05f), new(w * .29f, 5f, d * .38f), new("#627d44"));
                Vector3 jar = At(.31f * sign, -.16f);
                float width = Mathf.Min(7f, Mathf.Min(w * .22f, d * .35f));
                OrchardTier(batch, jar, new(width * .73f, 4f, width * .73f), new("#794036"), 1.35f);
                OrchardTier(batch, jar + Vector3.Up * 4f, new(width, 2f, width), new("#a36142"), .66f);
                RackBox(batch, jar + Vector3.Up * 6.5f, new(width * .78f, 1f, width * .78f), new("#4f3030"));
                break;
            }
            case StructureShape.Field:
            {
                int rows = w < 18 && opposite ? 2 : w < 32 ? 3 : 4;
                int plants = Mathf.Clamp((int)(d / 8), 3, 5);
                float spacing = w / rows;
                for (int row = 0; row < rows; row++)
                {
                    float across = (row + .5f) / rows - .5f;
                    OrchardTier(batch, At(across, 0), new(spacing * .84f, 1.45f, d * .91f), new("#825837"), .8f);
                    for (int i = 0; i < plants; i++)
                    {
                        uint grain = TownGround.Hash(row, i, seed);
                        float offset = ((grain & 3) - 1.5f) * .06f / rows;
                        Sprig(across + offset, ((i + .5f) / plants - .5f) * .7f, 1.45f,
                            3.6f + (grain >> 3) % 3, new("#889340"), new("#e3b94e"));
                    }
                }
                break;
            }
            case StructureShape.Pond:
            {
                // Opposite banks leave the middle clear for the water surface.
                OrchardCrown(batch, At(-.34f * sign, .32f), new(w * .25f, 4.1f, d * .21f), new("#777871"), .49f);
                OrchardCrown(batch, At(-.22f * sign, .39f), new(w * .16f, 2.6f, d * .15f), new("#93917c"), .64f);
                for (int i = 0; i < 7; i++)
                {
                    float x = i < 4 ? .2f + i * .064f : -.4f + (i - 4) * .09f;
                    float z = (i < 4 ? -.37f : .18f) + (i % 2) * .07f;
                    Sprig(x * sign, z, 0, 5f + (seed >> i) % 4, new("#517d4c"), new("#b28544"));
                }
                for (int i = 0; i < 3; i++)
                    OrchardCrown(batch, At((.11f + i * .082f) * sign, .07f + (i % 2) * .11f, .18f + i * .05f),
                        new(Mathf.Min(4f + i, w * .44f), 0, Mathf.Min(3.5f + i, d * .6f)), new("#58794c"));
                break;
            }
        }
    }

    private static void RoomTree(SurfaceTool batch, Vector3 root, float span, uint seed, string kind, float sign, bool opposite)
    {
        float wide = Mathf.Min(span * (opposite ? .97f : .90f), 29f);
        float height = Mathf.Min(24f + seed % 11, wide * (opposite ? 2f : 1.8f));
        Vector3 Branch(float x, float h, float z) => root + new Vector3(x * sign * wide, height * h, z * wide);
        Color bark = kind == "birch" ? new("#ab9476") : new("#604134");
        Color leaf = kind switch
        {
            "pine" or "fir" => new("#37634e"),
            "cherry" => new("#af7278"),
            "maple" => new("#9c693b"),
            "willow" or "bamboo" => new("#697f43"),
            "coral" => new("#986057"),
            _ => new("#4b713f"),
        };
        // Contact remains even when dynamic shadows are disabled.
        OrchardCrown(batch, Branch(.04f, 0, .04f) + Vector3.Up * .16f,
            new(wide * (opposite ? .78f : .61f), 0f, wide * .43f), new("#394437"));
        float trunk = wide * (kind == "baobab" ? .22f : .13f);
        OrchardTier(batch, root, new(trunk, height * .54f, trunk), bark, .58f, sign * wide * .05f);
        if (kind is "pine" or "fir")
        {
            for (int i = 0; i < 4; i++)
            {
                float diameter = wide * (.86f - i * .16f);
                OrchardCrown(batch, Branch(.04f - i * .022f, .24f + .17f * i, 0f),
                    new(diameter, height * .25f, diameter * .84f), leaf.Lightened(.051f * i), i == 3 ? .09f : .29f, true);
            }
            return;
        }

        // The forks grow through the two lower lobes, so the silhouette holds
        // together even when seen from the opposite side of the room.
        OrchardTier(batch, Branch(.035f, .32f, 0), new(trunk * .54f, height * .26f, trunk * .5f), bark, .66f, -sign * wide * .28f);
        OrchardTier(batch, Branch(.045f, .41f, 0), new(trunk * .47f, height * .25f, trunk * .5f), bark, .63f, sign * wide * .2f);
        bool low = kind is "acacia" or "palm" or "fern";
        float rise = low ? .12f : 0f;
        OrchardCrown(batch, Branch(-.23f, .44f + rise, .04f), new(wide * .51f, height * .26f, wide * .57f),
            leaf.Darkened(.14f), .69f, true);
        OrchardCrown(batch, Branch(.19f, .54f + rise, -.08f), new(wide * .57f, height * .27f, wide * .66f),
            leaf, .63f, true);
        OrchardCrown(batch, Branch(.03f, .59f + rise, .21f), new(wide * .49f, height * .24f, wide * .45f),
            leaf.Lightened(.08f), .72f, true);
        OrchardCrown(batch, Branch(-.07f, .74f, -.07f), new(wide * .59f, height * .26f, wide * .57f),
            leaf.Lightened(.16f), .55f, true);
    }

    // A four-sided taper, with an optional bend at the top of a branch.
    private static void OrchardTier(SurfaceTool batch, Vector3 at, Vector3 size, Color tint, float taper, float lean = 0)
    {
        Vector3 x = Vector3.Right * (size.X / 2), z = Vector3.Back * (size.Z / 2);
        Vector3 top = at + new Vector3(lean, size.Y, 0);
        Vector3 tx = x * taper, tz = z * taper;
        ColoredQuad(batch, at - x - z, at + x - z, top - tx - tz, top + tx - tz, tint);
        ColoredQuad(batch, at + x + z, at - x + z, top + tx + tz, top - tx + tz, tint);
        ColoredQuad(batch, at - x + z, at - x - z, top - tx + tz, top - tx - tz, tint.Darkened(.17f));
        ColoredQuad(batch, at + x - z, at + x + z, top + tx - tz, top + tx + tz, tint.Darkened(.12f));
        ColoredQuad(batch, top - tx - tz, top + tx - tz, top - tx + tz, top + tx + tz, tint.Lightened(.12f));
    }

    // A clipped octagon costs 22 triangles, plus six for an exposed underside.
    private static void OrchardCrown(SurfaceTool batch, Vector3 at, Vector3 size, Color tint, float taper = .73f,
        bool underside = false)
    {
        float x = size.X * .5f, z = size.Z * .5f;
        Span<Vector3> rim = stackalloc Vector3[8]
        {
            new(-x * .58f, 0, -z), new(x * .53f, 0, -z), new(x, 0, -z * .56f), new(x, 0, z * .44f),
            new(x * .52f, 0, z), new(-x * .46f, 0, z), new(-x, 0, z * .55f), new(-x, 0, -z * .45f),
        };
        if (size.Y == 0) taper = 1f;
        Vector3 peak = at + Vector3.Up * size.Y;
        if (size.Y > 0)
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 a = rim[i], b = rim[(i + 1) % 8];
                ColoredQuad(batch, at + a, at + b, peak + a * taper, peak + b * taper,
                    tint.Darkened(i is 1 or 2 or 5 ? .16f : i is 0 or 7 ? .08f : 0));
            }
        }
        Color top = size.Y == 0 ? tint : tint.Lightened(.16f);
        ColoredQuad(batch, peak + rim[0] * taper, peak + rim[1] * taper, peak + rim[7] * taper, peak + rim[2] * taper, top);
        ColoredQuad(batch, peak + rim[7] * taper, peak + rim[2] * taper, peak + rim[6] * taper, peak + rim[3] * taper, top);
        ColoredQuad(batch, peak + rim[6] * taper, peak + rim[3] * taper, peak + rim[5] * taper, peak + rim[4] * taper, top);
        if (!underside) return;
        Color shade = tint.Darkened(.34f);
        ColoredQuad(batch, at + rim[1], at + rim[0], at + rim[2], at + rim[7], shade);
        ColoredQuad(batch, at + rim[2], at + rim[7], at + rim[3], at + rim[6], shade);
        ColoredQuad(batch, at + rim[3], at + rim[6], at + rim[4], at + rim[5], shade);
    }

    private static void OrchardSprig(SurfaceTool batch, Vector3 root, float height, float sign, Color leaf, Color head,
        float spread, bool opposite)
    {
        sign *= spread;
        Vector3 stem = root + new Vector3(sign * .6f, height, .2f * spread);
        Vector3 side = Vector3.Right * ((opposite ? -.55f : .55f) * spread);
        ColoredQuad(batch, root + side, root - side, stem + side * .5f, stem - side * .5f, leaf);
        ColoredQuad(batch, root - Vector3.Back * spread, root + Vector3.Back * spread,
            stem + new Vector3(-1.1f * sign, -1, -.4f * spread),
            stem + new Vector3(-1.1f * sign, -1, .4f * spread), leaf.Darkened(.12f));
        Vector3 tip = stem + new Vector3(sign * .58f, 1.4f, 0);
        ColoredQuad(batch, stem + side, stem - side, tip + side * .65f, tip - side * .65f, head);
    }
}
