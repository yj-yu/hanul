using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Generate doors, beams, galleries and roofs in the town's coordinate
    // system. Exchanging width and depth before construction changes the
    // ridge direction, window count, tree seeds and even the door position.
    private void AddGateWard(GateSurvey survey, Shader shader, TownStyleDef style, List<(Rect2 Bounds, float Radius)> footings)
    {
        var nearby = new List<Building>();
        var frontLots = new List<(TownLot? Lot, string? Venue)>();
        var outside = new List<int>();
        var occupied = new List<Rect2>();
        _gateRoofs.Clear();
        _gateBuildings.Clear();
        var ward = survey.GateWard.Grow(-1f);
        Vector2 centre = survey.Front;
        Rect2? inn = null;
        for (int i = 0; i < survey.Buildings.Count; i++)
        {
            var building = survey.Buildings[i];
            Rect2 lot = survey.FieldLot(building);
            if (ward.Encloses(lot))
            {
                nearby.Add(building);
                footings.Add((lot, FootingRadius(building)));
                frontLots.Add(survey.Lots[i]);
                occupied.Add(lot.Grow(4f)); // roof overhang, or the trunk of a zero-area tree
                continue;
            }
            if (building.Shape is StructureShape.Tree or StructureShape.Garden or StructureShape.Dock) continue;
            if (survey.Lots[i].Venue == "tavern") inn ??= lot;
            outside.Add(i);
        }
        Basis turn = new(Vector3.Up, Mathf.Pi * .5f * survey.Inward.X);
        BuildRow(nearby, frontLots, turn, centre);
        if (survey.TrainingYard is { } yard)
        {
            var a = survey.ToField(yard.Bounds.Position);
            var b = survey.ToField(yard.Bounds.End);
            var reserved = new Rect2(a, b - a).Abs();
            if (ward.Intersects(reserved))
            {
                occupied.Add(reserved);
                AddGateYard(survey, yard.Lot, yard.Bounds, reserved.Intersection(ward), turn);
            }
        }

        // Only a road, shoreline or side boundary cutting the first street
        // short calls for a distant row. Never compress the rest of a city
        // into the gaps when its first street already fits at full size.
        float depth = centre.Y - ward.Position.Y;
        if (outside.Count == 0 || inn == null && depth + 1f >= survey.RequestedDepth) return;
        float reach = inn is { } target ? centre.Y - target.Position.Y + 10f : survey.RequestedDepth;
        float ratio = depth / Mathf.Max(depth, reach);
        if (inn is { } tavern)
        {
            if (tavern.Position.X < ward.Position.X)
                ratio = Mathf.Min(ratio, (centre.X - ward.Position.X) / (centre.X - tavern.Position.X + 4f));
            if (tavern.End.X > ward.End.X)
                ratio = Mathf.Min(ratio, (ward.End.X - centre.X) / (tavern.End.X - centre.X + 4f));
        }
        if (ratio < 1f / 3f) return;
        foreach (var prop in survey.CourtFurniture)
        {
            bool pergola = prop.Name == "sq_pergola";
            var feet = survey.ToField(prop.Feet + Vector2.Up * (pergola ? 9f : prop.TradeStall ? 3f : 0f));
            occupied.Add(new Rect2(feet, Vector2.Zero).Grow(pergola || prop.TradeStall ? 9f : 4f));
        }

        // Slide the entire far row together, in half-tile steps, only if
        // the inn would occupy a nearer house, a wall or the gate road.
        Vector2 anchor = centre;
        if (inn is { } focus && !Clear(Project(focus, centre)))
        {
            for (float x = TownGround.Tile * .5f; x < ward.Size.X; x += TownGround.Tile * .5f)
            {
                Vector2 shift = Vector2.Right * x;
                if (Clear(Project(focus, centre + shift))) { anchor += shift; break; }
                if (Clear(Project(focus, centre - shift))) { anchor -= shift; break; }
            }
        }
        var distant = new List<Building>();
        var backLots = new List<(TownLot? Lot, string? Venue)>();
        foreach (int i in outside)
        {
            var building = survey.Buildings[i];
            var projected = Project(survey.FieldLot(building), anchor);
            if (!Clear(projected)) continue;
            distant.Add(building);
            footings.Add((projected, FootingRadius(building) * ratio));
            backLots.Add(survey.Lots[i]);
        }
        BuildRow(distant, backLots, turn.Scaled(new Vector3(ratio, Mathf.Sqrt(ratio), ratio)), anchor);

        Rect2 Project(Rect2 lot, Vector2 at) => new(at + (lot.Position - centre) * ratio, lot.Size * ratio);

        bool Clear(Rect2 patch)
        {
            Rect2 roof = patch.Grow(4f * ratio);
            if (!ward.Encloses(roof) || centre.Y - patch.End.Y < 34f) return false;
            foreach (Rect2 other in occupied)
                if (other.Intersects(roof)) return false;
            Vector2 a = survey.ToTown(patch.Position) / TownGround.Tile;
            Vector2 b = survey.ToTown(patch.End) / TownGround.Tile;
            for (int y = Mathf.FloorToInt(Mathf.Min(a.Y, b.Y)); y < Mathf.Max(a.Y, b.Y); y++)
            for (int x = Mathf.FloorToInt(Mathf.Min(a.X, b.X)); x < Mathf.Max(a.X, b.X); x++)
                if (!survey.Plan.InBounds(x, y) || survey.Plan[x, y] is not (TownTile.Open or TownTile.Plaza or TownTile.Lane))
                    return false;
            return true;
        }

        void BuildRow(List<Building> row, List<(TownLot? Lot, string? Venue)> plots, Basis basis, Vector2 at)
        {
            if (row.Count == 0) return;
            Transform3D frame = new(basis, Spatial(at) - basis * Spatial(survey.Centre));
            int start = _fortifications.GetChildCount();
            var (stone, timber, ceramic, pigment, _, _) = StreetPalette(shader, style, _fieldBiome);
            AddBuildings(row, shader, stone, timber, ceramic, pigment, style,
                point => NearTownWater(survey.Plan, TownGround.Tile, point), fieldTown: true, fieldRow: frame);
            IndexGateRoofs(row, plots, frame, start);
            int end = _fortifications.GetChildCount();
            for (int i = start; i < end; i++)
            {
                Node3D part = _fortifications.GetChild<Node3D>(i);
                part.Transform = frame * part.Transform;
            }
        }
    }

    // Stay entirely within the existing blocked ward. A road or bank can
    // cut off the far kerb, but cannot move the actual training ring.
    private void AddGateYard(GateSurvey survey, TownLot lot, Rect2 bounds, Rect2 visible, Basis turn)
    {
        Vector2 a = survey.ToTown(visible.Position), b = survey.ToTown(visible.End);
        var patch = new Rect2(a, b - a).Abs().Intersection(bounds.Grow(-2f));
        float reach = TrainingCourt.Radius(bounds.Size - Vector2.One * 4f) + 2f;
        if (!patch.Encloses(new Rect2(bounds.GetCenter(), Vector2.Zero).Grow(reach))) return;
        for (int i = 0; i < 4; i++)
            if (!LampGround(survey.ToField(patch.Position + patch.Size * new Vector2(i % 2, i / 2)), true)) return;

        int start = _fortifications.GetChildCount();
        var frame = new Transform3D(turn, Spatial(survey.Front, -Deck) - turn * Spatial(survey.Centre));
        var target = new GateTarget("yard", lot);
        AddTrainingYard(bounds, FieldMaterial(new Color("#a8a291")), FieldMaterial(new Color("#705147")),
            FieldMaterial(new Color("#bc9954")), (patch, frame, target));
        int end = _fortifications.GetChildCount();
        for (int i = start; i < end; i++)
        {
            Node3D part = _fortifications.GetChild<Node3D>(i);
            part.Transform = frame * part.Transform;
        }

        // The same entrance resolver as a roof, but no invisible roof above
        // the ring. Nearer walls, furniture and people still win the ray.
        var slab = new Aabb(Spatial(patch.Position, Deck), Spatial(patch.Size, .09f));
        _gateRoofs.Add((frame * slab, target.Piece));
        _gateBuildings.Add((target, null, default));
    }
}
