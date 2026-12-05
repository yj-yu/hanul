using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal static readonly Color BoatWakeFoam = new("#aedcd0");
    private Node3D? _travellerBoat;
    private MeshInstance3D? _travellerWake;
    private StandardMaterial3D? _wakeMaterial;
    private ArrayMesh? _wakeMesh;
    private Vector2 _boatLastPoint;
    private float _boatHeading;
    private Mesh[]? _fieldBoatMeshes;
    private Material? _travelTimber;
    private Material? _travelStone;

    internal void AddFieldMilestone(Vector2 feet, Vector2 ahead)
    {
        Vector2 shoulder = ahead.Orthogonal();
        Vector2 at = feet + shoulder * 6.5f;
        var marker = new Node3D { Position = GroundSpatial(at), Rotation = Vector3.Up * TravelYaw(ahead) };
        _fortifications.AddChild(marker);
        Material stone = _travelStone ??= FieldMaterial(new Color("#817d66"));
        Material wood = TravelTimber();
        var cap = new CylinderMesh { Height = 1f, TopRadius = 0.38f, BottomRadius = 0.5f,
            RadialSegments = 7, Material = FieldMaterial(new Color("#969179")) };
        AddPiece(marker, new Vector3(0f, 0.75f, 0f), new Vector3(7f, 1.5f, 5f), stone);
        AddPiece(marker, new Vector3(0f, 4f, 0f), new Vector3(2.4f, 7f, 2.9f), stone);
        marker.AddChild(new MeshInstance3D { Mesh = cap, Position = Vector3.Up * 7.7f, Scale = new Vector3(3.3f, 1.4f, 3.3f) });
        AddPiece(marker, new Vector3(1.55f, 6.6f, 0.05f), new Vector3(6.2f, 1.4f, 1.35f), wood);
        float slant = 0.50f;
        AddPiece(marker, new Vector3(4.2f, 6.6f, 0.05f), new Vector3(1.75f, 1.23f, 1.25f), wood, slant);
    }

    internal void AddFieldLanding(Vector2 gate, Vector2 shore, Vector2 boat)
    {
        Vector2 forward = (shore - gate).Normalized();
        var landing = new Node3D { Position = GroundSpatial(gate), Rotation = Vector3.Up * TravelYaw(forward) };
        _fortifications.AddChild(landing);
        Material stone = _travelStone ??= FieldMaterial(new Color("#817d66"));
        float distance = Mathf.Clamp(WorldDistance(gate, shore), 5f, 30f) + 7.5f;
        int steps = Mathf.Clamp(Mathf.CeilToInt(distance / 2.8f), 4, 14);
        float plank = distance / steps;
        var boards = new List<Transform3D>(steps + 4);
        var ties = new List<Transform3D>(3);
        var footings = new List<Transform3D>(2);
        for (int i = 0; i < steps; i++)
        {
            float x = -3f + (i + 0.5f) * plank;
            float edge = (i % 3 - 1) * 0.21f;
            boards.Add(Box(new Vector3(x, 0.88f, 0f), new Vector3(plank - 0.16f, 0.67f, 10.5f + edge)));
        }

        float end = distance - 3.9f;
        for (int side = -1; side <= 1; side += 2)
        {
            float z = side * 4.2f;
            ties.Add(Box(new Vector3(end * 0.5f - 0.8f, 0.17f, z), new Vector3(distance, 0.86f, 1.31f)));
            boards.Add(Box(new Vector3(end, 0.45f, z), new Vector3(1.45f, 3.4f, 1.50f)));
            boards.Add(Box(new Vector3(end, 2.07f, z), new Vector3(1.92f, 0.48f, 1.90f)));
            footings.Add(Box(new Vector3(end * 0.48f, -0.75f, z), new Vector3(1.6f, 2.9f, 1.6f)));
        }
        ties.Add(Box(new Vector3(end - 0.62f, 0.23f, 0f), new Vector3(1.17f, 0.96f, 10.38f)));
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = TravelTimber() }, boards, landing);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#604d39")) }, ties, landing);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = stone }, footings, landing);
        var vessel = NewSmallBoat(Spatial(boat, 0.14f), TravelYaw(forward) + Mathf.Pi / 2f);
        _fortifications.AddChild(vessel);

        static Transform3D Box(Vector3 at, Vector3 size) => new(Basis.Identity.ScaledLocal(size), at);
    }

    internal Vector3 MoveTravellerBoat(Vector2 at, float animationTime, float delta, float wakeStrength)
    {
        if (_travellerBoat is not { } boat || !GodotObject.IsInstanceValid(boat) || boat.GetParent() != _fortifications)
        {
            _travellerBoat = NewSmallBoat(Spatial(at, 0.23f), Mathf.Pi * 0.18f);
            _travellerBoat.Scale = new Vector3(1.45f, 1.35f, 1.5f);
            Material timber = TravelTimber();
            AddPiece(_travellerBoat, new Vector3(6.3f, 11.1f, 0f), new Vector3(0.64f, 21.2f, 0.64f), timber);
            AddSailingCanvas(_travellerBoat, timber);
            _fortifications.AddChild(_travellerBoat);
            _travellerWake = new MeshInstance3D
            {
                Name = "TravellerWake",
                Mesh = _wakeMesh ??= BuildBoatWake(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            _fortifications.AddChild(_travellerWake);
            _boatLastPoint = at;
            _boatHeading = Mathf.Pi * 0.18f;
        }

        Vector2 movement = at - _boatLastPoint;
        if (movement.LengthSquared() > 0.003f)
        {
            _boatHeading = Mathf.LerpAngle(_boatHeading, TravelYaw(movement), 1f - Mathf.Exp(-9f * delta));
        }
        _boatLastPoint = at;
        float bob = 0.12f * Mathf.Sin(animationTime * 1.42f);
        _travellerBoat.Position = Spatial(at, 0.23f + bob);
        _travellerBoat.Rotation = new Vector3(Mathf.Sin(animationTime * 1.5f) * 0.020f, _boatHeading,
            Mathf.Sin(animationTime * 1.12f) * 0.016f);
        // The foam follows the heading but stays on the water while the hull rolls and pitches.
        _travellerWake!.Visible = wakeStrength > 0.005f;
        if (_travellerWake.Visible)
        {
            _travellerWake.Position = Spatial(at, 0.18f);
            _travellerWake.Rotation = Vector3.Up * _boatHeading;
            var tint = new Color(BoatWakeFoam, wakeStrength);
            if (_wakeMaterial!.AlbedoColor != tint)
            {
                _wakeMaterial.AlbedoColor = tint;
            }
        }
        return _travellerBoat.Transform * new Vector3(-9.5f, 1.2f, 0f);
    }

    private ArrayMesh BuildBoatWake()
    {
        _wakeMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            AlbedoColor = BoatWakeFoam,
        };
        var surface = FieldSurface();
        // Distance behind the hull, spread to one side, and opacity at the crest.
        Vector3[] profile =
        {
            new(14f, 4.5f, 0.05f), new(24f, 7f, 0.72f), new(33f, 11f, 0.60f),
            new(45f, 15f, 0.32f), new(58f, 18f, 0f),
        };
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 1; i < profile.Length; i++)
            {
                Vector3 a = profile[i - 1];
                Vector3 b = profile[i];
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    Point(a, 0);
                    Point(a, edge);
                    Point(b, 0);
                    Point(b, 0);
                    Point(a, edge);
                    Point(b, edge);
                }
            }

            void Point(Vector3 section, int edge)
            {
                surface.SetColor(new Color(1f, 1f, 1f, edge == 0 ? section.Z : 0f));
                surface.AddVertex(new Vector3(-section.X, 0f, side * (section.Y + edge * 2.1f)));
            }
        }
        return FinishFieldSurface(surface, _wakeMaterial);
    }

    private static void AddSailingCanvas(Node3D boat, Material timber)
    {
        var cloth = FieldSurface();
        cloth.SetMaterial(FieldMaterial(new Color("#b69c68")));
        const int panels = 5;
        const int sections = 6;
        for (int i = 0; i < panels; i++)
        {
            float from = i / (float)panels;
            float to = (i + 1) / (float)panels;
            for (int j = 0; j < sections; j++)
            {
                float left = j / (float)sections;
                float right = (j + 1) / (float)sections;
                AddQuad(cloth, Point(left, from), Point(right, from), Point(left, to), Point(right, to), flip: false);
            }
            Vector3 a = Point(0f, from);
            Vector3 b = Point(1f, from);
            AddPiece(boat, (a + b) * 0.5f - new Vector3(0f, 0f, 0.04f),
                new Vector3(a.DistanceTo(b) + 0.56f, 0.27f, 0.52f), timber);
        }
        cloth.GenerateNormals();
        boat.AddChild(new MeshInstance3D { Mesh = cloth.Commit() });

        static Vector3 Point(float across, float high)
        {
            float sweep = high * high * 0.9f;
            float x = Mathf.Lerp(-3.4f + high * 5.8f, 10.7f - high * 1.6f, across);
            float y = 6.8f + 13.9f * high + Mathf.Sin(Mathf.Pi * across) * 0.20f;
            float curve = Mathf.Sin(Mathf.Pi * across) * (0.40f + 1.25f * Mathf.Sin(Mathf.Pi * high));
            return new Vector3(x, y, sweep + curve);
        }
    }

    private Material TravelTimber() => _travelTimber ??= WeatheredTimber() ?? FieldMaterial(new Color("#8b7354"));

    private Node3D NewSmallBoat(Vector3 at, float yaw)
    {
        Material boards = TravelTimber();
        _fieldBoatMeshes ??= new Mesh[]
        {
            SampanHull(boards, trim: false),
            SampanHull(FieldMaterial(new Color("#a38257")), trim: true),
            SampanCover(FieldMaterial(new Color("#a38d5d")), ribs: false),
            SampanCover(FieldMaterial(new Color("#655440")), ribs: true),
        };
        var boat = new Node3D { Position = at, Rotation = Vector3.Up * yaw, Scale = Vector3.One * 0.91f };
        foreach (Mesh mesh in _fieldBoatMeshes)
        {
            boat.AddChild(new MeshInstance3D { Mesh = mesh });
        }
        return boat;
    }

    private static void AddPiece(Node3D parent, Vector3 at, Vector3 size, Material material, float slant = 0f) =>
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size, Material = material },
            Position = at,
            Rotation = Vector3.Back * slant,
        });

    private static float WorldDistance(Vector2 a, Vector2 b)
    {
        Vector2 direction = b - a;
        return new Vector2(direction.X, direction.Y * DepthScale).Length();
    }

    private static float TravelYaw(Vector2 ahead) => -Mathf.Atan2(ahead.Y * DepthScale, ahead.X);
}
