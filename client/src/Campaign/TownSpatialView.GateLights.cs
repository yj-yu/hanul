using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly List<Transform3D> _gateLights = new();
    private Node3D? _gateLightBatch;
    private Node3D? _gateLightGlow;
    private ArrayMesh? _gateLantern;
    private StandardMaterial3D? _gateSilk;
    private StandardMaterial3D? _gateHalo;
    private StandardMaterial3D? _gateSpill;
    private float _gateDusk = -1f;

    // Construction happens once, after the roads and their heights are known.
    // All posts in a field share the same frame, lantern paper and two light passes.
    internal void AddGateLight(Vector2 at, Vector2 toward, bool gate)
    {
        var facing = new Basis(Vector3.Up, TravelYaw(toward));
        float scale = gate ? 1.18f : 1f;
        _gateLights.Add(new Transform3D(facing.ScaledLocal(Vector3.One * scale), GroundSpatial(at)));
    }

    internal void ResetGateLights()
    {
        if (_gateLightBatch is { } batch && GodotObject.IsInstanceValid(batch) && !batch.IsQueuedForDeletion())
        {
            batch.GetParent()?.RemoveChild(batch);
            batch.QueueFree();
        }
        _gateLightBatch = null;
        _gateLightGlow = null;
        _gateLights.Clear();
        _gateDusk = -1f;
    }

    internal void SetGateLights(float night)
    {
        if (_gateLights.Count == 0) return;
        if (_gateLightBatch == null) BuildGateLights();
        night = Mathf.Clamp(night, 0f, 1f);
        if (_gateDusk == night) return;
        _gateDusk = night;
        _gateSilk!.EmissionEnergyMultiplier = 0.14f + 1.9f * night;
        _gateLightGlow!.Visible = night > 0.01f;
        _gateHalo!.AlbedoColor = new Color(1f, 0.53f, 0.12f, 0.46f * night);
        _gateSpill!.AlbedoColor = new Color(1f, 0.56f, 0.19f, 0.33f * night);
    }

    private void BuildGateLights()
    {
        _gateLightBatch = new Node3D { Name = "GateLanterns" };
        _fortifications.AddChild(_gateLightBatch);
        _gateSilk ??= RackMaterial(0.14f);
        _gateLantern ??= MakeGateLantern(_gateSilk);
        AddFieldInstances(_gateLantern, _gateLights, _gateLightBatch);

        // The glow stays behind intervening geometry. No extra lights or shadow
        // maps are needed, so the low-graphics path retains both the lamp and pool.
        _gateLightGlow = new Node3D { Name = "Lamplight" };
        _gateLightBatch.AddChild(_gateLightGlow);
        _gateHalo ??= GlowMaterial(BaseMaterial3D.BillboardModeEnum.Enabled);
        _gateSpill ??= GlowMaterial(BaseMaterial3D.BillboardModeEnum.Disabled);
        var centres = new List<Transform3D>(_gateLights.Count);
        var bases = new List<Transform3D>(_gateLights.Count);
        using var pools = FieldSurface();
        foreach (Transform3D post in _gateLights)
        {
            centres.Add(new Transform3D(Basis.Identity, post.Origin + post.Basis.Y * 16f));
            bases.Add(new Transform3D(Basis.Identity, post.Origin + Vector3.Up * 0.43f));
            GroundPool(post.Origin, 36f * post.Basis.Y.Length());
        }
        AddFieldInstances(_contactMesh, bases, _gateLightBatch, castShadows: false);
        var bloom = new QuadMesh { Size = Vector2.One * 37f, Material = _gateHalo };
        AddFieldInstances(bloom, centres, _gateLightGlow, castShadows: false)!.ExtraCullMargin = 18f;
        AddFieldSurface(pools, _gateSpill, _gateLightGlow);

        // Drape the footprint over sloping ground instead of drawing a horizontal
        // plane through the hill. Use the same height samples as the character.
        void GroundPool(Vector3 origin, float radius)
        {
            int n = _fieldRelief == null ? 1 : 6;
            // Above the 0.86-unit road crown, plus the mountain trail's clearance.
            float lift = _fieldRelief is { MountainPass: true } ? 1.85f : 1.05f;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
            {
                Vertex(col, row);
                Vertex(col + 1, row);
                Vertex(col, row + 1);
                Vertex(col, row + 1);
                Vertex(col + 1, row);
                Vertex(col + 1, row + 1);
            }
            void Vertex(int x, int y)
            {
                Vector2 uv = new Vector2(x, y) / n;
                Vector2 p = new Vector2(origin.X, origin.Z) + (uv * 2f - Vector2.One) * radius;
                pools.SetUV(uv);
                pools.AddVertex(GroundSpatial(new Vector2(p.X, p.Y / DepthScale), lift));
            }
        }

        static StandardMaterial3D GlowMaterial(BaseMaterial3D.BillboardModeEnum billboard) => new()
        {
            AlbedoTexture = WorldLight.Glow,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            BillboardMode = billboard,
        };
    }

    private static ArrayMesh MakeGateLantern(Material silk)
    {
        using var frame = FieldSurface();
        Color ink = new("#342431"), cedar = new("#874733"), red = new("#c73421");
        Color jade = new("#23605b"), highlight = new("#438575"), gold = new("#f2b349");
        void Block(float y, float size, float height, Color tint) =>
            RackBox(frame, new(0f, y, 0f), new(size, height, size), tint);

        Block(0.5f, 6.5f, 3.1f, new("#655548"));
        Block(2.4f, 5.4f, 1.3f, new("#ad9272"));
        Block(6.9f, 2.6f, 8.3f, cedar);
        Block(4.1f, 3.1f, 1.1f, ink);
        Block(9.8f, 3.6f, 1.4f, red);
        Block(11.4f, 7.4f, 1.9f, ink);
        Block(12.6f, 7.1f, 1f, red);
        Block(19.5f, 7.1f, 1f, red);
        Block(20.5f, 8.6f, 1.4f, cedar);
        // Four dark ribs keep the lit silk legible from all camera angles.
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            RackBox(frame, new(x * 3f, 16f, z * 3f), new(1.05f, 6.4f, 1.05f), ink);
            RackBox(frame, new(x * 5.1f, 22.7f, z * 5.1f), new(2f, 1.5f, 2f), highlight);
        }
        Block(21.6f, 11.6f, 1.35f, jade);
        Block(22.9f, 8f, 1.45f, highlight);
        Block(24.1f, 5.6f, 1.35f, jade);
        Block(25.3f, 3.3f, 1.2f, ink);
        Block(26.6f, 1.9f, 1.7f, gold);

        // The stepped gilt point faces the gate in world space, including on turns.
        RackBox(frame, new(2f, 10.6f, 0f), new(12f, 2.2f, 3.7f), cedar);
        RackBox(frame, new(6.5f, 10.6f, 0f), new(2.4f, 5.4f, 6.3f), gold);
        RackBox(frame, new(8.6f, 10.6f, 0f), new(2f, 3.6f, 4.4f), gold);
        RackBox(frame, new(10.4f, 10.6f, 0f), new(1.7f, 1.9f, 2.2f), gold);
        frame.GenerateNormals();
        ArrayMesh mesh = FinishFieldSurface(frame, RackMaterial(0.14f));
        using var paper = FieldSurface();
        RackBox(paper, new(0, 16f, 0), new(5.9f, 6.2f, 5.9f), new("#ff6426"));
        RackBox(paper, new(0, 16f, 0), new(6.15f, 3.5f, 6.15f), new("#ffb23b"));
        paper.GenerateNormals();
        paper.SetMaterial(silk);
        paper.Commit(mesh);
        return mesh;
    }
}
