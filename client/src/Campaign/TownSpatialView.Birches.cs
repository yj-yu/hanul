using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal const string BirchBarkShader = """
        shader_type spatial;
        render_mode diffuse_toon, specular_disabled;

        void fragment() {
            vec2 p = UV;
            float row = floor(p.y * 13.0);
            float offset = fract(sin(row * 38.13) * 7107.2);
            float turn = abs(fract(p.x * 2.0 + offset) - 0.5);
            float scar = (1.0 - smoothstep(0.09, 0.22, turn));
            float band = abs(fract(p.y * 13.0) - 0.5);
            float aa = min(fwidth(p.y) * 13.0, 0.25);
            float ink = scar * (1.0 - smoothstep(0.045, 0.075 + aa, band)) * (1.0 - aa * 2.0);
            float bark = 0.92 + 0.08 * sin(p.x * 24.0 + p.y * 2.8);
            ALBEDO = mix(vec3(0.61, 0.59, 0.50) * bark, vec3(0.17, 0.151, 0.13), ink * 0.78);
            ROUGHNESS = 1.0;
        }
        """;

    private Material? _birchBark;

    internal static Material BirchBark() => (Material?)TreeBarkMaterials.Of(TreeBark.Birch)
        ?? new ShaderMaterial { Shader = new Shader { Code = BirchBarkShader } };

    private void AddFieldBirches(List<(Vector2 Feet, float Height, uint Seed)> trees)
    {
        if (trees.Count == 0)
        {
            return;
        }

        Texture2D? atlas = BroadleafAtlas();
        var wood = new List<Transform3D>();
        var shade = new List<Transform3D>();
        var leaves = new List<(Transform3D Placement, Color Variants)>();
        foreach ((Vector2 feet, float height, uint seed) in trees)
        {
            Vector3 root = GroundSpatial(feet) - Vector3.Up * 0.84f;
            float angle = seed % 77 * 0.0815f;
            Vector3 tilt = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            tilt *= height * (0.082f + seed % 9 * 0.0065f);
            Vector3 step = root + Vector3.Up * height * 0.40f + tilt * 0.23f;
            Vector3 bend = root + Vector3.Up * height * 0.74f + tilt * 0.66f;
            Vector3 top = root + Vector3.Up * height * 1.04f + tilt;
            Branch(root, step, height * 0.076f);
            Branch(step, bend, height * 0.056f);
            Branch(bend, top, height * 0.039f);

            for (int tier = 0; tier < 5; tier++)
            {
                float turn = angle + tier * 2.39996f;
                var radial = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
                float clock = tier / 4f;
                float reach = height * Mathf.Lerp(0.27f, 0.14f, clock);
                Vector3 stem = step.Lerp(bend, clock);
                Vector3 fork = stem + radial * reach * 0.54f + Vector3.Up * height * 0.102f;
                Vector3 tip = stem + radial * reach + Vector3.Up * height * Mathf.Lerp(0.20f, 0.27f, clock);
                Branch(stem, fork, height * 0.031f);
                Branch(fork, tip, height * 0.018f);
                AddLeaves(tip, turn, height * Mathf.Lerp(0.60f, 0.46f, clock), seed + (uint)tier);
            }
            AddLeaves(top, angle + 2.4f, height * 0.44f, seed + 9);
        }

        _birchBark ??= BirchBark();
        AddGroveInstances(new CylinderMesh
        {
            Height = 1f, TopRadius = 0.28f, BottomRadius = 0.5f, RadialSegments = 7, Rings = 0, Material = _birchBark,
        }, wood);
        AddGroveInstances(CanopyVolume(FoliageMaterial(new Color("#59743d"), seasonal: false, autumn: true)), shade, wind: 4f);
        if (atlas is not null)
        {
            AddFoliageSprays(atlas, leaves, seasonal: false, BroadleafSprayMesh, autumn: true);
        }

        void Branch(Vector3 a, Vector3 b, float width)
        {
            Vector3 along = (b - a).Normalized();
            Vector3 side = along.Cross(Vector3.Right).Normalized();
            var axes = new Basis(along.Cross(side), along, side);
            wood.Add(new Transform3D(axes.ScaledLocal(new Vector3(width, a.DistanceTo(b), width)), (a + b) * 0.5f));
        }

        void AddLeaves(Vector3 tip, float turn, float space, uint variant)
        {
            var yaw = new Basis(Vector3.Up, turn);
            float mass = atlas is null ? 0.64f : 0.35f;
            shade.Add(new Transform3D(yaw.ScaledLocal(new Vector3(space * mass, space * 0.50f, space * mass)),
                tip - Vector3.Up * space * 0.06f));
            if (atlas is null)
            {
                return;
            }

            for (int face = 0; face < 2; face++)
            {
                var basis = new Basis(Vector3.Up, turn + face * 1.44f)
                    * new Basis(Vector3.Right, face == 0 ? 0.35f : -0.28f);
                var size = new Vector3(space * 0.72f, space * 0.74f, space);
                int tile = (int)((variant + (uint)face * 3) % 4);
                leaves.Add((new Transform3D(basis.ScaledLocal(size), tip - Vector3.Up * space * 0.40f),
                    new Color((tile + 0.25f) / 4f, 0f, 0.45f + variant % 9 * 0.06f)));
            }
        }
    }
}
