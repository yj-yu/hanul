using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly TrainingCourt _trainingCourt = new();

    private void AddTrainingYard(Rect2 lot, Material stone, Material timber, Material straw,
        (Rect2 Patch, Transform3D Frame, GateTarget Door)? gate = null)
    {
        Rect2? gatePatch = gate?.Patch;
        Vector2 centre = lot.GetCenter();
        Vector2 floor = lot.Size - new Vector2(4f, 4f);
        var edging = new List<Transform3D>();
        // One worn ring on both sides of the gate. A bank can clip the
        // ground without moving the chalk line or stretching its texture.
        var patch = gatePatch ?? lot.Grow(-2f);
        var ground = _trainingCourt.Ground(floor, new Rect2(patch.Position - centre, patch.Size));
        var mesh = new PlaneMesh { Size = new Vector2(patch.Size.X, patch.Size.Y * DepthScale), Material = ground };
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = mesh,
            Position = Spatial(patch.GetCenter(), Deck + 0.09f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        var frames = new List<Transform3D>();
        var targets = new List<Transform3D>();
        var ties = new List<Transform3D>();
        // Leave the middle of every side open, since the same lot can face any direction.
        for (int edge = 0; edge < 4; edge++)
        {
            bool horizontal = edge % 2 == 0;
            float side = edge < 2 ? -1f : 1f;
            Vector2 along = horizontal ? Vector2.Right : Vector2.Down;
            Vector2 across = horizontal ? Vector2.Down : Vector2.Right;
            float length = horizontal ? floor.X : floor.Y;
            float reach = (horizontal ? floor.Y : floor.X) * 0.5f - 0.7f;
            Vector2 mid = centre + across * (reach * side);
            var direction = new Basis(Vector3.Up, horizontal ? 0f : Mathf.Pi * 0.5f);
            float unit = horizontal ? 1f : DepthScale;
            var half = along * 2.375f + across * (horizontal ? .725f / DepthScale : .725f);
            for (float here = -length * 0.5f + 3f; here < length * 0.5f - 1f; here += 5.3f)
            {
                if (Mathf.Abs(here) < 9.5f)
                {
                    continue;
                }
                if (gatePatch is { } rim && !rim.Grow(.25f).Encloses(new Rect2(mid + along * here - half, half * 2f)))
                    continue;
                float rise = 0.38f + TownGround.Hash((int)(here * 8f), edge, 119) % 4 * 0.14f;
                edging.Add(new Transform3D(direction.ScaledLocal(new Vector3(4.75f * unit, rise, 1.45f)),
                    Spatial(mid + along * here, Deck + rise * 0.38f)));
            }
        }

        // Dummies sit back from the boundary and outside the central practice ring.
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 at = centre + new Vector2(side * floor.X * 0.30f, -floor.Y * 0.33f);
            var footprint = new Vector2(4.05f, 1.8f / DepthScale);
            if (gatePatch is { } court && !court.Encloses(new Rect2(at - footprint, 2f * footprint))) continue;
            frames.Add(At(at, .6f, new Vector3(5.3f, 1.2f, 3.6f)));
            frames.Add(At(at, 4.3f, new Vector3(1.45f, 8.5f, 1.45f)));
            frames.Add(At(at, 6.1f, new Vector3(8.1f, 1.4f, 1.45f)));
            targets.Add(At(at, 6.45f, new Vector3(4.6f, 4.7f, 3.25f)));
            targets.Add(At(at, 9.5f, new Vector3(2.9f, 2.75f, 2.6f)));
            ties.Add(At(at, 5.5f, new Vector3(4.35f, 1.25f, 3.25f)));
        }

        AddDummies(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(TrainingCourt.Sash) }, ties);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = stone }, edging, castShadows: false);
        AddDummies(new BoxMesh { Size = Vector3.One, Material = timber }, frames);
        AddDummies(new CylinderMesh { Height = 1f, TopRadius = 0.37f, BottomRadius = 0.49f, RadialSegments = 8, Material = straw }, targets);

        // A low ray through a dummy's head can land beyond the yard. Use
        // just the rendered parts, leaving the gaps under the arms open.
        void AddDummies(Mesh mesh, List<Transform3D> parts)
        {
            AddFieldInstances(mesh, parts);
            if (gate is not { } outside || parts.Count == 0) return;
            var bounds = mesh.GetAabb();
            var faces = mesh.GenerateTriangleMesh();
            foreach (var part in parts)
            {
                Transform3D pose = outside.Frame * part;
                _gateRoofs.Add((pose * bounds, outside.Door.Piece));
                _gateBuildings.Add((outside.Door, faces, pose.AffineInverse()));
            }
        }
    }

    private void AddGardenPond(Rect2 lot, Material stone, Material clay, Material reeds, string? culture)
    {
        Vector2 centre = lot.GetCenter();
        Vector2 radii = (lot.Size - new Vector2(9f, 9f)) * 0.5f;
        float phase = TownGround.Hash((int)centre.X, (int)centre.Y, 271) % 31 * 0.202f;
        const int sides = 24;
        var edge = new Vector2[sides];
        var water = FieldSurface();
        var bed = FieldSurface();
        var rocks = new List<Transform3D>();
        var plants = new List<Transform3D>();
        var leafFans = new List<Transform3D>();
        var pads = new List<Transform3D>();
        var clusters = new List<Transform3D>();
        (string waterTone, string leafTone, string fanTone, int drifts) = culture switch
        {
            "haein_tidecourt" => ("#29636a", "#52765e", "#78875f", 2),
            "amanagi" => ("#365966", "#637f56", "#ab8b60", 2),
            "solbaram_greatwood" or "mahadipa" => ("#3b5c48", "#577946", "#788745", 4),
            _ => ("#305c57", "#677c50", "#8a8555", 3),
        };
        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.Tau / sides;
            float shape = 0.92f + Mathf.Sin(angle * 2 + phase) * 0.063f + Mathf.Sin(angle * 3f - phase) * 0.055f;
            edge[i] = Vector2.FromAngle(angle) * radii * shape;
        }

        for (int i = 0; i < sides; i++)
        {
            Vector2 near = edge[i];
            Vector2 next = edge[(i + 1) % sides];
            FieldVertex(bed, centre, Deck + 0.04f);
            FieldVertex(bed, centre + near * 1.12f, Deck + 0.04f);
            FieldVertex(bed, centre + next * 1.12f, Deck + 0.04f);
            water.SetColor(new Color(1f, 0f, 0f));
            FieldVertex(water, centre, Deck + 0.21f);
            water.SetColor(Colors.Black);
            FieldVertex(water, centre + near, Deck + 0.21f);
            water.SetColor(Colors.Black);
            FieldVertex(water, centre + next, Deck + 0.21f);

            uint hash = TownGround.Hash(i, (int)centre.X, 687);
            Vector2 mid = (near + next) * 0.5f;
            if (hash % 6 != 4)
            {
                float width = near.DistanceTo(next) * 1.18f;
                float height = 0.8f + hash % 5 * 0.24f;
                var angle = new Basis(Vector3.Up, -(next - near).Angle());
                rocks.Add(new Transform3D(angle.ScaledLocal(new Vector3(width, height, 2.1f + hash % 2)),
                    Spatial(centre + mid * 1.02f, Deck + height * 0.40f)));
            }
            if (hash % 8 == 3)
            {
                Vector2 tangent = (next - near).Normalized();
                leafFans.Add(new Transform3D(new Basis(Vector3.Up, -tangent.Angle())
                    .ScaledLocal(new Vector3(4.8f, 3.1f + hash % 3, 4.1f)), Spatial(centre + mid * 1.12f, Deck + 0.05f)));
                for (int stem = -2; stem <= 2; stem++)
                {
                    float height = 2.3f + (hash + (uint)(stem + 2)) % 4 * 0.67f;
                    plants.Add(At(centre + mid * 1.09f + tangent * stem * 0.71f, height * 0.5f,
                        new Vector3(0.49f, height, 0.59f)));
                }
            }
        }

        // Keep open water through the centre and gather pads into small drifts.
        for (int drift = 0; drift < drifts; drift++)
        {
            float angle = phase + drift * 2.40f;
            Vector2 direction = Vector2.FromAngle(angle);
            Vector2 anchor = centre + direction * radii * (drift % 2 == 0 ? 0.56f : 0.69f);
            for (int i = 0; i < 3; i++)
            {
                float size = 2.3f + i * 0.45f;
                Vector2 at = anchor + (i - 1) * 2.4f * direction.Orthogonal();
                var turn = new Basis(Vector3.Up, angle + i * 1.71f);
                (i == 1 ? clusters : pads).Add(new Transform3D(turn.ScaledLocal(new Vector3(size, 0.37f, size)),
                    Spatial(at, Deck + 0.26f)));
            }
        }

        AddFieldSurface(bed, clay);
        AddFieldSurface(water, WaterMaterial(new Color(waterTone), hasShore: true));
        AddFieldInstances(new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 7, Rings = 4, Material = stone }, rocks);
        AddFieldInstances(new CylinderMesh { Height = 1f, TopRadius = 0.12f, BottomRadius = 0.5f, RadialSegments = 5, Material = reeds }, plants);
        AddPondPlants("kaykit-shore-fan", fanTone, leafFans);
        AddPondPlants("kaykit-lily-pad", leafTone, pads);
        AddPondPlants("kaykit-lily-cluster", leafTone, clusters);

        void AddPondPlants(string name, string hue, List<Transform3D> copies)
        {
            if (copies.Count != 0 && PropMeshes.Load(name, FieldMaterial(new Color(hue))) is { } mesh)
            {
                AddFieldInstances(mesh, copies, castShadows: false);
            }
        }
    }

    private static Transform3D At(Vector2 point, float height, Vector3 size) =>
        new(Basis.Identity.ScaledLocal(size), Spatial(point, height));
}
