using System.Text.Json;
using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// Sprite sheets produced by tools/Hanul.SpriteGen, loaded straight from the PNG files (they are kept
/// un-imported so the generator's output is what ships). One sheet per unit type and per culture's general.
/// </summary>
public sealed class UnitSprites
{
    public const string Root = "res://assets/sprites/";

    private readonly Dictionary<string, ImageTexture> _sheets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _paths;

    private UnitSprites(int frameSize, string[] frames, Dictionary<string, string> paths)
    {
        FrameSize = frameSize;
        Frames = frames;
        _paths = paths;
    }

    public int FrameSize { get; }

    public IReadOnlyList<string> Frames { get; }

    public static UnitSprites Load()
    {
        string json = Godot.FileAccess.GetFileAsString(Root + "atlas.json");
        if (string.IsNullOrEmpty(json))
        {
            throw new InvalidOperationException("Sprite atlas missing: run `dotnet run --project tools/Hanul.SpriteGen -- --content content --out client/assets/sprites`.");
        }

        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement rootElement = doc.RootElement;
        int frameSize = rootElement.GetProperty("frameSize").GetInt32();
        string[] frames = rootElement.GetProperty("frames").EnumerateArray().Select(f => f.GetString() ?? string.Empty).ToArray();
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty sheet in rootElement.GetProperty("sheets").EnumerateObject())
        {
            paths[sheet.Name] = sheet.Value.GetString() ?? string.Empty;
        }

        return new UnitSprites(frameSize, frames, paths);
    }

    public ImageTexture? ForUnit(ContentId unit) => Sheet(unit.Value);

    public ImageTexture? ForGeneral(ContentId culture) => Sheet(culture.Value + "#general");

    /// <summary>Source rectangle of one frame inside a sheet.</summary>
    public Rect2 FrameRect(int frame) => new(frame * FrameSize, 0, FrameSize, FrameSize);

    private ImageTexture? Sheet(string key)
    {
        if (_sheets.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        if (!_paths.TryGetValue(key, out string? relative))
        {
            return null;
        }

        byte[] bytes = Godot.FileAccess.GetFileAsBytes(Root + relative);
        var image = new Image();
        Error error = image.LoadPngFromBuffer(bytes);
        if (error != Error.Ok)
        {
            GD.PushError($"Could not decode sprite sheet {relative}: {error}");
            return null;
        }

        ImageTexture texture = ImageTexture.CreateFromImage(image);
        _sheets[key] = texture;
        return texture;
    }
}
