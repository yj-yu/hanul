using Godot;

namespace Hanul.Client;

/// <summary>
/// Weather drawn over the campaign map for the season: petals in spring, the summer rains, falling leaves in autumn
/// and snow in winter, with fireflies on warm nights. Screen-space particles that wrap inside the map frame;
/// presentation only.
/// </summary>
public sealed class MapWeather
{
    private const int PetalCount = 13;
    private const int RainCount = 140;
    private const int LeafCount = 19;
    private const int SnowCount = 110;
    private const int FireflyCount = 12;

    private static readonly Color[] PetalColors = { new("#f3b7c6"), new("#f8d2da"), new("#e99bb0") };
    private static readonly Color[] LeafColors = { new("#d98b3a"), new("#b9612a"), new("#e2b04a"), new("#8f5a2b") };
    private static readonly Color RainColor = new(0.78f, 0.84f, 0.92f, 0.55f);
    private static readonly Color SnowColor = new(0.97f, 0.97f, 1f, 0.9f);
    private static readonly Color FireflyColor = new("#ffe27a");

    private struct Drop
    {
        public Vector2 P;
        public float Speed;
        public float Phase;
        public float Size;
        public int Tone;
    }

    private readonly Random _random = new(11);
    private readonly List<Drop> _drops = new();
    private string _kind = string.Empty;
    private bool _fireflies;
    private Rect2 _frame;
    private float _time;

    /// <summary>Moves the particles for this frame; switching season rebuilds them.</summary>
    public void Update(double delta, string? seasonId, float hour, Rect2 frame, bool town = false)
    {
        float dt = (float)Math.Min(delta, 0.1);
        _time += dt;
        string kind = KindOf(seasonId);
        // Towns draw seasonal debris and luminous motes through their own ambience layer.
        if (town && kind is ("petals" or "leaves"))
        {
            kind = string.Empty;
        }

        bool fireflies = !town && Daylight.IsNight(hour) && kind is ("petals" or "leaves");
        if (kind != _kind || frame != _frame || fireflies != _fireflies)
        {
            _kind = kind;
            _frame = frame;
            _fireflies = fireflies;
            Rebuild();
        }

        for (int i = 0; i < _drops.Count; i++)
        {
            Drop d = _drops[i];
            bool firefly = i >= CountFor(_kind);
            if (firefly)
            {
                d.P += new Vector2(MathF.Sin(_time * 0.7f + d.Phase), MathF.Cos(_time * 0.9f + d.Phase * 1.3f)) * (6f * dt);
            }
            else
            {
                switch (_kind)
                {
                    case "petals":
                        d.P += new Vector2(14f + 10f * MathF.Sin(_time * 1.3f + d.Phase), d.Speed) * dt;
                        break;
                    case "rain":
                        d.P += new Vector2(-d.Speed * 0.35f, d.Speed) * dt;
                        break;
                    case "leaves":
                        d.P += new Vector2(10f + 14f * MathF.Sin(_time * 1.1f + d.Phase), d.Speed + 6f * MathF.Sin(_time * 2.2f + d.Phase)) * dt;
                        break;
                    case "snow":
                        d.P += new Vector2(5f * MathF.Sin(_time * 0.8f + d.Phase), d.Speed) * dt;
                        break;
                }
            }

            if (d.P.Y > _frame.End.Y + 4)
            {
                d.P = new Vector2(_frame.Position.X + (float)_random.NextDouble() * _frame.Size.X, _frame.Position.Y - 4);
            }
            else if (d.P.Y < _frame.Position.Y - 6)
            {
                d.P.Y = _frame.End.Y;
            }

            if (d.P.X > _frame.End.X + 4)
            {
                d.P.X = _frame.Position.X - 2;
            }
            else if (d.P.X < _frame.Position.X - 4)
            {
                d.P.X = _frame.End.X + 2;
            }

            _drops[i] = d;
        }
    }

    /// <summary>Draws the particles; call last so they lie over the armies.</summary>
    /// <summary>The painted weather particles; plain pixels are drawn without them.</summary>
    public FxArt? Art { get; set; }

    public void Draw(CanvasItem canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        int weather = CountFor(_kind);
        for (int i = 0; i < _drops.Count; i++)
        {
            Drop d = _drops[i];
            var p = new Vector2(MathF.Round(d.P.X), MathF.Round(d.P.Y));
            if (i >= weather)
            {
                float glow = 0.5f + 0.5f * MathF.Sin(_time * 3f + d.Phase * 4f);
                if (glow > 0.25f)
                {
                    canvas.DrawRect(new Rect2(p.X - 1, p.Y - 1, 3, 3), new Color(FireflyColor, 0.11f * glow));
                    canvas.DrawRect(new Rect2(p.X, p.Y, 1, 1), new Color(FireflyColor, 0.62f * glow));
                }

                continue;
            }

            if (Art is { } art && art.FrameCount("petal") > 0)
            {
                // Painted: petals and leaves turn over as they fall, snow comes in two sizes.
                int turn = (int)(_time * 6f + d.Phase * 5f);
                switch (_kind)
                {
                    case "petals":
                        art.DrawStanding(canvas, "petal", (int)((uint)turn % 3u), p, new Color(Colors.White, 0.56f));
                        continue;
                    case "leaves":
                        art.DrawStanding(canvas, "leaf", (d.Tone % 3) * 3 + (int)((uint)turn % 3u), p, new Color(Colors.White, 0.64f));
                        continue;
                    case "snow":
                        art.DrawStanding(canvas, "flake", d.Size > 1 ? 1 : 0, p, Colors.White);
                        continue;
                    case "rain":
                        art.DrawStanding(canvas, "drop", d.Tone % 2, p, new Color(1f, 1f, 1f, 0.7f));
                        continue;
                }
            }

            switch (_kind)
            {
                case "petals":
                    canvas.DrawRect(new Rect2(p.X, p.Y, 2, 1), new Color(PetalColors[d.Tone % PetalColors.Length], 0.56f));
                    break;
                case "rain":
                    canvas.DrawLine(p, p + new Vector2(-1.5f, 4f), RainColor, 1f);
                    break;
                case "leaves":
                    canvas.DrawRect(new Rect2(p.X, p.Y, d.Size, d.Size), new Color(LeafColors[d.Tone % LeafColors.Length], 0.64f));
                    break;
                case "snow":
                    canvas.DrawRect(new Rect2(p.X, p.Y, d.Size, d.Size), SnowColor);
                    break;
            }
        }
    }

    private static string KindOf(string? seasonId)
    {
        if (seasonId is null)
        {
            return string.Empty;
        }

        if (seasonId.EndsWith("spring", StringComparison.Ordinal))
        {
            return "petals";
        }

        if (seasonId.EndsWith("summer", StringComparison.Ordinal))
        {
            return "rain";
        }

        if (seasonId.EndsWith("autumn", StringComparison.Ordinal))
        {
            return "leaves";
        }

        return seasonId.EndsWith("winter", StringComparison.Ordinal) ? "snow" : string.Empty;
    }

    private static int CountFor(string kind) => kind switch
    {
        "petals" => PetalCount,
        "rain" => RainCount,
        "leaves" => LeafCount,
        "snow" => SnowCount,
        _ => 0,
    };

    private void Rebuild()
    {
        _drops.Clear();
        int weather = CountFor(_kind);
        int total = weather + (_fireflies ? FireflyCount : 0);
        for (int i = 0; i < total; i++)
        {
            bool firefly = i >= weather;
            float speed = _kind switch
            {
                "rain" => 180f + 90f * (float)_random.NextDouble(),
                "snow" => 10f + 12f * (float)_random.NextDouble(),
                "petals" => 12f + 10f * (float)_random.NextDouble(),
                _ => 16f + 14f * (float)_random.NextDouble(),
            };
            _drops.Add(new Drop
            {
                P = new Vector2(_frame.Position.X + (float)_random.NextDouble() * _frame.Size.X, _frame.Position.Y + (float)_random.NextDouble() * _frame.Size.Y),
                Speed = firefly ? 0f : speed,
                Phase = (float)(_random.NextDouble() * Math.Tau),
                Size = _random.Next(3) == 0 ? 2f : 1f,
                Tone = _random.Next(4),
            });
        }
    }
}
