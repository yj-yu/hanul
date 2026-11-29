using Godot;
using Hanul.Sim.Battle;

namespace Hanul.Client;

/// <summary>
/// The sky over the battlefield drawn in screen space above the soldiers and below the HUD: slanting rain with splashes,
/// drifting snow, or banks of fog rolling across the field. It also says how the weather tints the field's light.
/// Presentation only; the rules the weather changes live in the simulation's <see cref="WeatherRules"/>.
/// </summary>
public partial class BattleWeatherFx : Node2D
{
    private const int Width = 640;
    private const int Height = 360;

    private static readonly Color RainColor = new(0.80f, 0.86f, 0.98f, 0.75f);
    private static readonly Color SplashColor = new(0.85f, 0.9f, 1f, 0.5f);
    private static readonly Color SnowColor = new(1f, 1f, 1f, 0.9f);
    private static readonly Color FogColor = new(0.86f, 0.88f, 0.9f);

    private readonly Random _random = new(11);
    private Vector2[] _drops = Array.Empty<Vector2>();
    private float[] _speeds = Array.Empty<float>();
    private float[] _phases = Array.Empty<float>();
    private readonly List<(Vector2 P, float Life)> _splashes = new();
    private BattleWeather _weather;
    private float _time;
    private Vector2 _lastCamera;
    private bool _cameraKnown;

    /// <summary>The weather being drawn.</summary>
    public BattleWeather Weather => _weather;

    /// <summary>Korean name of the weather for the HUD.</summary>
    public static string NameOf(BattleWeather weather) => weather switch
    {
        BattleWeather.Rain => Loc.T("비"),
        BattleWeather.Fog => Loc.T("안개"),
        BattleWeather.Snow => Loc.T("눈"),
        _ => Loc.T("맑음"),
    };

    /// <summary>How the weather shades the daylight: rain and fog grey it, snow cools and brightens it.</summary>
    public static Color Tint(BattleWeather weather, Color daylight) => weather switch
    {
        BattleWeather.Rain => daylight * new Color(0.78f, 0.82f, 0.9f),
        BattleWeather.Fog => daylight.Lerp(new Color(0.85f, 0.87f, 0.88f), 0.25f),
        BattleWeather.Snow => daylight * new Color(0.95f, 0.98f, 1.06f),
        _ => daylight,
    };

    /// <summary>Starts drawing a weather; a new battle calls it again.</summary>
    public void Show(BattleWeather weather)
    {
        if (weather == _weather && _drops.Length > 0)
        {
            return;
        }

        _weather = weather;
        int count = weather switch
        {
            BattleWeather.Rain => 260,
            BattleWeather.Snow => 300,
            BattleWeather.Fog => 9,
            _ => 0,
        };
        _drops = new Vector2[count];
        _speeds = new float[count];
        _phases = new float[count];
        for (int i = 0; i < count; i++)
        {
            _drops[i] = new Vector2((float)_random.NextDouble() * Width, (float)_random.NextDouble() * Height);
            _speeds[i] = 0.6f + 0.4f * (float)_random.NextDouble();
            _phases[i] = (float)(_random.NextDouble() * Math.Tau);
        }

        _splashes.Clear();
        Visible = count > 0;
    }

    /// <summary>Moves the sky; the camera's travel shifts it a little so the weather sits in the world, not on the glass.</summary>
    public void Step(double delta, Vector2 camera)
    {
        float dt = (float)Math.Min(delta, 0.1);
        _time += dt;
        Vector2 pan = _cameraKnown ? camera - _lastCamera : Vector2.Zero;
        if (pan.LengthSquared() > 40f * 40f)
        {
            // A cut, not a pan: the camera jumped to a new spot, so the sky stays where it is on the screen.
            pan = Vector2.Zero;
        }

        _lastCamera = camera;
        _cameraKnown = true;
        for (int i = 0; i < _drops.Length; i++)
        {
            Vector2 p = _drops[i] - pan;
            switch (_weather)
            {
                case BattleWeather.Rain:
                    p += new Vector2(-90f, 420f) * _speeds[i] * dt;
                    if (p.Y > Height || _random.Next(220) == 0)
                    {
                        if (_splashes.Count < 80)
                        {
                            _splashes.Add((new Vector2(p.X, Math.Min(p.Y, Height - 2)), 0.18f));
                        }

                        p = new Vector2((float)_random.NextDouble() * (Width + 120), -8f);
                    }

                    break;
                case BattleWeather.Snow:
                    p += new Vector2(MathF.Sin(_time * 1.3f + _phases[i]) * 14f - 6f, 26f * _speeds[i]) * dt;
                    if (p.Y > Height + 4)
                    {
                        p = new Vector2((float)_random.NextDouble() * Width, -4f);
                    }

                    break;
                case BattleWeather.Fog:
                    p += new Vector2(5f + 4f * _speeds[i], 0f) * dt;
                    break;
            }

            p.X = Wrap(p.X, -160f, Width + 160f);
            p.Y = _weather == BattleWeather.Fog ? Wrap(p.Y, -80f, Height + 80f) : Wrap(p.Y, -10f, Height + 10f);

            _drops[i] = p;
        }

        for (int i = _splashes.Count - 1; i >= 0; i--)
        {
            (Vector2 at, float life) = _splashes[i];
            life -= dt;
            if (life <= 0)
            {
                _splashes.RemoveAt(i);
            }
            else
            {
                _splashes[i] = (at - pan, life);
            }
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        switch (_weather)
        {
            case BattleWeather.Rain:
                DrawRect(new Rect2(0, 0, Width, Height), new Color(0.18f, 0.22f, 0.32f, 0.16f));
                for (int i = 0; i < _drops.Length; i++)
                {
                    Vector2 p = _drops[i].Round();
                    float length = 5f + 4f * _speeds[i];
                    DrawLine(p, p + new Vector2(-1.1f, 5f).Normalized() * length, new Color(RainColor, RainColor.A * _speeds[i]), 1f);
                }

                foreach ((Vector2 at, float life) in _splashes)
                {
                    float t = life / 0.18f;
                    Vector2 p = at.Round();
                    DrawRect(new Rect2(p.X - 2, p.Y, 1, 1), new Color(SplashColor, SplashColor.A * t));
                    DrawRect(new Rect2(p.X + 1, p.Y, 1, 1), new Color(SplashColor, SplashColor.A * t));
                    DrawRect(new Rect2(p.X - 1, p.Y - 1, 2, 1), new Color(SplashColor, 0.3f * t));
                }

                break;
            case BattleWeather.Snow:
                DrawRect(new Rect2(0, 0, Width, Height), new Color(0.92f, 0.95f, 1f, 0.16f));
                for (int i = 0; i < _drops.Length; i++)
                {
                    Vector2 p = _drops[i].Round();
                    float size = _speeds[i] > 0.7f ? 2f : 1f;
                    DrawRect(new Rect2(p.X, p.Y, size, size), new Color(SnowColor, 0.5f + 0.5f * _speeds[i]));
                }

                break;
            case BattleWeather.Fog:
                DrawRect(new Rect2(0, 0, Width, Height), new Color(FogColor, 0.24f));
                for (int i = 0; i < _drops.Length; i++)
                {
                    // Each bank is a stack of soft bands, widest and faintest outside, in 2-px steps to stay pixel-crisp.
                    Vector2 c = _drops[i];
                    float w = 220f + 120f * _speeds[i];
                    float h = 60f + 40f * _speeds[i];
                    for (int band = 0; band < 5; band++)
                    {
                        float k = 1f - band / 5f;
                        float bw = MathF.Round(w * k / 2f) * 2f;
                        float bh = MathF.Round(h * k / 2f) * 2f;
                        float breathe = 0.07f + 0.02f * MathF.Sin(_time * 0.4f + _phases[i]);
                        DrawRect(new Rect2(MathF.Round(c.X - bw / 2f), MathF.Round(c.Y - bh / 2f), bw, bh), new Color(FogColor, breathe));
                    }
                }

                break;
        }
    }

    private static float Wrap(float value, float min, float max)
    {
        float span = max - min;
        while (value < min)
        {
            value += span;
        }

        while (value > max)
        {
            value -= span;
        }

        return value;
    }
}
