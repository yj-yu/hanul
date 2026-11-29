using System.Globalization;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Session;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

/// <summary>
/// The battlefield: draws the session's world with generated sprites, samples the player's general input
/// once per tick, and turns hotkeys into squad commands. Works the same over a local simulation and an
/// online lockstep session; see <see cref="IBattleSession"/>.
/// </summary>
public partial class BattleScene : Node2D
{
    public const int PixelsPerTile = 16;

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
    private GroundArt? _ground;
    private BattleGround? _groundLayer;
    private List<GroundArt.Decoration>? _decor;
    private string _terrain = "plain";
    private Vector2? _lookAt;

    private ContentDatabase? _content;
    private IBattleSession? _session;
    private bool _sidesKnown;
    private string? _screenshotPath;
    private int _screenshotTick = 600;
    private Camera2D? _camera;
    private Label? _hud;
    private CanvasLayer? _hudLayer;
    private bool _portraitShown;
    private BattleResultPanel? _result;
    private bool _resultShown;
    private int _lastAlive = -1;
    private int _lastRouting;
    private int _resultFrames;
    private ulong _seed;
    private bool _autoplay;
    private bool _autoReturn;
    private string _leftCulture = "core:culture/hanmoe";
    private string _rightCulture = "core:culture/cheonwon";
    private Label? _help;
    private string _lastOrder = string.Empty;

    private BattleWorld World => _session!.World;

    private int LocalSide => _session!.LocalSide;

    private int LocalGeneralId => _session!.LocalGeneralId;

    public override void _Ready()
    {
        GameAudio.Attach(this);
        ulong seed = (ulong)Time.GetTicksMsec();
        bool autoplay = false;
        string? connect = null;
        string playerName = "player";
        int preferredSide = -1;
        string leftCulture = "core:culture/hanmoe";
        string rightCulture = "core:culture/cheonwon";
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            // Switches after "--": e.g. godot --path client -- --autoplay --seed=42 --screenshot=/tmp/shot.png
            // or godot --path client -- --connect=127.0.0.1:27015 --name=dana --side=0
            // or godot --path client -- --left=core:culture/amanagi --right=core:culture/hanmoe
            if (arg == "--autoplay")
            {
                autoplay = true;
            }
            else if (arg == "--auto-return")
            {
                _autoReturn = true;
            }
            else if (arg.StartsWith("--left=", StringComparison.Ordinal))
            {
                leftCulture = arg["--left=".Length..];
            }
            else if (arg.StartsWith("--right=", StringComparison.Ordinal))
            {
                rightCulture = arg["--right=".Length..];
            }
            else if (arg.StartsWith("--connect=", StringComparison.Ordinal))
            {
                connect = arg["--connect=".Length..];
            }
            else if (arg.StartsWith("--name=", StringComparison.Ordinal))
            {
                playerName = arg["--name=".Length..];
            }
            else if (arg.StartsWith("--side=", StringComparison.Ordinal))
            {
                preferredSide = int.Parse(arg["--side=".Length..], CultureInfo.InvariantCulture);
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
            else if (arg.StartsWith("--terrain=", StringComparison.Ordinal))
            {
                // A region terrain (plain, river, coast, forest, hills, mountain, steppe, desert, jungle) draws the
                // battlefield for a local skirmish; any other word, such as "flat", gives the featureless benchmark field.
                _terrain = arg["--terrain=".Length..];
            }
            else if (arg.StartsWith("--select=", StringComparison.Ordinal))
            {
                // Pre-selects squads by id for screenshots, e.g. --select=0,1 shows their routes.
                foreach (string id in arg["--select=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    _selectedSquads.Add(int.Parse(id, CultureInfo.InvariantCulture));
                }
            }
            else if (arg.StartsWith("--look=", StringComparison.Ordinal))
            {
                // Pins the camera on a field position in tiles for screenshots, e.g. --look=100,100 for the middle.
                string[] parts = arg["--look=".Length..].Split(',');
                _lookAt = new Vector2(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture)) * PixelsPerTile;
            }
        }

        _seed = seed;
        _autoplay = autoplay;
        _leftCulture = leftCulture;
        _rightCulture = rightCulture;
        _content = ContentDatabase.LoadDirectory(ContentPaths.Resolve());
        _sprites = UnitSprites.Load();
        _ground = GroundArt.Load();
        TextureRepeat = TextureRepeatEnum.Enabled;
        _groundLayer = new BattleGround { ShowBehindParent = true };
        AddChild(_groundLayer);

        if (CampaignHandoff.Active)
        {
            // A battle opened from the campaign map: the player's army is laid out on side 0.
            _session = new LocalBattleSession(_content, CampaignHandoff.Setup!, autoplay);
        }
        else if (connect is not null)
        {
            string[] parts = connect.Split(':');
            int port = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 27015;
            _session = new NetBattleSession(_content, parts[0], port, playerName, preferredSide);
        }
        else
        {
            _session = NewLocalSession();
        }

        _camera = new Camera2D { Zoom = new Vector2(1, 1), PositionSmoothingEnabled = true, PositionSmoothingSpeed = 8 };
        AddChild(_camera);
        _camera.MakeCurrent();

        var hudLayer = new CanvasLayer();
        AddChild(hudLayer);
        _hudLayer = hudLayer;
        _hud = new Label { Position = new Vector2(4, 3) };
        _help = new Label
        {
            Position = new Vector2(4, 334),
            Text = "WASD 이동 · 마우스 조준 · 좌클릭 공격 · 우클릭 막기 · Shift 돌진 · Q 집결 · E/R 문화 기술\n1-4 부대 선택 · Tab 전체 · G 이동 · F 공격 · H 정지 · B 후퇴 · Z/X/C/V 진형",
        };
        PixelFont.Apply(_hud);
        PixelFont.Apply(_help, small: true);
        hudLayer.AddChild(_hud);
        hudLayer.AddChild(_help);

        _result = new BattleResultPanel();
        AddChild(_result);
    }

    public override void _ExitTree() => _session?.Dispose();

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        _session.Update(delta, SampleGeneralInput);
        if (!_session.Ready)
        {
            _hud!.Text = _session.Status;
            return;
        }

        if (!_sidesKnown)
        {
            foreach (ArmySetup army in _session.Setup.Armies)
            {
                Culture culture = _content!.GetCulture(army.Culture);
                _sideBase[army.Side] = new Color(culture.Palette.Base);
                _sideAccent[army.Side] = new Color(culture.Palette.Accent1);
                _sideCulture[army.Side] = army.Culture;
            }

            _sidesKnown = true;
        }

        if (_ground is not null && !ReferenceEquals(_groundLayer!.Field, World.Field))
        {
            // A new battle (or the first frame of this one): shade its field and scatter its trees the same way for everyone.
            if (!World.Field.IsFlat)
            {
                _terrain = World.Field.Terrain.ToString().ToLowerInvariant();
            }

            _groundLayer.Present(_ground, _terrain, World.Field);
            _decor = _ground.Scatter(_terrain, World.Seed, World.Field, PixelsPerTile);
        }

        _camera!.Position = _lookAt ?? (LocalGeneralId >= 0
            ? ToPixels(World.Generals[LocalGeneralId].Position)
            : new Vector2(World.FieldSize * PixelsPerTile / 2f, World.FieldSize * PixelsPerTile / 2f));
        UpdateHud();
        PlayBattleSounds();
        if (World.IsOver && !_resultShown)
        {
            ShowResult();
        }

        if (_autoReturn && _resultShown && CampaignHandoff.Active && _resultFrames++ > 30)
        {
            // Headless check of the whole loop: the field reports back and the map resumes.
            CampaignHandoff.Finish(World);
            GetTree().ChangeSceneToFile(Main.CampaignScenePath);
            return;
        }

        QueueRedraw();

        if (_screenshotPath is not null && (World.Tick >= _screenshotTick || (_resultShown && _resultFrames++ > 5)))
        {
            // The viewport texture holds the previous frame, which is what we want to inspect.
            Error saved = GetViewport().GetTexture().GetImage().SavePng(_screenshotPath);
            GD.Print($"screenshot {_screenshotPath} {saved} tick={World.Tick} hash={_session.LastHash:x16}");
            GetTree().Quit();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_resultShown && @event is InputEventKey { Pressed: true, Echo: false } resultKey)
        {
            if (resultKey.Keycode == Key.Escape)
            {
                GetTree().Quit();
            }
            else if (resultKey.Keycode is Key.Enter or Key.KpEnter && CampaignHandoff.Active)
            {
                CampaignHandoff.Finish(World);
                GetTree().ChangeSceneToFile(Main.CampaignScenePath);
            }
            else if (resultKey.Keycode is Key.Enter or Key.KpEnter && _session is LocalBattleSession)
            {
                RestartLocalBattle();
            }

            return;
        }

        if (_session is null || !_session.Ready || !_session.AcceptsInput || @event is not InputEventKey { Pressed: true, Echo: false } key)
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
            case Key.B:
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
        if (_session is null || !_session.Ready || !_sidesKnown)
        {
            return;
        }

        float field = World.FieldSize * PixelsPerTile;
        if (_ground is null)
        {
            // No ground art shipped: the old flat field and its grid.
            DrawRect(new Rect2(0, 0, field, field), FieldColor);
            for (int i = 0; i <= World.FieldSize; i += 10)
            {
                float p = i * PixelsPerTile;
                DrawLine(new Vector2(p, 0), new Vector2(p, field), FieldLine);
                DrawLine(new Vector2(0, p), new Vector2(field, p), FieldLine);
            }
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
                DrawRoute(squad, anchor, color);
            }
        }

        DrawUnits();
    }

    /// <summary>The remaining waypoints of a selected squad's route, so the player sees it heading for the ford.</summary>
    private void DrawRoute(Squad squad, Vector2 anchor, Color color)
    {
        if (squad.PathIndex >= squad.Path.Count)
        {
            return;
        }

        Color faint = new(color, 0.55f);
        Vector2 previous = anchor;
        for (int i = squad.PathIndex; i < squad.Path.Count; i++)
        {
            Vector2 next = ToPixels(squad.Path[i]);
            DrawDashedLine(previous, next, faint, 1, 6);
            DrawCircle(next, 2, faint);
            previous = next;
        }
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

        if (_decor is not null)
        {
            for (int i = 0; i < _decor.Count; i++)
            {
                if (view.HasPoint(_decor[i].Feet))
                {
                    _drawOrder.Add((_decor[i].Feet.Y, 2, i));
                }
            }
        }

        _drawOrder.Sort(static (a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Index.CompareTo(b.Index));

        int size = _sprites!.FrameSize;
        foreach ((float _, int kind, int index) in _drawOrder)
        {
            if (kind == 2)
            {
                GroundArt.Decoration piece = _decor![index];
                DrawTextureRectRegion(_ground!.Decor, piece.Destination, piece.Source);
                continue;
            }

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
                    if (general.RallyCooldown > BattleWorld.RallyCooldownTicks - 12)
                    {
                        // The 「집결」 shout: a ring that races out to the eight-tile earshot and fades.
                        float t = (BattleWorld.RallyCooldownTicks - general.RallyCooldown) / 12f;
                        DrawArc(p + new Vector2(0, -12), 6 + 8 * 16 * t, 0, Mathf.Tau, 32, new Color(color, 1 - t), 1);
                    }

                    for (int k = 0; k < general.Stats.Skills.Count && k < General.MaxSkills; k++)
                    {
                        // A culture skill: the same ring, out to the skill's own reach, in the skill's colour.
                        GeneralSkill skill = general.Stats.Skills[k];
                        int total = skill.Cooldown * SimClock.BattleTicksPerSecond;
                        int cooldown = general.SkillCooldowns[k];
                        if (cooldown > total - 12)
                        {
                            float t = (total - cooldown) / 12f;
                            Color ring = skill.Kind switch
                            {
                                GeneralSkillKind.Sweep => new Color(1f, 0.35f, 0.25f),
                                GeneralSkillKind.Terror => new Color(0.6f, 0.2f, 0.7f),
                                GeneralSkillKind.Fog => new Color(0.75f, 0.8f, 0.9f),
                                _ => new Color(1f, 0.85f, 0.35f),
                            };
                            DrawArc(p + new Vector2(0, -12), 6 + (float)skill.Radius.ToDouble() * 16 * t, 0, Mathf.Tau, 48, new Color(ring, 1 - t), 2);
                        }
                    }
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

    private GeneralInputCommand SampleGeneralInput()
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

        if (Input.IsKeyPressed(Key.Q))
        {
            buttons |= GeneralButtons.Rally;
        }

        if (Input.IsKeyPressed(Key.E))
        {
            buttons |= GeneralButtons.Skill1;
        }

        if (Input.IsKeyPressed(Key.R))
        {
            buttons |= GeneralButtons.Skill2;
        }

        return new GeneralInputCommand
        {
            Tick = 0,
            PlayerId = 0,
            Sequence = 0,
            GeneralId = LocalGeneralId,
            Move = move,
            Aim = aim,
            Buttons = buttons,
        };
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

    /// <summary>Sword hits for the soldiers who fell since the last frame, a rustle when a squad breaks.</summary>
    private void PlayBattleSounds()
    {
        int alive = 0;
        int routing = 0;
        foreach (Squad squad in World.Squads)
        {
            alive += squad.Alive;
            if (squad.State == SquadState.Routing)
            {
                routing++;
            }
        }

        if (_lastAlive >= 0)
        {
            int fallen = _lastAlive - alive;
            if (fallen > 0)
            {
                GameAudio.PlayOneOf("knifeSlice", 2, Math.Min(0f, -12f + fallen * 2f), 90, 0.15f);
                if (fallen >= 6)
                {
                    GameAudio.Play("chop", -4f, 250, 0.1f);
                }
            }

            if (routing > _lastRouting)
            {
                GameAudio.PlayOneOf("cloth", 2, -4f, 300, 0.1f);
            }
        }

        _lastAlive = alive;
        _lastRouting = routing;
    }

    private void OrderSelected(SquadOrderKind order, FixVec2 target)
    {
        GameAudio.PlayOneOf("drawKnife", 3, -8f, 150, 0.1f);
        foreach (int squadId in _selectedSquads.OrderBy(id => id))
        {
            Submit(new SquadOrderCommand
            {
                Tick = 0,
                PlayerId = 0,
                Sequence = 0,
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
                Tick = 0,
                PlayerId = 0,
                Sequence = 0,
                SquadId = squadId,
                Formation = formation,
            });
        }

        _lastOrder = $"{formation} → {_selectedSquads.Count} squad(s)";
    }

    private void Submit(SimCommand command) => _session!.Submit(command);

    private LocalBattleSession NewLocalSession()
    {
        Terrain? terrain = Enum.TryParse(_terrain, ignoreCase: true, out Terrain named) ? named : null;
        BattleSetup setup = BattleSetup.Skirmish(_content!, _seed, ContentId.Parse(_leftCulture), ContentId.Parse(_rightCulture), terrain: terrain);
        return new LocalBattleSession(_content!, setup, _autoplay);
    }

    /// <summary>Same cultures, next seed: the quickest way to play again after the result card.</summary>
    private void RestartLocalBattle()
    {
        _session?.Dispose();
        _seed += 1;
        _session = NewLocalSession();
        _selectedSquads.Clear();
        _generalLastDrawn.Clear();
        _lastOrder = string.Empty;
        _resultShown = false;
        _resultFrames = 0;
        _result!.Visible = false;
        _help!.Visible = true;
    }

    private void ShowResult()
    {
        _resultShown = true;
        GameAudio.Play(World.Winner == 2 ? "jingles_NES05" : LocalSide < 0 || World.Winner == LocalSide ? "jingles_NES00" : "jingles_NES13", -2f);
        string footer = CampaignHandoff.Active
            ? "Enter 결과를 들고 작전 지도로 돌아가기 · Esc 종료"
            : _session is LocalBattleSession
                ? "Enter 같은 상대와 다시 싸우기(새 시드) · Esc 종료"
                : "서버가 잠시 뒤 전투를 닫습니다 · Esc 종료";
        _result!.Present(World, _content!, _sideCulture, LocalSide, footer);
        _help!.Visible = false;
    }

    /// <summary>Puts the local general's portrait in the top-left corner once the side's culture is known.</summary>
    private void ShowPortrait()
    {
        if (_portraitShown || LocalSide < 0 || !_sideCulture.TryGetValue(LocalSide, out ContentId culture))
        {
            return;
        }

        _portraitShown = true;
        Color accent = _sideAccent.TryGetValue(LocalSide, out Color c) ? c : Colors.White;
        _hudLayer!.AddChild(PortraitArt.Framed(PortraitArt.General(culture, 64), 64, accent, new Vector2(4, 3)));
        _hud!.Position = new Vector2(76, 3);
    }

    private void UpdateHud()
    {
        ShowPortrait();
        string outcome = World.IsOver ? (World.Winner == LocalSide ? "VICTORY" : World.Winner == 2 ? "DRAW" : "DEFEAT") : string.Empty;
        int us = LocalSide >= 0 ? LocalSide : 0;
        var lines = new List<string>
        {
            $"t={World.Tick / SimClock.BattleTicksPerSecond}s  us {World.AliveCount(us)}  them {World.AliveCount(1 - us)}  hash {_session!.LastHash:x8}  {outcome}",
            _session.Status,
        };
        if (LocalGeneralId >= 0)
        {
            General general = World.Generals[LocalGeneralId];
            string rally = general.RallyCooldown == 0 ? "집결 준비" : $"집결 {(general.RallyCooldown + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond}s";
            string skills = string.Empty;
            for (int k = 0; k < general.Stats.Skills.Count && k < General.MaxSkills; k++)
            {
                GeneralSkill skill = general.Stats.Skills[k];
                int cooldown = general.SkillCooldowns[k];
                string ready = cooldown == 0 ? "준비" : $"{(cooldown + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond}s";
                skills += $"  {(k == 0 ? "E" : "R")} {skill.Names.Ko} {ready}";
            }

            lines.Add($"general hp {general.Hp}/{general.Stats.Hp}  stamina {general.Stamina.FloorToInt()}  kills {general.Kills}  {rally}{skills}  {(general.Blocking ? "BLOCK" : string.Empty)}");
        }

        int index = 1;
        foreach (Squad squad in World.Squads)
        {
            if (squad.Side != LocalSide)
            {
                continue;
            }

            string marker = _selectedSquads.Contains(squad.Id) ? ">" : " ";
            UnitType unit = World.UnitTypeOf(squad);
            lines.Add($"{marker}{index} {unit.Names.Ko} {squad.Alive}/{squad.SoldierCount} · 사기 {squad.Morale.FloorToInt()} · {squad.State} {squad.Order} {squad.Formation}");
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
