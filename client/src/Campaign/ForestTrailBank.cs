using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>A broad, irregular bank just inside the Birchwood end of the Dawnwood hunting path.</summary>
internal sealed class ForestTrailBank(Vector2[] road, bool fromBirchwood, float wayWidth)
{
    internal static readonly ContentId Birchwood = ContentId.Parse("core:region/birchwood");
    internal static readonly ContentId Dawnwood = ContentId.Parse("core:region/dawnwood");

    internal (float Rise, float Rock) Sample(Vector2 at)
    {
        float along = fromBirchwood ? at.X : wayWidth - at.X;
        if (along < 72f || along > 503f || at.Y <= 21f || at.Y >= 400f)
        {
            return default;
        }

        float index = (at.X - road[0].X) / (road[^1].X - road[0].X) * (road.Length - 1);
        int lower = (int)index;
        float trailY = Mathf.Lerp(road[lower].Y, road[lower + 1].Y, index - lower);
        float offset = (trailY - at.Y) * (fromBirchwood ? 1f : -1f);
        float toe = 45f + 7f * Mathf.Sin(along * 0.028f) + 5f * Mathf.Sin(along * 0.064f + 0.8f);
        float lip = toe + 29f + 10f * Mathf.Sin(along * 0.041f - 0.6f);
        float rear = 133f + 18f * Mathf.Sin(along * 0.019f + 0.7f);
        float endFade = Mathf.SmoothStep(72f, 172f, along) * (1f - Mathf.SmoothStep(365f, 503f, along));
        float falloff = 1f - Mathf.SmoothStep(103f, rear + 39f, offset);
        float face = Mathf.SmoothStep(toe, lip, offset);
                float boundary = Mathf.SmoothStep(21f, 48f, at.Y) * (1f - Mathf.SmoothStep(373f, 400f, at.Y));
        float profile = face * falloff * endFade * boundary;
        float knolls = 0.76f + 0.15f * Mathf.Sin(along * 0.046f + offset * 0.060f)
            + 0.09f * Mathf.Sin(along * 0.079f - offset * 0.036f + 1.1f);
        float stone = Mathf.SmoothStep(toe + 4f, toe + 10f, offset)
            * (1f - Mathf.SmoothStep(lip + 3f, lip + 21f, offset)) * endFade * boundary;
        return (profile * (37f + 18f * knolls), stone);
    }
}
