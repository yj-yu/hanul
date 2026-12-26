using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private enum RoofFamily { Tile, Wood, Thatch, Mineral, Fabric, Living }

    private readonly record struct RoofSurface(RoofFamily Family, Vector2 JointPitch, Vector2 TextureSpan,
        float JointWidth, float JointShade, bool Stagger = false);

    private static readonly Dictionary<RoofFamily, ImageTexture> RoofTextures = new();
    private static readonly Lazy<Image?> RoofSheet = new(LoadRoofSheet);

    // The sheet is only a source for GetRegion. Upload just the roof tiles we use.
    private static Image? LoadRoofSheet()
    {
        const string path = "res://assets/travel-vistas/roof-materials-2x2.jpg";
        if (Godot.FileAccess.FileExists(path))
        {
            var image = new Image();
            if (image.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok)
            {
                return image;
            }
            image.Dispose();
        }
        return ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path)?.GetImage() : null;
    }

    private static RoofSurface SurfaceForRoof(string? style) => style switch
    {
        "thatch" or "palm" or "reed" => new(RoofFamily.Thatch, new Vector2(71f, 71f), new Vector2(57f, 126f), 0f, 1f),
        "leaf" or "turf" => new(RoofFamily.Living, new Vector2(74f, 74f), new Vector2(71f, 85f), 0f, 1f),
        "sail" or "hide" or "felt" => new(RoofFamily.Fabric, new Vector2(32f, 36f), new Vector2(94f, 119f), 0.34f, 0.85f),
        "flat" or "dome" or "terrace" => new(RoofFamily.Mineral, new Vector2(110f, 110f), new Vector2(89f, 105f), 0f, 1f),
        "shell" => new(RoofFamily.Tile, new Vector2(6.4f, 8.6f), new Vector2(86f, 97f), 0.67f, 0.75f, true),
        "shingle" => new(RoofFamily.Wood, new Vector2(8f, 6.5f), new Vector2(79f, 102f), 0.42f, 0.72f, true),
        "slate" => new(RoofFamily.Mineral, new Vector2(8f, 6.5f), new Vector2(79f, 102f), 0.35f, 0.80f, true),
        _ => new(RoofFamily.Tile, new Vector2(4.3f, 9.8f), new Vector2(101f, 124f), 0.54f, 0.73f),
    };

    private static Color RoofPigment(Color source, RoofFamily family)
    {
        float grey = source.R * 0.26f + source.G * 0.54f + source.B * 0.20f;
        var neutral = new Color(grey, grey * 0.98f, grey * 0.93f);
        float baseShade = family switch
        {
            RoofFamily.Mineral => 0.20f,
            RoofFamily.Thatch or RoofFamily.Living => 0.14f,
            RoofFamily.Tile or RoofFamily.Wood => 0.11f,
            _ => 0.045f,
        };
        return source.Lerp(neutral, family == RoofFamily.Tile ? 0.30f : 0.19f).Darkened(baseShade);
    }

    private Texture2D? RoofTexture(RoofFamily family)
    {
        if (family == RoofFamily.Living)
        {
            return MaterialTile(TerrainMaterial.Woodland);
        }

        if (family == RoofFamily.Fabric)
        {
            return null;
        }
        if (RoofSheet.Value is not { } sheet || sheet.GetWidth() != 512 || sheet.GetHeight() != 512)
        {
            return null;
        }
        if (!RoofTextures.TryGetValue(family, out ImageTexture? texture))
        {
            int id = (int)family;
            using Image tile = sheet.GetRegion(new Rect2I(id % 2 * 256, id / 2 * 256, 256, 256));
            tile.GenerateMipmaps();
            texture = ImageTexture.CreateFromImage(tile);
            RoofTextures.Add(family, texture);
        }
        return texture;
    }
}
