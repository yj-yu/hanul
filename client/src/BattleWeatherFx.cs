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

    private float _flap;

    private float _bolt;
    private float _boltX;
    private int _boltKind;

    /// <summary>The painted weather particles; plain shapes are drawn without them.</summary>
    public FxArt? Art { get; set; }

    /// <summary>Throws a forked bolt down the sky for a moment (the scene flashes the light and shakes the camera).</summary>
    public void Strike()
    {
        _bolt = 0.24f;
        _boltX = 60f + (float)_random.NextDouble() * (Width - 120f);
        _boltKind = _random.Next(2);
    }

    /// <summary>
    /// The wind across the field, leftward and never quite steady: a slow swell under quicker gusts. Rain slants and
    /// snow drifts with it, and flags flap faster when it blows. Clear days get a breeze, storms a gale.
    /// </summary>
    public float Wind
    {
        get
        {
            float strength = _weather switch
            {
                BattleWeather.Rain => 1f,
                BattleWeather.Snow => 0.7f,
                BattleWeather.Fog => 0.25f,
                _ => 0.45f,
            };
            float swell = 0.65f + 0.35f * MathF.Sin(_time * 0.21f);
            float gust = MathF.Max(0f, MathF.Sin(_time * 0.9f) * MathF.Sin(_time * 0.37f + 1.7f));
            return -strength * (swell + 0.7f * gust);
        }
    }

    /// <summary>A clock that runs faster in a stronger wind, for flags and pennants to flap on.</summary>
    public float FlapClock => _flap;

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
        float wind = Wind;
        _flap += dt * (0.6f + 0.9f * MathF.Abs(wind));
        _bolt = Math.Max(0f, _bolt - dt);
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
                    p += new Vector2(95f * wind, 420f) * _speeds[i] * dt;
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
                    // Flakes wobble as they fall and are swept sideways by the gusts, the near ones faster.
                    p += new Vector2(MathF.Sin(_time * 1.3f + _phases[i]) * 14f + 30f * wind * _speeds[i], 26f * _speeds[i]) * dt;
                    if (p.Y > Height + 4)
                    {
                        p = new Vector2((float)_random.NextDouble() * Width, -4f);
                    }

                    break;
                case BattleWeather.Fog:
                    p += new Vector2(-(5f + 4f * _speeds[i]) * (0.6f + 1.2f * MathF.Abs(wind)), 0f) * dt;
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
        if (Art is { } art && art.FrameCount("drop") > 0)
        {
            DrawPainted(art);
            return;
        }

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

    /// <summary>
    /// The sky from the painted sheet: streaks with bright heads and crown splashes in rain, snowflakes of four sizes that
    /// twinkle as they turn, dithered fog banks drifting at two depths, and a forked bolt when lightning strikes.
    /// </summary>
    private void DrawPainted(FxArt art)
    {
        switch (_weather)
        {
            case BattleWeather.Rain:
                DrawRect(new Rect2(0, 0, Width, Height), new Color(0.18f, 0.22f, 0.32f, 0.16f));
                if (_bolt > 0f)
                {
                    float glow = _bolt / 0.24f;
                    art.DrawStanding(this, "bolt", _boltKind, new Vector2(_boltX, 280f), new Color(1f, 1f, 1f, glow), 2f);
                }

                for (int i = 0; i < _drops.Length; i++)
                {
                    int kind = _speeds[i] > 0.87f ? 2 : _speeds[i] > 0.73f ? 1 : 0;
                    art.DrawStanding(this, "drop", kind, _drops[i].Round(), new Color(1f, 1f, 1f, 0.45f + 0.55f * _speeds[i]));
                }

                foreach ((Vector2 at, float life) in _splashes)
                {
                    int frame = Math.Clamp((int)((1f - life / 0.18f) * 4f), 0, 3);
                    art.DrawStanding(this, "splash", frame, at.Round() + new Vector2(0, 1), Colors.White);
                }

                break;
            case BattleWeather.Snow:
                DrawRect(new Rect2(0, 0, Width, Height), new Color(0.92f, 0.95f, 1f, 0.16f));
                for (int i = 0; i < _drops.Length; i++)
                {
                    // Nearer flakes are bigger and faster; a turning flake catches the light now and then.
                    int kind = _speeds[i] > 0.93f ? 3 : _speeds[i] > 0.8f ? 2 : _speeds[i] > 0.68f ? 1 : 0;
                    float twinkle = 0.75f + 0.25f * MathF.Sin(_time * 3f + _phases[i] * 2f);
                    art.DrawStanding(this, "flake", kind, _drops[i].Round(), new Color(1f, 1f, 1f, (0.55f + 0.45f * _speeds[i]) * twinkle));
                }

                break;
            case BattleWeather.Fog:
                DrawRect(new Rect2(0, 0, Width, Height), new Color(FogColor, 0.22f));
                for (int i = 0; i < _drops.Length; i++)
                {
                    // Far banks small and faint, near ones doubled; each breathes slowly.
                    bool near = _speeds[i] > 0.8f;
                    float breathe = (near ? 0.55f : 0.4f) + 0.1f * MathF.Sin(_time * 0.4f + _phases[i]);
                    art.DrawStanding(this, "fog", i % 3, _drops[i].Round(), new Color(1f, 1f, 1f, breathe), near ? 3f : 2f);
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
