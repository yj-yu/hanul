using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private GateSurvey? SurveyedSideGate => _fieldSurvey is { Inward.X: not 0 } survey ? survey : null;

    private void AddApproachCrops(GateSurvey survey, Material stone, Material timber, bool irrigated)
    {
        if (survey.Crops.Count == 0) return;
        int start = _fortifications.GetChildCount();
        AddFarmland(survey.Crops, stone, timber, irrigated);
        // Turn all ground meshes, water, seedlings and sluices as one.
        // Generating in field axes would change both rows and crop density.
        Basis turn = new(Vector3.Up, Mathf.Pi * .5f * survey.Inward.X);
        Transform3D frame = new(turn, Spatial(survey.Front, -Deck) - turn * Spatial(survey.Centre));
        for (int i = start; i < _fortifications.GetChildCount(); ++i)
        {
            Node3D part = _fortifications.GetChild<Node3D>(i);
            part.Transform = frame * part.Transform;
        }
    }

    // In the field the near face of an east/west wall runs along X. Copy
    // only its cells inside LayTown's footprint, including any stepped corners.
    private void AddSurveyedGateFront(GateSurvey survey, Vector2 rear, List<Transform3D> masonry, List<Transform3D> caps)
    {
        const int tile = TownGround.Tile;
        const float half = 124f;
        float cell = tile * DepthScale;
        Vector3 front = Spatial(survey.Front);
        float back = Spatial(rear).Z;
        Block(masonry, Spatial(rear), 6.5f, new(242f, 13f, 8f));
        Block(caps, Spatial(rear), 14f, new(244f, 2f, 11f));
        Pick(Spatial(rear), 0f, 15f, 244f, 11f);
        var pier = GatePierSize(tile);
        var coping = GateCopingSize(tile);

        // Keep the passage below the lintel clear for picking people and carts.
        Pick(front, 19.5f, 37f, survey.Span + 24f, 41f);
        Pick(front, 37f, 59f, GateGalleryWidth(survey.Span) + 15f, 32f);

        float left = rear.X - half, right = rear.X + half;
        float a = survey.ToTown(new Vector2(left, survey.Front.Y)).Y;
        float b = survey.ToTown(new Vector2(right, survey.Front.Y)).Y;
        int first = Mathf.FloorToInt(Mathf.Min(a, b) / tile);
        int last = Mathf.FloorToInt(Mathf.Max(a, b) / tile);
        float leftEnd = float.PositiveInfinity, rightEnd = float.PositiveInfinity;
        for (int y = first; y <= last; ++y)
        for (int x = survey.Arch.X; survey.Plan.InBounds(x, y); x += survey.Inward.X)
        {
            Vector2 point = survey.ToField(new Vector2(x + .5f, y + .5f) * tile);
            Vector3 at = Spatial(point);
            if (at.Z <= back) break;
            TownTile kind = survey.Plan[x, y];
            // As in AddTownPerimeter only low arches widen the cutaway.
            if (kind == TownTile.Gate && !GateSurvey.IsSideOpening(survey.Plan, x, y))
                _gateSteps.Add(point);
            if (kind is not (TownTile.Wall or TownTile.Tower)) continue;
            // The two arch piers have already been widened away from the opening.
            if (x == survey.Arch.X && Mathf.Abs(at.X - front.X) < survey.Span * .5f + cell) continue;

            bool tower = kind == TownTile.Tower;
            Vector3 size = tower ? pier : new Vector3(cell, 13f, tile);
            float lo = Mathf.Max(left, at.X - size.X * .5f);
            float hi = Mathf.Min(right, at.X + size.X * .5f);
            if (hi <= lo) continue;
            if (lo <= left + 4f) leftEnd = Mathf.Min(leftEnd, at.Z);
            if (hi >= right - 4f) rightEnd = Mathf.Min(rightEnd, at.Z);
            at.X = (lo + hi) * .5f;
            size.X = hi - lo;
            Vector3 cap = new(Mathf.Min(coping.X, size.X + 1f), coping.Y, coping.Z);
            Block(masonry, at, size.Y * .5f, size);
            Block(caps, at, size.Y + 1f, cap);
            Pick(at, 0, size.Y + 2f, Mathf.Max(size.X, cap.X), Mathf.Max(size.Z, cap.Z));
        }
        ReturnWall(left + 4f, leftEnd);
        ReturnWall(right - 4f, rightEnd);

        // Only close an edge the real wall reaches. A corner that turned
        // inland within the field already has its own return.
        void ReturnWall(float x, float end)
        {
            // Butt against the end faces instead of overlapping coplanar
            // glazed tiles now that both runs meet at the same height.
            if (!float.IsFinite(end)) return;
            float start = back + 4f, stop = end - tile * .5f;
            if (stop <= start) return;
            Vector3 at = new(x, 0, (stop + start) * .5f);
            Block(masonry, at, 6.5f, new(8f, 13f, stop - start));
            float length = end - coping.Z * .5f - (back + 5.5f);
            if (length > 0f)
                Block(caps, new(x, 0, back + 5.5f + length * .5f), 14f, new(10f, 2f, length));
            Pick(at, 0, 15f, 10f, stop - start);
        }

        static void Block(List<Transform3D> pieces, Vector3 at, float height, Vector3 size) =>
            pieces.Add(new Transform3D(Basis.Identity.ScaledLocal(size), at + Vector3.Up * height));

        void Pick(Vector3 at, float bottom, float top, float width, float depth) =>
            _gateRoofs.Add((new Aabb(at + new Vector3(-width * .5f, bottom, -depth * .5f),
                new Vector3(width, top - bottom, depth)), "gate"));
    }
}
