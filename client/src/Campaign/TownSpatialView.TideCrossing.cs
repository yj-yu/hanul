using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // A shallow inlet cut across the lower path. UV.y runs from the coast (0)
    // to the old road (1). The foam travels over the bank, never over the sky
    // or the upper row of stones. The tide still advances in reduced motion.
    private const string TideInletShader = """
        shader_type spatial;
        render_mode cull_disabled, specular_disabled, depth_draw_never;
        uniform float tide;
        uniform float drift;
        uniform vec3 shallows : source_color = vec3(0.24, 0.63, 0.65);
        uniform vec3 sea : source_color = vec3(0.19, 0.43, 0.53);
        varying vec2 place;
        void vertex() {
            place = VERTEX.xz;
        }
        void fragment() {
            vec2 p = floor(place * 0.75) / 0.75;
            float surge = sin(p.x * 0.053 + p.y * 0.12 + drift * 0.7);
            float ripple = sin(p.x * 0.19 + p.y * 0.34 + drift * 1.6 + surge * 2.4);
            float curl = sin(p.x * 0.08 - p.y * 0.035 + drift) + ripple * 0.36;
            float glint = sin(p.x * 0.26 - p.y * 0.13 + curl * 0.9) * ripple;
            float tongue = smoothstep(0.79, 1.45, abs(UV.x));
            float edge = 1.23 * smoothstep(0.33, 0.74, tide) - tongue * 1.07;
            float depth = edge - UV.y + curl * 0.031;
            float fringe = 1.0 - smoothstep(0.014, 0.041, abs(depth));
            float breaker = 1.0 - smoothstep(0.0, 0.025, abs(depth - 0.105 - glint * 0.026));
            float foam = max(fringe, breaker * 0.65) * smoothstep(-0.75, 0.40, glint + curl * 0.39);
            float gleam = smoothstep(0.79, 0.99, glint) * smoothstep(-0.32, 0.94, surge);
            vec3 water = mix(shallows, sea, smoothstep(0.0, 0.89, depth));
            water *= 1.0 + 0.10 * curl + 0.28 * gleam;
            ALBEDO = mix(water, vec3(0.84, 0.94, 0.92), foam);
            ROUGHNESS = 0.56;
            ALPHA = smoothstep(-0.16, 0.10, UV.y) * (1.0 - smoothstep(1.08, 1.47, abs(UV.x)))
                * smoothstep(-0.073, 0.018, depth)
                * max(foam, mix(0.46, 0.86, smoothstep(0.0, 0.99, depth)));
        }
        """;

    private ShaderMaterial? _tideInlet;
    private int _inletLevel = -1;

    internal void UpdateTideCrossing(int tide)
    {
        if (_tideInlet is null || _inletLevel == tide) return;
        _inletLevel = tide;
        _tideInlet.SetShaderParameter("tide", tide * .001f);
        _tideInlet.SetShaderParameter("drift", GameOptions.LowGraphics || UiFx.Still ? 0f : tide * .018f);
    }

    internal void AddTideCrossing(Vector2[] dry, Vector2[] flats, Vector2 centre, Vector2 radii)
    {
        if (dry.Length < 2 || flats.Length != dry.Length) return;
        // All paths and props are children of the current field. Reuse only
        // the paint when PresentField removes the previous field's geometry.
        using var stones = FieldSurface();
        stones.SetSmoothGroup(uint.MaxValue);
        int last = dry.Length - 1;
        int first = Mathf.RoundToInt(last / 7f);
        for (int i = first; i < last; i++)
        {
            uint cut = TownGround.Hash(i, (int)dry[i].Y, 1073);
            Vector2 start = dry[i].Lerp(dry[i + 1], .036f);
            Vector2 end = dry[i].Lerp(dry[i + 1], .968f);
            float joint = (cut % 11 - 5f) * .49f;
            for (int side = -1; side <= 1; side += 2)
            {
                float width = 10f + (cut >> 4) % 7 * .32f;
                float lip = 1.1f + (cut >> 9) % 6 * .27f;
                Color slab = new Color("#94815e").Lerp(new Color("#626967"), (cut % 19) * .045f);
                Vector3 A(float across, float h) => GroundSpatial(start + Vector2.Down * across, h);
                Vector3 B(float across, float h) => GroundSpatial(end + Vector2.Down * across, h);
                Vector3 a = A(joint + side * .27f, .31f), b = B(joint + side * .27f, .31f);
                Vector3 c = A(side * width, .33f), d = B(side * width, .33f);
                Vector3 e = A(side * (width + 1.6f), lip), f = B(side * (width + 1.6f), lip);
                Vector3 g = A(side * (width + 3.2f), -.6f), h = B(side * (width + 3.2f), -.6f);
                // Salt bleaches the lip of each slab, but the outer face stays wet.
                Face(a, b, c, d, slab);
                Face(c, d, e, f, slab.Lightened(.17f));
                Face(e, f, g, h, slab.Darkened(.35f));
                void Face(Vector3 u, Vector3 v, Vector3 w, Vector3 x, Color paint)
                {
                    if (side > 0) ColoredQuad(stones, u, v, w, x, paint);
                    else ColoredQuad(stones, v, u, x, w, paint);
                }
                cut >>= 13;
            }
        }

        // The village binds a split red sash to the high-side rope at each end.
        int aPost = Mathf.RoundToInt(.245f * last), bPost = Mathf.RoundToInt(.83f * last);
        Vector3 previous = default;
        for (int i = aPost; i <= bPost; i++)
        {
            Vector3 foot = GroundSpatial(dry[i] + Vector2.Up * 15.5f);
            int section = (i - aPost) % 4;
            bool flag = i == aPost || i == bPost;
            if (section == 0 || flag)
            {
                float height = flag ? 24f : 10.8f;
                RackBox(stones, foot, new(4, 3, 4), new Color("#685749"));
                RackBox(stones, foot + Vector3.Up * (height * .5f), new(2.1f, height, 2.1f), new Color("#67392a"));
                RackBox(stones, foot + Vector3.Up * 9f, new(3.2f, 2, 3.2f), new Color("#f2c880"));
                if (flag)
                {
                    Color silk = new("#e54130"), gold = new("#ffc466");
                    RackBox(stones, foot + new Vector3(0, 24, 0), new(3, 2, 3), gold);
                    RackBox(stones, foot + new Vector3(6, 18, 0), new(12, 7, 2.8f), silk);
                    RackBox(stones, foot + new Vector3(5, 18, 0), new(3, 3, 3.1f), gold, .79f);
                    for (int side = -1; side <= 1; side += 2)
                        RackBox(stones, foot + new Vector3(14, 18 + side * 2.9f, 0),
                            new(6, 2.9f, 2.6f), silk, side * .24f);
                }
            }
            Vector3 knot = foot + Vector3.Up * (9f - (flag ? 0f : 2.6f * Mathf.Sin(section * Mathf.Pi / 4f)));
            if (i > aPost)
                ColoredQuad(stones, previous, knot, previous + Vector3.Up, knot + Vector3.Up, new Color("#cb9c5c"));
            previous = knot;
        }
        stones.GenerateNormals();
        AddFieldSurface(stones, RackMaterial(.07f));

        using var inlet = FieldSurface();
        const int rows = 14;
        for (int i = 0; i <= last; i++)
        {
            Vector2 road = flats[i];
            float dx = (road.X - centre.X) / radii.X;
            float coast = centre.Y - radii.Y * Mathf.Sqrt(Mathf.Max(0, 1 - dx * dx));
            float reach = Mathf.Max(1f, coast - road.Y);
            float edge = Mathf.Max(road.Y - 31f, dry[i].Y + 21f);
            // Translate the sampled fork (.39..81) into the wet stretch (.54..72).
            float along = (i / (float)last * .42f - .24f) / .09f;
            for (int row = 0; row <= rows; row++)
            {
                // Pin a row to the road and taper the last wave inland. Even on
                // the broadest beach the foam must recede before the mesh ends.
                float y = row <= 11 ? Mathf.Lerp(coast + 19f, road.Y, row / 11f)
                    : Mathf.Lerp(road.Y, edge, (row - 11) / 3f);
                float across = row <= 11 ? (coast - y) / reach : 1f + (row - 11) * .14f;
                inlet.SetUV(new Vector2(along, across));
                inlet.SetNormal(Vector3.Up);
                inlet.AddVertex(GroundSpatial(new Vector2(road.X, y), 1.04f));
                if (i == 0 || row == 0) continue;
                int n = i * (rows + 1) + row;
                inlet.AddIndex(n - rows - 2);
                inlet.AddIndex(n - rows - 1);
                inlet.AddIndex(n - 1);
                inlet.AddIndex(n - 1);
                inlet.AddIndex(n - rows - 1);
                inlet.AddIndex(n);
            }
        }
        _tideInlet ??= new ShaderMaterial { Shader = new Shader { Code = TideInletShader } };
        _inletLevel = -1;
        AddFieldSurface(inlet, _tideInlet);
    }
}
