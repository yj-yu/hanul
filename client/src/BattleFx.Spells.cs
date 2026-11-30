using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// Battle sorcery on screen: every spell on its way down is a ring on the ground that fills as its wind-up runs out,
/// so both sides can see it coming and step out; when it lands it bursts in its kind's colour, with fire, sparks or a
/// shimmer, a shake for the violent ones and its name called over the spot.
/// </summary>
public sealed partial class BattleFx
{
    private const float SpellBurstSeconds = 0.7f;

    private readonly Dictionary<int, PendingSpell> _spellsSeen = new();
    private readonly List<int> _spellsGone = new();
    private readonly List<SpellBurst> _spellBursts = new();
    private readonly List<PendingSpell> _spellMarks = new();
    private float _spellClock;

    private struct SpellBurst
    {
        public Vector2 P;
        public float Radius;
        public SpellKind Kind;
        public float Age;
    }

    /// <summary>The colour each kind of spell shows in, the same on both sides so a player learns to read them.</summary>
    public static Color SpellColor(SpellKind kind) => kind switch
    {
        SpellKind.Fire => new Color("#ff7a2e"),
        SpellKind.Thunder => new Color("#bfe3ff"),
        SpellKind.Ward => new Color("#ffd86b"),
        SpellKind.Mend => new Color("#7dffa8"),
        SpellKind.Dread => new Color("#b37dff"),
        _ => Colors.White,
    };

    /// <summary>Korean name of a kind, shouted when it lands.</summary>
    public static string SpellWord(SpellKind kind) => kind switch
    {
        SpellKind.Fire => Loc.T("화염!"),
        SpellKind.Thunder => Loc.T("벼락!"),
        SpellKind.Ward => Loc.T("결계"),
        SpellKind.Mend => Loc.T("치유"),
        SpellKind.Dread => Loc.T("공포의 울음!"),
        _ => string.Empty,
    };

    private void AdvanceSpells(BattleWorld world)
    {
        _spellMarks.Clear();
        _spellMarks.AddRange(world.Spells);
        foreach (PendingSpell spell in world.Spells)
        {
            _spellsSeen.TryAdd(spell.Id, spell);
        }

        _spellsGone.Clear();
        foreach ((int id, PendingSpell spell) in _spellsSeen)
        {
            if (spell.LandTick <= world.Tick && !Contains(world.Spells, id))
            {
                _spellsGone.Add(id);
            }
        }

        foreach (int id in _spellsGone)
        {
            Landed(_spellsSeen[id]);
            _spellsSeen.Remove(id);
        }
    }

    private static bool Contains(IReadOnlyList<PendingSpell> spells, int id)
    {
        for (int i = 0; i < spells.Count; i++)
        {
            if (spells[i].Id == id)
            {
                return true;
            }
        }

        return false;
    }

    private void Landed(PendingSpell spell)
    {
        Vector2 at = Pixels(spell.Target);
        float radius = (float)spell.Radius.ToDouble() * BattleScene.PixelsPerTile;
        _spellBursts.Add(new SpellBurst { P = at, Radius = radius, Kind = spell.Kind });
        Color color = SpellColor(spell.Kind);
        _callouts.Add(new Callout { P = at + new Vector2(0, -radius - 10), Text = SpellWord(spell.Kind), Life = CalloutSeconds * 1.3f, C = color });
        switch (spell.Kind)
        {
            case SpellKind.Fire:
                Kick(3f);
                for (int i = 0; i < 7; i++)
                {
                    Play(i % 2 == 0 ? "flame" : "ember", at + new Vector2(Jitter() * radius * 0.8f, Jitter() * radius * 0.5f));
                }

                Play("smoke", at + new Vector2(0, -6));
                Sparkle(at, radius, color, 26, rise: 30f);
                break;
            case SpellKind.Thunder:
                Kick(4f);
                Play("spark", at);
                Play("dust", at + new Vector2(0, 4));
                Sparkle(at, radius, color, 18, rise: 10f);
                break;
            case SpellKind.Dread:
                Kick(1.5f);
                Sparkle(at, radius, color, 20, rise: 6f);
                break;
            default:
                Sparkle(at, radius, color, 22, rise: 22f);
                break;
        }
    }

    /// <summary>Motes of the spell's colour drifting up from inside its ring.</summary>
    private void Sparkle(Vector2 at, float radius, Color color, int count, float rise)
    {
        for (int i = 0; i < count && _particles.Count < MaxParticles; i++)
        {
            float life = 0.4f + 0.5f * (float)_random.NextDouble();
            _particles.Add(new Particle
            {
                P = at + new Vector2(Jitter() * radius, Jitter() * radius * 0.6f),
                V = new Vector2(Jitter() * 8f, -rise * (0.5f + (float)_random.NextDouble())),
                Life = life,
                MaxLife = life,
                Size = _random.Next(3) == 0 ? 2f : 1f,
                C = new Color(color, 0.9f),
                Gravity = 0f,
                Grows = false,
            });
        }
    }

    private void UpdateSpells(float delta)
    {
        _spellClock += delta;
        for (int i = _spellBursts.Count - 1; i >= 0; i--)
        {
            SpellBurst b = _spellBursts[i];
            b.Age += delta;
            if (b.Age >= SpellBurstSeconds)
            {
                _spellBursts.RemoveAt(i);
            }
            else
            {
                _spellBursts[i] = b;
            }
        }
    }

    /// <summary>
    /// The marks on the ground under spells still winding up: a dashed ring the size of the blast, a fill that grows as
    /// the moment comes, and a faint thread back to the circle that cast it. Drawn under the soldiers.
    /// </summary>
    public void DrawSpellMarks(CanvasItem canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (_world is null)
        {
            return;
        }

        foreach (PendingSpell spell in _spellMarks)
        {
            Vector2 at = Pixels(spell.Target);
            float radius = (float)spell.Radius.ToDouble() * BattleScene.PixelsPerTile;
            float span = Math.Max(1, spell.LandTick - spell.CastTick);
            float done = Math.Clamp((_world.Tick - spell.CastTick) / span, 0f, 1f);
            Color color = SpellColor(spell.Kind);
            float pulse = 0.55f + 0.45f * MathF.Sin(_spellClock * 12f);
            canvas.DrawSetTransform(at, 0f, new Vector2(1f, 0.6f));
            canvas.DrawCircle(Vector2.Zero, radius * done, new Color(color, 0.18f + 0.12f * done));
            const int dashes = 16;
            for (int d = 0; d < dashes; d++)
            {
                float a0 = d * MathF.Tau / dashes + _spellClock * 0.8f;
                canvas.DrawArc(Vector2.Zero, radius, a0, a0 + MathF.Tau / dashes * 0.6f, 4, new Color(color, 0.55f + 0.35f * pulse), 1.5f);
            }

            canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            Vector2 from = Pixels(spell.Origin) + new Vector2(0, -10);
            canvas.DrawLine(from, at, new Color(color, 0.12f + 0.1f * pulse), 1f);
        }
    }

    private void DrawSpellBursts(CanvasItem canvas)
    {
        foreach (SpellBurst b in _spellBursts)
        {
            float t = b.Age / SpellBurstSeconds;
            Color color = SpellColor(b.Kind);
            canvas.DrawSetTransform(b.P, 0f, new Vector2(1f, 0.6f));
            canvas.DrawCircle(Vector2.Zero, b.Radius * (0.4f + 0.7f * t), new Color(color, 0.35f * (1f - t)));
            canvas.DrawArc(Vector2.Zero, b.Radius * (0.6f + 0.6f * t), 0f, MathF.Tau, 24, new Color(color, 0.9f * (1f - t)), 2f);
            canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            if (b.Kind == SpellKind.Thunder && t < 0.35f)
            {
                // The bolt itself: a jagged white line from the sky to the spot, gone in a blink.
                Vector2 top = b.P + new Vector2(6, -120);
                Vector2 prev = top;
                for (int i = 1; i <= 6; i++)
                {
                    Vector2 next = top.Lerp(b.P, i / 6f) + new Vector2(i < 6 ? (i % 2 == 0 ? 5 : -5) : 0, 0);
                    canvas.DrawLine(prev, next, new Color(1f, 1f, 1f, 1f - t * 2.5f), 2f);
                    prev = next;
                }
            }
        }
    }
}
