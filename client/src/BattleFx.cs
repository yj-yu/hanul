using Godot;
using Hanul.Shared.Presentation;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

/// <summary>
/// Presentation-only feedback for the battlefield: soldier and general positions interpolated between simulation
/// ticks, hit flashes, blood and dust, sword slashes, shouted callouts when a squad breaks or rallies, and camera
/// shake. It reads the world and never writes to it, so lockstep peers stay in step whatever it draws.
/// </summary>
public sealed partial class BattleFx
{
    private static int MaxParticles => GameOptions.LowGraphics ? 400 : 900;
    private const float FlashSeconds = 0.12f;
    private const float SlashSeconds = 0.16f;
    private const float CalloutSeconds = 1.1f;

    private static readonly Color BloodDark = new(0.52f, 0.07f, 0.08f);
    private static readonly Color BloodBright = new(0.80f, 0.14f, 0.12f);
    private static readonly Color Dust = new(0.66f, 0.58f, 0.42f);
    private static readonly Color Earth = new(0.42f, 0.32f, 0.22f);
    private static readonly Color Splinter = new(0.72f, 0.52f, 0.3f);
    private static readonly Color Stone = new(0.62f, 0.6f, 0.58f);
    private static readonly Color RoutColor = new("#ff6b5a");
    private static readonly Color RallyColor = new("#ffd27a");
    private static readonly Color BrokenColor = new("#c9c9c9");
    private static readonly Color FlankColor = new("#ffc94a");
    private static readonly Color RearColor = new("#ff8a3d");
    private static readonly Color AmbushColor = new("#ff5a4a");
    private static readonly Color DuelColor = new("#ffe28a");

    /// <summary>Blows into a side or back before a squad's callout is shouted, and ticks between two shouts over one squad.</summary>
    private const int AspectHitsToShout = 3;
    private const int AspectShoutGapTicks = 60;

    private struct Particle
    {
        public Vector2 P;
        public Vector2 V;
        public float Life;
        public float MaxLife;
        public float Size;
        public Color C;
        public float Gravity;
        public bool Grows;
    }

    private struct Callout
    {
        public Vector2 P;
        public string Text;
        public float Life;
        public Color C;
    }

    private struct Slash
    {
        public Vector2 P;
        public float Angle;
        public float Life;
        public Color C;
    }

    /// <summary>A one-shot animation from the effects sheet: a hit spark, a dust cloud, a puff of smoke.</summary>
    private struct Effect
    {
        public string Name;
        public Vector2 P;
        public float Age;
        public bool Flip;
        public bool Ground;
    }

    /// <summary>A general's skill going off: the kind's animation following the general, its glow in the culture's colour.</summary>
    private struct SkillBurst
    {
        public string Name;
        public Vector2 Origin;
        public GeneralSkillKind Kind;
        public SkillFlourish Flourish;
        public float Radius;
        public float Duration;
        public float Age;
        public Color Tint;
        public bool Ground;
        public IReadOnlyList<BattleAbilityTarget>? Targets;
    }

    private const float SkillPulseSeconds = 0.48f;
    private const float FlourishSeconds = 0.72f;
    private readonly List<SkillBurst> _skillBursts = new();
    private readonly Vector2[] _skillPulseOutline = new Vector2[49];

    private const int MaxEffects = 160;
    private readonly List<Effect> _effects = new(MaxEffects);
    private readonly List<Particle> _particles = new(MaxParticles);
    private readonly List<Callout> _callouts = new();
    private readonly List<Slash> _slashes = new();
    private readonly Random _random = new(7);
    private BattleWorld? _world;
    private int _tick = -1;
    private Vector2[] _prevPos = Array.Empty<Vector2>();
    private Vector2[] _currPos = Array.Empty<Vector2>();
    private BattleWalkPhase[] _soldierWalk = Array.Empty<BattleWalkPhase>();
    private int[] _prevHp = Array.Empty<int>();
    private SoldierState[] _prevState = Array.Empty<SoldierState>();
    private float[] _flash = Array.Empty<float>();
    private float[] _sinceDeath = Array.Empty<float>();
    private readonly List<int> _activeSoldierTimers = new();
    private Vector2[] _gPrev = Array.Empty<Vector2>();
    private Vector2[] _gCurr = Array.Empty<Vector2>();
    private BattleWalkPhase[] _generalWalk = Array.Empty<BattleWalkPhase>();
    private (bool Rear, bool Right)[] _generalFacing = Array.Empty<(bool, bool)>();
    private int[] _gHp = Array.Empty<int>();
    private int[] _gSwing = Array.Empty<int>();
    private float[] _gFlash = Array.Empty<float>();
    private SquadState[] _sqState = Array.Empty<SquadState>();
    private int[] _sqRallies = Array.Empty<int>();
    private int[] _sqFlank = Array.Empty<int>();
    private int[] _sqRear = Array.Empty<int>();
    private int[] _sqShoutTick = Array.Empty<int>();
    private int[] _sqAmbushes = Array.Empty<int>();
    private int[] _sqEncircled = Array.Empty<int>();
    private Encirclement[] _sqRing = Array.Empty<Encirclement>();
    private int[] _sqDisordered = Array.Empty<int>();
    private int[] _gDuelWith = Array.Empty<int>();
    private int[] _gDuelsWon = Array.Empty<int>();
    private int _gateHp;
    private SiegeEngineState[] _engineStates = Array.Empty<SiegeEngineState>();
    private int _fires;
    private float _shake;
    private float _shakeTime;
    private Vector2 _shakeLean;
    private readonly List<Vector2> _diedAt = new();

    /// <summary>Floats a word over the field (an order acknowledged, a plan begun) the way the battle's own shouts do.</summary>
    public void Call(Vector2 at, string text, Color color, float seconds = CalloutSeconds * 1.4f) =>
        _callouts.Add(new Callout { P = at, Text = text, Life = seconds, C = color });

    /// <summary>True once a world has been read; the scene draws nothing through the effects before that.</summary>
    public bool Bound => _world is not null;

    /// <summary>Soldiers who died in the latest tick.</summary>
    public int FallenThisTick { get; private set; }

    /// <summary>Set for one frame when the local general lost health in the latest tick.</summary>
    public bool LocalGeneralHit { get; private set; }

    /// <summary>The camera offset for this frame.</summary>
    public Vector2 ShakeOffset { get; private set; }

    /// <summary>Reads the world once per frame: binds a new battle, and on a new tick shifts the snapshots and spawns the feedback.</summary>
    public void Sync(BattleWorld world, int localGeneral, int localSide)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!ReferenceEquals(world, _world))
        {
            Bind(world);
        }

        LocalGeneralHit = false;
        FallenThisTick = 0;
        if (world.Tick != _tick)
        {
            Advance(world, localGeneral, localSide);
            AdvanceSpells(world);
            _tick = world.Tick;
        }
    }

    /// <summary>Where a soldier is drawn this frame, between the last two ticks.</summary>
    public Vector2 SoldierAt(int index, float alpha) => _prevPos[index].Lerp(_currPos[index], alpha);

    /// <summary>Where a general is drawn this frame, between the last two ticks.</summary>
    public Vector2 GeneralAt(int index, float alpha) => _gPrev[index].Lerp(_gCurr[index], alpha);

    public bool SoldierIsMoving(int index) => _soldierWalk[index].IsMoving;

    public int SoldierWalkFrame(int index, float alpha, float sizeScale, int phaseOffset, bool directional) =>
        UnitSprites.WalkFrame(_soldierWalk[index].DistanceAt(alpha), directional, sizeScale, phaseOffset);

    public bool GeneralIsMoving(int index) => _generalWalk[index].IsMoving;

    public (bool Rear, bool Right) GeneralFacing(int index) => _generalFacing[index];

    public int GeneralWalkFrame(int index, float alpha, bool directional) =>
        UnitSprites.WalkFrame(_generalWalk[index].DistanceAt(alpha), directional);

    /// <summary>0 when calm, up to 1 right after a hit.</summary>
    public float Flash(int soldier) => _flash[soldier] / FlashSeconds;

    /// <summary>Seconds since a soldier fell in this battle; very large for one alive or long dead.</summary>
    public float SinceDeath(int soldier) => soldier < _sinceDeath.Length ? _sinceDeath[soldier] : float.MaxValue;

    public float GeneralFlash(int general) => _gFlash[general] / FlashSeconds;

    /// <summary>The painted effects sheet; without it only the plain particles are drawn.</summary>
    public FxArt? Art { get; set; }

    /// <summary>The painted skill effects sheet (fxpaint skills.py); without it a skill shows only its ring.</summary>
    public FxArt? Skills { get; set; }

    /// <summary>The colour a side's skill glows in (its culture's accent), white when unknown.</summary>
    public Func<int, Color>? SideTint { get; set; }

    /// <summary>Adds to the camera shake, in pixels of amplitude.</summary>
    public void Kick(float amount)
    {
        _shake = GameOptions.ScreenShake ? Math.Min(7f, _shake + amount) : 0f;
        _shakeLean = Vector2.Zero;
    }

    /// <summary>Moves particles and fades flashes, slashes, callouts and the shake.</summary>
    public void Update(double delta)
    {
        UpdateSpells((float)delta);
        float dt = (float)Math.Min(delta, 0.1);
        UpdateContactBursts(dt);
        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            Particle p = _particles[i];
            p.Life -= dt;
            if (p.Life <= 0)
            {
                _particles[i] = _particles[^1];
                _particles.RemoveAt(_particles.Count - 1);
                continue;
            }

            p.V.Y += p.Gravity * dt;
            p.P += p.V * dt;
            if (p.Gravity > 0 && p.Life < p.MaxLife * 0.45f)
            {
                // Blood lands and stays as a stain for the rest of its life.
                p.V = Vector2.Zero;
                p.Gravity = 0;
            }

            if (p.Grows)
            {
                p.Size += 2.5f * dt;
            }

            _particles[i] = p;
        }

        for (int i = _skillBursts.Count - 1; i >= 0; i--)
        {
            SkillBurst b = _skillBursts[i];
            b.Age += dt;
            if (b.Age >= b.Duration)
            {
                _skillBursts.RemoveAt(i);
                continue;
            }

            _skillBursts[i] = b;
        }

        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            Effect e = _effects[i];
            e.Age += dt;
            if (Art is null || e.Age >= Art.Duration(e.Name))
            {
                _effects[i] = _effects[^1];
                _effects.RemoveAt(_effects.Count - 1);
                continue;
            }

            _effects[i] = e;
        }

        for (int i = _callouts.Count - 1; i >= 0; i--)
        {
            Callout c = _callouts[i];
            c.Life -= dt;
            c.P.Y -= 9f * dt;
            if (c.Life <= 0)
            {
                _callouts.RemoveAt(i);
            }
            else
            {
                _callouts[i] = c;
            }
        }

        for (int i = _slashes.Count - 1; i >= 0; i--)
        {
            Slash s = _slashes[i];
            s.Life -= dt;
            if (s.Life <= 0)
            {
                _slashes.RemoveAt(i);
            }
            else
            {
                _slashes[i] = s;
            }
        }

        for (int at = _activeSoldierTimers.Count - 1; at >= 0; at--)
        {
            int soldier = _activeSoldierTimers[at];
            _flash[soldier] = Math.Max(0f, _flash[soldier] - dt);
            if (_sinceDeath[soldier] < 10f)
            {
                _sinceDeath[soldier] += dt;
            }
            if (_flash[soldier] == 0f && _sinceDeath[soldier] >= 10f)
            {
                _activeSoldierTimers[at] = _activeSoldierTimers[^1];
                _activeSoldierTimers.RemoveAt(_activeSoldierTimers.Count - 1);
            }
        }

        for (int i = 0; i < _gFlash.Length; i++)
        {
            _gFlash[i] = Math.Max(0, _gFlash[i] - dt);
        }

        // Shake after the "trauma" rule: blows add trauma, the offset grows with its square (small knocks stay small,
        // big ones land hard) and follows smooth noise rather than a fresh random jump each frame; it leans the way the
        // last heavy blow pushed and decays fast.
        _shakeTime += dt;
        _shake = Math.Max(0f, _shake - 9f * dt);
        if (!GameOptions.ScreenShake || _shake <= 0f || ShakeScale <= 0f)
        {
            _shake = 0;
            ShakeOffset = Vector2.Zero;
        }
        else
        {
            float trauma = Math.Min(1f, _shake / 7f);
            float amp = 7f * trauma * trauma * ShakeScale;
            float nx = MathF.Sin(_shakeTime * 47f) * 0.6f + MathF.Sin(_shakeTime * 83f + 1.3f) * 0.4f;
            float ny = MathF.Sin(_shakeTime * 53f + 2.1f) * 0.6f + MathF.Sin(_shakeTime * 71f + 0.4f) * 0.4f;
            ShakeOffset = new Vector2(nx, ny) * amp + _shakeLean * amp * 0.6f;
        }
    }

    /// <summary>How strong the camera shake is, 0 to 1 (the player can turn it down in the options).</summary>
    public float ShakeScale { get; set; } = 1f;

    /// <summary>Adds shake that leans one way: the direction the blow pushed, in screen space.</summary>
    public void Kick(float amount, Vector2 push)
    {
        Kick(amount);
        if (push.LengthSquared() > 0.0001f)
        {
            _shakeLean = push.Normalized();
        }
    }

    /// <summary>Draws the dust raised by moving mounts under their sprites.</summary>
    internal void DrawMarchDust(CanvasItem canvas, Rect2 view, BattleRelief? relief, float cameraYaw)
    {
        BattleRelief? walls = relief?.HasSiegeWalls == true ? relief : null;
        // Spray and surface wakes share the same projected point even away from siege walls.
        DrawContactBursts(canvas, view, relief, cameraYaw);
        if (Art is { } art)
        {
            foreach (Effect e in _effects)
            {
                if (e.Ground && view.HasPoint(e.P))
                {
                    int frame = art.FrameAt(e.Name, e.Age, loop: false);
                    Vector2 at = GroundEffectAnchor(canvas, e.P, walls, cameraYaw);
                    art.DrawStanding(canvas, e.Name, frame, at, new Color(1f, 1f, 1f, 0.66f));
                }
            }
        }
        if (cameraYaw != 0f)
        {
            canvas.DrawSetTransform(Vector2.Zero);
        }
    }

    /// <summary>Draws impacts, slashes and shouted words over the soldiers.</summary>
    public void Draw(CanvasItem canvas, Font font, float cameraYaw, BattleRelief? relief, float zoom)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(font);
        bool cull = GameOptions.LowGraphics && _contactView.HasArea();
        for (int i = 0; i < _particles.Count; i++)
        {
            Particle p = _particles[i];
            if (cull && !_contactView.HasPoint(p.P))
            {
                continue;
            }

            float fade = Math.Min(1f, p.Life / (p.MaxLife * 0.5f));
            float size = MathF.Round(p.Size);
            canvas.DrawRect(new Rect2(MathF.Round(p.P.X), MathF.Round(p.P.Y), size, size), new Color(p.C, p.C.A * fade));
        }

        DrawSkills(canvas, ground: false, relief, zoom);
        DrawSpellBursts(canvas);
        if (Art is not null)
        {
            for (int i = 0; i < _effects.Count; i++)
            {
                Effect e = _effects[i];
                if (e.Ground || (cull && !_contactView.HasPoint(e.P)))
                {
                    continue;
                }

                int frame = Art.FrameAt(e.Name, e.Age, loop: false);
                if (e.Name == "spark")
                {
                    Art.DrawTurned(canvas, e.Name, frame, e.P, e.Flip ? MathF.PI / 2f : 0f, Colors.White);
                }
                else
                {
                    Art.DrawStanding(canvas, e.Name, frame, e.P, new Color(1f, 1f, 1f, 0.9f));
                }
            }
        }

        for (int i = 0; i < _slashes.Count; i++)
        {
            Slash s = _slashes[i];
            DrawTrail(canvas, s.P, s.Angle, s.Life / SlashSeconds, s.C);
        }

        for (int i = 0; i < _callouts.Count; i++)
        {
            Callout c = _callouts[i];
            float t = c.Life / CalloutSeconds;
            float alpha = t > 0.7f ? 1f : t / 0.7f;
            canvas.DrawSetTransform(c.P.Round(), cameraYaw, Vector2.One);
            // Center the translated shout at the same point without cropping the last syllable.
            float width = Math.Max(40f, Mathf.Ceil(font.GetStringSize(c.Text, fontSize: 9).X) + 2f);
            var at = new Vector2(-width * 0.5f, 0f);
            canvas.DrawStringOutline(font, at, c.Text, HorizontalAlignment.Center, width, 9, 2, new Color(0f, 0f, 0f, 0.9f * alpha));
            canvas.DrawString(font, at, c.Text, HorizontalAlignment.Center, width, 9, new Color(c.C, alpha));
        }
        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>
    /// A blade's trail as a crescent, the way action games draw a swing: thick and white-hot at the blade's head,
    /// tapering to nothing at the tail, the coloured edge outside the core, sweeping round as the blow goes through.
    /// </summary>
    private static void DrawTrail(CanvasItem canvas, Vector2 at, float angle, float life, Color edge)
    {
        const int Steps = 10;
        const float Sweep = 1.9f;
        float head = angle - Sweep / 2 + Sweep * Math.Clamp(1.25f - life, 0f, 1f);
        float tail = head - Sweep * 0.85f;
        var outer = new Vector2[(Steps + 1) * 2];
        var colours = new Color[outer.Length];
        var core = new Vector2[(Steps + 1) * 2];
        var coreColours = new Color[core.Length];
        for (int k = 0; k <= Steps; k++)
        {
            float f = k / (float)Steps;
            float a = tail + (head - tail) * f;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.7f);
            float thick = 1f + 4f * f * f;
            outer[k] = at + dir * (14f + thick * 0.5f);
            outer[outer.Length - 1 - k] = at + dir * (14f - thick);
            Color c = new(edge, 0.9f * life * f);
            colours[k] = c;
            colours[outer.Length - 1 - k] = c;
            core[k] = at + dir * (14f);
            core[core.Length - 1 - k] = at + dir * (14f - thick * 0.5f);
            Color w = new(1f, 1f, 1f, life * f);
            coreColours[k] = w;
            coreColours[core.Length - 1 - k] = w;
        }

        canvas.DrawPolygon(outer, colours);
        canvas.DrawPolygon(core, coreColours);
    }

    /// <summary>Where generals' skills are going off now, with their colour and how far through they are (0 to 1).</summary>
    public IEnumerable<(Vector2 At, Color Colour, float Through)> SkillLights()
    {
        foreach (SkillBurst b in _skillBursts)
        {
            yield return (b.Origin, b.Tint, b.Age / b.Duration);
        }
    }

    private void Bind(BattleWorld world)
    {
        _world = world;
        _skillBursts.Clear();
        _spellsSeen.Clear();
        _spellBursts.Clear();
        _spellMarks.Clear();
        _tick = world.Tick;
        ReadOnlySpan<Soldier> soldiers = world.Soldiers;
        _prevPos = new Vector2[soldiers.Length];
        _currPos = new Vector2[soldiers.Length];
        _soldierWalk = new BattleWalkPhase[soldiers.Length];
        _prevHp = new int[soldiers.Length];
        _prevState = new SoldierState[soldiers.Length];
        _flash = new float[soldiers.Length];
        _sinceDeath = new float[soldiers.Length];
        Array.Fill(_sinceDeath, float.MaxValue);
        _activeSoldierTimers.Clear();
        for (int i = 0; i < soldiers.Length; i++)
        {
            _currPos[i] = _prevPos[i] = Pixels(soldiers[i].Position);
            _prevHp[i] = soldiers[i].Hp;
            _prevState[i] = soldiers[i].State;
        }

        int generals = world.Generals.Count;
        _gPrev = new Vector2[generals];
        _gCurr = new Vector2[generals];
        _generalWalk = new BattleWalkPhase[generals];
        _generalFacing = new (bool Rear, bool Right)[generals];
        _gHp = new int[generals];
        _gSwing = new int[generals];
        _gFlash = new float[generals];
        for (int i = 0; i < generals; i++)
        {
            _gCurr[i] = _gPrev[i] = Pixels(world.Generals[i].Position);
            Fix64 angle = world.Generals[i].Facing;
            _generalFacing[i] = (Fix64.Sin(angle).Sign < 0, Fix64.Cos(angle).Sign >= 0);
            _gHp[i] = world.Generals[i].Hp;
            _gSwing[i] = world.Generals[i].AttackCooldown;
        }

        _sqState = new SquadState[world.Squads.Count];
        _sqRallies = new int[world.Squads.Count];
        _sqFlank = new int[world.Squads.Count];
        _sqRear = new int[world.Squads.Count];
        _sqShoutTick = new int[world.Squads.Count];
        _sqAmbushes = new int[world.Squads.Count];
        _sqEncircled = new int[world.Squads.Count];
        _sqRing = new Encirclement[world.Squads.Count];
        _sqDisordered = new int[world.Squads.Count];
        _gDuelWith = new int[world.Generals.Count];
        _gDuelsWon = new int[world.Generals.Count];
        for (int i = 0; i < world.Generals.Count; i++)
        {
            _gDuelWith[i] = world.Generals[i].DuelWith;
            _gDuelsWon[i] = world.Generals[i].DuelsWon;
        }

        _gateHp = world.GateHp;
        _fires = world.Fires.Burning.Count;
        for (int i = 0; i < world.Squads.Count; i++)
        {
            _sqState[i] = world.Squads[i].State;
            _sqRallies[i] = world.Squads[i].Rallies;
            _sqFlank[i] = world.Squads[i].FlankHits;
            _sqRear[i] = world.Squads[i].RearHits;
            _sqShoutTick[i] = int.MinValue / 2;
            _sqAmbushes[i] = world.Squads[i].Ambushes;
            _sqEncircled[i] = world.Squads[i].TimesEncircled;
            _sqRing[i] = world.Squads[i].Encirclement;
            _sqDisordered[i] = world.Squads[i].DisorderedHits;
        }

        _particles.Clear();
        ResetContactBursts(world);
        _callouts.Clear();
        _slashes.Clear();
        _shake = 0;
    }

    // Retain the last drawn view near a quadrant boundary, where tiny aim corrections would flip a sprite.
    private static readonly Fix64 FacingMargin = Fix64.FromFraction(1, 8);

    private void ActivateSoldierTimer(int soldier)
    {
        if (_flash[soldier] == 0f && _sinceDeath[soldier] >= 10f)
        {
            _activeSoldierTimers.Add(soldier);
        }
    }

    private void Advance(BattleWorld world, int localGeneral, int localSide)
    {
        ReadOnlySpan<Soldier> soldiers = world.Soldiers;
        bool hasView = _contactView.HasArea();
        bool showContact = !GameOptions.LowGraphics && hasView;
        bool trimDecorations = GameOptions.LowGraphics && hasView;
        // The last rendered bounds include the camera rotation. Keep a margin for moving particles and pans.
        Rect2 effectsView = trimDecorations ? _contactView.Grow(128f) : default;
        bool useCavalryWakes = showContact && soldiers.Length >= 1500;
        if (showContact)
        {
            FlushContacts(world, localSide, useCavalryWakes);
        }
        int fallen = 0;
        _diedAt.Clear();
        for (int i = 0; i < soldiers.Length; i++)
        {
            ref readonly Soldier s = ref soldiers[i];
            _prevPos[i] = _currPos[i];
            _currPos[i] = Pixels(s.Position);
            _soldierWalk[i].Advance(_prevPos[i].DistanceTo(_currPos[i]));
            bool wasAlive = _prevState[i] is SoldierState.Fighting or SoldierState.Routing;
            if (showContact && wasAlive && s.Hp < _prevHp[i] && (uint)s.TargetId < (uint)soldiers.Length)
            {
                MarkContact(world, in s, in soldiers[s.TargetId], _currPos[i], localSide);
            }

            if (wasAlive && s.State == SoldierState.Dead)
            {
                fallen++;
                ActivateSoldierTimer(i);
                _sinceDeath[i] = 0f;
                _diedAt.Add(_currPos[i]);
                if (!trimDecorations || effectsView.HasPoint(_currPos[i]))
                {
                    Burst(_currPos[i] + new Vector2(0, -6), 8, blood: true);
                    Burst(_currPos[i], 3, blood: false);
                    Play("dust", _currPos[i] + new Vector2(0, 2));
                    Debris(_currPos[i], 2, Earth, 50f);
                }
            }
            else if (s.IsAlive && s.Hp < _prevHp[i])
            {
                ActivateSoldierTimer(i);
                _flash[i] = FlashSeconds;
                if (!trimDecorations || effectsView.HasPoint(_currPos[i]))
                {
                    Burst(_currPos[i] + new Vector2(0, -8), 3, blood: true);
                    if (((uint)(world.Tick + s.Id) % 3) == 0)
                    {
                        Play("spark", _currPos[i] + new Vector2(Jitter() * 3f, -9 + Jitter() * 3f));
                    }
                }
            }
            else if (s.IsAlive && s.MovingTicks > 0 && SoldierIsMoving(i)
                && (!trimDecorations || effectsView.HasPoint(_currPos[i])))
            {
                UnitType unit = world.UnitTypeAt(s.UnitIndex);
                bool mounted = unit.Sprite.Mount is not null;
                int beat = world.Tick + s.Id;
                bool puff = beat % (mounted ? 5 : 14) == 0;
                bool hoof = mounted && !useCavalryWakes && beat % 9 == 0;
                bool wading = showContact && (puff || hoof) && TryFordWake(world, in s, _currPos[i], localSide, mounted);
                if (puff && !wading)
                {
                    Puff(_currPos[i] + new Vector2(Jitter() * 3f, 0), 1);
                }

                if (mounted && !wading)
                {
                    Vector2 movement = _currPos[i] - _prevPos[i];
                    if (useCavalryWakes)
                    {
                        if (beat % 4 == 0)
                        {
                            MarkCavalryWake(world, in s, _currPos[i], movement, localSide);
                        }
                    }
                    else if (hoof)
                    {
                        Vector2 back = movement.LengthSquared() > 0.01f ? -movement.Normalized() * 6f : Vector2.Zero;
                        Play("dust", _currPos[i] + back + new Vector2(0, 1), ground: true);
                        Debris(_currPos[i] + back, 1, Earth, 40f);
                    }
                }
            }

            _prevHp[i] = s.Hp;
            _prevState[i] = s.State;
        }

        FallenThisTick = fallen;
        if (fallen >= 3 && soldiers.Length < 1500)
        {
            Kick(Math.Min(4.5f, 0.7f * fallen));
        }

        for (int i = 0; i < world.Generals.Count; i++)
        {
            General g = world.Generals[i];
            _gPrev[i] = _gCurr[i];
            _gCurr[i] = Pixels(g.Position);
            _generalWalk[i].Advance(_gPrev[i].DistanceTo(_gCurr[i]));
            if (showContact && i == localGeneral && g.IsAlive && _gPrev[i] != _gCurr[i]
                && _contactView.HasPoint(_gCurr[i]) && world.Field.At(g.Position) is Ground.Ford or Ground.Water)
            {
                MarkWaterStep(_gCurr[i], 0.72f);
            }
            (bool rear, bool right) = _generalFacing[i];
            Fix64 sin = Fix64.Sin(g.Facing);
            Fix64 cos = Fix64.Cos(g.Facing);
            _generalFacing[i] = (sin < -FacingMargin || (rear && sin <= FacingMargin),
                                 cos > FacingMargin || (right && cos >= -FacingMargin));
            if (!g.IsAlive && _gHp[i] > 0)
            {
                Kick(5f);
            }

            if (g.IsAlive && g.Hp < _gHp[i])
            {
                _gFlash[i] = FlashSeconds;
                Burst(_gCurr[i] + new Vector2(0, -10), 5, blood: true);
                if (i == localGeneral)
                {
                    LocalGeneralHit = true;
                }
            }

            if (g.IsAlive && g.AttackCooldown == BattleWorld.SwingCooldownTicks && _gSwing[i] != BattleWorld.SwingCooldownTicks)
            {
                float angle = (float)g.Facing.ToDouble();
                _slashes.Add(new Slash { P = _gCurr[i] + new Vector2(0, -10), Angle = angle, Life = SlashSeconds, C = SideTint?.Invoke(g.Side) ?? new Color(1f, 0.95f, 0.8f) });
                if (i == localGeneral)
                {
                    // A finishing blow can push the camera when shake is enabled.
                    int felled = 0;
                    foreach (Vector2 dead in _diedAt)
                    {
                        if (dead.DistanceTo(_gCurr[i]) < 30f)
                        {
                            felled++;
                        }
                    }

                    if (felled > 0)
                    {
                        Kick(1.5f + felled, new Vector2(MathF.Cos(angle), MathF.Sin(angle)));
                    }
                }
            }

            for (int k = 0; k < g.Stats.Skills.Count && k < General.MaxSkills; k++)
            {
                int total = g.Stats.Skills[k].Cooldown * Sim.Core.SimClock.BattleTicksPerSecond;
                if (g.SkillCooldowns[k] == total && total > 0)
                {
                    Kick(g.Stats.Skills[k].Kind == GeneralSkillKind.Sweep ? 4f : 2f);
                    Burst(_gCurr[i], 10, blood: false);
                    StartSkill(g.Stats.Skills[k], _gPrev[i], g.Side, g.AbilityImpactAt(k + 1));
                }
            }

            ShoutDuel(world, g, i);
            _gHp[i] = g.Hp;
            _gSwing[i] = g.AttackCooldown;
        }

        ShoutGate(world);
        ShoutEngines(world);
        int fires = world.Fires.Burning.Count;
        if (fires > 0 && _fires == 0)
        {
            int cell = world.Fires.Burning[0];
            Vector2 at = new Vector2(cell % world.Fires.Size + 0.5f, cell / world.Fires.Size) * BattleScene.PixelsPerTile;
            _callouts.Add(new Callout { P = at + new Vector2(0, -24), Text = Loc.T("화공!"), Life = CalloutSeconds * 2f, C = RearColor });
            Kick(2f);
        }

        _fires = fires;

        for (int i = 0; i < world.Squads.Count; i++)
        {
            Squad squad = world.Squads[i];
            Vector2 anchor = Pixels(squad.Anchor) + new Vector2(0, -26);
            if (squad.State == SquadState.Routing && _sqState[i] != SquadState.Routing)
            {
                _callouts.Add(new Callout { P = anchor, Text = Loc.T("와해!"), Life = CalloutSeconds, C = RoutColor });
            }
            else if (squad.State == SquadState.Destroyed && _sqState[i] != SquadState.Destroyed)
            {
                _callouts.Add(new Callout { P = anchor, Text = Loc.T("전멸"), Life = CalloutSeconds, C = BrokenColor });
            }

            if (squad.Rallies > _sqRallies[i])
            {
                _callouts.Add(new Callout { P = anchor, Text = Loc.T("집결!"), Life = CalloutSeconds, C = RallyColor });
            }

            ShoutAspect(world, squad, anchor);
            if (squad.Ambushes > _sqAmbushes[i])
            {
                // Out of the trees: the loudest shout on the field and a hard jolt.
                _callouts.Add(new Callout { P = anchor + new Vector2(0, -18), Text = Loc.T("기습!"), Life = CalloutSeconds * 1.5f, C = AmbushColor });
                Kick(3.5f);
                Burst(anchor + new Vector2(0, 26), 14, blood: false);
                Play("dust", anchor + new Vector2(-8, 30));
                Play("dust", anchor + new Vector2(8, 28));
                _sqAmbushes[i] = squad.Ambushes;
            }

            ShoutStratagems(squad, anchor);
            _sqState[i] = squad.State;
            _sqRallies[i] = squad.Rallies;
        }

        foreach (Projectile projectile in world.Projectiles)
        {
            if (projectile.TicksLeft <= 1)
            {
                Puff(Pixels(projectile.Target), 1);
            }
        }
    }

    /// <summary>
    /// A squad taking blows in its side or back gets a shout over it (「배후!」 louder than 「측면!」) once a few have
    /// landed, with a jolt of the camera and a spray of dust where the blow comes in; then it waits a moment before the next.
    /// </summary>
    private void ShoutAspect(BattleWorld world, Squad squad, Vector2 anchor)
    {
        int i = squad.Id;
        int rear = squad.RearHits - _sqRear[i];
        int flank = squad.FlankHits - _sqFlank[i];
        if (rear < AspectHitsToShout && flank < AspectHitsToShout)
        {
            // Count within a short window, so a stray blow now and then never adds up to a shout.
            if ((world.Tick + i) % 40 == 0)
            {
                _sqRear[i] = squad.RearHits;
                _sqFlank[i] = squad.FlankHits;
            }

            return;
        }

        if (world.Tick - _sqShoutTick[i] < AspectShoutGapTicks)
        {
            return;
        }

        bool fromBehind = rear >= AspectHitsToShout;
        _callouts.Add(new Callout
        {
            P = anchor + new Vector2(0, -10),
            Text = fromBehind ? Loc.T("배후 공격!") : Loc.T("측면 공격!"),
            Life = CalloutSeconds * 1.2f,
            C = fromBehind ? RearColor : FlankColor,
        });
        Kick(fromBehind ? 2.5f : 1.2f);
        Burst(anchor + new Vector2(0, 26), fromBehind ? 10 : 6, blood: false);
        Play("dust", anchor + new Vector2(0, 30));
        _sqShoutTick[i] = world.Tick;
        _sqRear[i] = squad.RearHits;
        _sqFlank[i] = squad.FlankHits;
    }

    /// <summary>
    /// 「포위!」 when a squad is hemmed in, 「사지!」 when its last way out closes and it turns to fight to the end, and
    /// 「유인 역습!」 once the blows start landing on pursuers strung out by a feigned retreat.
    /// </summary>
    private void ShoutStratagems(Squad squad, Vector2 anchor)
    {
        int i = squad.Id;
        if (squad.Encirclement == Encirclement.Trapped && _sqRing[i] != Encirclement.Trapped && squad.IsFighting)
        {
            _callouts.Add(new Callout { P = anchor + new Vector2(0, -10), Text = Loc.T("사지! 결사항전"), Life = CalloutSeconds * 1.6f, C = AmbushColor });
            Kick(1.5f);
        }
        else if (squad.TimesEncircled > _sqEncircled[i] && squad.Encirclement == Encirclement.Encircled)
        {
            _callouts.Add(new Callout { P = anchor + new Vector2(0, -10), Text = Loc.T("포위!"), Life = CalloutSeconds * 1.3f, C = FlankColor });
        }

        if (squad.DisorderedHits >= _sqDisordered[i] + 6)
        {
            _callouts.Add(new Callout { P = anchor + new Vector2(0, -18), Text = Loc.T("유인 역습!"), Life = CalloutSeconds * 1.5f, C = RearColor });
            Kick(2f);
            _sqDisordered[i] = squad.DisorderedHits;
        }
        else if (squad.DisorderTicks == 0)
        {
            _sqDisordered[i] = squad.DisorderedHits;
        }

        _sqEncircled[i] = squad.TimesEncircled;
        _sqRing[i] = squad.Encirclement;
    }

    /// <summary>「일기토!」 when two generals cross blades, and the winner's name in gold when one yields.</summary>
    private void ShoutDuel(BattleWorld world, General g, int i)
    {
        int was = _gDuelWith[i];
        int now = g.DuelWith;
        _gDuelWith[i] = now;
        if (g.DuelsWon > _gDuelsWon[i])
        {
            _gDuelsWon[i] = g.DuelsWon;
            _callouts.Add(new Callout { P = _gCurr[i] + new Vector2(0, -44), Text = Loc.T("일기토 승리!"), Life = CalloutSeconds * 2f, C = DuelColor });
            Kick(3f);
            Burst(_gCurr[i] + new Vector2(0, -10), 12, blood: false);
        }

        if (now >= 0 && was < 0 && i < now)
        {
            Vector2 mid = (_gCurr[i] + Pixels(world.Generals[now].Position)) / 2f;
            _callouts.Add(new Callout { P = mid + new Vector2(0, -44), Text = Loc.T("일기토!"), Life = CalloutSeconds * 2f, C = DuelColor });
            Kick(2.5f);
        }
    }

    /// <summary>Splinters fly from a battered gate; when it falls the camera jolts and the field hears 「성문 함락!」.</summary>
    private void ShoutGate(BattleWorld world)
    {
        if (!world.IsSiege || world.GateHp == _gateHp)
        {
            return;
        }

        Vector2 gate = Pixels(world.GateCentre);
        if (world.GateHp < _gateHp && world.GateHp > 0 && (world.Tick % 4) == 0)
        {
            Burst(gate + new Vector2(Jitter() * 12f, -8 + Jitter() * 20f), 2, blood: false);
            Debris(gate + new Vector2(-10 + Jitter() * 4f, -6 + Jitter() * 18f), 3, Splinter, 70f);
            Play("spark", gate + new Vector2(-12 + Jitter() * 4f, Jitter() * 20f));
            Kick(0.4f);
        }

        if (world.GateHp == 0 && _gateHp > 0)
        {
            _callouts.Add(new Callout { P = gate + new Vector2(0, -60), Text = Loc.T("성문 함락!"), Life = CalloutSeconds * 2.5f, C = RearColor });
            Kick(6f);
            Burst(gate, 30, blood: false);
            Debris(gate, 24, Splinter, 110f);
            Debris(gate, 12, Stone, 90f);
            for (int k = 0; k < 6; k++)
            {
                Play("smoke", gate + new Vector2(Jitter() * 14f, 10 + Jitter() * 26f));
                Play("dust", gate + new Vector2(Jitter() * 18f, 14 + Jitter() * 26f));
            }
        }

        _gateHp = world.GateHp;
    }

    /// <summary>A ram or tower reaching the wall, and any engine going down, get their shout; struck engines smoke.</summary>
    private void ShoutEngines(BattleWorld world)
    {
        IReadOnlyList<SiegeEngine> engines = world.Engines;
        if (_engineStates.Length != engines.Count)
        {
            _engineStates = new SiegeEngineState[engines.Count];
            for (int i = 0; i < engines.Count; i++)
            {
                _engineStates[i] = engines[i].State;
            }
        }

        for (int i = 0; i < engines.Count; i++)
        {
            SiegeEngine engine = engines[i];
            Vector2 at = Pixels(engine.Position);
            SiegeEngineState was = _engineStates[i];
            if (engine.State == SiegeEngineState.Docked && was == SiegeEngineState.Moving)
            {
                string text = engine.Kind == SiegeEngineKind.Ram ? Loc.T("충차 도착!") : Loc.T("공성탑 접안!");
                _callouts.Add(new Callout { P = at + new Vector2(0, -70), Text = text, Life = CalloutSeconds * 2f, C = DuelColor });
                Kick(2f);
                Burst(at, 10, blood: false);
            }
            else if (engine.State == SiegeEngineState.Destroyed && was != SiegeEngineState.Destroyed)
            {
                string text = engine.Kind switch
                {
                    SiegeEngineKind.Ram => Loc.T("충차 파괴!"),
                    SiegeEngineKind.Tower => Loc.T("공성탑 파괴!"),
                    _ => Loc.T("사다리 넘어뜨림!"),
                };
                _callouts.Add(new Callout { P = at + new Vector2(0, -50), Text = text, Life = CalloutSeconds * 1.6f, C = RearColor });
                Kick(engine.Kind == SiegeEngineKind.Ladder ? 0.8f : 3f);
                Burst(at, engine.Kind == SiegeEngineKind.Ladder ? 6 : 22, blood: false);
                Debris(at + new Vector2(0, -10), engine.Kind == SiegeEngineKind.Ladder ? 6 : 26, Splinter, engine.Kind == SiegeEngineKind.Ladder ? 60f : 100f);
            }
            else if (engine.Stands && engine.Hp * 2 < SiegeRules.MaxHp(engine.Kind) && engine.Kind != SiegeEngineKind.Ladder && world.Tick % 6 == i % 6)
            {
                Puff(at + new Vector2(Jitter() * 10f, -20f), 1);
            }

            _engineStates[i] = engine.State;
        }
    }

    private void StartSkill(GeneralSkill skill, Vector2 origin, int side, BattleAbilityImpact? impact)
    {
        string name = "skill_" + skill.Kind.ToString().ToLowerInvariant();
        _skillBursts.Add(new SkillBurst
        {
            Name = name,
            Origin = origin,
            Kind = skill.Kind,
            Flourish = skill.Flourish,
            Radius = (float)skill.Radius.ToDouble() * BattleScene.PixelsPerTile,
            Duration = Math.Max(UsesFormationArt(skill.Kind) ? FormationArtSeconds
                    : skill.Flourish == SkillFlourish.None ? SkillPulseSeconds : FlourishSeconds,
                Skills?.Duration(name) ?? 0f),
            Tint = UsesFormationArt(skill.Kind) ? Ui.GeneralSkillIcon.Accent(skill.Kind) : SideTint?.Invoke(side) ?? Colors.White,
            Ground = skill.Kind is GeneralSkillKind.Bind or GeneralSkillKind.Terror or GeneralSkillKind.Fog,
            Targets = UsesFormationArt(skill.Kind) ? impact?.Targets : null,
        });
    }

    /// <summary>Draws the cast at its original position, with its footprint following the battlefield projection.</summary>
    public void DrawSkills(CanvasItem canvas, bool ground, BattleRelief? relief, float zoom)
    {
        foreach (SkillBurst b in _skillBursts)
        {
            if (!ground && UsesFormationArt(b.Kind))
                DrawFormationArt(canvas, b, relief, zoom);

            if (ground && b.Age < SkillPulseSeconds && b.Radius > 0)
            {
                float t = b.Age / SkillPulseSeconds;
                float reach = Mathf.Lerp(0.15f, 1f, Mathf.SmoothStep(0f, 1f, t));
                Color tint = Ui.GeneralSkillIcon.Accent(b.Kind);
                TraceSkillRadius(_skillPulseOutline, b.Origin, b.Radius * reach, relief);
                float fade = (1f - t) * 0.85f;
                canvas.DrawPolyline(_skillPulseOutline, new Color(0.08f, 0.10f, 0.12f, fade * 0.7f), 4f / zoom, antialiased: true);
                canvas.DrawPolyline(_skillPulseOutline, new Color(tint, fade), 2f / zoom, antialiased: true);
            }

            if (b.Ground != ground || Skills is not { } art || art.FrameCount(b.Name) == 0 || b.Age >= art.Duration(b.Name))
            {
                continue;
            }

            Vector2 origin = (relief?.ProjectBattleFoot(b.Origin) ?? b.Origin).Round();
            float scale = relief is { HasPerspective: true } ? Mathf.Clamp(relief.PerspectiveScaleAt(b.Origin), 0.35f, 1.4f) : 1f;
            Vector2 size = art.FrameSize(b.Name) * scale;
            bool fervour = b.Kind == GeneralSkillKind.Fervour;
            Vector2 at = origin + new Vector2(0, fervour ? 6 * scale : size.Y / 2f);
            int frame = art.FrameAt(b.Name, b.Age, loop: false);
            art.DrawStanding(canvas, b.Name, frame, at, fervour ? new Color(1f, 1f, 1f, 0.7f) : Colors.White, scale);
            Color glow = b.Tint.Lightened(0.35f);
            art.DrawStanding(canvas, b.Name + "_glow", frame, at, new Color(glow.R * 1.15f, glow.G * 1.15f, glow.B * 1.15f), scale);
        }

        if (!ground)
        {
            foreach (SkillBurst burst in _skillBursts)
            {
                if (burst.Flourish != SkillFlourish.None && burst.Age < FlourishSeconds)
                    DrawFlourish(canvas, burst, relief, zoom);
            }
        }
    }

    private static void DrawFlourish(CanvasItem canvas, SkillBurst burst, BattleRelief? relief, float zoom)
    {
        float t = burst.Age / FlourishSeconds;
        float alpha = Mathf.Sin(t * Mathf.Pi) * 0.88f;
        float unit = 1f / zoom;
        Vector2 foot = (relief?.ProjectBattleFoot(burst.Origin) ?? burst.Origin).Round();
        Vector2 centre = foot + new Vector2(0, -14 * unit);
        Color tint = burst.Flourish switch
        {
            SkillFlourish.Rally => new Color(1f, 0.74f, 0.32f, alpha),
            SkillFlourish.Ward => new Color(0.62f, 0.92f, 1f, alpha),
            SkillFlourish.SecondWind => new Color(0.62f, 1f, 0.76f, alpha),
            _ => new Color(1f, 0.58f, 0.44f, alpha),
        };
        void Line(Vector2 from, Vector2 to)
        {
            canvas.DrawLine(centre + from * unit, centre + to * unit, new Color(0.08f, 0.10f, 0.12f, alpha * 0.8f), 3f * unit, true);
            canvas.DrawLine(centre + from * unit, centre + to * unit, tint, 1.4f * unit, true);
        }

        switch (burst.Flourish)
        {
            case SkillFlourish.Rally:
                for (int i = -1; i <= 1; i++)
                {
                    Vector2 tip = new(i * 10, -t * 21 + Math.Abs(i) * 4);
                    Line(tip, tip + new Vector2(-4, 5));
                    Line(tip, tip + new Vector2(4, 5));
                }
                break;
            case SkillFlourish.Ward:
                for (int i = 0; i < 6; i++)
                {
                    float radius = Mathf.Lerp(8, 19, t);
                    Line(Vector2.FromAngle((i + 0.5f) * Mathf.Tau / 6) * radius,
                        Vector2.FromAngle((i + 1.5f) * Mathf.Tau / 6) * radius);
                }
                break;
            case SkillFlourish.SecondWind:
                for (int i = 0; i < 3; i++)
                {
                    float phase = i * Mathf.Tau / 3 + t * 2.6f;
                    float radius = Mathf.Lerp(19, 6, t);
                    for (int segment = 0; segment < 3; segment++)
                    {
                        float angle = phase + segment * 0.25f;
                        Line(Vector2.FromAngle(angle) * radius, Vector2.FromAngle(angle + 0.25f) * radius);
                    }
                }
                break;
            case SkillFlourish.Sting:
                float reach = Mathf.Lerp(8, 20, t);
                Line(new Vector2(-reach, reach * 0.55f), new Vector2(reach, -reach * 0.55f));
                Line(new Vector2(-reach * 0.7f, -reach * 0.45f), new Vector2(reach * 0.7f, reach * 0.45f));
                break;
        }
    }

    internal static void TraceSkillRadius(Vector2[] outline, Vector2 centre, float radius, BattleRelief? relief)
    {
        int segments = outline.Length - 1;
        for (int i = 0; i < segments; i++)
        {
            Vector2 point = centre + Vector2.FromAngle(i * (Mathf.Tau / segments)) * radius;
            outline[i] = relief?.ProjectBattleFoot(point) ?? point;
        }
        outline[segments] = outline[0];
    }

    /// <summary>Starts a one-shot effect from the sheet, if there is room and the sheet has it.</summary>
    private void Play(string name, Vector2 at, bool ground = false)
    {
        if (Art is null || _effects.Count >= MaxEffects || Art.FrameCount(name) == 0)
        {
            return;
        }

        _effects.Add(new Effect { Name = name, P = at.Round(), Flip = _random.Next(2) == 0, Ground = ground });
    }

    private void Burst(Vector2 at, int count, bool blood)
    {
        for (int i = 0; i < count && _particles.Count < MaxParticles; i++)
        {
            float angle = (float)(_random.NextDouble() * Math.Tau);
            float speed = blood ? 18f + 42f * (float)_random.NextDouble() : 6f + 14f * (float)_random.NextDouble();
            var velocity = new Vector2(MathF.Cos(angle) * speed, MathF.Sin(angle) * speed * 0.6f - (blood ? 20f : 8f));
            float life = blood ? 0.35f + 0.35f * (float)_random.NextDouble() : 0.45f + 0.4f * (float)_random.NextDouble();
            _particles.Add(new Particle
            {
                P = at,
                V = velocity,
                Life = life,
                MaxLife = life,
                Size = blood ? (_random.Next(3) == 0 ? 2f : 1f) : 2f,
                C = blood ? BloodDark.Lerp(BloodBright, (float)_random.NextDouble()) : new Color(Dust, 0.55f),
                Gravity = blood ? 190f : 0f,
                Grows = !blood,
            });
        }
    }

    /// <summary>
    /// Chips thrown up by a blow (earth, wood splinters, stone): they fly, fall under gravity, land and lie a moment,
    /// one or two pixels each in a ramp of their material.
    /// </summary>
    private void Debris(Vector2 at, int count, Color material, float force)
    {
        for (int i = 0; i < count && _particles.Count < MaxParticles; i++)
        {
            float angle = -MathF.PI / 2 + Jitter() * 1.2f;
            float speed = force * (0.4f + 0.6f * (float)_random.NextDouble());
            float life = 0.6f + 0.5f * (float)_random.NextDouble();
            float shade = (float)_random.NextDouble();
            _particles.Add(new Particle
            {
                P = at + new Vector2(Jitter() * 3f, -2),
                V = new Vector2(MathF.Cos(angle) * speed * 0.8f, MathF.Sin(angle) * speed),
                Life = life,
                MaxLife = life,
                Size = _random.Next(3) == 0 ? 2f : 1f,
                C = material.Darkened(shade * 0.35f),
                Gravity = 240f,
                Grows = false,
            });
        }
    }

    private void Puff(Vector2 at, int count)
    {
        for (int i = 0; i < count && _particles.Count < MaxParticles; i++)
        {
            float life = 0.35f + 0.3f * (float)_random.NextDouble();
            _particles.Add(new Particle
            {
                P = at + new Vector2(0, -1),
                V = new Vector2(Jitter() * 6f, -5f - 4f * (float)_random.NextDouble()),
                Life = life,
                MaxLife = life,
                Size = 1.5f,
                C = new Color(Dust, 0.4f),
                Gravity = 0f,
                Grows = true,
            });
        }
    }

    private float Jitter() => (float)(_random.NextDouble() * 2.0 - 1.0);

    private static Vector2 Pixels(Sim.Numerics.FixVec2 tiles) =>
        new((float)tiles.X.ToDouble() * BattleScene.PixelsPerTile, (float)tiles.Y.ToDouble() * BattleScene.PixelsPerTile);
}
