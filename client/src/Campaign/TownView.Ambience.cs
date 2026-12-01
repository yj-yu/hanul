using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The air of each culture's towns, from its town style's ambience: a colour grade over the streets, what drifts on
/// the wind (cherry petals, desert sand, embers from the deep forges, mist off the lakes, fireflies in the greatwood)
/// and the culture's own street props from the Higgsfield streets sheet (carpets and brass lamps in a karamsar
/// square, fox statues and puppet booths in the yeoubi markets) standing about the square and the doors.
/// </summary>
public sealed partial class TownView
{
    private TownAmbience? _ambience;
    private string? _monument;
    private Color _grade = Colors.White;

    /// <summary>The culture's night light: what its windows, lanterns and lamps glow (warm amber when unset).</summary>
    private Color _light = new("#ffb860");
    private readonly List<Mote> _motes = new();
    private Random _driftRandom = new(1);

    /// <summary>Reads the culture's ambience when the hero enters a town.</summary>
    private void LoadAmbience()
    {
        ContentId culture = _run!.World.RegionData(_region).Culture;
        TownStyleDef? style = _run.World.Content.TownStyleOf(culture);
        _ambience = style?.Ambience;

        // The culture's own monument (a painted piece named after its town style) stands at the heart of the square.
        _monument = style is null ? null : "mn_" + style.Id.Name[(style.Id.Name.LastIndexOf('/') + 1)..];
        _grade = _ambience is null ? Colors.White : Colors.White.Lerp(new Color(_ambience.Grade), _ambience.Strength / 100f);
        _light = new Color(_ambience?.Light ?? "#ffb860");
        _driftRandom = new Random(unchecked((int)(_run.World.Seed * 37 + (ulong)_region * 1999)));
        _motes.Clear();
    }

    /// <summary>The culture's street props: a few round the square's edge, now and then one beside a door.</summary>
    private void FurnishCulture(TownPlan plan, ulong seed)
    {
        if (_ambience is not { Props.Count: > 0 } ambience)
        {
            return;
        }

        StreetProps props = StreetProps.Load();
        HashSet<(int, int)> taken = _dressed;
        bool[] inside = plan.Inside();
        bool Clear(int x, int y)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (taken.Contains((x + dx, y + dy)))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        for (int y = 2; y < plan.Height - 1; y++)
        {
            for (int x = 1; x < plan.Width - 1; x++)
            {
                TownTile tile = plan[x, y];
                if (_occupancy[y * plan.Width + x] != 0 || !Clear(x, y) || (plan.Walled && tile == TownTile.Open && !inside[y * plan.Width + x]))
                {
                    continue;
                }

                uint roll = TownGround.Hash(x, y, seed ^ 0xa1b2UL) % 100;
                bool street(TownTile t) => TownPlan.IsStreet(t);
                bool squareEdge = tile == TownTile.Plaza && (!street(plan[x, y - 1]) || !street(plan[x - 1, y]) || !street(plan[x + 1, y]));
                bool roadside = tile == TownTile.Open && (street(plan[x, y + 1]) || street(plan[x - 1, y]) || street(plan[x + 1, y]));
                if (!(squareEdge && roll < 45) && !(roadside && roll < 14))
                {
                    continue;
                }

                string name = ambience.Props[(int)((roll * 7 + (uint)x) % (uint)ambience.Props.Count)];
                if (props.Sprite(name) is not { } sprite)
                {
                    continue;
                }

                taken.Add((x, y));
                float feet = y * Tile + 13;
                _placed.Add(new Placed(sprite, new Vector2(Mathf.Round(x * Tile + Tile / 2f - sprite.Width / 2f), feet - sprite.Feet), feet) { SpatialProp = name });
            }
        }
    }

    /// <summary>Things on the wind, in screen space over the town: drawn by the sky layer.</summary>
    private void PaintDrift(Node2D canvas)
    {
        if (_ambience is null)
        {
            return;
        }

        string kind = _ambience.Drift;
        float hour = Hour;
        string? season = SeasonOverride ?? _run!.World.CurrentSeason?.Id;
        float twilight = 1f - Mathf.SmoothStep(5f, 8f, hour) + Mathf.SmoothStep(17f, 20f, hour);
        float strength = kind switch
        {
            "petals" => season?.EndsWith("spring", StringComparison.Ordinal) == true ? 0.9f - twilight * 0.42f : 0f,
            "leaves" => season?.EndsWith("autumn", StringComparison.Ordinal) == true ? 0.78f - twilight * 0.32f : 0.22f,
            "fireflies" => twilight,
            "spores" => 0.18f + 0.42f * twilight,
            "mist" => SpatialActive ? 0f : 0.36f + 0.26f * twilight,
            _ => 0.7f,
        };
        if (strength <= 0.02f)
        {
            return;
        }

        int count = kind switch
        {
            "mist" => 7,
            "petals" or "leaves" or "fireflies" or "spores" => 15,
            _ => 24,
        };
        if (GameOptions.LowGraphics)
        {
            count /= 2;
        }

        float dt = (float)GetProcessDeltaTime();
        var area = new Rect2(0, 13, Width, Height - 27);
        while (_motes.Count < count)
        {
            int i = _motes.Count;
            _motes.Add(new Mote
            {
                P = new Vector2(area.Position.X + (float)_driftRandom.NextDouble() * area.Size.X,
                    area.Position.Y + (float)_driftRandom.NextDouble() * area.Size.Y),
                Seed = (float)_driftRandom.NextDouble() * 100f,
                Size = 1f + (i % 3),
            });
        }

        (Vector2 wind, Color colour, float sway) = kind switch
        {
            "petals" => (new Vector2(10f, 6f), new Color("#e1b0b2"), 7f),
            "leaves" => (new Vector2(12f, 10f), new Color("#d8913a"), 12f),
            "snow" => (new Vector2(5f, 16f), new Color("#f4f8ff"), 6f),
            "spray" => (new Vector2(22f, -2f), new Color(0.85f, 0.95f, 1f, 0.55f), 3f),
            "dust" or "sand" => (new Vector2(34f, 2f), new Color(kind == "sand" ? "#e6c48a" : "#c89a62", 0.6f), 2f),
            "embers" => (new Vector2(4f, -14f), new Color("#ff9a40"), 5f),
            "ash" => (new Vector2(6f, 8f), new Color(0.55f, 0.52f, 0.5f, 0.7f), 4f),
            "mist" => (new Vector2(6f, 0f), new Color(0.9f, 0.9f, 1f, 0.08f), 0f),
            "fireflies" or "spores" => (new Vector2(0f, -2f), new Color(kind == "spores" ? "#c8ff9a" : "#e8ff7a"), 8f),
            _ => (new Vector2(8f, 3f), new Color("#fff0a0", 0.7f), 6f),
        };
        if (kind is not ("embers" or "fireflies" or "spores"))
        {
            colour *= Daylight.MapTint(hour);
        }

        for (int i = 0; i < count; i++)
        {
            Mote m = _motes[i];
            m.P += (wind * (0.6f + (i % 5) * 0.12f) + new Vector2(Mathf.Sin(_time * 1.3f + m.Seed) * sway, Mathf.Cos(_time * 0.9f + m.Seed) * sway * 0.4f)) * dt;
            if (m.P.X > area.End.X + 30)
            {
                m.P.X = area.Position.X - 20;
            }
            else if (m.P.X < area.Position.X - 30)
            {
                m.P.X = area.End.X + 20;
            }

            if (m.P.Y > area.End.Y + 20)
            {
                m.P.Y = area.Position.Y - 10;
            }
            else if (m.P.Y < area.Position.Y - 20)
            {
                m.P.Y = area.End.Y + 10;
            }

            _motes[i] = m;
            float edge = Mathf.SmoothStep(0f, 38f, Mathf.Min(m.P.Y - area.Position.Y, area.End.Y - m.P.Y));
            float alpha = strength * edge;
            if (alpha <= 0.02f)
            {
                continue;
            }

            float scale = Mathf.Clamp(_zoom, 0.75f, 1.3f);
            switch (kind)
            {
                case "mist":
                    float cloud = 38f + m.Size * 14f;
                    canvas.DrawTextureRect(WorldLight.Glow, new Rect2(m.P - Vector2.One * cloud, Vector2.One * (cloud * 2f)),
                        false, new Color(colour, 0.1f * alpha));
                    break;
                case "fireflies" or "spores" or "embers":
                    float blink = Mathf.SmoothStep(-0.16f, 0.98f, Mathf.Sin(_time * 2.2f + m.Seed));
                    if (blink < 0.05f)
                    {
                        break;
                    }
                    float radius = (2.2f + m.Size * 0.78f) * Mathf.Clamp(_zoom, 0.8f, 1.35f);
                    float core = m.Size >= 3f ? 1.6f : 1f;
                    canvas.DrawTextureRect(WorldLight.Glow, new Rect2(m.P - Vector2.One * radius, Vector2.One * (radius * 2f)),
                        false, new Color(colour, 0.25f * blink * alpha));
                    canvas.DrawRect(new Rect2(m.P.Round(), Vector2.One * core), new Color(colour, 0.78f * blink * alpha));
                    break;
                case "petals" or "leaves":
                    float turn = Mathf.Abs(Mathf.Sin(_time * 2.4f + m.Seed));
                    var flake = new Vector2(scale * (1f + m.Size * 0.35f * turn), scale);
                    canvas.DrawRect(new Rect2(m.P.Round(), flake),
                        new Color(colour, alpha * (0.3f + 0.48f * turn)));
                    break;
                case "dust" or "sand":
                    canvas.DrawLine(m.P, m.P - wind.Normalized() * (4f + m.Size * 3f),
                        new Color(colour, colour.A * alpha), scale);
                    break;
                default:
                    canvas.DrawRect(new Rect2(m.P, Vector2.One * (scale * m.Size * 0.8f)),
                        new Color(colour, colour.A * alpha));
                    break;
            }
        }
    }

    private struct Mote
    {
        public Vector2 P;
        public float Seed;
        public float Size;
    }
}

/// <summary>The culture street props of client/assets/town/hf/streets.png (cut by tools/higgsfield/sheet.py --atlas streets) as town sprites.</summary>
public sealed class StreetProps
{
    private const string Stem = "res://assets/town/hf/streets";
    private static StreetProps? _cached;
    private readonly Dictionary<string, TownSprite> _sprites = new(StringComparer.Ordinal);

    // Where props hold a flame or a glow (x, y as fractions of the picture, strength) and where they smoke.
    private static readonly Dictionary<string, (float X, float Y, int Z)> Lights = new()
    {
        ["st_lantern_red"] = (0.65f, 0.35f, 2), ["st_lantern_stone"] = (0.5f, 0.4f, 2), ["st_brass_lamp"] = (0.5f, 0.12f, 3),
        ["st_iron_lamp"] = (0.6f, 0.2f, 3), ["st_mist_lamp"] = (0.5f, 0.15f, 3), ["st_campfire"] = (0.5f, 0.7f, 3),
        ["st_forge"] = (0.4f, 0.35f, 3), ["st_lava_rocks"] = (0.5f, 0.6f, 2), ["st_crystal"] = (0.5f, 0.4f, 1),
        ["st_rune_stone"] = (0.5f, 0.45f, 1), ["st_mushrooms"] = (0.3f, 0.6f, 1),
    };

    private static readonly Dictionary<string, (float X, float Y)> Smokes = new()
    {
        ["st_incense"] = (0.5f, 0.1f), ["st_campfire"] = (0.5f, 0.4f), ["st_forge"] = (0.4f, 0.05f),
    };

    public TownSprite? Sprite(string name) => _sprites.GetValueOrDefault(name);

    public static StreetProps Load()
    {
        if (_cached is not null)
        {
            return _cached;
        }

        var props = new StreetProps();
        var image = new Image();
        if (Godot.FileAccess.FileExists(Stem + ".json") && Godot.FileAccess.FileExists(Stem + ".png")
            && image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(Stem + ".png")) == Error.Ok)
        {
            ImageTexture texture = ImageTexture.CreateFromImage(image);
            var doc = Json.ParseString(Godot.FileAccess.GetFileAsString(Stem + ".json")).AsGodotDictionary();
            foreach ((Variant key, Variant value) in doc["pieces"].AsGodotDictionary())
            {
                var p = value.AsGodotDictionary();
                string name = key.AsString();
                var rect = new Rect2(p["x"].AsInt32(), p["y"].AsInt32(), p["w"].AsInt32(), p["h"].AsInt32());
                var lights = new List<Vector3>();
                if (Lights.TryGetValue(name, out var l))
                {
                    lights.Add(new Vector3(Mathf.Round(rect.Size.X * l.X), Mathf.Round(rect.Size.Y * l.Y), l.Z));
                }

                var smoke = new List<Vector2>();
                if (Smokes.TryGetValue(name, out var s))
                {
                    smoke.Add(new Vector2(Mathf.Round(rect.Size.X * s.X), Mathf.Round(rect.Size.Y * s.Y)));
                }

                props._sprites[name] = new TownSprite(texture, rect, (int)rect.Size.Y, -1, lights, smoke, false);
            }
        }
        else
        {
            GD.PushWarning("Street props are missing: run tools/higgsfield/sheet.py --atlas streets.");
        }

        return _cached = props;
    }
}
