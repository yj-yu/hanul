using System.Globalization;
using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

/// <summary>
/// Local single-player battle: runs the deterministic simulation at 20 Hz inside the client, feeds the
/// player's input to general 0, lets a scripted opponent advance, and draws everything as pixel blocks.
/// Placeholder art on purpose; the sprite pipeline replaces the rectangles without touching the sim.
/// </summary>
public partial class BattleScene : Node2D
{
    public const int PixelsPerTile = 16;
    private const double TickSeconds = 1.0 / SimClock.BattleTicksPerSecond;
    private const int LocalSide = 0;
    private const int LocalGeneralId = 0;

    private static readonly Color FieldColor = new("#4f5d3a");
    private static readonly Color FieldLine = new("#3d4a2d");
    private static readonly Color DeadColor = new("#5a4a3a");
    private static readonly Color Outline = new("#1e1e1e");
    private static readonly Color SelectionColor = new("#f2f0e6");
    private static readonly Color ArrowColor = new("#efe6d0");
    private static readonly Color StaminaColor = new("#d9a441");
    private static readonly Color HpColor = new("#b6442c");

    private readonly Dictionary<int, Color> _sideBase = new();
    private readonly Dictionary<int, Color> _sideAccent = new();
    private readonly Dictionary<int, ContentId> _sideCulture = new();
    private readonly HashSet<int> _selectedSquads = new();
    private readonly List<(float Y, int Kind, int Index)> _drawOrder = new(2048);
    private readonly Dictionary<int, Vector2> _generalLastDrawn = new();
    private UnitSprites? _sprites;

    private ContentDatabase? _content;
    private Simulation<BattleWorld>? _simulation;
    private BattleAi? _opponent;
    private BattleAi? _autoPilot;
    private string? _screenshotPath;
    private int _screenshotTick = 600;
    private Camera2D? _camera;
    private Label? _hud;
    private Label? _help;
    private double _accumulator;
    private int _sequence;
    private string _lastOrder = string.Empty;

    private BattleWorld World => _simulation!.World;

    public override void _Ready()
    {
        ulong seed = (ulong)Time.GetTicksMsec();
        bool autoplay = false;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            // Debug switches after "--": e.g. godot --path client -- --autoplay --seed=42 --screenshot=/tmp/shot.png
            if (arg == "--autoplay")
            {
                autoplay = true;
            }
            else if (arg.StartsWith("--seed=", StringComparison.Ordinal))
            {
                seed = ulong.Parse(arg["--seed=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--screenshot=", StringComparison.Ordinal))
            {
                _screenshotPath = arg["--screenshot=".Length..];
            }
            else if (arg.StartsWith("--screenshot-tick=", StringComparison.Ordinal))
            {
                _screenshotTick = int.Parse(arg["--screenshot-tick=".Length..], CultureInfo.InvariantCulture);
            }
        }

        _content = ContentDatabase.LoadDirectory(ContentPaths.Resolve());
        BattleSetup setup = BattleSetup.Skirmish(
            _content,
            seed,
            ContentId.Parse("core:culture/hanmoe"),
            ContentId.Parse("core:culture/cheonwon"));
        _simulation = new Simulation<BattleWorld>(BattleWorld.Create(setup));

        foreach (ArmySetup army in setup.Armies)
        {
            Culture culture = _content.GetCulture(army.Culture);
            _sideBase[army.Side] = new Color(culture.Palette.Base);
            _sideAccent[army.Side] = new Color(culture.Palette.Accent1);
            _sideCulture[army.Side] = army.Culture;
        }

        _sprites = UnitSprites.Load();

        _opponent = new BattleAi(1, playerId: 1, setup.Seed ^ 0xB2);
        if (autoplay)
        {
            _autoPilot = new BattleAi(LocalSide, playerId: LocalSide, setup.Seed ^ 0xA1);
        }

        _camera = new Camera2D { Zoom = new Vector2(1, 1), PositionSmoothingEnabled = true, PositionSmoothingSpeed = 8 };
        AddChild(_camera);
        _camera.MakeCurrent();

        var hudLayer = new CanvasLayer();
        AddChild(hudLayer);
        _hud = new Label { Position = new Vector2(4, 3) };
        _help = new Label
        {
            Position = new Vector2(4, 334),
            Text = "WASD 이동 · 마우스 조준 · 좌클릭 공격 · 우클릭 막기 · Shift 돌진\n1-4 부대 선택 · Tab 전체 · G 이동 · F 공격 · H 정지 · R 후퇴 · Z/X/C/V 진형",
        };
        PixelFont.Apply(_hud);
        PixelFont.Apply(_help, small: true);
        hudLayer.AddChild(_hud);
        hudLayer.AddChild(_help);
    }

    public override void _Process(double delta)
    {
        if (_simulation is null)
        {
            return;
        }

        _accumulator += System.Math.Min(delta, 0.25);
        while (_accumulator >= TickSeconds)
        {
            if (_autoPilot is null)
            {
                SubmitGeneralInput();
            }
            else
            {
                foreach (SimCommand command in _autoPilot.Think(World))
                {
                    Submit(command);
                }
            }

            foreach (SimCommand command in _opponent!.Think(World))
            {
                Submit(command);
            }

            _simulation.Step();
            _accumulator -= TickSeconds;
        }

        General general = World.Generals[LocalGeneralId];
        _camera!.Position = ToPixels(general.Position);
        UpdateHud();
        QueueRedraw();

        if (_screenshotPath is not null && World.Tick >= _screenshotTick)
        {
            // The viewport texture holds the previous frame, which is what we want to inspect.
            Error saved = GetViewport().GetTexture().GetImage().SavePng(_screenshotPath);
            GD.Print($"screenshot {_screenshotPath} {saved} tick={World.Tick} hash={_simulation.LastHash:x16}");
            GetTree().Quit();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_simulation is null || _autoPilot is not null || @event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.Key1:
            case Key.Key2:
            case Key.Key3:
            case Key.Key4:
            case Key.Key5:
            case Key.Key6:
            case Key.Key7:
            case Key.Key8:
            case Key.Key9:
                SelectOwnSquad((int)(key.Keycode - Key.Key1));
                break;
            case Key.Tab:
                _selectedSquads.Clear();
                foreach (Squad squad in World.Squads)
                {
                    if (squad.Side == LocalSide)
                    {
                        _selectedSquads.Add(squad.Id);
                    }
                }

                break;
            case Key.G:
                OrderSelected(SquadOrderKind.MoveTo, ToTiles(GetGlobalMousePosition()));
                break;
            case Key.F:
                OrderSelected(SquadOrderKind.Attack, FixVec2.Zero);
                break;
            case Key.H:
                OrderSelected(SquadOrderKind.Hold, FixVec2.Zero);
                break;
            case Key.R:
                OrderSelected(SquadOrderKind.Retreat, FixVec2.Zero);
                break;
            case Key.Z:
                FormationSelected(FormationKind.Line);
                break;
            case Key.X:
                FormationSelected(FormationKind.Column);
                break;
            case Key.C:
                FormationSelected(FormationKind.Loose);
                break;
            case Key.V:
                FormationSelected(FormationKind.Square);
                break;
            default:
                break;
        }
    }

    public override void _Draw()
    {
        if (_simulation is null)
        {
            return;
        }

        float field = World.FieldSize * PixelsPerTile;
        DrawRect(new Rect2(0, 0, field, field), FieldColor);
        for (int i = 0; i <= World.FieldSize; i += 10)
        {
            float p = i * PixelsPerTile;
            DrawLine(new Vector2(p, 0), new Vector2(p, field), FieldLine);
            DrawLine(new Vector2(0, p), new Vector2(field, p), FieldLine);
        }

        foreach (Squad squad in World.Squads)
        {
            if (squad.Alive == 0)
            {
                continue;
            }

            Vector2 anchor = ToPixels(squad.Anchor);
            Color color = _sideAccent[squad.Side];
            DrawLine(anchor, anchor + new Vector2(0, -14), Outline, 2);
            DrawRect(new Rect2(anchor.X, anchor.Y - 14, 7, 5), color);
            if (_selectedSquads.Contains(squad.Id))
            {
                DrawArc(anchor, 10, 0, Mathf.Tau, 16, SelectionColor, 1);
            }
        }

        DrawUnits();
    }

    /// <summary>Draws soldiers and generals as sprites, back to front, with arrows on top.</summary>
    private void DrawUnits()
    {
        Rect2 view = _camera!.GetViewportRect();
        view.Position = _camera.GetScreenCenterPosition() - view.Size / 2 - new Vector2(32, 32);
        view.Size += new Vector2(64, 64);

        _drawOrder.Clear();
        ReadOnlySpan<Soldier> soldiers = World.Soldiers;
        for (int i = 0; i < soldiers.Length; i++)
        {
            if (soldiers[i].State == SoldierState.Fled)
            {
                continue;
            }

            Vector2 p = ToPixels(soldiers[i].Position);
            if (view.HasPoint(p))
            {
                // Corpses lie under the living.
                _drawOrder.Add((soldiers[i].State == SoldierState.Dead ? p.Y - 100000 : p.Y, 0, i));
            }
        }

        for (int i = 0; i < World.Generals.Count; i++)
        {
            Vector2 p = ToPixels(World.Generals[i].Position);
            if (view.HasPoint(p))
            {
                _drawOrder.Add((World.Generals[i].IsAlive ? p.Y : p.Y - 100000, 1, i));
            }
        }

        _drawOrder.Sort(static (a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Index.CompareTo(b.Index));

        int size = _sprites!.FrameSize;
        foreach ((float _, int kind, int index) in _drawOrder)
        {
            if (kind == 0)
            {
                ref readonly Soldier soldier = ref soldiers[index];
                Squad squad = World.Squads[soldier.SquadId];
                UnitType unit = World.UnitTypeAt(soldier.UnitIndex);
                ImageTexture? sheet = _sprites.ForUnit(unit.Id);
                Vector2 p = ToPixels(soldier.Position);
                bool faceRight = soldier.State == SoldierState.Routing ? soldier.Side != 0 : squad.FacingCos.Sign >= 0;
                int frame = SoldierFrame(in soldier, unit);
                DrawSprite(sheet, p, frame, faceRight, size, soldier.State == SoldierState.Routing ? new Color(1, 1, 1, 0.8f) : Colors.White);
            }
            else
            {
                General general = World.Generals[index];
                ImageTexture? sheet = _sprites.ForGeneral(_sideCulture[general.Side]);
                Vector2 p = ToPixels(general.Position);
                bool faceRight = Fix64.Cos(general.Facing).Sign >= 0;
                int frame = GeneralFrame(general, p);
                DrawSprite(sheet, p, frame, faceRight, size, general.Blocking ? new Color(1.3f, 1.3f, 1.3f) : Colors.White);
                if (general.IsAlive)
                {
                    Color color = _sideAccent[general.Side];
                    float hp = (float)general.Hp / general.Stats.Hp;
                    float stamina = (float)general.Stamina.ToDouble() / general.Stats.MaxStamina;
                    DrawRect(new Rect2(p.X - 8, p.Y - 30, 16, 2), Outline);
                    DrawRect(new Rect2(p.X - 8, p.Y - 30, 16 * hp, 2), HpColor);
                    DrawRect(new Rect2(p.X - 8, p.Y - 27, 16, 2), Outline);
                    DrawRect(new Rect2(p.X - 8, p.Y - 27, 16 * stamina, 2), StaminaColor);
                    DrawRect(new Rect2(p.X - 2, p.Y - 36, 4, 5), color);
                }
            }
        }

        foreach (Projectile projectile in World.Projectiles)
        {
            Vector2 from = ToPixels(projectile.CurrentPosition);
            Vector2 direction = (ToPixels(projectile.Target) - ToPixels(projectile.Origin)).Normalized();
            // Arrows arc: lift them in the middle of the flight.
            float t = 1f - (float)projectile.TicksLeft / System.Math.Max(1, projectile.TotalTicks);
            float lift = 4f * t * (1f - t) * System.Math.Min(24f, (ToPixels(projectile.Target) - ToPixels(projectile.Origin)).Length() / 8f);
            Vector2 lifted = from - new Vector2(0, lift);
            DrawLine(lifted, lifted + direction * 5, ArrowColor);
        }
    }

    private void DrawSprite(ImageTexture? sheet, Vector2 feet, int frame, bool faceRight, int size, Color modulate)
    {
        if (sheet is null)
        {
            DrawRect(new Rect2(feet.X - 3, feet.Y - 8, 6, 10), modulate);
            return;
        }

        Rect2 src = _sprites!.FrameRect(frame);
        var dst = faceRight
            ? new Rect2(feet.X - size / 2f, feet.Y - size + 1, size, size)
            : new Rect2(feet.X + size / 2f, feet.Y - size + 1, -size, size);
        DrawTextureRectRegion(sheet, dst, src, modulate);
    }

    private int SoldierFrame(in Soldier soldier, UnitType unit)
    {
        if (soldier.State == SoldierState.Dead)
        {
            return 7;
        }

        int cooldown = unit.Stats.IsRanged ? BattleWorld.RangedCooldownTicks : BattleWorld.MeleeCooldownTicks;
        if (soldier.TargetId >= 0 && soldier.Cooldown > cooldown - 6)
        {
            return 6;
        }

        if (soldier.TargetId >= 0 && soldier.Cooldown > cooldown - 12)
        {
            return 5;
        }

        if (soldier.MovingTicks > 0 || soldier.State == SoldierState.Routing)
        {
            return 1 + (World.Tick / 4 + soldier.Id) % 4;
        }

        return 0;
    }

    private int GeneralFrame(General general, Vector2 p)
    {
        if (!general.IsAlive)
        {
            return 7;
        }

        bool moved = _generalLastDrawn.TryGetValue(general.Id, out Vector2 last) && last != p;
        _generalLastDrawn[general.Id] = p;
        if (general.AttackCooldown > BattleWorld.SwingCooldownTicks - 5)
        {
            return 6;
        }

        if (general.AttackCooldown > BattleWorld.SwingCooldownTicks - 9)
        {
            return 5;
        }

        return moved ? 1 + (World.Tick / 3) % 4 : 0;
    }

    private void SubmitGeneralInput()
    {
        General general = World.Generals[LocalGeneralId];
        var move = FixVec2.Zero;
        if (Input.IsKeyPressed(Key.W))
        {
            move -= FixVec2.UnitY;
        }

        if (Input.IsKeyPressed(Key.S))
        {
            move += FixVec2.UnitY;
        }

        if (Input.IsKeyPressed(Key.A))
        {
            move -= FixVec2.UnitX;
        }

        if (Input.IsKeyPressed(Key.D))
        {
            move += FixVec2.UnitX;
        }

        FixVec2 aim = ToTiles(GetGlobalMousePosition()) - general.Position;
        var buttons = GeneralButtons.None;
        if (Input.IsMouseButtonPressed(MouseButton.Left) || Input.IsKeyPressed(Key.Space))
        {
            buttons |= GeneralButtons.Attack;
        }

        if (Input.IsMouseButtonPressed(MouseButton.Right))
        {
            buttons |= GeneralButtons.Block;
        }

        if (Input.IsKeyPressed(Key.Shift))
        {
            buttons |= GeneralButtons.Dash;
        }

        Submit(new GeneralInputCommand
        {
            Tick = World.Tick,
            PlayerId = LocalSide,
            Sequence = _sequence++,
            GeneralId = LocalGeneralId,
            Move = move,
            Aim = aim,
            Buttons = buttons,
        });
    }

    private void SelectOwnSquad(int index)
    {
        int seen = 0;
        foreach (Squad squad in World.Squads)
        {
            if (squad.Side != LocalSide)
            {
                continue;
            }

            if (seen == index)
            {
                if (!Input.IsKeyPressed(Key.Ctrl))
                {
                    _selectedSquads.Clear();
                }

                _selectedSquads.Add(squad.Id);
                return;
            }

            seen++;
        }
    }

    private void OrderSelected(SquadOrderKind order, FixVec2 target)
    {
        foreach (int squadId in _selectedSquads.OrderBy(id => id))
        {
            Submit(new SquadOrderCommand
            {
                Tick = World.Tick,
                PlayerId = LocalSide,
                Sequence = _sequence++,
                SquadId = squadId,
                Order = order,
                TargetPosition = target,
            });
        }

        _lastOrder = _selectedSquads.Count == 0 ? "no squad selected" : $"{order} → {_selectedSquads.Count} squad(s)";
    }

    private void FormationSelected(FormationKind formation)
    {
        foreach (int squadId in _selectedSquads.OrderBy(id => id))
        {
            Submit(new SquadFormationCommand
            {
                Tick = World.Tick,
                PlayerId = LocalSide,
                Sequence = _sequence++,
                SquadId = squadId,
                Formation = formation,
            });
        }

        _lastOrder = $"{formation} → {_selectedSquads.Count} squad(s)";
    }

    private void Submit(SimCommand command) => _simulation!.Submit(command);

    private void UpdateHud()
    {
        General general = World.Generals[LocalGeneralId];
        string outcome = World.IsOver ? (World.Winner == LocalSide ? "VICTORY" : World.Winner == 2 ? "DRAW" : "DEFEAT") : string.Empty;
        var lines = new List<string>
        {
            $"t={World.Tick / SimClock.BattleTicksPerSecond}s  us {World.AliveCount(0)}  them {World.AliveCount(1)}  hash {_simulation!.LastHash:x8}  {outcome}",
            $"general hp {general.Hp}/{general.Stats.Hp}  stamina {general.Stamina.FloorToInt()}  kills {general.Kills}  {(general.Blocking ? "BLOCK" : string.Empty)}",
        };

        int index = 1;
        foreach (Squad squad in World.Squads)
        {
            if (squad.Side != LocalSide)
            {
                continue;
            }

            string marker = _selectedSquads.Contains(squad.Id) ? ">" : " ";
            UnitType unit = World.UnitTypeOf(squad);
            lines.Add($"{marker}{index} {unit.Names.En,-26} {squad.Alive,3}/{squad.SoldierCount,-3} morale {squad.Morale.FloorToInt(),3} {squad.State} {squad.Order} {squad.Formation}");
            index++;
        }

        if (_lastOrder.Length > 0)
        {
            lines.Add(_lastOrder);
        }

        _hud!.Text = string.Join('\n', lines);
    }

    private static Vector2 ToPixels(FixVec2 tiles) =>
        new((float)tiles.X.ToDouble() * PixelsPerTile, (float)tiles.Y.ToDouble() * PixelsPerTile);

    private static FixVec2 ToTiles(Vector2 pixels) =>
        new(Fix64.FromDouble(pixels.X / PixelsPerTile), Fix64.FromDouble(pixels.Y / PixelsPerTile));
}
