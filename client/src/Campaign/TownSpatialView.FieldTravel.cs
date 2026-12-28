using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal static readonly Color BoatWakeFoam = new("#aedcd0");
    private Node3D? _travellerBoat;
    private TravellerRig? _travellerRig;
    private MeshInstance3D? _travellerWake;
    private StandardMaterial3D? _wakeMaterial;
    private ArrayMesh? _wakeMesh;
    private Vector2 _boatLastPoint;
    private float _boatHeading;
    private Mesh[]? _fieldBoatMeshes;
    private Material? _travelTimber;
    private Material? _travelStone;

    internal Vector2 AddFieldMilestone(Vector2 feet, Vector2 ahead, Func<Vector2, bool>? clear = null)
    {
        Vector2 at = SwallowRoostFoot(feet, ahead, clear);
        _fortifications.AddChild(new MeshInstance3D
        {
            Position = GroundActorSpatial(at),
            Rotation = Vector3.Up * TravelYaw(ahead),
            Mesh = _swallowRoostMesh ??= BuildSwallowRoost(),
        });
        return at;
    }

    /// <summary>Both craft and pier use their actual local axes. Keep the ray
    /// parameter in camera units when undoing the boat's nonuniform scale.</summary>
    internal readonly record struct Landing(Vector2 Feet, Transform3D IntoBoat, Transform3D IntoPier, float Length)
    {
        private static readonly Aabb[] Vessel =
        [
            new(new(-16f, 0f, -5f), new(32f, 4.7f, 10f)),            // hull
            new(new(-5.3f, 2.6f, -3.9f), new(10.6f, 4.5f, 7.8f)),    // deck cover
            new(new(-5.6f, 6.7f, -.6f), new(17f, 11.5f, 2.8f)),      // lowered sail
            new(new(7.2f, 1f, -.65f), new(1.2f, 26.7f, 1.3f)),       // mast
            new(new(-1.2f, 23.5f, -1.5f), new(9.6f, 4.2f, 1.8f)),   // pennant
            new(new(12.1f, 5.7f, -1.6f), new(3.2f, 4.1f, 3.2f)),    // lantern
        ];

        internal bool Nearer(FieldPickRay ray, ref float nearest)
        {
            FieldPickRay Local(Transform3D inv) => new(inv * ray.Origin, inv.Basis * ray.Direction, ray.Far);
            bool hit = Local(IntoPier).Nearer(new Aabb(new(-3f, -.3f, -5.5f), new(Length, 2.6f, 11f)), ref nearest);
            var local = Local(IntoBoat);
            foreach (Aabb box in Vessel) hit |= local.Nearer(box, ref nearest);
            return hit;
        }
    }

    // Moor with the stern by the pier so a traveller coming down the
    // middle of the lane is not hidden by the sail at the default angle.
    private const float PierBeyondShingle = 32f;
    private static Vector3 LandingBerth(Vector2 gate, Vector2 shore) =>
        Spatial(shore) + new Basis(Vector3.Up, TravelYaw(shore - gate)) * new Vector3(PierBeyondShingle + 5.7f, .23f, -18f);

    internal static bool FitsLanding(Vector2 gate, Vector2 shore, Func<Vector2, bool> wet)
    {
        Vector3 berth = LandingBerth(gate, shore);
        var frame = new Basis(Vector3.Up, TravelYaw(shore - gate));
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 end = berth + frame * new Vector3(-7.5f, 0f, side * 23.2f);
            if (!wet(new(end.X, end.Z / DepthScale))) return false;
        }
        return true;
    }

    internal Landing AddFieldLanding(Vector2 gate, Vector2 shore)
    {
        Vector2 forward = (shore - gate).Normalized();
        var landing = new Node3D { Position = GroundSpatial(gate), Rotation = Vector3.Up * TravelYaw(forward) };
        _fortifications.AddChild(landing);
        Material stone = _travelStone ??= FieldMaterial(new Color("#817d66"));
        // The shingle continues under the first waves. Reach past it and
        // tie the hull across the last two posts, clear of the walking lane.
        float distance = WorldDistance(gate, shore) + PierBeyondShingle;
        int steps = Mathf.Clamp(Mathf.CeilToInt(distance / 2.8f), 4, 26);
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
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#b88853")) }, boards, landing);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#604d39")) }, ties, landing);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = stone }, footings, landing);
        // A low lamp on the outer bollard leaves the walking lane in view.
        _gateLights.Add(new Transform3D(landing.Basis.ScaledLocal(Vector3.One * .67f),
            landing.Transform * new Vector3(end - 1f, 1.15f, 5f)));
        Vector3 berth = LandingBerth(gate, shore);
        var vessel = NewSmallBoat(berth, TravelYaw(forward) + Mathf.Pi / 2f);
        RigMooredBoat(vessel);
        _fortifications.AddChild(vessel);
        return new Landing(new(berth.X, berth.Z / DepthScale), vessel.Transform.AffineInverse(),
            landing.Transform.AffineInverse(), distance);

        static Transform3D Box(Vector3 at, Vector3 size) => new(Basis.Identity.ScaledLocal(size), at);
    }

    internal Vector3 MoveTravellerBoat(Vector2 at, float animationTime, float delta, float wakeStrength, Vector2? course = null)
    {
        // A crossing has a bearing even on a paused frame or before the next travel tick.
        // Use the same field-to-world projection as the landing and free steering.
        float? courseYaw = course is { } bearing && bearing.IsFinite() && bearing != Vector2.Zero
            ? TravelYaw(bearing) : null;
        if (_travellerBoat is not { } boat || !GodotObject.IsInstanceValid(boat) || boat.GetParent() != _fortifications)
        {
            _boatHeading = courseYaw ?? Mathf.Pi * 0.18f;
            _travellerBoat = NewSmallBoat(Spatial(at, 0.23f), _boatHeading);
            _travellerBoat.Scale = TravellerScale;
            (_travellerRig ??= new TravellerRig()).Fit(_travellerBoat, _fortifications);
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
        }

        Vector2 movement = at - _boatLastPoint;
        if (courseYaw is { } heading)
        {
            _boatHeading = heading;
        }
        else if (movement.LengthSquared() > 0.003f)
        {
            _boatHeading = Mathf.LerpAngle(_boatHeading, TravelYaw(movement), 1f - Mathf.Exp(-9f * delta));
        }
        _boatLastPoint = at;
        if (Ui.UiFx.Still || GameOptions.LowGraphics) animationTime = 0f;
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
        Transform3D hull = _travellerBoat.Transform;
        _travellerRig!.Place(hull, _boatHeading, _camera, _nightStrength, _lastDaylight);
        return hull * new Vector3(-9.5f, 1.2f, 0f);
    }

    private static StandardMaterial3D RippleMaterial(Color tint) => new()
    {
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        AlbedoColor = tint,
    };

    private ArrayMesh BuildBoatWake()
    {
        _wakeMaterial = RippleMaterial(BoatWakeFoam);
        using var surface = FieldSurface();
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
