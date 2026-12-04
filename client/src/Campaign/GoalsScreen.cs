using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The goals screen (숙원, Shift+G): the life's work the hero or the ruler carries, the stage they stand on and what the
/// next one asks, and every other road they could take instead (conquest is only one of them); the life's works the
/// world's people are climbing; and the book of lives, where every fulfilled life's work is told with its epilogue.
/// Pure presentation: choosing becomes a command through <see cref="CampaignRun"/>.
/// </summary>
public partial class GoalsScreen : Panel
{
    private const int W = 612;
    private const int H = 318;
    private const int Top = 46;
    private const int Bottom = H - 62;
    private const int ListX = 250;
    private const int RowH = 15;
    private const int Rows = 13;
    private const int WorldTallyRows = Rows - 1;

    private static string[] PageNames => new[] { Loc.T("나의 숙원"), Loc.T("세상의 숙원"), Loc.T("천추록") };

    private enum Page
    {
        Mine,
        World,
        Book,
    }

    private CampaignRun? _run;
    private Page _page;
    private int _pick;
    private int _scroll;
    private int _worldTallyPage;
    private string _built = string.Empty;
    private Label? _title;
    private Label? _who;
    private Label? _honour;
    private Label? _detail;
    private Label? _notice;
    private double _noticeLeft;
    private HBoxContainer? _tabs;
    private Button? _takeGoal;
    private Button? _setAsideGoal;
    private Button? _travelGoal;
    private Button? _worldTallyPrevious;
    private Button? _worldTallyNext;
    private Label? _worldTallyRange;
    private Control? _body;
    private Tween? _tween;
    private readonly List<int> _rows = new();

    internal event Action<AspirationTravelLead>? TravelGoalRequested;

    public override void _Ready()
    {
        Position = new Vector2((640 - W) / 2f, (360 - H) / 2f - 10);
        Size = new Vector2(W, H);
        Widgets.Skin(this, "panel_title");
        Visible = false;
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(300, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _tabs = new HBoxContainer { Position = new Vector2(W - 34 - PageNames.Length * 70, 5), MouseFilter = MouseFilterEnum.Ignore };
        _tabs.AddThemeConstantOverride("separation", 3);
        AddChild(_tabs);
        foreach (string name in PageNames)
        {
            var tab = new Label { Text = name, CustomMinimumSize = new Vector2(62, 12), HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            Widgets.Style(tab, TextStyle.Small);
            var box = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            box.AddThemeStyleboxOverride("panel", UiKit.Box("tab", 1));
            box.AddChild(tab);
            int index = _tabs.GetChildCount();
            PanelChrome.ClickableTab(box, () =>
            {
                Turn((Page)index);
                GameAudio.Play("bookFlip1", -10f, 60);
                Refresh();
            });
            _tabs.AddChild(box);
        }

        // The strip under the title: whose life it is, and the title a fulfilled life's work left them.
        AddChild(Widgets.Panel("well", new Vector2(8, 24), new Vector2(W - 16, 18)));
        _who = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(14, 27), new Vector2(330, 12), UiPalette.Cream);
        _who.ClipText = true;
        AddChild(_who);
        _honour = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(350, 27), new Vector2(250, 12), UiPalette.GoldHi, HorizontalAlignment.Right);
        _honour.ClipText = true;
        AddChild(_honour);

        _body = new Control { Position = Vector2.Zero, Size = Size, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_body);
        AddChild(new ColorRect { Position = new Vector2(8, Bottom + 1), Size = new Vector2(W - 16, 1), Color = new Color(UiPalette.Line, 0.7f), MouseFilter = MouseFilterEnum.Ignore });
        _detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, Bottom + 4), new Vector2(W - 24, 30));
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detail.ClipText = true;
        AddChild(_detail);
        HFlowContainer actions = PanelChrome.ActionBar(W, H, 0);
        AddChild(actions);
        _takeGoal = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, primary: true, small: true);
        _takeGoal.TooltipText = "Enter";
        _takeGoal.Pressed += TakeUp;
        actions.AddChild(_takeGoal);
        _setAsideGoal = HotkeyButtons.Make(string.Empty);
        _setAsideGoal.Pressed += SetAside;
        actions.AddChild(_setAsideGoal);
        _travelGoal = HotkeyButtons.Make(Loc.T("숙원 길잡이"), "map");
        _travelGoal.TooltipText = Loc.T("숙원 길잡이 (G)");
        _travelGoal.Pressed += PlanTravelGoal;
        actions.AddChild(_travelGoal);
        _worldTallyPrevious = AddTallyArrow("‹", Loc.T("이전 쪽"), 12, -1);
        _worldTallyRange = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(36, Bottom - 15),
            new Vector2(62, 14), UiPalette.Cream, HorizontalAlignment.Center);
        _worldTallyRange.VerticalAlignment = VerticalAlignment.Center;

        AddChild(_worldTallyRange);
        _worldTallyNext = AddTallyArrow("›", Loc.T("다음 쪽"), 101, 1);
        PanelChrome.MakeDraggable(this, "goals");
        AddChild(PanelChrome.CloseButton(W, "Shift+G / Esc", () =>
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
        }));
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(W - 330, 44), new Vector2(320, 12), UiPalette.Gold, HorizontalAlignment.Right);
        AddChild(_notice);
    }

    private Button AddTallyArrow(string arrow, string tooltip, float x, int direction)
    {
        Button button = Widgets.Button(arrow, new Vector2(x, Bottom - 15), new Vector2(20, 14), small: true, padding: 2);
        button.TooltipText = tooltip;
        button.Pressed += () => MoveWorldTally(direction);
        AddChild(button);
        return button;
    }

    private void MoveWorldTally(int direction)
    {
        if (_run is null || _page != Page.World)
        {
            return;
        }

        int last = Math.Max(0, _run.World.AspirationDefs.Count - 1) / WorldTallyRows;
        int next = Math.Clamp(_worldTallyPage + direction, 0, last);
        if (next != _worldTallyPage)
        {
            _worldTallyPage = next;
            Refresh();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { Pressed: true } wheel || _rows.Count == 0
            || wheel.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown))
        {
            return;
        }

        int direction = wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1;
        _pick = Math.Clamp(_pick + direction * 3, 0, _rows.Count - 1);
        Refresh();
        AcceptEvent();
    }

    public override void _Process(double delta)
    {
        if (_noticeLeft > 0)
        {
            _noticeLeft -= delta;
            if (_noticeLeft <= 0 && _notice is not null)
            {
                _notice.Text = string.Empty;
            }
        }
    }

    /// <summary>Shows the screen for the run's hero or ruler.</summary>
    public void Open(CampaignRun run)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        if (_page == Page.Mine)
        {
            _pick = PreferredGoal();
            _scroll = 0;
        }
        bool wasOpen = Visible && _tween is null;
        GetParent().MoveChild(this, -1);
        Visible = true;
        _built = string.Empty;
        if (!wasOpen && !UiFx.Still)
        {
            _tween?.Kill();
            PivotOffset = Size / 2;
            Modulate = new Color(1f, 1f, 1f, 0f);
            Scale = new Vector2(0.94f, 0.94f);
            _tween = CreateTween().SetParallel();
            _tween.TweenProperty(this, "modulate:a", 1f, UiTheme.Quick);
            _tween.TweenProperty(this, "scale", Vector2.One, UiTheme.Normal).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            _tween.Chain().TweenCallback(Callable.From(() => _tween = null));
        }

        Refresh();
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        _tween?.Kill();
        PivotOffset = Size / 2;
        _tween = CreateTween().SetParallel();
        _tween.TweenProperty(this, "modulate:a", 0f, 0.10);
        _tween.TweenProperty(this, "scale", new Vector2(0.96f, 0.96f), 0.10);
        _tween.Chain().TweenCallback(Callable.From(() =>
        {
            Visible = false;
            Modulate = Colors.White;
            Scale = Vector2.One;
            _tween = null;
        }));
    }

    /// <summary>Turns to a page by number: 0 mine, 1 the world's, 2 the book of lives.</summary>
    public void ShowPage(int page)
    {
        Turn((Page)Math.Clamp(page, 0, PageNames.Length - 1));
        Refresh();
    }

    private void Turn(Page page)
    {
        _page = page;
        _worldTallyPage = 0;
        _pick = page == Page.Mine ? PreferredGoal() : 0;
        _scroll = 0;
        _built = string.Empty;
    }

    private int PreferredGoal()
    {
        if (_run?.GoalHolder is not { } holder)
        {
            return 0;
        }

        CampaignWorld world = _run.World;
        int current = world.AspirationOf(holder.Id);
        return current >= 0
            ? current
            : Enumerable.Range(0, world.AspirationDefs.Count).FirstOrDefault(index => world.AspirationObstacle(holder, index) is null, 0);
    }

    // ---------------------------------------------------------------- keys

    /// <summary>Keys while the screen is open; returns true when the key was the screen's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        if (key.Keycode == Key.Escape || (key.Keycode == Key.G && key.ShiftPressed))
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
            return true;
        }

        if (key.Keycode == Key.Tab)
        {
            Turn((Page)(((int)_page + (key.ShiftPressed ? PageNames.Length - 1 : 1)) % PageNames.Length));
            GameAudio.Play("bookFlip1", -10f, 60);
            Refresh();
            return true;
        }

        if (_page == Page.World && key.Keycode is Key.Left or Key.Right)
        {
            MoveWorldTally(key.Keycode == Key.Left ? -1 : 1);
            return true;
        }

        int count = Math.Max(1, _rows.Count);
        switch (key.Keycode)
        {
            case Key.Up:
                _pick = (_pick + count - 1) % count;
                break;
            case Key.Down:
                _pick = (_pick + 1) % count;
                break;
            case Key.Enter or Key.KpEnter when _page == Page.Mine:
                TakeUp();
                break;
            case Key.D or Key.Delete when _page == Page.Mine:
                SetAside();
                break;
            case Key.G when _page == Page.Mine && _travelGoal is { Visible: true, Disabled: false }:
                PlanTravelGoal();
                return true;
            default:
                return true;
        }

        _built = string.Empty;
        Refresh();
        return true;
    }

    // ---------------------------------------------------------------- actions

    private int Picked() => _rows.Count == 0 ? -1 : _rows[Math.Clamp(_pick, 0, _rows.Count - 1)];

    private void TakeUp()
    {
        int a = Picked();
        if (a < 0 || _run!.GoalHolder is not { } holder)
        {
            Notice(Loc.T("숙원을 세울 사람이 없다"));
            return;
        }

        if (_run.World.AspirationObstacle(holder, a) is { } why)
        {
            Notice(CampaignRun.AspirationWhy(why));
            return;
        }

        bool climbing = _run.World.AspirationOf(holder.Id) >= 0 && _run.World.AspirationStageOf(holder.Id) > 0;
        _run.TakeAspiration(holder.Id, a);
        if (_run.World.AspirationOf(holder.Id) == a)
        {
            Notice(climbing
                ? Loc.F("새 숙원은 '{0}'이다. 전에 품은 뜻을 접으며 스트레스가 올랐다.", _run.AspirationName(a))
                : Loc.F("새 숙원은 '{0}'이다.", _run.AspirationName(a)));
        }
        else
        {
            Notice(Loc.T("시간이 흐르면 숙원 변경이 반영된다."));
        }

        Refresh();
        GameAudio.Play("bookFlip2", -6f, 80);
    }

    private void SetAside()
    {
        if (_run!.GoalHolder is not { } holder || _run.World.AspirationOf(holder.Id) < 0)
        {
            Notice(Loc.T("품은 숙원이 없다"));
            return;
        }

        _run.TakeAspiration(holder.Id, -1);
        Notice(_run.World.AspirationOf(holder.Id) < 0
            ? Loc.T("숙원을 내려놓았다") : Loc.T("시간이 흐르면 숙원 변경이 반영된다."));
        Refresh();
        GameAudio.Play("bookClose", -8f, 100);
    }

    private void Notice(string text)
    {
        if (_notice is not null)
        {
            _notice.Text = text;
            _noticeLeft = 2.6;
        }
    }

    private void PlanTravelGoal()
    {
        if (_run?.Hero is { } hero && _run.World.NextAspirationTravelLead(hero) is { } lead)
        {
            TravelGoalRequested?.Invoke(lead);
        }
        else
        {
            Notice(Loc.T("지도에 알려진 숙원 목적지까지 갈 수 있는 길이 없다."));
        }
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>Redraws when the day, the page or the selection changed.</summary>
    public void Refresh()
    {
        if (!Visible || _run is null || _body is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        PaintTabs();
        Character? holder = _run.GoalHolder;
        _title!.Text = Loc.T("평생의 숙원");
        _who!.Text = holder?.Post switch
        {
            CharacterPost.Ruler => $"{holder.Shown()} ({Loc.T("군주")})",
            CharacterPost.General => $"{holder.Shown()} ({Loc.T("장수")})",
            _ => holder?.Shown() ?? Loc.T("뜻을 세울 사람이 없다"),
        };
        _honour!.Text = holder is null || _run.HonourTitle(holder.Id) is not { Length: > 0 } honour ? string.Empty : Loc.F("이룬 숙원: {0}", honour);

        int current = holder is null ? -1 : world.AspirationOf(holder.Id);
        string key = $"{_page}|{_pick}|{_worldTallyPage}|{world.Day}|{world.Tick / 6}|{Loc.IsEnglish}|{holder?.Id}|{current}";
        if (key == _built)
        {
            return;
        }

        _built = key;
        foreach (Node child in _body.GetChildren())
        {
            child.QueueFree();
        }

        _takeGoal!.Visible = _setAsideGoal!.Visible = _page == Page.Mine;
        _travelGoal!.Visible = false;
        _worldTallyPrevious!.Visible = _worldTallyNext!.Visible = _worldTallyRange!.Visible =
            _page == Page.World && world.AspirationDefs.Count > WorldTallyRows;
        switch (_page)
        {
            case Page.Mine:
                DrawMine(world, holder);
                _takeGoal.Text = Loc.T("숙원으로 삼기");
                _takeGoal.Disabled = holder is null || world.AspirationObstacle(holder, Picked()) is not null;
                _setAsideGoal.Text = Loc.T("숙원 내려놓기");
                _setAsideGoal.Disabled = current < 0;
                break;
            case Page.World:
                DrawWorld(world);
                break;
            default:
                DrawBook(world);
                break;
        }
    }

    private void PaintTabs()
    {
        if (_tabs is null)
        {
            return;
        }

        for (int i = 0; i < _tabs.GetChildCount(); i++)
        {
            if (_tabs.GetChild(i) is PanelContainer box)
            {
                bool on = i == (int)_page;
                box.AddThemeStyleboxOverride("panel", UiKit.Box(on ? "tab_active" : "tab", 1));
                if (box.GetChild(0) is Label label)
                {
                    label.AddThemeColorOverride("font_color", on ? UiPalette.OnGold : UiPalette.Cream);
                }
            }
        }
    }

    private Label Text(string text, TextStyle style, Vector2 at, Vector2 size, Color? color = null, HorizontalAlignment align = HorizontalAlignment.Left, Control? parent = null)
    {
        // Sized once in the tree with clipping on: a label sized before grows to its whole line and keeps that width.
        Label label = Widgets.Text(text, style, at, null, color, align);
        label.ClipText = true;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        (parent ?? _body!).AddChild(label);
        label.Size = size;
        return label;
    }

    private Label Wrapped(string text, TextStyle style, Vector2 at, Vector2 size, Color? color = null)
    {
        Label label = Widgets.Text(text, style, at, null, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.ClipText = true;
        _body!.AddChild(label);
        label.Size = size;
        return label;
    }

    private void Meter(Vector2 at, float width, int value, int max, Color color, Control? parent = null)
    {
        (Panel track, ColorRect fill) = Widgets.Bar(at, new Vector2(width, 5), color);
        fill.Size = new Vector2(Math.Max(0f, (width - 2) * Math.Clamp(value, 0, max) / Math.Max(1, max)), 3);
        (parent ?? _body!).AddChild(track);
    }

    private void Clickable(Control control, Action action)
    {
        control.MouseFilter = MouseFilterEnum.Stop;
        control.MouseDefaultCursorShape = CursorShape.PointingHand;
        control.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
            {
                action();
                if (click.DoubleClick && _page == Page.Mine)
                {
                    TakeUp();
                }

                _built = string.Empty;
                Refresh();
            }
        };
    }

    private static Color ForColor(AspirationFor who) => who switch
    {
        AspirationFor.Ruler => UiPalette.Gold,
        AspirationFor.Subject => UiPalette.Leaf,
        _ => UiPalette.Sky,
    };

    /// <summary>Keeps the picked row on the visible part of a list.</summary>
    private void Follow()
    {
        _pick = Math.Clamp(_pick, 0, Math.Max(0, _rows.Count - 1));
        if (_pick < _scroll)
        {
            _scroll = _pick;
        }
        else if (_pick >= _scroll + Rows)
        {
            _scroll = _pick - Rows + 1;
        }
    }

    // ---------------------------------------------------------------- mine

    private void DrawMine(CampaignWorld world, Character? holder)
    {
        _rows.Clear();
        _rows.AddRange(Enumerable.Range(0, world.AspirationDefs.Count));
        Follow();
        int picked = Picked();

        // With no oath yet, the left card previews the proposed path. It becomes the progress card once taken.
        Panel card = Widgets.Panel("card", new Vector2(10, Top), new Vector2(ListX - 18, Bottom - Top - 4));
        _body!.AddChild(card);
        int a = holder is null ? -1 : world.AspirationOf(holder.Id);
        if (holder is null || a < 0)
        {
            if (holder is not null && picked >= 0)
            {
                DrawGoalPreview(card, world, world.AspirationDefs[picked]);
            }
            else
            {
                Text(Loc.T("아직 숙원이 없다"), TextStyle.Body, new Vector2(10, 8), new Vector2(ListX - 40, 14), UiPalette.GoldHi, parent: card);
            }
        }
        else
        {
            AspirationDef def = world.AspirationDefs[a];
            int stage = world.AspirationStageOf(holder.Id);
            Text(def.Names.Local(), TextStyle.Body, new Vector2(10, 6), new Vector2(ListX - 40, 14), UiPalette.GoldHi, parent: card);
            Text(Loc.F("{0}에 시작", _run!.MonthName(world.AspirationSinceOf(holder.Id) * CampaignWorld.TicksPerDay)), TextStyle.Muted, new Vector2(10, 21), new Vector2(ListX - 40, 10), parent: card);
            for (int s = 0; s < def.Stages.Count; s++)
            {
                float y = 36 + s * 15;
                bool done = s < stage;
                bool now = s == stage;
                string mark = done ? "●" : now ? "◐" : "○";
                Color color = done ? UiPalette.Jade : now ? UiPalette.GoldHi : UiPalette.CreamLo;
                Text($"{mark} {def.Stages[s].Title.Local()}", TextStyle.Small, new Vector2(12, y), new Vector2(ListX - 44, 12), color, parent: card);
            }

            float top = 40 + def.Stages.Count * 15;
            Text(Loc.T("다음 걸음에 필요한 것"), TextStyle.Small, new Vector2(10, top), new Vector2(ListX - 40, 12), UiPalette.Sky, parent: card);
            List<AspirationGoalState> goals = world.AspirationGoals(holder);
            _travelGoal!.Visible = _run.Hero is { } hero && hero.Id == holder.Id
                && goals.Any(g => !g.Met && CampaignWorld.IsTravelAspiration(g.Goal.Measure));
            _travelGoal.Disabled = holder.TravelTo >= 0 || !world.MayTravel(holder);
            for (int g = 0; g < goals.Count; g++)
            {
                AspirationGoalState goal = goals[g];
                float y = top + 15 + g * 22;
                Text(CampaignRun.GoalWord(goal.Goal), TextStyle.Small, new Vector2(12, y), new Vector2(130, 11), goal.Met ? UiPalette.Jade : UiPalette.Cream, parent: card);
                Text($"{Math.Min(goal.Now, goal.Needed)}/{goal.Needed}", TextStyle.Small, new Vector2(140, y), new Vector2(ListX - 168, 11), goal.Met ? UiPalette.Jade : UiPalette.Cream, HorizontalAlignment.Right, card);
                Meter(new Vector2(12, y + 13), ListX - 44, goal.Now, goal.Needed, goal.Met ? UiPalette.Jade : UiPalette.Gold, card);
            }
        }

        Text(Loc.T("숙원 목록"), TextStyle.Small, new Vector2(ListX, Top + 2), new Vector2(200, 11), UiPalette.GoldHi);
        for (int r = _scroll; r < Math.Min(_rows.Count, _scroll + Rows); r++)
        {
            int d = _rows[r];
            AspirationDef def = world.AspirationDefs[d];
            float y = Top + 16 + (r - _scroll) * RowH;
            bool chosen = r == _pick;
            string? why = holder is null ? "dead" : world.AspirationObstacle(holder, d);
            Panel row = Widgets.Panel(chosen ? "card_selected" : "card", new Vector2(ListX - 2, y), new Vector2(W - ListX - 8, RowH - 1));
            _body.AddChild(row);
            row.AddChild(new ColorRect { Position = new Vector2(1, 1), Size = new Vector2(3, RowH - 3), Color = ForColor(def.For), MouseFilter = MouseFilterEnum.Ignore });
            Color name = why is null || why == "held" ? UiPalette.Cream : UiPalette.CreamLo;
            Text((why == "held" ? "★ " : string.Empty) + def.Names.Local(), TextStyle.Small, new Vector2(8, 1), new Vector2(200, 11), name, parent: row);
            string tail = why is null || why == "held" ? CampaignRun.ForWord(def.For) : CampaignRun.AspirationWhy(why);
            Text(tail, TextStyle.Muted, new Vector2(210, 2), new Vector2(W - ListX - 230, 10), ForColor(def.For), HorizontalAlignment.Right, row);
            int index = r;
            Clickable(row, () => _pick = index);
        }

        _detail!.Text = string.Empty;
        if (holder is not null && picked >= 0)
        {
            string? blocked = world.AspirationObstacle(holder, picked);
            if (a >= 0)
            {
                AspirationDef def = world.AspirationDefs[picked];
                string description = def.Summary.Local();
                if (picked != a)
                {
                    description += "\n" + (blocked is null
                        ? string.Join(" → ", def.Stages.Select(stage => stage.Title.Local()))
                        : CampaignRun.AspirationWhy(blocked));
                }

                _detail.Text = description;
            }
            else if (a < 0 && blocked is not null)
            {
                _detail.Text = CampaignRun.AspirationWhy(blocked);
            }
        }
    }

    private void DrawGoalPreview(Panel card, CampaignWorld world, AspirationDef def)
    {
        Vector2 inner = card.Size - new Vector2(20, 0);
        Text(Loc.T("선택한 숙원"), TextStyle.Muted, new Vector2(10, 7), new Vector2(inner.X, 12), parent: card);
        Text(def.Names.Local(), TextStyle.Heading, new Vector2(10, 22), new Vector2(inner.X, 17), UiPalette.GoldHi, parent: card);
        var scroll = new ScrollContainer
        {
            Name = "AspirationPreview",
            Position = new Vector2(10, 44),
            Size = new Vector2(inner.X, card.Size.Y - 54),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        card.AddChild(scroll);
        Widgets.StyleVerticalScroll(scroll);
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
        column.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(column);

        void Line(string words, Color tone)
        {
            Label row = Widgets.Text(words, TextStyle.Small, Vector2.Zero, color: tone);
            row.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            column.AddChild(row);
        }

        Line(def.Summary.Local(), UiPalette.Cream);
        for (int i = 0; i < def.Stages.Count; i++)
        {
            Line($"{i + 1}. {def.Stages[i].Title.Local()}", UiPalette.CreamLo);
        }
        if (def.Stages.Count > 0)
        {
            Line(Loc.T("첫 단계에 필요한 것"), UiPalette.Sky);
            foreach (AspirationGoal goal in def.Stages[0].Goals)
            {
                Line($"{CampaignRun.GoalWord(goal)}  {world.AspirationNeed(goal)}", UiPalette.Cream);
            }
        }
    }

    // ---------------------------------------------------------------- the world's

    private void DrawWorld(CampaignWorld world)
    {
        _rows.Clear();
        _rows.AddRange(world.People
            .Where(p => p.IsAlive && world.AspirationOf(p.Id) >= 0)
            .OrderByDescending(p => world.AspirationStageOf(p.Id))
            .ThenByDescending(p => p.Fame)
            .ThenBy(p => p.Id)
            .Take(120)
            .Select(p => p.Id));

        // A count of who walks which road, so the many goals of the world show at a glance.
        var tally = new int[world.AspirationDefs.Count];
        foreach (Character p in world.People)
        {
            if (p.IsAlive && world.AspirationOf(p.Id) is var a && a >= 0)
            {
                tally[a]++;
            }
        }

        Text(Loc.T("숙원별 인원"), TextStyle.Small, new Vector2(12, Top + 2), new Vector2(200, 11), UiPalette.GoldHi);
        int start = _worldTallyPage * WorldTallyRows;
        int end = Math.Min(start + WorldTallyRows, tally.Length);
        _worldTallyPrevious!.Disabled = start == 0;
        _worldTallyNext!.Disabled = end == tally.Length;
        _worldTallyRange!.Text = $"{start + 1}–{end} / {tally.Length}";
        int populationMax = Math.Max(1, tally.DefaultIfEmpty().Max());
        int shown = 0;
        foreach (int a in Enumerable.Range(0, tally.Length).OrderByDescending(a => tally[a]).ThenBy(a => a)
            .Skip(start).Take(WorldTallyRows))
        {
            float y = Top + 16 + shown * RowH;
            Text(world.AspirationDefs[a].Names.Local(), TextStyle.Small, new Vector2(12, y), new Vector2(150, 11), UiPalette.Cream);
            Text(Loc.F("{0}명", tally[a]), TextStyle.Small, new Vector2(160, y), new Vector2(ListX - 180, 11), ForColor(world.AspirationDefs[a].For), HorizontalAlignment.Right);
            Meter(new Vector2(12, y + 11), ListX - 34, tally[a], populationMax, ForColor(world.AspirationDefs[a].For));
            shown++;
        }

        Text(Loc.T("숙원을 좇는 사람들"), TextStyle.Small, new Vector2(ListX, Top + 2), new Vector2(200, 11), UiPalette.GoldHi);
        if (_rows.Count == 0)
        {
            Text(Loc.T("아직 숙원을 세운 사람이 없다"), TextStyle.Muted, new Vector2(ListX, Top + 18), new Vector2(W - ListX - 12, 11));
            _detail!.Text = string.Empty;
            return;
        }

        Follow();
        for (int r = _scroll; r < Math.Min(_rows.Count, _scroll + Rows); r++)
        {
            Character person = world.CharacterById(_rows[r])!;
            int a = world.AspirationOf(person.Id);
            int stage = world.AspirationStageOf(person.Id);
            float y = Top + 16 + (r - _scroll) * RowH;
            Panel row = Widgets.Panel(r == _pick ? "card_selected" : "card", new Vector2(ListX - 2, y), new Vector2(W - ListX - 8, RowH - 1));
            _body!.AddChild(row);
            row.AddChild(new ColorRect { Position = new Vector2(1, 1), Size = new Vector2(3, RowH - 3), Color = ForColor(world.AspirationDefs[a].For), MouseFilter = MouseFilterEnum.Ignore });
            Text(person.Shown(), TextStyle.Small, new Vector2(8, 1), new Vector2(110, 11), UiPalette.Cream, parent: row);
            Text(_run!.AspirationName(a), TextStyle.Small, new Vector2(118, 1), new Vector2(130, 11), UiPalette.Sky, parent: row);
            string climbed = stage == 0 ? Loc.T("첫걸음") : _run.StageTitle(a, stage - 1);
            Text(Loc.F("{0} ({1}/{2})", climbed, stage, world.AspirationDefs[a].Stages.Count), TextStyle.Muted, new Vector2(250, 2), new Vector2(W - ListX - 270, 10), UiPalette.GoldHi, HorizontalAlignment.Right, row);
            int index = r;
            Clickable(row, () => _pick = index);
        }

        if (world.CharacterById(Picked()) is { } picked)
        {
            int a = world.AspirationOf(picked.Id);
            string where = picked.Faction >= 0 ? _run!.FactionName(picked.Faction) : Loc.T("떠돌이");
            _detail!.Text = a < 0 ? string.Empty : $"{picked.Shown()} ({where})\n{world.AspirationDefs[a].Summary.Local()}";
        }
    }

    // ---------------------------------------------------------------- the book of lives

    private void DrawBook(CampaignWorld world)
    {
        IReadOnlyList<LifeWork> works = world.LifeWorks;
        _rows.Clear();
        for (int i = works.Count - 1; i >= 0; i--)
        {
            _rows.Add(i);
        }

        if (_rows.Count == 0)
        {
            Wrapped(Loc.T("숙원을 이룬 인물의 이름과 이야기가 이곳에 실린다."),
                TextStyle.Body, new Vector2(16, Top + 10), new Vector2(W - 32, 60), UiPalette.Cream);
            _detail!.Text = string.Empty;
            return;
        }

        Follow();
        for (int r = _scroll; r < Math.Min(_rows.Count, _scroll + Rows); r++)
        {
            LifeWork work = works[_rows[r]];
            AspirationDef def = world.AspirationDefs[Math.Clamp(work.Aspiration, 0, world.AspirationDefs.Count - 1)];
            float y = Top + 2 + (r - _scroll) * RowH;
            Panel row = Widgets.Panel(r == _pick ? "card_selected" : "card", new Vector2(10, y), new Vector2(ListX - 18, RowH - 1));
            _body!.AddChild(row);
            row.AddChild(new ColorRect { Position = new Vector2(1, 1), Size = new Vector2(3, RowH - 3), Color = ForColor(def.For), MouseFilter = MouseFilterEnum.Ignore });
            Text(_run!.PersonName(work.Person), TextStyle.Small, new Vector2(8, 1), new Vector2(100, 11), UiPalette.Cream, parent: row);
            Text(def.Stages[^1].Title.Local(), TextStyle.Muted, new Vector2(108, 2), new Vector2(ListX - 130, 10), UiPalette.GoldHi, HorizontalAlignment.Right, row);
            int index = r;
            Clickable(row, () => _pick = index);
        }

        int picked = Picked();
        if (picked < 0)
        {
            return;
        }

        LifeWork chosen = works[picked];
        AspirationDef told = world.AspirationDefs[Math.Clamp(chosen.Aspiration, 0, world.AspirationDefs.Count - 1)];
        Panel page = Widgets.Panel("card", new Vector2(ListX, Top), new Vector2(W - ListX - 10, Bottom - Top - 4));
        _body!.AddChild(page);
        Text(Loc.F("{0}, {1}", _run!.PersonName(chosen.Person), told.Stages[^1].Title.Local()), TextStyle.Body, new Vector2(10, 6), new Vector2(W - ListX - 30, 14), UiPalette.GoldHi, parent: page);
        Text(Loc.F("{0}에 숙원을 이루다", _run.MonthName(chosen.Day * CampaignWorld.TicksPerDay)), TextStyle.Muted, new Vector2(10, 22), new Vector2(W - ListX - 30, 10), parent: page);
        Label epilogue = Widgets.Text(_run.AspirationText(told.Epilogue, chosen.Person), TextStyle.Small, new Vector2(10, 40), null, UiPalette.Cream);
        epilogue.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        page.AddChild(epilogue);
        epilogue.Size = new Vector2(W - ListX - 30, Bottom - Top - 60);
        _detail!.Text = told.Summary.Local();
    }
}
