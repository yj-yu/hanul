using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal readonly record struct GateTarget(string Piece, TownLot? Lot = null);

    // Pick the wall and the two roof slopes separately. A single tall box above
    // the near eaves would also catch the eaves of a building on the next street.
    private readonly List<(Aabb Box, string Piece)> _gateRoofs = new();
    // The measured buildings occupy the first slots. Carts still use their
    // broad bounds. The gate and its piers append ordinary boxes afterwards.
    private readonly List<(GateTarget Target, TriangleMesh? Faces, Transform3D Local)> _gateBuildings = new();

    private void IndexGateRoofs(IReadOnlyList<Building> buildings, IReadOnlyList<(TownLot? Lot, string? Venue)> lots,
        Transform3D worldFromStreet, int firstPart)
    {
        var centres = new Dictionary<Vector2, GateTarget>();
        for (int i = 0; i < buildings.Count; i++)
        {
            var building = buildings[i];
            if (building.Shape is StructureShape.Tree or StructureShape.Garden) continue;
            var (lot, venue) = lots[i];
            var target = new GateTarget(venue ?? "house", lot);
            Vector3 foot = Spatial(building.Bounds.GetCenter());
            centres[new Vector2(foot.X, foot.Z)] = target;
            float width = building.Bounds.Size.X;
            float depth = building.Bounds.Size.Y * DepthScale;
            float eave = building.Eave;
            // Keep the gaps below open markets and around upper galleries.
            Box(0, 3, width, depth);
            if (!building.Open) Box(3, 3 + eave, width * .74f, depth * .70f);
            Box(eave - .75f, eave + 2.25f, width + 4, depth + 4);

            void Box(float bottom, float top, float w, float d)
            {
                var bounds = new Aabb(foot + new Vector3(-w * .5f, bottom, -d * .5f), new Vector3(w, top - bottom, d));
                _gateRoofs.Add((worldFromStreet * bounds, target.Piece));
                _gateBuildings.Add((target, null, default));
            }
        }

        // The roof and any upper gallery use the same centre as their lot.
        // Read both meshes before the field turns the whole street through
        // a quarter turn. Godot caches the triangle data on each shared mesh.
        int end = _fortifications.GetChildCount();
        for (int i = firstPart; i < end; i++)
        {
            if (_fortifications.GetChild(i) is not MeshInstance3D { Mesh: { } mesh } roof) continue;
            Vector3 at = roof.Position;
            if (!centres.TryGetValue(new Vector2(at.X, at.Z), out var target)) continue;
            var pose = worldFromStreet * roof.Transform;
            _gateRoofs.Add((pose * mesh.GetAabb(), target.Piece));
            _gateBuildings.Add((target, mesh.GenerateTriangleMesh(), pose.AffineInverse()));
        }
    }

    private void IndexGateRoofs(IReadOnlyList<Building> buildings, IReadOnlyList<(Vector2 Position, string Piece)> pieces, Vector2 gate)
    {
        _gateRoofs.Clear();
        _gateBuildings.Clear();
        int index = 0;
        foreach (var (_, name) in pieces)
        {
            if (!IsGateBuilding(name)) continue;
            Building b = buildings[index++];
            Vector3 foot = Spatial(b.Bounds.GetCenter());
            float width = b.Bounds.Size.X;
            float depth = b.Bounds.Size.Y * DepthScale;
            float top = b.RoofHeight;
            float eave = b.Eave + b.Gallery;
            Add(foot, name, 0, eave, width - 2, depth - 2);
            Add(foot, name, eave - 1, Mathf.Lerp(eave, top, .5f), width + 5, depth + 5);
            Add(foot, name, Mathf.Lerp(eave, top, .5f), top, width, depth * .52f);
        }
        // The measured arch indexes its own lintel and piers, even with no houses.
        if (SurveyedSideGate != null && (buildings.Count == 0 || buildings[0].RoofStyle == "curved_tile")) return;
        if (buildings.Count > 0 && buildings[0].RoofStyle == "curved_tile")
        {
            Vector3 porch = FieldGateFront(gate);
            Add(porch, "gate", 0, 37, 72, 41);
            Add(porch, "gate", 37, 59, 56, 32);
            foreach (float side in new[] { -1f, 1f })
            {
                Add(Spatial(gate + new Vector2(side * 113f, -7f)), "gate", 0, 39, 30, 27);
                Add(Spatial(gate + new Vector2(side * 70f, -5f)), "gate", 0, 15, 92, 15);
            }
        }
        else Add(Spatial(gate), "gate", 0, GateRidge, 48, 24);

        void Add(Vector3 foot, string name, float bottom, float top, float width, float depth) =>
            _gateRoofs.Add((new Aabb(foot + new Vector3(-width / 2, bottom, -depth / 2),
                new Vector3(width, top - bottom, depth)), name));
    }

    internal GateTarget? GateRoofAt(FieldPickRay ray, ref float distance, float gateCut = 0f)
    {
        GateTarget? target = null;
        // Test foreground furniture and the wall first. Only visit the
        // triangles of a roof whose bounds still intersect the visible ray.
        GateFurnishingInFront(ray, ref distance);
        for (int i = _gateRoofs.Count - 1; i >= 0; i--)
        {
            var (box, name) = _gateRoofs[i];
            float reach = distance;
            if (!ray.Nearer(box, ref reach)) continue;
            if (i >= _gateBuildings.Count && name == "gate" && reach < gateCut) continue;
            if (i < _gateBuildings.Count)
            {
                var (entry, faces, local) = _gateBuildings[i];
                if (faces != null)
                {
                    // Preserve camera depth through the nonuniform roof scale.
                    Vector3 origin = local * ray.Origin;
                    Vector3 step = local.Basis * ray.Direction;
                    using var hit = faces.IntersectSegment(origin + step * CameraNear, origin + step * distance);
                    if (hit.Count == 0) continue;
                    reach = (hit["position"].AsVector3() - origin).Dot(step) / step.LengthSquared();
                    if (reach >= distance) continue;
                }
                target = entry;
            }
            else target = new GateTarget(name);
            distance = reach;
        }
        return target;
    }
}
