using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddTideCourtMarketShades(IReadOnlyList<Building> buildings, Material timber)
    {
        var cloth = new List<Transform3D>();
        var stays = new List<Transform3D>();
        var brass = new List<Transform3D>();
        foreach (Building building in buildings)
        {
            if (building.Shape != StructureShape.Market)
            {
                continue;
            }

            Vector2 front = building.Facing switch
            {
                Facing.North => Vector2.Up,
                Facing.East => Vector2.Right,
                Facing.West => Vector2.Left,
                _ => Vector2.Down,
            };
            Rect2 lot = building.Bounds;
            Vector2 face = lot.GetCenter() + front * (lot.Size * 0.51f + Vector2.One * 1.9f);
            float span = front.X == 0f ? lot.Size.X : lot.Size.Y * DepthScale;
            float width = Mathf.Min(31f, span * 0.74f);
            var basis = new Basis(Vector3.Up, Mathf.Atan2(front.X, front.Y));
            Vector3 anchor = Spatial(face, building.Eave - 6.4f);
            cloth.Add(new Transform3D(basis.ScaledLocal(new Vector3(width / 17.1f, 0.62f, 0.86f)), anchor));
            var bar = new Transform3D(basis.ScaledLocal(new Vector3(width + 1.6f, 0.69f, 0.83f)),
                anchor + basis * new Vector3(0f, 7.72f, 5.86f));
            stays.Add(bar);

            // Keep the opening between the two stays as wide as the original market entrance.
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * width * 0.46f;
                Vector3 start = anchor + basis * new Vector3(x, 3.0f, -3.2f);
                Vector3 end = anchor + basis * new Vector3(x, 7.7f, 5.75f);
                Vector3 axis = (end - start).Normalized();
                var hanger = new Basis(basis.X, axis.Cross(basis.X), axis)
                    .ScaledLocal(new Vector3(0.72f, 0.72f, start.DistanceTo(end)));
                stays.Add(new Transform3D(hanger, (start + end) * 0.5f));
                brass.Add(new Transform3D(basis.ScaledLocal(new Vector3(0.95f, 1.42f, 0.87f)),
                    end + Vector3.Down * 0.77f));
            }
        }

        if (cloth.Count != 0)
        {
            AddFieldInstances(StallAwning(new Color("#558f91"), new Color("#e0ac70")), cloth);
            AddFieldInstances(new BoxMesh { Material = timber }, stays);
            AddFieldInstances(new BoxMesh { Material = FieldMaterial(new Color("#b68b57")) }, brass, castShadows: false);
        }
    }
}
