using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private GateWalker? _gateWalker;
    private readonly record struct GateWalker(int Region, Vector2 Sill, Vector2 Feet, Rect2 Pick, bool Small, bool Planks)
    {
        internal Rect2 Clearance => Pick.Merge(new Rect2(Sill - new Vector2(3, 2), new Vector2(6, 5)));
    }

    private sealed partial class Atlas
    {
        // Use these two functions in the model and camera setters as well.
        // A wheel event can reach picking before the next SubViewport update.
        internal static float TownYaw(int r) =>
            (Scatter((uint)r) % 17 + 10) * (r % 2 == 0 ? 1f : -1f);
        internal static float CameraTilt(float zoom) => TownSpatialView.SteadyCamera
            ? Tilt : 54f - 15f * Mathf.SmoothStep(.5f, 4f, zoom);

        internal static Vector2 ProjectSill(int r, bool seat, float size, float zoom, Vector2 origin)
        {
            Vector3 local = AtlasTown.Threshold(seat).Rotated(Vector3.Up, Mathf.DegToRad(TownYaw(r)));
            float lift = Mathf.Cos(Mathf.DegToRad(CameraTilt(zoom)));
            return (origin + new Vector2(local.X, local.Z * Rise - local.Y * lift) * size).Round();
        }
    }

    // Leave travel, open-water anchors, soldiers and distant map dots on
    // their existing paths. Do not use MapWalkOrigin here. A drag or a
    // temporary HUD overlay should not switch the pose.
    private GateWalker? PlaceGateWalker(int r)
    {
        if (!ShowArmyBanners || (uint)r >= (uint)_projectedRegions.Length
            || !MapKnowsRegion(r) || World.IsSea(r)) return null;
        Vector2 centre = _projectedRegions[r];
        if (!MapFrame.Grow(12).HasPoint(centre)) return null;
        Rect2 roof = SettlementBounds(r, centre);
        Vector2 sill;
        if (_atlasActive)
        {
            bool seat = World.RegionData(r).Capital || _seats.Contains(r);
            Vector2 origin = MapArea.GetCenter() + (_regionPixels[r] - _camera) * _zoom;
            sill = Atlas.ProjectSill(r, seat, SettlementScale(r, seat), _zoom, origin);
        }
        else
        {
            sill = _flatTowns?.GateAt(r) ?? new Vector2(roof.GetCenter().X, roof.End.Y).Round();
        }

        var roads = World.TravelLinksOf(r);
        // Only the relief renderer has water samples. On the painted map
        // give known waterfront towns a little wooden landing instead.
        bool flatLanding = !_atlasActive && World.RegionData(r) is
            { Port: true } or { Terrain: Terrain.Coast or Terrain.River };
        // Prefer the landing on the gate side. Fixed ordering avoids moving
        // a target in response to a hover, a language change or a bent banner.
        GateWalker? best = null;
        float bestCost = float.PositiveInfinity;
        for (int pass = _fitScale * _zoom >= .62f ? 0 : 1; pass < 2; pass++)
        {
            bool small = pass == 1;
            float rise = small ? 7 : ((_sprites?.FrameSize ?? 40) - 4) * UnitSprites.PersonDisplayScale;
            float side = small ? 6 : rise * .5f + 1;
            float lower = roof.End.Y + rise + 3;
            float outside = sill.Y + (small ? 6 : 9);
            Try(sill.X, lower);
            Try(sill.X + side + 4, lower);
            Try(sill.X - side - 4, lower);
            Try(roof.End.X + side + 3, outside);
            Try(roof.Position.X - side - 3, outside);
            Try(roof.End.X + side + 3, centre.Y);
            Try(roof.Position.X - side - 3, centre.Y);
            if (best is { Planks: false }) break;

            void Try(float x, float y)
            {
                var feet = new Vector2(x, y).Round();
                var body = new Rect2(feet.X - side, feet.Y - rise, side * 2, rise + 4);
                Rect2 pick = small ? body.Grow(2) : body;
                Rect2 box = pick;
                if (!MapFrame.Encloses(box) || box.Intersects(roof) || FindOverlap(box, -1, out _)) return;
                foreach (Rect2 obstacle in _settlementObstacles)
                    if (box.Intersects(obstacle)) return;
                float wet = GarrisonWaterCost(feet);
                float cost = feet.DistanceSquaredTo(sill) + wet + (small ? 1500 : 0);
                if (cost >= bestCost) return;
                for (int i = 0; i < roads.Count; i++)
                {
                    int to = roads[i];
                    if (!MapKnowsRegion(to)) continue;
                    float length = Mathf.Max(1, centre.DistanceTo(_projectedRegions[to]));
                    Vector2 next = Screen(MapTravelPoint(r, to, Mathf.Min(.5f, 56 / length)));
                    if (next == centre) continue;
                    if (Geometry2D.GetClosestPointToSegment(feet, centre, next).DistanceSquaredTo(feet) < 64
                        || Geometry2D.GetClosestPointToSegment(box.GetCenter(), centre, next)
                            .DistanceSquaredTo(box.GetCenter()) < side * side)
                        cost += 900;
                }
                if (cost >= bestCost) return;
                bestCost = cost;
                best = new GateWalker(r, sill, feet, pick, small, wet >= 10000);
            }
        }
        if (best is { } chosen) return flatLanding ? chosen with { Planks = true } : chosen;
        if (!MapFrame.Grow(3).HasPoint(centre)) return null;
        // An edge-on, crowded gate can have no free side. Fold down to
        // the tiny marker at the sill instead of reinstating the large disc.
        Vector2 pin = (sill + Vector2.Down * 5).Clamp(MapFrame.Position + new Vector2(6, 8),
            MapFrame.End - new Vector2(6, 4)).Round();
        var tiny = new Rect2(pin.X - 5, pin.Y - 7, 10, 10);
        return new GateWalker(r, sill, pin, tiny.Grow(1), true, flatLanding);
    }

    private static void DrawStandingTraveller(CanvasItem canvas, Texture2D sheet, Rect2 frame,
        GateWalker walker, int frameSize, bool left)
    {
        // Keep the same person on the regional map. Only the scale changes.
        float scale = walker.Small ? 10f / frameSize : UnitSprites.PersonDisplayScale;
        float width = scale * frameSize;
        Rect2 bounds = new(walker.Feet.X - width / 2, walker.Feet.Y - width + 4 * scale,
            left ? -width : width, width);
        var edge = bounds;
        edge.Position += Vector2.Down;
        canvas.DrawTextureRectRegion(sheet, edge, frame, UiPalette.Void);
        edge.Position += Vector2.Up * 2;
        canvas.DrawTextureRectRegion(sheet, edge, frame, new Color(2.7f, 2f, 1.5f, .95f));
        canvas.DrawTextureRectRegion(sheet, bounds, frame, new Color(1.28f, 1.18f, 1.11f));
    }

    // Base and outline are drawn in logical pixels, including on the lowest
    // quality setting. The little brass corners are part of the pick target.
    private void DrawTravellerGround(CanvasItem canvas, GateWalker walker)
    {
        Vector2 foot = walker.Feet;
        int w = walker.Small ? 5 : 8;
        if (!_atlasActive && walker.Planks)
        {
            canvas.DrawRect(new Rect2(foot.X - w - 1, foot.Y - 3, w * 2 + 3, 7), UiPalette.Ink);
            for (int j = -1; j <= 1; j++)
            {
                canvas.DrawRect(new Rect2(foot.X - w, foot.Y + j * 2 - 1, w * 2 + 1, 2), new Color("#8e5741"));
                canvas.DrawRect(new Rect2(foot.X - w, foot.Y + j * 2 - 1, w * 2 + 1, 1), new Color("#d19a56"));
            }
        }
        canvas.DrawSetTransform(foot, 0, new Vector2(1f, .36f));
        canvas.DrawCircle(Vector2.Zero, w + 1, new Color(UiPalette.Void, .84f));
        canvas.DrawCircle(Vector2.Zero, w, UiPalette.Gold);
        canvas.DrawCircle(Vector2.Zero, w - 1, UiPalette.Void);
        canvas.DrawSetTransform(Vector2.Zero);
        canvas.DrawRect(new Rect2(foot + new Vector2(-2, walker.Small ? 1 : 2), new Vector2(5, 1)), UiPalette.GoldHi);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 at = foot + new Vector2(w * side - 1, -1);
            canvas.DrawRect(new Rect2(at, new Vector2(3, 2)), UiPalette.Gold);
            canvas.DrawRect(new Rect2(at + new Vector2(1, -1), new Vector2(1, 3)), UiPalette.GoldHi);
        }
    }
}
