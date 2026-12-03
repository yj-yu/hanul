using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static (Texture2D Water, Texture2D Glints)? _openSea;

    private void DrawOpenSea(Rect2 field)
    {
        _openSea ??= PaintOpenSea();
        var sea = _openSea.Value;
        DrawTextureRect(sea.Water, field, tile: false);
        if (!GameOptions.LowGraphics && !UiFx.Still)
        {
            // Move the reflection across the crests while the surface itself stays anchored to the map.
            var drift = new Vector2(Mathf.Sin(_time * 0.33f) * 3f, Mathf.Sin(_time * 0.47f) * 2f);
            float shimmer = 0.74f + Mathf.Sin(_time * 0.86f) * 0.23f;
            DrawTextureRect(sea.Glints, new Rect2(field.Position + drift, field.Size), tile: false,
                modulate: new Color(1f, 1f, 1f, shimmer));
        }
    }

    private static (Texture2D Water, Texture2D Glints) PaintOpenSea()
    {
        const int width = 480;
        const int height = 300;
        const ulong seed = 167;
        var water = new byte[width * height * 3];
        var glints = new byte[width * height * 4];
        var deep = new Color("#193e58");
        var swellColor = new Color("#45958f");
        var crestColor = new Color("#88baad");
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float basin = TownGround.Noise((x + y * 0.48f) * 0.013f, y * 0.030f, seed);
                float curl = TownGround.Noise(x * 0.028f, y * 0.050f, seed + 1);
                float broken = TownGround.Noise((x - y * 0.28f) * 0.069f, y * 0.120f, seed + 2);
                float phase = y * 0.51f + x * 0.12f + curl * 5.2f + basin * 2.6f;
                float wave = Mathf.Sin(phase);
                float crest = Mathf.SmoothStep(0.55f, 1f, wave) * Mathf.SmoothStep(0.27f, 0.76f, broken);
                float depth = 0.20f + basin * 0.52f + curl * 0.11f + wave * 0.042f;
                Color pigment = deep.Lerp(swellColor, depth).Lerp(crestColor, crest * 0.30f);
                int pixel = y * width + x;
                water[pixel * 3] = (byte)pigment.R8;
                water[pixel * 3 + 1] = (byte)pigment.G8;
                water[pixel * 3 + 2] = (byte)pigment.B8;

                float reflected = Mathf.SmoothStep(0.25f, 0.92f, crest) * 0.24f;
                glints[pixel * 4] = (byte)crestColor.R8;
                glints[pixel * 4 + 1] = (byte)crestColor.G8;
                glints[pixel * 4 + 2] = (byte)crestColor.B8;
                glints[pixel * 4 + 3] = (byte)(reflected * 255f);
            }
        }

        using Image surface = Image.CreateFromData(width, height, false, Image.Format.Rgb8, water);
        using Image reflections = Image.CreateFromData(width, height, false, Image.Format.Rgba8, glints);
        return (ImageTexture.CreateFromImage(surface), ImageTexture.CreateFromImage(reflections));
    }
}

