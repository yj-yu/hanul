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
/// The court's state screen (조정, Shift+C): the council's seats as portrait cards with each minister's skill,
/// loyalty, duty and what it yields, the ministers' advice (진언) to follow with a key or a click, the ladders of law
/// with the reform under way and how the council speaks on each rung, and the estates of the realm with their approval
/// and its causes. Pure presentation: every action becomes a command through <see cref="CampaignRun"/>.
/// </summary>
public partial class CouncilScreen : Panel
{
    private const int W = 612;
    private const int H = 318;
    private const int Top = 46;
    private const int Bottom = H - 62;
    private const int Face = 30;

    private static string[] PageNames => new[] { Loc.T("조정 회의"), Loc.T("국법"), Loc.T("신분 세력") };

    private enum Page
    {
        Council,
        Laws,
        Estates,
    }

    private CampaignRun? _run;
    private Page _page;
    private int _seat;
    private int _group;
    private int _rung;
    private int _bloc;
    private int _candidate = -1;
    private string _built = string.Empty;
    private Label? _title;
    private Label? _authority;
    private ColorRect? _authorityFill;
    private Label? _reform;
    private ColorRect? _reformFill;
    private Panel? _reformTrack;
    private Label? _detail;
    private Label? _notice;
    private double _noticeLeft;
    private HBoxContainer? _tabs;
    private HFlowContainer? _actions;
    private string _actionsFor = string.Empty;
    private Control? _body;
    private Tween? _tween;
    private readonly List<CouncilAdvice> _advice = new();

    /// <summary>The player asked to answer the affairs waiting (they live on the realm screen).</summary>
    public event Action? AffairsWanted;

    public override void _Ready()
    {
        Position = new Vector2((640 - W) / 2f, (360 - H) / 2f - 10);
        Size = new Vector2(W, H);
        Widgets.Skin(this, "panel_title");
        Visible = false;
    }

    private void EnsureControls()
    {
        if (_title is not null) return;
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(300, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _tabs = new HBoxContainer { Position = new Vector2(W - 34 - PageNames.Length * 62, 5), MouseFilter = MouseFilterEnum.Ignore };
        _tabs.AddThemeConstantOverride("separation", 3);
        AddChild(_tabs);
        foreach (string name in PageNames)
        {
            var tab = new Label { Text = name, CustomMinimumSize = new Vector2(52, 12), HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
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

        // The strip under the title: authority and the reform under way.
        AddChild(Widgets.Panel("well", new Vector2(8, 24), new Vector2(W - 16, 18)));
        _authority = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(14, 27), new Vector2(150, 12), UiPalette.Cream);
        AddChild(_authority);
        (Panel aTrack, ColorRect aFill) = Widgets.Bar(new Vector2(166, 30), new Vector2(110, 6), UiPalette.Plum);
        AddChild(aTrack);
        _authorityFill = aFill;
        _reform = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(290, 27), new Vector2(200, 12), UiPalette.Jade);
        _reform.ClipText = true;
        AddChild(_reform);
        (Panel rTrack, ColorRect rFill) = Widgets.Bar(new Vector2(494, 30), new Vector2(104, 6), UiPalette.Jade);
        AddChild(rTrack);
        _reformTrack = rTrack;
        _reformFill = rFill;

        _body = new Control { Position = Vector2.Zero, Size = Size, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_body);
        AddChild(new ColorRect { Position = new Vector2(8, Bottom + 1), Size = new Vector2(W - 16, 1), Color = new Color(UiPalette.Line, 0.7f), MouseFilter = MouseFilterEnum.Ignore });
        _detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, Bottom + 4), new Vector2(W - 24, 30));
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_detail);
        _actions = PanelChrome.ActionBar(W, H, 0);
        AddChild(_actions);
        PanelChrome.MakeDraggable(this, "council");
        AddChild(PanelChrome.CloseButton(W, "Shift+C / Esc", () =>
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
        }));
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(W - 330, 44), new Vector2(320, 12), UiPalette.Gold, HorizontalAlignment.Right);
        AddChild(_notice);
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

    /// <summary>Shows the screen for the run's court.</summary>
    public void Open(CampaignRun run)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        EnsureControls();
        bool wasOpen = Visible && _tween is null;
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

    /// <summary>Turns to a page by number: 0 council, 1 laws, 2 estates.</summary>
    public void ShowPage(int page)
    {
        Turn((Page)Math.Clamp(page, 0, PageNames.Length - 1));
        Refresh();
    }

    private void Turn(Page page)
    {
        _page = page;
        _candidate = -1;
        _built = string.Empty;
    }

    private bool MayRule(CampaignWorld world, int f) => f >= 0 && (!_run!.HeroMode || world.RulerOf(f)?.Id == _run.HeroId);

    /// <summary>Keys while the screen is open; returns true when the key was the screen's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        CampaignWorld world = _run.World;
        int f = _run.ViewFaction;
        if (key.Keycode == Key.Escape || (key.Keycode == Key.C && key.ShiftPressed))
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

        if (f < 0)
        {
            return false;
        }

        bool rule = MayRule(world, f);
        bool handled = _page switch
        {
            Page.Council => CouncilKey(key, world, f, rule),
            Page.Laws => LawsKey(key, world, f, rule),
            _ => EstatesKey(key, world, f, rule),
        };
        if (handled)
        {
            _built = string.Empty;
            Refresh();
        }

        return handled || key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private bool Forbidden(bool rule)
    {
        if (!rule)
        {
            Notice(Loc.T("조정을 움직이는 것은 군주의 일이다"));
        }

        return !rule;
    }

    private bool CouncilKey(InputEventKey key, CampaignWorld world, int f, bool rule)
    {
        int seats = world.SeatList.Count;
        switch (key.Keycode)
        {
            case Key.Left:
                _seat = (_seat + seats - 1) % seats;
                _candidate = -1;
                return true;
            case Key.Right:
                _seat = (_seat + 1) % seats;
                _candidate = -1;
                return true;
            case Key.Up or Key.Down:
            {
                int cols = CouncilColumns(seats);
                _seat = Math.Min(seats - 1, _seat >= cols ? _seat - cols : _seat + cols);
                _candidate = -1;
                return true;
            }

            case Key.C:
            {
                List<Character> list = Candidates(world, f, _seat);
                _candidate = list.Count == 0 ? -1 : (_candidate + 1) % list.Count;
                return true;
            }

            case Key.Enter or Key.KpEnter:
            {
                if (Forbidden(rule))
                {
                    return true;
                }

                List<Character> list = Candidates(world, f, _seat);
                Character? pick = _candidate >= 0 && _candidate < list.Count ? list[_candidate] : world.BestCandidate(f, _seat);
                if (pick is null || pick == world.MinisterOf(f, _seat))
                {
                    Notice(Loc.T("앉힐 사람이 없다"));
                    return true;
                }

                _run!.AppointMinister(world.SeatList[_seat].Id, pick.Id);
                Notice(Loc.F("{0} 임명", pick.Shown()));
                GameAudio.Play("handleCoins1", -8f, 80);
                _candidate = -1;
                return true;
            }

            case Key.X:
                if (!Forbidden(rule) && world.MinisterOf(f, _seat) is { } minister)
                {
                    _run!.AppointMinister(world.SeatList[_seat].Id, -1);
                    Notice(Loc.F("{0} 파직", minister.Shown()));
                }

                return true;
            case Key.D:
            {
                if (Forbidden(rule))
                {
                    return true;
                }

                SeatDef seat = world.SeatList[_seat];
                int next = (world.StateOf(f).Duties[_seat] + 1) % seat.Duties.Count;
                _run!.SetDuty(seat.Id, seat.Duties[next].Key);
                Notice(Loc.F("직무: {0}", seat.Duties[next].Names.Local()));
                return true;
            }

            case >= Key.Key1 and <= Key.Key6:
            {
                int n = (int)(key.Keycode - Key.Key1);
                if (n < _advice.Count)
                {
                    Follow(world, f, _advice[n], rule);
                }

                return true;
            }

            default:
                return false;
        }
    }

    private bool LawsKey(InputEventKey key, CampaignWorld world, int f, bool rule)
    {
        int groups = world.LawGroupList.Count;
        switch (key.Keycode)
        {
            case Key.Up:
                _group = (_group + groups - 1) % groups;
                _rung = CurrentRung(world, f, _group);
                return true;
            case Key.Down:
                _group = (_group + 1) % groups;
                _rung = CurrentRung(world, f, _group);
                return true;
            case Key.Left:
                _rung = Math.Max(0, _rung - 1);
                return true;
            case Key.Right:
                _rung = Math.Min(world.LawsOfGroup(_group).Count - 1, _rung + 1);
                return true;
            case Key.Enter or Key.KpEnter:
            {
                if (Forbidden(rule))
                {
                    return true;
                }

                int law = world.LawsOfGroup(_group)[_rung];
                string? why = world.ReformObstacle(f, law);
                if (why is null)
                {
                    _run!.Reform(world.LawList[law].Id);
                    Notice(Loc.F("개혁 시작: {0}", world.LawList[law].Names.Local()));
                    GameAudio.Play("bookFlip2", -6f, 80);
                }
                else
                {
                    Notice(ObstacleText(world, f, law, why));
                }

                return true;
            }

            case Key.X or Key.Backspace:
                if (!Forbidden(rule) && world.StateOf(f).Reform >= 0)
                {
                    _run!.Reform(null);
                    Notice(Loc.T("개혁을 그만두었다 (권위는 돌아오지 않는다)"));
                }

                return true;
            default:
                return false;
        }
    }

    private bool EstatesKey(InputEventKey key, CampaignWorld world, int f, bool rule)
    {
        int blocs = world.BlocList.Count;
        switch (key.Keycode)
        {
            case Key.Left:
                _bloc = (_bloc + blocs - 1) % blocs;
                return true;
            case Key.Right:
                _bloc = (_bloc + 1) % blocs;
                return true;
            case Key.Enter or Key.KpEnter:
            {
                int remedy = Remedy(world, f, _bloc);
                if (remedy < 0)
                {
                    Notice(Loc.T("지금 이 세력을 달랠 법이 없다"));
                    return true;
                }

                _page = Page.Laws;
                _group = world.GroupOfLaw(remedy);
                _rung = world.LawList[remedy].Level;
                return true;
            }

            default:
                return false;
        }
    }

    private void Follow(CampaignWorld world, int f, CouncilAdvice advice, bool rule)
    {
        switch (advice.Kind)
        {
            case AdviceKind.Disloyal:
                _seat = advice.Target;
                Notice(Loc.T("충성을 얻으려면 그가 바라는 법을 세우거나 다른 사람을 앉히라"));
                return;
            case AdviceKind.BlocAngry when advice.Target < 0:
                Turn(Page.Estates);
                _bloc = advice.Subject;
                return;
            case AdviceKind.Affair:
                AffairsWanted?.Invoke();
                return;
        }

        if (Forbidden(rule))
        {
            return;
        }

        switch (advice.Kind)
        {
            case AdviceKind.FillSeat or AdviceKind.BetterMinister:
                _run!.AppointMinister(world.SeatList[advice.Target].Id, advice.Subject);
                break;
            case AdviceKind.ChangeDuty:
                _run!.SetDuty(world.SeatList[advice.Seat].Id, world.SeatList[advice.Seat].Duties[advice.Subject].Key);
                break;
            case AdviceKind.Reform:
                _run!.Reform(world.LawList[advice.Subject].Id);
                break;
            case AdviceKind.BlocAngry:
                _run!.Reform(world.LawList[advice.Target].Id);
                break;
            case AdviceKind.Tax:
                _run!.Tax((TaxLevel)advice.Subject);
                break;
            case AdviceKind.Research:
                _run!.Research(world.DoctrineList[advice.Subject].Id);
                break;
            case AdviceKind.Build:
                _run!.Build(advice.Subject, world.BuildingList[advice.Target].Id);
                break;
        }

        Notice(Loc.T("진언을 따랐다"));
        GameAudio.Play("handleCoins1", -8f, 80);
    }

    private void Notice(string text)
    {
        if (_notice is not null)
        {
            _notice.Text = text;
            _noticeLeft = 2.4;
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
        int f = _run.ViewFaction;
        if (f < 0 || world.SeatList.Count == 0)
        {
            _title!.Text = Loc.T("조정");
            _detail!.Text = Loc.T("섬기는 조정이 없다");
            return;
        }

        string key = $"{_page}|{_seat}|{_group}|{_rung}|{_bloc}|{_candidate}|{world.Day}|{world.Tick / 6}|{Loc.IsEnglish}";
        PaintTabs();
        Strip(world, f);
        if (key == _built)
        {
            return;
        }

        _built = key;
        foreach (Node child in _body.GetChildren())
        {
            child.QueueFree();
        }

        _title!.Text = Loc.F("조정, {0}", world.Factions[f].Names.Local());
        string footer;
        switch (_page)
        {
            case Page.Council:
                DrawCouncil(world, f);
                footer = Loc.T("←→ 대신 고르기  /  C 후보 보기  /  Enter 임명  /  D 직무 바꾸기  /  X 파직  /  1~6 진언 따르기  /  Tab 다음 쪽");
                break;
            case Page.Laws:
                DrawLaws(world, f);
                footer = Loc.T("↑↓ 갈래  /  ←→ 단계  /  Enter 개혁 시작  /  X 개혁 그만두기  /  한 번에 한 단계씩, 한 번에 한 법만 고칠 수 있다  /  Tab 다음 쪽");
                break;
            default:
                DrawEstates(world, f);
                footer = Loc.T("←→ 세력 고르기  /  Enter 달랠 법 보기  /  흡족(65 이상)하면 이롭고 불만(35 이하)이면 해롭다  /  Tab 다음 쪽");
                break;
        }

        if (_actions is not null && _actionsFor != footer)
        {
            _actionsFor = footer;
            PanelChrome.FillActions(_actions, footer, "Tab");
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

    private void Strip(CampaignWorld world, int f)
    {
        FactionState state = world.StateOf(f);
        _authority!.Text = Loc.F("권위 {0}/{1}  ({2}{3}/일)", state.Authority, CampaignWorld.MaxAuthority, state.LastAuthority >= 0 ? "+" : string.Empty, state.LastAuthority);
        _authorityFill!.Size = new Vector2(108f * state.Authority / CampaignWorld.MaxAuthority, 4);
        if (state.Reform >= 0)
        {
            int done = state.ReformDays - state.ReformLeft;
            _reform!.Text = Loc.F("개혁 중: {0}  {1}/{2}일", world.LawList[state.Reform].Names.Local(), done, state.ReformDays);
            _reformTrack!.Visible = true;
            _reformFill!.Size = new Vector2(102f * done / Math.Max(1, state.ReformDays), 4);
        }
        else
        {
            _reform!.Text = Loc.T("개혁 없음, 국법 쪽에서 고칠 법을 고른다");
            _reformTrack!.Visible = false;
        }
    }

    private static Color Mood(int approval) => approval >= CampaignWorld.PleasedApproval ? UiPalette.Jade
        : approval <= CampaignWorld.UnrestApproval ? UiPalette.Vermilion
        : approval <= CampaignWorld.AngryApproval ? UiPalette.Gold
        : UiPalette.Sky;

    private static string MoodName(int approval) => approval >= CampaignWorld.PleasedApproval ? Loc.T("흡족")
        : approval <= CampaignWorld.UnrestApproval ? Loc.T("소요")
        : approval <= CampaignWorld.AngryApproval ? Loc.T("불만")
        : Loc.T("평온");

    private Label Text(string text, TextStyle style, Vector2 at, Vector2 size, Color? color = null, HorizontalAlignment align = HorizontalAlignment.Left, Control? parent = null)
    {
        Label label = Widgets.Text(text, style, at, size, color, align);
        // Clip only after the label has grown to its text, then pin it back to its box; long English names end in an
        // ellipsis and show whole in the tooltip instead of running over their neighbours.
        label.ClipText = true;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        label.Size = size;
        if (text.Length > 0 && label.GetThemeFont("font").GetStringSize(text, HorizontalAlignment.Left, -1, label.GetThemeFontSize("font_size")).X > size.X)
        {
            label.TooltipText = text;
            label.MouseFilter = Control.MouseFilterEnum.Pass;
        }

        (parent ?? _body!).AddChild(label);
        label.Size = size;
        return label;
    }

    private void Meter(Vector2 at, float width, int value, int max, Color color, Control? parent = null)
    {
        (Panel track, ColorRect fill) = Widgets.Bar(at, new Vector2(width, 5), color);
        fill.Size = new Vector2(Math.Max(0f, (width - 2) * Math.Clamp(value, 0, max) / max), 3);
        (parent ?? _body!).AddChild(track);
    }

    private Control Portrait(CampaignWorld world, Character? person, int size, Vector2 at, Color trim, Control? parent = null)
    {
        Texture2D? face = person is null ? null
            : FaceArt.ForHud(PortraitArt.ForCharacter(world, person, _run!.HeroId, 64))
                ?? PortraitArt.General(person.Culture, 64);
        var frame = Widgets.Panel("well", at, new Vector2(size + 2, size + 2));
        frame.AddChild(new ColorRect { Position = Vector2.Zero, Size = new Vector2(size + 2, 1), Color = trim, MouseFilter = MouseFilterEnum.Ignore });
        if (face is not null)
        {
            // The expand mode goes first: a texture set before it would hold the rect at the picture's own size.
            var picture = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                ClipContents = true,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            picture.Texture = face;
            picture.Position = new Vector2(1, 1);
            picture.Size = new Vector2(size, size);
            frame.ClipContents = true;
            frame.AddChild(picture);
            PortraitLife.Attach(picture, face, animate: false);
        }
        else
        {
            frame.AddChild(Widgets.Text("?", TextStyle.Heading, new Vector2(0, size / 2f - 7), new Vector2(size + 2, 14), UiPalette.Muted, HorizontalAlignment.Center));
        }

        (parent ?? _body!).AddChild(frame);
        return frame;
    }

    private static void Clickable(Control control, Action action)
    {
        control.MouseFilter = MouseFilterEnum.Stop;
        control.MouseDefaultCursorShape = CursorShape.PointingHand;
        control.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                action();
            }
        };
    }

    // ---------------------------------------------------------------- the council page

    private List<Character> Candidates(CampaignWorld world, int f, int seat)
    {
        Ability ability = world.SeatList[seat].Ability;
        return world.People.Where(p => world.MayCouncil(p, f) && world.SeatOf(p) != seat)
            .OrderByDescending(p => p.Get(ability)).ThenByDescending(p => p.Loyalty).ThenBy(p => p.Id).Take(8).ToList();
    }

    /// <summary>Seat cards per row: three for the classic six seats, four once the council has grown past them.</summary>
    private static int CouncilColumns(int seats) => seats > 6 ? 4 : 3;

    private void DrawCouncil(CampaignWorld world, int f)
    {
        FactionState state = world.StateOf(f);
        int seats = Math.Min(world.SeatList.Count, 8);
        int cols = CouncilColumns(seats);
        int cardW = (400 - (cols - 1) * 4) / cols;
        const int cardH = 102;
        int face = cols > 3 ? 24 : Face;
        int textX = face + 12;
        int textW = cardW - textX - 4;
        int meterX = textX + (cols > 3 ? 30 : 40);
        int meterW = cardW - meterX - 6;
        for (int s = 0; s < seats; s++)
        {
            SeatDef seat = world.SeatList[s];
            Character? minister = world.MinisterOf(f, s);
            var at = new Vector2(10 + (s % cols) * (cardW + 4), Top + 4 + (s / cols) * (cardH + 4));
            Panel card = Widgets.Panel(s == _seat ? "card_selected" : "card", at, new Vector2(cardW, cardH));
            _body!.AddChild(card);
            int index = s;
            Clickable(card, () =>
            {
                _seat = index;
                _candidate = -1;
                _built = string.Empty;
                Refresh();
            });
            bool narrow = cols > 3;
            Text(seat.Names.Local(), TextStyle.Small, new Vector2(6, 3), new Vector2(narrow ? cardW - 12 : cardW - 30, 11), UiPalette.GoldHi, parent: card);
            if (!narrow)
            {
                Text(LifeText.AbilityName(seat.Ability), TextStyle.Muted, new Vector2(cardW - 26, 3), new Vector2(20, 11), align: HorizontalAlignment.Right, parent: card);
            }

            Portrait(world, minister, face, new Vector2(6, 17), minister is null ? UiPalette.Line : minister.Loyalty < CampaignWorld.SulkingLoyalty ? UiPalette.Vermilion : UiPalette.Gold, card);
            if (minister is null)
            {
                Text(Loc.T("빈자리"), TextStyle.Body, new Vector2(textX, 18), new Vector2(textW, 14), UiPalette.Muted, parent: card);
                Text(Loc.T("Enter로 추천 인물 임명"), TextStyle.Muted, new Vector2(textX, 34), new Vector2(textW, 11), parent: card);
            }
            else if (narrow)
            {
                // Narrow cards: the two numbers on one line, their bars stacked under it.
                Text(minister.Shown(), TextStyle.Body, new Vector2(textX, 15), new Vector2(textW, 14), parent: card);
                int ability = minister.Get(seat.Ability);
                Meter(new Vector2(textX, 31), textW - 2, ability, 100, UiPalette.Sky, card);
                Meter(new Vector2(textX, 37), textW - 2, minister.Loyalty, 100, minister.Loyalty < CampaignWorld.SulkingLoyalty ? UiPalette.Vermilion : UiPalette.Jade, card);
                Text(Loc.F("재주 {0}, 충성 {1}", ability, minister.Loyalty), TextStyle.Muted, new Vector2(6, 43), new Vector2(cardW - 12, 10), parent: card);
            }
            else
            {
                Text(minister.Shown(), TextStyle.Body, new Vector2(textX, 16), new Vector2(textW, 14), parent: card);
                int ability = minister.Get(seat.Ability);
                Text(Loc.F("재주 {0}", ability), TextStyle.Muted, new Vector2(textX, 30), new Vector2(meterX - textX, 10), parent: card);
                Meter(new Vector2(meterX, 33), meterW, ability, 100, UiPalette.Sky, card);
                Text(Loc.F("충성 {0}", minister.Loyalty), TextStyle.Muted, new Vector2(textX, 40), new Vector2(meterX - textX, 10), parent: card);
                Meter(new Vector2(meterX, 43), meterW, minister.Loyalty, 100, minister.Loyalty < CampaignWorld.SulkingLoyalty ? UiPalette.Vermilion : UiPalette.Jade, card);
            }

            DutyDef duty = seat.Duties[state.Duties[s]];
            PanelContainer chip = Widgets.Chip("chip");
            chip.Position = new Vector2(6, 55);
            chip.AddChild(Widgets.Text(duty.Names.Local(), TextStyle.Small, Vector2.Zero, null, UiPalette.Cream));
            card.AddChild(chip);
            string yield = minister is null ? Loc.T("자리가 비어 일하지 않는다") : RealmPanel.Effects(world.DutyYield(f, s));
            Label yieldLabel = Text(yield, TextStyle.Small, new Vector2(6, 71), new Vector2(cardW - 12, 30), UiPalette.Jade, parent: card);
            yieldLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            yieldLabel.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
            yieldLabel.ClipText = false;
            yieldLabel.Size = new Vector2(cardW - 12, 30);
            UiFx.PopIn(card, 0.02 * s);
        }

        // The ministers' advice, most pressing first.
        _advice.Clear();
        _advice.AddRange(world.AdviceFor(f).Take(6));
        const int adviceX = 414;
        Text(Loc.T("진언"), TextStyle.Heading, new Vector2(adviceX, Top + 2), new Vector2(80, 14), UiPalette.GoldHi);
        Text(Loc.F("{0}건", world.AdviceFor(f).Count), TextStyle.Muted, new Vector2(W - 70, Top + 4), new Vector2(60, 11), align: HorizontalAlignment.Right);
        if (_advice.Count == 0)
        {
            Text(Loc.T("대신들이 지금은 아뢸 것이 없다 한다."), TextStyle.Small, new Vector2(adviceX, Top + 22), new Vector2(190, 12), UiPalette.Muted);
        }

        for (int i = 0; i < _advice.Count; i++)
        {
            CouncilAdvice advice = _advice[i];
            var at = new Vector2(adviceX, Top + 20 + i * 31);
            Panel row = Widgets.Panel("card", at, new Vector2(W - adviceX - 10, 28));
            _body!.AddChild(row);
            int n = i;
            Clickable(row, () =>
            {
                Follow(world, f, _advice[n], MayRule(world, f));
                _built = string.Empty;
                Refresh();
            });
            Character? speaker = advice.Seat >= 0 ? world.MinisterOf(f, advice.Seat) : null;
            Portrait(world, speaker, 20, new Vector2(4, 3), advice.Priority >= 70 ? UiPalette.Vermilion : advice.Priority >= 50 ? UiPalette.Gold : UiPalette.Line, row);
            PanelContainer keycap = Widgets.KeyCap((i + 1).ToString());
            keycap.Position = new Vector2(row.Size.X - 14, 3);
            row.AddChild(keycap);
            string who = speaker is not null ? $"{world.SeatList[advice.Seat].Names.Local()} {speaker.Shown()}" : Loc.T("승지");
            Text(who, TextStyle.Muted, new Vector2(28, 2), new Vector2(row.Size.X - 46, 10), parent: row);
            Text(AdviceText(world, f, advice), TextStyle.Small, new Vector2(28, 13), new Vector2(row.Size.X - 32, 12), advice.Priority >= 70 ? UiPalette.GoldHi : UiPalette.Cream, parent: row);
        }

        _detail!.Text = SeatDetail(world, f, _seat);
    }

    private string SeatDetail(CampaignWorld world, int f, int s)
    {
        SeatDef seat = world.SeatList[s];
        Character? minister = world.MinisterOf(f, s);
        string head = (seat.Description?.Local() ?? seat.Names.Local()) + "  ";
        string duties = string.Join(" / ", seat.Duties.Select((d, i) => (i == world.StateOf(f).Duties[s] ? "▶" : string.Empty) + d.Names.Local() + " " + RealmPanel.Effects(d.Effects)));
        List<Character> candidates = Candidates(world, f, s);
        string pick = string.Empty;
        if (_candidate >= 0 && _candidate < candidates.Count)
        {
            Character c = candidates[_candidate];
            int diff = c.Get(seat.Ability) - (minister?.Get(seat.Ability) ?? 0);
            pick = "\n" + Loc.F("후보 {0}/{1}: {2}, 재주 {3} ({4}{5}), 충성 {6}, {7}, {8}", _candidate + 1, candidates.Count, c.Shown(), c.Get(seat.Ability), diff >= 0 ? "+" : string.Empty, diff, c.Loyalty, PeopleText.Trait(c.TraitA), PeopleText.Trait(c.TraitB));
        }
        else if (minister is not null)
        {
            pick = "\n" + Loc.F("{0}, {1}, {2}, 재주 50이면 직무 효과 그대로, 100이면 두 배, 충성 30 아래면 절반", minister.Shown(), PeopleText.Trait(minister.TraitA), PeopleText.Trait(minister.TraitB));
        }

        return head + duties + pick;
    }

    private string AdviceText(CampaignWorld world, int f, CouncilAdvice a) => a.Kind switch
    {
        AdviceKind.FillSeat => Loc.F("빈자리 {0}: {1} 추천 (재주 {2})", world.SeatList[a.Target].Names.Local(), PersonOf(world, a.Subject), a.Value),
        AdviceKind.BetterMinister => Loc.F("{0} 교체: {1} (재주 +{2})", world.SeatList[a.Target].Names.Local(), PersonOf(world, a.Subject), a.Value),
        AdviceKind.ChangeDuty => Loc.F("직무 전환 → {0}", world.SeatList[a.Seat].Duties[a.Subject].Names.Local()),
        AdviceKind.Disloyal => Loc.F("{0} 충성 흔들림 ({1})", PersonOf(world, a.Subject), a.Value),
        AdviceKind.Reform => Loc.F("개혁 건의: {0} (찬성 {1})", world.LawList[a.Subject].Names.Local(), a.Value),
        AdviceKind.BlocAngry => a.Target >= 0
            ? Loc.F("{0} 불만 {1} → {2}", world.BlocList[a.Subject].Names.Local(), a.Value, world.LawList[a.Target].Names.Local())
            : Loc.F("{0} 불만 {1}", world.BlocList[a.Subject].Names.Local(), a.Value),
        AdviceKind.Tax => Loc.F("세율 → {0}", CampaignRun.TaxName((TaxLevel)a.Subject)),
        AdviceKind.Research => Loc.F("연구 건의: {0}", world.DoctrineList[a.Subject].Names.Local()),
        AdviceKind.Build => Loc.F("공사 건의: {0} ({1})", world.BuildingList[a.Target].Names.Local(), world.RegionData(a.Subject).Names.Local()),
        _ => Loc.F("나랏일 대기: {0} (기한 {1}일)", world.AffairList[a.Target].Names.Local(), a.Value),
    };

    private static string PersonOf(CampaignWorld world, int id) => world.CharacterById(id)?.Shown() ?? "?";

    // ---------------------------------------------------------------- the laws page

    private static int CurrentRung(CampaignWorld world, int f, int group) => world.LawList[world.LawInForce(f, group)].Level;

    private void DrawLaws(CampaignWorld world, int f)
    {
        FactionState state = world.StateOf(f);
        const int rowH = 29;
        const int nameW = 92;
        for (int g = 0; g < world.LawGroupList.Count; g++)
        {
            float y = Top + 2 + g * rowH;
            if (g == _group)
            {
                _body!.AddChild(Widgets.Panel("card", new Vector2(8, y - 1), new Vector2(W - 16, rowH - 1)));
            }

            Text(world.LawGroupList[g].Names.Local(), TextStyle.Small, new Vector2(14, y + 3), new Vector2(nameW - 8, 11), g == _group ? UiPalette.GoldHi : UiPalette.Cream);
            Text(world.LawGroupList[g].Description?.Local() ?? string.Empty, TextStyle.Muted, new Vector2(14, y + 14), new Vector2(nameW - 6, 10));
            List<int> rungs = world.LawsOfGroup(g);
            int current = world.LawInForce(f, g);
            float chipW = (W - 20 - nameW - (rungs.Count - 1) * 12f) / Math.Max(1, rungs.Count);
            for (int i = 0; i < rungs.Count; i++)
            {
                int law = rungs[i];
                LawDef def = world.LawList[law];
                float x = 10 + nameW + i * (chipW + 12);
                if (i > 0)
                {
                    Text("›", TextStyle.Small, new Vector2(x - 10, y + 7), new Vector2(8, 11), UiPalette.Muted, HorizontalAlignment.Center);
                }

                bool inForce = law == current;
                bool target = law == state.Reform;
                bool picked = g == _group && i == _rung;
                string? why = world.ReformObstacle(f, law);
                string piece = inForce ? "chip_gold" : target ? "chip_jade" : "tab";
                Panel chip = Widgets.Panel(piece, new Vector2(x, y + 2), new Vector2(chipW, rowH - 6));
                _body!.AddChild(chip);
                if (picked)
                {
                    _body.AddChild(Widgets.Panel("card_selected", new Vector2(x - 1, y + 1), new Vector2(chipW + 2, rowH - 4)));
                }

                Color ink = inForce ? UiPalette.OnGold : target ? UiPalette.Cream : why is "doctrine" ? UiPalette.Muted : UiPalette.Cream;
                string sub = inForce ? Loc.T("시행 중") : target ? Loc.F("개혁 {0}일 남음", state.ReformLeft)
                    : why is null or "authority" ? Loc.F("권위 {0}, 찬성 {1}", world.ReformCost(f, law), world.SupportFor(f, law))
                    : why is "doctrine" ? Loc.T("교리 필요") : string.Empty;
                Text((why is "doctrine" ? "※ " : string.Empty) + def.Names.Local(), TextStyle.Small, new Vector2(4, sub.Length == 0 ? 6 : 1), new Vector2(chipW - 8, 11), ink, HorizontalAlignment.Center, chip);
                Text(sub, TextStyle.Muted, new Vector2(4, 10), new Vector2(chipW - 8, 12), inForce ? UiPalette.OnGold : null, HorizontalAlignment.Center, chip);
                int gi = g;
                int ri = i;
                Clickable(chip, () =>
                {
                    _group = gi;
                    _rung = ri;
                    _built = string.Empty;
                    Refresh();
                });
            }
        }

        _rung = Math.Clamp(_rung, 0, world.LawsOfGroup(_group).Count - 1);
        _detail!.Text = LawDetail(world, f, world.LawsOfGroup(_group)[_rung]);
    }

    private string LawDetail(CampaignWorld world, int f, int law)
    {
        LawDef def = world.LawList[law];
        string blocs = string.Join(" ", world.BlocList.Select((b, i) => (b, v: world.LawBloc(law, i))).Where(x => x.v != 0).Select(x => $"{x.b.Names.Local()}{(x.v > 0 ? "+" : string.Empty)}{x.v}"));
        var voices = new List<string>();
        for (int s = 0; s < world.SeatList.Count; s++)
        {
            if (world.MinisterOf(f, s) is { } minister && world.LawInForce(f, world.GroupOfLaw(law)) != law)
            {
                int stance = world.StanceOn(minister, f, law);
                if (stance != 0)
                {
                    voices.Add($"{minister.Shown()}{(stance > 0 ? "▲" : "▼")}");
                }
            }
        }

        string why = world.ReformObstacle(f, law) is { } w ? ", " + ObstacleText(world, f, law, w) : string.Empty;
        return Loc.F("{0} — {1}", def.Names.Local(), def.Description?.Local() ?? string.Empty) + "\n"
            + Loc.F("효과 {0}, 세력 {1}, {2}일{3}", RealmPanel.Effects(def.Effects), blocs.Length > 0 ? blocs : "-", world.ReformDaysOf(f, law), why)
            + (voices.Count > 0 ? ", " + Loc.F("조정: {0}", string.Join(" ", voices)) : string.Empty);
    }

    private static string ObstacleText(CampaignWorld world, int f, int law, string why) => why switch
    {
        "reforming" => Loc.T("이미 다른 법을 고치는 중이다"),
        "in_force" => Loc.T("이미 시행 중인 법이다"),
        "far" => Loc.T("한 번에 한 단계씩만 고칠 수 있다"),
        "doctrine" => Loc.F("교리 '{0}'이 필요하다", world.LawList[law].Doctrine is { } d ? world.DoctrineList[world.DoctrineIndexOf(d)].Names.Local() : "?"),
        "authority" => Loc.F("권위가 모자란다 ({0}/{1})", world.StateOf(f).Authority, world.ReformCost(f, law)),
        _ => why,
    };

    // ---------------------------------------------------------------- the estates page

    private static int Remedy(CampaignWorld world, int f, int bloc)
    {
        int best = -1;
        int lift = 0;
        for (int l = 0; l < world.LawList.Count; l++)
        {
            string? why = world.ReformObstacle(f, l);
            int current = world.LawInForce(f, world.GroupOfLaw(l));
            int gain = world.LawBloc(l, bloc) - world.LawBloc(current, bloc);
            if ((why is null || why == "authority" || why == "reforming") && gain > lift)
            {
                lift = gain;
                best = l;
            }
        }

        return best;
    }

    private void DrawEstates(CampaignWorld world, int f)
    {
        FactionState state = world.StateOf(f);
        int count = world.BlocList.Count;
        float cardW = (W - 20 - (count - 1) * 4f) / Math.Max(1, count);
        float cardH = Bottom - Top - 6;
        for (int b = 0; b < count; b++)
        {
            BlocDef def = world.BlocList[b];
            int approval = state.Approval[b];
            int target = world.ApprovalTargetOf(f, b);
            Color mood = Mood(approval);
            var at = new Vector2(10 + b * (cardW + 4), Top + 3);
            Panel card = Widgets.Panel(b == _bloc ? "card_selected" : "card", at, new Vector2(cardW, cardH));
            _body!.AddChild(card);
            int index = b;
            Clickable(card, () =>
            {
                _bloc = index;
                _built = string.Empty;
                Refresh();
            });
            Text(def.Names.Local(), TextStyle.Heading, new Vector2(6, 4), new Vector2(cardW - 12, 14), UiPalette.GoldHi, parent: card);
            Text(approval.ToString(), TextStyle.Title, new Vector2(6, 20), new Vector2(40, 18), mood, parent: card);
            Text(MoodName(approval) + (target > approval ? " ▲" : target < approval ? " ▼" : string.Empty), TextStyle.Small, new Vector2(46, 25), new Vector2(cardW - 52, 11), mood, parent: card);
            Meter(new Vector2(6, 42), cardW - 12, approval, 100, mood, card);
            // marks for the pleased and angry lines
            card.AddChild(new ColorRect { Position = new Vector2(6 + (cardW - 12) * CampaignWorld.AngryApproval / 100f, 40), Size = new Vector2(1, 9), Color = new Color(UiPalette.Gold, 0.6f), MouseFilter = MouseFilterEnum.Ignore });
            card.AddChild(new ColorRect { Position = new Vector2(6 + (cardW - 12) * CampaignWorld.PleasedApproval / 100f, 40), Size = new Vector2(1, 9), Color = new Color(UiPalette.Jade, 0.6f), MouseFilter = MouseFilterEnum.Ignore });
            BlocBreakdown parts = world.BlocBreakdownOf(f, b);
            // The base, then only the causes that move the estate today.
            var lines = new List<(string Name, int Value)> { (Loc.T("바탕"), parts.Base) };
            foreach ((string name, int value) in new[]
            {
                (Loc.T("국법"), parts.Laws), (Loc.T("세금"), parts.Tax), (Loc.T("전쟁"), parts.War), (Loc.T("조정"), parts.Council),
                (Loc.T("질서"), parts.Order), (Loc.T("신앙"), parts.Faith), (Loc.T("명성"), parts.Renown),
                (Loc.T("군주 성품"), parts.Nature), (Loc.T("장터 민심"), parts.Market),
            })
            {
                if (value != 0)
                {
                    lines.Add((name, value));
                }
            }

            for (int i = 0; i < lines.Count; i++)
            {
                float y = 52 + i * 11;
                Text(lines[i].Name, TextStyle.Muted, new Vector2(6, y), new Vector2(50, 10), parent: card);
                int v = lines[i].Value;
                Text((v > 0 && i > 0 ? "+" : string.Empty) + v, TextStyle.Small, new Vector2(cardW - 40, y), new Vector2(34, 10), i == 0 ? UiPalette.Cream : v > 0 ? UiPalette.Jade : v < 0 ? UiPalette.Vermilion : UiPalette.Muted, HorizontalAlignment.Right, card);
            }

            Text(Loc.F("목표 {0}", target), TextStyle.Small, new Vector2(6, 52 + lines.Count * 11), new Vector2(cardW - 12, 10), UiPalette.Cream, parent: card);
            float fy = 64 + lines.Count * 11;
            Label pleased = Text(Loc.T("흡족: ") + RealmPanel.Effects(def.Pleased), TextStyle.Small, new Vector2(6, fy), new Vector2(cardW - 12, 22), approval >= CampaignWorld.PleasedApproval ? UiPalette.Jade : UiPalette.Muted, parent: card);
            pleased.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            pleased.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
            pleased.ClipText = false;
            pleased.Size = new Vector2(cardW - 12, 22);
            // The discontent line goes under however many lines the content line took.
            float ay = fy + 2 + 11 * Math.Max(2, pleased.GetLineCount());
            Label angry = Text(Loc.T("불만: ") + RealmPanel.Effects(def.Angry), TextStyle.Small, new Vector2(6, ay), new Vector2(cardW - 12, 22), approval <= CampaignWorld.AngryApproval ? UiPalette.Vermilion : UiPalette.Muted, parent: card);
            angry.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            angry.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
            angry.ClipText = false;
            angry.Size = new Vector2(cardW - 12, 22);
            // the ministers who speak for the estate
            int fx = 6;
            for (int s = 0; s < world.SeatList.Count; s++)
            {
                if (world.MinisterOf(f, s) is { } minister && world.SpeaksFor(minister, b))
                {
                    Portrait(world, minister, 16, new Vector2(fx, cardH - 22), UiPalette.Gold, card);
                    fx += 20;
                }
            }

            UiFx.PopIn(card, 0.03 * b);
        }

        BlocDef chosen = world.BlocList[_bloc];
        int remedy = Remedy(world, f, _bloc);
        _detail!.Text = (chosen.Description?.Local() ?? chosen.Names.Local()) + "  " + Loc.F("편드는 성품: {0}", string.Join(", ", chosen.Traits.Select(PeopleText.Trait)))
            + "\n" + Loc.F("가벼운 세 {0}, 무거운 세 {1}, 전쟁 중 {2}", Signed(chosen.TaxLow), Signed(chosen.TaxHigh), Signed(chosen.War))
            + (remedy >= 0 ? ", " + Loc.F("달랠 법: {0} (Enter)", world.LawList[remedy].Names.Local()) : string.Empty)
            + "\n" + Loc.F("바라는 군주: {0}", SoulText.Likes(world, chosen.Facets))
            + "  " + Loc.F("나라의 기풍: {0}", SoulText.Ethos(world, f) is { Length: > 0 } ethos ? ethos : Loc.T("아직 뚜렷하지 않다"))
            + (world.EthosClashOf(f) >= CampaignWorld.EthosClashLine ? "  " + Loc.T(", 군주의 성품이 나라의 기풍과 어긋난다") : string.Empty);
    }

    private static string Signed(int v) => (v > 0 ? "+" : string.Empty) + v;
}
