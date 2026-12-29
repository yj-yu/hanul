using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private bool HasFieldGate => _fieldGateArms != null || _fieldSurvey is { South: true };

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

    // Work in spatial XZ units after the quarter turn. The survey can end
    // partway across a cell, but never adds a corner missing from the plan.
    private void AddSurveyedGateFront(GateSurvey survey, List<Transform3D> masonry, List<Transform3D> caps)
    {
        const int tile = TownGround.Tile;
        Vector3 front = Spatial(survey.Front);
        // Keep the passage below the lintel clear for picking people and carts.
        bool south = survey.South;
        // South gates already own exact boxes from CollectGateFittings.
        if (!south)
        {
            Pick(front, 19.5f, 37f, survey.Span + 24f, 41f);
            Pick(front, 37f, 59f, GateGalleryWidth(survey.Span) + 15f, 32f);
        }

        Rect2 ward = survey.GateWard;
        if (!ward.HasArea()) return;
        Vector3 curtain = CurtainSize(tile), pier = GatePierSize(tile), coping = GateCopingSize(tile);
        if (south)
        {
            curtain = new(curtain.Z, curtain.Y, curtain.X);
            pier = new(pier.Z, pier.Y, pier.X);
            coping = new(coping.Z, coping.Y, coping.X);
        }
        Rect2 yard = new(ward.Position.X, ward.Position.Y * DepthScale, ward.Size.X, ward.Size.Y * DepthScale);
        // Only row zero may extend past the courtyard. The two broad
        // blockers stop at the same wall ends as the meshes and pick rays.
        Rect2 wing = new(yard.Position.X, yard.Position.Y, yard.Size.X, front.Z + pier.Z * .5f - yard.Position.Y);
        Rect2 frontage = new(survey.GateFrontage.Position.X, wing.Position.Y, survey.GateFrontage.Size.X, wing.Size.Y);
        Rect2 envelope = ward.Merge(survey.GateFrontage);
        float Across(Vector2 point) => south ? survey.ToTown(point).X : survey.ToTown(point).Y;
        float a = Across(envelope.Position), b = Across(envelope.End);
        // Include an overhanging tower or cap one row beyond the crop.
        int first = Math.Max(0, Mathf.FloorToInt(Mathf.Min(a, b) / tile) - 1);
        int length = south ? survey.Plan.Width : survey.Plan.Height;
        int last = Math.Min(length - 1, Mathf.FloorToInt(Mathf.Max(a, b) / tile) + 1);
        int depth = Mathf.FloorToInt(wing.Size.Y / curtain.Z);
        for (int along = first; along <= last; ++along)
        for (int row = 0; row <= depth; ++row)
        {
            int x = south ? along : survey.Arch.X + row * survey.Inward.X;
            int y = south ? survey.Arch.Y - row : along;
            if (!survey.Plan.InBounds(x, y)) break;
            TownTile kind = survey.Plan[x, y];
            if (kind == TownTile.Gate && !GateSurvey.IsSideOpening(survey.Plan, x, y))
            {
                Vector2 step = survey.ToField(new Vector2(x + .5f, y + .5f) * tile);
                if (ward.HasPoint(step) || south && row == 0) _gateSteps.Add((step, true));
            }
            if (kind is not (TownTile.Wall or TownTile.Tower)) continue;
            var (point, tall, _) = PerimeterCell(survey.Plan, x, y, tile);
            Vector3 at = Spatial(survey.ToField(point));
            float across = Mathf.Abs(at.X - front.X) - survey.Span * .5f;
            // AddTiledGateTown already supplies the two piers of this opening.
            if (!south && row == 0 && across < curtain.X) continue;
            Vector3 size = tall ? pier : curtain;
            if (!south && row == 0 && !tall)
            {
                // A cut bay ends against the verge. Thicken its last
                // half-course like the foot of a pier, without adding a
                // tower or extending the mesh or pick ray over the road.
                int side = at.X < front.X ? -1 : 1;
                float edge = side < 0 ? frontage.Position.X : frontage.End.X;
                float remaining = side * (edge - at.X);
                int next = y + side * survey.Inward.X;
                if (remaining >= 0f && remaining < curtain.X * .5f
                    && survey.Plan.InBounds(x, next) && survey.Plan[x, next] is TownTile.Wall or TownTile.Tower)
                    size = curtain.Lerp(pier, .5f);
            }
            Rect2 bounds = row == 0 ? frontage : across < Mathf.Max(size.X, coping.X) * .5f ? yard : wing;
            Rect2 baseRect = Footprint(at, size).Intersection(bounds);
            if (!baseRect.HasArea()) continue;
            Block(masonry, baseRect, size.Y * .5f, size.Y);
            Rect2 cap = Footprint(at, coping).Intersection(bounds);
            Rect2 hit = baseRect;
            float height = size.Y;
            if (cap.HasArea())
            {
                Block(caps, cap, size.Y + coping.Y * .5f, coping.Y);
                hit = hit.Merge(cap);
                height += coping.Y;
            }
            Vector2 centre = hit.GetCenter();
            Pick(new Vector3(centre.X, 0f, centre.Y), 0f, height, hit.Size.X, hit.Size.Y);
        }

        static Rect2 Footprint(Vector3 at, Vector3 size) =>
            new(at.X - size.X * .5f, at.Z - size.Z * .5f, size.X, size.Z);

        static void Block(List<Transform3D> pieces, Rect2 bounds, float middle, float height)
        {
            Vector2 centre = bounds.GetCenter();
            pieces.Add(new Transform3D(Basis.Identity.ScaledLocal(new Vector3(bounds.Size.X, height, bounds.Size.Y)),
                new Vector3(centre.X, middle, centre.Y)));
        }

        void Pick(Vector3 at, float bottom, float top, float width, float depth) =>
            _gateRoofs.Add((new Aabb(at + new Vector3(-width * .5f, bottom, -depth * .5f),
                new Vector3(width, top - bottom, depth)), "gate"));
    }
}
