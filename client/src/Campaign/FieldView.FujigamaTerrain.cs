using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static readonly ContentId FujigamaRegion = ContentId.Parse("core:region/fujigama");
    private static readonly ContentId FujigamaTrailLandmark = ContentId.Parse("core:landmark/lantern_road_fujigama");

    private BasaltRidge? FindFujigamaRidge(CampaignWorld world)
    {
        if (_way >= 0 || !_river || world.RegionData(_region).Id != FujigamaRegion)
        {
            return null;
        }

        FieldSite? trail = _sites.Find(site => world.LandmarkOf(world.Sites[site.Id])?.Id == FujigamaTrailLandmark);
        if (trail is null)
        {
            return null;
        }

        Vector2 behind = -SiteFacingRoad(trail.Feet);
        ReadOnlySpan<float> directions = [0f, -0.44f, 0.44f, -0.87f, 0.87f, -1.19f, 1.19f];
        ReadOnlySpan<float> distances = [101f, 122f, 144f];
        foreach (float distance in distances)
        {
            foreach (float angle in directions)
            {
                Vector2 across = behind.Rotated(angle);
                Vector2 along = across.Orthogonal();
                var ridge = new BasaltRidge(trail.Feet + across * distance, along, across);
                if (Fits(ridge))
                {
                    return ridge;
                }
            }
        }
        return null;

        bool Fits(BasaltRidge ridge)
        {
            // Sample beyond the actual rise to protect the flat walking lane when the height grid interpolates.
            const int halfSteps = 6;
            for (int y = -halfSteps; y <= halfSteps; y++)
            {
                for (int x = -halfSteps; x <= halfSteps; x++)
                {
                    var sample = new Vector2(x, y) / halfSteps;
                    if (sample.LengthSquared() > 1.08f)
                    {
                        continue;
                    }
                    Vector2 at = ridge.Centre + ridge.Along * (sample.X * (BasaltRidge.LongRadius + 9f))
                        + ridge.Across * (sample.Y * (BasaltRidge.ShortRadius + 9f));
                    if (!Walkable(at) || IsWater(at) || NearRoad(at, 35f)
                        || TerrainClearance(at, 107f) <= 0f
                        || _solid.Exists(solid => solid.Grow(5f).HasPoint(at)))
                    {
                        return false;
                    }
                }
            }
            return true;
        }
    }
}

/// <summary>A low, terraced lava ridge behind a walkable landmark, sampled by the existing field ground.</summary>
internal readonly record struct BasaltRidge(Vector2 Centre, Vector2 Along, Vector2 Across)
{
    internal const float LongRadius = 54f;
    internal const float ShortRadius = 34f;

    internal float Elevation(Vector2 at)
    {
        float depth = Profile(at);
        return 5.5f * Mathf.SmoothStep(0.01f, 0.31f, depth)
            + 10.4f * Mathf.SmoothStep(0.29f, 0.63f, depth)
            + 13.6f * Mathf.SmoothStep(0.57f, 0.93f, depth);
    }

    internal float ExposedRock(Vector2 at) => Mathf.SmoothStep(0.09f, 0.58f, Profile(at));

    private float Profile(Vector2 at)
    {
        Vector2 offset = at - Centre;
        float along = offset.Dot(Along) / LongRadius;
        float across = offset.Dot(Across) / ShortRadius;
        float radius = along * along + across * across;
        if (radius >= 1f)
        {
            return 0f;
        }

        // The older lower flow runs wider; a weathered crease interrupts the upper shelf.
        float edge = 1f - radius;
        float fold = 0.86f + 0.15f * Mathf.Sin(along * 5.7f - across * 1.84f + 0.41f)
            + 0.09f * Mathf.Sin(along * 9.2f + across * 4.25f);
        return Mathf.Max(0f, edge * fold);
    }
}
