using Godot;

namespace Hanul.Client;

/// <summary>
/// A small pool of 2D point lights for the battlefield: burning woods, generals' skills going off and, after dark,
/// the torches the generals carry. The scene lists the sources each frame; the pool reuses at most a fixed number of
/// lights (the brightest win), which keeps the cost flat on modest machines.
/// </summary>
public sealed partial class BattleLights : Node2D
{
    private const int MaxLights = 14;
    internal const int GlowRadius = 32;

    private readonly List<PointLight2D> _pool = new();
    private readonly List<(Vector2 At, Color Colour, float Energy, float Scale)> _sources = new();
    private Texture2D? _glow;
    private Rect2 _view;

    /// <summary>Starts a new frame's list of lights.</summary>
    public void Begin(Rect2 view)
    {
        _view = view;
        _sources.Clear();
    }

    /// <summary>Adds a light at a place in field pixels; scale 1 is about 64 px across.</summary>
    public void Add(Vector2 at, Color colour, float energy, float scale)
    {
        if (energy > 0f && _view.Grow(GlowRadius * scale).HasPoint(at))
        {
            _sources.Add((at, colour, energy, scale));
        }
    }

    /// <summary>Places the pool's lights on the brightest sources and puts the rest out.</summary>
    public void End()
    {
        _sources.Sort((a, b) => (b.Energy * b.Scale).CompareTo(a.Energy * a.Scale));
        int used = Math.Min(MaxLights, _sources.Count);
        while (_pool.Count < used)
        {
            _glow ??= MakeGlow();
            var light = new PointLight2D { Texture = _glow, BlendMode = Light2D.BlendModeEnum.Add, TextureScale = 1f };
            AddChild(light);
            _pool.Add(light);
        }

        for (int i = 0; i < _pool.Count; i++)
        {
            PointLight2D light = _pool[i];
            if (i >= used)
            {
                light.Enabled = false;
                continue;
            }

            (Vector2 at, Color colour, float energy, float scale) = _sources[i];
            light.Enabled = true;
            light.Position = at;
            light.Color = colour;
            light.Energy = energy;
            light.TextureScale = scale;
        }
    }

    /// <summary>A soft round glow stepped into a few rings, so the light falls off in bands like painted light.</summary>
    private static Texture2D MakeGlow()
    {
        const int Size = GlowRadius * 2;
        var image = Image.CreateEmpty(Size, Size, false, Image.Format.Rgba8);
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float d = new Vector2(x - Size / 2f + 0.5f, y - Size / 2f + 0.5f).Length() / (Size / 2f);
                float v = Mathf.Clamp(1f - d, 0f, 1f);
                v = MathF.Round(v * v * 5f) / 5f;
                image.SetPixel(x, y, new Color(v, v, v, 1f));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }
}
