using Godot;

namespace Hanul.Client.Campaign;

/// <summary>
/// Storm fronts that roll across the painted map with the wind: rain squalls and summer thunder, snowstorms in winter.
/// Each front grows, drifts and dies away over a minute or two of real time; the terrain shader draws them.
/// Presentation only: the sim's own weather is decided per battle.
/// </summary>
public sealed class WeatherFronts
{
    private const int Slots = 4;

    private readonly Vector2 _extent;
    private readonly Random _random = new(41);
    private readonly Front[] _fronts = new Front[Slots];
    private readonly Vector4[] _packed = new Vector4[Slots];

    /// <param name="extent">The map picture's size in its own units (texels over texels per unit).</param>
    public WeatherFronts(Vector2 extent)
    {
        _extent = extent;
        // a front or two already on the map when the campaign opens, part-way through their lives
        for (int i = 0; i < 2; i++)
        {
            _fronts[i] = NewFront(Vector2.Zero);
            _fronts[i].Age = _fronts[i].Life * (0.3f + (0.2f * i));
        }
    }

    /// <summary>Puts a full-grown front over a point of the map, for screenshots.</summary>
    public void Force(Vector2 centre)
    {
        _fronts[0] = new Front
        {
            Centre = centre,
            Radius = MathF.Min(_extent.X, _extent.Y) * 0.12f,
            Life = 600f,
            Age = 60f,
            Weight = 1f,
        };
    }

    /// <summary>Map units a front travels a second per unit of wind: a wider map has faster-looking weather.</summary>
    private float Pace => MathF.Max(0.6f, _extent.X / 900f);

    /// <summary>The fronts as the shader reads them: centre, radius and strength.</summary>
    public ReadOnlySpan<Vector4> Packed => _packed;

    /// <summary>Ages the fronts and starts new ones, more of them in the wet and wintry seasons.</summary>
    public void Update(float delta, Vector2 wind, float spring, float autumn, float winter)
    {
        int wanted = 1 + (int)MathF.Round((spring * 1f) + (autumn * 2f) + (winter * 2f));
        int alive = 0;
        for (int i = 0; i < Slots; i++)
        {
            if (_fronts[i].Life > 0f)
            {
                _fronts[i].Age += delta;
                _fronts[i].Centre += ((wind * Pace) + _fronts[i].Drift) * delta;
                if (_fronts[i].Age >= _fronts[i].Life)
                {
                    _fronts[i] = default;
                }
                else
                {
                    alive++;
                }
            }
        }

        for (int i = 0; i < Slots && alive < wanted; i++)
        {
            if (_fronts[i].Life <= 0f && _random.NextDouble() < delta * 0.05)
            {
                _fronts[i] = NewFront(wind);
                alive++;
            }
        }

        for (int i = 0; i < Slots; i++)
        {
            Front f = _fronts[i];
            // swell in, hold, die away
            float strength = f.Life <= 0f ? 0f : MathF.Min(1f, MathF.Min(f.Age / 12f, (f.Life - f.Age) / 18f)) * f.Weight;
            _packed[i] = new Vector4(f.Centre.X, f.Centre.Y, f.Radius, MathF.Max(0f, strength));
        }
    }

    private Front NewFront(Vector2 wind)
    {
        // fronts are born upwind of somewhere on the map, so they travel over it rather than off it
        var at = new Vector2((float)_random.NextDouble() * _extent.X, (float)_random.NextDouble() * _extent.Y);
        float life = 70f + ((float)_random.NextDouble() * 70f);
        at -= wind * Pace * life * 0.4f;
        float size = MathF.Min(_extent.X, _extent.Y);
        return new Front
        {
            Centre = at,
            Drift = new Vector2((float)_random.NextDouble() - 0.5f, (float)_random.NextDouble() - 0.5f) * 0.6f,
            Radius = size * (0.07f + ((float)_random.NextDouble() * 0.08f)),
            Life = life,
            Weight = 0.65f + ((float)_random.NextDouble() * 0.35f),
        };
    }

    private struct Front
    {
        public Vector2 Centre;
        public Vector2 Drift;
        public float Radius;
        public float Life;
        public float Age;
        public float Weight;
    }
}
