using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial record GateSurvey
{
    // Project the corners, not the nominal lot dimensions. The approach
    // swaps width and depth and the two axes have different pixel pitches.
    internal Rect2 FieldLot(TownSpatialView.Building building)
    {
        var a = ToField(building.Bounds.Position);
        var b = ToField(building.Bounds.End);
        return new Rect2(a, b - a).Abs();
    }

    internal float RequestedDepth { get; set; }

    // Both the bypass and the masonry stop at the first missing wall cell.
    internal float StraightWall(int side)
    {
        float pitch = WallPitch;
        float limit = Mathf.Ceil(GateWard.Size.X / pitch) * pitch + 4f;
        float width = Span * .5f;
        while (width + pitch <= limit)
        {
            var mid = Front + Vector2.Right * (side * (width + pitch * .5f));
            Vector2 cell = ToTown(mid) / TownGround.Tile;
            int x = Mathf.FloorToInt(cell.X), y = Mathf.FloorToInt(cell.Y);
            if (!Plan.InBounds(x, y) || Plan[x, y] is not (TownTile.Wall or TownTile.Tower)) break;
            width += pitch;
        }
        return width;
    }

    internal float MeasureFirstStreet()
    {
        float front = Front.Y;
        float depth = front - GateWard.Position.Y;
        // Stop at the first public street. A distant second ward should
        // never claim the rest of the regional map for a single roof.
        float reach = depth;
        for (int i = 0; i < Buildings.Count; i++)
        {
            var building = Buildings[i];
            if (building.Shape is StructureShape.Tree or StructureShape.Garden or StructureShape.Dock) continue;
            Rect2 lot = FieldLot(building);
            if (lot.End.Y > GateWard.End.Y) continue;
            float far = front - lot.Position.Y + 10f;
            if (Lots[i].Venue == "tavern")
            {
                reach = Mathf.Max(depth, far);
                break;
            }
            if (lot.Position.X > GateWard.Position.X && lot.End.X < GateWard.End.X && far <= GateWard.Size.X)
                reach = Mathf.Max(reach, far);
        }
        return reach;
    }
}

public partial class FieldView
{
    private static float SiteClearance(FieldSite site) =>
        site.SaltMirror ? 84f : Mathf.Max(36f, site.Hit.Size.X * .5f + 12f);

    // Measure once after laying the roads, banks and places. Secure the
    // first street before considering either shoulder. A cave beside a
    // corner must not push the inn towards the gate.
    private GateSurvey FitGateWard(GateSurvey survey, bool rebuild)
    {
        if (!rebuild) FollowOuterWall(survey);
        Rect2 core = survey.GateWard;
        float reach = survey.Front.Y - Mathf.Min(survey.RequestedDepth, core.Size.X);
        float rear = core.Position.Y;
        bool walking = rebuild && _walkTo.HasValue;
        Rect2 previous = _solid[_pierStart - 1];
        if (walking) reach = Mathf.Max(reach, previous.Position.Y);
        if (reach < rear)
            rear = Mathf.Clamp(FreeGateStrip(core, true, rebuild).Low, reach, rear);

        const int tile = TownGround.Tile;
        float pitch = survey.WallPitch;
        var pier = TownSpatialView.GatePierSize(tile);
        float thickness = survey.South ? pier.X : pier.Z;
        float face = survey.Front.Y + thickness / (2f * TownSpatialView.DepthScale);
        var block = new Rect2(core.Position.X, rear, core.Size.X, face - rear);
        var (west, east) = FreeGateStrip(block, false, rebuild);
        if (walking)
        {
            west = Mathf.Max(west, previous.Position.X);
            east = Mathf.Min(east, previous.End.X);
        }

        // Take only complete lots in the first street, up to one original
        // block's width from the opening. Trees never appropriate a field.
        float left = core.Position.X, right = core.End.X;
        float limit = Mathf.Ceil(core.Size.X / pitch) * pitch + 4f;
        west = Mathf.Max(west, survey.Front.X - limit);
        east = Mathf.Min(east, survey.Front.X + limit);
        foreach (var building in survey.Buildings)
        {
            if (building.Shape is StructureShape.Tree or StructureShape.Garden or StructureShape.Dock) continue;
            Rect2 lot = survey.FieldLot(building);
            if (lot.Position.Y < rear + 1f || lot.End.Y > core.End.Y - 1f) continue;
            if (lot.Position.X < core.Position.X + 1f && lot.Position.X - 4f >= west)
                left = Mathf.Min(left, lot.Position.X - 4f);
            if (lot.End.X > core.End.X - 1f && lot.End.X + 4f <= east)
                right = Mathf.Max(right, lot.End.X + 4f);
        }

        // A straight wall occupies just one row, even when there is no
        // room for the street behind it. Stop at the plan's own turn or
        // the protected verge of an obstacle. Never span a gate.
        var strip = new Rect2(core.Position.X, core.End.Y, core.Size.X, face - core.End.Y);
        var (low, high) = FreeGateStrip(strip, false, rebuild, thickness);
        // A narrow wall can clear a place and still wrap round its door.
        // For destinations beside this street, keep a walking cell open
        // from the field side to the actual click-to-walk landing.
        foreach (var site in _sites) KeepApproach(site.Feet + Vector2.Down * 6f);
        if (_cacheMark is { } mark) KeepApproach(CacheApproach(mark));
        float first = WallEnd(-1, core.Position.X, low);
        float last = WallEnd(1, core.End.X, high);
        if (walking)
        {
            // The previous ends already include the cut bay's clearance.
            first = Mathf.Max(first, _solid[_pierStart].Position.X);
            last = Mathf.Min(last, _solid[_pierStart + 1].End.X);
        }
        return survey with
        {
            GateFrontage = new Rect2(first, strip.Position.Y, last - first, strip.Size.Y),
            GateWard = new Rect2(left, rear, right - left, core.End.Y - rear)
        };

        void KeepApproach(Vector2 target)
        {
            if (target.Y < rear - Reach || target.Y >= face) return;
            if (target.X <= core.Position.X) low = Mathf.Max(low, target.X + WalkGridSize);
            if (target.X >= core.End.X) high = Mathf.Min(high, target.X - WalkGridSize);
        }

        float WallEnd(int side, float original, float boundary)
        {
            float extent = survey.Span * .5f + pitch;
            float end = original;
            float run = survey.StraightWall(side);
            for (; extent <= run; extent += pitch)
            {
                float edge = survey.Front.X + side * (extent + 1f);
                float middle = survey.Front.X + side * (extent - pitch * .5f);
                if (side * (edge - boundary) > 0f)
                {
                    // The last bay can be cut to fit, provided its centre
                    // fits too. Keep a unit for the coping and don't take
                    // away a strip of path just to add a thin sliver.
                    float clipped = boundary - side;
                    if (side * (clipped - middle) >= 0f && side * (clipped - end) >= WalkGridSize)
                        end = clipped;
                    break;
                }
                if (side * (edge - original) > 0f) end = edge;
            }
            return end;
        }
    }

    // Clip in the same frame for the street depth and the two lateral
    // passes. X is the fixed width of the strip, Y the free interval.
    private (float Low, float High) FreeGateStrip(Rect2 strip, bool depth, bool rebuild, float wallThickness = 0f)
    {
        Vector2 Frame(Vector2 point) => depth ? point : new Vector2(point.Y, point.X);
        Vector2 start = Frame(strip.Position), end = Frame(strip.End);
        float low = 0f, high = depth ? FieldHeight : FieldWidth;
        void Limit(float a, float b)
        {
            if (a <= start.Y) low = Mathf.Max(low, b);
            if (b >= end.Y) high = Mathf.Min(high, a);
        }
        void KeepClear(Rect2 bounds)
        {
            Vector2 a = Frame(bounds.Position), b = Frame(bounds.End);
            if (b.X >= start.X && a.X <= end.X) Limit(a.Y, b.Y);
        }

        void LeaveRoom(Vector2 centre, float radius) => KeepClear(new Rect2(centre, Vector2.Zero).Grow(radius));
        if (rebuild)
        {
            LeaveRoom(_hero, 10f);
            if (_waitingFeet is { } host) LeaveRoom(host, 12f);
            if (_stranded is { } guest) KeepClear(new Rect2(guest.Feet, guest.Goal - guest.Feet).Abs().Grow(12f));
            if (_gateGuide is { } guide) LeaveRoom(guide.Knot, 12f);
            if (_searchLead is { } lead) LeaveRoom(lead.Feet, 12f);
            if (_searchWalker is { } walker) LeaveRoom(walker.Feet, 12f);
        }
        foreach (var entrance in _exits) LeaveRoom(entrance.Point, 42f);
        foreach (var site in _sites)
        {
            float radius = SiteClearance(site);
            if (wallThickness == 0f || !site.Cave || site.SaltMirror)
            {
                LeaveRoom(site.Feet, radius);
                continue;
            }

            // Keep the interaction circle plus a full walking step in field
            // units. The actual stonework is narrower than its walk blocker.
            // Compare the rotating outcrop to that stonework in spatial XZ.
            LeaveRoom(site.Feet, Reach + WalkGridSize);
            float z = (site.Feet.Y - strip.End.Y) * TownSpatialView.DepthScale;
            float gap = Mathf.Abs(z - Mathf.Clamp(z, -wallThickness, 0f));
            float reach = Mathf.Max(radius, TownSpatialView.CaveRockRadius + WalkGridSize);
            if (gap >= reach) continue;
            float half = Mathf.Sqrt(reach * reach - gap * gap);
            Limit(site.Feet.X - half, site.Feet.X + half);
        }
        foreach (var lamp in _townLights) LeaveRoom(lamp.Feet, 12f);
        if (_rackFeet is { } rack) LeaveRoom(rack, 38f);
        if (_cacheMark is { } mark) LeaveRoom(mark, 32f);
        foreach (var bridge in _bridges) KeepClear(RiverBridgeAt(bridge).Grow(16f));
        for (int i = _pierStart + 2; i < _solid.Count; i++) KeepClear(_solid[i].Grow(12f));

        // Clip every baked road bend, including the approach. The bounding
        // box of a long diagonal alone would discard usable dry streets.
        const float verge = 16f;
        float near = start.X - verge, far = end.X + verge;
        for (int i = 0; i < _roads.Count; i++)
        {
            Vector2[] road = RegionalRoadPath(i);
            for (int j = 1; j < road.Length; j++)
            {
                Vector2 a = Frame(road[j - 1]), b = Frame(road[j]);
                if (a.X > b.X) (a, b) = (b, a);
                if (a.X > far || b.X < near) continue;
                float left = a.X < near ? Mathf.Lerp(a.Y, b.Y, (near - a.X) / (b.X - a.X)) : a.Y;
                float right = b.X > far ? Mathf.Lerp(a.Y, b.Y, (far - a.X) / (b.X - a.X)) : b.Y;
                Limit(Mathf.Min(left, right) - verge, Mathf.Max(left, right) + verge);
            }
        }
        foreach (var bay in _seas)
        {
            Vector2 centre = Frame(bay.Centre), radii = Frame(bay.Radii);
            float dx = (centre.X - Mathf.Clamp(centre.X, near, far)) / radii.X;
            if (Mathf.Abs(dx) >= 1f) continue;
            float extent = radii.Y * Mathf.Sqrt(1f - dx * dx) + verge;
            Limit(centre.Y - extent, centre.Y + extent);
        }
        // The river occupies the west side, whichever axis we are fitting.
        if (_river && depth)
        {
            for (float y = start.Y; y >= low - verge; y -= 2f)
                if (RiverX(y) + RiverHalfAt(y) >= near)
                {
                    low = y + verge;
                    break;
                }
        }
        else if (_river)
            for (float y = near; y <= far; y += 2f)
                low = Mathf.Max(low, RiverX(y) + RiverHalfAt(y) + verge);
        return (low, high);
    }
}
