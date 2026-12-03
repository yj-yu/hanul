using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly record struct WaterGatherBank(Vector2 Feet, Vector2 Water);

    private WaterGatherBank? FindWaterGatherBank(Vector2 preferred)
    {
        const float bankSetback = 13f;
        const float waterReach = 11f;
        const float spacing = 48f;
        WaterGatherBank? best = null;
        float nearest = float.PositiveInfinity;
        foreach ((Vector2 centre, Vector2 radii) in _seas)
        {
            const int samples = 48;
            for (int i = 0; i < samples; i++)
            {
                Vector2 radial = Vector2.FromAngle(i * (Mathf.Tau / samples));
                Vector2 edge = centre + radial * radii;
                // The normal of an ellipse points across the bank, even at the ends of a long channel.
                Vector2 outwards = (radial / radii).Normalized();
                Vector2 feet = edge + outwards * bankSetback;
                Vector2 water = edge - outwards * waterReach;
                float distance = feet.DistanceSquaredTo(preferred);
                if (distance >= nearest || feet.X < 88f || feet.X > WayWidth - 88f
                    || feet.Y < 28f || feet.Y > WayHeight - 22f
                    || !DryWayGround(feet) || !IsWater(water) || NearRoad(feet, 13f)
                    || _nodes.Exists(node => node.Feet.DistanceSquaredTo(feet) < spacing * spacing))
                {
                    continue;
                }

                nearest = distance;
                best = new WaterGatherBank(feet, water);
            }
        }
        return best;
    }

    private void DrawFlatFishingLine(WayNode node, Vector2 offset)
    {
        if (node.Look != "fish" || node.Water is not { } water)
        {
            return;
        }

        Vector2 from = FieldPoint(node.Feet, offset);
        Vector2 floatAt = FieldPoint(water, offset);
        Vector2 direction = (floatAt - from).Normalized();
        Vector2 handle = from - direction * 2f - Vector2.Down * 3f;
        Vector2 tip = from.Lerp(floatAt, 0.55f) - Vector2.Down * 10f;
        DrawLine(handle, tip, new Color("#a8935c"));
        DrawLine(tip, floatAt, new Color("#d5d4ae"));
        DrawRect(new Rect2(floatAt - new Vector2(1f, 2f), new Vector2(2f, 3f)), new Color("#c67b51"));
    }
}
