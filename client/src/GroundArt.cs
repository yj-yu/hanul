using System.Text.Json;
using Godot;

namespace Hanul.Client;

/// <summary>
/// The battlefield ground made by tools/mappaint/ground.py: a seamless texture per terrain and a sheet of
/// decorations (trees, rocks, reeds) that the scene scatters over the field by seed, purely for the eye.
/// </summary>
public sealed class GroundArt
{
    private const string Root = "res://assets/ground/";
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private readonly Manifest _manifest;
    private readonly Dictionary<string, ImageTexture?> _tiles = new(StringComparer.Ordinal);

    private GroundArt(Manifest manifest, ImageTexture decor)
    {
        _manifest = manifest;
        Decor = decor;
    }

    /// <summary>The decoration sheet; <see cref="Decoration.Source"/> cuts one piece out of it.</summary>
    public ImageTexture Decor { get; }

    public static GroundArt? Load()
    {
        string json = Godot.FileAccess.GetFileAsString(Root + "ground.json");
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        Manifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<Manifest>(json, Options);
        }
        catch (JsonException error)
        {
            GD.PushError($"Bad ground manifest: {error.Message}");
            return null;
        }

        ImageTexture? decor = manifest is null ? null : LoadPng(Root + "decor.png");
        return manifest is null || decor is null ? null : new GroundArt(manifest, decor);
    }

    /// <summary>The seamless ground of a terrain, or of the plain when that terrain has none.</summary>
    public ImageTexture? Tile(string terrain)
    {
        string key = Array.IndexOf(_manifest.Terrains, terrain) >= 0 ? terrain : "plain";
        if (!_tiles.TryGetValue(key, out ImageTexture? texture))
        {
            texture = LoadPng(Root + key + ".png");
            _tiles[key] = texture;
        }

        return texture;
    }

    /// <summary>Scatters the terrain's decorations over a square field, the same way for the same seed, sorted by foot.</summary>
    public List<Decoration> Scatter(string terrain, ulong seed, int fieldTiles, int pixelsPerTile)
    {
        var list = new List<Decoration>();
        if (!_manifest.Scatter.TryGetValue(terrain, out ScatterSpec? spec) && !_manifest.Scatter.TryGetValue("plain", out spec))
        {
            return list;
        }

        int salt = 0;
        foreach (char c in terrain)
        {
            salt = salt * 31 + c;
        }

        var rng = new Random(unchecked((int)(seed % int.MaxValue) ^ salt));
        int count = spec.PerThousandTiles * fieldTiles * fieldTiles / 1000;
        float field = fieldTiles * pixelsPerTile;
        for (int i = 0; i < count; i++)
        {
            string piece = spec.Pieces[rng.Next(spec.Pieces.Length)];
            if (!_manifest.Decor.TryGetValue(piece, out DecorCell? cell))
            {
                continue;
            }

            var feet = new Vector2((float)Math.Round(rng.NextDouble() * field), (float)Math.Round(rng.NextDouble() * field));
            list.Add(new Decoration(feet, new Rect2(cell.X, cell.Y, cell.W, cell.H), cell.Feet));
        }

        list.Sort(static (a, b) => a.Feet.Y.CompareTo(b.Feet.Y));
        return list;
    }

    private static ImageTexture? LoadPng(string path)
    {
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0)
        {
            return null;
        }

        var image = new Image();
        Error error = image.LoadPngFromBuffer(bytes);
        if (error != Error.Ok)
        {
            GD.PushError($"Could not decode ground picture {path}: {error}");
            return null;
        }

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>One scattered piece: where its feet stand and which part of the sheet it is.</summary>
    public readonly record struct Decoration(Vector2 Feet, Rect2 Source, int FeetOffset)
    {
        public Rect2 Destination => new(Feet.X - Source.Size.X / 2, Feet.Y - FeetOffset, Source.Size.X, Source.Size.Y);
    }

    private sealed record Manifest(int Version, int Tile, string[] Terrains, Dictionary<string, DecorCell> Decor, Dictionary<string, ScatterSpec> Scatter);

    private sealed record DecorCell(int X, int Y, int W, int H, int Feet);

    private sealed record ScatterSpec(string[] Pieces, int PerThousandTiles);
}
