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

    private readonly Dictionary<string, string> _folkPaths;

    private UnitSprites(int frameSize, string[] frames, Dictionary<string, string> paths, FolkLookInfo[] folkLooks, Dictionary<string, string> folkPaths)
    {
        FrameSize = frameSize;
        Frames = frames;
        _paths = paths;
        FolkLooks = folkLooks;
        _folkPaths = folkPaths;
    }

    /// <summary>Townsfolk outfits, one row each in every culture's folk sheet.</summary>
    public IReadOnlyList<FolkLookInfo> FolkLooks { get; }

    public int FrameSize { get; }

    /// <summary>Generals' own chibis, dressed to match their portraits.</summary>
    public CommanderArt Commanders => _commanders ??= new CommanderArt(FrameSize);

    private CommanderArt? _commanders;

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

        var looks = new List<FolkLookInfo>();
        var folkPaths = new Dictionary<string, string>(StringComparer.Ordinal);
        if (rootElement.TryGetProperty("folk", out JsonElement folk))
        {
            foreach (JsonElement look in folk.GetProperty("looks").EnumerateArray())
            {
                looks.Add(new FolkLookInfo(look.GetProperty("id").GetString() ?? string.Empty, look.GetProperty("sex").GetString() ?? "any"));
            }

            foreach (JsonProperty sheet in folk.GetProperty("sheets").EnumerateObject())
            {
                folkPaths["folk:" + sheet.Name] = sheet.Value.GetString() ?? string.Empty;
            }
        }

        return new UnitSprites(frameSize, frames, paths, looks.ToArray(), folkPaths);
    }

    public ImageTexture? ForUnit(ContentId unit) => Sheet(unit.Value);

    public ImageTexture? ForGeneral(ContentId culture) => Sheet(culture.Value + "#general");

    /// <summary>A culture's townsfolk sheet: one row per look in <see cref="FolkLooks"/>, the unit frames per row.</summary>
    public ImageTexture? ForFolk(ContentId culture) => Sheet("folk:" + culture.Value);

    /// <summary>Index of a look for a townsperson of the given sex, picked steadily from a number such as their id.</summary>
    public int FolkLookFor(bool female, int pick)
    {
        string wanted = female ? "female" : "male";
        var fits = new List<int>();
        for (int i = 0; i < FolkLooks.Count; i++)
        {
            if (FolkLooks[i].Sex == wanted || FolkLooks[i].Sex == "any")
            {
                fits.Add(i);
            }
        }

        return fits.Count == 0 ? -1 : fits[(int)((uint)pick % (uint)fits.Count)];
    }

    /// <summary>Source rectangle of one frame of one look inside a folk sheet.</summary>
    public Rect2 FolkRect(int look, int frame) => new(frame * FrameSize, look * FrameSize, FrameSize, FrameSize);

    /// <summary>Source rectangle of one frame inside a sheet.</summary>
    public Rect2 FrameRect(int frame) => new(frame * FrameSize, 0, FrameSize, FrameSize);

    /// <summary>
    /// The head and upper body of the first look of a frame, a square three fifths of the frame wide, for icons too
    /// small for the whole standing figure.
    /// </summary>
    public Rect2 Bust(int frame)
    {
        int side = FrameSize * 3 / 5;
        return new Rect2(frame * FrameSize + (FrameSize - side) / 2, FrameSize / 5, side, side);
    }

    /// <summary>
    /// A frame in one of the looks a soldier sheet carries (a row each: skin, accents, steel or iron, helmet), picked
    /// steadily from <paramref name="pick"/> such as the soldier's id; sheets with a single row always give row 0.
    /// </summary>
    public Rect2 FrameRect(int frame, Texture2D sheet, int pick)
    {
        int rows = Math.Max(1, sheet.GetHeight() / FrameSize);
        int row = (int)((uint)(pick * 2654435761u) % (uint)rows);
        return new Rect2(frame * FrameSize, row * FrameSize, FrameSize, FrameSize);
    }

    private ImageTexture? Sheet(string key)
    {
        if (_sheets.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        if (!_paths.TryGetValue(key, out string? relative) && !_folkPaths.TryGetValue(key, out relative))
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

/// <summary>A townsfolk outfit as the atlas lists it: its id and who wears it (male, female or any).</summary>
public readonly record struct FolkLookInfo(string Id, string Sex);
