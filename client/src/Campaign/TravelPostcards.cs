using System.Text.Json;
using Godot;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Campaign;

internal static class TravelPostcards
{
    private const string DirectoryName = "user://postcards";

    internal static bool Save(Image image, PostcardArchive.Caption caption)
    {
        try
        {
            string directory = ProjectSettings.GlobalizePath(DirectoryName);
            Directory.CreateDirectory(directory);
            string name = $"{DateTime.UtcNow.Ticks:D19}-{Guid.NewGuid():N}";
            string path = Path.Combine(directory, name);
            if (image.SavePng(path + ".png") != Error.Ok)
            {
                return false;
            }
            File.WriteAllText(path + ".json", JsonSerializer.Serialize(caption));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning(error.Message);
            return false;
        }
    }

    internal static IReadOnlyList<PostcardArchive.Card> Recent() =>
        PostcardArchive.Recent(ProjectSettings.GlobalizePath(DirectoryName), error => GD.PushWarning(error.Message));
}
