using System.Globalization;
using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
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
    private const float FootSoldierDisplayScale = 0.66f;
    private const float CommanderDisplayScale = UnitSprites.PersonDisplayScale * 1.24f;
    private static readonly Vector2[] PlayerCommanderBadgeOutline = [new(-5, -3), new(0, -6), new(5, -3), new(0, 4)];
    private static readonly Vector2[] PlayerCommanderBadgeFill = [new(-3, -2), new(0, -4), new(3, -2), new(0, 2)];
    private Vector2? _playerCommanderBadgeAt;

    private static readonly Color FieldColor = new("#4f5d3a");
    private static readonly Color FieldLine = new("#3d4a2d");
    private static readonly Color DeadColor = new("#5a4a3a");
    private static readonly Color Outline = new("#1e1e1e");
    private static readonly Color SelectionColor = new("#f2f0e6");
    private static readonly Color ArrowColor = new("#efe6d0");
    private static readonly Color FireArrowColor = new("#ffb347");
    private static readonly Color[] FlameColors = { new("#ffd166"), new("#ff8a3d"), new("#e84a2f"), new("#ffe8a0") };
    private static readonly Color Ash = new(0.13f, 0.11f, 0.1f, 0.55f);
    private static readonly Color StaminaColor = new("#d9a441");
    private static readonly Color HpColor = new("#b6442c");

    private readonly Dictionary<int, Color> _sideBase = new();
    private readonly Dictionary<int, Color> _sideAccent = new();
    private readonly Dictionary<int, ContentId> _sideCulture = new();
    private readonly Dictionary<int, ImageTexture> _sideBanner = new();
    private readonly Dictionary<int, int> _standardBearers = new();
    private readonly HashSet<int> _selectedSquads = new();
    private readonly List<(float Y, int Kind, int Index)> _drawOrder = new(2048);
    private SoldierDrawPose[] _soldierDrawPoses = [];
    private bool[] _visibleSquadForOverlay = [];
    private SquadDrawFacing[] _squadDrawFacing = [];

    internal bool NeedsTouchOrders => _commandMode || _resultShown;

    // The thumb controls occupy the lower corners. Restore both panels as soon as the
    // player switches to command mode or folds the controls to inspect the battlefield.
    internal void ShowTouchPanels(bool visible)
    {
        if (_squadHud is not null) _squadHud.Visible = visible;
        if (_commandPlate is not null) _commandPlate.Visible = visible;
    }

    private readonly record struct SoldierDrawPose(Vector2 Feet, bool TerrainDepth);
    private readonly record struct SquadDrawFacing(bool Rear, bool Right, bool Concealed);
    private UnitSprites? _sprites;
    private readonly bool _previewRear = OS.GetCmdlineUserArgs().Contains("--preview-sprites-32=rear");
    private GroundArt? _ground;
    private FxArt? _fxArt;
    private BattleGround? _groundLayer;
    private List<GroundArt.Decoration>? _decor;
    private string _terrain = "plain";
    private BattleWeather _weather = BattleWeather.Clear;
    private bool _siege;
    private int _siegeDays;
    private readonly BattleWalls _walls = new();
    private BattleWeatherFx? _sky;
    private double _nextLightning = 9;
    private Vector2? _lookAt;

    private ContentDatabase? _content;
    internal GameMenu? PhoneMenu => _menu;
    internal void SetPhoneHud(bool compact)
    {
        if (_hudLayer != null) _hudLayer.Visible = !compact;
    }
    private GameMenu? _menu;
    private IBattleSession? _session;
    private bool _sidesKnown;
    private string? _screenshotPath;
    private int _screenshotTick = 600;
    private Camera2D? _camera;
    private Label? _hud;
    private bool _debugHud;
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
    private Control? _help;
    private PanelContainer? _orderPlate;
    private HBoxContainer? _orderBar;
    private Label? _orderCaption;
    private Button? _moveButton;

    private readonly HashSet<int> _moveTargetSquads = new();
    private bool MoveTargeting => _moveTargetSquads.Count > 0;

    /// <summary>A left click that landed on the HUD keeps the general from swinging until the button is let go.</summary>
    private bool _swallowLeft;
    private bool _swallowRight;

    /// <summary>General buttons pressed from a skill slot, held for a moment so the sim sees them.</summary>
    private GeneralButtons _tapButtons;
    private double _tapLeft;
    private string _lastOrder = string.Empty;
    private readonly BattleFx _fx = new();
    private BattleHud? _squadHud;
    private BattleTopHud? _topHud;
    private CanvasModulate? _light;
    private ColorRect? _postFx;
    private BattleWeather? _lightingWeather;
    private float _hour = 12f;
    private Vector2 _camPos;
    private bool _camPlaced;
    private bool _ridgePractice;

    private BattleWorld World => _session!.World;

    private int LocalSide => _session!.LocalSide;

    private int LocalGeneralId => _session!.LocalGeneralId;

    public override void _Ready()
    {
        GameAudio.Attach(this);
        ulong seed = (ulong)Time.GetTicksMsec();
        bool autoplay = false;
        bool hourGiven = false;
        bool relief = !GameOptions.LowGraphics || CampaignHandoff.Rally != null
            || CampaignHandoff.Setup is { Field.HasWalls: false, FieldSize: < BattleSetup.GrandFieldSize } formation
            && formation.Armies.Sum(side => side.Squads.Sum(squad => squad.Soldiers)) <= 1500;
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
            if (arg == "--debug-hud")
            {
                _debugHud = true;
            }

            if (arg == "--autoplay")
            {
                autoplay = true;
            }
            else if (arg == "--hd2d-battle")
            {
                relief = true;
            }
            else if (arg == "--flat-battle")
            {
                relief = false;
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
                UiFx.Still = true;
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
            else if (arg.StartsWith("--weather=", StringComparison.Ordinal))
            {
                // Sky over a local skirmish: clear, rain, fog or snow. Campaign battles bring the season's draw.
                _weather = Enum.Parse<BattleWeather>(arg["--weather=".Length..], ignoreCase: true);
            }
            else if (arg == "--siege")
            {
                // A local skirmish at a town wall: the left side storms it, the right side holds it.
                _siege = true;
            }
            else if (arg.StartsWith("--siege-days=", StringComparison.Ordinal))
            {
                // A local assault after this many days of siege works: ladders, then a ram, then towers.
                _siege = true;
                _siegeDays = int.Parse(arg["--siege-days=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--select=", StringComparison.Ordinal))
            {
                // Pre-selects squads by id for screenshots, e.g. --select=0,1 shows their routes.
                foreach (string id in arg["--select=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    _selectedSquads.Add(int.Parse(id, CultureInfo.InvariantCulture));
                }
            }
            else if (arg.StartsWith("--scale=", StringComparison.Ordinal))
            {
                // Squad size multiplier for a local battle: --scale=10 fields some four thousand men.
                _scale = Math.Clamp(int.Parse(arg["--scale=".Length..], CultureInfo.InvariantCulture), 1, 30);
            }
            else if (arg.StartsWith("--crowd=", StringComparison.Ordinal))
            {
                _crowdForced = arg["--crowd=".Length..] == "on";
            }
            else if (arg == "--no-wonders")
            {
                // The plain four-squad armies, without sorcerers and monsters.
                _wonders = false;
            }
            else if (arg is "--grand" or "--grand-host")
            {
                _grand = true;
                _grandHost |= arg == "--grand-host";
            }
            else if (arg == "--command")
            {
                // Starts in command mode (for screenshots of the mouse orders).
                _commandMode = true;
            }
            else if (arg.StartsWith("--zoom=", StringComparison.Ordinal))
            {
                _zoomGiven = true;
                _zoom = _zoomTarget = Mathf.Clamp(float.Parse(arg["--zoom=".Length..], CultureInfo.InvariantCulture), MinZoom, MaxZoom);
            }
            else if (arg == "--odds")
            {
                // Screenshot tooling: show the attack estimate on the nearest enemy as if the cursor were on it.
                _shotOdds = true;
            }
            else if (arg.StartsWith("--plan=", StringComparison.Ordinal))
            {
                // A stratagem to give at --pause-at, e.g. --plan=battle.plan.line, so its routes can be pictured.
                _shotPlan = arg["--plan=".Length..];
            }
            else if (arg.StartsWith("--drag=", StringComparison.Ordinal))
            {
                // A right-drag in tiles (x1,y1,x2,y2) given to the --select squads at --pause-at: the drawn-line order.
                float[] v = arg["--drag=".Length..].Split(',').Select(t => float.Parse(t, CultureInfo.InvariantCulture)).ToArray();
                _shotDrag = new[] { new Vector2(v[0], v[1]) * PixelsPerTile, new Vector2(v[2], v[3]) * PixelsPerTile };
            }
            else if (arg.StartsWith("--pause-at=", StringComparison.Ordinal))
            {
                // Stops the clock at this tick (after giving --plan); a screenshot is then taken while paused.
                _shotPauseAt = int.Parse(arg["--pause-at=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--hour=", StringComparison.Ordinal))
            {
                // Hour of day for the field's light in a local skirmish (0-23); campaign battles bring their own.
                _hour = float.Parse(arg["--hour=".Length..], CultureInfo.InvariantCulture);
                hourGiven = true;
            }
            else if (arg.StartsWith("--look=", StringComparison.Ordinal))
            {
                // Pins the camera on a field position in tiles for screenshots, e.g. --look=100,100 for the middle.
                string[] parts = arg["--look=".Length..].Split(',');
                _lookAt = new Vector2(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture)) * PixelsPerTile;
            }
        }

        if (GameStart.Take() is { Mode: GameStart.Kind.Skirmish } start)
        {
            // A skirmish set up on the title's new-game card.
            string ownCulture = start.Culture ?? leftCulture;
            leftCulture = start.DefendSiege ? start.Opponent : ownCulture;
            rightCulture = start.DefendSiege ? ownCulture : start.Opponent;
            seed = start.Seed;
            _ridgePractice = start.RidgePractice;
            _grandHost = start.GrandHost;
            _grand = start.Grand || _grandHost;
            _wonders = start.Wonders;
            _terrain = start.Terrain?.ToString() ?? _terrain;
            _weather = start.Weather ?? _weather;
            if (!start.Grand)
            {
                _siege = start.SiegeDays > 0;
                _siegeDays = start.SiegeDays;
                if (_siege)
                {
                    preferredSide = start.DefendSiege ? 1 : 0;
                }
            }
        }

        _seed = seed;
        _autoplay = autoplay;
        _leftCulture = leftCulture;
        _rightCulture = rightCulture;

        _content = ContentPaths.StartScene(CampaignHandoff.Active ? CampaignHandoff.Run?.Content : null);
        NameRoman.Use(_content);
        _sprites = UnitSprites.Load();
        // The road and battle share the atlas, never a field material or its cell maps.
        _ground = CampaignHandoff.Active ? GroundArt.Campaign : GroundArt.Load();
        _fxArt = FxArt.Load();
        if (_fxArt is { } fireArt)
        {
            _fireFrameReach = Math.Max(fireArt.FrameReach("flame"),
                Math.Max(fireArt.FrameReach("smoke"), fireArt.FrameReach("ember")));
        }
        _fx.Art = _fxArt;
        _fx.Skills = FxArt.Load("skills");
        _bannerArt = FxArt.Load("banners");
        _fx.SideTint = side => _sideAccent.TryGetValue(side, out Color accent) ? accent : Colors.White;
        // Only a campaign hand-off has a final field here. A network match
        // can still receive a walled town after the scene has been created.
        bool prepareSiege = !CampaignHandoff.Active || CampaignHandoff.Setup!.Field.HasWalls;
        if (prepareSiege)
            _walls.Engines = FxArt.Load("siege");
        _walls.Fx = _fxArt;
        TextureRepeat = TextureRepeatEnum.Enabled;
        _groundLayer = new BattleGround
        {
            ShowBehindParent = true,
            Relief = relief && _ground is not null && DisplayServer.GetName() != "headless" ? new BattleRelief() : null,
        };
        AddChild(_groundLayer);
        GD.Print(_groundLayer.Relief is null ? "Battle terrain: 2D fallback" : "Battle terrain: HD-2D relief");
        _feet = new FootLayer { ShowBehindParent = true, TextureFilter = TextureFilterEnum.Nearest };
        AddChild(_feet);
        _crowd = new CrowdLayer { ShowBehindParent = true };
        AddChild(_crowd);

        if (CampaignHandoff.Active)
        {
            _session = new LocalBattleSession(_content, CampaignHandoff.Setup!, autoplay, CampaignHandoff.PlayerSide);
            BindBattleCompanions();
            _hour = CampaignHandoff.Hour;
            if (CampaignHandoff.Rally != null && !_zoomGiven)
                _zoom = _zoomTarget = CartOpeningZoom;
        }
        else if (connect is not null)
        {
            string[] parts = connect.Split(':');
            int port = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 27015;
            _session = new NetBattleSession(_content, parts[0], port, playerName, preferredSide);
        }
        else
        {
            _localSiegeSide = _siege && preferredSide == 1 ? 1 : 0;
            _session = NewLocalSession();
        }

        ResetCommand();
        PrepareRidgePractice();

        // Esc menu: no saving inside a battle (the map autosaved before it), but load, title and quit are there.
        _menu = new GameMenu
        {
            LoadFrom = slot => Campaign.CampaignScene.LoadInto(_content, slot, GetTree()),
            PauseTree = _session is LocalBattleSession,
            Caption = CampaignHandoff.Active ? Loc.T("전투 중에는 저장할 수 없다, 지도에서 자동 저장됨") : Loc.T("소규모 전투"),
        };
        AddChild(_menu);

        if (!CampaignHandoff.Active && !hourGiven)
        {
            // A skirmish picks its hour from the seed: dawns, noons and dusks, never the dead of night.
            _hour = 6 + (int)(_seed % 14UL);
        }

        _camera = new Camera2D { Zoom = Vector2.One, IgnoreRotation = false };
        AddChild(_camera);
        _camera.MakeCurrent();
        _light = new CanvasModulate { Color = Daylight.FieldTint(_hour) };
        AddChild(_light);
        _lights = new BattleLights();
        AddChild(_lights);
        bool battleDepth = _groundLayer.Relief is not null;
        _postFx = battleDepth
            ? PostFx.Attach(this, vignette: 0.29f, bloom: 0.55f, battleDepth: true)
            : PostFx.Attach(this, bloom: 0.5f, tilt: 0.7f);

        if (battleDepth)
        {
            var backdrop = new CanvasLayer { Layer = -1, Name = "BattleBackdrop" };
            AddChild(backdrop);
            _battleHorizon = new BattleHorizon();
            backdrop.AddChild(_battleHorizon);
        }
        var weatherLayer = new CanvasLayer { Layer = 1, Name = "BattleWeather" };
        AddChild(weatherLayer);
        _sky = new BattleWeatherFx { Art = FxArt.Load("weather"), HasDepthFog = battleDepth, Night = Daylight.IsNight(_hour) };
        weatherLayer.AddChild(_sky);

        var hudLayer = new CanvasLayer();
        AddChild(hudLayer);
        _hudLayer = hudLayer;
        _squadHud = new BattleHud();
        hudLayer.AddChild(_squadHud);
        _topHud = new BattleTopHud
        {
            Location = CampaignHandoff.Rally is { } patrol && CampaignHandoff.Run is { } town
                ? town.RegionName(patrol.Town) + (Loc.IsEnglish ? "  Grain cart" : "  수레 호위")
                : CampaignHandoff.Battle is { } fieldBattle && CampaignHandoff.Run is { } run
                ? run.RegionName(fieldBattle.Region)
                : null,
        };
        hudLayer.AddChild(_topHud);
        BuildPledgeHud(hudLayer);
        _oddsCard = new BattleOddsCard();
        hudLayer.AddChild(_oddsCard);
        _hud = Widgets.Text(string.Empty, TextStyle.Overlay, new Vector2(640 - 4 - 160, 232), new Vector2(160, 40), new Color(UiPalette.Muted, 0.7f), HorizontalAlignment.Right);
        _help = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Size = new Vector2(640, 360) };
        // Help and vanguard place themselves from their translated, themed
        // minimum sizes. That measurement needs a parent inside the tree.
        hudLayer.AddChild(_hud);
        hudLayer.AddChild(_help);
        BuildBattleControls();
        _help.AddChild(BuildOrderBar());
        _help.AddChild(BuildCommandColumn());
        _help.AddChild(BuildOrderReview());
        BuildBattleOverview();
        _squadHud.CardClicked += (index, locate) =>
        {
            SelectOwnSquad(index);
            if (locate)
                LocateRosterSquad(index);
            _swallowLeft = true;
        };
        _squadHud.GroupClicked += (ids, locate) =>
        {
            // A great host's card picks every squad of its kind.
            if (!Input.IsKeyPressed(Key.Ctrl))
            {
                _selectedSquads.Clear();
            }

            foreach (int id in ids)
            {
                _selectedSquads.Add(id);
            }

            if (locate)
                LocateSelectedSquad(ids);
            _swallowLeft = true;
        };
        _topHud.SlotClicked += OnSkillSlotClicked;
        BuildTerrainInspector(hudLayer);
        if (prepareSiege)
            BuildSiegePanel();

        _result = new BattleResultPanel();
        AddChild(_result);
        BeginBattleEntry();
    }

    public override void _ExitTree()
    {
        if (_entryInput is { Shown: false }) RenderingServer.FramePostDraw -= BattleFrameDrawn;
        EndBattleCameraDrag();
        _session?.Dispose();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut)
        {
            EndBattleCameraDrag();
        }
    }

    private bool _spiritCalled;

    /// <summary>As a campaign battle opens, shouts over the player's general the spirit their army brought (and why).</summary>
    private void CallSpirit()
    {
        if (_spiritCalled || _session is null || !CampaignHandoff.Active || CampaignHandoff.Spirit is not { } spirit || LocalGeneralId < 0 || LocalGeneralId >= World.Generals.Count)
        {
            return;
        }

        _spiritCalled = true;
        if (spirit.Total == 0 && spirit.Grudge == 0)
        {
            return;
        }

        Color color = spirit.Total >= 0 ? new Color("#ffd27a") : new Color("#9aa7c7");
        Vector2 at = ToPixels(World.Generals[LocalGeneralId].Position) + new Vector2(0, -34);
        _fx.Call(at, CampaignScene.SpiritLine(spirit), color, 4f);
        if (spirit.Grudge > 0)
        {
            _fx.Call(at + new Vector2(0, -16), Loc.T("숙적이 저기 있다!"), new Color("#ff7a5c"), 4f);
        }
    }

    public override void _Process(double delta)
    {
        CallSpirit();
        bool advanceBattle = CanAdvanceBattle();
        if (advanceBattle && (_tapLeft -= delta) <= 0)
        {
            _tapButtons = GeneralButtons.None;
        }

        if (!Input.IsMouseButtonPressed(MouseButton.Left))
        {
            _swallowLeft = false;
        }

        if (!Input.IsMouseButtonPressed(MouseButton.Right))
        {
            _swallowRight = false;
        }

        if (_panningBattle && !Input.IsMouseButtonPressed(MouseButton.Middle))
        {
            EndBattleCameraDrag();
        }

        UpdateOrderBar();
        if (_session is null)
        {
            return;
        }

        if (advanceBattle) _session.Update(delta, SampleGeneralInput);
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
                _sideBanner[army.Side] = CampaignArmy(army.Side) is { } host && CampaignHandoff.Run is { } run
                    ? Heraldry.Shared.ArmyBanner(run.World, host, new Color(culture.Palette.Accent1), 15, 15)
                    : Heraldry.Shared.Woven(SideCharge(army.Side, army.Culture), army.Culture, new Color(culture.Palette.Accent1), 11, 13);
            }

            _sidesKnown = true;
            if (World.Soldiers.Length > 1500 && !_zoomGiven)
            {
                // A great host: open wide enough to see both lines, the way a general on a hill would.
                _zoom = _zoomTarget = 0.5f;
            }
        }

        if (_ground is not null && !ReferenceEquals(_groundLayer!.Field, World.Field))
        {
            // A new battle (or the first frame of this one): shade its field and scatter its trees the same way for everyone.
            if (!World.Field.IsFlat)
            {
                _terrain = World.Field.Terrain.ToString().ToLowerInvariant();
            }

            string? culture = CampaignHandoff.Rally is { } patrol && CampaignHandoff.Run is { } town
                ? town.World.RegionData(patrol.Town).Culture.Name
                : CampaignHandoff.Battle is { } encounter && CampaignHandoff.Run is { } campaign
                ? campaign.World.RegionData(encounter.Region).Culture.Name
                : null;
            BattleLighting lighting = BattleLighting.At(_hour, World.Weather);
            PostFx.SetBattleCrowd(_postFx, _groundLayer.Relief is not null && World.Soldiers.Length > 4000);
            _groundLayer.Present(_ground, _terrain, World.Field, culture, lighting);
            _lightingWeather = null;
            ulong scenerySeed = CampaignHandoff.Active ? World.Field.Checksum : World.Seed;
            _decor = _ground.Scatter(_terrain, scenerySeed, World.Field, PixelsPerTile);
            if (_groundLayer.Relief is { } initialRelief)
            {
                SetFieldCamera(initialRelief, World);
                ApplyBattleLighting(initialRelief, lighting);
                initialRelief.PresentScenery(_decor, World.Field, lighting);
                // Standalone restarts can reuse an old siege's relief.
                if (!CampaignHandoff.Active || World.IsSiege)
                {
                    initialRelief.PresentSiegeWalls(World);
                    initialRelief.PresentSiegeEquipment(World);
                }
            }
        }

        _groundLayer?.Relief?.SyncSiegeWalls(World);
        _fx.Sync(World, LocalGeneralId, LocalSide);
        ContinueCommandAfterFall();
        if (_fx.LocalGeneralHit)
        {
            PostFx.Flash(_postFx, new Color(0.55f, 0.04f, 0.04f, 0.30f), 0.3f);
            _fx.Kick(3f);
        }

        _fx.Update(delta);
        UpdateSky(delta);
        float alpha = _session.TickFraction;
        if (!_camPlaced) FrameRoadEncounter(alpha);
        UpdateCommandCamera(delta);
        FollowExtractingSquads();
        _inspectionLookLeft = Math.Max(0, _inspectionLookLeft - delta);
        Vector2 target = _commandMode ? _commandCam : _panningBattle && !_orbitingBattle ? _freeLook
            : _inspectionLookLeft > 0 ? _inspectionLookAt : _lookAt ?? GeneralViewPoint(alpha);
        if (_frameCartResult && _groundLayer?.Relief is { } resultGround)
            target = FrameCartResult(resultGround);
        else if (World.GuardCart && !_commandMode && !_panningBattle && !InVanguard && _lookAt is null
            && _inspectionLookLeft <= 0 && _zoom < 1.15f)
            target = CartViewPoint(target);
        else if (!World.GuardCart && !World.IsSiege && CampaignHandoff.Battle != null
            && !_commandMode && !_panningBattle && !InVanguard && _lookAt is null && _inspectionLookLeft <= 0
            && !_manualCartZoom && !_zoomGiven && !UiFx.Still && _groundLayer?.Relief != null
            && World.Soldiers.Length <= 1500 && LivingPlayerCommander() != null)
            target = FieldLineViewPoint(target);
        if (_roadOpening != null) target = FollowRoadEncounter(target, alpha);
        if (InVanguard && !_panningBattle && _lookAt is null && _groundLayer?.Relief is not null)
            target -= Vector2.Down.Rotated(_viewYawRadians) * (28f / _zoom);
        target = ClampToField(target);
        _camPos = _camPlaced ? ClampToField(_camPos.Lerp(target, 1f - Mathf.Exp(-14f * (float)delta))) : target;
        _camPlaced = true;
        _camera!.Position = ClampToField((GameOptions.ReduceCameraMotion ? _camPos : _camPos + _fx.ShakeOffset).Round());
        _groundLayer!.AdvanceSurfaceAnimation(_fx, delta);
        _groundLayer.Relief?.SyncSiegeEquipment(World, alpha);
        _groundLayer.Relief?.Follow(_camera, World.Soldiers.Length);
        UpdateCommanderCamera(alpha);
        UpdateLights();
        UpdateBattleOverview();
        UpdateHud(delta);
        UpdateVanguard();
        PlayBattleSounds();
        if (World.IsOver && !_resultShown)
        {
            ShowResult();
        }

        if (_autoReturn && _resultShown && CampaignHandoff.Active && _resultFrames++ > 30)
        {
            // Headless check of the whole loop: the field reports back and the map resumes.
            CampaignHandoff.Finish(World);
            SceneFade.Go(GetTree(), Main.CampaignScenePath);
            return;
        }

        if (_shotPauseAt >= 0 && World.Tick >= _shotPauseAt)
        {
            _shotPauseAt = -1;
            if (_shotPlan is not null)
            {
                RunPlan(_shotPlan);
            }

            if (_shotDrag is not null)
            {
                FinishOrder(_shotDrag[0], _shotDrag[1], queue: false);
            }

            _session.SetPaused(true);
            _shotPausedFrames = 0;
        }

        QueueRedraw();

        if (_screenshotPath is not null && ((_shotPausedFrames >= 0 && ++_shotPausedFrames > 12) || (_shotPausedFrames < 0 && World.Tick >= _screenshotTick) || (_resultShown && _resultFrames++ > 5)))
        {
            // The viewport texture holds the previous frame, which is what we want to inspect.
            Error saved = GetViewport().GetTexture().GetImage().SavePng(_screenshotPath);
            GD.Print($"screenshot {_screenshotPath} {saved} tick={World.Tick} hash={_session.LastHash:x16} zoom={_camera!.Zoom.X:0.00}");
            GetTree().Quit();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_menu is { IsOpen: true } menu && @event is InputEventKey menuKey && menu.HandleKey(menuKey))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_resultShown && @event is InputEventKey { Pressed: true, Echo: false } resultKey)
        {
            GetViewport().SetInputAsHandled();
            if (SceneFade.Busy || _result?.HandleKey(resultKey) == true)
            {
                return;
            }

            if (resultKey.Keycode is Key.Escape or Key.Enter or Key.KpEnter && CampaignHandoff.Active)
            {
                // Leaving the result goes back to the map with the outcome, never out of the game.
                CampaignHandoff.Finish(World);
                if (ReturnToRoad is { } home) home();
                else SceneFade.Go(GetTree(), Main.CampaignScenePath);
            }
            else if (resultKey.Keycode == Key.Escape)
            {
                _menu?.Open();
            }
            else if (resultKey.Keycode is Key.Enter or Key.KpEnter && _session is LocalBattleSession)
            {
                RestartLocalBattle();
            }

            return;
        }

        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            if (InVanguard)
            {
                ToggleVanguard();
                GetViewport().SetInputAsHandled();
                return;
            }
            EndBattleCameraDrag();
            if (_cameraAngles is { Visible: true })
            {
                SetCameraAnglesOpen(false);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_plansFlyout is { Visible: true })
            {
                SetPlansOpen(false);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_battleControls is { Visible: true } controls)
            {
                controls.Hide();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_overview is { Visible: true } overview)
            {
                overview.Hide();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_pinnedAbilitySlot >= 0)
            {
                PinAbilityPreview(-1);
                GetViewport().SetInputAsHandled();
                return;
            }

            if (CancelBattleGroupPick() || CloseOrderReview())
            {
                GetViewport().SetInputAsHandled();
                return;
            }

            // Esc cancels the armed move before giving up the selection.
            if (MoveTargeting)
            {
                CancelMoveTarget(Loc.T("이동 취소"));
            }
            else if (_selectedSquads.Count > 0)
            {
                _selectedSquads.Clear();
            }
            else
            {
                _menu?.Open();
            }

            return;
        }

        if (_session is { Ready: true } && !_resultShown && HandleBattleCamera(@event))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (MoveTargeting && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } click
            && _session is { Ready: true, AcceptsInput: true })
        {
            // The move button armed a target: a left click on the field sends the squads, a right click cancels.
            _swallowLeft = true;
            if (!CancelChangedMoveTarget())
            {
                if (click.ButtonIndex == MouseButton.Left)
                    ConfirmMoveTarget(click.Position, requestDetour: click.ShiftPressed);
                else
                    CancelMoveTarget(Loc.T("이동 취소"));
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        // Direct control only. An armed move, command-mode selection or camera drag takes priority.
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left,
                ShiftPressed: false, CtrlPressed: false, AltPressed: false, MetaPressed: false } wagonClick
            && _session is { Ready: true, AcceptsInput: true } && !_resultShown && !World.IsOver
            && World.GuardCart && LocalSide == 0 && !_commandMode && !_panningBattle && !InVanguard
            && GetViewport().GuiGetHoveredControl() is null && HitsGrainCart(wagonClick.Position))
        {
            _swallowLeft = true;
            RunPlan("battle.plan.regroup");
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_session is { Ready: true, AcceptsInput: true } && !_resultShown && HandleCommandMouse(@event))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_session is null || !_session.Ready || !_session.AcceptsInput || @event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        string? order = Hotkeys.Match(key, HotkeyScope.Battle);
        // A physical Ctrl+N starts with a separate Ctrl event for additive selection.
        if (InVanguard && order is not (null or "battle.add" or "battle.guard" or "battle.meet_guard" or "battle.vanguard" or "battle.speed" or "battle.pause"))
            LeaveVanguard();
        if (HandleBattleGroupKey(key))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (order is not null && order.StartsWith("battle.squad", StringComparison.Ordinal))
        {
            SelectOwnSquad(order["battle.squad".Length] - '1');
            return;
        }

        switch (order)
        {
            case "battle.vanguard":
                ToggleVanguard();
                GetViewport().SetInputAsHandled();
                return;
            case "battle.meet_guard":
                MeetGuard();
                GetViewport().SetInputAsHandled();
                return;
            case "battle.guard":
                CallGuard();
                GetViewport().SetInputAsHandled();
                return;
            case "battle.help":
                ToggleBattleControls();
                GetViewport().SetInputAsHandled();
                return;
            case "battle.orders":
                ToggleOrderReview();
                GetViewport().SetInputAsHandled();
                return;
            case "battle.next_waypoint":
                CyclePendingMove();
                GetViewport().SetInputAsHandled();
                return;
            case "battle.command":
                ToggleCommandMode();
                break;
            case "battle.pause":
                TogglePause();
                break;
            case "battle.preview":
                CycleAbilityPreview();
                GetViewport().SetInputAsHandled();
                return;
            case "battle.speed":
                CycleSpeed();
                break;
            case "battle.aide":
                ToggleAide();
                break;
            case "battle.aide.all":
                ToggleArmyDelegation();
                break;
            case "battle.plan.charge":
            case "battle.plan.line":
            case "battle.plan.envelop":
            case "battle.plan.regroup":
                RunPlan(order);
                break;
            case "battle.all":
                _selectedSquads.Clear();
                foreach (Squad squad in World.Squads)
                {
                    if (squad.Side == LocalSide && squad.IsFighting)
                    {
                        _selectedSquads.Add(squad.Id);
                    }
                }

                break;
            case "battle.move":
                ConfirmMoveTarget(GetViewport().GetMousePosition());
                break;
            case "battle.attack":
                OrderSelected(SquadOrderKind.Attack, FixVec2.Zero);
                break;
            case "battle.hold":
                OrderSelected(SquadOrderKind.Hold, FixVec2.Zero);
                break;
            case "battle.extract" when CanExtractFieldSquads:
                OrderSelected(SquadOrderKind.Extract, FixVec2.Zero);
                GetViewport().SetInputAsHandled();
                return;
            case "battle.retreat":
                OrderSelected(SquadOrderKind.Retreat, FixVec2.Zero);
                break;
            case "battle.line":
                FormationSelected(FormationKind.Line);
                break;
            case "battle.column":
                FormationSelected(FormationKind.Column);
                break;
            case "battle.loose":
                FormationSelected(FormationKind.Loose);
                break;
            case "battle.square":
                FormationSelected(FormationKind.Square);
                break;
            case "battle.crane":
                FormationSelected(FormationKind.Crane);
                break;
            case "battle.wedge":
                FormationSelected(FormationKind.Wedge);
                break;
            case "battle.fire":
                FireArrowsSelected();
                break;
            case "battle.cast":
                CastSelected(ToTiles(GroundUnder(GetGlobalMousePosition())));
                break;
            case "battle.follow":
                FollowSelected();
                break;
            default:
                break;
        }
    }

    public override void _Draw()
    {
        if (_session is null || !_session.Ready || !_sidesKnown || !_fx.Bound)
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

        BattleRelief? relief = _groundLayer?.Relief;
        _walls.Draw(this, World, _camera!, relief?.HasSiegeWalls == true, relief?.SiegeGateHealthAnchor,
            relief?.HasSiegeEquipment == true);
        DrawSiegeLandmarks();
        DrawSelectedEngine();
        Rect2 view = BattleRenderBounds();
        Rect2 groundView = relief is null ? view : ExpandedGroundView(relief);
        DrawFires(groundView);
        DrawAbilityRangePreview();

        // Draw the troops first so that their standards and orders are readable over the ranks.
        DrawUnits(_session.TickFraction, relief, groundView.Grow(48f));
        DrawSquadStandards(view);
        DrawAbilityTargetPreview(view);
        DrawSelectedRoutingSquad(view);
        DrawLocatedSquad(view);
        DrawMeetingTrail();
        DrawPlayerCommanderBadge();
        DrawCommandOverlay();
        DrawLocatedPendingMove(view);
        DrawQueuedMarchForecast(view);
        DrawMarchPreview();
    }

    private void DrawPlayerCommanderBadge()
    {
        if (_playerCommanderBadgeAt is not Vector2 badge || _resultShown)
            return;

        DrawSetTransform(badge, _viewYawRadians, Vector2.One / _zoom);
        DrawColoredPolygon(PlayerCommanderBadgeOutline, UiPalette.Void);
        DrawColoredPolygon(PlayerCommanderBadgeFill, UiPalette.GoldHi);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void DrawSquadStandards(Rect2 view)
    {
        _drawnStandards.Clear();
        AssignMarchStandards();
        // Leave room for the raised cloth and its overhang beyond the bearer's feet.
        float grow = Mathf.Max(1f, 0.9f / _zoom);
        Rect2 bannerView = view.Grow(64f * grow);
        foreach (Squad squad in World.Squads)
        {
            if (Unseen(squad) || !TryStandardPosition(squad, out Vector2 standard, out float perspectiveScale))
            {
                continue;
            }

            Color color = _sideAccent[squad.Side];
            if (bannerView.HasPoint(standard))
            {
                DrawSquadBanner(squad, standard, color, grow * perspectiveScale);
            }

            // A selected route may enter the view while its standard is offscreen.
            if (!InVanguard && _selectedSquads.Contains(squad.Id))
            {
                Vector2 anchor = PresentedBattleFoot(ToPixels(squad.Anchor)).Round();
                float pulse = 9.5f + 1.5f * MathF.Sin((float)Time.GetTicksMsec() / 180f);
                DrawArc(anchor, pulse, 0, Mathf.Tau, 20, SelectionColor, 1);
                DrawRoute(squad, anchor, color);
            }
        }
    }

    private void DrawSquadBanner(Squad squad, Vector2 standard, Color color, float grow)
    {
        Vector2 anchor = standard.Round();

        // Lift the campaign standard clear of the smaller company flags.
        // The same scale and pole length drive the cloth and its pick target.
        _marchStandards.TryGetValue(squad.Id, out var roadCloth);
        if (roadCloth != null) grow = Mathf.Max(1.08f / _zoom, grow * 1.18f);
        DrawSetTransform(anchor, _viewYawRadians, new Vector2(grow, grow));
        anchor = Vector2.Zero;
        if ((roadCloth ?? _sideBanner.GetValueOrDefault(squad.Side)) is { } cloth)
        {
            // The host's heraldic banner flying with the wind on the squad's own beat, a streamer at the pole head
            // blue for our side and red for theirs, like the rings the soldiers stand on.
            float beat = (_sky?.FlapClock ?? (float)Time.GetTicksMsec() / 1000f) + squad.Id * 0.37f;
            if (UiFx.Still) beat = 0f;
            float wind = _sky?.Wind ?? 0.4f;
            const float shown = 1f;
            Color trim = squad.Side == LocalSide ? new Color(0.53f, 0.68f, 0.83f, shown) : new Color(0.82f, 0.49f, 0.37f, shown);
            var foot = new Vector2(0, 2);
            // The standard stands a head above the men around it, whatever their frame.
            int pole = Math.Max(23, (_sprites?.FrameSize ?? 24) - 4);
            if (roadCloth != null) pole += 6;
            Heraldry.DrawPole(this, foot, pole, shown);
            bool toLeft = wind < -0.05f;
            float tail = MathF.Sin(beat * 6f) > 0 ? 1 : 0;
            DrawRect(new Rect2(foot.X + (toLeft ? -4 : 1), foot.Y - pole - 2 + tail, 4, 1), trim);
            DrawRect(new Rect2(foot.X + (toLeft ? -2 : 1), foot.Y - pole - 1, 2, 1), trim);
            if (FollowingCommander(squad) && LivingPlayerCommander() is { } leader)
                DrawGuardKnot(leader, foot - new Vector2(0, pole + 3f), beat, toLeft);
            // At formation scale a one-pixel ripple through the charge can
            // split its silhouette. Keep the flutter at the trailing edge.
            float lift = 0.65f + 0.85f * Math.Min(1f, Math.Abs(wind));
            if (roadCloth != null) lift = Mathf.Lerp(.58f, lift, Mathf.SmoothStep(.55f, 1.1f, _zoom));
            Heraldry.DrawFlying(this, cloth, new Vector2(foot.X + (toLeft ? -1 : 1), foot.Y - pole + 1), beat,
                lift, toLeft, shown, roadCloth != null ? Colors.White : new Color(0.78f, 0.76f, 0.70f));
            DrawStandardTarget(squad, standard, grow, cloth, pole, toLeft);
            DrawSetTransform(standard.Round() + new Vector2(0, -(pole - 10) * grow).Rotated(_viewYawRadians),
                _viewYawRadians, new Vector2(grow, grow));
        }
        else if (_bannerArt is { } banner)
        {
            float beat = (_sky?.FlapClock ?? (float)Time.GetTicksMsec() / 1000f) + squad.Id * 0.37f;
            int frame = banner.FrameAt("banner_cloth", beat, loop: true);
            Color trim = squad.Side == LocalSide ? new Color(0.53f, 0.68f, 0.83f) : new Color(0.82f, 0.49f, 0.37f);
            Color shown = Colors.White;
            banner.DrawStanding(this, "banner_pole", 0, new Vector2(0, 2), shown);
            banner.DrawStanding(this, "banner_cloth", frame, new Vector2(0, 2), color * shown);
            banner.DrawStanding(this, "banner_trim", frame, new Vector2(0, 2), trim * shown);
            DrawSetTransform(standard.Round() + new Vector2(0, -16 * grow).Rotated(_viewYawRadians),
                _viewYawRadians, new Vector2(grow, grow));
        }
        else
        {
            DrawLine(anchor, anchor + new Vector2(0, -16), Outline, 2);
            DrawRect(new Rect2(anchor.X, anchor.Y - 16, 7, 5), color);
        }

        if (InVanguard && squad.Alive == squad.SoldierCount && squad.State == SquadState.Steady)
        {
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            return;
        }

        float strength = (float)squad.Alive / Math.Max(1, squad.SoldierCount);
        float morale = Mathf.Clamp((float)squad.Morale.ToDouble() / Math.Max(1, World.UnitTypeOf(squad).Stats.Morale), 0f, 1f);
        DrawRect(new Rect2(anchor.X - 8, anchor.Y - 21, 17, 5), new Color(0f, 0f, 0f, 0.6f));
        DrawRect(new Rect2(anchor.X - 7, anchor.Y - 20, MathF.Round(15 * strength), 2), color);
        DrawRect(new Rect2(anchor.X - 7, anchor.Y - 18, MathF.Round(15 * morale), 1), MoraleColor(morale, squad.State));
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private bool TryStandardPosition(Squad squad, out Vector2 position) =>
        TryStandardPosition(squad, out position, out _);

    private bool TryStandardPosition(Squad squad, out Vector2 position, out float perspectiveScale)
        => TryStandardPosition(squad, out position, out perspectiveScale, out _);

    private bool TryStandardPosition(Squad squad, out Vector2 position, out float perspectiveScale, out Vector2 feet)
    {
        int bearer = World.StandardBearerOf(squad, _standardBearers.GetValueOrDefault(squad.Id, -1));
        _standardBearers[squad.Id] = bearer;
        perspectiveScale = 1f;
        if (bearer < 0)
        {
            position = feet = Vector2.Zero;
            return false;
        }
        feet = _fx.SoldierAt(bearer, _session!.TickFraction);
        position = PresentedBattleFoot(feet);
        if (_groundLayer?.Relief is { HasPerspective: true } relief)
        {
            perspectiveScale = Mathf.Clamp(relief.PerspectiveScaleAt(feet), 0.30f, 1.4f);
        }
        return true;
    }

    private Vector2 PresentedBattleFoot(Vector2 point) =>
        _groundLayer?.Relief?.ProjectBattleFoot(point) ?? point;

    /// <summary>Burnt woods as ash, and flickering flames with a lick of smoke on every burning cell.</summary>
    private float _fireFrameReach;
    private ImageTexture? _fireScorch;
    private const int FireScorchVariants = 4;
    private static readonly Color EmbersGround = new(0.35f, 0.08f, 0.02f, 0.45f);

    private void DrawFires(Rect2 view)
    {
        BattleFire fires = World.Fires;
        IReadOnlyList<int> burning = fires.Burning;
        IReadOnlyList<int> ash = fires.Burnt;
        if (burning.Count == 0 && ash.Count == 0)
        {
            return;
        }

        int size = fires.Size;
        int ashEnd = LastFireRow(view, size);
        for (int i = FirstFireCell(ash, view, size); i < ash.Count && ash[i] < ashEnd; i++)
        {
            int cell = ash[i];
            float x = cell % size * PixelsPerTile;
            if (x + PixelsPerTile > view.Position.X && x < view.End.X)
            {
                DrawFireScorch(cell, x, cell / size * PixelsPerTile, Ash);
            }
        }

        if (burning.Count == 0)
        {
            return;
        }

        FxArt? art = _fxArt;
        float cycle = art?.Duration("smoke") ?? 0f;
        // A cell beyond the edge can still send smoke or embers into the camera.
        float reach = art is null ? 28f : _fireFrameReach + Math.Max(12f, cycle * 10f);
        Rect2 burningView = view.Grow(PixelsPerTile + reach);
        ulong now = Time.GetTicksMsec();
        if (art is not null)
        {
            // Painted fire: two tongues of flame per cell on their own beat, a drift of smoke and the odd ember.
            float seconds = now / 1000f;
            int rowEnd = LastFireRow(burningView, size);
            for (int i = FirstFireCell(burning, burningView, size); i < burning.Count && burning[i] < rowEnd; i++)
            {
                int cell = burning[i];
                float x = cell % size * PixelsPerTile;
                if (x < burningView.Position.X || x > burningView.End.X)
                {
                    continue;
                }
                float y = cell / size * PixelsPerTile;
                DrawFireScorch(cell, x, y, EmbersGround);
                for (int k = 0; k < 2; k++)
                {
                    float offset = (cell * 7 + k * 5) % 11 / 11f;
                    int frame = art.FrameAt("flame", seconds + offset, loop: true);
                    art.DrawStanding(this, "flame", frame, PresentedBattleFoot(new Vector2(x + 5 + k * 6, y + PixelsPerTile)), Colors.White, k == 0 ? 0.75f : 0.6f);
                }

                float age = (seconds + cell % 13 * 0.37f) % (cycle * 1.6f);
                if (age < cycle)
                {
                    art.DrawStanding(this, "smoke", art.FrameAt("smoke", age, loop: false), PresentedBattleFoot(new Vector2(x + 8, y)) + new Vector2(age * 4f, -6 - age * 10f), new Color(1f, 1f, 1f, 0.7f));
                }

                int emberBeat = (int)((now / 120 + (ulong)cell * 5) % 10);
                if (emberBeat < 3)
                {
                    art.DrawStanding(this, "ember", emberBeat, PresentedBattleFoot(new Vector2(x + 3 + cell % 9, y)) + new Vector2(0, -4 - emberBeat * 4), Colors.White);
                }
            }

            return;
        }

        int fallbackEnd = LastFireRow(burningView, size);
        for (int i = FirstFireCell(burning, burningView, size); i < burning.Count && burning[i] < fallbackEnd; i++)
        {
            int cell = burning[i];
            float x = cell % size * PixelsPerTile;
            if (x < burningView.Position.X || x > burningView.End.X)
            {
                continue;
            }
            float y = cell / size * PixelsPerTile;
            DrawFireScorch(cell, x, y, EmbersGround);
            for (int k = 0; k < 4; k++)
            {
                // Each tongue of flame flickers on its own beat, taller and shorter, always pixel-aligned.
                int beat = (int)((now / 90 + (ulong)(cell * 7 + k * 13)) % 4);
                float fx = x + 2 + k * 3;
                float h = 4 + beat * 2;
                DrawRect(new Rect2(fx, y + PixelsPerTile - h, 3, h), FlameColors[(k + beat) % FlameColors.Length]);
                DrawRect(new Rect2(fx + 1, y + PixelsPerTile - h - 2, 1, 2), FlameColors[3]);
            }

            int puff = (int)((now / 140 + (ulong)cell) % 12);
            DrawRect(new Rect2(x + 6 + puff % 3, y - puff * 2, 4, 3), new Color(0.3f, 0.3f, 0.3f, 0.35f * (1f - puff / 12f)));
        }
    }

    private void DrawFireScorch(int cell, float x, float y, Color tint)
    {
        _fireScorch ??= BuildFireScorch();
        int variant = (cell ^ (cell >> 4)) & (FireScorchVariants - 1);
        Vector2 centre = PresentedBattleFoot(new Vector2(x + PixelsPerTile / 2f, y + PixelsPerTile / 2f));
        DrawTextureRectRegion(_fireScorch, new Rect2(centre - Vector2.One * (PixelsPerTile / 2f), PixelsPerTile, PixelsPerTile),
            new Rect2(variant * PixelsPerTile, 0, PixelsPerTile, PixelsPerTile), tint);
    }

    private static ImageTexture BuildFireScorch()
    {
        const int side = PixelsPerTile;
        using Image image = Image.CreateEmpty(side * FireScorchVariants, side, false, Image.Format.Rgba8);
        for (int variant = 0; variant < FireScorchVariants; variant++)
        {
            for (int y = 0; y < side; y++)
            {
                for (int x = 0; x < side; x++)
                {
                    // Four fixed pixel silhouettes give ash feathered edges and keep the centre dark.
                    int dx = x * 2 + 1 - side + (variant % 2 == 0 ? 1 : -1);
                    int dy = y * 2 + 1 - side;
                    int grain = (x * 17 + y * 13 + variant * 29 + x * y * 7) & 15;
                    int distance = (dx * dx * (variant < 2 ? 3 : 4) + dy * dy * 3) / 4;
                    int ragged = distance + grain * 4;
                    float alpha = ragged < 141 ? 1f - grain * 0.012f
                        : ragged < 187 ? 0.51f : ragged < 207 && grain < 9 ? 0.24f : 0f;
                    image.SetPixel(variant * side + x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    private static int LastFireRow(Rect2 view, int size) =>
        Math.Clamp(Mathf.CeilToInt(view.End.Y / PixelsPerTile), 0, size) * size;

    private static int FirstFireCell(IReadOnlyList<int> cells, Rect2 view, int size)
    {
        // Fire and ash are already sorted by row in the simulation.
        int firstCell = Math.Clamp(Mathf.FloorToInt(view.Position.Y / PixelsPerTile), 0, size) * size;
        int first = 0;
        int past = cells.Count;
        while (first < past)
        {
            int mid = first + (past - first) / 2;
            if (cells[mid] < firstCell)
            {
                first = mid + 1;
            }
            else
            {
                past = mid;
            }
        }
        return first;
    }

    /// <summary>True for an enemy squad lying hidden in the woods: the player sees nothing of it until it is spotted.</summary>
    private bool Unseen(Squad squad) => squad.Hidden && LocalSide >= 0 && squad.Side != LocalSide;

    private static Color MoraleColor(float morale, SquadState state)
    {
        if (state == SquadState.Routing)
        {
            return new Color("#d9503f").Lerp(Colors.White, 0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() / 80f));
        }

        return morale > 0.5f
            ? new Color("#e0b63c").Lerp(new Color("#7fc46a"), (morale - 0.5f) * 2f)
            : new Color("#d9503f").Lerp(new Color("#e0b63c"), morale * 2f);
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
            Vector2 next = PresentedBattleFoot(ToPixels(squad.Path[i]));
            DrawDashedLine(previous, next, faint, 1, 6);
            DrawCircle(next, 2, faint);
            previous = next;
        }
    }

    private BattleWorld? _unitSheetWorld;
    private (ImageTexture? Sheet, bool Directional, bool Resolved)[] _unitSheetByPose = Array.Empty<(ImageTexture?, bool, bool)>();

    private (ImageTexture? Sheet, bool Directional) BattleUnitSheet(int unitIndex, ContentId unit, bool rear)
    {
        int pose = unitIndex * 2 + (rear ? 1 : 0);
        if (pose >= _unitSheetByPose.Length)
        {
            Array.Resize(ref _unitSheetByPose, Math.Max(pose + 1, Math.Max(16, _unitSheetByPose.Length * 2)));
        }

        ref var cached = ref _unitSheetByPose[pose];
        if (!cached.Resolved)
        {
            ImageTexture? directional = _sprites!.ForDirectionalUnit(unit, rear);
            cached = (directional ?? _sprites.ForUnit(unit), directional is not null, true);
        }
        return (cached.Sheet, cached.Directional);
    }

    /// <summary>Draws soldiers and generals as sprites, back to front, with arrows on top; positions are interpolated between ticks.</summary>
    private void DrawUnits(float alpha, BattleRelief? relief, Rect2 view)
    {
        Vector2 depth = Vector2.Down.Rotated(_viewYawRadians);
        Vector2 right = Vector2.Right.Rotated(_viewYawRadians);

        _fx.DrawSkills(this, ground: true, relief, _zoom);
        _fx.DrawSpellMarks(this);
        _fx.DrawMarchDust(this, view, relief, _viewYawRadians);
        _playerCommanderBadgeAt = null;
        _drawOrder.Clear();
        bool sunlit = relief is not null && !GameOptions.LowGraphics && _zoom >= CrowdZoom && World.Soldiers.Length <= 1500;
        var shadowLight = _feet!.Begin(sunlit ? BattleLighting.At(_hour, World.Weather) : null, right, depth);
        relief?.BeginTerrainTroops();
        if (CampaignHandoff.Rally != null) DrawGrainCart(relief);
        BattleRelief? siege = relief?.HasSiegeWalls == true ? relief : null;
        BattleRelief? scenery = _zoom >= 1f ? relief : null;
        bool perspective = relief?.HasPerspective == true;
        int visibleSoldiers = 0;
        ReadOnlySpan<Soldier> soldiers = World.Soldiers;
        if (_soldierDrawPoses.Length < soldiers.Length)
        {
            _soldierDrawPoses = new SoldierDrawPose[soldiers.Length];
        }

        IReadOnlyList<Squad> squads = World.Squads;
        if (_visibleSquadForOverlay.Length < squads.Count)
        {
            _visibleSquadForOverlay = new bool[squads.Count];
        }
        else
        {
            Array.Clear(_visibleSquadForOverlay, 0, squads.Count);
        }
        if (_squadDrawFacing.Length < squads.Count)
        {
            _squadDrawFacing = new SquadDrawFacing[squads.Count];
        }
        for (int i = 0; i < squads.Count; i++)
        {
            Squad squad = squads[i];
            var facing = new Vector2((float)squad.FacingCos.ToDouble(), (float)squad.FacingSin.ToDouble());
            _squadDrawFacing[i] = new SquadDrawFacing(_previewRear || facing.Dot(depth) < 0f,
                facing.Dot(right) >= 0f, Unseen(squad));
        }

        for (int i = 0; i < soldiers.Length; i++)
        {
            ref readonly Soldier soldier = ref soldiers[i];
            if (soldier.State == SoldierState.Fled)
            {
                continue;
            }

            Vector2 where = _fx.SoldierAt(i, alpha);
            if (!view.HasPoint(where))
            {
                continue;
            }

            Vector2 projected = where;
            if (perspective)
            {
                projected = relief!.ProjectGroundFoot(where);
                if (!relief.ProjectedSpriteInView(projected, 58f))
                {
                    continue;
                }
            }

            // The crowd switch uses how many soldiers are in view, including those hidden from this side.
            visibleSoldiers++;
            if (soldier.IsAlive && _squadDrawFacing[soldier.SquadId].Concealed)
            {
                continue;
            }

            if (soldier.State == SoldierState.Fighting)
            {
                _visibleSquadForOverlay[soldier.SquadId] = true;
            }
            Vector2 feet = perspective ? where : where.Round();
            bool terrainDepth = UsesTerrainDepth(feet);
            if (!terrainDepth && relief is not null)
            {
                // The visibility check already projected this interpolated foot in perspective.
                feet = perspective ? projected : relief.ProjectGroundFoot(feet);
            }
            _soldierDrawPoses[i] = new SoldierDrawPose(feet, terrainDepth);
            if (soldier.IsAlive)
            {
                UnitType unit = World.UnitTypeAt(soldier.UnitIndex);
                FootShadowStyle shadowStyle = unit.Sprite.Mount is null ? FootShadowStyle.Foot : FootShadowStyle.Mounted;
                if (UsesCompactHorseWedge(squads[soldier.SquadId], unit))
                {
                    shadowStyle = FootShadowStyle.HorseWedge;
                }

                var (shadow, anchor) = FootShadow(soldier.Side, shadowStyle, relief is not null);
                Color tint = soldier.State == SoldierState.Routing ? new Color(1f, 1f, 1f, 0.45f) : Colors.White;
                float sizeFactor = shadowStyle == FootShadowStyle.Foot ? 1f : 1.25f;
                bool cast = shadowLight.HasValue && !squads[soldier.SquadId].Hidden && unit.Sprite.Body != "none";
                if (terrainDepth)
                {
                    if (cast) relief!.CastTroopShadow(shadowLight!.Value, feet, sizeFactor, tint.A);
                    relief!.AddTerrainFootMark(shadow, anchor, feet, tint);
                }
                else
                {
                    Vector2 screenFeet = new(feet.Dot(right), feet.Dot(depth));
                    if (cast) _feet.Cast(screenFeet, sizeFactor, tint.A);
                    _feet.Add(shadow, screenFeet - anchor, tint);
                }
            }

            // Corpses lie under the living.
            _drawOrder.Add((where.Dot(depth) - (soldier.State == SoldierState.Dead ? 100000 : 0), 0, i));
        }

        for (int i = 0; i < _battleCompanions.Count; i++)
        {
            if (!BattleCompanionPose(i, alpha, out var companion) || !view.HasPoint(companion.Feet)
                || perspective && !relief!.GroundSpriteInView(companion.Feet, 58f)) continue;
            bool terrain = UsesTerrainDepth(companion.Feet);
            var (shadow, anchor) = FootShadow(LocalSide, FootShadowStyle.Foot, relief is not null);
            if (terrain)
            {
                if (shadowLight is { } shade) relief!.CastTroopShadow(shade, companion.Feet, 1.18f, 1f);
                relief!.AddTerrainFootMark(shadow, anchor, companion.Feet, Colors.White, alignToSlope: true);
                relief.AddTerrainTroop(companion.Sheet, companion.Source, companion.Feet, companion.Right,
                    Colors.White, CommanderDisplayScale, fallen: false, mark: BattleRelief.TroopMark.Companion);
                continue;
            }
            Vector2 foot = companion.Feet.Round();
            if (relief is not null) foot = relief.ProjectGroundFoot(foot);
            Vector2 screen = new(foot.Dot(right), foot.Dot(depth));
            _feet.Cast(screen, 1.18f, 1f);
            _feet.Add(shadow, screen - anchor, Colors.White);
            _flatCompanions[i] = companion with { Feet = foot };
            _drawOrder.Add((companion.Feet.Dot(depth), CompanionDrawKind, i));
        }
        for (int i = 0; i < World.Generals.Count; i++)
        {
            Vector2 p = _fx.GeneralAt(i, alpha);
            if (view.HasPoint(p) && (!perspective || relief!.GroundSpriteInView(p, 58f)))
            {
                if (shadowLight is { } shade && World.Generals[i].IsAlive)
                {
                    Vector2 feet = perspective ? p : p.Round();
                    if (UsesTerrainDepth(feet))
                    {
                        relief!.CastTroopShadow(shade, feet, 1.36f, 1f);
                    }
                    else
                    {
                        Vector2 screen = relief!.ProjectGroundFoot(feet);
                        _feet.Cast(new Vector2(screen.Dot(right), screen.Dot(depth)), 1.36f, 1f);
                    }
                }
                // In the flat view let the commander read in front of the nearest rank.
                float lead = InVanguard && i == LocalGeneralId && !World.IsSiege ? PixelsPerTile : 0f;
                _drawOrder.Add((p.Dot(depth) + (World.Generals[i].IsAlive ? lead : -100000), 1, i));
            }
        }

        _feet.End();

        if (_decor is not null)
        {
            // Scatter sorts by world Y. The relief pass removes modeled pieces without changing that order.
            int first = 0;
            int past = _decor.Count;
            while (first < past)
            {
                int middle = first + (past - first) / 2;
                if (_decor[middle].Feet.Y < view.Position.Y)
                {
                    first = middle + 1;
                }
                else
                {
                    past = middle;
                }
            }

            float bottom = view.End.Y;
            for (int i = first; i < _decor.Count && _decor[i].Feet.Y < bottom; i++)
            {
                Vector2 feet = _decor[i].Feet;
                if (view.HasPoint(feet) && (!perspective || relief!.GroundSpriteInView(feet, 72f)))
                {
                    _drawOrder.Add((feet.Dot(depth), 2, i));
                }
            }
        }

        _drawOrder.Sort();

        if (!ReferenceEquals(_unitSheetWorld, World))
        {
            _unitSheetWorld = World;
            Array.Clear(_unitSheetByPose);
        }
        int size = _sprites!.FrameSize;
        bool crowd = UseCrowd(visibleSoldiers);
        if (crowd)
        {
            _crowd!.Begin(size, right);
        }
        else if (_crowd!.Drawn > 0)
        {
            _crowd.Clear();
        }

        foreach ((float _, int kind, int index) in _drawOrder)
        {
            if (kind == CompanionDrawKind)
            {
                DrawFlatCompanion(_flatCompanions[index]);
                continue;
            }
            if (kind == 2)
            {
                GroundArt.Decoration piece = _decor![index];
                Vector2 foot = relief?.ProjectGroundFoot(piece.Feet) ?? piece.Feet;
                float sizeScale = perspective ? relief!.PerspectiveScaleAt(piece.Feet) : 1f;
                if (_viewYawRadians == 0f && !perspective)
                {
                    DrawTextureRectRegion(_ground!.SheetOf(piece), new Rect2(piece.Destination.Position + foot - piece.Feet,
                        piece.Destination.Size), piece.Source);
                }
                else
                {
                    DrawSetTransform(foot, _viewYawRadians, Vector2.One * sizeScale);
                    DrawTextureRectRegion(_ground!.SheetOf(piece),
                        new Rect2(piece.Destination.Position - piece.Feet, piece.Destination.Size), piece.Source);
                    DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
                }
                continue;
            }

            if (kind == 0)
            {
                ref readonly Soldier soldier = ref soldiers[index];
                Squad squad = squads[soldier.SquadId];
                SquadDrawFacing facing = _squadDrawFacing[soldier.SquadId];
                SoldierDrawPose pose = _soldierDrawPoses[index];
                UnitType unit = World.UnitTypeAt(soldier.UnitIndex);
                var (sheet, directional) = BattleUnitSheet(soldier.UnitIndex, unit.Id, facing.Rear);
                float displayScale = SoldierDisplayScale(squad, unit, directional);
                Vector2 p = pose.Feet;
                bool faceRight = soldier.State == SoldierState.Routing ? soldier.Side != 0 : facing.Right;
                int frame = SoldierFrame(in soldier, unit, index);
                if (directional)
                {
                    frame = PreviewFrame(frame, in soldier, unit, index, alpha, displayScale);
                }
                else if (frame is >= 1 and <= 4)
                {
                    frame = _fx.SoldierWalkFrame(index, alpha, Math.Max(1f, displayScale), soldier.Id & 3, directional: false);
                }
                Color tint = soldier.State == SoldierState.Routing ? new Color(1, 1, 1, 0.8f) : Colors.White;
                if (squad.Hidden && soldier.IsAlive)
                {
                    // Our own men lying in the woods: drawn faint, the way the enemy does not see them at all.
                    tint = new Color(0.75f, 0.85f, 0.75f, 0.5f);
                }
                else if (!pose.TerrainDepth && relief is not null && LocalSide >= 0 && soldier.IsAlive && unit.Sprite.Body != "none")
                {
                    // Borrow a little sky or warm bounce where the canvas sprites meet the relief ranks.
                    var reflected = soldier.Side == LocalSide ? new Color(1.035f, 1.17f, 1.24f) : new Color(1.19f, 1.075f, 1.025f);
                    tint *= reflected;
                }
                float flash = _fx.Flash(index);
                if (sheet is not null && pose.TerrainDepth)
                {
                    Color shown = flash > 0 ? tint.Lerp(new Color(2.4f, 2.2f, 2.0f, tint.A), flash) : tint;
                    relief!.AddTerrainTroop(sheet, _sprites.FrameRect(frame, sheet, soldier.Id), p, faceRight,
                        shown, displayScale, !soldier.IsAlive,
                        mark: LocalSide < 0 || squad.Hidden || unit.Sprite.Body == "none" ? BattleRelief.TroopMark.None
                            : soldier.Side == LocalSide ? BattleRelief.TroopMark.Ally : BattleRelief.TroopMark.Foe);
                    continue;
                }
                if (crowd)
                {
                    // The host: one instance in its sheet's batch, a blow shown as a flash without the knock-back.
                    if (sheet is not null)
                    {
                        Color shown = flash > 0 ? tint.Lerp(new Color(2.4f, 2.2f, 2.0f, tint.A), flash) : tint;
                        _crowd.Add(sheet, p, frame, soldier.Id, faceRight, shown, displayScale);
                    }

                    continue;
                }

                if (flash > 0)
                {
                    tint = tint.Lerp(new Color(2.4f, 2.2f, 2.0f, tint.A), flash);
                    if (soldier.IsAlive)
                    {
                        // Knocked back a pixel from the blow for the first half of the flash.
                        p.X += flash > 0.5f ? (faceRight ? -1 : 1) : 0;
                    }
                }

                DrawSprite(sheet, p, frame, faceRight, size, tint, soldier.Id, displayScale);
            }
            else
            {
                General general = World.Generals[index];
                ContentId culture = _sideCulture[general.Side];
                (bool rear, bool faceRight) = PresentedGeneralFacing(general);
                ImageTexture? directional = null;
                int look = general.Id;
                ImageTexture? personal = general.FieldCorps == 0
                    ? SideCommander(general.Side, rear, out directional, out look) : null;
                if (personal is null && directional is null)
                {
                    directional = _sprites.ForDirectionalGeneral(culture, rear);
                    look = general.Id;
                }

                ImageTexture? sheet = directional ?? personal ?? _sprites.ForGeneral(culture);
                Vector2 p = _fx.GeneralAt(index, alpha);
                if (!perspective)
                {
                    p = p.Round();
                }
                int frame = GeneralFrame(general, index);
                if (directional is not null)
                {
                    frame = DirectionalGeneralFrame(frame, general, index, alpha);
                }
                else if (frame is >= 1 and <= 4)
                {
                    frame = _fx.GeneralWalkFrame(index, alpha, directional: false);
                }
                Color generalTint = general.Blocking ? new Color(1.3f, 1.3f, 1.3f) : Colors.White;
                float generalFlash = _fx.GeneralFlash(index);
                if (generalFlash > 0)
                {
                    generalTint = generalTint.Lerp(new Color(2.4f, 1.6f, 1.6f), generalFlash);
                }

                float markerScale = perspective ? Mathf.Clamp(relief!.PerspectiveScaleAt(p), 0.35f, 1.4f) : 1f;
                float hud = -(directional is null ? 30f : 40f) * CommanderDisplayScale;
                bool terrainTroop = sheet is not null && UsesTerrainDepth(p);
                if (terrainTroop)
                {
                    Rect2 region = directional is null ? _sprites.FrameRect(frame) : _sprites.FrameRect(frame, sheet!, look);
                    if (general.IsAlive)
                    {
                        var (mark, centre) = CommanderFootMark(general.Side, index == LocalGeneralId);
                        relief!.AddTerrainFootMark(mark, centre, p, Colors.White, alignToSlope: true);
                    }
                    relief!.AddTerrainTroop(sheet!, region, p, faceRight, generalTint, CommanderDisplayScale, !general.IsAlive,
                        vanguard: InVanguard && index == LocalGeneralId && !World.IsSiege,
                        mark: LocalSide < 0 ? BattleRelief.TroopMark.None : index == LocalGeneralId ? BattleRelief.TroopMark.Hero
                            : general.Side == LocalSide ? BattleRelief.TroopMark.Ally : BattleRelief.TroopMark.Foe);
                    p = relief.ProjectBattleFoot(p);
                }
                else if (relief is not null)
                {
                    p = relief.ProjectGroundFoot(p);
                }

                if (general.IsAlive && general.InDuel && index < general.DuelWith)
                {
                    // The ring the soldiers leave around two generals in single combat.
                    Vector2 foe = PresentedBattleFoot(_fx.GeneralAt(general.DuelWith, alpha)).Round();
                    Vector2 middle = ((p + foe) / 2f).Round();
                    float radius = (p - foe).Length() / 2f + 14f;
                    float beat = 0.55f + 0.25f * MathF.Sin((float)Time.GetTicksMsec() / 140f);
                    DrawArc(middle, radius, 0, Mathf.Tau, 40, new Color(1f, 0.88f, 0.45f, beat), 2f);
                    DrawArc(middle, radius + 4f, 0, Mathf.Tau, 40, new Color(1f, 0.88f, 0.45f, beat * 0.35f), 1f);
                }

                if (general.IsAlive)
                {
                    // A soft shadow and a faint ring mark the general on a crowded field.
                    if (!terrainTroop)
                    {
                        DrawRect(new Rect2(p.X - 6, p.Y - 1, 12, 2), new Color(0f, 0f, 0f, 0.35f));
                        DrawArc(p, 9f * markerScale, 0, Mathf.Tau, 16, new Color(_sideAccent[general.Side], 0.45f), 1f);
                    }
                    if (general.FieldCorps > 0)
                    {
                        DrawFieldOfficerPennant(p, general, markerScale, hud);
                    }
                }

                if (!terrainTroop)
                {
                    DrawSprite(sheet, p, frame, faceRight, size, generalTint, directional is null ? -1 : look, CommanderDisplayScale);
                }
                if (general.IsAlive)
                {
                    Color color = _sideAccent[general.Side];
                    float hp = (float)general.Hp / general.Stats.Hp;
                    float stamina = (float)general.Stamina.ToDouble() / general.Stats.MaxStamina;
                    DrawSetTransform(p, _viewYawRadians, Vector2.One * markerScale);
                    if (!InVanguard || index != LocalGeneralId)
                    {
                        DrawRect(new Rect2(-8, hud, 16, 2), Outline);
                        DrawRect(new Rect2(-8, hud, 16 * hp, 2), HpColor);
                        DrawRect(new Rect2(-8, hud + 3, 16, 2), Outline);
                        DrawRect(new Rect2(-8, hud + 3, 16 * stamina, 2), StaminaColor);
                    }
                    if (index == LocalGeneralId)
                    {
                        Vector2 offset = new(0f, hud * markerScale - 7f / _zoom);
                        _playerCommanderBadgeAt = p + offset.Rotated(_viewYawRadians);
                    }
                    else
                    {
                        DrawRect(new Rect2(-2, hud - 6, 4, 5), color);
                    }

                    DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
                    if (general.RallyCooldown > BattleWorld.RallyCooldownTicks - 12)
                    {
                        // The 「집결」 shout: a ring that races out to the eight-tile earshot and fades.
                        float t = (BattleWorld.RallyCooldownTicks - general.RallyCooldown) / 12f;
                        DrawArc(p + new Vector2(0, -12), 6 + 8 * 16 * t, 0, Mathf.Tau, 32, new Color(color, 1 - t), 1);
                    }
                }
            }
        }

        if (crowd)
        {
            _crowd.Commit();
        }
        relief?.CommitTerrainTroops();

        foreach (Projectile projectile in World.Projectiles)
        {
            Vector2 groundOrigin = ToPixels(projectile.Origin);
            Vector2 groundTarget = ToPixels(projectile.Target);
            Vector2 origin = PresentedBattleFoot(groundOrigin);
            Vector2 landing = PresentedBattleFoot(groundTarget);
            Vector2 path = landing - origin;
            Vector2 direction = path.Normalized();
            // Arrows arc: lift them in the middle of the flight; the flight is read off the clock so it is smooth between ticks.
            float t = Mathf.Clamp(1f - (projectile.TicksLeft - alpha) / System.Math.Max(1, projectile.TotalTicks), 0f, 1f);
            Vector2 from = origin.Lerp(landing, t);
            if (!view.HasPoint(from))
            {
                continue;
            }

            float arcHeight = Mathf.Min(24f, groundOrigin.DistanceTo(groundTarget) / 8f);
            float lift = 4f * t * (1f - t) * arcHeight;
            Vector2 lifted = (from - depth * lift).Round();
            if (_fxArt is { } art)
            {
                // The painted arrow follows the arc: nose up on the way out, down as it falls.
                float rise = 4f * (1f - 2f * t) * arcHeight;
                Vector2 heading = path - depth * rise;
                string name = projectile.Flaming ? "fire_arrow" : "arrow";
                int frame = art.FrameAt(name, Time.GetTicksMsec() / 1000f, loop: true);
                art.DrawTurned(this, name, frame, lifted + direction * 2, heading.Angle(), Colors.White);
            }
            else
            {
                DrawLine(lifted, lifted + direction * 5, projectile.Flaming ? FireArrowColor : ArrowColor);
                if (projectile.Flaming)
                {
                    DrawRect(new Rect2(lifted + direction * 5 - new Vector2(1, 1), new Vector2(2, 2)), FlameColors[(int)(Time.GetTicksMsec() / 60) % FlameColors.Length]);
                }
            }

            Vector2 shadow = groundOrigin.Lerp(groundTarget, t);
            shadow = PresentedBattleFoot(shadow);
            DrawRect(new Rect2(shadow.Round() + new Vector2(-1, -1), new Vector2(2, 1)), new Color(0f, 0f, 0f, 0.25f));
        }

        DrawSiegeEquipmentEffects();
        _fx.Draw(this, PixelFont.Small, _viewYawRadians, relief, _zoom);

        bool UsesTerrainDepth(Vector2 point) =>
            perspective || siege?.NearSiegeWall(point) == true || relief?.NearGroundRelief(point) == true || scenery?.NearTroopCover(point) == true;
    }

    /// <summary>
    /// True when the host is drawn in batches (<see cref="CrowdLayer"/>) instead of one sprite at a time: zoomed out,
    /// or so many men on screen that single sprites would cost the frame. Close in and thinly peopled, every soldier
    /// keeps his knock-back and his place among the trees.
    /// </summary>
    private bool UseCrowd(int visibleSoldiers) => _crowdForced ?? (_zoom < CrowdZoom || visibleSoldiers > CrowdSoldiers);

    private static readonly string[] CorpsNumbers = ["1", "2", "3", "4", "5"];

    private void DrawFieldOfficerPennant(Vector2 foot, General officer, float perspectiveScale, float hud)
    {
        float scale = Mathf.Max(1f, 0.8f / _zoom) * perspectiveScale;
        DrawSetTransform(foot.Round(), _viewYawRadians, Vector2.One * scale);
        var badge = new Rect2(11f, hud - 5f, 12f, 12f);
        DrawRect(badge, new Color(0.11f, 0.10f, 0.09f, 0.93f));
        DrawRect(badge, _sideAccent[officer.Side], filled: false);
        DrawString(PixelFont.Small, badge.Position + new Vector2(3f, 9f), CorpsNumbers[officer.FieldCorps - 1],
            fontSize: 9, modulate: UiPalette.GoldHi);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>
    /// The chibi of the campaign general leading one side, dressed like their portrait (CommanderArt), or null in a
    /// skirmish or when the side has no named general.
    /// </summary>
    private ImageTexture? SideCommander(int side, bool rear, out ImageTexture? directional, out int look)
    {
        directional = null;
        look = 0;
        if (CampaignHandoff.Run is not { } run || CampaignHandoff.ArmyOnSide(side) is not { General: >= 0 } army
            || run.World.CharacterById(army.General) is not { } person)
        {
            return null;
        }

        directional = _sprites?.Commanders.DirectionalCommander(run.World, person, rear);
        look = CommanderArt.DirectionalVariant(run.World, person);
        return directional is null ? _sprites?.Commanders.Of(run.World, person) : null;
    }

    /// <summary>
    /// Lights the field for this frame: burning woods flicker orange, a skill going off flares in its culture's colour,
    /// and after dark every general carries a torch. Brighter the darker the hour, faint at noon.
    /// </summary>
    private void UpdateLights()
    {
        if (_lights is null || World is null)
        {
            return;
        }

        Color day = Daylight.FieldTint(_hour);
        float dark = Mathf.Clamp(1f - (day.R + day.G + day.B) / 3f, 0f, 1f);
        float strength = 0.25f + 1.2f * dark;
        bool steady = UiFx.Still || GameOptions.ReduceCameraMotion;
        float seconds = steady ? 0f : (float)Time.GetTicksMsec() / 1000f;
        float alpha = _session!.TickFraction;
        Rect2 view = BattleRenderBounds();
        _lights.Begin(view);
        AddFireLights(World.Fires, view, seconds, strength);

        foreach ((Vector2 at, Color colour, float through) in _fx.SkillLights())
        {
            float swell = MathF.Sin(Mathf.Clamp(through, 0f, 1f) * MathF.PI);
            _lights.Add(PresentedBattleFoot(at), colour.Lightened(0.2f), (0.15f + 0.25f * strength) * swell, 1.8f);
        }

        if (Daylight.IsNight(_hour))
        {
            _groundLayer?.Relief?.LightFordWaymarks(_lights, seconds);
            Vector2 up = Vector2.Up.Rotated(_viewYawRadians);
            if (World.GuardCart)
            {
                Vector2 axle = ToPixels(BattleWorld.CartPosition);
                Vector2 cart = PresentedBattleFoot(axle);
                bool wreck = World.IsOver && World.Winner != 0;
                Color glow = wreck ? new Color("#cc9678")
                    : World.CartDangerTicks > 0 ? new Color("#ff6e36") : new Color("#ffd582");
                _lights.Add(cart + up * 12f, glow,
                    strength * (wreck ? .47f : 1.04f), 2.04f, axle);
            }
            // Project each torch once, using the same feet as the bearer.
            // Standards share the bounded pool with captains, fire and skills.
            for (int i = 0; i < World.Generals.Count; i++)
            {
                if (!World.Generals[i].IsAlive) continue;
                Vector2 feet = _fx.GeneralAt(i, alpha);
                Vector2 foot = PresentedBattleFoot(feet);
                float pulse = steady ? 1f : 1f + .045f * MathF.Sin(seconds * 7f + i * 2.1f);
                _lights.Add(foot + up * 11f, new Color(1f, .76f, .44f), strength * .98f, 2.04f, feet, pulse);
            }
            foreach (Squad squad in World.Squads)
            {
                if (Unseen(squad) || !TryStandardPosition(squad, out Vector2 pole, out float scale, out Vector2 feet)) continue;
                _lights.Add(pole + up * (9f * scale), new Color(1f, .85f, .58f), strength * .64f, 1.8f * scale, feet);
            }
        }

        _lights.End(_groundLayer?.Relief);
    }

    private Rect2 BattleRenderBounds()
    {
        Vector2 half = BattleViewHalfExtent();
        return new Rect2(_camera!.GetScreenCenterPosition() - half, half * 2f);
    }

    private Rect2 ExpandedGroundView(BattleRelief relief)
    {
        if (relief.HasPerspective)
        {
            return relief.PerspectiveGroundBounds().Grow(relief.ReliefMargin + 48f);
        }
        Vector2 centre = _camera!.GetScreenCenterPosition();
        Vector2 half = GetViewportRect().Size / (2f * _zoom);
        Vector2 right = Vector2.Right.Rotated(_viewYawRadians) * half.X;
        Vector2 down = relief.ExpandBattleDepth(Vector2.Down.Rotated(_viewYawRadians) * half.Y);
        Vector2 extent = right.Abs() + down.Abs();
        return new Rect2(centre - extent, extent * 2f).Grow(relief.ReliefMargin);
    }

    private void AddFireLights(BattleFire fires, Rect2 view, float seconds, float strength)
    {
        IReadOnlyList<int> burning = fires.Burning;
        if (burning.Count == 0)
        {
            return;
        }

        // A representative light in each region spreads the budget across the visible front.
        const float scale = 2.2f;
        const int columns = 4;
        const int rows = 2;
        float radius = BattleLights.GlowRadius * scale;
        Rect2 litView = (_groundLayer?.Relief is { } relief ? ExpandedGroundView(relief) : view).Grow(radius);
        Vector2 centre = view.GetCenter();
        Vector2 half = GetViewportRect().Size / (2f * _zoom);
        Vector2 band = half * 2f / new Vector2(columns, rows);
        Vector2 right = Vector2.FromAngle(_viewYawRadians);
        Vector2 down = new(-right.Y, right.X);
        Vector2 lightReach = half + Vector2.One * radius;
        Span<int> nearest = stackalloc int[columns * rows];
        Span<float> bestDistance = stackalloc float[columns * rows];
        nearest.Fill(-1);
        bestDistance.Fill(float.PositiveInfinity);
        int size = fires.Size;
        int past = LastFireRow(litView, size);
        for (int i = FirstFireCell(burning, litView, size); i < burning.Count && burning[i] < past; i++)
        {
            int cell = burning[i];
            Vector2 at = FireCentre(cell, size);
            if (!litView.HasPoint(at))
            {
                continue;
            }

            // Allocate lights in the rotated screen rectangle. The world rectangle only narrows the scan.
            Vector2 offset = PresentedBattleFoot(at) - centre;
            Vector2 local = new(offset.Dot(right), offset.Dot(down));
            if (Mathf.Abs(local.X) > lightReach.X || Mathf.Abs(local.Y) > lightReach.Y)
            {
                continue;
            }

            Vector2 region = (local + half) / band;
            int col = Math.Clamp((int)region.X, 0, columns - 1);
            int row = Math.Clamp((int)region.Y, 0, rows - 1);
            int bucket = row * columns + col;
            float distance = (region - new Vector2(col + 0.5f, row + 0.5f)).LengthSquared();
            if (distance < bestDistance[bucket])
            {
                nearest[bucket] = cell;
                bestDistance[bucket] = distance;
            }
        }

        foreach (int cell in nearest)
        {
            if (cell >= 0)
            {
                float flicker = 0.85f + 0.15f * MathF.Sin(seconds * 11f + cell) * MathF.Sin(seconds * 7.3f + cell * 0.7f);
                _lights!.Add(PresentedBattleFoot(FireCentre(cell, size)), new Color(1f, 0.55f, 0.22f), strength * 1.1f * flicker, scale);
            }
        }
    }

    private static Vector2 FireCentre(int cell, int size) =>
        new((cell % size + 0.5f) * PixelsPerTile, (cell / size + 0.5f) * PixelsPerTile);

    private enum FootShadowStyle
    {
        Foot,
        Mounted,
        HorseWedge,
    }

    private readonly Dictionary<(int Side, FootShadowStyle Style, bool Relief), (ImageTexture Texture, Vector2 Anchor)> _footShadows = new();
    private FootLayer? _feet;
    private FxArt? _bannerArt;

    /// <summary>
    /// The charge a side flies: its realm's when the battle came from the campaign, else its culture's favourite (the
    /// right side takes the second when both share a culture).
    /// </summary>
    /// <summary>The campaign army fighting on a side, when the battle came from the campaign.</summary>
    private static Hanul.Sim.Campaign.Army? CampaignArmy(int side)
    {
        if (CampaignHandoff.Active && CampaignHandoff.Run is { } run && CampaignHandoff.Battle is { } battle)
        {
            return run.World.ArmyById((side == 0) == CampaignHandoff.ArmyBOnLeft ? battle.ArmyB : battle.ArmyA);
        }

        return null;
    }

    private int SideCharge(int side, ContentId culture)
    {
        if (CampaignHandoff.Active && CampaignHandoff.Run is { } run && CampaignHandoff.Battle is { } battle)
        {
            int army = (side == 0) == CampaignHandoff.ArmyBOnLeft ? battle.ArmyB : battle.ArmyA;
            int faction = run.World.ArmyById(army)?.Faction ?? -1;
            return Heraldry.Shared.ChargeForSide(run.World, faction, culture, side);
        }

        bool shared = _sideCulture.TryGetValue(1 - side, out ContentId other) && other == culture;
        return Heraldry.Shared.ChargeForSide(null, -1, culture, shared ? side : 0);
    }
    private float _wet;
    private float _snowCover;
    private bool _settleStarted;
    private BattleLights? _lights;

    // A dim contact patch and two broken arcs lie in the soil, below the sprite and the fog.
    private readonly Dictionary<(int Side, bool Player), ImageTexture> _commanderMarks = new();

    private (ImageTexture, Vector2) CommanderFootMark(int side, bool player)
    {
        const int size = 23;
        Vector2 centre = Vector2.One * (size * 0.5f);
        if (_commanderMarks.TryGetValue((side, player), out ImageTexture? cached))
            return (cached, centre);

        using Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var trim = player ? UiPalette.GoldHi : _sideAccent[side];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 d = new(x - size / 2, y - size / 2);
                float arc = 1f - Mathf.SmoothStep(0.25f, 1.25f, Mathf.Abs(d.Length() - 9f));
                float shade = 1f - Mathf.SmoothStep(1f, 7.5f, new Vector2(d.X, d.Y * 1.32f).Length());
                image.SetPixel(x, y, arc > 0 && Math.Abs(d.X) >= 2f
                    ? new Color(trim, arc * (player ? 0.85f : 0.58f))
                    : new Color(0.04f, 0.08f, 0.13f, shade * 0.62f));
            }
        }
        return (_commanderMarks[(side, player)] = ImageTexture.CreateFromImage(image), centre);
    }

    /// <summary>Ground shadows with friend-or-foe marks.</summary>
    private (ImageTexture Texture, Vector2 Anchor) FootShadow(int side, FootShadowStyle style, bool relief)
    {
        if (_footShadows.TryGetValue((side, style, relief), out var cached))
        {
            return cached;
        }

        string[] rows = relief ? style switch
        {
            FootShadowStyle.HorseWedge => ["....fffff....", "..fsssssssf..", ".rsssssssssr.", "..fsssssssf..", "....fffff...."],
            FootShadowStyle.Mounted => ["....fffffffff....", "..ffsssssssssff..", ".rfsssssssssssfr.", "..ffsssssssssff..", "....fffffffff...."],
            _ => ["....fffff....", "..ffsssssff..", ".rfsssssssfr.", "..ffsssssff..", "....fffff...."],
        } : style switch
        {
            FootShadowStyle.HorseWedge => new[] { "....sssss....", "..sssssssss..", ".rrsssssssrr.", "..sssssssss..", "....sssss...." },
            FootShadowStyle.Mounted => new[] { "...rrrrrrrrrrr...", ".rrsssssssssssrr.", "rssssssssssssssr", ".rrsssssssssssrr.", "...rrrrrrrrrrr..." },
            _ => new[] { "...rrrrrrr...", ".rrsssssssrr.", "rsssssssssssr", ".rrsssssssrr.", "...rrrrrrr..." },
        };
        // HD-2D uses small team-colour tabs at the ends of soft contact shadows.
        float rimAlpha = relief ? 0.56f : style == FootShadowStyle.HorseWedge ? 0.52f : 0.8f;
        Color rim = side == LocalSide ? new Color(0.36f, 0.66f, 1f, rimAlpha) : new Color(0.95f, 0.3f, 0.25f, rimAlpha);
        var shade = new Color(0.08f, 0.06f, 0.1f, 0.38f);
        var edge = new Color(shade, 0.16f);
        int width = rows.Max(r => r.Length);
        var image = Image.CreateEmpty(width, rows.Length, false, Image.Format.Rgba8);
        for (int y = 0; y < rows.Length; y++)
        {
            for (int x = 0; x < rows[y].Length; x++)
            {
                image.SetPixel(x, y, rows[y][x] switch { 'r' => rim, 's' => shade, 'f' => edge, _ => Colors.Transparent });
            }
        }

        var shadow = (ImageTexture.CreateFromImage(image), new Vector2(width / 2, relief ? rows.Length * 0.5f : rows.Length / 2 - 2));
        _footShadows[(side, style, relief)] = shadow;
        return shadow;
    }

    private static bool UsesCompactHorseWedge(Squad squad, UnitType unit) =>
        squad.Formation == FormationKind.Wedge
        && unit.Sprite.Mount is "small_horse" or "war_horse" or "barded_horse" or "desert_horse" or "steppe_horse"
        && unit.Sprite.Scale <= 1 && unit.Sprite.Body != "none";

    private static float SoldierDisplayScale(Squad squad, UnitType unit, bool hasDirectionalArt)
    {
        // These directional beasts already fill their frames. Keep the mammoth tallest and the crab low but wide.
        if (hasDirectionalArt)
        {
            switch (unit.Sprite.Mount)
            {
                case "steppe_mammoth":
                    return 1.5f;
                case "giant_crab":
                    return 1.25f;
                case "sangun_tiger":
                    return 1f;
                case "stone_lion" or "moss_troll" or "dune_scorpion" or "great_serpent":
                    return 1.125f;
            }
        }

        if (squad.Formation == FormationKind.Loose || unit.Sprite.Scale > 1 || unit.Sprite.Body == "none")
        {
            return unit.Sprite.Scale;
        }

        // The rank pitch stays one tile. Leave extra room between silhouettes in a horse wedge.
        if (UsesCompactHorseWedge(squad, unit))
        {
            return 0.70f;
        }

        return unit.Sprite.Mount is null ? FootSoldierDisplayScale : 0.82f;
    }

    private void DrawSprite(ImageTexture? sheet, Vector2 feet, int frame, bool faceRight, int size, Color modulate, int look = -1, float scale = 1f)
    {
        bool billboard = _viewYawRadians != 0f;
        if (billboard)
        {
            DrawSetTransform(feet, _viewYawRadians, Vector2.One);
            feet = Vector2.Zero;
        }
        if (sheet is null)
        {
            DrawRect(new Rect2(feet.X - 3, feet.Y - 8, 6, 10), modulate);
        }
        else
        {
            Rect2 src = look >= 0 ? _sprites!.FrameRect(frame, sheet, look) : _sprites!.FrameRect(frame);
            float shown = size * scale;
            var dst = new Rect2(feet.X - shown / 2f, feet.Y - shown + scale, faceRight ? shown : -shown, shown);
            DrawTextureRectRegion(sheet, dst, src, modulate);
        }
        if (billboard)
        {
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }

    // Frames of the generated sheets: see tools/Hanul.SpriteGen/SpriteComposer.FrameNames.
    private const int FrameWindup = 5;
    private const int FrameStrike = 6;
    private const int FrameDead = 7;
    private const int FrameFollow = 8;
    private const int FrameHit = 9;
    private const int FrameFall = 10;

    private int PreviewFrame(int frame, in Soldier soldier, UnitType unit, int index, float alpha, float displayScale) => frame switch
    {
        >= 1 and <= 4 => _fx.SoldierWalkFrame(index, alpha, Math.Max(1f, displayScale), soldier.Id & 3, directional: true),
        FrameWindup => 10 + Math.Clamp((unit.Stats.IsRanged ? 10 : 6) - soldier.Cooldown, 0, 5) / 2,
        FrameStrike => 13,
        FrameFollow => 14 + Math.Clamp((unit.Stats.IsRanged ? BattleWorld.RangedCooldownTicks : BattleWorld.MeleeCooldownTicks)
            - soldier.Cooldown - 2, 0, 4) / 2,
        FrameHit => 17,
        FrameFall => 18,
        FrameDead => 19,
        _ => 0,
    };

    private int DirectionalGeneralFrame(int frame, General general, int index, float alpha)
    {
        if (frame == FrameDead)
        {
            return 19;
        }

        for (int i = 0; i < general.Stats.Skills.Count && i < General.MaxSkills; i++)
        {
            int sinceCast = general.Stats.Skills[i].Cooldown * SimClock.BattleTicksPerSecond - general.SkillCooldowns[i];
            if (general.SkillCooldowns[i] > 0 && sinceCast is >= 0 and < 16)
            {
                return 9 + sinceCast / 2;
            }
        }

        return frame switch
        {
            >= 1 and <= 4 => _fx.GeneralWalkFrame(index, alpha, directional: true),
            FrameWindup => 11,
            FrameStrike => 13,
            FrameFollow => 14 + Math.Clamp(BattleWorld.SwingCooldownTicks - general.AttackCooldown - 3, 0, 5) / 2,
            FrameHit => 17,
            _ => 0,
        };
    }

    private int SoldierFrame(in Soldier soldier, UnitType unit, int index)
    {
        if (soldier.State == SoldierState.Dead)
        {
            // A quarter second toppling, then on the ground.
            return HasFrame(FrameFall) && _fx.SinceDeath(index) < 0.25f ? FrameFall : FrameDead;
        }

        bool ranged = unit.Stats.IsRanged;
        int cooldown = ranged ? BattleWorld.RangedCooldownTicks : BattleWorld.MeleeCooldownTicks;
        bool flinch = HasFrame(FrameHit) && _fx.Flash(index) > 0f;
        if (soldier.TargetId >= 0)
        {
            // Timing after the animators' rule that the anticipation outlasts the action: the blow itself is a snap of
            // two ticks, the follow-through eases back for five, and the wind-up is held for six before the next blow
            // (a bow is drawn for ten). A flinch interrupts anything but the blow.
            if (soldier.Cooldown > cooldown - 2)
            {
                return FrameStrike;
            }

            if (flinch)
            {
                return FrameHit;
            }

            if (soldier.Cooldown > cooldown - 7)
            {
                return HasFrame(FrameFollow) ? FrameFollow : FrameWindup;
            }

            if (soldier.Cooldown > 0 && soldier.Cooldown <= (ranged ? 10 : 6))
            {
                return FrameWindup;
            }
        }

        if (flinch)
        {
            return FrameHit;
        }

        if (_fx.SoldierIsMoving(index))
        {
            return 1;
        }

        return 0;
    }

    /// <summary>True when the loaded sheets carry the frame (older sheets stop at the dead frame).</summary>
    private bool HasFrame(int frame) => _sprites is not null && frame < _sprites.Frames.Count;

    private int GeneralFrame(General general, int index)
    {
        if (!general.IsAlive)
        {
            return FrameDead;
        }

        if (general.AttackCooldown > BattleWorld.SwingCooldownTicks - 3)
        {
            return FrameStrike;
        }

        if (general.AttackCooldown > BattleWorld.SwingCooldownTicks - 9)
        {
            return HasFrame(FrameFollow) ? FrameFollow : FrameWindup;
        }

        if (HasFrame(FrameHit) && _fx.GeneralFlash(index) > 0f)
        {
            return FrameHit;
        }

        return _fx.GeneralIsMoving(index) ? 1 : 0;
    }

    /// <summary>The general's key hints, from the player's bindings.</summary>
    private static string GeneralHints() => Loc.F(
        "{0}:이동|좌클릭:공격|우클릭:막기|{1}:돌진|{2}:집결|{3}/{4}:문화 기술|{5}:일기토",
        KeyBinds.MoveLabel(),
        KeyBinds.Label(KeyBinds.Of(GeneralKey.Dash)),
        KeyBinds.Label(KeyBinds.Of(GeneralKey.Rally)),
        KeyBinds.Label(KeyBinds.Of(GeneralKey.Skill1)),
        KeyBinds.Label(KeyBinds.Of(GeneralKey.Skill2)),
        KeyBinds.Label(KeyBinds.Of(GeneralKey.Duel)));

    /// <summary>The general's controls that have no button on screen (the skill slots and order bar carry the rest).</summary>
    private static string ShortGeneralHints() => Loc.F(
        "{0}:이동|좌클릭:공격|우클릭:막기|{1}:돌진|{2}:일기토",
        KeyBinds.MoveLabel(),
        KeyBinds.Label(KeyBinds.Of(GeneralKey.Dash)),
        KeyBinds.Label(KeyBinds.Of(GeneralKey.Duel)));

    private GeneralInputCommand SampleGeneralInput()
    {
        GeneralInputCommand? led = CommandTick();
        if (_commandMode)
        {
            // Commanding from above: the lieutenant moves and fights with the general, or he stands his ground.
            return led is not null ? led with { Buttons = led.Buttons | _tapButtons } : new GeneralInputCommand { Tick = 0, PlayerId = 0, Sequence = 0, GeneralId = LocalGeneralId, Move = FixVec2.Zero, Aim = FixVec2.UnitX, Buttons = _tapButtons };
        }

        General general = World.Generals[LocalGeneralId];
        var move = FixVec2.Zero;
        if (KeyBinds.Held(GeneralKey.Up))
        {
            move -= FixVec2.UnitY;
        }

        if (KeyBinds.Held(GeneralKey.Down))
        {
            move += FixVec2.UnitY;
        }

        if (KeyBinds.Held(GeneralKey.Left))
        {
            move -= FixVec2.UnitX;
        }

        if (KeyBinds.Held(GeneralKey.Right))
        {
            move += FixVec2.UnitX;
        }

        if (_viewYawRadians != 0f && move != FixVec2.Zero)
        {
            Vector2 screenMove = new((float)move.X.ToDouble(), (float)move.Y.ToDouble());
            Vector2 worldMove = screenMove.Rotated(_viewYawRadians);
            move = new FixVec2(Fix64.FromDouble(worldMove.X), Fix64.FromDouble(worldMove.Y));
        }
        FixVec2 aim = ToTiles(GroundUnder(GetGlobalMousePosition())) - general.Position;
        var buttons = _tapButtons;

        // Clicks on the HUD (squad cards, order buttons, skill slots) are not sword swings.
        bool mouseFree = !_swallowLeft && !MoveTargeting && !_panningBattle && GetViewport().GuiGetHoveredControl() is null;
        if ((mouseFree && Input.IsMouseButtonPressed(MouseButton.Left)) || GeneralHeld(GeneralKey.Attack))
        {
            buttons |= GeneralButtons.Attack;
        }

        if (mouseFree && !_swallowRight && Input.IsMouseButtonPressed(MouseButton.Right))
        {
            buttons |= GeneralButtons.Block;
        }

        if (GeneralHeld(GeneralKey.Dash))
        {
            buttons |= GeneralButtons.Dash;
        }

        if (GeneralHeld(GeneralKey.Rally))
        {
            buttons |= GeneralButtons.Rally;
        }

        if (GeneralHeld(GeneralKey.Skill1))
        {
            buttons |= GeneralButtons.Skill1;
        }

        if (GeneralHeld(GeneralKey.Skill2))
        {
            buttons |= GeneralButtons.Skill2;
        }

        if (GeneralHeld(GeneralKey.Duel))
        {
            buttons |= GeneralButtons.Duel;
        }

        if (TouchDeck.Portrait)
        {
            buttons |= _phoneStrike;
            _phoneStrike = GeneralButtons.None;
            if (!Input.IsMouseButtonPressed(MouseButton.Left)) aim = PhoneAim(general,move,buttons);
        }

        return new GeneralInputCommand
        {
            Tick = 0,
            PlayerId = 0,
            Sequence = 0,
            GeneralId = LocalGeneralId,
            Move = MeetStep(general, move, buttons),
            Aim = aim,
            Buttons = buttons,
        };
    }

    private Button? _selectAllSquads;
    private Label? _orderInputHint;
    private Button? _fireButton;
    private Button? _castButton;
    private Button? _followButton;
    private HBoxContainer? _formationRow;

    /// <summary>
    /// The squad order bar at the bottom right: every order the number and letter keys give, as buttons. Move arms a
    /// target so the next click on the field is where the squads go.
    /// </summary>
    private Control BuildOrderBar()
    {
        _orderPlate = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _orderPlate.AddThemeStyleboxOverride("panel", UiKit.Box("panel_glass", 3));
        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 2);
        _orderPlate.AddChild(rows);
        rows.AddChild(BuildRegroupedAction());
        rows.AddChild(BuildSquadCondition());
        rows.AddChild(BuildFieldScreen());
        rows.AddChild(BuildFieldScreenPostings());
        rows.AddChild(BuildMoveReceipt());
        rows.AddChild(BuildBattleGroupBar());
        _orderBar = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        _orderBar.AddThemeConstantOverride("separation", 2);
        rows.AddChild(_orderBar);
        _orderCaption = Widgets.Text(Loc.T("부대 명령"), TextStyle.Overlay, Vector2.Zero, color: UiPalette.GoldHi);
        _orderCaption.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _orderBar.AddChild(_orderCaption);
        _selectAllSquads = HotkeyButtons.ForId("battle.all");
        _selectAllSquads.Name = "SelectAllBattleSquads";
        _orderBar.AddChild(_selectAllSquads);
        _moveButton = HotkeyButtons.Make(Loc.T("이동"), keyCaption: Hotkeys.Caption("battle.move"));
        _moveButton.Name = "PickBattleMoveTarget";
        _moveButton.ToggleMode = true;
        _moveButton.TooltipText = Loc.T("누른 뒤 땅을 클릭하면 고른 부대가 그리로 간다, 우클릭 취소  [G: 마우스 쪽으로]");
        _moveButton.Pressed += ToggleMoveTarget;
        _orderBar.AddChild(_moveButton);
        _orderBar.AddChild(HotkeyButtons.ForId("battle.attack"));
        Button hold = HotkeyButtons.ForId("battle.hold");
        hold.TooltipText = Loc.T("적과 거리를 벌리고 장수 가까이에서 정지하면 사기를 더 빨리 회복한다");
        _orderBar.AddChild(hold);
        _orderBar.AddChild(HotkeyButtons.ForId("battle.retreat"));
        _fireButton = HotkeyButtons.ForId("battle.fire");
        _orderBar.AddChild(_fireButton);
        _castButton = HotkeyButtons.ForId("battle.cast");
        _orderBar.AddChild(_castButton);
        _followButton = HotkeyButtons.ForId("battle.follow");
        _followButton.Name = "FollowCommander";
        _orderBar.AddChild(_followButton);

        _orderInputHint = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiTheme.JourneySecondary,
            align: HorizontalAlignment.Right);
        _orderInputHint.Name = "BattleOrderInputHint";
        if (CanExtractFieldSquads)
            rows.AddChild(BuildExtractionRow(_orderInputHint));
        else
            rows.AddChild(_orderInputHint);

        var formations = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        formations.AddThemeConstantOverride("separation", 2);
        rows.AddChild(formations);
        _formationRow = formations;
        Label caption = Widgets.Text(Loc.T("진형"), TextStyle.Overlay, Vector2.Zero, color: UiPalette.Muted);
        caption.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        formations.AddChild(caption);
        foreach ((string id, FormationKind kind) in new[]
        {
            ("battle.line", FormationKind.Line),
            ("battle.column", FormationKind.Column),
            ("battle.loose", FormationKind.Loose),
            ("battle.square", FormationKind.Square),
            ("battle.crane", FormationKind.Crane),
            ("battle.wedge", FormationKind.Wedge),
        })
        {
            Button button = HotkeyButtons.ForId(id);
            button.TooltipText = FormationTip(kind) + $"  [{Hotkeys.Caption(id)}]";
            formations.AddChild(button);
        }

        return _orderPlate;
    }

    /// <summary>What a formation is good and bad at, in the numbers the battle uses, with the terms it names explained.</summary>
    private static string FormationTip(FormationKind kind) => kind switch
    {
        FormationKind.Line => Terms.Annotate(Loc.T("횡대: 넓고 얕은 세 줄, 기본 싸움꼴, 장단점 없음"), "측면"),
        FormationKind.Column => Terms.Annotate(Loc.T("종대: 네 명씩 길게, 10% 빠르게 걷지만 맞으면 피해 +1"), "측면"),
        FormationKind.Loose => Terms.Annotate(Loc.T("산개: 두 배로 벌려 선다, 화살을 3분의 2만 맞지만 맞붙으면 피해 +1"), "화살"),
        FormationKind.Square => Terms.Annotate(Loc.T("방진: 사방을 본다, 옆과 뒤가 없고 돌격을 반으로 꺾지만, 절반 속도에 화살을 더 맞는다"), "돌격", "화살"),
        FormationKind.Crane => Terms.Annotate(Loc.T("학익진: 날개를 앞으로 굽힌다, 날개 끝이 적의 옆을 치지만 가운데가 얇고 조금 느리다"), "측면"),
        FormationKind.Wedge => Terms.Annotate(Loc.T("어린진: 뾰족한 쐐기, 돌격 1.5배, 정면 피해 +1이지만 비스듬한 옆이 맞기 쉽다"), "돌격"),
        _ => FormationName(kind),
    };

    /// <summary>Keeps the order bar in the bottom-right corner and dims it while no squad is chosen.</summary>
    private void UpdateOrderBar()
    {
        if (_orderBar is null || _orderPlate is null)
        {
            return;
        }

        int fighting = 0;
        int moving = 0;
        int extracting = 0, leaving = 0;
        _selectedRouteCount = 0;
        bool hasArchers = false, hasCasters = false;
        if (_session is { Ready: true, AcceptsInput: true } && !World.IsOver)
        {
            foreach (Squad squad in OwnSelected())
            {
                UnitType unit = World.UnitTypeOf(squad);
                fighting++;
                if (squad.Order == SquadOrderKind.Extract)
                {
                    extracting++;
                    leaving += squad.Alive;
                }
                bool marching = squad.Order == SquadOrderKind.MoveTo;
                if (marching)
                    moving++;
                if (marching || _queue.Has(squad.Id))
                    _selectedRouteCount++;
                hasArchers |= unit.Stats.IsRanged;
                hasCasters |= unit.Spell is not null;
            }
        }

        CancelChangedMoveTarget();
        _moveButton?.SetPressedNoSignal(MoveTargeting);
        bool open = fighting > 0;
        if (_selectedSquadCameraButton is { } locate)
        {
            locate.Visible = open && !MoveTargeting;
            if (_extractButton is not null)
                UpdateColumnButton(locate, leaving);
        }

        // A routed selection can be inspected or rallied, and cannot act as a fighting formation.
        foreach (Node child in _orderBar.GetChildren())
        {
            if (child is Button button && button != _selectAllSquads)
            {
                button.Visible = open;
            }
        }

        if (_fireButton is not null)
            _fireButton.Visible = hasArchers;
        if (_castButton is not null)
            _castButton.Visible = hasCasters;

        if (_followButton is not null && open)
            _followButton.Visible = _session is { Ready: true } && LivingPlayerCommander() is not null;

        if (_formationRow is not null)
        {
            _formationRow.Visible = open;
        }

        UpdateBattleGroups(fighting);
        UpdateRegroupedAction();
        UpdateSquadCondition();
        RefreshFieldScreen();
        UpdateOrderReview(moving);
        UpdateMoveReceipt();
        bool hasCondition = _squadCondition is { Visible: true };
        _orderCaption!.Visible = open || !hasCondition;
        _orderCaption.Text = MoveTargeting ? Loc.F("{0}개 부대 이동, 목적지 선택", _moveTargetSquads.Count) : !open ? Loc.T("부대 선택")
            : fighting < _selectedSquads.Count ? Loc.F("{0}/{1}개 부대 지휘", fighting, _selectedSquads.Count) : SquadCountLabel(fighting);
        _orderInputHint!.Text = MoveTargeting ? Loc.T("목적지 클릭, Esc 취소")
            : !_commandMode ? Loc.T("Tab 지휘 모드")
            : open ? Loc.T("우클릭 이동, Shift+우클릭 예약") : Loc.T("클릭 또는 드래그로 부대 선택");
        if (_extractButton is { } extract)
        {
            extract.Disabled = !open || !CanExtractFieldSquads;
            if (extracting > 0 && !MoveTargeting)
                _orderInputHint.Text = Loc.F("{0}개 편대 이탈 중  다른 명령으로 취소", extracting);
        }
        _orderPlate.ResetSize();
        Vector2 size = _orderPlate.GetCombinedMinimumSize();
        _orderPlate.Size = size;
        _orderPlate.Position = new Vector2(640 - 3 - size.X, 360 - 3 - size.Y);
        bool fieldScreenActive = _fieldScreenPostingPanel is { Visible: true } || _fieldScreenThreatBar is { Visible: true };
        _orderPlate.Modulate = new Color(1f, 1f, 1f, open || hasCondition || _redeployRegrouped is { Visible: true } || fieldScreenActive ? 1f : 0.7f);
        PositionOrderReview();
    }

    private void ToggleMoveTarget()
    {
        _swallowLeft = true;
        if (MoveTargeting)
        {
            CancelMoveTarget(Loc.T("이동 취소"));
        }
        else if (_session is { Ready: true, AcceptsInput: true } && !World.IsOver)
        {
            _marchPreview = null;
            _moveTargetSquads.UnionWith(OwnSelected().Select(squad => squad.Id));
            if (MoveTargeting)
                _lastOrder = Loc.T("지형을 클릭해 목적지를 고릅니다. Esc로 취소합니다.");
        }
        UpdateOrderBar();
    }

    private void CancelMoveTarget(string message)
    {
        _moveTargetSquads.Clear();
        _lastOrder = message;
    }

    private bool CancelChangedMoveTarget()
    {
        if (!MoveTargeting)
            return false;

        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver)
        {
            _moveTargetSquads.Clear();
            return true;
        }
        if (_moveTargetSquads.SetEquals(OwnSelected().Select(squad => squad.Id)))
            return false;

        CancelMoveTarget(Loc.T("명령할 부대가 바뀌어 이동 지정을 취소했습니다."));
        return true;
    }

    private void OnSkillSlotClicked(int slot, MouseButton button)
    {
        if (button == MouseButton.Right)
        {
            _swallowRight = true;
            PinAbilityPreview(_pinnedAbilitySlot == slot ? -1 : slot);
            return;
        }

        TapSkill(slot);
    }

    /// <summary>A left click casts in live play and pins the range while paused.</summary>
    private void TapSkill(int slot)
    {
        _swallowLeft = true;
        if (_session is { Paused: true })
        {
            PinAbilityPreview(_pinnedAbilitySlot == slot ? -1 : slot);
            return;
        }

        _tapButtons |= slot switch
        {
            0 => GeneralButtons.Rally,
            1 => GeneralButtons.Skill1,
            2 => GeneralButtons.Skill2,
            _ => GeneralButtons.None,
        };
        _tapLeft = 0.15;
    }

    private static string SquadCountLabel(int count) => count == 1 ? Loc.T("부대 1개") : Loc.F("{0}개 부대", count);

    private void SelectOwnSquad(int index)
    {
        List<Squad> own = World.Squads.Where(s => s.Side == LocalSide).ToList();
        if (own.Count > BattleHud.GroupAbove)
        {
            // A great host: the number keys pick whole kinds, in the order the cards show them.
            List<ContentId> kinds = own.Select(s => World.UnitTypeOf(s).Id).Distinct().ToList();
            if (index >= kinds.Count)
            {
                return;
            }

            if (!Input.IsKeyPressed(Key.Ctrl))
            {
                _selectedSquads.Clear();
            }

            foreach (Squad squad in own.Where(s => World.UnitTypeOf(s).Id == kinds[index]))
            {
                _selectedSquads.Add(squad.Id);
            }

            _squadHud?.Reveal(index);
            return;
        }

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
                _squadHud?.Reveal(index);
                return;
            }

            seen++;
        }
    }

    /// <summary>Keeps the drawn sky on the battle's weather, greys the light to match, and lets a storm flash now and then.</summary>
    private void UpdateSky(double delta)
    {
        if (_sky is null)
        {
            return;
        }

        _sky.Show(World.Weather);
        _sky.Step(delta, _camPos);

        // The weather was falling before the armies met, so the field starts part soaked or white and fills up from there.
        float dt = (float)Math.Min(delta, 0.1);
        float wetGoal = World.Weather == BattleWeather.Rain ? 1f : 0f;
        float snowGoal = World.Weather == BattleWeather.Snow ? 0.7f : 0f;
        if (!_settleStarted)
        {
            _settleStarted = true;
            _wet = 0.6f * wetGoal;
            _snowCover = 0.45f * snowGoal;
        }

        _wet = Mathf.MoveToward(_wet, wetGoal, dt / 60f);
        _snowCover = Mathf.MoveToward(_snowCover, snowGoal, dt / 150f);
        _groundLayer?.Settle(_wet, _snowCover);
        if (_light is not null)
        {
            _light.Color = BattleWeatherFx.Tint(World.Weather, Daylight.FieldTint(_hour));
        }

        if (_groundLayer?.Relief is { } relief && _lightingWeather != World.Weather)
        {
            ApplyBattleLighting(relief, BattleLighting.At(_hour, World.Weather));
        }

        if (World.Weather == BattleWeather.Rain && _screenshotPath is null)
        {
            _nextLightning -= delta;
            if (_nextLightning <= 0)
            {
                _nextLightning = 14 + 18 * GD.Randf();
                PostFx.Flash(_postFx, new Color(0.95f, 0.97f, 1f, 0.35f), 0.25f);
                _sky.Strike();
                _fx.Kick(1.5f);
                GameAudio.Play("chop", -14f, 0, 0.3f);
            }
        }
    }

    private void ApplyBattleLighting(BattleRelief relief, BattleLighting lighting)
    {
        _lightingWeather = World.Weather;
        relief.SetLighting(lighting);
        _battleHorizon?.SetLighting(lighting);
        if (_postFx?.Material is ShaderMaterial grade)
        {
            grade.SetShaderParameter("moonlight", lighting.Moonlight);
        }
    }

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
        _moveTargetSquads.Clear();
        List<int> ordered = OrderableSelection().Select(squad => squad.Id).ToList();
        if (ordered.Count == 0)
            return;

        IssueSquadOrders(order, target, ordered);
        _lastOrder = Loc.F("{0} → {1}개 부대", OrderName(order), ordered.Count);
    }

    private void IssueSquadOrders(SquadOrderKind order, FixVec2 target, IReadOnlyList<int> ordered)
    {
        GameAudio.PlayOneOf("drawKnife", 3, -8f, 150, 0.1f);
        TakeOver(ordered);
        foreach (int squadId in ordered)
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
    }

    /// <summary>
    /// 「깃발을 따르라」: the selected squads keep their place around the player's general and move with them, fighting
    /// whatever comes close; a squad farther than the banner's reach closes in to it.
    /// </summary>
    private void FollowSelected()
    {
        if (LivingPlayerCommander() is not { } general)
        {
            _lastOrder = Loc.T("깃발을 들 장수가 없다");
            return;
        }

        List<int> ordered = OrderableSelection().Select(squad => squad.Id).ToList();
        if (ordered.Count == 0)
            return;

        GameAudio.PlayOneOf("drawKnife", 3, -8f, 150, 0.1f);
        FixVec2 banner = general.Position;
        Fix64 reach = Fix64.FromInt(FollowReach);
        TakeOver(ordered);
        foreach (int squadId in ordered)
        {
            FixVec2 offset = World.Squads[squadId].Anchor - banner;
            if (offset.Length > reach)
            {
                offset = offset.Normalized() * reach;
            }

            Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squadId, Order = SquadOrderKind.Follow, TargetPosition = offset });
        }

        _lastOrder = Loc.F("{0} → {1}개 부대", OrderName(SquadOrderKind.Follow), ordered.Count);
        _fx.Call(ToPixels(banner) + new Vector2(0, -30), Loc.T("깃발을 따르라!"), new Color("#ffd27a"), 2.2f);
    }

    /// <summary>Farthest, in tiles, a squad keeps from the banner it follows (the sim refuses more than 30).</summary>
    private const int FollowReach = 24;

    /// <summary>Points the spells of the selected sorcerer circles at a spot; each casts there once it is ready and in reach.</summary>
    private void CastSelected(FixVec2 target)
    {
        int circles = 0;
        foreach (Squad squad in OwnSelected().Where(squad => World.UnitTypeOf(squad).Spell is not null))
        {
            circles++;
            Submit(new SquadCastCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squad.Id, Target = target });
        }

        _lastOrder = circles == 0 ? Loc.T("고른 부대에 술사가 없다") : Loc.F("술법 겨냥 → {0}개 술사단", circles);
        if (circles > 0)
        {
            _fx.Call(ToPixels(target), Loc.T("여기에!"), BattleFx.SpellColor(SpellKind.Fire));
        }
    }

    /// <summary>Toggles fire arrows on the selected archers: lit if any of them shoots plain arrows, otherwise put out.</summary>
    private void FireArrowsSelected()
    {
        List<Squad> bows = OwnSelected().Where(squad => World.UnitTypeOf(squad).Stats.IsRanged).ToList();
        bool light = bows.Any(squad => !squad.FireArrows);
        int archers = bows.Count;
        foreach (Squad squad in bows)
            Submit(new SquadFireCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squad.Id, Fire = light });

        _lastOrder = archers == 0
            ? Loc.T("불화살을 쏠 궁병이 없음")
            : light
                ? FireRules.Burns(World.Weather) ? Loc.F("불화살 (화공: 숲을 태움, 화살 2배 소모) → {0}개 부대", archers) : Loc.T("비나 눈이 오면 불이 붙지 않는다")
                : Loc.F("불화살 거둠 → {0}개 부대", archers);
    }

    private void FormationSelected(FormationKind formation)
    {
        List<Squad> ordered = OrderableSelection();
        if (ordered.Count == 0)
            return;

        foreach (Squad squad in ordered)
        {
            Submit(new SquadFormationCommand
            {
                Tick = 0,
                PlayerId = 0,
                Sequence = 0,
                SquadId = squad.Id,
                Formation = formation,
            });
        }

        _lastOrder = Loc.F("{0} → {1}개 부대", FormationName(formation), ordered.Count);
    }

    private static string OrderName(SquadOrderKind order) => order switch
    {
        SquadOrderKind.MoveTo => Loc.T("이동"),
        SquadOrderKind.Attack => Loc.T("공격"),
        SquadOrderKind.Retreat => Loc.T("후퇴"),
        SquadOrderKind.Extract => Loc.T("전장 철수"),
        SquadOrderKind.Follow => Loc.T("깃발을 따르라"),
        _ => Loc.T("정지"),
    };

    /// <summary>The formation's name and what it is for, shown on the order toast.</summary>
    private static string FormationName(FormationKind formation) => formation switch
    {
        FormationKind.Column => Loc.T("종대 (빠른 행군, 측면 취약)"),
        FormationKind.Loose => Loc.T("산개 (화살에 강함, 백병전 약함)"),
        FormationKind.Square => Loc.T("방원진 (측후방 없음, 돌격 반감, 느림)"),
        FormationKind.Crane => Loc.T("학익진 (날개로 감싸 포위, 중앙이 얇음)"),
        FormationKind.Wedge => Loc.T("어린진 (돌격 위력 1.5배, 정면 돌파에 유리하고 측면에 약함)"),
        _ => Loc.T("횡대"),
    };

    private void Submit(SimCommand command) => _session!.Submit(command);

    private LocalBattleSession NewLocalSession()
    {
        Terrain? terrain = Enum.TryParse(_terrain, ignoreCase: true, out Terrain named) ? named : null;
        BattleSetup setup = _ridgePractice
            ? RidgePractice.Create(_content!)
            : _grand && !_siege
            ? BattleSetup.Grand(_content!, _seed, ContentId.Parse(_leftCulture), ContentId.Parse(_rightCulture),
                corps: _grandHost ? 5 : 4, lines: _grandHost ? 3 : 2, terrain: terrain, weather: _weather, wonders: _wonders)
            : _siege
            ? BattleSetup.Siege(_content!, _seed, ContentId.Parse(_leftCulture), ContentId.Parse(_rightCulture),
                scale: _scale, terrain: terrain, weather: _weather, kit: SiegeKit.ForDays(_siegeDays))
            : BattleSetup.Skirmish(_content!, _seed, ContentId.Parse(_leftCulture), ContentId.Parse(_rightCulture), scale: _scale, terrain: terrain, weather: _weather, wonders: _wonders);
        return new LocalBattleSession(_content!, setup, _autoplay, _localSiegeSide);
    }

    /// <summary>Replay practice on the same field, or fight an ordinary rematch on the next seed.</summary>
    private void RestartLocalBattle()
    {
        _session?.Dispose();
        if (!_ridgePractice)
        {
            _seed += 1;
        }
        _standardBearers.Clear();
        _session = NewLocalSession();
        ResetCommand();
        _escortId = _sightingTick = -1;
        _joinedAt = -100;
        _firstReunion = null;
        CancelMeeting();
        _selectedSquads.Clear();
        Array.Clear(_battleGroups);
        _lastRecalledBattleGroup = -1;
        CancelBattleGroupPick();
        _showDetailedRoutes = false;
        _camPlaced = false;
        _lastOrder = string.Empty;
        PrepareRidgePractice();
        if (_frameCartResult) _hudLayer!.Visible = true;
        _frameCartResult = false;
        _resultShown = false;
        _resultFrames = 0;
        _result!.Visible = false;
        _help!.Visible = true;
        RefreshHints();
    }

    private void ShowResult()
    {
        _resultShown = true;
        RecordReunion();
        GameAudio.Play(World.Winner == 2 ? "jingles_NES05" : LocalSide < 0 || World.Winner == LocalSide ? "jingles_NES00" : "jingles_NES13", -2f);
        string footer = CampaignHandoff.Rally != null
            ? (Loc.IsEnglish ? "Enter:Return to the gate" : "Enter:성문으로 돌아가기")
            : CampaignHandoff.Run?.FieldBattleId is int id && CampaignHandoff.Battle?.Id == id
            ? (Loc.IsEnglish ? "Enter:Resume campaign" : "Enter:유세로 돌아가기")
            : CampaignHandoff.Active
            ? Loc.T("Enter:작전 지도로 돌아가기")
            : _session is LocalBattleSession
                ? Loc.T("Enter:다시 싸우기|Esc:메뉴")
                : Loc.T("서버가 잠시 뒤 전투를 닫는다|Esc:메뉴");
        if (CampaignHandoff.Rally is { } cart)
        {
            string load = $"{cart.Delivery(World.CartDamage)}/{cart.Delivery(0)}";
            footer += World.Winner == LocalSide
                ? Loc.IsEnglish ? $"|Grain saved  {load}" : $"|구휼미 {load}자루 지킴"
                : Loc.IsEnglish ? "|The raiders took the wagon" : "|산적에게 수레를 빼앗겼다";
        }
        if (_fieldPledge is null && CampaignHandoff.Active && _firstReunion is { } meeting)
            footer += "|" + Loc.F("마중 나간 호위대    {0}명 생환", World.Squads[meeting.Squad].Survivors);
        if (_fieldPledge is { } pledge)
            footer += "|" + pledge.Verdict(World.Winner == LocalSide);
        _frameCartResult = World.GuardCart && CampaignHandoff.Rally != null && _groundLayer?.Relief != null
            && !_manualCartZoom && !_zoomGiven && !_commandMode && !_panningBattle && !InVanguard
            && _lookAt == null && _inspectionLookLeft <= 0;
        if (_frameCartResult) _hudLayer!.Visible = false;
        _result!.Present(World, _content!, _sideCulture, LocalSide, footer, _frameCartResult);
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
        _hudLayer!.AddChild(PortraitArt.BattleFrame(LocalSide, culture, BattleTopHud.PortraitSize, accent, BattleTopHud.PortraitAt));
    }

    private void UpdateHud(double elapsed)
    {
        ShowPortrait();
        _fieldPledge?.Update(World, LocalSide);
        string outcome = World.IsOver ? (World.Winner == LocalSide ? "VICTORY" : World.Winner == 2 ? "DRAW" : "DEFEAT") : string.Empty;
        int us = LocalSide >= 0 ? LocalSide : 0;
        var lines = new List<string>();
        if (_debugHud)
        {
            // Developer lines (session, hash, frame rate) only with --debug-hud: players see the battle, not the plumbing.
            lines.Add($"{_session!.Status}  {outcome}".Trim());
            lines.Add($"hash {_session.LastHash:x8}");
            lines.Add($"{Engine.GetFramesPerSecond():0} fps, {World.Soldiers.Length} men{(_crowd is { Drawn: > 0 } host ? $", host {host.Drawn}" : string.Empty)}");
        }

        if (LocalGeneralId >= 0 && World.Generals[LocalGeneralId].Blocking)
        {
            lines.Add(Loc.T("방패를 올렸다"));
        }

        Color accentUs = _sideAccent.TryGetValue(us, out Color c) ? c : Colors.White;
        Color accentThem = _sideAccent.TryGetValue(1 - us, out Color d) ? d : Colors.Gray;
        UpdateSiegePanel();
        UpdateMarchPreview();
        float rosterTop = BattleTopHud.BelowTechniqueBar;
        float nextToSiege = 4f;
        if (_siegePanel is { Visible: true } siege)
        {
            Vector2 end = siege.Position + siege.GetCombinedMinimumSize();
            rosterTop = end.Y + 6f;
            nextToSiege = end.X + 6f;
        }
        if (_battleControlsToggle is { } controls)
            controls.Position = new Vector2(rosterTop > controls.Position.Y ? nextToSiege : 6f, controls.Position.Y);
        if (_squadHud is { Visible: true } && LocalSide >= 0)
        {
            _squadHud.Present(World, LocalSide, _selectedSquads, _sprites!, accentUs, rosterTop,
                MoveTargeting ? BlockedMarchSquads : _moveReceiptBlocked, showingMoveReceipt: !MoveTargeting, nextToSiege: nextToSiege);
        }

        if (PreviewCaster() is null)
        {
            _pinnedAbilitySlot = -1;
        }
        if (_topHud is { } topHud)
        {
            topHud.PinnedAbilitySlot = _pinnedAbilitySlot;
        }
        _topHud?.Present(World, LocalSide, LocalGeneralId, accentUs, accentThem, _lastOrder,
            _session?.Paused == true, _session?.Speed ?? 1.0, TacticalAbilityWindows());
        PresentAbilityPreview(elapsed);
        PlaceAbilityPreview();
        UpdateTerrainInspector();
        _hud!.Text = string.Join('\n', lines);
    }

    private static Vector2 ToPixels(FixVec2 tiles) =>
        new((float)tiles.X.ToDouble() * PixelsPerTile, (float)tiles.Y.ToDouble() * PixelsPerTile);

    private static FixVec2 ToTiles(Vector2 pixels)
    {
        // An inverse canvas transform can leave small camera-dependent rounding differences in a world point.
        const int SubpixelsPerPixel = 16;
        const int SubpixelsPerTile = SubpixelsPerPixel * PixelsPerTile;
        return new FixVec2(
            Fix64.FromFraction(Mathf.RoundToInt(pixels.X * SubpixelsPerPixel), SubpixelsPerTile),
            Fix64.FromFraction(Mathf.RoundToInt(pixels.Y * SubpixelsPerPixel), SubpixelsPerTile));
    }
}
