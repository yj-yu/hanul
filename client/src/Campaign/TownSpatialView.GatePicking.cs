using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Pick the wall and the two roof slopes separately. A single tall box above
    // the near eaves would also catch the eaves of a building on the next street.
    private readonly List<(Aabb Box, string Piece)> _gateRoofs = new();

    private void IndexGateRoofs(IReadOnlyList<Building> buildings, IReadOnlyList<(Vector2 Position, string Piece)> pieces, Vector2 gate)
    {
        _gateRoofs.Clear();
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

    internal string? GateRoofAt(FieldPickRay ray, ref float distance)
    {
        string? target = null;
        foreach (var (box, name) in _gateRoofs)
        {
            if (ray.Nearer(box, ref distance)) target = name;
        }
        return target;
    }
}
