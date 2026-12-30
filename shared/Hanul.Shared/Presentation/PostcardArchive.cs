using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hanul.Shared.Presentation;

/// <summary>Reads local journey postcards without letting one damaged or unavailable caption hide older ones.</summary>
public static partial class PostcardArchive
{
    public sealed record Caption(string Place, string Date, string? Region);
    public sealed record Card(string ImagePath, Caption Caption);

    [JsonSerializable(typeof(Caption))]
    private sealed partial class CaptionJson : JsonSerializerContext
    {
    }

    public static string WriteCaption(Caption caption) => JsonSerializer.Serialize(caption, CaptionJson.Default.Caption);

    /// <summary>Reselecting the displayed postcard should not rebuild the journal or decode its PNG again.</summary>
    public static bool SelectionChanged(string? displayedPath, string? requestedPath) =>
        !string.IsNullOrEmpty(requestedPath) && !string.Equals(displayedPath, requestedPath, StringComparison.Ordinal);

    public static IReadOnlyList<Card> Recent(string directory, Action<Exception>? onReadError = null)
    {
        var cards = new List<Card>();
        if (!Directory.Exists(directory))
        {
            return cards;
        }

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
                    if (JsonSerializer.Deserialize(File.ReadAllText(path), CaptionJson.Default.Caption) is { } caption
                        && !string.IsNullOrEmpty(caption.Place) && !string.IsNullOrEmpty(caption.Date))
                    {
                        cards.Add(new Card(imagePath, caption));
                    }
                }
                catch (JsonException)
                {
                    // Older or damaged metadata should not prevent the next postcard from being read.
                    continue;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    onReadError?.Invoke(error);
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
            onReadError?.Invoke(error);
        }

        return cards;
    }
}
