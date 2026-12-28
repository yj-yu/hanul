using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private sealed record FireVisual(Vector2 Feet, Node3D Root, Node3D Flame, OmniLight3D Glow,
        StandardMaterial3D Spill, StandardMaterial3D Halo, MeshInstance3D[] Smoke);

    private Node3D? _wayCamp;
    private FireVisual? _wayCampFire;
    private FireVisual? _trailFire;
    private MeshInstance3D? _roadBedding;

    internal void SetWayCamp(Vector2? feet, float time, float hour)
    {
        if (feet is not { } at)
        {
            if (AttachedToField(_wayCamp))
            {
                _wayCamp!.Hide();
            }
            return;
        }

        if (!AttachedToField(_wayCamp))
        {
            _wayCamp = new Node3D { Position = GroundSpatial(at) };
            _fortifications.AddChild(_wayCamp);
            Vector3 centre = _wayCamp.Position;
            AddCampGround(_wayCamp, at + new Vector2(3f, 6f));
            Material hide = FieldMaterial(new Color("#a79269"));
            Material warm = FieldMaterial(new Color("#897451"));
            Material timber = TravelTimber();
            Material lining = FieldMaterial(new Color("#433729"));
            BuildTent(_wayCamp, GroundSpatial(at + new Vector2(-18f, -4f)) - centre, 14f, 22f, 25f, 0.32f, hide, timber, lining);
            BuildTent(_wayCamp, GroundSpatial(at + new Vector2(27f, 3f)) - centre, 12f, 19f, 22.5f, -0.32f, warm, timber, lining);
            _wayCampFire = BuildFire(_wayCamp, at + new Vector2(10f, 20f), centre);
        }
        _wayCamp!.Show();
        AnimateFire(_wayCampFire!, time, hour);
    }

    internal void SetTrailFire(Vector2? feet, float time, float hour)
    {
        if (feet is not { } at)
        {
            if (_trailFire is { } previous && AttachedToField(previous.Root))
            {
                previous.Root.Hide();
            }
            return;
        }

        // The light patch is cut to this particular stretch of ground.
        if (_trailFire is { } fire && AttachedToField(fire.Root) && fire.Feet != at)
        {
            _fortifications.RemoveChild(fire.Root);
            fire.Root.QueueFree();
            _trailFire = null;
        }
        if (_trailFire is null || !AttachedToField(_trailFire.Root))
            _trailFire = BuildFire(_fortifications, at);
        _trailFire.Root.Show();
        AnimateFire(_trailFire, time, hour);
    }

    internal void SetRoadBedding(Vector2? feet)
    {
        if (feet is not { } at)
        {
            if (AttachedToField(_roadBedding))
            {
                _roadBedding!.Hide();
            }
            return;
        }
        if (!AttachedToField(_roadBedding))
        {
            const string path = "res://assets/town/outdoors/trail-bedding.glb";
            var mesh = LoadFixtureMesh(path);
            if (mesh?.SurfaceGetMaterial(0) is BaseMaterial3D cloth)
            {
                cloth.VertexColorUseAsAlbedo = true;
            }
            _roadBedding = new MeshInstance3D { Name = "RoadsideBedding", Mesh = mesh };
            _roadBedding.AddChild(new MeshInstance3D { Mesh = SleepingTraveller(), Name = "Traveller" });
            _fortifications.AddChild(_roadBedding);
        }
        Vector3 along = (GroundSpatial(at + Vector2.Right * 8f) - GroundSpatial(at - Vector2.Right * 8f)).Normalized();
        Vector3 across = GroundSpatial(at + Vector2.Down * 4f) - GroundSpatial(at - Vector2.Down * 4f);
        Vector3 up = across.Cross(along).Normalized();
        _roadBedding!.Transform = new Transform3D(new Basis(along, up, along.Cross(up)), GroundSpatial(at, .22f));
        _roadBedding.Show();
    }

    // One mesh per field, sharing the straw mat with the rolled pack. Keep
    // the face turned toward the edge of the quilt as the camera orbits.
    private static ArrayMesh SleepingTraveller()
    {
        using var body = FieldSurface();
        var cloth = FieldMaterial(Colors.White);
        cloth.VertexColorUseAsAlbedo = true;
        body.SetMaterial(cloth);
        Block(-5.9f, .85f, 1.5f, 5.5f, 1.3f, 5.7f, "#ecc08a"); // pillow
        Block(-6.3f, 3f, 1.15f, 5f, 4.2f, 4.6f, "#251e32");
        Block(-8.8f, 3.2f, 1.1f, 1.6f, 2.4f, 2.6f, "#37283c");
        Block(-5.3f, 3f, 2.8f, 3.9f, 3.5f, 2.7f, "#e8a173");
        Block(-6.1f, 4.67f, 2.6f, 4.5f, .8f, 2.7f, "#37283c");
        Block(-7.1f, 3.9f, 3.8f, 1.2f, 1.5f, .9f, "#38273c");
        Block(-5.3f, 3.46f, 4.19f, 1.46f, .44f, .32f, "#432034"); // closed eye
        Block(-4.8f, 1.48f, 4.1f, 2.5f, 1.1f, 1.2f, "#ffc08b");
        Block(.9f, 1.77f, 1.76f, 8.9f, 2.8f, 5.4f, "#7d3447");
        Block(.7f, 3.28f, 1.65f, 8.3f, 1.72f, 4.2f, "#b85049");
        Block(-.2f, 4.16f, 1.65f, 6f, .73f, 2.62f, "#db7558");
        Block(-2.65f, 2.75f, 1.74f, 1.15f, 4.1f, 5.62f, "#efb366");
        Block(2.1f, 2.52f, 1.7f, .63f, 4.23f, 5.55f, "#de9356");
        Block(5.4f, 1.55f, 1.8f, 3.5f, 2.1f, 3.85f, "#553545");
        return body.Commit();

        void Block(float x, float y, float z, float w, float h, float d, string hex)
        {
            var p = new Vector3(x, y, z);
            Vector3 a = Vector3.Right * (.5f * w), b = Vector3.Up * (.5f * h), c = Vector3.Back * (.5f * d);
            var color = new Color(hex);
            Face(b, a, c);
            Face(a, c, b);
            Face(-a, b, c);
            Face(c, b, a);
            Face(-c, a, b);
            void Face(Vector3 n, Vector3 u, Vector3 v)
            {
                Vector3 mid = p + n;
                body.SetColor(color);
                body.SetNormal(n.Normalized());
                body.AddVertex(mid - u - v);
                body.AddVertex(mid + u - v);
                body.AddVertex(mid + u + v);
                body.AddVertex(mid - u - v);
                body.AddVertex(mid + u + v);
                body.AddVertex(mid - u + v);
            }
        }
    }

    private bool AttachedToField(Node3D? node) =>
        node is not null && GodotObject.IsInstanceValid(node) && node.GetParent() == _fortifications;

    private void AddCampGround(Node3D camp, Vector2 at)
    {
        var ground = FieldSurface();
        Vector3 origin = camp.Position;
        const int sides = 32;
        for (int i = 0; i < sides; i++)
        {
            GroundVertex(at, Colors.White);
            Vertex(i);
            Vertex(i + 1);
        }
        AddFieldSurface(ground, RoadMaterial("#65523a", TerrainMaterial.PackedEarth, 0.51f, feathered: true), camp);

        void Vertex(int corner)
        {
            float a = corner * Mathf.Tau / sides;
            float edge = 0.94f + 0.095f * Mathf.Sin(a * 5f) + 0.055f * Mathf.Cos(a * 8f);
            Vector2 foot = at + Vector2.FromAngle(a) * new Vector2(50f, 25f) * edge;
            GroundVertex(foot, Colors.Black);
        }

        void GroundVertex(Vector2 foot, Color cover)
        {
            ground.SetColor(cover);
            ground.SetNormal(Vector3.Up);
            ground.SetUV(foot);
            Vector3 position = Spatial(foot, 0.18f + (_fieldRelief?.Height(foot) ?? 0f));
            ground.AddVertex(position - origin);
        }
    }

    private static void BuildTent(Node3D parent, Vector3 at, float width, float height, float depth, float yaw,
        Material cloth, Material timber, Material lining)
    {
        var tent = new Node3D { Position = at, Rotation = Vector3.Up * yaw };
        parent.AddChild(tent);
        float back = -depth * 0.5f;
        float front = depth * 0.5f;
        var cover = FieldSurface();
        cover.SetMaterial(cloth);
        var stitching = FieldSurface();
        stitching.SetMaterial(timber);
        for (int side = -1; side <= 1; side += 2)
        {
            for (int strip = 0; strip < 4; strip++)
            {
                float limb = Mathf.Lerp(back, front, strip / 4f);
                float next = Mathf.Lerp(back, front, (strip + 1) / 4f);
                float sag = strip is 1 or 2 ? 0.6f : 0f;
                float nextSag = strip is 0 or 1 ? 0.6f : 0f;
                AddQuad(cover, new Vector3(width * side, 0.4f, limb), new Vector3(width * side, 0.4f, next),
                    new Vector3(0f, height - sag, limb), new Vector3(0f, height - nextSag, next), flip: side > 0);
            }
            // Follow each canopy slope with two thin ties over the cloth.
            foreach (float fraction in new[] { 0.26f, 0.73f })
            {
                float z = Mathf.Lerp(back, front, fraction);
                AddQuad(stitching, new Vector3(width * side, 0.52f, z), new Vector3(width * side, 0.52f, z + 0.53f),
                    new Vector3(0f, height + 0.13f, z), new Vector3(0f, height + 0.13f, z + 0.53f), flip: side > 0);
            }
            // The gap in the front panels stays open beneath the ridge.
            AddQuad(cover, new Vector3(width * side, 0.35f, front), new Vector3(3.1f * side, 0.35f, front + 0.15f),
                new Vector3(0f, height, front), new Vector3(0f, height * 0.62f, front + 0.26f), flip: side < 0);
            AddPiece(tent, new Vector3(width * side, 0.48f, 0f), new Vector3(0.8f, 0.55f, depth + 0.6f), timber);
            for (int stake = -1; stake <= 1; stake += 2)
            {
                AddPiece(tent, new Vector3(side * (width + 1.9f), 0.74f, stake * (front - 1.2f)),
                    new Vector3(0.72f, 2.1f, 0.83f), timber, side * 0.19f);
            }
        }
        cover.GenerateNormals();
        tent.AddChild(new MeshInstance3D { Mesh = cover.Commit() });
        stitching.GenerateNormals();
        tent.AddChild(new MeshInstance3D { Mesh = stitching.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var dark = FieldSurface();
        dark.SetMaterial(lining);
        dark.AddVertex(new Vector3(-width, 0.2f, back));
        dark.AddVertex(new Vector3(width, 0.2f, back));
        dark.AddVertex(new Vector3(0f, height - 0.1f, back));
        dark.GenerateNormals();
        tent.AddChild(new MeshInstance3D { Mesh = dark.Commit() });
        AddPiece(tent, new Vector3(0f, height - 0.5f, -0.15f), new Vector3(0.98f, 1.1f, depth + 2.2f), timber);
        AddPiece(tent, new Vector3(0f, height * 0.47f, front - 0.6f), new Vector3(0.85f, height, 0.88f), timber);
    }

    private FireVisual BuildFire(Node3D parent, Vector2 at, Vector3 parentOrigin = default)
    {
        Vector3 centre = GroundSpatial(at);
        var fire = new Node3D { Position = centre - parentOrigin };
        parent.AddChild(fire);
        using var fuel = FieldSurface();
        var stones = new List<Transform3D>();
        const int count = 11;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.Tau / count;
            Vector3 stone = Rim(angle, .48f + i % 3 * .17f);
            stones.Add(new Transform3D(new Basis(Vector3.Up, -angle).ScaledLocal(new Vector3(2.6f, 2.1f, 3.25f)), stone));
            fuel.SetColor(new Color(i % 3 == 0 ? "#856452" : "#5d4940"));
            fuel.AddVertex(Vector3.Up * .43f);
            fuel.AddVertex(Rim(angle, .34f));
            fuel.AddVertex(Rim(angle + Mathf.Tau / count, .34f));
        }
        AddFieldInstances(FieldOrb("#95806d"), stones, fire, castShadows: false);
        // Two charred lengths support the fresh split log. Leave the cut ends
        // outside the flames so the wood reads from either side of the road.
        Color bark = new("#512c22"), cut = new("#d48649");
        for (int side = -1; side <= 1; side += 2)
        {
            RackBox(fuel, new(0, 1f, side * 1.75f), new(8.6f, 1.4f, 1.55f), bark);
            for (int end = -1; end <= 1; end += 2)
                RackBox(fuel, new(end * 4.3f, 1f, side * 1.75f), new(.28f, 1.1f, 1.25f), cut);
            RackBox(fuel, new(0, 2.25f, side * 4.2f), new(1.45f, 1.2f, .24f), cut);
        }
        RackBox(fuel, new(0, 2.25f, 0), new(1.8f, 1.4f, 8.4f), new("#753823"));
        fuel.GenerateNormals();
        AddFieldSurface(fuel, RackMaterial(.32f), fire);

        var flame = new MeshInstance3D
        {
            Mesh = _campFlame ??= CampFlame(),
            Position = Vector3.Up * 1.8f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        fire.AddChild(flame);
        var spill = WatchGlow(0f, BaseMaterial3D.BillboardModeEnum.Disabled);
        var halo = WatchGlow(0f, BaseMaterial3D.BillboardModeEnum.Enabled);
        AddFirelight(fire, at, centre, spill);
        fire.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = Vector2.One * 24f, Material = halo },
            Position = Vector3.Up * 5.5f,
            ExtraCullMargin = 12f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        var glow = new OmniLight3D
        {
            Position = Vector3.Up * 7f,
            LightColor = new Color("#ffad61"),
            OmniRange = 46f,
            OmniAttenuation = .65f,
            ShadowEnabled = false,
        };
        fire.AddChild(glow);

        var haze = new StandardMaterial3D
        {
            AlbedoColor = new Color("#a9a19413"),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        var puff = new SphereMesh { Radius = 0.5f, Height = 1f, Rings = 3, RadialSegments = 6, Material = haze };
        var smoke = new MeshInstance3D[4];
        for (int i = 0; i < smoke.Length; i++)
        {
            smoke[i] = new MeshInstance3D { Mesh = puff, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            fire.AddChild(smoke[i]);
        }
        return new FireVisual(at, fire, flame, glow, spill, halo, smoke);

        Vector3 Rim(float angle, float lift) =>
            GroundSpatial(at + Vector2.FromAngle(angle) * new Vector2(5.4f, 5.4f / DepthScale), lift) - centre;
    }

    // Keep the ash bed dark. Outside the stones, sample the relief up to the
    // road crown and let the same radial falloff reach the sleeping roll.
    private void AddFirelight(Node3D fire, Vector2 at, Vector3 centre, Material spill)
    {
        const int sides = 20;
        const float radius = 48f;
        int rings = _fieldRelief == null && _fieldBridgeSpans.Count == 0 ? 2 : 6;
        float lift = _fieldRelief is { MountainPass: true } ? 1.85f : 1.05f;
        using var light = FieldSurface();
        for (int i = 0; i < sides; i++)
        for (int r = 0; r < rings; r++)
        {
            Corner(i, r); Corner(i + 1, r); Corner(i, r + 1);
            Corner(i, r + 1); Corner(i + 1, r); Corner(i + 1, r + 1);
        }
        AddFieldSurface(light, spill, fire);

        void Corner(int side, int ring)
        {
            float distance = Mathf.Lerp(5.25f, radius, ring / (float)rings);
            Vector2 offset = Vector2.FromAngle(side * Mathf.Tau / sides) * distance;
            light.SetUV(Vector2.One * .5f + offset / (radius * 2f));
            light.AddVertex(GroundSpatial(at + new Vector2(offset.X, offset.Y / DepthScale), lift) - centre);
        }
    }

    private ArrayMesh? _campFlame;

    private static ArrayMesh CampFlame()
    {
        using var mesh = FieldSurface();
        Color coal = new("#ff5319"), gold = new("#ffae21"), heart = new("#fff3a1");
        RackBox(mesh, new(0, .1f, 0), new(6.2f, .65f, 3.8f), coal);
        Tongue(new(-2f, 0, .3f), 1.5f, 5.9f, -.75f, gold, coal);
        Tongue(new(1.9f, 0, -.8f), 1.6f, 6.8f, .7f, gold, coal);
        Tongue(new(0, 0, .5f), 2.25f, 9.2f, -.85f, heart, gold);
        Tongue(new(.7f, 0, 2f), 1.15f, 3.7f, .72f, heart, gold);
        var material = FabricMaterial();
        material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        return FinishFieldSurface(mesh, material);

        void Tongue(Vector3 root, float radius, float height, float lean, Color baseColor, Color tipColor)
        {
            const int sides = 6;
            Vector3 waist = root + new Vector3(-lean * .3f, height * .4f, 0);
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = Vector3.Right.Rotated(Vector3.Up, i * Mathf.Tau / sides) * radius;
                Vector3 b = Vector3.Right.Rotated(Vector3.Up, (i + 1) * Mathf.Tau / sides) * radius;
                ColoredQuad(mesh, root + a, root + b, waist + a * .75f, waist + b * .75f, baseColor);
                mesh.SetColor(tipColor);
                mesh.AddVertex(waist + a * .75f);
                mesh.AddVertex(waist + b * .75f);
                mesh.AddVertex(root + new Vector3(lean, height, -.35f));
            }
        }
    }

    private static void AnimateFire(FireVisual fire, float time, float hour)
    {
        if (Ui.UiFx.Still || GameOptions.LowGraphics) time = 0f;
        float flicker = Mathf.Sin(time * 8.9f) * 0.09f + Mathf.Sin(time * 17.2f) * 0.04f;
        fire.Flame.Scale = new Vector3(1f - flicker * 0.4f, 1f + flicker, 1f - flicker * 0.4f);
        fire.Flame.Rotation = Vector3.Up * (.24f * Mathf.Sin(time * 2.7f));
        float dusk = 1f - Mathf.SmoothStep(5f, 9f, hour) * (1f - Mathf.SmoothStep(17f, 21f, hour));
        fire.Spill.AlbedoColor = new Color(1f, .52f, .15f, (.045f + .52f * dusk) * (1f + flicker * .32f));
        fire.Halo.AlbedoColor = new Color(1f, .49f, .08f, (.1f + .32f * dusk) * (1f + flicker));
        fire.Glow.LightEnergy = (.14f + 1.62f * dusk) * (1f + flicker);
        for (int i = 0; i < fire.Smoke.Length; i++)
        {
            float age = (time * 0.38f + i / (float)fire.Smoke.Length) % 1f;
            Vector3 offset = new(age * age * 9f + Mathf.Sin(time * 1.1f + i) * age * 0.9f,
                9f + age * 18f, age * 2f);
            float spread = (2.0f + age * 6.5f) * (1f - Mathf.SmoothStep(0.77f, 1f, age));
            fire.Smoke[i].Position = offset;
            fire.Smoke[i].Scale = Vector3.One * Mathf.Max(0.1f, spread);
        }
    }
}
