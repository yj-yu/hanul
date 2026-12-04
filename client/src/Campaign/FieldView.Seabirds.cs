using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static readonly string[][] GullPixels =
    {
        new[]
        {
            "...............",
            "...............",
            "##...........##",
            ".#++.......++#.",
            "...+ooo+ooo+...",
            ".....++o++.....",
            ".......#.......",
            "...............",
        },
        new[]
        {
            "##...........##",
            ".#+.........+#.",
            "..#+.......+#..",
            "...+oo.+.oo+...",
            ".....++o++.....",
            ".......#.......",
            "...............",
            "...............",
        },
        new[]
        {
            "...............",
            "...............",
            ".......+.......",
            ".....++o++.....",
            "...+oo+#+oo+...",
            "..#+.......+#..",
            ".#+.........+#.",
            "##...........##",
        },
    };

    private ImageTexture[]? _gullWings;

    private void DrawSeabirds(CampaignWorld world, Vector2 offset)
    {
        if (!_waySea || _seas.Count == 0)
        {
            return;
        }

        float hour = world.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        float light = Mathf.SmoothStep(5f, 7f, hour) * (1f - Mathf.SmoothStep(17.5f, 19.5f, hour));
        if (light <= 0f)
        {
            return;
        }

        var (bay, radius) = _seas[0];
        bool still = GameOptions.LowGraphics || UiFx.Still;
        float time = still ? 0f : _time;
        var view = new Rect2(8f, WayHeaderHeight + 3f, Width - 16f, Height - WayHeaderHeight - 12f);
        for (int flock = 0; flock < 4; flock++)
        {
            float course = time * (0.17f + flock * 0.011f) + flock * 1.75f;
            float centreX = WayWidth * (0.105f + flock * 0.25f) + Mathf.Sin(course) * 109f;
            for (int bird = 0; bird < 3; bird++)
            {
                float bearing = course - bird * 0.10f;
                // Keep enough room between silhouettes when the flock reverses direction.
                float x = centreX + (bird - 1) * (25f + 3f * Mathf.Sin(bearing));
                float fromCentre = (x - bay.X) / radius.X;
                float shore = bay.Y - radius.Y * Mathf.Sqrt(Mathf.Max(0f, 1f - fromCentre * fromCentre));
                float outToSea = 37f + Mathf.Cos(bearing) * 16f + bird * 8f;
                float height = 76f + Mathf.Sin(bearing * 1.3f + bird) * 9f + bird * 5f;
                Vector2 foot = new(x, shore + outToSea);
                Vector2 at = SpatialActive ? _spatial!.ProjectHeight(foot, height) : foot + offset - new Vector2(0f, height * 0.62f);
                if (!view.HasPoint(at))
                {
                    continue;
                }

                float flap = Mathf.Sin(time * 7.4f + bird * 1.92f + flock);
                bool glide = still || Mathf.Sin(time * 1.62f + flock * 0.95f) > -0.09f;
                int wings = glide || Mathf.Abs(flap) < 0.38f ? 0 : flap > 0f ? 1 : 2;
                float scale = 0.9f + bird * 0.065f;
                if (SpatialActive)
                {
                    float apparent = _spatial!.ProjectHeight(foot + new Vector2(16f, 0f), height).DistanceTo(at) / 16f;
                    scale *= Mathf.Clamp(apparent, 0.56f, 1.38f);
                }
                var texture = (_gullWings ??= PaintGullWings())[wings];
                Vector2 size = (texture.GetSize() * scale).Round();
                float alpha = light * (1f - _seaMist * 0.46f);
                DrawTextureRect(texture, new Rect2((at - size * 0.5f).Round(), size), false, new Color(1f, 1f, 1f, alpha));
            }
        }
    }

    private static ImageTexture[] PaintGullWings()
    {
        var frames = new ImageTexture[GullPixels.Length];
        for (int frame = 0; frame < GullPixels.Length; frame++)
        {
            string[] rows = GullPixels[frame];
            using Image image = Image.CreateEmpty(rows[0].Length, rows.Length, false, Image.Format.Rgba8);
            for (int y = 0; y < rows.Length; y++)
            {
                for (int x = 0; x < rows[y].Length; x++)
                {
                    Color tint = rows[y][x] switch
                    {
                        '#' => new Color("#576a70"),
                        '+' => new Color("#9baeb4"),
                        'o' => new Color("#ece4ca"),
                        _ => Colors.Transparent,
                    };
                    image.SetPixel(x, y, tint);
                }
            }
            frames[frame] = ImageTexture.CreateFromImage(image);
        }
        return frames;
    }
}
