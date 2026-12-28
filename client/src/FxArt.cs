using System.Text.Json;
using Godot;

namespace Hanul.Client;

/// <summary>
/// A sheet painted by tools/fxpaint/paint.py (the effects: flames, smoke, dust, sparks, embers, arrows; or the
/// siege engines: rams, towers, ladders, wrecks), loaded straight from the PNG like the unit sprites, with each effect's frames and playback speed.
/// </summary>
public sealed class FxArt
{
    private const string Root = "res://assets/fx/";
    private readonly Dictionary<string, (float Fps, Rect2[] Frames)> _anims;

    // These fixed atlases contain pixels and frame rectangles only. Playback,
    // faction colours and weather remain with the scene. Don't retain arbitrary
    // pack names or cache failed loads.
    private static readonly Dictionary<string, FxArt> Shared = new(StringComparer.Ordinal);

    private FxArt(ImageTexture sheet, Dictionary<string, (float, Rect2[])> anims)
    {
        Sheet = sheet;
        _anims = anims;
    }

    public ImageTexture Sheet { get; }

    /// <summary>Reads a sheet and its atlas ("fx" for effects, "siege" for engines), or null when the painter has not been run.</summary>
    public static FxArt? Load(string name = "fx")
    {
        if (Shared.TryGetValue(name, out var loaded) && GodotObject.IsInstanceValid(loaded.Sheet))
            return loaded;

        string json = Godot.FileAccess.GetFileAsString(Root + name + ".json");
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        using JsonDocument doc = JsonDocument.Parse(json);
        using var image = new Image();
        if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(Root + doc.RootElement.GetProperty("sheet").GetString())) != Error.Ok)
        {
            return null;
        }

        var anims = new Dictionary<string, (float, Rect2[])>(StringComparer.Ordinal);
        foreach (JsonProperty anim in doc.RootElement.GetProperty("anims").EnumerateObject())
        {
            Rect2[] frames = anim.Value.GetProperty("frames").EnumerateArray()
                .Select(r => new Rect2(r[0].GetInt32(), r[1].GetInt32(), r[2].GetInt32(), r[3].GetInt32()))
                .ToArray();
            anims[anim.Name] = (anim.Value.GetProperty("fps").GetSingle(), frames);
        }

        var art = new FxArt(ImageTexture.CreateFromImage(image), anims);
        if (name is "weather" or "ships" or "fx" or "skills" or "banners") Shared[name] = art;
        return art;
    }

    /// <summary>How many frames an effect has, 0 when the sheet lacks it.</summary>
    /// <summary>The size of an animation's first frame, or zero when the sheet lacks it.</summary>
    public Vector2 FrameSize(string name) => _anims.TryGetValue(name, out var a) && a.Frames.Length > 0 ? a.Frames[0].Size : Vector2.Zero;

    internal float FrameReach(string name)
    {
        float reach = 0f;
        if (_anims.TryGetValue(name, out var animation))
        {
            foreach (Rect2 frame in animation.Frames)
            {
                reach = Math.Max(reach, Math.Max(frame.Size.X / 2f, frame.Size.Y));
            }
        }
        return reach;
    }

    public int FrameCount(string name) => _anims.TryGetValue(name, out var a) ? a.Frames.Length : 0;

    /// <summary>Seconds one play-through of an effect lasts.</summary>
    public float Duration(string name) => _anims.TryGetValue(name, out var a) ? a.Frames.Length / a.Fps : 0f;

    /// <summary>The frame an effect shows after <paramref name="seconds"/>; looping effects wrap round.</summary>
    public int FrameAt(string name, float seconds, bool loop)
    {
        if (!_anims.TryGetValue(name, out var a))
        {
            return 0;
        }

        int frame = (int)(seconds * a.Fps);
        return loop ? (int)((uint)frame % (uint)a.Frames.Length) : Math.Min(frame, a.Frames.Length - 1);
    }

    /// <summary>Draws one frame with its bottom centre on <paramref name="feet"/> (flames, dust standing on the ground).</summary>
    public void DrawStanding(CanvasItem canvas, string name, int frame, Vector2 feet, Color modulate, float scale = 1f, bool flip = false)
    {
        if (!_anims.TryGetValue(name, out var a))
        {
            return;
        }

        Rect2 src = a.Frames[Math.Clamp(frame, 0, a.Frames.Length - 1)];
        Vector2 size = src.Size * scale;
        var rect = new Rect2((feet - new Vector2(size.X / 2f, size.Y)).Round(), size);
        if (flip)
        {
            // A negative width mirrors the frame about its own centre, for things facing left.
            rect = new Rect2(rect.Position + new Vector2(size.X, 0), new Vector2(-size.X, size.Y));
        }

        canvas.DrawTextureRectRegion(Sheet, rect, src, modulate);
    }

    /// <summary>Draws one frame centred on <paramref name="centre"/>, turned by <paramref name="angle"/> radians (arrows in flight).</summary>
    public void DrawTurned(CanvasItem canvas, string name, int frame, Vector2 centre, float angle, Color modulate)
    {
        if (!_anims.TryGetValue(name, out var a))
        {
            return;
        }

        Rect2 src = a.Frames[frame];
        canvas.DrawSetTransform(centre.Round(), angle, Vector2.One);
        canvas.DrawTextureRectRegion(Sheet, new Rect2(-src.Size / 2f, src.Size), src, modulate);
        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
