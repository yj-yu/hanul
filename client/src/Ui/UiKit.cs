using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// Loads the painted UI kit (client/assets/ui/hanul, made by tools/uipaint/paint.py): nine-slice pieces with
/// their margins and drop shadows from kit.json, and the 9x9 icon sheet. Missing files fall back to flat boxes and
/// empty icons, so a broken asset never hides a screen.
/// </summary>
public static class UiKit
{
    private const string Root = "res://assets/ui/hanul/";
    private static readonly Dictionary<string, PieceInfo> Infos = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Texture2D?> Textures = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Rect2> IconCells = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, AtlasTexture> IconCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Rect2> PaintedCells = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, AtlasTexture> PaintedCache = new(StringComparer.Ordinal);
    private static Texture2D? _iconSheet;
    private static Texture2D? _paintedSheet;
    private static bool _loaded;

    private readonly record struct PieceInfo(int[] Margin, int[] Content, int Shadow);

    /// <summary>
    /// A style box of a piece: panel, panel_title, panel_glass, card, card_selected, well, button(_hover,_pressed,
    /// _disabled), button_primary(_hover,_pressed), chip(_gold,_red,_jade), keycap, bar, tab, tab_active.
    /// </summary>
    public static StyleBox Box(string piece, int? content = null, float alpha = 1f)
    {
        if (UiTheme.Modern && UiTheme.Piece(piece, alpha) is { } modern)
        {
            if (content is int margin)
            {
                modern.SetContentMarginAll(margin);
            }

            return modern;
        }

        piece = piece switch
        {
            "map_card" or "journey_masthead" or "journey_header" or "campaign_note" => "panel_glass",
            "campaign_plate" => "panel_title",
            "map_card_selected" => "card_selected",
            "button_selected" => "button_hover",
            _ => piece,
        };
        Load();
        Texture2D? texture = Texture(piece);
        if (texture is null || !Infos.TryGetValue(piece, out PieceInfo info))
        {
            var flat = new StyleBoxFlat { BgColor = UiPalette.Panel, BorderColor = UiPalette.Void };
            flat.SetBorderWidthAll(1);
            flat.SetCornerRadiusAll(3);
            flat.SetContentMarginAll(content ?? 6);
            return flat;
        }

        var box = new StyleBoxTexture { Texture = texture, ModulateColor = new Color(1, 1, 1, alpha) };
        box.TextureMarginLeft = info.Margin[0];
        box.TextureMarginTop = info.Margin[1];
        box.TextureMarginRight = info.Margin[2];
        box.TextureMarginBottom = info.Margin[3] + info.Shadow;
        box.ExpandMarginBottom = info.Shadow;
        if (content is int all)
        {
            box.SetContentMarginAll(all);
        }
        else
        {
            box.ContentMarginLeft = info.Content[0];
            box.ContentMarginTop = info.Content[1];
            box.ContentMarginRight = info.Content[2];
            box.ContentMarginBottom = info.Content[3];
        }

        return box;
    }

    /// <summary>A 9x9 icon by name (silver, food, men, morale, fatigue, sword, crown, clock, castle, heart, bolt, scroll, star, pause, play, map, seal, handshake).</summary>
    public static Texture2D? Icon(string name)
    {
        Load();
        if (IconCache.TryGetValue(name, out AtlasTexture? cached))
        {
            return cached;
        }

        if (_iconSheet is null || !IconCells.TryGetValue(name, out Rect2 cell))
        {
            return null;
        }

        var atlas = new AtlasTexture { Atlas = _iconSheet, Region = cell };
        IconCache[name] = atlas;
        return atlas;
    }

    /// <summary>Kit icon names that have a painted resource icon drawn in their place.</summary>
    private static readonly Dictionary<string, string> PaintedAlias = new(StringComparer.Ordinal)
    {
        ["men"] = "troops",
        ["fatigue"] = "rest",
    };

    /// <summary>
    /// The painted 24 px resource icon (resources.png, made by tools/uipaint/resources.py) for a resource or a kit icon
    /// name: silver, gold, renown, prestige, piety, food, rest, rations, order, authority, troops, growth, stress,
    /// morale, tax, land; null when there is none.
    /// </summary>
    public static Texture2D? Painted(string name)
    {
        Load();
        string key = PaintedAlias.TryGetValue(name, out string? alias) ? alias : name;
        if (PaintedCache.TryGetValue(key, out AtlasTexture? cached))
        {
            return cached;
        }

        if (_paintedSheet is null || !PaintedCells.TryGetValue(key, out Rect2 cell))
        {
            return null;
        }

        var atlas = new AtlasTexture { Atlas = _paintedSheet, Region = cell };
        PaintedCache[key] = atlas;
        return atlas;
    }

    /// <summary>
    /// Puts an icon on a picture: the painted resource icon squeezed into <paramref name="size"/> logical pixels (drawn
    /// one to one on a doubled window) when there is one, else the 9x9 kit icon.
    /// </summary>
    public static void SetIcon(TextureRect picture, string name, float size = 12)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (Painted(name) is { } painted)
        {
            picture.Texture = painted;
            picture.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
            picture.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
            picture.CustomMinimumSize = new Vector2(size, size);
            picture.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
            return;
        }

        picture.Texture = Icon(name);
        picture.ExpandMode = TextureRect.ExpandModeEnum.KeepSize;
        picture.StretchMode = TextureRect.StretchModeEnum.KeepCentered;
        picture.CustomMinimumSize = new Vector2(9, 9);
    }

    private static Texture2D? Texture(string piece)
    {
        if (Textures.TryGetValue(piece, out Texture2D? cached))
        {
            return cached;
        }

        Texture2D? texture = LoadPng(Root + piece + ".png");
        Textures[piece] = texture;
        return texture;
    }

    private static void Load()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        string text = Godot.FileAccess.GetFileAsString(Root + "kit.json");
        if (string.IsNullOrEmpty(text))
        {
            GD.PushError($"Missing UI kit {Root}kit.json");
            return;
        }

        using JsonDocument doc = JsonDocument.Parse(text);
        foreach (JsonProperty piece in doc.RootElement.GetProperty("pieces").EnumerateObject())
        {
            int[] margin = ReadInts(piece.Value.GetProperty("margin"));
            int[] content = ReadInts(piece.Value.GetProperty("content"));
            Infos[piece.Name] = new PieceInfo(margin, content, piece.Value.GetProperty("shadow").GetInt32());
        }

        foreach (JsonProperty icon in doc.RootElement.GetProperty("icons").EnumerateObject())
        {
            int[] r = ReadInts(icon.Value);
            IconCells[icon.Name] = new Rect2(r[0], r[1], r[2], r[3]);
        }

        _iconSheet = LoadPng(Root + "icons.png");
        string painted = Godot.FileAccess.GetFileAsString(Root + "resources.json");
        if (painted.Length > 0)
        {
            using JsonDocument icons = JsonDocument.Parse(painted);
            foreach (JsonProperty icon in icons.RootElement.GetProperty("icons").EnumerateObject())
            {
                int[] r = ReadInts(icon.Value);
                PaintedCells[icon.Name] = new Rect2(r[0], r[1], r[2], r[3]);
            }

            _paintedSheet = LoadPng(Root + "resources.png");
        }
    }

    private static int[] ReadInts(JsonElement array)
    {
        var values = new int[array.GetArrayLength()];
        int i = 0;
        foreach (JsonElement value in array.EnumerateArray())
        {
            values[i++] = value.GetInt32();
        }

        return values;
    }

    private static ImageTexture? LoadPng(string path)
    {
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0)
        {
            GD.PushError($"Missing UI picture {path}");
            return null;
        }

        var image = new Image();
        Error error = image.LoadPngFromBuffer(bytes);
        if (error != Error.Ok)
        {
            GD.PushError($"Could not decode UI picture {path}: {error}");
            return null;
        }

        return ImageTexture.CreateFromImage(image);
    }
}
