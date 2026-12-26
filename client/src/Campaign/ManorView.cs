using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The manor screen (장원, key P): the estate's ground on the left with its buildings and people, four pages on the right
/// (build, people, stores, defence), and the lord's policies along the bottom. Everything is done with the mouse: pick a
/// building and click the ground to place it, click a building to staff or pull it down, pick a person to set them to
/// work, arm them or raise them into the court. Pure presentation: every action becomes a command through <see cref="CampaignRun"/>.
/// </summary>
public partial class ManorView : Panel
{
    private const int PanelWidth = 636;
    private const int PanelHeight = 352;
    private const int FieldX = 8;
    private const int FieldY = 34;
    private const int SideX = FieldX + ManorField.Width + 8;
    private const int SideWidth = PanelWidth - SideX - 8;
    private const int ListTop = FieldY + 31;
    private const int RowHeight = 12;
    private const int VisibleRows = 11;
    private const int BarY = FieldY + ManorField.Height + 4;
    private const int PolicyY = PanelHeight - 40;

    private enum Page
    {
        Build,
        People,
        Stores,
        Defense,
    }

    private CampaignRun? _run;
    private Manor? _manor;
    private ManorField? _field;
    private Page _page;
    private int _scroll;
    private int _row = -1;
    private int _hoverRow = -1;
    private int _building = -1;
    private int _commoner = -1;
    private bool _picking;
    private Label? _title;
    private TextureRect? _arms;
    private Label? _stats;
    private Label? _detail;
    private Label? _info;
    private Label? _notice;
    private Control? _list;
    private Panel? _highlight;
    private ColorRect? _hoverBar;
    private readonly List<Label> _cells = new();
    private HBoxContainer? _tabs;
    private readonly List<int> _rows = new();
    private readonly List<(string Left, string Right, Color Tint)> _text = new();
    private HBoxContainer? _actions;
    private VBoxContainer? _policy;
    private double _noticeLeft;
    private double _refreshLeft;
    private string _signature = string.Empty;
    private Tween? _tween;

    public bool Active => Visible;

    public override void _Ready()
    {
        Position = new Vector2((640 - PanelWidth) / 2f, (360 - PanelHeight) / 2f);
        Size = new Vector2(PanelWidth, PanelHeight);
        Widgets.Skin(this, "panel_title");
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
    }

    // ManorField loads its estate and ground art as soon as it enters the tree.
    private void EnsureControls()
    {
        if (_title is not null) return;
        PanelChrome.MakeDraggable(this, "manor");

        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 5), new Vector2(400, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _arms = new TextureRect { Position = new Vector2(10, 4), MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Nearest };
        AddChild(_arms);
        _stats = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(10, 19), new Vector2(PanelWidth - 48, 12), UiPalette.CreamLo);
        _stats.ClipText = true;
        AddChild(_stats);
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(PanelWidth - 330, 6), new Vector2(290, 12), UiPalette.Gold, HorizontalAlignment.Right);
        AddChild(_notice);
        AddChild(PanelChrome.CloseButton(PanelWidth, "P / Esc", Close));

        AddChild(Widgets.Panel("well", new Vector2(FieldX - 2, FieldY - 2), new Vector2(ManorField.Width + 4, ManorField.Height + 4)));
        _field = new ManorField { Position = new Vector2(FieldX, FieldY) };
        _field.TileClicked += OnTile;
        _field.TileHovered += _ => ShowHover();
        AddChild(_field);

        string[] names = { Loc.T("건설"), Loc.T("백성"), Loc.T("창고"), Loc.T("방비") };
        _tabs = PanelChrome.TabStrip(names.Select((name, i) => $"{name} {i + 1}").ToArray(),
            SideX + SideWidth, FieldY + 3, index => Turn((Page)index));
        _tabs.Position = new Vector2(SideX, FieldY + 3);
        PanelChrome.PaintTabs(_tabs, (int)_page);
        AddChild(_tabs);

        AddChild(Widgets.Panel("well", new Vector2(SideX - 2, ListTop - 3), new Vector2(SideWidth + 4, VisibleRows * RowHeight + 6)));
        _hoverBar = new ColorRect { Size = new Vector2(SideWidth, RowHeight), Color = new Color(1f, 1f, 1f, 0.06f), Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_hoverBar);
        _highlight = Widgets.Panel("card_selected", Vector2.Zero, new Vector2(SideWidth + 2, RowHeight + 1));
        _highlight.Visible = false;
        _highlight.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_highlight);
        _list = new Control { Position = new Vector2(SideX, ListTop), Size = new Vector2(SideWidth, VisibleRows * RowHeight), MouseFilter = MouseFilterEnum.Stop };
        _list.GuiInput += OnListInput;
        _list.MouseExited += () => SetHoverRow(-1);
        AddChild(_list);
        for (int i = 0; i < VisibleRows; i++)
        {
            Label left = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(2, i * RowHeight), new Vector2(SideWidth - 58, RowHeight));
            left.ClipText = true;
            left.MouseFilter = MouseFilterEnum.Ignore;
            Label right = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(SideWidth - 70, i * RowHeight), new Vector2(68, RowHeight), UiPalette.CreamLo, HorizontalAlignment.Right);
            right.ClipText = true;
            right.MouseFilter = MouseFilterEnum.Ignore;
            _list.AddChild(left);
            _list.AddChild(right);
            _cells.Add(left);
            _cells.Add(right);
        }

        int detailTop = ListTop + VisibleRows * RowHeight + 6;
        _detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(SideX, detailTop), new Vector2(SideWidth, PolicyY - detailTop - 4));
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detail.ClipText = true;
        AddChild(_detail);

        _info = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(FieldX, BarY), new Vector2(ManorField.Width, 12), UiPalette.Cream);
        _info.ClipText = true;
        AddChild(_info);
        _actions = new HBoxContainer { Position = new Vector2(FieldX, BarY + 14), MouseFilter = MouseFilterEnum.Ignore };
        _actions.AddThemeConstantOverride("separation", 3);
        AddChild(_actions);
        _policy = new VBoxContainer
        {
            Position = new Vector2(SideX, PolicyY),
            Size = new Vector2(SideWidth, 36),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _policy.AddThemeConstantOverride("separation", 2);
        AddChild(_policy);
    }

    /// <summary>Shows the manor; the page is kept from the last time.</summary>
    public void Open(CampaignRun run, UnitSprites? sprites, Manor manor)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        EnsureControls();
        bool wasOpen = Visible;
        if (!ReferenceEquals(_manor, manor))
        {
            CloseConsignment();
            _building = -1;
            _commoner = -1;
            _row = -1;
            _scroll = 0;
        }

        _manor = manor;
        _field!.Run = run;
        _field.Manor = manor;
        _field.Sprites = sprites;
        _field.Ghost = -1;
        _picking = false;
        Visible = true;
        Rebuild(force: true);
        if (!wasOpen && !UiFx.Still)
        {
            _tween?.Kill();
            PivotOffset = Size / 2;
            Modulate = new Color(1f, 1f, 1f, 0f);
            Scale = new Vector2(0.96f, 0.96f);
            _tween = CreateTween().SetParallel();
            _tween.TweenProperty(this, "modulate:a", 1f, 0.12);
            _tween.TweenProperty(this, "scale", Vector2.One, 0.18).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            _tween.Finished += () => _tween = null;
        }

        GameAudio.Play("bookOpen", -8f, 100);
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        CloseConsignment();
        Visible = false;
        if (_field is not null)
        {
            _field.Ghost = -1;
        }

        GameAudio.Play("bookClose", -10f, 100);
    }

    /// <summary>Turns to a page by number, for the screenshot flag.</summary>
    public void ShowPage(int page) => Turn((Page)Math.Clamp(page, 0, 3));

    /// <summary>Selects the first building of the given estate, for the screenshot flag.</summary>
    public void SelectEstate(string name)
    {
        if (_run is null || _manor is null)
        {
            return;
        }

        foreach (ManorBuilding b in _manor.Buildings)
        {
            if (_run.World.EstateList[b.Estate].Id.Value.EndsWith("/" + name, StringComparison.Ordinal))
            {
                SelectBuilding(b.Id);
                return;
            }
        }
    }

    /// <summary>Starts placing an estate with the ghost at a tile, for the screenshot flag.</summary>
    public void PreviewPlacing(string name, Vector2I tile)
    {
        if (_run is null || _field is null)
        {
            return;
        }

        int estate = _run.World.EstateList.ToList().FindIndex(e => e.Id.Value.EndsWith("/" + name, StringComparison.Ordinal));
        if (estate >= 0)
        {
            Turn(Page.Build);
            StartPlacing(estate);
            _field.SetHover(tile);
            ShowHover();
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible || _run is null || _manor is null)
        {
            return;
        }

        if (_noticeLeft > 0 && (_noticeLeft -= delta) <= 0 && _notice is not null)
        {
            _notice.Text = string.Empty;
        }

        if ((_refreshLeft -= delta) <= 0)
        {
            _refreshLeft = 0.25;
            Rebuild(force: false);
        }
    }

    /// <summary>Moves the ghost to the free spot its harmony likes best (F), the first such scanning row by row.</summary>
    private void SnapGhost()
    {
        CampaignWorld world = _run!.World;
        Manor manor = _manor!;
        EstateDef def = world.EstateList[_field!.Ghost];
        int[] cells = world.ManorCells(manor);
        (int Score, int X, int Y)? best = null;
        for (int y = 0; y + def.Height <= Manor.GridHeight; y++)
        {
            for (int x = 0; x + def.Width <= world.UsableWidth(manor); x++)
            {
                if (world.FitObstacle(manor, _field.Ghost, x, y, cells) is not null)
                {
                    continue;
                }

                int score = world.ManorHarmonyDelta(manor, cells, _field.Ghost, x, y);
                if (best is null || score > best.Value.Score)
                {
                    best = (score, x, y);
                }
            }
        }

        if (best is { } spot)
        {
            _field.SetHover(new Vector2I(spot.X + (def.Width - 1) / 2, spot.Y + def.Height - 1));
            GameAudio.Play("confirmation_001", -14f, 100);
        }
    }

    /// <summary>Keys while the screen is shown; returns true when the key was the screen's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Visible || _run is null || _manor is null)
        {
            return false;
        }
        if (_field?.HandleEstateKey(key) == true)
        {
            return true;
        }

        switch (key.Keycode)
        {
            case Key.Escape:
                if (_field!.Ghost >= 0 || _picking)
                {
                    CancelModes();
                }
                else
                {
                    Close();
                }

                return true;
            case Key.P:
                Close();
                return true;
            case Key.Key1 or Key.Key2 or Key.Key3 or Key.Key4:
                Turn((Page)(key.Keycode - Key.Key1));
                return true;
            case Key.Up or Key.W:
                Step(-1);
                return true;
            case Key.Down or Key.S:
                Step(1);
                return true;
            case Key.Delete or Key.X when _building >= 0:
                DemolishSelected();
                return true;
            case Key.M:
                MusterNow();
                return true;
            case Key.F when _field!.Ghost >= 0:
                SnapGhost();
                return true;
            case Key.Enter or Key.KpEnter when _field!.Ghost >= 0 && _field.Hover.X >= 0:
                OnTile(_field.Hover, right: false);
                return true;
            case Key.Space:
                return false;
            default:
                return true;
        }
    }

    // ---------------------------------------------------------------- pages

    private void Turn(Page page)
    {
        if (_page != page)
        {
            _page = page;
            PanelChrome.PaintTabs(_tabs!, (int)_page);
            _scroll = 0;
            _row = -1;
            CancelModes();
        }

        Rebuild(force: true);
    }

    private void Step(int delta)
    {
        if (_rows.Count == 0)
        {
            return;
        }

        int index = Math.Clamp((_row < 0 ? -1 : _rows.IndexOf(_row)) + delta, 0, _rows.Count - 1);
        Choose(index);
    }

    private void OnListInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            SetHoverRow((int)(motion.Position.Y / RowHeight));
        }
        else if (@event is InputEventMouseButton { Pressed: true } button)
        {
            if (button.ButtonIndex == MouseButton.WheelUp)
            {
                _scroll = Math.Max(0, _scroll - 2);
                Rebuild(force: true);
            }
            else if (button.ButtonIndex == MouseButton.WheelDown)
            {
                _scroll = Math.Max(0, Math.Min(_rows.Count - VisibleRows, _scroll + 2));
                Rebuild(force: true);
            }
            else if (button.ButtonIndex == MouseButton.Left)
            {
                int index = _scroll + (int)(button.Position.Y / RowHeight);
                if (index >= 0 && index < _rows.Count)
                {
                    Choose(index);
                    if (_page == Page.Build)
                    {
                        StartPlacing(_rows[index]);
                    }
                }
            }
        }
    }

    private void SetHoverRow(int row)
    {
        _hoverRow = row >= 0 && _scroll + row < _rows.Count ? row : -1;
        if (_hoverBar is not null)
        {
            _hoverBar.Visible = _hoverRow >= 0;
            _hoverBar.Position = new Vector2(SideX, ListTop + _hoverRow * RowHeight);
        }
    }

    private void Choose(int index)
    {
        _row = _rows[index];
        if (index < _scroll)
        {
            _scroll = index;
        }
        else if (index >= _scroll + VisibleRows)
        {
            _scroll = index - VisibleRows + 1;
        }

        switch (_page)
        {
            case Page.People or Page.Defense:
                _commoner = _row;
                _field!.Person = _row;
                break;
        }

        GameAudio.Play("click_002", -14f, 60);
        Rebuild(force: true);
    }

    // ---------------------------------------------------------------- the ground

    private void OnTile(Vector2I tile, bool right)
    {
        if (_run is null || _manor is null || _field is null)
        {
            return;
        }

        if (right)
        {
            if (_field.Ghost >= 0 || _picking)
            {
                CancelModes();
            }
            else
            {
                SelectBuilding(-1);
            }

            return;
        }

        if (tile.X < 0)
        {
            return;
        }

        CampaignWorld world = _run.World;
        if (_field.Ghost >= 0)
        {
            EstateDef def = world.EstateList[_field.Ghost];
            Vector2I at = _field.GhostOrigin(def);
            string? why = Mine ? world.PlaceObstacle(_manor, _field.Ghost, at.X, at.Y) : ManorObstacle.Lord;
            if (why is not null)
            {
                Notice(ManorText.Obstacle(why), bad: true);
                return;
            }

            _run.PlaceEstate(_manor, _field.Ghost, at.X, at.Y);
            Notice(Loc.F("{0} 터를 닦는다 ({1}일)", def.Names.Local(), def.Days));
            GameAudio.Play("drop_002", -8f, 80);
            if (!Input.IsKeyPressed(Key.Shift) && def.Defense == EstateDefense.None)
            {
                _field.Ghost = -1;
            }

            Rebuild(force: true);
            return;
        }

        int under = world.ManorCells(_manor)[tile.Y * Manor.GridWidth + tile.X];
        if (_picking && _manor.CommonerById(_commoner) is { } person)
        {
            Assign(person, under);
            _picking = false;
            return;
        }

        SelectBuilding(under);
    }

    private void SelectBuilding(int id)
    {
        _building = id;
        _field!.Selected = id;
        if (id >= 0)
        {
            GameAudio.Play("click_002", -14f, 60);
        }

        Rebuild(force: true);
    }

    private void StartPlacing(int estate)
    {
        if (_field is null || !Mine)
        {
            return;
        }

        _field.Ghost = estate;
        _picking = false;
        ShowHover();
    }

    private void CancelModes()
    {
        if (_field is not null)
        {
            _field.Ghost = -1;
        }

        _picking = false;
        Rebuild(force: true);
    }

    private bool Mine => _run is not null && _manor is not null && _run.World.MayManage(_run.PlayerId, _manor);

    /// <summary>The line under the ground: what the mouse is on, or what clicking would do.</summary>
    private void ShowHover()
    {
        if (_run is null || _manor is null || _field is null || _info is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        Vector2I tile = _field.Hover;
        if (_field.Ghost >= 0)
        {
            EstateDef def = world.EstateList[_field.Ghost];
            if (tile.X < 0)
            {
                _field.GhostFits = false;
                _info.Text = Loc.F("{0} 놓을 자리를 고른다, 오른쪽 클릭 그만두기, Shift 누른 채 여러 개", PeopleText.Object(def.Names.Local()));
                return;
            }

            Vector2I at = _field.GhostOrigin(def);
            string? why = world.PlaceObstacle(_manor, _field.Ghost, at.X, at.Y);
            _field.GhostFits = why is null;
            int delta = world.ManorHarmonyDelta(_manor, world.ManorCells(_manor), _field.Ghost, at.X, at.Y);
            string fit = delta == 0 ? string.Empty : Loc.F(", 어울림 {0}", delta > 0 ? "+" + delta : delta.ToString(CultureInfo.InvariantCulture));
            _info.Text = (why is null ? Loc.F("클릭해서 {0} 짓는다 (은 {1})", PeopleText.Object(def.Names.Local()), def.Silver) : ManorText.Obstacle(why)) + fit + Loc.T(", F 어울리는 자리, Enter 놓기");
            _info.Modulate = why is null ? UiPalette.Jade : UiPalette.Vermilion;
            return;
        }

        _info.Modulate = Colors.White;
        if (_picking)
        {
            _info.Text = Loc.T("일할 건물을 클릭한다, 오른쪽 클릭 그만두기");
            return;
        }

        if (tile.X < 0)
        {
            _info.Text = Mine ? Loc.T("건물을 클릭해 살펴본다, 오른쪽 목록에서 지을 것을 고른다") : Loc.T("남의 장원이다, 보기만 할 수 있다");
            return;
        }

        int under = world.ManorCells(_manor)[tile.Y * Manor.GridWidth + tile.X];
        if (_manor.BuildingById(under) is { } b)
        {
            EstateDef def = world.EstateList[b.Estate];
            string state = b.Standing ? (def.Workers > 0 ? Loc.F("일꾼 {0}/{1}", world.WorkersAt(_manor, b.Id), def.Workers) : string.Empty) : Loc.F("짓는 중, {0}일 남음", b.BuildDays);
            _info.Text = $"{def.Names.Local()}  {state}";
        }
        else
        {
            _info.Text = tile.X >= world.UsableWidth(_manor) ? Loc.T("아직 쓸 수 없는 땅, 고을이 커지면 넓어진다") : Loc.F("빈 땅 ({0}, {1})", tile.X, tile.Y);
        }
    }

    // ---------------------------------------------------------------- actions

    private void Assign(Commoner person, int building)
    {
        if (_run is null || _manor is null)
        {
            return;
        }

        string? why = _run.World.AssignObstacle(_manor, person, CommonerJob.Worker, building, null);
        if (why is not null)
        {
            Notice(ManorText.Obstacle(why), bad: true);
            return;
        }

        _run.AssignCommoner(_manor, person.Id, CommonerJob.Worker, building);
        Notice(Loc.F("{0} 일을 맡겼다", PeopleText.Subject(ManorText.Name(person, _manor))));
        GameAudio.Play("click_003", -10f, 60);
    }

    private void AddWorker()
    {
        if (_run is null || _manor is null || _manor.BuildingById(_building) is not { } b)
        {
            return;
        }

        // the idle first, the best hands first
        Commoner? pick = _manor.People.Where(c => c.Job == CommonerJob.Idle).OrderByDescending(c => c.Craft).ThenBy(c => c.Id).FirstOrDefault();
        if (pick is null)
        {
            Notice(Loc.T("놀고 있는 백성이 없다, 백성 쪽에서 다른 일꾼을 옮긴다"), bad: true);
            return;
        }

        Assign(pick, b.Id);
    }

    private void RemoveWorker()
    {
        if (_run is null || _manor is null)
        {
            return;
        }

        Commoner? pick = _manor.People.Where(c => c.Job == CommonerJob.Worker && c.Work == _building).OrderBy(c => c.Craft).ThenByDescending(c => c.Id).FirstOrDefault();
        if (pick is not null)
        {
            _run.AssignCommoner(_manor, pick.Id, CommonerJob.Idle);
            Notice(Loc.F("{0} 일손을 놓았다", PeopleText.Subject(ManorText.Name(pick, _manor))));
        }
    }

    private void DemolishSelected()
    {
        if (_run is null || _manor is null || _manor.BuildingById(_building) is not { } b || !Mine)
        {
            return;
        }

        if (b.Estate == _run.World.HallIndex)
        {
            Notice(Loc.T("대청은 헐 수 없다"), bad: true);
            return;
        }

        _run.Demolish(_manor, b.Id);
        Notice(Loc.F("{0} 헐었다", PeopleText.Object(_run.World.EstateList[b.Estate].Names.Local())));
        GameAudio.Play("drop_002", -8f, 80);
        SelectBuilding(-1);
    }

    private void MusterNow()
    {
        if (_run is null || _manor is null || !Mine)
        {
            return;
        }

        if (_run.World.SoldiersOf(_manor) == 0)
        {
            Notice(Loc.T("무장한 백성이 없다, 병영과 무기를 갖추고 병사를 세운다"), bad: true);
            return;
        }

        if (_run.World.MusterTarget(_manor) < 0)
        {
            Notice(ManorText.Obstacle(ManorObstacle.Army), bad: true);
            return;
        }

        _run.Muster(_manor);
        Notice(Loc.T("병사들이 장원을 떠나 군에 합류한다"));
        GameAudio.Play("bong_001", -8f, 100);
    }

    private void Notice(string text, bool bad = false)
    {
        if (_notice is null)
        {
            return;
        }

        _notice.Text = text;
        _notice.Modulate = bad ? UiPalette.Vermilion : UiPalette.Gold;
        _noticeLeft = 3.5;
        if (bad)
        {
            GameAudio.Play("error_004", -12f, 120);
        }
    }

    // ---------------------------------------------------------------- refresh

    private void Rebuild(bool force)
    {
        if (_run is null || _manor is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        Manor manor = _manor;
        // The lord's house shield before the title.
        ImageTexture? shield = null;
        if (manor.Lord >= 0 && world.CharacterById(manor.Lord) is { } lord && world.HouseOf(lord) is { } house)
        {
            CampaignRun run = _run;
            (int charge, Color field) = Heraldry.Shared.ArmsOf(world, house, r => new Color(run.Content.GetCulture(world.Factions[r].Culture).Palette.Base));
            shield = Heraldry.Shared.Shield(charge, field, 12, 15);
        }

        _arms!.Texture = shield;
        _title!.Position = new Vector2(shield is null ? 10 : 26, 5);
        _title.Text = Loc.F("{0} 장원, {1}, {2}", _run.RegionName(manor.Region), ManorText.Kind(manor.Kind), (manor.Lord >= 0 ? _run.PersonName(manor.Lord) : Loc.T("주인 없음")));
        int food = world.FoodStoredOf(manor);
        int need = Math.Max(1, world.FoodNeedOf(manor));
        ManorDefense defense = world.DefenseOf(manor);
        _stats!.Text = Loc.F("백성 {0}/{1}, 기분 {2}(→{3}), 양식 {4} ({5}일), 은 {6}, 병사 {7}/{8}, 성벽 {9}",
            manor.People.Count, world.HousingOf(manor), manor.Happiness, manor.HappinessTarget, food, food / need, world.PurseOf(manor),
            world.SoldiersOf(manor), world.GarrisonCapOf(manor), (defense.Enclosed ? Loc.F("{0}단", defense.Walls) : Loc.T("열림")));
        TownHarmonyScore harmony = world.ManorHarmony(manor);
        int mood = world.ManorHarmonyMood(manor);
        _stats.Text += Loc.F(", 어울림 {0}.{1} (기분 {2})", harmony.Average / 10, Math.Abs(harmony.Average % 10), mood > 0 ? "+" + mood : mood.ToString(CultureInfo.InvariantCulture));

        FillRows(world, manor);
        string signature = string.Join("|", _text.Select(t => t.Left + t.Right)) + $"#{_scroll}#{_row}#{_building}#{_commoner}#{_field!.Ghost}#{_picking}#{manor.Ration}{manor.Levy}{manor.Steward}";
        ManorFishStorage? fishStorage = null;
        if (_page == Page.Stores)
        {
            fishStorage = _run.Hero is { } hero ? world.ManorFishStorageOf(hero, manor) : null;
            signature += ConsignmentSummary(world, manor) + Mine + $":{manor.LastVariety}:{fishStorage}";
            if (world.ConsignmentOf(manor) is { Status: ConsignmentStatus.AwaitingCollection })
            {
                signature += world.CollectConsignmentObstacle(manor);
            }
        }
        if (!force && signature == _signature)
        {
            ShowHover();
            return;
        }

        _signature = signature;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _rows.Count - VisibleRows));
        for (int i = 0; i < VisibleRows; i++)
        {
            int index = _scroll + i;
            Label left = _cells[i * 2];
            Label right = _cells[i * 2 + 1];
            if (index < _text.Count)
            {
                left.Text = _text[index].Left;
                left.Modulate = _text[index].Tint;
                right.Text = _text[index].Right;
            }
            else
            {
                left.Text = right.Text = string.Empty;
            }
        }

        int selected = _row < 0 ? -1 : _rows.IndexOf(_row);
        _highlight!.Visible = selected >= _scroll && selected < _scroll + VisibleRows;
        _highlight.Position = new Vector2(SideX - 1, ListTop + (selected - _scroll) * RowHeight - 1);
        _detail!.Text = Detail(world, manor);
        FillActions(world, manor, fishStorage);
        FillPolicy(manor);
        ShowHover();
    }

    private void FillRows(CampaignWorld world, Manor manor)
    {
        _rows.Clear();
        _text.Clear();
        switch (_page)
        {
            case Page.Build:
                foreach (EstateCategory category in Enum.GetValues<EstateCategory>())
                {
                    for (int e = 0; e < world.EstateList.Count; e++)
                    {
                        EstateDef def = world.EstateList[e];
                        if (def.Category != category || e == world.HallIndex)
                        {
                            continue;
                        }

                        string? why = BuildBlock(world, manor, e);
                        _rows.Add(e);
                        _text.Add(($"{def.Names.Local()}", Loc.F("은 {0}", def.Silver), why is null ? UiPalette.Cream : UiPalette.Muted));
                    }
                }

                break;
            case Page.People:
                foreach (Commoner c in manor.People)
                {
                    _rows.Add(c.Id);
                    string job = c.Job switch
                    {
                        CommonerJob.Worker when manor.BuildingById(c.Work) is { } b => world.EstateList[b.Estate].Names.Local(),
                        _ => ManorText.Job(c.Job),
                    };
                    _text.Add(($"{(c.Gifted ? "★" : string.Empty)}{ManorText.Name(c, manor)}, {job}", Loc.F("힘{0} 손{1} 꾀{2}", c.Brawn, c.Craft, c.Wits), c.Job == CommonerJob.Idle ? UiPalette.Gold : UiPalette.Cream));
                }

                break;
            case Page.Stores:
                for (int w = 0; w < world.WareList.Count; w++)
                {
                    WareDef ware = world.WareList[w];
                    int stored = manor.Stores[w];
                    _rows.Add(w);
                    _text.Add(($"{ware.Names.Local()} {stored}", Loc.F("살 {0}, 팔 {1}", world.BuyPrice(manor, w), world.SellPrice(manor, w)), stored > 0 ? UiPalette.Cream : UiPalette.Muted));
                }

                break;
            case Page.Defense:
                foreach (Commoner c in manor.People)
                {
                    if (c.Job != CommonerJob.Soldier)
                    {
                        continue;
                    }

                    _rows.Add(c.Id);
                    string arms = c.Arms >= 0 && c.Arms < world.WareList.Count ? world.WareList[c.Arms].Names.Local() : Loc.T("맨손");
                    _text.Add(($"{ManorText.Name(c, manor)}, {arms}{(c.Armour ? Loc.T(", 갑옷") : string.Empty)}", Loc.F("힘{0} 수련{1}", c.Brawn, c.Practice), UiPalette.Cream));
                }

                break;
        }
    }

    /// <summary>Why the estate cannot be built in this manor at all right now (ground, size, purse, wares); null when it can somewhere.</summary>
    private static string? BuildBlock(CampaignWorld world, Manor manor, int estate)
    {
        EstateDef def = world.EstateList[estate];
        Hanul.Sim.Content.Region data = world.RegionData(manor.Region);
        if (def.Needs.Count > 0 && !def.Needs.Contains(data.Terrain) && !(def.Port && data.Port))
        {
            return ManorObstacle.Ground;
        }

        if (world.RealmOf(manor.Region).Development < def.MinDevelopment)
        {
            return ManorObstacle.Development;
        }

        if (def.Unique && world.CountOf(manor, estate, standingOnly: false) > 0)
        {
            return ManorObstacle.Unique;
        }

        if (world.PurseOf(manor) < def.Silver)
        {
            return ManorObstacle.Silver;
        }

        foreach (WareAmount cost in def.Wares)
        {
            if (manor.Stores[world.WareIndexOf(cost.Ware)] < cost.Amount)
            {
                return ManorObstacle.Wares;
            }
        }

        return null;
    }

    private string Detail(CampaignWorld world, Manor manor)
    {
        if (_manor?.BuildingById(_building) is { } chosen && _page != Page.Build)
        {
            EstateDef def = world.EstateList[chosen.Estate];
            var text = new StringBuilder();
            text.Append(def.Names.Local());
            text.Append(chosen.Standing ? string.Empty : Loc.F(" (짓는 중, {0}일)", chosen.BuildDays));
            if (def.Workers > 0)
            {
                var hands = manor.People.Where(c => c.Job == CommonerJob.Worker && c.Work == chosen.Id).Select(c => ManorText.Name(c, manor));
                text.Append('\n').Append(Loc.F("일꾼 {0}/{1}: {2}", world.WorkersAt(manor, chosen.Id), def.Workers, string.Join(", ", hands)));
            }

            if (def.Recipe is { } recipe)
            {
                text.Append('\n').Append(recipe.Inputs.Count > 0 ? ManorText.Wares(world, recipe.Inputs) + " → " : string.Empty).Append(ManorText.Wares(world, recipe.Outputs));
                if (!chosen.Supplied)
                {
                    text.Append(Loc.T(", 재료가 없어 쉰다"));
                }
            }

            return text.ToString();
        }

        switch (_page)
        {
            case Page.Build when _row >= 0:
            {
                EstateDef def = world.EstateList[_row];
                string? why = BuildBlock(world, manor, _row);
                return $"{def.Names.Local()}\n{ManorText.Estate(world, def)}{(why is null ? string.Empty : "\n, " + ManorText.Obstacle(why))}";
            }

            case Page.Build:
                return Loc.T("지을 것을 고르고 왼쪽 땅을 클릭한다. 집이 있어야 백성이 오고, 밭과 곳간이 있어야 먹고 산다. 성벽으로 고리를 닫으면 고을의 성벽이 높아진다.");
            case Page.People or Page.Defense when manor.CommonerById(_commoner) is { } c:
            {
                int age = c.AgeAt(world.Day, world.DaysPerYear);
                string home = manor.BuildingById(c.Home) is { } h ? world.EstateList[h.Estate].Names.Local() : Loc.T("집 없음");
                string promote = world.PromoteObstacle(manor, c) is { } why ? ManorText.Obstacle(why) : Loc.F("관직에 올릴 수 있다 (은 {0})", CampaignWorld.PromotionPrice);
                return Loc.F("{0}{1}, {2}세, {3}\n힘 {4}, 손재주 {5}, 꾀 {6}\n사는 곳: {7}\n{8}",
                    (c.Gifted ? "★ " : string.Empty), ManorText.Name(c, manor), age, ManorText.Job(c.Job), c.Brawn, c.Craft, c.Wits, home, promote);
            }

            case Page.People:
                return Loc.F("백성 {0}명, 일꾼 {1}, 병사 {2}, 쉬는 이 {3}\n재주가 {4} 넘는 이는 관직에 올려 새 가문을 연다.",
                    manor.People.Count, manor.People.Count(c => c.Job == CommonerJob.Worker), world.SoldiersOf(manor), manor.People.Count(c => c.Job == CommonerJob.Idle), CampaignWorld.PromotionTalent);
            case Page.Stores when _row >= 0:
            {
                WareDef ware = world.WareList[_row];
                string market = world.HasMarket(manor) ? string.Empty : "\n" + ManorText.Obstacle(ManorObstacle.Market);
                return $"{ware.Names.Local()} {manor.Stores[_row]}\n{ware.Description?.Local() ?? string.Empty}{market}"
                    + ConsignmentSummary(world, manor);
            }

            case Page.Stores:
                return Loc.F("양식 {0}/{1}, 물자 {2}/{3}, 무기 {4}/{5}\n어제 먹은 양식 {6}/{7}",
                    world.StoredIn(manor, WareStore.Food), world.StoreCapOf(manor, WareStore.Food), world.StoredIn(manor, WareStore.Goods), world.StoreCapOf(manor, WareStore.Goods),
                    world.StoredIn(manor, WareStore.Arms), world.StoreCapOf(manor, WareStore.Arms), manor.LastEaten, manor.LastNeed)
                    + Loc.F(", {0}종 먹음", manor.LastVariety) + ConsignmentSummary(world, manor);
            default:
            {
                ManorDefense d = world.DefenseOf(manor);
                (int spear, int archer, int infantry) = world.MenByRole(manor);
                string ring = d.Enclosed ? Loc.F("고리가 닫혔다 ({0}), 고을 성벽 +{1}", (d.StoneRing ? Loc.T("돌") : Loc.T("목책")), d.Walls) : Loc.T("고리가 열려 있다, 목책과 성문으로 대청을 둘러싼다");
                return Loc.F("{0}\n망루 {1}, 성문 {2} (튼튼함 {3})\n장정 {4}명: 창 {5}, 활 {6}, 보병 {7}\nM 으로 근처 아군에 합류시킨다",
                    ring, d.Towers, d.Gates, d.GateStrength, d.Men, spear, archer, infantry);
            }
        }
    }

    private void FillActions(CampaignWorld world, Manor manor, ManorFishStorage? fishStorage)
    {
        foreach (Node child in _actions!.GetChildren())
        {
            child.QueueFree();
        }

        bool mine = Mine;
        AddConsignmentCityAction(world, manor);
        AddFishStorageAction(fishStorage);
        if (_page == Page.Stores && world.ConsignmentOf(manor) is { Status: ConsignmentStatus.AwaitingCollection })
        {
            string? why = world.CollectConsignmentObstacle(manor);
            Button collect = Action(Loc.T("반송품 받기"), mine && why is null, () => _run!.CollectManorConsignment(manor));
            if (why is not null)
            {
                collect.TooltipText = ManorText.Obstacle(why);
            }
        }
        if (manor.BuildingById(_building) is { } b && _page != Page.Build)
        {
            EstateDef def = world.EstateList[b.Estate];
            if (def.Workers > 0 && b.Standing)
            {
                Action(Loc.T("+ 일꾼"), mine, AddWorker);
                Action(Loc.T("− 일꾼"), mine, RemoveWorker);
            }

            if (b.Estate != world.HallIndex)
            {
                Action(Loc.T("헐기 (Del)"), mine, DemolishSelected);
            }

            Action(Loc.T("선택 풀기"), true, () => SelectBuilding(-1));
            return;
        }

        switch (_page)
        {
            case Page.Build when _row >= 0:
                Action(_field!.Ghost == _row ? Loc.T("놓는 중… (오른쪽 클릭 취소)") : Loc.T("놓기"), mine && BuildBlock(world, manor, _row) is null, () => StartPlacing(_row));
                break;
            case Page.People or Page.Defense when manor.CommonerById(_commoner) is { } c:
                Action(Loc.T("일터 고르기"), mine, () =>
                {
                    _picking = true;
                    _field!.Ghost = -1;
                    ShowHover();
                });
                Action(Loc.T("병사로"), mine && c.Job != CommonerJob.Soldier && world.AssignObstacle(manor, c, CommonerJob.Soldier, -1, null) is null, () => _run!.AssignCommoner(manor, c.Id, CommonerJob.Soldier));
                Action(Loc.T("쉬게"), mine && c.Job != CommonerJob.Idle, () => _run!.AssignCommoner(manor, c.Id, CommonerJob.Idle));
                Action(Loc.F("관직에 올리기 (은 {0})", CampaignWorld.PromotionPrice), mine && world.PromoteObstacle(manor, c) is null, () =>
                {
                    _run!.PromoteCommoner(manor, c.Id);
                    Notice(Loc.F("{0} 관직에 올렸다, 새 가문이 선다", PeopleText.Object(ManorText.Name(c, manor))));
                    GameAudio.Play("jingles_NES00", -8f, 100);
                    _commoner = -1;
                    _row = -1;
                });
                break;
            case Page.Stores when _row >= 0:
                int ware = _row;
                Action(Loc.F("5 사기 (은 {0})", world.BuyPrice(manor, ware) * 5), mine && world.TradeObstacle(manor, ware, 5) is null, () => _run!.TradeWare(manor, ware, 5));
                Action(Loc.F("5 팔기 (은 {0})", world.SellPrice(manor, ware) * 5), mine && world.TradeObstacle(manor, ware, -5) is null, () => _run!.TradeWare(manor, ware, -5));
                if (world.CanConsignWare(ware) && world.ConsignmentOf(manor) is not { Pending: true })
                {
                    Action(Loc.T("위탁 판매"), mine, () => OpenConsignment(manor, ware));
                }
                break;
            case Page.Defense:
                Action(Loc.T("징집해 보내기 (M)"), mine && world.SoldiersOf(manor) > 0, MusterNow);
                break;
        }
    }

    private Button Action(string text, bool enabled, Action press)
    {
        Button button = Widgets.Button(text, Vector2.Zero, new Vector2(0, 16), small: true);
        button.CustomMinimumSize = new Vector2(Math.Max(40, text.Length * 7 + 12), 16);
        button.Disabled = !enabled;
        button.Pressed += () =>
        {
            press();
            Rebuild(force: true);
        };
        _actions!.AddChild(button);
        return button;
    }

    private void FillPolicy(Manor manor)
    {
        foreach (Node child in _policy!.GetChildren())
        {
            _policy.RemoveChild(child);
            child.QueueFree();
        }

        var budgets = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        budgets.AddThemeConstantOverride("separation", 2);
        _policy.AddChild(budgets);
        bool mine = Mine;
        budgets.AddChild(Policy(Loc.F("배급 {0}", ManorText.Ration(manor.Ration)), mine,
            () => _run!.ManorPolicy(manor, ration: (Ration)(((int)manor.Ration + 1) % 4))));
        budgets.AddChild(Policy(Loc.F("세금 {0}", ManorText.Levy(manor.Levy)), mine,
            () => _run!.ManorPolicy(manor, levy: (Levy)(((int)manor.Levy + 1) % 4))));
        _policy.AddChild(Policy(manor.Steward ? Loc.T("청지기 맡김") : Loc.T("손수 다스림"), mine,
            () => _run!.ManorPolicy(manor, steward: !manor.Steward)));
    }

    private static Button Policy(string text, bool enabled, Action press)
    {
        Button button = HotkeyButtons.Make(text);
        button.Alignment = HorizontalAlignment.Center;
        button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        button.Disabled = !enabled;
        button.Pressed += () =>
        {
            press();
            GameAudio.Play("click_003", -10f, 60);
        };
        return button;
    }
}
