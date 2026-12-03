using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal enum RoadCargo { Empty, Sacks, Crates }

    private const float RoadWheelRadius = 3.65f;
    private const float RoadAxleOffset = 5.8f;
    private const float RoadWheelOffset = 7.9f;
    private readonly List<RoadCart> _roadCarts = new();
    private int _roadCartsUsed;
    private int _roadLampsUsed;
    private Mesh? _roadWheelMesh;
    private Mesh? _roadHoodMesh;
    private Mesh? _roadReliefHoodMesh;
    private Mesh? _grainSackMesh;
    private Mesh? _roadCargoCrate;
    private Mesh? _roadReliefPennantMesh;

    internal void BeginRoadTraffic()
    {
        _roadCartsUsed = 0;
        _roadLampsUsed = 0;
    }

    internal void PlaceRoadCart(Vector2 feet, Vector2 forward, float travelled, int wagon, RoadCargo cargo, int units, bool relief = false)
    {
        if (_roadCartsUsed == _roadCarts.Count)
        {
            _roadCarts.Add(BuildRoadCart());
        }
        RoadCart cart = _roadCarts[_roadCartsUsed++];
        float wheelTurn = travelled / RoadWheelRadius;
        float sway = Mathf.Sin(wheelTurn * 1.13f + wagon) * 0.17f;
        var heading = new Basis(Vector3.Up, TravelYaw(forward));
        Vector2 axle = GroundOffset(heading.X) * RoadAxleOffset;
        Vector2 side = GroundOffset(heading.Z) * RoadWheelOffset;
        float frontLeft = FieldSurfaceLevel(feet + axle - side);
        float frontRight = FieldSurfaceLevel(feet + axle + side);
        float backLeft = FieldSurfaceLevel(feet - axle - side);
        float backRight = FieldSurfaceLevel(feet - axle + side);
        float height = (frontLeft + frontRight + backLeft + backRight) * 0.25f;
        float pitch = Grade(frontLeft + frontRight - backLeft - backRight, RoadAxleOffset);
        float roll = Grade(frontLeft + backLeft - frontRight - backRight, RoadWheelOffset);
        float suspension = 0.08f + sway * 0.28f;
        cart.Body.Position = Spatial(feet, height + suspension);
        cart.Body.Basis = heading * new Basis(Vector3.Back, pitch) * new Basis(Vector3.Right, roll);
        foreach (MeshInstance3D wheel in cart.Wheels)
        {
            wheel.Rotation = Vector3.Back * -wheelTurn;
        }
        int loads = cargo == RoadCargo.Empty || units <= 0 ? 0 : (Math.Min(units, 10) + 1) / 2;
        if (cart.Cargo != cargo || cart.Loads != loads)
        {
            cart.Cargo = cargo;
            cart.Loads = loads;
            for (int index = 0; index < cart.Sacks.Length; index++)
            {
                cart.Sacks[index].Visible = cargo == RoadCargo.Sacks && index < loads;
                cart.Crates[index].Visible = cargo == RoadCargo.Crates && index < loads;
            }
        }
        cart.Hood.Mesh = relief ? _roadReliefHoodMesh : _roadHoodMesh;
        cart.ReliefPennant.Visible = relief;
        cart.ReliefPennant.Rotation = Vector3.Up * (0.12f * Mathf.Sin(wheelTurn * 0.57f + wagon));
        bool lightLamp = _nightStrength > 0.015f && !GameOptions.LowGraphics && _roadLampsUsed < 2;
        cart.Lamp.Visible = lightLamp;
        if (lightLamp)
        {
            _roadLampsUsed++;
            cart.Lamp.LightEnergy = 1.35f * _nightStrength;
        }
        cart.Body.Show();
    }

    private static Vector2 GroundOffset(Vector3 axis) => new(axis.X, axis.Z / DepthScale);

    // Opposite sums average the two wheel tracks. Limit the lean across abrupt banks and bridge seams.
    private static float Grade(float difference, float offset) =>
        Mathf.Clamp(Mathf.Atan2(difference, offset * 4f), -0.35f, 0.35f);

    internal void EndRoadTraffic()
    {
        for (int i = _roadCartsUsed; i < _roadCarts.Count; i++)
        {
            _roadCarts[i].Body.Hide();
        }
    }

    private RoadCart BuildRoadCart()
    {
        var root = new Node3D { Visible = false };
        _viewport.AddChild(root);
        _roadWheelMesh ??= BuildRoadWheel();
        _roadHoodMesh ??= BuildRoadHood(-8.8f);
        _roadReliefHoodMesh ??= BuildRoadHood(-2.8f);
        _grainSackMesh ??= LoadGrainSack();
        _roadCargoCrate ??= BuildRoadCargoCrate();
        var wheels = new List<MeshInstance3D>(4);
        var frames = new List<Transform3D>();
        var boards = new List<Transform3D>();
        foreach (float axle in new[] { -RoadAxleOffset, RoadAxleOffset })
        {
            Frame(new Vector3(axle, 3.65f, 0f), new Vector3(1.8f, 1.75f, 17.2f));
            foreach (float side in new[] { -1f, 1f })
            {
                var wheel = new MeshInstance3D { Mesh = _roadWheelMesh,
                    Position = new Vector3(axle, RoadWheelRadius, side * RoadWheelOffset) };
                root.AddChild(wheel);
                wheels.Add(wheel);
            }
        }

        for (int plank = -3; plank <= 3; plank++)
        {
            boards.Add(new Transform3D(Basis.Identity.ScaledLocal(new Vector3(20f, 0.85f, 1.64f)),
                new Vector3(-0.4f, 5.6f + (plank % 2) * 0.07f, plank * 1.8f)));
        }
        foreach (float side in new[] { -1f, 1f })
        {
            Frame(new Vector3(-0.65f, 7f, side * 6.35f), new Vector3(21.6f, 3.4f, 0.64f));
            Frame(new Vector3(12.2f, 5.4f, side * 4.85f), new Vector3(8.9f, 0.85f, 0.81f));
            foreach (float end in new[] { -8.2f, 7.1f })
            {
                Frame(new Vector3(end, 8.8f, side * 6.13f), new Vector3(0.64f, 4.5f, 0.71f));
            }
        }
        Frame(new Vector3(-10.4f, 7.2f, 0f), new Vector3(1.2f, 3.2f, 13f));
        Frame(new Vector3(9.4f, 6.75f, 0f), new Vector3(1.1f, 2.85f, 13f));
        Frame(new Vector3(15f, 5.10f, 0f), new Vector3(0.89f, 0.87f, 9.8f));
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = TravelTimber() }, frames, root);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#826446")) }, boards, root);

        var sacks = new MeshInstance3D[5];
        var crates = new MeshInstance3D[5];
        for (int index = 0; index < sacks.Length; index++)
        {
            float x = -7.9f + index / 2 * 4.0f;
            float z = index % 2 == 0 ? 2.8f : -2.8f;
            Vector3 at = new(x, 6.02f, z);
            sacks[index] = new MeshInstance3D
            {
                Mesh = _grainSackMesh,
                Position = at + Vector3.Up * (_grainSackMesh is CapsuleMesh ? 1.6f : 0f),
                Rotation = Vector3.Up * (index * 0.61f - 0.28f),
                Scale = new Vector3(4.2f, 4.0f, 4.6f),
                Visible = false,
            };
            crates[index] = new MeshInstance3D
            {
                Mesh = _roadCargoCrate,
                Position = at + Vector3.Up * 1.85f,
                Scale = new Vector3(3.5f, 3.7f, 4.4f),
                Visible = false,
            };
            root.AddChild(sacks[index]);
            root.AddChild(crates[index]);
        }
        var hood = new MeshInstance3D { Mesh = _roadHoodMesh };
        root.AddChild(hood);
        var lanternGlass = new StandardMaterial3D
        {
            AlbedoColor = new Color("#edb268"),
            EmissionEnabled = true,
            Emission = new Color("#c87338"),
            EmissionEnergyMultiplier = 0.55f,
        };
        var lanternAt = new Vector3(-9.95f, 10.75f, 4.8f);
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.12f, 1.65f, 1.10f), Material = lanternGlass },
            Position = lanternAt,
        });
        var lamp = new OmniLight3D
        {
            Position = lanternAt,
            LightColor = new Color("#f3ac70"),
            OmniRange = 26f,
            OmniAttenuation = 1.25f,
            ShadowEnabled = false,
            Visible = false,
        };
        root.AddChild(lamp);
        var reliefPennant = new MeshInstance3D
        {
            Mesh = _roadReliefPennantMesh ??= BuildReliefPennant(),
            Position = new Vector3(6.8f, 8.5f, 6.2f),
            Visible = false,
        };
        root.AddChild(reliefPennant);
        return new RoadCart(root, wheels, reliefPennant, hood, sacks, crates, lamp);

        void Frame(Vector3 centre, Vector3 size) =>
            frames.Add(new Transform3D(Basis.Identity.ScaledLocal(size), centre));
    }

    private static Mesh BuildReliefPennant()
    {
        var surface = FieldSurface();
        surface.SetMaterial(FabricMaterial());
        var timber = new Color("#66513a");
        ColoredQuad(surface, new(0.24f, 0f, 0f), new(-0.24f, 0f, 0f),
            new(0.24f, 12.5f, 0f), new(-0.24f, 12.5f, 0f), timber);

        var cream = new Color("#dac399");
        var red = new Color("#954d36");
        ColoredQuad(surface, new(0f, 12f, 0f), new(-3f, 11.7f, -0.45f),
            new(0f, 6.7f, 0f), new(-3f, 7.7f, -0.45f), red);
        ColoredQuad(surface, new(-3f, 11.7f, -0.45f), new(-4.7f, 11.5f, -0.55f),
            new(-3f, 7.7f, -0.45f), new(-4.7f, 8.3f, -0.55f), cream);
        ColoredQuad(surface, new(-4.7f, 11.5f, -0.55f), new(-8.4f, 11f, 0.24f),
            new(-4.7f, 8.3f, -0.55f), new(-8.4f, 9.5f, 0.24f), red);
        surface.GenerateNormals();
        return surface.Commit();
    }

    private static Mesh LoadGrainSack()
    {
        if (PropMeshes.LoadGlb("res://assets/hd2d/props/bound-grain-sack.glb") is { } mesh
            && mesh.SurfaceGetMaterial(0) is BaseMaterial3D cloth)
        {
            cloth.VertexColorUseAsAlbedo = true;
            return mesh;
        }

        return new CapsuleMesh { Radius = 0.35f, Height = 1.05f, RadialSegments = 7, Rings = 3,
            Material = FieldMaterial(new Color("#ba995f")) };
    }

    private static Mesh BuildRoadCargoCrate()
    {
        var surface = FieldSurface();
        surface.SetMaterial(FabricMaterial());
        using var cube = new BoxMesh { Size = Vector3.One };
        Godot.Collections.Array arrays = cube.GetMeshArrays();
        Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        // Colour the boards and their straps in one instanced surface.
        var wood = new Color("#8b6947");
        var strap = new Color("#bd9b66");
        Box(Vector3.Zero, Vector3.One, wood);
        foreach (float end in new[] { -0.32f, 0.32f })
        {
            Box(new Vector3(end, 0.46f, 0f), new Vector3(0.13f, 0.11f, 1.035f), strap);
            Box(new Vector3(end, 0f, -0.49f), new Vector3(0.13f, 1.02f, 0.08f), strap);
            Box(new Vector3(end, 0f, 0.49f), new Vector3(0.13f, 1.02f, 0.08f), strap);
        }
        surface.GenerateNormals();
        return surface.Commit();

        void Box(Vector3 at, Vector3 size, Color pigment)
        {
            foreach (int index in indices)
            {
                surface.SetColor(pigment);
                surface.AddVertex(at + vertices[index] * size);
            }
        }
    }

    private static Mesh BuildRoadHood(float rear)
    {
        var surface = FieldSurface();
        surface.SetMaterial(FabricMaterial());
        var cloth = new Color("#b39869");
        var binding = new Color("#786447");
        for (int section = 0; section < 8; section++)
        {
            float angle0 = section * Mathf.Pi / 8f;
            float angle1 = (section + 1) * Mathf.Pi / 8f;
            for (int panel = 0; panel < 5; panel++)
            {
                float from = Mathf.Lerp(rear, 8.2f, panel / 5f);
                float to = Mathf.Lerp(rear, 8.2f, (panel + 1) / 5f);
                float hem = panel is 0 or 4 ? 0.26f : 0.13f;
                Panel(from, from + hem, angle0, angle1, binding);
                Panel(from + hem, to, angle0, angle1, cloth.Darkened((panel + section % 3) * 0.017f));
            }
        }
        surface.GenerateNormals();
        return surface.Commit();

        static Vector3 Arc(float x, float angle) => new(x, 9.4f + 5.14f * Mathf.Sin(angle), 6.20f * Mathf.Cos(angle));

        void Panel(float from, float to, float first, float last, Color color)
        {
            ColoredQuad(surface, Arc(from, first), Arc(to, first), Arc(from, last), Arc(to, last), color);
        }
    }

    private static Mesh BuildRoadWheel()
    {
        var surface = FieldSurface();
        surface.SetMaterial(FabricMaterial());
        var tyre = new Color("#4d4337");
        var wood = new Color("#8e6b3f");
        var hub = new Color("#ad8750");
        const int sections = 18;
        const float inner = RoadWheelRadius - 0.70f;
        for (int segment = 0; segment < sections; segment++)
        {
            float first = segment * Mathf.Tau / sections;
            float last = (segment + 1) * Mathf.Tau / sections;
            foreach (float side in new[] { -0.46f, 0.46f })
            {
                ColoredQuad(surface, Ring(first, inner, side), Ring(first, RoadWheelRadius, side),
                    Ring(last, inner, side), Ring(last, RoadWheelRadius, side), wood);
            }
            ColoredQuad(surface, Ring(first, RoadWheelRadius, -0.46f), Ring(last, RoadWheelRadius, -0.46f),
                Ring(first, RoadWheelRadius, 0.46f), Ring(last, RoadWheelRadius, 0.46f), tyre);
            ColoredQuad(surface, Ring(first, inner, -0.46f), Ring(last, inner, -0.46f),
                Ring(first, inner, 0.46f), Ring(last, inner, 0.46f), wood.Darkened(0.13f));
            surface.SetColor(hub);
            surface.AddVertex(Vector3.Back * 0.53f);
            surface.AddVertex(Ring(first, 0.98f, 0.53f));
            surface.AddVertex(Ring(last, 0.98f, 0.53f));
        }
        for (int spoke = 0; spoke < 8; spoke++)
        {
            float angle = spoke * Mathf.Tau / 8f;
            var axis = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            var side = new Vector3(-axis.Y, axis.X, 0f) * 0.185f;
            foreach (float depth in new[] { -0.37f, 0.37f })
            {
                Vector3 centre = Vector3.Back * depth + axis * 0.43f;
                Vector3 rim = Vector3.Back * depth + axis * (inner + 0.18f);
                ColoredQuad(surface, centre - side, centre + side, rim - side, rim + side, wood);
            }
        }
        surface.GenerateNormals();
        return surface.Commit();

        static Vector3 Ring(float angle, float radius, float depth) =>
            new(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, depth);
    }

    private static void ColoredQuad(SurfaceTool surface, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        surface.SetColor(color);
        surface.AddVertex(a);
        surface.AddVertex(b);
        surface.AddVertex(c);
        surface.AddVertex(c);
        surface.AddVertex(b);
        surface.AddVertex(d);
    }

    private static StandardMaterial3D FabricMaterial() => new()
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        Roughness = 1f,
    };

    private sealed record RoadCart(Node3D Body, List<MeshInstance3D> Wheels, MeshInstance3D ReliefPennant,
        MeshInstance3D Hood, MeshInstance3D[] Sacks, MeshInstance3D[] Crates, OmniLight3D Lamp)
    {
        internal RoadCargo Cargo { get; set; }
        internal int Loads { get; set; }
    }
}
