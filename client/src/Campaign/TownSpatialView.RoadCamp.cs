using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private sealed record FireVisual(Node3D Root, Node3D Flame, OmniLight3D Glow, MeshInstance3D[] Smoke);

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
            _wayCampFire = BuildFire(_wayCamp, GroundSpatial(at + new Vector2(10f, 20f)) - centre);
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

        if (_trailFire is not { } fire || !AttachedToField(fire.Root))
        {
            _trailFire = BuildFire(_fortifications, GroundSpatial(at));
        }

        FireVisual current = _trailFire;
        current.Root.Position = GroundSpatial(at);
        current.Root.Show();
        AnimateFire(current, time, hour);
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
            if (LoadFixtureMesh(path) is not { } mesh)
            {
                return;
            }
            if (mesh.SurfaceGetMaterial(0) is BaseMaterial3D cloth)
            {
                cloth.VertexColorUseAsAlbedo = true;
            }
            _roadBedding = new MeshInstance3D { Name = "RoadsideBedding", Mesh = mesh };
            _fortifications.AddChild(_roadBedding);
        }
        _roadBedding!.Position = GroundSpatial(at, 0.12f);
        _roadBedding.Show();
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

    private FireVisual BuildFire(Node3D parent, Vector3 at)
    {
        var fire = new Node3D { Position = at };
        parent.AddChild(fire);
        var stones = new List<Transform3D>();
        for (int i = 0; i < 9; i++)
        {
            float angle = i * Mathf.Tau / 9f;
            Vector3 stone = new(3.75f * Mathf.Cos(angle), 0.36f + i % 2 * 0.17f, 3.55f * Mathf.Sin(angle));
            stones.Add(new Transform3D(new Basis(Vector3.Up, angle).ScaledLocal(new Vector3(2.7f, 1.55f, 2.25f)), stone));
        }
        AddFieldInstances(FieldOrb("#716555"), stones, fire, castShadows: false);
        Material logs = FieldMaterial(new Color("#554138"));
        for (int i = 0; i < 3; i++)
        {
            var wood = new Node3D { Rotation = Vector3.Up * (Mathf.Pi * i / 3f) };
            fire.AddChild(wood);
            AddPiece(wood, new Vector3(0f, 0.48f + i * 0.26f, 0f), new Vector3(6.05f, 0.92f, 1.48f), logs);
        }

        var flame = new Node3D { Position = Vector3.Up * 1.25f };
        fire.AddChild(flame);
        AddFlame("#d56f32", new Vector3(-1.2f, 2.3f, 0.15f), 4.3f, 2.2f, -0.20f);
        AddFlame("#e68a3f", new Vector3(1.05f, 2.65f, -0.20f), 5.3f, 2.4f, 0.22f);
        AddFlame("#eac16a", new Vector3(0f, 1.64f, 0.4f), 3.1f, 2.45f, 0.10f);
        var glow = new OmniLight3D
        {
            Position = Vector3.Up * 5f,
            LightColor = new Color("#f4a566"),
            OmniRange = 46f,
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
        return new FireVisual(fire, flame, glow, smoke);

        void AddFlame(string color, Vector3 position, float tall, float radius, float lean)
        {
            Color ember = new(color);
            var pigment = new StandardMaterial3D
            {
                AlbedoColor = ember,
                EmissionEnabled = true,
                Emission = ember,
                EmissionEnergyMultiplier = 0.48f,
            };
            flame.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { Height = tall, TopRadius = 0f, BottomRadius = radius, RadialSegments = 5, Material = pigment },
                Position = position,
                Rotation = new Vector3(lean * 0.53f, 0f, lean),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }

    private static void AnimateFire(FireVisual fire, float time, float hour)
    {
        float flicker = Mathf.Sin(time * 8.9f) * 0.12f + Mathf.Sin(time * 17.2f + 0.42f) * 0.055f;
        fire.Flame.Scale = new Vector3(1f - flicker * 0.4f, 1f + flicker, 1f - flicker * 0.4f);
        fire.Flame.Rotation = Vector3.Up * (time * 0.6f);
        float dusk = 1f - Mathf.SmoothStep(5f, 9f, hour) * (1f - Mathf.SmoothStep(17f, 21f, hour));
        fire.Glow.LightEnergy = (0.27f + 1.00f * dusk) * (1f + flicker);
        for (int i = 0; i < fire.Smoke.Length; i++)
        {
            float age = (time * 0.38f + i / (float)fire.Smoke.Length) % 1f;
            Vector3 offset = new(age * age * 9f + Mathf.Sin(time * 1.1f + i) * age * 0.9f,
                5f + age * 18f, age * 2f);
            float spread = (2.0f + age * 6.5f) * (1f - Mathf.SmoothStep(0.77f, 1f, age));
            fire.Smoke[i].Position = offset;
            fire.Smoke[i].Scale = Vector3.One * Mathf.Max(0.1f, spread);
        }
    }
}
