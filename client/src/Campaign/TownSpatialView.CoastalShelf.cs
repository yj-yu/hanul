using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal const float CoastalWestArchBend = -0.53f;
    internal const float CoastalEastArchBend = 0.58f;
    internal const float CoastalArchWaterline = 0.88f;

    private void AddCoastalShelf(Vector2 centre, Vector2 radii, Vector2 inland, IReadOnlyCollection<Vector2> berths)
    {
        const int sections = 7;
        const float angularSpacing = 0.148f;
        var shelf = FieldSurface();
        // Each ledge rises from a submerged toe through a dark wet face and a narrow pale seam.
        ReadOnlySpan<(float Offset, float Rise)> profile =
        [
            (-7.5f, 0f), (-5.5f, 0.21f), (-3.6f, 0.32f),
            ( 0.8f, 0.84f), ( 6.0f, 1f), (12.0f, 0f),
        ];
        ReadOnlySpan<Color> bands =
        [
            new Color("#777368"), new Color("#b5a68c"), new Color("#958572"),
            new Color("#c1b095"), new Color("#a29b86"),
        ];
        Span<Vector3> previous = stackalloc Vector3[profile.Length];
        Span<Vector3> current = stackalloc Vector3[profile.Length];
        bool hasRock = false;
        float heading = inland.Angle();
        for (int patch = -6; patch <= 6; patch++)
        {
            float shape = Mathf.Sin(patch * 2.417f + 0.31f);
            float bend = patch * angularSpacing + shape * 0.014f;
            float halfWidth = 0.047f + 0.015f * Mathf.Cos(patch * 1.62f + 1.2f);
            if (Mathf.Abs(bend - CoastalWestArchBend) < halfWidth + 0.022f ||
                Mathf.Abs(bend - CoastalEastArchBend) < halfWidth + 0.022f)
            {
                continue;
            }

            bool hasPrevious = false;
            for (int section = 0; section <= sections; section++)
            {
                float progress = section / (float)sections;
                float angle = heading + bend + (progress * 2f - 1f) * halfWidth;
                Vector2 direction = Vector2.FromAngle(angle);
                Vector2 edge = centre + direction * radii;
                if (berths.Any(berth => berth.DistanceSquaredTo(edge) < 42f * 42f))
                {
                    hasPrevious = false;
                    continue;
                }

                Vector2 outward = (direction / radii).Normalized();
                float joint = Mathf.SmoothStep(0f, 0.32f, Mathf.Min(progress, 1f - progress));
                float fracture = Mathf.Sin(patch * 1.71f + section * 2.06f);
                float height = joint * (6.4f + shape * 1.7f + fracture * 0.95f);
                float setback = (1f - joint) * 6f + Mathf.Sin(section * 1.12f + patch * 2.04f) * 3.6f;
                for (int row = 0; row < profile.Length; row++)
                {
                    (float offset, float rise) = profile[row];
                    Vector2 at = edge + outward * (offset + setback + row * fracture * 0.31f);
                    // Bury the back and the tapered ends to join the existing sand surface.
                    current[row] = GroundSpatial(at, height * rise - 0.16f);
                }

                if (hasPrevious)
                {
                    for (int band = 0; band < bands.Length; band++)
                    {
                        Color tone = bands[band];
                        float chip = Mathf.Sin(patch * 2.02f + section * 1.81f + band * 0.91f);
                        Color face = chip >= 0f ? tone.Lightened(chip * 0.10f) : tone.Darkened(-chip * 0.12f);
                        Triangle(previous[band], previous[band + 1], current[band], face);
                        Triangle(previous[band + 1], current[band + 1], current[band], face.Darkened(0.035f));
                    }
                    hasRock = true;
                }
                current.CopyTo(previous);
                hasPrevious = true;
            }
        }

        if (hasRock)
        {
            var stone = new StandardMaterial3D
            {
                AlbedoTexture = MaterialTile(TerrainMaterial.Sandstone),
                VertexColorUseAsAlbedo = true,
                VertexColorIsSrgb = true,
                Uv1Triplanar = true,
                Uv1Scale = new Vector3(0.031f, 0.053f, 0.041f),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                Roughness = 0.94f,
                SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            };
            AddFieldSurface(shelf, stone);
        }

        void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            shelf.SetNormal((c - a).Cross(b - a).Normalized());
            shelf.SetColor(color);
            shelf.AddVertex(a);
            shelf.AddVertex(b);
            shelf.AddVertex(c);
        }
    }
}
