using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // A conservative clear run along this row, including the contact texture's
    // filter footprint. The river is west of the town and bays are ellipses.
    private float ApronClearance(Vector2 at)
    {
        float reach = Mathf.Sqrt(TerrainRoadDistanceSquared(at)) - 18f;
        if (_river) reach = Mathf.Min(reach, at.X - RiverX(at.Y) - RiverHalfAt(at.Y) - 8f);
        foreach (var (centre, radii) in _seas)
        {
            float gap = ((at - centre) / radii).Length() - 1f;
            reach = Mathf.Min(reach, gap * Mathf.Min(radii.X, radii.Y) - 4f);
        }
        return reach;
    }
}

internal sealed partial class TownSpatialView
{
    private readonly record struct GateApron(IReadOnlyList<Building> Buildings, Vector2 Town, Vector2 Gate,
        Func<Vector2, float> Clearance);

    // Only the first, seamless street panel. The cache never holds a town layout.
    private static readonly Dictionary<string, ImageTexture> GateStreetTiles = new();

    private GateApron? PrepareGateApron(IReadOnlyList<Building> buildings, Vector2 town, Vector2 gate,
        TownStyleDef? style, Func<Vector2, float> clearance)
    {
        if (_gateTerrain is not { } ground || _fieldSurvey != null || style == null || buildings.Count == 0)
            return null;
        string culture = style.Culture.Name;
        if (!GateStreetTiles.TryGetValue(culture, out var tile))
        {
            if (TownGround.PaintedFloor(culture) is not { } sheet) return null;
            int span = sheet.GetHeight();
            using var street = sheet.GetRegion(new Rect2I(0, 0, span, span));
            street.GenerateMipmaps();
            GateStreetTiles[culture] = tile = ImageTexture.CreateFromImage(street);
        }
        ground.SetShaderParameter("left_detail", tile);
        ground.SetShaderParameter("gate_apron", new Vector2(tile.GetWidth(),
            TownGround.HasSoftStreets(style.Street) ? .90f : .64f));
        return new GateApron(buildings, town, gate, clearance);
    }

    // Reuse the contact grid's pitch, rounded falloff and max union. A zero-depth
    // stamp is a stroke with round ends. Only the green channel is touched here.
    private static void StampGateApron(GateApron apron, Rect2 area, byte[] pixels, int width, int height)
    {
        Vector2 step = area.Size / new Vector2(width, height);
        var ink = new GroundContact(pixels, width, height, step.X, step.Y * DepthScale, 2, 1);
        Vector2 gate = apron.Gate;
        float rear = apron.Town.Y;
        foreach (var house in apron.Buildings)
        {
            // LayTown places these doors on the south edge. Stay in the gap
            // between rows when a tavern or market stands ahead of a house.
            Rect2 lot = house.Bounds;
            Vector2 door = new(lot.GetCenter().X, lot.End.Y);
            float turn = door.Y + 8f;
            foreach (var other in apron.Buildings)
            {
                Rect2 next = other.Bounds;
                if (next.Position.Y > door.Y && next.Position.X < Mathf.Max(gate.X, lot.End.X)
                    && next.End.X > Mathf.Min(gate.X, lot.Position.X))
                    turn = Mathf.Min(turn, (door.Y + next.Position.Y) * .5f);
            }
            rear = Mathf.Min(rear, turn);
            float half = lot.Size.X * (house.Civic || house.Open ? .33f : .24f);
            Vector2 sill = door + Vector2.Down * 2f;
            Stroke(sill - Vector2.Right * half, sill + Vector2.Right * half, house.Civic ? 18f : 11f);
            Stroke(door, new Vector2(door.X, turn), house.Open ? 14f : 10f);
            Stroke(new Vector2(door.X, turn), new Vector2(gate.X, turn), door.Y < apron.Town.Y ? 9f : 13f);
        }
        // Widen the junction, then taper back to the existing stones under the arch.
        Stroke(apron.Town, apron.Town, Mathf.Min(31f, (gate.Y - rear) * .53f));
        Stroke(new Vector2(gate.X, rear), gate + Vector2.Up * 20f, 17f);

        // A clearance of N at one sample also certifies the next N world
        // units. Recheck only at the end of that run or at an obstruction.
        for (int y = 0; y < height; ++y)
        {
            float clearTo = float.NegativeInfinity;
            for (int x = 0; x < width; ++x)
            {
                int i = (y * width + x) * 2 + 1;
                if (pixels[i] == 0) continue;
                Vector2 p = area.Position + new Vector2(x + .5f, y + .5f) * step;
                if (p.X > clearTo) clearTo = p.X + apron.Clearance(p);
                if (p.X > clearTo) pixels[i] = 0;
            }
        }

        void Stroke(Vector2 a, Vector2 b, float radius) =>
            ink.Stamp(new Rect2(a.Min(b) - area.Position, (b - a).Abs()), radius);
    }
}
