using Godot;

namespace Hanul.Client.Campaign;

/// <summary>One physical crossing in both directions. Independent of the travel clock and route wear.</summary>
internal sealed class FieldFord
{
    internal Rect2 Deck { get; }
    internal float Head { get; }

    internal (Vector2 Centre, Vector2 Radii) Basin { get; }

    internal FieldFord(Vector2[] road, int width)
    {
        // Leave the central camp on dry ground. Ease both lanes into the bridge,
        // including the outside track of riders, before computing stride lengths.
        int pier = Mathf.RoundToInt((road.Length - 1) * 0.425f);
        Vector2 centre = road[pier];
        centre.Y = Mathf.Max(centre.Y, 191f);
        Deck = new Rect2(centre - new Vector2(52f, 26f), new Vector2(104f, 52f));
        Basin = (new Vector2(width * 0.48f, 30f), new Vector2(width * 0.64f, 117f));
        Head = FieldTravelBank.ShoreY(Basin.Centre, Basin.Radii, centre.X) - 20f;
        for (int i = 0; i < road.Length; i++)
        {
            float d = Mathf.Abs(road[i].X - centre.X);
            road[i].Y = Mathf.Lerp(centre.Y, road[i].Y, Mathf.SmoothStep(64f, 218f, d));
        }
    }

    internal float CentreAt(float y)
    {
        Vector2 c = Deck.GetCenter();
        float t = y - c.Y;
        return c.X + Mathf.SmoothStep(20f, 110f, Mathf.Abs(t)) *
            (22f * Mathf.Sin(t * 0.022f) + 11f * Mathf.Sin(t * 0.041f));
    }

    internal float HalfWidthAt(float y)
    {
        float t = y - Deck.GetCenter().Y;
        return 34f + Mathf.SmoothStep(19f, 77f, Mathf.Abs(t)) * (5f * Mathf.Cos(t * 0.044f) + 4f);
    }

    internal float LandingY => Deck.End.Y + 27f;

    // Leave a sight line past foreground foliage on both banks. At the default
    // 32-degree river yaw a screen column runs about 0.88 east per unit south.
    internal bool HidesLanding(Vector2 foot)
    {
        float depth = foot.Y - LandingY;
        if (depth < -10f || depth > 76f) return false;
        float across = Mathf.Abs(foot.X - CentreAt(LandingY) - depth * 0.88f);
        return Mathf.Abs(across - (HalfWidthAt(LandingY) + 13f)) < 34f;
    }

    internal float BankDistance(Vector2 p) =>
        p.Y < Head ? float.PositiveInfinity : Mathf.Abs(p.X - CentreAt(p.Y)) - HalfWidthAt(p.Y);
}
