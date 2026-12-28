using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public sealed partial class BattleFx
{
    private const int ContactCellTiles = 5;
    private const int ContactWindowTicks = 4;
    private const int ContactCellLimit = 64;
    private const int ContactBurstsPerWindow = 5;
    private const int ContactBurstLimit = 15;
    private const int CavalryWakeLimit = 10;
    private const int FordWakeLimit = 8;
    private const int ContactKickGapTicks = 20;
    private const float ContactLife = 0.62f;
    private static readonly Fix64 ContactReachSquared = Fix64.FromInt(9);
    private static readonly Color WaterWake = new("#b3d9d0");

    private readonly Dictionary<(int X, int Y), ContactCell> _contactCells = new(ContactCellLimit);
    private readonly List<ContactBurst> _contactBursts = new(ContactBurstLimit);
    private readonly List<ContactBurst> _cavalryWakes = new(CavalryWakeLimit);
    private readonly List<ContactBurst> _fordWakes = new(FordWakeLimit);
    private readonly Vector4[] _surfaceWakes = new Vector4[FordWakeLimit];
    private int _lastWakeCount;

    // Borrow the same visibility-checked footfalls as the spray pass. No second scan of the army.
    internal void SetFordWakes(ShaderMaterial surface)
    {
        if (_lastWakeCount != _fordWakes.Count)
        {
            _lastWakeCount = _fordWakes.Count;
            surface.SetShaderParameter("wake_count", _lastWakeCount);
        }
        if (_lastWakeCount == 0)
        {
            return;
        }

        for (int i = 0; i < _lastWakeCount; i++)
        {
            ContactBurst wake = _fordWakes[i];
            _surfaceWakes[i] = new Vector4(wake.At.X, wake.At.Y, wake.Age / ContactLife, wake.Strength);
        }
        surface.SetShaderParameter("ford_wakes", _surfaceWakes);
    }
    private bool _fieldHasFords;
    private CavalrySample[] _wakeSamples = [];
    private Rect2 _contactView;
    private int _contactWindow = -1;
    private int _lastContactKick = -ContactKickGapTicks;

    private readonly record struct ContactCell(int Hits, Vector2 Sum);
    private readonly record struct CavalrySample(int Count, Vector2 Feet, Vector2 Movement);
    private readonly record struct ContactBurst(Vector2 At, Color Tint, float Strength, bool Splash, float Age = 0f);

    private void ResetContactBursts(BattleWorld world)
    {
        _contactCells.Clear();
        _contactBursts.Clear();
        _cavalryWakes.Clear();
        _fordWakes.Clear();
        _lastWakeCount = 0;
        _fieldHasFords = world.Field.Cells.Contains((byte)Ground.Ford);
        _wakeSamples = new CavalrySample[world.Squads.Count];

        _lastContactKick = -ContactKickGapTicks;
        _contactWindow = -1;
        _contactView = default;
    }

    private void MarkContact(BattleWorld world, in Soldier struck, in Soldier nearbyEnemy, Vector2 at, int localSide)
    {
        if (!_contactView.HasPoint(at) || nearbyEnemy.Side == struck.Side
            || FixVec2.DistanceSquared(struck.Position, nearbyEnemy.Position) > ContactReachSquared
            || (localSide >= 0 && ((struck.Side != localSide && world.Squads[struck.SquadId].Hidden)
                || (nearbyEnemy.Side != localSide && world.Squads[nearbyEnemy.SquadId].Hidden))))
        {
            return;
        }

        var key = (struck.Position.X.FloorToInt() / ContactCellTiles, struck.Position.Y.FloorToInt() / ContactCellTiles);
        if (!_contactCells.TryGetValue(key, out ContactCell cell) && _contactCells.Count >= ContactCellLimit)
        {
            return;
        }

        _contactCells[key] = new ContactCell(cell.Hits + 1, cell.Sum + at);
    }

    private void FlushContacts(BattleWorld world, int localSide, bool useCavalryWakes)
    {
        int window = world.Tick / ContactWindowTicks;
        if (window == _contactWindow)
        {
            return;
        }

        _contactWindow = window;
        // Each piece of frontage gets one puff even if dozens of men are hit in the same beat.
        for (int n = 0; n < ContactBurstsPerWindow && _contactBursts.Count < ContactBurstLimit; n++)
        {
            int peak = 2;
            (int X, int Y) best = default;
            foreach ((var key, ContactCell cell) in _contactCells)
            {
                if (cell.Hits > peak)
                {
                    peak = cell.Hits;
                    best = key;
                }
            }

            if (peak < 3)
            {
                break;
            }

            Vector2 at = (_contactCells[best].Sum / peak).Round();
            _contactCells.Remove(best);
            if (!_contactView.HasPoint(at))
            {
                continue;
            }

            _contactBursts.Add(BurstAt(world, at, Mathf.Clamp(peak / 8f, 0.45f, 1.35f)));
            if (peak >= 8 && world.Tick - _lastContactKick >= ContactKickGapTicks
                && at.DistanceSquaredTo(_contactView.GetCenter()) < 96f * 96f)
            {
                Kick(1.05f);
                _lastContactKick = world.Tick;
            }
        }

        _contactCells.Clear();
        if (useCavalryWakes)
        {
            TrackCavalryWakes(world, localSide);
        }
    }

    private void MarkCavalryWake(BattleWorld world, in Soldier rider, Vector2 at, Vector2 movement, int localSide)
    {
        if (!_contactView.HasPoint(at) || (localSide >= 0 && rider.Side != localSide && world.Squads[rider.SquadId].Hidden))
        {
            return;
        }

        ref CavalrySample sample = ref _wakeSamples[rider.SquadId];
        sample = new CavalrySample(sample.Count + 1, sample.Feet + at, sample.Movement + movement);
    }

    private void TrackCavalryWakes(BattleWorld world, int localSide)
    {
        foreach (Squad squad in world.Squads)
        {
            CavalrySample sample = _wakeSamples[squad.Id];
            _wakeSamples[squad.Id] = default;
            if (sample.Count < 5 || _cavalryWakes.Count >= CavalryWakeLimit || sample.Movement.LengthSquared() < 4f
                || (localSide >= 0 && squad.Side != localSide && squad.Hidden))
            {
                continue;
            }

            Vector2 at = sample.Feet / sample.Count - sample.Movement.Normalized() * 14f;
            if (_contactView.HasPoint(at))
            {
                float strength = 0.6f + Math.Min(sample.Count, 35) * 0.012f;
                _cavalryWakes.Add(BurstAt(world, at, strength));
            }
        }
    }

    private bool TryFordWake(BattleWorld world, in Soldier soldier, Vector2 feet, int localSide, bool mounted)
    {
        if (!_fieldHasFords || !_contactView.HasPoint(feet) || world.Field.At(soldier.Position) != Ground.Ford)
        {
            return false;
        }

        if (_fordWakes.Count < FordWakeLimit && (localSide < 0 || soldier.Side == localSide || !world.Squads[soldier.SquadId].Hidden))
        {
            MarkWaterStep(feet, mounted ? 0.84f : 0.58f);
        }
        return true;
    }

    private void MarkWaterStep(Vector2 feet, float strength)
    {
        if (_fordWakes.Count >= FordWakeLimit) return;
        foreach (ContactBurst wake in _fordWakes)
        {
            if (wake.At.DistanceSquaredTo(feet) < 100f) return;
        }
        _fordWakes.Add(new ContactBurst(feet.Round(), WaterWake, strength, Splash: true));
    }

    private static ContactBurst BurstAt(BattleWorld world, Vector2 at, float strength)
    {
        const int tile = BattleScene.PixelsPerTile;
        Ground ground = world.Field.At((int)(at.X / tile), (int)(at.Y / tile));
        bool splash = ground is Ground.Water or Ground.Ford;
        Color palette = splash ? new Color("#9fcac5")
            : world.Weather == BattleWeather.Snow ? new Color("#d5dce4")
            : ground == Ground.Marsh || world.Weather == BattleWeather.Rain ? new Color("#82715d")
            : ground is Ground.Hill or Ground.Cliff ? new Color("#aca595")
            : world.Field.Terrain is Terrain.Steppe or Terrain.Desert ? new Color("#c9ae7e")
            : new Color("#b6a080");
        return new ContactBurst(at.Round(), palette, strength, splash);
    }

    private void UpdateContactBursts(float dt)
    {
        if (GameOptions.LowGraphics)
        {
            _contactBursts.Clear();
            _cavalryWakes.Clear();
            _fordWakes.Clear();
            _contactCells.Clear();
            Array.Clear(_wakeSamples);
            return;
        }

        AgeBursts(_contactBursts, dt);
        AgeBursts(_cavalryWakes, dt);
        AgeBursts(_fordWakes, dt);
    }

    private static void AgeBursts(List<ContactBurst> bursts, float dt)
    {
        for (int i = bursts.Count - 1; i >= 0; i--)
        {
            ContactBurst burst = bursts[i];
            float age = burst.Age + dt;
            if (age >= ContactLife)
            {
                bursts.RemoveAt(i);
            }
            else
            {
                bursts[i] = burst with { Age = age };
            }
        }
    }

    private void DrawContactBursts(CanvasItem canvas, Rect2 view, BattleRelief? walls, float cameraYaw)
    {
        _contactView = view;
        DrawBursts(canvas, view, _fordWakes, 0.76f, walls, cameraYaw, ripple: true);
        DrawBursts(canvas, view, _cavalryWakes, 0.64f, walls, cameraYaw);
        DrawBursts(canvas, view, _contactBursts, 1f, walls, cameraYaw);
    }

    private void DrawBursts(CanvasItem canvas, Rect2 view, List<ContactBurst> bursts, float opacity,
        BattleRelief? walls, float cameraYaw, bool ripple = false)
    {
        foreach (ContactBurst burst in bursts)
        {
            if (!view.HasPoint(burst.At))
            {
                continue;
            }

            float progress = burst.Age / ContactLife;
            float fade = (1f - progress) * (0.55f + burst.Strength * 0.21f) * opacity;
            if (ripple)
            {
                Vector2 foot = walls?.ProjectBattleFoot(burst.At) ?? burst.At;
                canvas.DrawSetTransform(foot, cameraYaw, new Vector2(1f, 0.44f));
                float radius = (3.2f + progress * 10.5f) * burst.Strength;
                canvas.DrawArc(Vector2.Zero, radius, 0.25f, Mathf.Pi - 0.28f, 8, new Color(burst.Tint, fade), 1.05f, antialiased: true);
                canvas.DrawArc(Vector2.Zero, radius, Mathf.Pi + 0.48f, Mathf.Tau - 0.73f, 6,
                    new Color(burst.Tint, fade * 0.47f), 1.05f, antialiased: true);
                canvas.DrawSetTransform(Vector2.Zero);
            }
            Vector2 at = GroundEffectAnchor(canvas, burst.At, walls, cameraYaw);
            if (!burst.Splash && Art is { } art)
            {
                int frame = art.FrameAt("dust", progress * art.Duration("dust"), loop: false);
                float spread = 3f + progress * 12f * burst.Strength;
                art.DrawStanding(canvas, "dust", frame, at + new Vector2(-spread, 4f),
                    new Color(burst.Tint, fade), 1.35f + burst.Strength * 1.1f);
                art.DrawStanding(canvas, "dust", frame, at + new Vector2(spread + 7f, 1f),
                    new Color(burst.Tint, fade * 0.66f), 0.8f + burst.Strength * 0.6f, flip: true);
            }

            if (burst.Splash)
            {
                int spreadCount = ripple ? 2 : 3;
                for (int i = -spreadCount; i <= spreadCount; i++)
                {
                    float spread = i * (2f + progress * 9f) * burst.Strength;
                    float rise = Mathf.Sin(progress * Mathf.Pi) * (6f + (3 - Mathf.Abs(i)) * 1.8f);
                    Vector2 pixel = (at + new Vector2(spread, -rise + Mathf.Abs(i) % 2)).Round();
                    canvas.DrawRect(new Rect2(pixel, new Vector2(2f, 1f)), new Color(burst.Tint, fade));
                }
            }
        }
    }

    private static Vector2 GroundEffectAnchor(CanvasItem canvas, Vector2 point, BattleRelief? walls, float cameraYaw)
    {
        Vector2 foot = walls?.ProjectBattleFoot(point) ?? point;
        if (cameraYaw == 0f)
        {
            return foot;
        }

        // The world rotates below the effects. Keep their rise vertical in the player's view.
        canvas.DrawSetTransform(foot, cameraYaw);
        return Vector2.Zero;
    }
}
