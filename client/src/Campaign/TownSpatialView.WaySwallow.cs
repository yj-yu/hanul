using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private sealed record WaySwallow(MeshInstance3D Body, MeshInstance3D Left, MeshInstance3D Right,
        MeshInstance3D TowerKnot, MeshInstance3D CottageKnot, StandardMaterial3D Paper)
    {
        public float Moonlight = -1f;
    }

    private WaySwallow? _waySwallow;
    private const float SwallowHeight = 20f;
    internal Vector2 SwallowFlightPoint(Vector2 feet) => ProjectToView(GroundActorSpatial(feet, SwallowHeight));

    // The same world-space point used by the mesh, including bridge crown, bob and camera orbit.
    internal Vector2? WaySwallowPoint => Visible && _waySwallow is { Body.Visible: true } bird
        && !_camera.IsPositionBehind(bird.Body.Position) ? ProjectToView(bird.Body.Position) : null;

    // Stage between BeginFrame and EndFrame so the contact uses the field's existing shadow pool.
    internal void ShowWaySwallow(Vector2 feet, Vector2 direction, float seconds, bool still, bool? tower = null,
        float rise = 0f, float scale = 1f)
    {
        WaySwallow bird = _waySwallow ??= BuildWaySwallow();
        // Keep the ivory folds visible over a moonlit road without lighting the ground.
        if (bird.Moonlight != _nightStrength)
        {
            bird.Moonlight = _nightStrength;
            bird.Paper.EmissionEnergyMultiplier = .24f + .66f * _nightStrength;
        }
        // A short pair of beats lifts the paper. The wings open out for the longer glide back down.
        float phase = still ? 0f : seconds * 3.4f;
        float lift = Mathf.Sin(phase);
        float beat = Mathf.Sin(phase * 4f) * Mathf.SmoothStep(-0.4f, 0.6f, Mathf.Cos(phase));
        float wing = 0.14f + 0.32f * beat;
        float yaw = direction.IsZeroApprox() ? 0f : Mathf.Atan2(-direction.X, -direction.Y * DepthScale);
        bird.Body.Position = GroundActorSpatial(feet, SwallowHeight + rise + lift * 1.6f);
        bird.Body.Scale = Vector3.One * scale;
        bird.Body.Rotation = new Vector3(still ? 0f : 0.09f * Mathf.Cos(phase), yaw, lift * 0.08f);
        bird.Left.Rotation = Vector3.Back * -wing;
        bird.Right.Rotation = Vector3.Back * wing;
        bird.TowerKnot.Visible = tower == true;
        bird.CottageKnot.Visible = tower == false;
        bird.Body.Show();
        AddContact(feet, field: true, scale: (0.70f - lift * 0.07f) * scale);
    }

    internal void HideWaySwallow() => _waySwallow?.Body.Hide();

    private WaySwallow BuildWaySwallow()
    {
        var paper = FabricMaterial();
        paper.DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon;
        paper.EmissionEnabled = true;
        paper.EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply;
        paper.Emission = Colors.White;
        var ivory = new Color("#fff4cc");
        var honey = new Color("#eb9a39");
        var ink = new Color("#134555");
        var teal = new Color("#1cb7ac");
        Vector3 beak = new(0f, 0.4f, -8f);
        Vector3 crown = new(0f, 2.1f, -3.2f);
        Vector3 belly = new(0f, -1.9f, -1.6f);
        Vector3 tail = new(0f, 0.2f, 4.5f);
        using var sheet = FieldSurface();
        foreach (int side in new[] { -1, 1 })
        {
            Vector3 cheek = new(side * 1.8f, 0f, -3.2f);
            Vector3 hip = new(side * 1.4f, 0f, 2.1f);
            Fold(sheet, beak, cheek, crown, honey);
            Fold(sheet, beak, belly, cheek, ink);
            Fold(sheet, crown, cheek, hip, ivory);
            Fold(sheet, cheek, belly, hip, honey);
            Fold(sheet, crown, hip, tail, teal);
            Fold(sheet, hip, belly, tail, ink);
            // Two long streamers bend down behind the body and turn up again at their tips.
            Vector3 split = new(side * 0.5f, -1.5f, 7.4f);
            Vector3 outer = new(side * 3.6f, -0.8f, 7.8f);
            Vector3 tip = new(side * 5.2f, 0.35f, 12.8f);
            Fold(sheet, hip, outer, tail, teal);
            Fold(sheet, tail, outer, split, ink);
            Fold(sheet, split, outer, tip, teal);
        }
        // A travelling actor belongs to the viewport. PresentField clears the scenery container.
        MeshInstance3D body = Part(sheet, _viewport);
        return new WaySwallow(body, Wing(-1), Wing(1), Knot(true), Knot(false), paper);

        MeshInstance3D Wing(int side)
        {
            using var wing = FieldSurface();
            Vector3 root = new(0f, 0f, -3.2f);
            Vector3 back = new(0f, 0f, 2.1f);
            Vector3 elbow = new(side * 5.4f, 1.4f, -4.5f);
            Vector3 crease = new(side * 5.7f, 1.9f, -2.6f);
            Vector3 hem = new(side * 4.9f, 0.1f, 0.6f);
            Vector3 tip = new(side * 11.2f, 0.3f, 3.5f);
            Fold(wing, root, elbow, crease, honey);
            Fold(wing, root, crease, back, ivory);
            Fold(wing, back, crease, hem, new Color("#ffcb62"));
            Fold(wing, elbow, tip, crease, honey);
            Fold(wing, crease, tip, hem, ivory);
            var node = Part(wing, body);
            node.Position = Vector3.Right * (side * 1.4f);
            return node;
        }

        MeshInstance3D Knot(bool tower)
        {
            using var knot = FieldSurface();
            var silk = new Color(tower ? "#ffbc24" : "#21f3cf");
            var glint = new Color(tower ? "#fff596" : "#adffed");
            Vector3 centre = new(0f, 1.7f, 4.8f);
            Vector3 tuck = new(0f, -0.7f, 6.8f);
            foreach (int side in new[] { -1, 1 })
            {
                // A tall crown and a wide bow are distinguishable even without their dyes.
                Vector3 loop = tower ? new(side * 2.6f, 3.7f, 5.5f) : new(side * 4.6f, 1.2f, 4f);
                Vector3 rim = new(side * 3.2f, 0.3f, 7.4f);
                Fold(knot, tail, centre, loop, silk);
                Fold(knot, centre, loop, rim, glint);
                Fold(knot, centre, rim, tuck, silk);
            }
            return Part(knot, body);
        }

        MeshInstance3D Part(SurfaceTool surface, Node parent)
        {
            var node = new MeshInstance3D
            {
                Mesh = FinishFieldSurface(surface, paper),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided,
            };
            parent.AddChild(node);
            return node;
        }

        static void Fold(SurfaceTool surface, Vector3 a, Vector3 b, Vector3 c, Color colour)
        {
            surface.SetColor(colour);
            surface.SetNormal((c - a).Cross(b - a).Normalized());
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
        }
    }
}
