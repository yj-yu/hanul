using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static StandardMaterial3D? _outletStoneMaterial;

    private static void AddChannelOutletRevetment(ArrayMesh terrain, ChannelOutlet channel, float start, float end,
        int rows, Vector2 size, Terrain biome, int region)
    {
        var stones = FieldSurface();
        float outward = channel.Border == start ? 1f : -1f;
        float rowLength = (end - start) / rows;

        for (int direction = -1; direction <= 1; direction += 2)
        {
            // Keep the lowest courses a little longer, like an embankment breaking off into the natural bank.
            for (int course = 0; course < 3; course++)
            {
                float limit = 55f - course * 9.3f + (direction < 0 ? 4.5f : 0f);
                float at = 0.7f + course * 1.8f;
                for (int number = 0; at + 3.5f < limit; number++)
                {
                    uint chip = TownGround.Hash(number + 17 * course, direction, (ulong)region ^ 4511ul);
                    float length = Mathf.Min(limit - at, 6.9f + (chip % 15) * 0.31f);
                    AddStone(at, at + length - 0.33f, direction, course, limit, chip);
                    at += length;
                }
            }
        }

        _outletStoneMaterial ??= new StandardMaterial3D
        {
            AlbedoTexture = TerrainMaterialAtlas.Load()?.Of(TerrainMaterial.Sandstone),
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            Uv1Triplanar = true,
            Uv1Scale = new Vector3(0.105f, 0.078f, 0.094f),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            Roughness = 0.94f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
        stones.SetMaterial(_outletStoneMaterial);
        stones.Commit(terrain);

        void AddStone(float first, float last, int direction, int course, float limit, uint detail)
        {
            Color tint = course switch
            {
                0 => new Color("#657063"),
                1 => new Color("#8c8873"),
                _ => new Color("#b7aa8f"),
            };
            tint = tint.Darkened((detail >> 9) % 7 * 0.019f);
            float shoulder = 0.36f + (detail >> 4) % 6 * 0.08f;
            float notch = 0.10f + (detail >> 15) % 5 * 0.09f;
            Span<Vector3> toe = stackalloc Vector3[4];
            Span<Vector3> cap = stackalloc Vector3[4];

            Corner(first, back: true, out toe[0], out cap[0]);
            Corner(first + notch, back: false, out toe[1], out cap[1]);
            Corner(last, back: false, out toe[2], out cap[2]);
            Corner(last - notch, back: true, out toe[3], out cap[3]);

            Triangle(cap[0], cap[1], cap[2], Vector3.Up, tint.Lightened(0.20f));
            Triangle(cap[0], cap[2], cap[3], Vector3.Up, tint.Lightened(0.13f));
            Vector3 centre = (cap[0] + cap[1] + cap[2] + cap[3]) * 0.25f;
            for (int side = 0; side < cap.Length; side++)
            {
                int next = (side + 1) % cap.Length;
                Vector3 edge = (cap[side] + cap[next]) * 0.5f - centre;
                Vector3 normal = new(edge.X, 0f, edge.Z);
                Triangle(toe[side], toe[next], cap[side], normal, tint.Darkened(0.12f));
                Triangle(toe[next], cap[next], cap[side], normal, tint);
            }

            void Corner(float distance, bool back, out Vector3 lower, out Vector3 upper)
            {
                float y = channel.Border + outward * distance;
                // Follow the same interpolated points as the original water and bank mesh.
                int row = (int)(distance / rowLength);
                float rowStart = channel.Border + outward * row * rowLength;
                Vector2 edges = channel.Banks(rowStart)
                    .Lerp(channel.Banks(rowStart + outward * rowLength), (distance % rowLength) / rowLength);
                float edge = direction > 0 ? edges.X : edges.Y;
                float land = OutskirtsHeight(new Vector2(edge, y), size, biome, region);
                float rise = Mathf.Max(0f, land - Canal) * Mathf.SmoothStep(0f, 16f, limit - distance);
                float intoWater = Mathf.Min((edges.Y - edges.X) * 0.16f, 5.6f);
                float run = back ? -1.65f : intoWater - course * 0.16f - notch;
                float backset = back ? 0.18f : shoulder;
                lower = Spatial(new Vector2(edge + direction * run, y), Canal + rise * (course * 0.26f) - 0.34f);
                upper = Spatial(new Vector2(edge + direction * (run - backset), y),
                    Canal + rise * (0.33f + course * 0.30f) + notch * 0.23f);
            }
        }

        void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outwardNormal, Color tint)
        {
            Vector3 normal = (c - a).Cross(b - a).Normalized();
            if (normal.Dot(outwardNormal) < 0f)
            {
                (b, c) = (c, b);
                normal = -normal;
            }

            stones.SetNormal(normal);
            stones.SetColor(tint);
            stones.AddVertex(a);
            stones.AddVertex(b);
            stones.AddVertex(c);
        }
    }
}
