using System.Text.Json;
using Godot;

namespace Hanul.Client.Campaign;

internal static class TravelPostcards
{
    private const string DirectoryName = "user://postcards";

    internal sealed record Caption(string Place, string Date, string Region);
    internal sealed record Card(string ImagePath, Caption Caption);

    internal static bool Save(Image image, Caption caption)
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

    internal static IReadOnlyList<Card> Recent()
    {
        string directory = ProjectSettings.GlobalizePath(DirectoryName);
        if (!Directory.Exists(directory))
        {
            return Array.Empty<Card>();
        }

        var cards = new List<Card>();
        try
        {
            foreach (string path in Directory.EnumerateFiles(directory, "*.json").OrderByDescending(path => path, StringComparer.Ordinal))
            {
                string imagePath = Path.ChangeExtension(path, ".png");
                if (!File.Exists(imagePath))
                {
                    continue;
                }

                try
                {
                    if (JsonSerializer.Deserialize<Caption>(File.ReadAllText(path)) is { } caption
                        && !string.IsNullOrEmpty(caption.Place) && !string.IsNullOrEmpty(caption.Date))
                    {
                        cards.Add(new Card(imagePath, caption));
                    }
                }
                catch (JsonException)
                {
                    continue;
                }

                if (cards.Count == 12)
                {
                    break;
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning(error.Message);
        }
        return cards;
    }
}
