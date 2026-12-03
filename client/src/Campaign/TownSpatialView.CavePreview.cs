using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private OmniLight3D? _previewTorch;
    private OmniLight3D? _previewPoolBounce;
    private MeshInstance3D? _previewFlame;
    private MultiMesh? _previewDrips;
    private MultiMesh? _previewRipples;
    private readonly CaveDrip[] _caveDripSites = new CaveDrip[3];

    private readonly record struct CaveDrip(Vector3 Contact, float Height, float Period, float Delay);

    internal void PresentCavePreview(int site, string kind, int room, bool emptied, ulong worldSeed, bool entranceFlooded)
    {
        ClearWaterMaterials();
        _previewDrips = null;
        _previewRipples = null;
        _previewPoolBounce = null;
        foreach (Node child in _fortifications.GetChildren())
        {
            _fortifications.RemoveChild(child);
            child.QueueFree();
        }
        _fieldRelief = null;
        uint seed = TownGround.Hash(site, room, worldSeed);
        bool tidal = kind == "sea_grotto";
        bool sinkhole = kind == "deep_sinkhole";
        bool flooded = tidal ? room > 0 : !sinkhole && room > 1 && seed % 3 == 0;
        TerrainMaterial stoneTexture = kind switch
        {
            "sea_grotto" => TerrainMaterial.CaveTidalBasalt,
            "deep_sinkhole" => TerrainMaterial.CaveMossyLimestone,
            _ => TerrainMaterial.CaveLimestone,
        };
        var colors = kind switch
        {
            "sea_grotto" => (Wall: "#3e6165", Shelf: "#668782", Floor: "#506662", Ambient: "#8eb8cc"),
            "deep_sinkhole" => (Wall: "#505d49", Shelf: "#707451", Floor: "#495940", Ambient: "#8eaf8a"),
            _ => (Wall: room > 1 ? "#625863" : "#61564e", Shelf: "#877a68", Floor: "#645d50", Ambient: "#a8a3b7"),
        };
        var caveFloor = new StandardMaterial3D
        {
            AlbedoColor = new Color(colors.Floor).Lightened(0.18f),
            AlbedoTexture = MaterialTile(stoneTexture) ?? FieldRockAlbedo(),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            Uv1Scale = new Vector3(1.52f, 1.45f, 1f),
            Roughness = 0.95f,
        };
        _ground.Mesh = new PlaneMesh { Size = new Vector2(228f, 288f), Material = caveFloor };
        _ground.Position = new Vector3(0f, -0.04f, 16f);

        var walls = new List<Transform3D>();
        var ledges = new List<Transform3D>();
        var crumbs = new List<Transform3D>();
        for (int side = -1; side <= 1; side += 2)
        {
            for (int tier = 0; tier < 5; tier++)
            {
                float height = 32f + (seed + tier * 101L + side * 11L) % 33;
                if (tier >= 3)
                {
                    height *= tier == 3 ? 0.86f : 0.63f;
                }
                height *= sinkhole ? 1.22f : 1f;
                float z = -48f + 24f * tier;
                float x = side * (43f + Mathf.Sin(tier * 1.64f + side) * 3.8f);
                Place(walls, new Vector3(x, height * 0.29f, z), new Vector3(24f, height, 32f), tier * 0.58f);
                Place(ledges, new Vector3(x - side * 8f, 3.4f + tier * 0.9f, z + 5f),
                    new Vector3(18f, 8f + tier, 17f), -tier * 0.35f);
            }
            for (int tier = 0; tier < 4; tier++)
            {
                Place(walls, new Vector3(side * (25f + tier * 8f), 16f + tier * 2.9f, -62f),
                    new Vector3(25f, 53f, 27f), tier * 0.83f + side);
            }
        }
        for (int i = 0; i < 7; i++)
        {
            float angle = i * Mathf.Pi / 6f;
            var rim = new Vector3(Mathf.Cos(angle) * 26f, 9f + Mathf.Sin(angle) * 27f, -40f);
            Place(i % 3 == 1 ? ledges : walls, rim, new Vector3(16f, 22f, 16f), i * 0.52f);
        }
        for (int i = 0; i < 25; i++)
        {
            uint rock = TownGround.Hash(i, site + room, worldSeed);
            float x = (int)(rock % 73) - 36f;
            float z = (int)(rock / 97 % 71) - 35f;
            if (Mathf.Abs(x) < 19f || (!flooded && z > 33f))
            {
                continue;
            }
            float breadth = 2.7f + rock % 7;
            Place(crumbs, new Vector3(x, 0.85f, z), new Vector3(breadth, breadth * 0.46f, breadth * 0.74f), rock % 27);
        }
        AddFieldInstances(PreviewCaveRock(colors.Wall, stoneTexture), walls);
        AddFieldInstances(PreviewCaveRock(colors.Shelf, stoneTexture), ledges);
        AddFieldInstances(CliffRock("#77786c"), crumbs);

        AddCaveTunnel(kind, colors.Wall, room, seed, stoneTexture);
        if (entranceFlooded)
        {
            AddFloodedCaveMouth();
        }
        var step = new BoxMesh { Material = FieldMaterial(new Color("#695e4b")), Size = new Vector3(25f, 2.8f, 7.3f) };
        for (int i = 0; i < 4; i++)
        {
            Add(step, new Vector3(0f, 0.86f + i * 1.16f, -24f - i * 6.3f));
        }
        AddCaveDripstone(seed, room, tidal ? "#8ba7a0" : sinkhole ? "#8e956e" : "#b6a089");
        Vector3 hearth = new(-19f, 9.6f, -8f);
        Vector3 torchLight = hearth + new Vector3(0f, 10f, 3f);
        if (flooded)
        {
            var pool = new Vector3(-18f, 0.17f, 24f);
            AddCavePool(pool, new Color(tidal ? "#297c84" : "#42636b"), stoneTexture, torchLight);
            AddCaveDrips(pool, seed);
        }
        if (sinkhole)
        {
            AddSinkholeUndergrowth(site, room, worldSeed);
            if (room == 0)
            {
                AddSinkholeLightShaft();
            }
        }
        if (tidal || (sinkhole && room > 0))
        {
            _fortifications.AddChild(new OmniLight3D
            {
                Position = sinkhole ? new Vector3(14f, 48f, -24f) : new Vector3(-23f, 19f, -15f),
                OmniRange = sinkhole ? 80f : 67f,
                OmniAttenuation = 1.15f,
                LightColor = new Color(sinkhole ? "#bdd693" : "#7ecee4"),
                LightEnergy = room == 0 ? 1.35f : 1.05f,
            });
        }
        if (!emptied && room > 0)
        {
            Material wood = WeatheredTimber() ?? FieldMaterial(new Color("#6b4f35"));
            Add(new BoxMesh { Size = new Vector3(9f, 5.5f, 6.5f), Material = wood }, new Vector3(26f, 2.8f, -18f));
        }

        var torch = new CylinderMesh
        {
            TopRadius = 0.45f, BottomRadius = 0.8f, Height = 15.7f, RadialSegments = 6,
            Material = FieldMaterial(new Color("#795333")),
        };
        Add(torch, hearth);
        var glow = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color("#ffcb6f"),
            EmissionEnabled = true,
            Emission = new Color("#fbaa54"),
            EmissionEnergyMultiplier = 1.33f,
        };
        _previewFlame = Add(new SphereMesh { Radius = 1f, Height = 4.2f, Rings = 4, RadialSegments = 7, Material = glow },
            hearth + Vector3.Up * 9f);
        _previewTorch = new OmniLight3D
        {
            Position = torchLight,
            OmniRange = 69f,
            OmniAttenuation = 1.1f,
            LightColor = new Color("#ffc582"),
            LightEnergy = 1.9f,
        };
        _fortifications.AddChild(_previewTorch);
        _sun.LightColor = new Color("#a5c8d0");
        _sun.LightEnergy = room == 0 ? 0.51f : 0.38f;
        _sun.RotationDegrees = new Vector3(-39f, -25f, 0f);
        if (_viewport.GetChildren().OfType<WorldEnvironment>().FirstOrDefault()?.Environment is { } environment)
        {
            environment.BackgroundColor = new Color("#171e25");
            environment.AmbientLightColor = new Color(colors.Ambient);
            environment.AmbientLightEnergy = 0.47f;
        }
        _camera.Projection = Camera3D.ProjectionType.Perspective;
        SetCameraFov(43f);
        _camera.Position = new Vector3(tidal ? 18f : room == 0 ? 12f : -14f, sinkhole ? 64f : 51f, 105f);
        _camera.LookAt(new Vector3(0f, sinkhole ? 17f : 10f, -15f), Vector3.Up);

        MeshInstance3D Add(Mesh mesh, Vector3 at)
        {
            var instance = new MeshInstance3D { Mesh = mesh, Position = at };
            _fortifications.AddChild(instance);
            return instance;
        }

        static void Place(List<Transform3D> batch, Vector3 at, Vector3 scale, float yaw) =>
            batch.Add(new Transform3D(new Basis(Vector3.Up, yaw).ScaledLocal(scale), at));
    }

    private void AddFloodedCaveMouth()
    {
        var surface = FieldSurface();
        const int segments = 20;
        var centre = new Vector3(0f, 0.23f, -18f);
        for (int segment = 0; segment < segments; segment++)
        {
            float angle = segment * Mathf.Tau / segments;
            float next = (segment + 1) * Mathf.Tau / segments;
            Vertex(centre, 1f);
            Vertex(Edge(angle), 0f);
            Vertex(Edge(next), 0f);
        }
        AddFieldSurface(surface, WaterMaterial(new Color("#285863"), hasShore: true, flow: 0.65f,
            bed: TerrainMaterial.CaveTidalBasalt));

        Vector3 Edge(float angle)
        {
            float rim = 1f + 0.08f * Mathf.Sin(angle * 3f);
            return centre + new Vector3(Mathf.Cos(angle) * 36f, 0f, Mathf.Sin(angle) * 24f) * rim;
        }

        void Vertex(Vector3 at, float depth)
        {
            surface.SetNormal(Vector3.Up);
            surface.SetColor(new Color(depth, 0f, 0f));
            surface.AddVertex(at);
        }
    }

    private const string CaveShaftShader = """
        shader_type spatial;
        render_mode unshaded, blend_add, cull_disabled, depth_draw_never;

        void fragment() {
            vec2 p = UV;
            float width = sin(p.x * 3.14159);
            float veil = smoothstep(0.21, 0.89, width);
            float lengthwise = smoothstep(0.03, 0.22, p.y) * (1.0 - smoothstep(0.74, 1.0, p.y));
            float streak = sin(p.x * 36.0 + sin(p.y * 7.3 + TIME * 0.3) * 0.91);
            float dust = sin(p.x * 83.0 + p.y * 29.0 - TIME * 0.36)
                * sin(p.x * 29.0 - p.y * 13.0 + TIME * 0.26);
            ALBEDO = vec3(0.76, 0.82, 0.56);
            ALPHA = veil * lengthwise * (0.19 + streak * 0.035 + dust * 0.02);
        }
        """;

    private void AddSinkholeLightShaft()
    {
        var shaft = FieldSurface();
        Vector3 sky = new(16f, 61f, -24f);
        Vector3 floor = new(-8f, 0.95f, 3f);
        AddVeil(Vector3.Right);
        AddVeil(Vector3.Back);
        AddFieldSurface(shaft, new ShaderMaterial { Shader = new Shader { Code = CaveShaftShader } });

        var sunlight = new SpotLight3D
        {
            Position = sky,
            SpotRange = 89f,
            SpotAngle = 22f,
            SpotAngleAttenuation = 0.72f,
            SpotAttenuation = 0.8f,
            LightColor = new Color("#dfedb5"),
            LightEnergy = 2.8f,
        };
        _fortifications.AddChild(sunlight);
        sunlight.LookAt(_fortifications.ToGlobal(floor), Vector3.Up);

        void AddVeil(Vector3 width)
        {
            Vector3 upperLeft = sky - width * 2.6f;
            Vector3 upperRight = sky + width * 2.6f;
            Vector3 lowerLeft = floor - width * 11f;
            Vector3 lowerRight = floor + width * 11f;
            Vertex(upperLeft, Vector2.Zero);
            Vertex(upperRight, Vector2.Right);
            Vertex(lowerLeft, Vector2.Down);
            Vertex(upperRight, Vector2.Right);
            Vertex(lowerRight, Vector2.One);
            Vertex(lowerLeft, Vector2.Down);
        }

        void Vertex(Vector3 at, Vector2 uv)
        {
            shaft.SetUV(uv);
            shaft.AddVertex(at);
        }
    }

    private void AddCaveDripstone(uint seed, int room, string mineral)
    {
        var ceiling = new List<Transform3D>();
        var formations = new List<Transform3D>();
        var calcite = new List<Transform3D>();
        for (int i = 0; i < 8; i++)
        {
            float x = -34f + 10f * i;
            float z = -42f + Mathf.Sin(i * 0.82f + room) * 4.2f;
            float ceilingHeight = 37f + Mathf.Cos(i * 2.38f) * 4.7f;
            ceiling.Add(new Transform3D(new Basis(Vector3.Up, i * 0.83f)
                .ScaledLocal(new Vector3(19f, 11.6f, 14.2f)), new Vector3(x, ceilingHeight + 3.4f, z)));

            float span = 2.2f + ((seed >> (i % 12)) % 5) * 0.54f;
            float depth = 8.6f + Mathf.Sin(i * 1.77f + seed % 97) * 3.7f;
            Basis hanging = new Basis(Vector3.Right, Mathf.Pi) * new Basis(Vector3.Up, i * 0.74f);
            formations.Add(new Transform3D(hanging.ScaledLocal(new Vector3(span, depth, span * 1.15f)),
                new Vector3(x, ceilingHeight, z + 2.1f)));

            if (i < 3 || i > 5)
            {
                float sign = x < 0f ? -1f : 1f;
                float groundZ = -25f + (i % 3) * 14.8f;
                calcite.Add(new Transform3D(new Basis(Vector3.Up, i * 2.4f)
                    .ScaledLocal(new Vector3(span * 0.9f, 4.3f + span * 1.4f, span * 1.2f)),
                    new Vector3(sign * (24f + i % 3 * 3f), 0f, groundZ)));
            }
        }
        AddFieldInstances(PreviewCaveRock(room > 1 ? "#524756" : "#465350", TerrainMaterial.CaveCalcite), ceiling);
        AddFieldInstances(CaveSpire(room > 1 ? "#8a7886" : "#6f7e70"), formations);
        AddFieldInstances(CaveSpire(mineral), calcite);
    }

    private void AddSinkholeUndergrowth(int site, int room, ulong worldSeed)
    {
        var ferns = new List<Transform3D>();
        var youngLeaves = new List<Transform3D>();
        for (int i = 0; i < 40; i++)
        {
            uint seed = TownGround.Hash(i, site + room, worldSeed);
            float x = (i % 2 == 0 ? -1f : 1f) * (23f + (seed >> 6) % 13);
            float z = (int)(seed % 78) - 36f;
            float height = 3.4f + ((seed >> 14) % 7) * 0.83f;
            float angle = (seed >> 20) * 0.078f;
            var state = new Transform3D(new Basis(Vector3.Up, angle).ScaledLocal(new Vector3(
                height * 1.7f, height, height * 1.4f)), new Vector3(x, 0.12f, z));
            (i % 4 == 0 ? youngLeaves : ferns).Add(state);
        }
        AddFieldInstances(GrassTuft("#606d35"), ferns, castShadows: false);
        AddFieldInstances(GrassTuft("#96a259"), youngLeaves, castShadows: false);
    }

    private static ArrayMesh CaveSpire(string pigment)
    {
        var mesh = FieldSurface();
        mesh.SetMaterial(FieldMaterial(new Color(pigment)));
        const int sides = 8;
        for (int side = 0; side < sides; side++)
        {
            AddBand(side, 0f, 0.45f, 0.35f, 0.31f);
            AddBand(side, 0.35f, 0.31f, 0.73f, 0.14f);
            mesh.AddVertex(Ledge(side, 0.73f, 0.14f));
            mesh.AddVertex(Ledge(side + 1, 0.73f, 0.14f));
            mesh.AddVertex(new Vector3(0.08f, 1f, 0f));
        }
        mesh.GenerateNormals();
        return mesh.Commit();

        void AddBand(int side, float lower, float baseRadius, float upper, float tipRadius)
        {
            Vector3 a = Ledge(side, lower, baseRadius);
            Vector3 b = Ledge(side + 1, lower, baseRadius);
            Vector3 c = Ledge(side, upper, tipRadius);
            Vector3 d = Ledge(side + 1, upper, tipRadius);
            mesh.AddVertex(a);
            mesh.AddVertex(b);
            mesh.AddVertex(c);
            mesh.AddVertex(c);
            mesh.AddVertex(b);
            mesh.AddVertex(d);
        }

        static Vector3 Ledge(int i, float height, float radius)
        {
            float angle = (i % sides) * Mathf.Tau / sides;
            float r = radius * (0.88f + 0.17f * Mathf.Sin(i % sides * 2.16f));
            return new Vector3(r * Mathf.Cos(angle) + height * 0.08f, height, r * Mathf.Sin(angle));
        }
    }

    private void AddCavePool(Vector3 centre, Color waterColor, TerrainMaterial bed, Vector3 torchLight)
    {
        var surface = FieldSurface();
        var banks = new List<Transform3D>();
        const int sides = 36;
        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.Tau / sides;
            float next = (i + 1) * Mathf.Tau / sides;
            Vertex(angle, 1f, 0f);
            Vertex(next, 1f, 0f);
            Vertex(angle, 0.66f, 1f);
            Vertex(angle, 0.66f, 1f);
            Vertex(next, 1f, 0f);
            Vertex(next, 0.66f, 1f);
            Vertex(angle, 0.66f, 1f);
            Vertex(next, 0.66f, 1f);
            surface.SetColor(Colors.Red);
            surface.SetNormal(Vector3.Up);
            surface.AddVertex(centre);
            if (i % 4 == 1 || (i is 9 or 22))
            {
                Vector3 foot = Edge(angle, 1.04f);
                float size = 2.2f + 1.1f * Mathf.Abs(Mathf.Sin(i * 7.13f));
                var turn = new Basis(Vector3.Up, angle).ScaledLocal(new Vector3(size * 1.38f, size * 0.48f, size));
                banks.Add(new Transform3D(turn, foot + Vector3.Up * 0.35f));
            }
        }
        var water = WaterMaterial(waterColor, hasShore: true, flow: 0.42f, bed: bed);
        water.SetShaderParameter("local_lamp", _fortifications.ToGlobal(torchLight));
        water.SetShaderParameter("has_local_lamp", true);
        AddFieldSurface(surface, water);
        AddFieldInstances(CliffRock("#53615b"), banks, castShadows: false);
        _previewPoolBounce = new OmniLight3D
        {
            Position = centre + Vector3.Up * 5.4f,
            LightColor = waterColor.Lightened(0.42f),
            LightEnergy = 0.52f,
            OmniRange = 36f,
            OmniAttenuation = 1.05f,
        };
        _fortifications.AddChild(_previewPoolBounce);

        void Vertex(float angle, float size, float depth)
        {
            surface.SetColor(new Color(depth, 0f, 0f));
            surface.SetNormal(Vector3.Up);
            surface.AddVertex(Edge(angle, size));
        }

        Vector3 Edge(float angle, float size)
        {
            float rim = 0.93f + 0.12f * Mathf.Sin(angle * 3f + 0.48f) + 0.07f * Mathf.Cos(angle * 5f);
            return centre + new Vector3(Mathf.Cos(angle) * 18.8f, 0f, Mathf.Sin(angle) * 20.6f) * (rim * size);
        }
    }

    private void AddCaveDrips(Vector3 pool, uint seed)
    {
        var splash = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            RenderPriority = 1,
        };

        const int sides = 16;
        using var ring = FieldSurface();
        ring.SetMaterial(splash);
        for (int i = 0; i < sides; i++)
        {
            var a = Vector2.FromAngle(i * Mathf.Tau / sides);
            var b = Vector2.FromAngle((i + 1) * Mathf.Tau / sides);
            ColoredQuad(ring, Point(a, 0.73f), Point(b, 0.73f), Point(a, 1f), Point(b, 1f), Colors.White);
        }
        ring.GenerateNormals();
        _previewRipples = Batch("CaveDripRipples", ring.Commit());
        _previewDrips = Batch("CaveDrips", new SphereMesh
        {
            Radius = 0.35f, Height = 1.45f, RadialSegments = 6, Rings = 3, Material = splash,
        });

        for (int i = 0; i < _caveDripSites.Length; i++)
        {
            uint grain = TownGround.Hash(i, 67, seed);
            var contact = pool + new Vector3(i * 6.2f - 7.2f, 0.16f, (int)(grain % 14) - 7f);
            _caveDripSites[i] = new CaveDrip(contact, 25f + grain % 8, 2.1f + i * 0.72f, (grain >> 7) % 140 / 100f);
        }
        UpdateCaveDrips(0f);

        MultiMesh Batch(string label, Mesh mesh)
        {
            var batch = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = mesh,
                InstanceCount = _caveDripSites.Length,
            };
            _fortifications.AddChild(new MultiMeshInstance3D
            {
                Name = label,
                Multimesh = batch,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
            return batch;
        }

        static Vector3 Point(Vector2 direction, float radius) => new(direction.X * radius, 0f, direction.Y * radius);
    }

    private void UpdateCaveDrips(float time)
    {
        if (_previewDrips is not { } drops || _previewRipples is not { } ripples)
        {
            return;
        }

        const float fall = 0.73f, rippleTime = 0.79f;
        for (int i = 0; i < _caveDripSites.Length; i++)
        {
            CaveDrip drip = _caveDripSites[i];
            float phase = Mathf.PosMod(time + drip.Delay, drip.Period);
            float descent = Math.Min(phase / fall, 1f);
            float distance = drip.Height * (1f - descent * descent);
            float ripple = Mathf.Clamp((phase - fall) / rippleTime, 0f, 1f);
            Vector3 fallScale = new(1f, 1f + descent * 1.0f, 1f);
            drops.SetInstanceTransform(i, new Transform3D(Basis.Identity.ScaledLocal(fallScale),
                drip.Contact + Vector3.Up * distance));
            drops.SetInstanceColor(i, new Color(0.69f, 0.89f, 0.91f, phase < fall ? 0.68f : 0f));
            float radius = Mathf.Lerp(0.9f, 5.2f, ripple);
            ripples.SetInstanceTransform(i, new Transform3D(
                Basis.Identity.ScaledLocal(new Vector3(radius, 1f, radius)), drip.Contact));
            ripples.SetInstanceColor(i, new Color(0.73f, 0.92f, 0.88f, phase >= fall ? (1f - ripple) * 0.52f : 0f));
        }
    }

    internal void StageCaveVisitor(Texture2D? sheet, Rect2 source, int room)
    {
        BeginActorFrame();
        if (sheet is not null)
        {
            var feet = new Vector2(room == 0 ? 11f : 4f, room == 0 ? 19f : 13f);
            AddContact(feet);
            AddSprite(sheet, source, feet, new Vector2(0f, 2f - source.Size.Y * 0.5f), new Color("#e5d5c9"));
            _billboards[_used - 1].PixelSize = 0.74f;
        }
        EndFrame();
    }

    internal void LightCavePreview(float time)
    {
        UpdateWaterMotion();
        UpdateCaveDrips(time);
        if (_previewPoolBounce is { } bounce)
        {
            bounce.LightEnergy = 0.52f + 0.04f * Mathf.Sin(time * 2.1f);
        }
        float flicker = Mathf.Sin(time * 8.4f) * 0.09f + Mathf.Sin(time * 17.2f) * 0.04f;
        if (_previewTorch is { } torch && _previewFlame is { } flame)
        {
            torch.LightEnergy = 1.9f + flicker;
            flame.Scale = new Vector3(1f - flicker * 0.8f, 1f + flicker * 1.4f, 1f);
        }
    }
}
