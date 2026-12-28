using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string DoorClothShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_toon, specular_disabled;

        uniform vec4 pigment : source_color;
        uniform vec4 stencil : source_color;

        float ring(vec2 point, float radius, float width) {
            float rim = abs(length(point) - radius);
            return 1.0 - smoothstep(width, width + max(0.008, fwidth(rim) * 0.58), rim);
        }

        void fragment() {
            vec2 panel = vec2(fract(UV.x * 3.0), UV.y);
            float folds = 0.9 + 0.08 * sin(panel.x * 13.0 + panel.y) + 0.02 * sin(panel.x * 32.0);
            float thread = max(fwidth(panel.x) * 32.0, fwidth(panel.y) * 28.0);
            float weave = sin(panel.x * 201.06) * sin(panel.y * 175.93)
                * (1.0 - smoothstep(0.25, 0.9, thread));
            float hem = smoothstep(0.87, 0.90, panel.y) * (1.0 - smoothstep(0.945, 0.965, panel.y));
            float seam = 1.0 - smoothstep(0.018, 0.06, min(panel.x, 1.0 - panel.x));
            vec2 centre = (panel - vec2(0.5, 0.46)) * vec2(1.0, 1.26);
            float seal = max(ring(centre, 0.20, 0.018),
                max(ring(centre - vec2(0.057, 0.0), 0.088, 0.015), ring(centre + vec2(0.057, 0.0), 0.088, 0.015)));
            float ink = max(seal, hem * 0.60) * 0.79;
            ALBEDO = mix(pigment.rgb * (folds + weave * 0.045 - seam * 0.16), stencil.rgb, ink);
            ROUGHNESS = 1.0;
        }
        """;

    private ArrayMesh? _amanagiIndigoCloth;
    private ArrayMesh? _amanagiTeaCloth;

    /// <summary>The spatial facades carry the same split-cloth silhouette as the painted Amanagi storefronts.</summary>
    private void AddAmanagiDoorCloth(IReadOnlyList<Building> buildings, bool street)
    {
        var indigo = new List<Transform3D>();
        var tea = new List<Transform3D>();
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = buildings[i];
            if (building.Shape is not (StructureShape.Market or StructureShape.Tavern or StructureShape.Shop))
            {
                continue;
            }
            Vector2 facing = building.Facing switch
            {
                Facing.North => Vector2.Up,
                Facing.East => Vector2.Right,
                Facing.West => Vector2.Left,
                _ => Vector2.Down,
            };
            Rect2 lot = building.Bounds;
            bool market = building.Shape == StructureShape.Market;
            float span = facing.X == 0f ? lot.Size.X : lot.Size.Y * DepthScale;
            Vector2 centre = lot.GetCenter() + facing * lot.Size * (market ? new Vector2(0.51f, 0.52f) : new Vector2(0.375f, 0.354f));
            if (!market)
            {
                centre += facing * 1.8f;
            }

            float width = market ? Mathf.Min(43f, span * 0.65f) : building.Shape == StructureShape.Tavern ? 16f : 12.5f;
            float height = market ? 9f : building.Shape == StructureShape.Tavern ? 7.4f : 6.4f;
            float rail = market ? building.Eave + 1f : 15.7f;
            var basis = new Basis(Vector3.Up, Mathf.Atan2(facing.X, facing.Y)).ScaledLocal(new Vector3(width, height, 1f));
            List<Transform3D> cloth = building.Shape == StructureShape.Tavern ? tea : indigo;
            cloth.Add(new Transform3D(basis, BuildingAnchor(street ? i : -1, Spatial(centre, rail))));
        }

        if (indigo.Count > 0 && AddFieldInstances(_amanagiIndigoCloth ??= DoorCloth(new Color("#385780"), new Color("#ead7a4")),
            indigo, _fortifications, castShadows: false) is { } blue)
        {
            blue.Name = "AmanagiIndigoDoorCloth";
        }
        if (tea.Count > 0 && AddFieldInstances(_amanagiTeaCloth ??= DoorCloth(new Color("#a95434"), new Color("#f5c991")),
            tea, _fortifications, castShadows: false) is { } warm)
        {
            warm.Name = "AmanagiTeaDoorCloth";
        }
    }

    private static ArrayMesh DoorCloth(Color pigment, Color stencil)
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = DoorClothShader } };
        material.SetShaderParameter("pigment", pigment);
        material.SetShaderParameter("stencil", stencil);
        var mesh = FieldSurface();
        const int columns = 7;
        const int rows = 4;
        for (int panel = 0; panel < 3; panel++)
        {
            for (int x = 0; x < columns; x++)
            {
                for (int y = 0; y < rows; y++)
                {
                    float u0 = x / (float)columns;
                    float u1 = (x + 1f) / columns;
                    float v0 = y / (float)rows;
                    float v1 = (y + 1f) / rows;
                    Vertex(panel, u0, v0);
                    Vertex(panel, u0, v1);
                    Vertex(panel, u1, v0);
                    Vertex(panel, u1, v0);
                    Vertex(panel, u0, v1);
                    Vertex(panel, u1, v1);
                }
            }
        }
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, material);

        void Vertex(int panel, float u, float v)
        {
            float gap = (0.011f + 0.012f * v) * Mathf.Lerp(1f, -1f, u);
            float panelX = (panel + u) / 3f - 0.5f + gap;
            float edge = Mathf.Sin(u * Mathf.Pi);
            float hem = (0.052f * edge + 0.022f * Mathf.Cos(panel * 2.3f + u * 6.6f)) * v * v;
            float fold = Mathf.Sin(u * 13.9f + panel * 1.84f) * (0.12f + 0.26f * v);
            mesh.SetUV(new Vector2((panel + Mathf.Lerp(0.005f, 0.995f, u)) / 3f, v));
            mesh.AddVertex(new Vector3(panelX, -v + hem, fold));
        }
    }
}
