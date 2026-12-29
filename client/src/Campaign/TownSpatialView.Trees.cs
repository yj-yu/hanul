using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Keep foliage tight to the upright figure. This is an opaque cutout, so
    // the original lit sprite, its feet and the paving behind it stay visible.
    private const string StreetTreeCut = """
        #ifdef STREET_VIEW
        if (!IN_SHADOW_PASS && street_cut(VERTEX, VIEW_MATRIX, FRAGCOORD.xy, vec2(1.85, 1.35))) discard;
        #endif
        """;

    private const string StreetBarkShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_toon, specular_disabled;
        uniform sampler2D bark : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform vec2 bark_scale;
        """ + "\n" + StreetSightShader + "\n" + """
        void fragment() {
            ALBEDO = texture(bark, UV * bark_scale).rgb;
            ROUGHNESS = 1.0;
        """ + "\n" + StreetTreeCut + "\n" + """
        }
        """;

    private readonly List<ShaderMaterial> _streetTrees = new();
    private bool RevealThroughTrees => !EstateView && !RoomView && PreviewSize == Vector2I.Zero
        && (_townGround is not null || _fieldRelief is not null);
    internal bool HasFieldCanopy => _streetTrees.Count != 0;
    private Shader? _streetBarkShader;
    private static readonly Dictionary<string, Shader> TreePrograms = new(StringComparer.Ordinal);

    private ShaderMaterial TreeMaterial(ref Shader? shader, string code)
    {
        // The cutout is dormant until this material receives street_hero.
        // Only the program is shared, never a tree's season or line of sight.
        if (shader is null)
        {
            string source = EstateView || RoomView || PreviewSize != Vector2I.Zero ? code : "#define STREET_VIEW\n" + code;
            if (!TreePrograms.TryGetValue(source, out shader))
                TreePrograms.Add(source, shader = new Shader { Code = source });
        }
        var material = new ShaderMaterial { Shader = shader };
        if (RevealThroughTrees)
        {
            _streetTrees.Add(material);
            if (_streetSight is { } sight) material.SetShaderParameter("street_hero", sight.Hero);
        }
        return material;
    }

    private Material? BranchMaterial(TreeBark kind)
    {
        var shared = TreeBarkMaterials.Of(kind);
        if (!RevealThroughTrees || shared is null) return shared;
        // The bark atlas is shared with battles. Keep the moving sight line local to this view.
        var material = TreeMaterial(ref _streetBarkShader, StreetBarkShader);
        material.SetShaderParameter("bark", shared.AlbedoTexture);
        material.SetShaderParameter("bark_scale", new Vector2(shared.Uv1Scale.X, shared.Uv1Scale.Y));
        return material;
    }

    private void AddBroadleafTrees(IEnumerable<(Vector2 Feet, float Height, uint Seed)> trees, Material bark, bool onField, Func<Vector2, float>? heightAt = null)
    {
        bool forest = onField && _fieldBiome == Terrain.Forest;
        var limbs = new List<Transform3D>();
        var shade = new List<Transform3D>();
        var sun = new List<Transform3D>();
        var warm = new List<Transform3D>();
        var sprays = new List<(Transform3D Placement, Color Variants)>();
        Texture2D? atlas = BroadleafAtlas();
        foreach ((Vector2 feet, float height, uint seed) in trees)
        {
            Vector3 root = onField ? GroundSpatial(feet, 0f) : Spatial(feet, heightAt?.Invoke(feet) ?? 0f);
            // A south approach shares the street tree without rotating it.
            // Select the same crown and branches on both sides of the gate.
            float turn = 0f;
            if (onField && _fieldSurvey is { } gate && gate.GroveSites.ContainsKey(seed))
                turn = gate.Inward.X * Mathf.Pi * .5f;
            else if (forest)
            {
                AddForestBroadleaf(root, height, seed, atlas is not null, Branch, shade, sun, warm, sprays);
                continue;
            }

            // A positive yaw moves +X towards -Z, opposite to the planar branch angles.
            float phase = seed % 93 * 0.073f - turn;
            Vector2 lean = Vector2.FromAngle(phase) * (height * (0.045f + seed % 5 * 0.013f));
            bool narrow = seed % 6 == 1;
            bool spreading = seed % 6 is 2 or 4;
            float forkHeight = narrow ? 0.64f : spreading ? 0.49f : 0.57f;
            Vector3 fork = root + new Vector3(lean.X, height * forkHeight, lean.Y);
            Vector3 bend = root + new Vector3(lean.X * 0.18f, height * 0.29f, lean.Y * 0.18f);
            Branch(root - Vector3.Up, bend, height * 0.103f);
            Branch(bend, fork, height * 0.079f);
            int branches = narrow ? 4 : 5;
            for (int i = 0; i < branches; i++)
            {
                float theta = phase + i * 2.40f;
                float rise = height * (0.70f + i % 3 * (narrow ? 0.105f : 0.073f));
                float reach = height * (narrow ? 0.19f : spreading ? 0.37f : 0.28f);
                Vector2 outward = Vector2.FromAngle(theta) * reach + lean;
                Vector3 tip = root + new Vector3(outward.X, rise, outward.Y);
                Branch(fork - Vector3.Up * (i % 3 * height * 0.042f), tip, height * 0.034f);
                if (atlas is not null)
                {
                    float yaw = theta + (i % 2 == 0 ? 0.65f : -0.58f);
                    float slope = (i & 1) == 0 ? 0.38f : -0.31f;
                    var spread = new Basis(Vector3.Up, yaw + 2f * turn) * new Basis(Vector3.Right, slope);
                    var transform = spread.ScaledLocal(new Vector3(height * (spreading ? 1.01f : 0.87f),
                        height * (narrow ? 0.67f : 0.62f), height * 0.67f));
                    Vector3 radial = new(Mathf.Cos(theta), 0f, Mathf.Sin(theta));
                    Vector3 pivot = tip + radial * height * 0.045f - Vector3.Up * height * 0.21f;
                    int tile = (int)((seed + (uint)i * 7) % 4);
                    sprays.Add((new Transform3D(transform, pivot),
                        new Color((tile + 0.25f) / 4f, seed % 11 == 0 ? 1f : 0f, (seed % 17) / 16f)));
                }
                for (int twig = 0; twig < 3; twig++)
                {
                    Vector2 spread = Vector2.FromAngle(theta + twig * 2.09f);
                    float extension = height * (0.082f + i % 3 * 0.023f);
                    float drop = spreading && twig == 0 && (i & 1) == 0 ? 0.12f : 0f;
                    Vector3 centre = tip + new Vector3(spread.X * extension, (twig - 1) * height * 0.068f - drop * height,
                        spread.Y * extension);
                    float radius = height * ((seed + (uint)(i * 13 + twig * 17)) % 9 * 0.006f + 0.158f);
                    List<Transform3D> band = seed % 11 == 0 ? warm : twig == 0 ? shade : sun;
                    if (atlas is not null)
                    {
                        radius *= twig == 0 ? 0.72f : 0.63f;
                    }
                    var crown = new Basis(Vector3.Up, theta + 2f * turn).ScaledLocal(new Vector3(radius * (spreading ? 1.72f : 1.37f),
                        radius * (narrow ? 1.66f : spreading ? 0.73f : 1.08f), radius * 1.36f));
                    band.Add(new Transform3D(crown, centre));
                    if (twig == 1 && i % 2 == 0)
                    {
                        shade.Add(new Transform3D(crown.ScaledLocal(new Vector3(0.48f, 1.08f, 0.55f)),
                            centre - Vector3.Up * (radius * 0.59f)));
                    }
                }
            }
        }
        if (limbs.Count == 0) return;
        // Each bend already starts a new limb. The straight taper between joints needs no extra rings.
        var branch = new CylinderMesh { Height = 1f, TopRadius = 0.28f, BottomRadius = 0.5f, RadialSegments = 6, Rings = 0,
            Material = BranchMaterial(TreeBark.Broadleaf) ?? bark };
        AddFieldSections(branch, limbs, splitDepth: true, splitAt: 128);
        AddCanopyBatches(Foliage("#3e5938", "#486042"), shade);
        AddCanopyBatches(Foliage(atlas is null ? "#6e8348" : "#5d7442", "#70854a"), sun);
        AddCanopyBatches(Foliage("#a36e39", "#96783f"), warm);
        if (atlas is not null && sprays.Count > 0)
        {
            AddFoliageSprays(atlas, sprays, seasonal: !onField, BroadleafSprayMesh, autumn: true);
        }

        void Branch(Vector3 from, Vector3 to, float width)
        {
            Vector3 direction = (to - from).Normalized();
            Vector3 reference = Mathf.Abs(direction.X) > 0.92f ? Vector3.Forward : Vector3.Right;
            Vector3 axis = direction.Cross(reference).Normalized();
            var basis = new Basis(direction.Cross(axis), direction, axis)
                .ScaledLocal(new Vector3(width, from.DistanceTo(to), width));
            limbs.Add(new Transform3D(basis, (from + to) * 0.5f));
        }

        Mesh Foliage(string hex, string forestHex)
        {
            Material material = FoliageMaterial(new Color(forest ? forestHex : hex), seasonal: !onField, autumn: true);
            return forest ? ForestCrownMesh(material) : CanopyVolume(material, underLeaves: atlas is not null);
        }
    }

    // Crowns have more triangles per instance than limbs. Allow for the leaf shader's wind bend.
    private void AddCanopyBatches(Mesh mesh, List<Transform3D> crowns)
    {
        // A side of the town can contain only a few trees yet span the whole street.
        if (crowns.Count >= 12 && (CullFieldGroves || (_townGround != null && _builtStreet == null)))
            AddStreetBatch(mesh, crowns, casts: true, wind: 4f);
        else
            AddFieldSections(mesh, crowns, boundsPadding: 4f, splitDepth: true, splitAt: 64);
    }
}
