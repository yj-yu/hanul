using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>
/// The painted vignettes of the codex (tools/codexpaint): one or more pictures per lore category, plus one for the
/// chronicle and one for the tales; an entry always shows the same picture of its category.
/// </summary>
public sealed class CodexArt
{
    private const string Root = "res://assets/codex/";
    private static CodexArt? _shared;
    private readonly Dictionary<string, List<AtlasTexture>> _byShelf = new();

    private CodexArt()
    {
        string text = Godot.FileAccess.GetFileAsString(Root + "codex.json");
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(Root + "codex.png");
        var image = new Image();
        if (text.Length == 0 || bytes.Length == 0 || image.LoadPngFromBuffer(bytes) != Error.Ok)
        {
            return;
        }

        ImageTexture sheet = ImageTexture.CreateFromImage(image);
        using var doc = JsonDocument.Parse(text);
        foreach (JsonProperty piece in doc.RootElement.GetProperty("pieces").EnumerateObject().OrderBy(p => p.Name, System.StringComparer.Ordinal))
        {
            int[] r = piece.Value.EnumerateArray().Select(v => v.GetInt32()).ToArray();
            string shelf = piece.Name[..piece.Name.LastIndexOf('_')];
            if (!_byShelf.TryGetValue(shelf, out List<AtlasTexture>? list))
            {
                list = new List<AtlasTexture>();
                _byShelf[shelf] = list;
            }

            list.Add(new AtlasTexture { Atlas = sheet, Region = new Rect2(r[0], r[1], r[2], r[3]) });
        }
    }

    public static CodexArt Shared => _shared ??= new CodexArt();

    /// <summary>The vignette of a shelf ("myth", "chronicle", "tales" ...) for the entry keyed <paramref name="key"/>, or null.</summary>
    public Texture2D? Of(string shelf, int key) =>
        _byShelf.TryGetValue(shelf, out List<AtlasTexture>? list) && list.Count > 0 ? list[(int)((uint)key % (uint)list.Count)] : null;

    /// <summary>The vignette of a lore category's entry.</summary>
    public Texture2D? Of(LoreCategory category, int key) => Of(category.ToString().ToLowerInvariant(), key);
}
