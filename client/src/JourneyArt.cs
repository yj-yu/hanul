using Godot;

namespace Hanul.Client;

// Runtime assets are raw PNGs, including on export. Each sheet has its own
// pixel layout. Reject a mismatched pack before sampling the wrong rectangle.
internal static class JourneyArt
{
    internal static readonly Lazy<Texture2D?> Meadow = new(() => Sheet("meadow", 256, 256, true));
    internal static readonly Lazy<Texture2D?> Waybook = new(() => Sheet("waybook", 192, 96, false));
    internal static readonly Lazy<Texture2D?> Peaks = new(() => Sheet("dawn_pass", 896, 896, false));
    internal static readonly Lazy<Texture2D?> Reeds = new(() => Sheet("reed_rows", 192, 96, true));

    private static Texture2D? Sheet(string name, int width, int height, bool mipmaps)
    {
        string path = $"res://assets/hd2d/journey/{name}.png";
        if (!Godot.FileAccess.FileExists(path)) return null;
        using var image = new Image();
        if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) != Error.Ok
            || image.GetWidth() != width || image.GetHeight() != height)
        {
            return null;
        }
        if (mipmaps) image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
