using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Texture2D? _decorationTile;
    private readonly Dictionary<Texture2D, Texture2D> _localDecorations = new();
    private readonly Dictionary<Texture2D, Texture2D> _localArchitecture = new();
    private Color _decorationGround = new("#778360");
    private ImageTexture? _decorationContact;
    private bool _flatJungleGround;
    private Texture2D? _flatJungleFloor;

    private Texture2D? FlatGroundTile() =>
        _flatJungleGround && _tile is { } jungle ? _flatJungleFloor ??= BuildJungleFloor(jungle) : _tile;

    private Texture2D BuildJungleFloor(Texture2D jungle)
    {
        using Image? forest = _ground?.Tile("forest")?.GetImage();
        using Image leaves = jungle.GetImage();
        if (forest is null || forest.IsEmpty() || leaves.IsEmpty() || forest.GetSize() != leaves.GetSize())
        {
            return jungle;
        }

        // Keep the small litter and moss near the ground, letting the larger leaves read through as patches.
        forest.ClearMipmaps();
        leaves.ClearMipmaps();
        forest.Convert(Image.Format.Rgba8);
        leaves.Convert(Image.Format.Rgba8);
        byte[] floor = forest.GetData();
        byte[] canopy = leaves.GetData();
        var soil = new Color("#494632");
        for (int i = 0; i < floor.Length; i += 4)
        {
            var litter = new Color(floor[i] / 255f, floor[i + 1] / 255f, floor[i + 2] / 255f);
            var leaf = new Color(canopy[i] / 255f, canopy[i + 1] / 255f, canopy[i + 2] / 255f);
            Color ground = litter.Lerp(leaf, 0.30f).Lerp(soil, 0.18f);
            floor[i] = (byte)Mathf.RoundToInt(ground.R * 255f);
            floor[i + 1] = (byte)Mathf.RoundToInt(ground.G * 255f);
            floor[i + 2] = (byte)Mathf.RoundToInt(ground.B * 255f);
        }

        using Image result = Image.CreateFromData(forest.GetWidth(), forest.GetHeight(), false, Image.Format.Rgba8, floor);
        return ImageTexture.CreateFromImage(result);
    }

    private void UpdateDecorationGround()
    {
        if (_decorationTile != _tile)
        {
            _decorationTile = _tile;
            _localDecorations.Clear();
            _localArchitecture.Clear();
            _decorationGround = AverageGround(_tile);
        }
    }

    private Texture2D GroundedDecoration(Texture2D sheet, bool architecture = false)
    {
        UpdateDecorationGround();
        var cache = architecture ? _localArchitecture : _localDecorations;
        if (cache.TryGetValue(sheet, out Texture2D? prepared))
        {
            return prepared;
        }

        using Image source = sheet.GetImage();
        if (source.IsEmpty())
        {
            cache.Add(sheet, sheet);
            return sheet;
        }

        // Use the land tile's hue to take the black out of the silhouette without losing its pixel shape.
        Color ink = _decorationGround.Darkened(0.44f).Lerp(new Color("#44484c"), 0.30f);
        int width = source.GetWidth();
        int height = source.GetHeight();
        source.Convert(Image.Format.Rgba8);
        byte[] pixels = source.GetData();
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = (y * width + x) * 4;
                if (pixels[at + 3] == 0)
                {
                    continue;
                }

                Color art = new(pixels[at] / 255f, pixels[at + 1] / 255f, pixels[at + 2] / 255f);
                float luminance = art.R * 0.25f + art.G * 0.60f + art.B * 0.15f;
                float shadow = 1f - Mathf.SmoothStep(0.055f, 0.31f, luminance);
                float saturation = Mathf.Max(art.R, Mathf.Max(art.G, art.B)) - Mathf.Min(art.R, Mathf.Min(art.G, art.B));
                Color local = art.Lerp(new Color(luminance, luminance, luminance), 0.18f + saturation * 0.30f);
                local = local.Lerp(_decorationGround, 0.19f).Lerp(ink, shadow * 0.72f);
                if (architecture)
                {
                    // Hold on to the culture's roof colours and lit windows.
                    local = local.Lerp(art, Mathf.Lerp(0.24f, 0.75f, Mathf.SmoothStep(0.31f, 0.78f, luminance)));
                }
                pixels[at] = (byte)Mathf.RoundToInt(local.R * 255f);
                pixels[at + 1] = (byte)Mathf.RoundToInt(local.G * 255f);
                pixels[at + 2] = (byte)Mathf.RoundToInt(local.B * 255f);
            }
        }

        using Image matched = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
        Texture2D localSheet = ImageTexture.CreateFromImage(matched);
        cache.Add(sheet, localSheet);
        return localSheet;
    }

    private static Color AverageGround(Texture2D? tile)
    {
        Color fallback = new("#778360");
        using Image? image = tile?.GetImage();
        if (image is null || image.IsEmpty())
        {
            return fallback;
        }

        Color total = new(0f, 0f, 0f, 0f);
        const int steps = 8;
        for (int y = 0; y < steps; y++)
        {
            for (int x = 0; x < steps; x++)
            {
                total += image.GetPixel((x * 2 + 1) * image.GetWidth() / (steps * 2),
                    (y * 2 + 1) * image.GetHeight() / (steps * 2));
            }
        }
        return total / (steps * steps);
    }

    private Action PrepareFlatDecoration(GroundArt ground, GroundArt.Decoration piece)
    {
        // The layout rebuild clears the draw cache when the terrain or water footprint changes.
        Texture2D sheet = GroundedDecoration(ground.SheetOf(piece));
        Rect2 destination = piece.Destination;
        Rect2 source = piece.Source;
        if (destination.Size.Y >= 16f && piece.Name is not ("reeds" or "lily") && !IsWater(piece.Feet))
        {
            ImageTexture contact = _decorationContact ??= PaintDecorationContact();
            Rect2 bounds = DecorationContactBounds(piece.Feet, destination.Size.X);
            Color shade = DecorationContactShade();
            return () =>
            {
                DrawTextureRect(contact, Offset(bounds), false, shade);
                DrawTextureRectRegion(sheet, Offset(destination), source);
            };
        }

        return () => DrawTextureRectRegion(sheet, Offset(destination), source);

        Rect2 Offset(Rect2 rect) => new(rect.Position + _flatDecorationOffset, rect.Size);
    }

    private void DrawDecorationContact(Vector2 feet, float spriteWidth)
    {
        UpdateDecorationGround();
        _decorationContact ??= PaintDecorationContact();
        DrawTextureRect(_decorationContact, DecorationContactBounds(feet, spriteWidth), false, DecorationContactShade());
    }

    private Color DecorationContactShade() => new(_decorationGround.Darkened(0.65f), 0.58f);

    private static Rect2 DecorationContactBounds(Vector2 feet, float spriteWidth)
    {
        float width = Mathf.Clamp(spriteWidth * 0.72f, 8f, 64f);
        float height = Mathf.Clamp(width * 0.24f, 3f, 9f);
        Vector2 baseAt = feet + new Vector2(width * 0.08f, 0.5f);
        return new Rect2(baseAt - new Vector2(width, height) / 2, new Vector2(width, height));
    }

    private static ImageTexture PaintDecorationContact()
    {
        const int size = 20;
        using Image contact = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 point = new Vector2(x + 0.5f, y + 0.5f) / (size * 0.5f) - Vector2.One;
                contact.SetPixel(x, y, new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0.06f, 1f, point.LengthSquared())));
            }
        }
        return ImageTexture.CreateFromImage(contact);
    }
}
