using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float GatePoolRadius = 36f;
    private static readonly Color GatePoolTint = new(1f, 0.56f, 0.19f);
    private readonly List<Transform3D> _gateLights = new();
    private Node3D? _gateLightBatch;
    private Node3D? _gateLightGlow;
    private MultiMeshInstance3D? _gateStallHalos;
    private ArrayMesh? _gateLantern;
    private TriangleMesh? _gateLanternShape;
    private ForkRim? _gateLightRim;
    private StandardMaterial3D? _gateSilk;
    private ShaderMaterial? _gateDyes;
    private StandardMaterial3D? _gateHalo;
    private StandardMaterial3D? _gateSpill;
    private float _gateDusk = -1f;

    // Construction happens once, after the roads and their heights are known.
    // All posts in a field share the same frame, lantern paper and two light passes.
    internal void AddGateLight(Vector2 at, Vector2 toward, bool gate)
    {
        // A measured entrance has already placed its two piers' lights.
        // The original field list still owns the flat map and walking lanes.
        if (gate && SurveyedGate != null) return;
        if (!gate && SurveyedGate?.RoadLampSeats is { } seats && seats.TryGetValue(at, out var seat))
            at = seat;
        PlantGateLight(GroundSpatial(at), toward, gate);
    }

    private void PlantGateLight(Vector3 baseAt, Vector2 toward, bool gate)
    {
        var facing = new Basis(Vector3.Up, TravelYaw(toward));
        float scale = gate ? 1.18f : 1f;
        _gateLights.Add(new Transform3D(facing.ScaledLocal(Vector3.One * scale), baseAt));
    }

    // The measured route belongs to this visit. Keep these lamps out
    // of the permanent masonry so a direct map visit can omit them.
    internal void ShowGatePosts(GateSurvey? survey)
    {
        ResetGateLights();
        if (survey == null || _builtStreet is not { } street) return;
        var rim = _gateRim is { } bank && OnCurrentFork(survey) ? bank : new ForkRim(survey, street);
        _gateLightRim = rim;
        foreach (var (feet, inward, gate) in survey.GatePosts)
        {
            Vector2 half = new(5f, 5f / DepthScale);
            Rect2 shoe = new(feet - half, 2f * half);
            if (!rim.Clear(shoe) || street.Props.Any(prop => prop.IsCrop && shoe.Intersects(prop.Bed))) continue;
            float height = rim.Height(feet);
            // Stay on the near bank. Beyond it the field and town can have
            // entirely different slopes, even at corresponding coordinates.
            if (Mathf.Abs(height - Deck) > 3f || !Seated(shoe, height)) continue;
            PlantGateLight(Spatial(feet, height - Deck), inward, gate);
        }

        bool Seated(Rect2 shoe, float y)
        {
            for (int i = 0; i < 4; i++)
            {
                var corner = shoe.Position + new Vector2(i % 2, i / 2) * shoe.Size;
                if (Mathf.Abs(rim.Height(corner) - y) > .95f) return false;
            }
            return true;
        }
    }

    internal void ResetGateLights()
    {
        if (_gateLightBatch is { } batch && GodotObject.IsInstanceValid(batch) && !batch.IsQueuedForDeletion())
        {
            batch.GetParent()?.RemoveChild(batch);
            batch.QueueFree();
        }
        _roadLightView = null;
        _gateLightBatch = null;
        _gateLightGlow = null;
        _gateStallHalos = null;
        _gateFurniture = null;
        _gateFurnitureBoxes.Clear();
        _gateLightRim = null;
        _gateLights.Clear();
        _gateDusk = -1f;
    }

    // Test only the opaque model. The large additive pools must never
    // take a road click or hide a person from the street's pointer ray.
    internal bool HitsGateLight(FieldPickRay ray, float reach)
    {
        if (RoomView || _gateLantern == null || _gateLightBatch is not { } batch
            || !GodotObject.IsInstanceValid(batch) || !batch.IsVisibleInTree()) return false;
        var bounds = _gateLantern.GetAabb();
        var start = ray.Origin + ray.Direction * CameraNear;
        var end = ray.Origin + ray.Direction * reach;
        foreach (Transform3D post in _gateLights)
        {
            Transform3D local = post.AffineInverse();
            Vector3 a = local * start, b = local * end;
            if (!bounds.IntersectsSegment(a, b)) continue;
            _gateLanternShape ??= _gateLantern.GenerateTriangleMesh();
            using var hit = _gateLanternShape.IntersectSegment(a, b);
            if (hit.Count != 0) return true;
        }
        return false;
    }

    internal void SetGateLights(float night, float hour)
    {
        // Field stalls share the street's lamp material and clock without
        // starting a night market or creating any additional light sources.
        if (_gateStallHalos is { } halos)
        {
            bool lit = !GameOptions.LowGraphics && Daylight.IsNight(hour);
            if (halos.Visible != lit) halos.Visible = lit;
            if (lit && _lampStill != Ui.UiFx.Still)
            {
                _lampStill = Ui.UiFx.Still;
                _lampHalo!.SetShaderParameter("motion", Ui.UiFx.Still ? 0f : 1f);
            }
        }
        if (_gateLights.Count == 0) return;
        if (_gateLightBatch == null) BuildGateLights();
        night = Mathf.Clamp(night, 0f, 1f);
        if (_gateDusk == night) return;
        _gateDusk = night;
        if (_gateDyes is { } dyes)
        {
            dyes.SetShaderParameter("night", night);
        }
        else
        {
            _gateSilk!.EmissionEnergyMultiplier = 0.14f + 1.9f * night;
        }
        _gateLightGlow!.Visible = night > 0.01f;
        _gateHalo!.AlbedoColor = new Color(1f, 0.53f, 0.12f, 0.46f * night);
        _gateSpill!.AlbedoColor = new Color(GatePoolTint, 0.33f * night);
    }

    private void BuildGateLights()
    {
        _gateLightBatch = new Node3D { Name = "GateLanterns" };
        _fortifications.AddChild(_gateLightBatch);
        const string shader = "res://scenes/hd2d/way_lantern.gdshader";
        if (_gateLantern == null && ResourceLoader.Exists(shader)
            && PropMeshes.Journey("way-lantern") is { } lampMesh && GD.Load<Shader>(shader) is { } paint)
        {
            _gateLantern = lampMesh;
            _gateDyes = new ShaderMaterial { Shader = paint };
        }
        _gateLantern ??= MakeGateLantern(_gateSilk ??= RackMaterial(0.14f));
        var posts = AddFieldInstances(_gateLantern, _gateLights, _gateLightBatch);
        // Shared geometry, local material. The title may be finishing its crossing in another viewport.
        if (posts != null && _gateDyes != null)
        {
            posts.MaterialOverride = _gateDyes;
        }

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
            GroundPool(post.Origin, GatePoolRadius * post.Basis.Y.Length());
        }
        AddFieldInstances(_contactMesh, bases, _gateLightBatch, castShadows: false);
        var bloom = new QuadMesh { Size = Vector2.One * 37f, Material = _gateHalo };
        AddFieldInstances(bloom, centres, _gateLightGlow, castShadows: false)!.ExtraCullMargin = 18f;
        AddFieldSurface(pools, _gateSpill, _gateLightGlow);

        // Drape the footprint over sloping ground instead of drawing a horizontal
        // plane through the hill. Use the same height samples as the character.
        void GroundPool(Vector3 origin, float radius)
        {
            var rim = _gateLightRim;
            if (rim != null && origin.Y == 0f && _builtStreet is { } street)
            {
                // A flat plinth usually needs one quad, unless the glow
                // reaches the slope beyond the level shoulder of the road.
                float edge = origin.X < radius ? origin.X - radius : origin.X + radius;
                if ((edge >= 0f && edge <= street.Plan.Width * street.Tile)
                    || Mathf.Abs(rim.Height(new Vector2(edge, origin.Z / DepthScale)) - Deck) < .05f)
                    rim = null;
            }
            int n = _fieldRelief == null && rim == null ? 1 : 6;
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
                Vector2 at = new(p.X, p.Y / DepthScale);
                pools.AddVertex(rim == null ? GroundSpatial(at, lift) : Spatial(at, rim.Height(at) - Deck + lift));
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
