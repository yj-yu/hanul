using System;
using Godot;

namespace Hanul.Client.Story;

internal static class KeyArt
{
    internal const string HeroCreation = "res://assets/keyart/hero-creation-observatory.webp";
    internal const string Title = "res://assets/keyart/opening-title.webp";
    internal const string Stars = "res://assets/keyart/opening-stars.webp";
    internal const string Eclipse = "res://assets/keyart/opening-eclipse.webp";
    internal const string Road = "res://assets/keyart/opening-road.webp";
    internal const string SilentTowers = "res://assets/keyart/world-silent-towers.webp";
    internal const string HeavenspireRaised = "res://assets/keyart/world-heavenspire-raised.webp";
    internal const string Claimants = "res://assets/keyart/world-claimants.webp";
    internal const string Strife = "res://assets/keyart/world-strife.webp";

    internal static ImageTexture? Load(string path)
    {
        if (!Godot.FileAccess.FileExists(path))
        {
            return null;
        }

        using var image = new Image();
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
        Error error = path.EndsWith(".webp", StringComparison.Ordinal)
            ? image.LoadWebpFromBuffer(bytes) : image.LoadPngFromBuffer(bytes);
        if (error != Error.Ok)
        {
            GD.PushError($"Could not decode key art {path}: {error}");
            return null;
        }

        return ImageTexture.CreateFromImage(image);
    }
}
