using Godot;

namespace Hanul.Client.Campaign;

/// <summary>A low alluvial terrace between the side channel and the ferry road.</summary>
internal sealed class FieldTravelBank(Vector2 centre, Vector2 radii, Vector2[] road, FieldFord? ford = null)
{
    internal bool IsFordWater(Vector2 at) => ford?.BankDistance(at) < 0f;

    internal static float ShoreY(Vector2 centre, Vector2 radii, float x)
    {
        float radial = Mathf.Clamp((x - centre.X) / radii.X, -1f, 1f);
        return centre.Y + radii.Y * Mathf.Sqrt(1f - radial * radial);
    }

    internal (float Rise, float Rock) Sample(Vector2 at)
    {
        float x = at.X;
        float shoreY = ShoreY(centre, radii, x);
        float farMargin = 2f * centre.Y - shoreY - at.Y;
        if (farMargin > 0f)
        {
            float ridge = 0.55f + 0.29f * Mathf.Sin(x * 0.012f + 1.2f) + 0.16f * Mathf.Sin(x * 0.033f);
            float shelf = Mathf.SmoothStep(6f, 31f + ridge * 12f, farMargin) * Mathf.Lerp(12f, 30f, ridge);
            float woodland = Mathf.SmoothStep(32f, 111f, farMargin) * Mathf.Lerp(9f, 43f, ridge);
            float escarpment = Mathf.SmoothStep(5f, 15f, farMargin) * (1f - Mathf.SmoothStep(33f, 74f, farMargin));
            return (shelf + woodland, escarpment);
        }

        float index = Mathf.Clamp((x - road[0].X) / (road[^1].X - road[0].X), 0f, 1f) * (road.Length - 1);
        int lower = Math.Min((int)index, road.Length - 2);
        float roadY = Mathf.Lerp(road[lower].Y, road[lower + 1].Y, index - lower);
        float margin = at.Y - shoreY;
        float roadMargin = roadY - at.Y;
        float ends = Mathf.SmoothStep(12f, 100f, x - road[0].X) * Mathf.SmoothStep(12f, 100f, road[^1].X - x);
        if (margin <= 3f || roadMargin <= 24f || ends <= 0f)
        {
            return default;
        }

        float lobe = 0.58f + 0.27f * Mathf.Sin(x * 0.018f + 0.65f) + 0.15f * Mathf.Sin(x * 0.054f);
        float toe = 7.4f + 2.6f * Mathf.Sin(x * 0.044f + 0.7f);
        float crest = toe + 14f + lobe * 6f;
        float space = ends * Mathf.SmoothStep(24f, 50f, roadMargin);
        if (ford is not null)
        {
            space *= Mathf.SmoothStep(14f, 60f, ford.BankDistance(at));
        }
        float terrace = Mathf.SmoothStep(toe, crest, margin) * (1f - Mathf.SmoothStep(35f, 69f, margin));
        float face = Mathf.SmoothStep(toe, toe + 5f, margin)
            * (1f - Mathf.SmoothStep(crest + 1f, crest + 13f, margin));
        return (terrace * (9.5f + 13f * lobe) * space, face * space);
    }
}
