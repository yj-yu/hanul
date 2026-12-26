using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class DelvePassage : TextureRect
{
    // All the masonry is baked together, including the submerged supports.
    // One extra surface keeps the luminous seams visible with lights turned down.
    private void BuildStone(Node3D shell, int style, int seed)
    {
        using var stone = new SurfaceTool();
        using var light = new SurfaceTool();
        stone.Begin(Mesh.PrimitiveType.Triangles);
        light.Begin(Mesh.PrimitiveType.Triangles);
        bool cavern = style == 1, tomb = style == 2;
        Color ink = new("#101324"), basalt = new("#29334a"), bronze = new("#bb8150"), rim = new("#f5c885");
        Color wall = new(cavern ? "#494460" : tomb ? "#584348" : "#414f66");
        Color edge = new(cavern ? "#8d78a1" : tomb ? "#ad8569" : "#8295a9");
        Color tile = new(cavern ? "#686582" : tomb ? "#86685c" : "#67778a");
        Color glow = new(cavern ? "#a2c8ff" : tomb ? "#ff9848" : "#5fe8d7");
        Color banner = new(tomb ? "#9e4342" : "#1d727e");
        uint noise = unchecked((uint)seed ^ 0x8974c037u);
        float Range(float span)
        {
            noise = unchecked(noise * 1664525u + 1013904223u);
            return (noise >> 16) * (span / 65536f);
        }

        // Quad corners wind clockwise facing the camera. Geometry uses the
        // same tilted centre line as the feet, including both ends of the span.
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour, bool lit = false)
        {
            var surface = lit ? light : stone;
            surface.SetNormal((c - a).Cross(b - a).Normalized());
            surface.SetColor(colour);
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
            if (d == c) return; // A triangular crystal tip.
            surface.AddVertex(c);
            surface.AddVertex(d);
            surface.AddVertex(a);
        }

        // No view from below or behind the masonry in the passage.
        void Block(float x, float y, float z, float w, float h, float depth, Color colour, bool lit = false)
        {
            Vector3 a = new(x - w * .5f, y, z + depth * .5f);
            Vector3 b = a + Vector3.Up * h;
            Vector3 c = b + Vector3.Right * w;
            Vector3 d = a + Vector3.Right * w;
            Vector3 back = Vector3.Forward * depth;
            Face(a, b, c, d, colour, lit);
            Face(b, b + back, c + back, c, colour.Lightened(.09f), lit);
            Face(a + back, b + back, b, a, colour.Darkened(.16f), lit);
            Face(d, c, c + back, d + back, colour.Darkened(.25f), lit);
        }

        void Pave(float x, float z, float w, float depth, float top, float h, Color colour)
        {
            static Vector3 At(float x, float y, float z) => new(x, y, z - x * .1f);
            float l = x - w * .5f, r = x + w * .5f, near = z + depth * .5f;
            var a = At(l, top, near);
            var b = At(r, top, near);
            var drop = Vector3.Down * h;
            var back = Vector3.Forward * depth;
            Face(a, a + back, b + back, b, colour);
            Face(a + drop, a, b, b + drop, colour.Darkened(.32f));
            Face(a + drop + back, a + back, a, a + drop, colour.Darkened(.48f));
            Face(b + drop, b, b + back, b + drop + back, colour.Darkened(.48f));
        }

        void Arc(float x, float y, float z, float inner, float outer, float depth, int count,
            Color colour, bool full = false, bool lit = false, float offset = 0)
        {
            float step = (full ? Mathf.Tau : Mathf.Pi) / count;
            Vector3 origin = new(x, y, z);
            Vector3 back = Vector3.Forward * depth;
            static Vector3 Radial(float theta) => new(Mathf.Cos(theta), Mathf.Sin(theta), 0);
            for (int i = 0; i < count; i++)
            {
                float angle = i * step + offset;
                var p = Radial(angle + .008f);
                var q = Radial(angle + step - .008f);
                var a = origin + p * inner;
                var b = origin + q * inner;
                var c = origin + q * outer;
                var d = origin + p * outer;
                var tint = lit ? colour : colour.Darkened(Range(.2f));
                Face(a, b, c, d, tint, lit);
                if (depth <= 0) continue;
                Face(a + back, b + back, b, a, tint.Darkened(.4f));
                Face(d, c, c + back, d + back, tint.Lightened(.06f));
            }
        }

        void Shard(float x, float y, float z, float r, float height, Color colour, bool crystal)
        {
            Vector3 basePoint = new(x, y, z);
            Vector3 apex = basePoint + new Vector3(Range(r) - r * .5f, height, 0);
            Vector3 shoulder = basePoint.Lerp(apex, crystal ? .74f : .5f);
            for (int i = 0; i < 6; i++)
            {
                static Vector3 Cut(int n) => new(Mathf.Cos(n * Mathf.Tau / 6f), 0, Mathf.Sin(n * Mathf.Tau / 6f));
                Vector3 a = Cut(i + 1) * r, b = Cut(i) * r;
                Color tint = colour.Darkened(Range(.3f));
                var p = shoulder + a * .78f;
                var q = shoulder + b * .78f;
                Face(basePoint + a, p, q, basePoint + b, tint);
                Face(p, apex, q, q, crystal ? glow.Darkened(.28f) : tint.Lightened(.09f), crystal);
            }
        }

        void Threshold(int side)
        {
            float x = 82 * side, z = -.1f * x - 4;
            Color signal = new(side < 0 ? "#ffc577" : "#62fadc");
            // Recessed stair and a second, smaller doorway beyond the arch.
            Block(x, -3, z - 16, 43, 40, 3, ink);
            for (int step = 0; step < 5; step++)
                Block(x, -2, z - 1 - step * 2.7f, 29, 2 + step * 1.15f, 2.8f,
                    basalt.Lerp(signal, .34f - step * .065f));
            Arc(x, 19, z - 14, 8, 9.6f, 1, 9, signal.Darkened(.45f));
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Block(x + sign * 8.8f, 5, z - 14, 1.6f, 14, 1, signal.Darkened(.5f));
                Block(x + sign * 13.5f, -1, z - 7, 1, 20, 14, basalt);
                float post = x + sign * 16.5f;
                Block(post, -4, z - 3, 7, 24, 8, basalt);
                for (int j = 0; j < 3; j++)
                    Block(post, j * 6.3f, z, 6.5f, 6, 4, wall.Lightened(Range(.11f)));
                Block(post, 0, z, 9, 3.8f, 6.5f, edge);
                Block(post, 16, z, 9, 2, 6.5f, bronze);
                Block(post, 18, z, 10, 2.3f, 7, edge);
                Block(post, 3.9f, z + 2.3f, 1.2f, 12, .5f, bronze);
                Block(post, 8, z + 2.7f, 1.3f, 4.5f, .35f, signal, true);
            }
            Arc(x, 19, z + 1, 12.8f, 20, 7, 11, edge);
            Arc(x, 19, z + 1.2f, 13.2f, 14, 0, 11, signal.Darkened(.18f), lit: true);
            Arc(x, 19, z + 1.2f, 19, 19.9f, 0, 11, bronze);
            Block(x, 30, z + 1.9f, 6, 10, 3, bronze);
            Arc(x, 35, z + 3.6f, 1.2f, 3.5f, 0, 4, signal, true, true);
            Pave(x, 1, 43, 35, -.1f, 29, basalt);
            Pave(x, 1, 30, 16, .04f, 1, tile);
            Pave(x, 5, 26, 1.2f, .12f, 1, bronze);
        }

        // Deep water and a rear wall beyond the missing floor, visible through the pillars.
        Color water = new(cavern ? "#1c364b" : tomb ? "#241e30" : "#163747");
        Block(0, -19, 5, 416, 1, 185, water);
        for (int i = 0; i < 90; i++)
            Block(Range(288) - 144, -17.9f, Range(95) - 55, 1 + Range(9), .1f, .55f + Range(1.2f),
                water.Lerp(glow, Range(.4f)));
        Block(0, -24, -73, 420, 139, 12, ink);
        for (int i = -9; i <= 9; i++)
        {
            float width = 13 + Range(7);
            float x = i * 19, z = -65 + Range(10);
            if (cavern)
                Shard(x, -21, z, width, 75 + Range(75), wall, false);
            else
            {
                Block(x, -21, z, width, 118, 10, basalt.Darkened(Range(.45f)));
                for (int j = 0; j < 5; j++)
                    Block(x, j * 13, z + 5, width + 2, 1, 2, wall);
                if (Range(1) < .55f)
                    Block(x, 8 + Range(14), z + 5.1f, 2, 23, 1, glow.Darkened(.7f), true);
            }
        }

        // The broken ring hangs behind the centre landing, above the steps.
        for (int i = 0; i < 5; i++)
            Block(0, -19, -38 + i * 3, 36 - i * 3, 26 - i * 2, 3.1f, wall);
        if (cavern)
        {
            for (int i = -4; i <= 4; i++)
                Shard(i * 4, 6, -37, 4.5f, 10 + Range(19), banner, true);
        }
        else
        {
            float shift = Range(.75f);
            Arc(0, 24, -33, 13, 18, 4, 20, edge, true, offset: shift);
            Arc(0, 24, -32.8f, 15, 16, 0, 20, bronze, true, offset: shift);
            Arc(0, 24, -32.7f, 11, 12, 0, 16, glow.Darkened(.23f), true, true, shift);
            Arc(0, 24, -33, 5, 7, 2, tomb ? 6 : 4, bronze, true);
            Arc(0, 24, -32, 1, 3, 0, 4, glow, true, true);
            Block(0, 14, -32, 1.3f, 20, 1, rim);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 6; i++)
            {
                float x = (29 + i * 25) * side;
                float z = -35 - x * .1f + Range(7);
                if (cavern)
                {
                    Shard(x, -19, z, 13, 62 + Range(55), wall, false);
                    Shard(x + 5, -19, z + 5, 4, 28 + Range(14), wall, true);
                    continue;
                }
                Block(x, -20, z, 13, 24, 14, basalt);
                Block(x, 4, z, 16, 3, 16, edge);
                Block(x, 7, z, 10, 74, 10, wall);
                Block(x, 8, z, 12, 1.5f, 12, bronze);
                Block(x, 10, z + 5, 6, 42, 1, basalt);
                Block(x, 30, z, 15, 2.4f, 15, bronze);
                Block(x, 33, z, 19, 4, 18, edge);
                if (i < 2 || tomb)
                {
                    float hem = 11 + Range(13);
                    Block(x, hem, z + 6.6f, 8, 31 - hem, .6f, banner);
                    Block(x, hem, z + 7, 8, 1, .2f, rim);
                    Block(x, hem + 3, z + 7, 2, 4, .2f, bronze);
                }
            }
            Threshold(side);
            Block(132 * side, -24, -17, 58, 49, 20, basalt);
            for (int i = 0; i < 12; i++)
                Shard((105 + Range(42)) * side, -15, Range(46) - 18, 8 + Range(6),
                    21 + Range(23), wall, cavern && i % 3 == 0);
        }

        // Bridge deck. The two inner rows leave a clean lane for feet and their shadows.
        Pave(0, 0, 132, 27, -1, 6, ink);
        for (int lane = -2; lane <= 2; lane++)
        {
            for (int i = -5; i <= 5; i++)
            {
                float x = i * 12;
                float z = lane * 5.4f;
                Pave(x, z, 11.77f, 5.2f, 0, 1.5f, tile.Darkened(Range(.18f)));
                if (Range(1) < .45f)
                    Pave(x + Range(7) - 3, z + Range(3) - 1, 1 + Range(3), .8f, .06f, .3f, edge);
            }
        }
        for (int side = -1; side <= 1; side += 2)
        {
            Pave(0, side * 12.8f, 132, .75f, .08f, 1, bronze);
            for (int i = -3; i <= 3; i++)
            {
                float x = i * 20;
                if ((Mathf.Abs(i) <= 1 && side < 0) || (i == -2 && side > 0)) continue;
                Pave(x, side * 14, 8, 4, .6f, 20, wall);
                Pave(x, side * 14, 5, 3, 4, 4, edge);
                Pave(x, side * 14, 6, 4, 5, 1, bronze);
            }
        }
        Pave(0, -16, 46, 5, 0, 7, basalt);
        Pave(-43, 14, 20, 3, 0, 7, basalt);

        // Foreground ruins frame the lower corners. Keep them well clear of the walking lane.
        for (int i = -4; i <= 4; i++)
        {
            float x = i * 31;
            float z = 46 - x * .1f;
            float high = Mathf.Abs(i) >= 4 ? 40 : 3 + Range(7);
            if (cavern) Shard(x, -19, z, 10, high + 21, basalt, false);
            else
            {
                Block(x, -20, z, 12, high + 20, 12, ink);
                Block(x, high, z, 15, 2, 15, basalt);
            }
        }
        stone.Index();
        stone.SetMaterial(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            EmissionEnabled = true, Emission = Colors.White, EmissionEnergyMultiplier = .18f,
            EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply,
        });
        var mesh = stone.Commit();
        light.Index();
        light.SetMaterial(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        });
        light.Commit(mesh);
        shell.AddChild(new MeshInstance3D
        {
            Name = "PassageStone",
            Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }
}
