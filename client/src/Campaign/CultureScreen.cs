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
/// The culture screen (문화, Shift+T): the traditions your court keeps and the ones it could take up with the ruler's
/// renown; the ages a court grows through as it learns doctrines, each opening more tradition slots; and the foreign
/// cultures you rule, how far the court has come to accept each and what that does to their order.
/// Pure presentation: every action becomes a command through <see cref="CampaignRun"/>.
/// </summary>
public partial class CultureScreen : Panel
{
    private const int W = 612;
    private const int H = 318;
    private const int Top = 46;
    private const int Bottom = H - 62;
    private const int ListX = 236;

    private static string[] PageNames => new[] { Loc.T("전통"), Loc.T("시대"), Loc.T("융화") };

    private enum Page
    {
        Traditions,
        Ages,
        Acceptance,
    }

    private CampaignRun? _run;
    private Page _page;
    private int _pick;
    private int _pillar = -1;
    private string _built = string.Empty;
    private Label? _title;
    private Label? _renown;
    private Label? _slots;
    private Label? _age;
    private Label? _detail;
    private Label? _notice;
    private double _noticeLeft;
    private HBoxContainer? _tabs;
    private HFlowContainer? _actions;
    private string _actionsFor = string.Empty;
    private Control? _body;
    private Tween? _tween;
    private readonly List<int> _rows = new();

    public override void _Ready()
    {
        Position = new Vector2((640 - W) / 2f, (360 - H) / 2f - 10);
        Size = new Vector2(W, H);
        Widgets.Skin(this, "panel_title");
        Visible = false;
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(300, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _tabs = new HBoxContainer { Position = new Vector2(W - 34 - PageNames.Length * 66, 5), MouseFilter = MouseFilterEnum.Ignore };
        _tabs.AddThemeConstantOverride("separation", 3);
        AddChild(_tabs);
        foreach (string name in PageNames)
        {
            var tab = new Label { Text = name, CustomMinimumSize = new Vector2(58, 12), HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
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

        // The strip under the title: the ruler's renown, the slots the age allows and the age itself.
        AddChild(Widgets.Panel("well", new Vector2(8, 24), new Vector2(W - 16, 18)));
        _renown = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(14, 27), new Vector2(220, 12), UiPalette.GoldHi);
        _renown.ClipText = true;
        AddChild(_renown);
        _slots = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(240, 27), new Vector2(150, 12), UiPalette.Cream);
        _slots.ClipText = true;
        AddChild(_slots);
        _age = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(394, 27), new Vector2(206, 12), UiPalette.Sky, HorizontalAlignment.Right);
        _age.ClipText = true;
        AddChild(_age);

        _body = new Control { Position = Vector2.Zero, Size = Size, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_body);
        AddChild(new ColorRect { Position = new Vector2(8, Bottom + 1), Size = new Vector2(W - 16, 1), Color = new Color(UiPalette.Line, 0.7f), MouseFilter = MouseFilterEnum.Ignore });
        _detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, Bottom + 4), new Vector2(W - 24, 30));
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_detail);
        _actions = PanelChrome.ActionBar(W, H, 0);
        AddChild(_actions);
        PanelChrome.MakeDraggable(this, "culture");
        AddChild(PanelChrome.CloseButton(W, "Shift+T / Esc", () =>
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

    /// <summary>Turns to a page by number: 0 traditions, 1 ages, 2 acceptance.</summary>
    public void ShowPage(int page)
    {
        Turn((Page)Math.Clamp(page, 0, PageNames.Length - 1));
        Refresh();
    }

    private void Turn(Page page)
    {
        _page = page;
        _built = string.Empty;
    }

    private bool Rules(CampaignWorld world) =>
        _run!.ViewFaction >= 0 && world.RulerOf(_run.ViewFaction) is { } ruler && (_run.HeroId < 0 || ruler.Id == _run.HeroId);

    // ---------------------------------------------------------------- keys

    /// <summary>Keys while the screen is open; returns true when the key was the screen's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        if (key.Keycode == Key.Escape || (key.Keycode == Key.T && key.ShiftPressed))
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

        CampaignWorld world = _run.World;
        if (_page != Page.Traditions || _run.ViewFaction < 0)
        {
            return true;
        }

        bool handled = true;
        switch (key.Keycode)
        {
            case Key.Up:
                _pick = (_pick + Math.Max(1, _rows.Count) - 1) % Math.Max(1, _rows.Count);
                break;
            case Key.Down:
                _pick = (_pick + 1) % Math.Max(1, _rows.Count);
                break;
            case Key.Left:
                _pillar = _pillar <= -1 ? Enum.GetValues<TraditionPillar>().Length - 1 : _pillar - 1;
                _pick = 0;
                break;
            case Key.Right:
                _pillar = _pillar >= Enum.GetValues<TraditionPillar>().Length - 1 ? -1 : _pillar + 1;
                _pick = 0;
                break;
            case Key.Enter or Key.KpEnter:
                Adopt(world);
                break;
            case Key.D or Key.Delete:
                Drop(world);
                break;
            default:
                handled = false;
                break;
        }

        if (handled)
        {
            _built = string.Empty;
            Refresh();
        }

        return true;
    }

    // ---------------------------------------------------------------- actions

    private int Picked() => _rows.Count == 0 ? -1 : _rows[Math.Clamp(_pick, 0, _rows.Count - 1)];

    private void Adopt(CampaignWorld world)
    {
        int t = Picked();
        if (t < 0)
        {
            return;
        }

        if (!Rules(world))
        {
            Notice(Loc.T("문화의 전통은 군주가 정한다"));
            return;
        }

        int f = _run!.ViewFaction;
        if (world.TraditionObstacle(f, t) is { } why)
        {
            Notice(Why(world, f, t, why));
            return;
        }

        _run.AdoptTradition(world.TraditionList[t].Id);
        Notice(Loc.F("전통 {0} 받아들인다", PeopleText.Object(world.TraditionList[t].Names.Local())));
        GameAudio.Play("bookFlip2", -6f, 80);
    }

    private void Drop(CampaignWorld world)
    {
        int t = Picked();
        if (t < 0)
        {
            return;
        }

        if (!Rules(world))
        {
            Notice(Loc.T("문화의 전통은 군주가 정한다"));
            return;
        }

        if (!world.Keeps(_run!.ViewFaction, t))
        {
            Notice(Loc.T("지키지 않는 전통이다"));
            return;
        }

        _run.DropTradition(world.TraditionList[t].Id);
        Notice(Loc.F("전통 {0} 내려놓는다", PeopleText.Object(world.TraditionList[t].Names.Local())));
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

    // ---------------------------------------------------------------- words

    public static string PillarName(TraditionPillar pillar) => pillar switch
    {
        TraditionPillar.Martial => Loc.T("무예"),
        TraditionPillar.Land => Loc.T("땅"),
        TraditionPillar.Court => Loc.T("예법"),
        TraditionPillar.Sea => Loc.T("바다"),
        TraditionPillar.Craft => Loc.T("솜씨"),
        TraditionPillar.Spirit => Loc.T("정신"),
        _ => Loc.T("떠돎"),
    };

    private static Color PillarColor(TraditionPillar pillar) => pillar switch
    {
        TraditionPillar.Martial => UiPalette.Vermilion,
        TraditionPillar.Land => UiPalette.Leaf,
        TraditionPillar.Court => UiPalette.Gold,
        TraditionPillar.Sea => UiPalette.Sky,
        TraditionPillar.Craft => UiPalette.CreamLo,
        TraditionPillar.Spirit => UiPalette.Plum,
        _ => UiPalette.Jade,
    };

    private string Why(CampaignWorld world, int f, int t, TraditionBlock why)
    {
        TraditionDef def = world.TraditionList[t];
        return why switch
        {
            TraditionBlock.Kept => Loc.T("이미 지키는 전통"),
            TraditionBlock.Age => Loc.F("{0}부터", world.AgeList[Math.Clamp(def.NeedsAge, 0, world.AgeList.Count - 1)].Names.Local()),
            TraditionBlock.Ground => Loc.F("{0} 땅 {1}곳 필요", RealmPanel.TerrainName(def.NeedsTerrain ?? Terrain.Plain), def.NeedsCount),
            TraditionBlock.Slots => Loc.T("빈 자리가 없다"),
            TraditionBlock.Renown => Loc.F("명성 {0} 필요", world.TraditionCostOf(f, t)),
            _ => Loc.T("섬기는 나라가 없다"),
        };
    }

    private string CultureName(CampaignWorld world, ContentId culture) =>
        world.Content.Cultures.FirstOrDefault(c => c.Id == culture)?.Names.Local() ?? culture.Value;

    private static string Needs(CampaignWorld world, TraditionDef def)
    {
        var bits = new List<string>();
        if (def.NeedsTerrain is { } ground)
        {
            bits.Add(Loc.F("{0} 땅 {1}곳", RealmPanel.TerrainName(ground), def.NeedsCount));
        }

        if (def.NeedsAge > 0 && def.NeedsAge < world.AgeList.Count)
        {
            bits.Add(world.AgeList[def.NeedsAge].Names.Local());
        }

        return bits.Count == 0 ? string.Empty : Loc.F("조건: {0}", string.Join(", ", bits));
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
        PaintTabs();
        if (f < 0 || world.TraditionList.Count == 0)
        {
            _title!.Text = Loc.T("문화");
            _detail!.Text = Loc.T("섬기는 나라가 없다. 나라의 전통과 시대는 조정에 들어야 보인다.");
            return;
        }

        Strip(world, f);
        string key = $"{_page}|{_pick}|{_pillar}|{world.Day}|{world.Tick / 6}|{Loc.IsEnglish}";
        if (key == _built)
        {
            return;
        }

        _built = key;
        foreach (Node child in _body.GetChildren())
        {
            child.QueueFree();
        }

        _title!.Text = Loc.F("문화, {0}", CultureName(world, world.Factions[f].Culture));
        string footer;
        switch (_page)
        {
            case Page.Traditions:
                DrawTraditions(world, f);
                footer = Loc.T("↑↓ 전통 고르기  /  ←→ 기둥 거르기  /  Enter 받아들이기 (명성이 든다)  /  D 내려놓기  /  Tab 다음 쪽");
                break;
            case Page.Ages:
                DrawAges(world, f);
                footer = Loc.T("교리를 익히면 다음 시대가 열린다  /  시대마다 전통 자리가 는다  /  Tab 다음 쪽");
                break;
            default:
                DrawAcceptance(world, f);
                footer = Loc.T("다른 문화의 땅을 다스리는 동안 다달이 융화가 오른다  /  Tab 다음 쪽");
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
        Character? ruler = world.RulerOf(f);
        int fame = ruler?.Fame ?? 0;
        _renown!.Text = Loc.F("군주의 명성 {0}, {1}", fame, FaithScreen.RenownLevel(CampaignWorld.RenownLevelOf(fame)));
        int kept = world.TraditionsOf(f).Count;
        int slots = world.TraditionSlotsOf(f);
        _slots!.Text = Loc.F("전통 자리 {0}/{1}", kept, slots);
        _slots.AddThemeColorOverride("font_color", kept < slots ? UiPalette.Jade : UiPalette.Cream);
        _age!.Text = world.AgeList.Count == 0 ? string.Empty : world.AgeList[world.CultureAgeOf(f)].Names.Local();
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

    private Label Wrapped(string text, TextStyle style, Vector2 at, Vector2 size, Color? color = null, Control? parent = null)
    {
        Label label = Widgets.Text(text, style, at, null, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        (parent ?? _body!).AddChild(label);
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
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                action();
                _built = string.Empty;
                Refresh();
            }
        };
    }

    // ---------------------------------------------------------------- traditions

    private void DrawTraditions(CampaignWorld world, int f)
    {
        IReadOnlyList<int> kept = world.TraditionsOf(f);
        int slots = world.TraditionSlotsOf(f);

        // The slots: what the court keeps, then the empty places its age allows.
        Text(Loc.T("지키는 전통"), TextStyle.Small, new Vector2(12, Top + 2), new Vector2(200, 11), UiPalette.GoldHi);
        const int slotH = 31;
        for (int i = 0; i < Math.Max(slots, kept.Count); i++)
        {
            float y = Top + 16 + i * slotH;
            if (i < kept.Count)
            {
                TraditionDef def = world.TraditionList[kept[i]];
                bool chosen = Picked() == kept[i];
                Panel card = Widgets.Panel(chosen ? "card_selected" : "card", new Vector2(10, y), new Vector2(ListX - 18, slotH - 3));
                _body!.AddChild(card);
                card.AddChild(new ColorRect { Position = new Vector2(1, 1), Size = new Vector2(3, slotH - 5), Color = PillarColor(def.Pillar), MouseFilter = MouseFilterEnum.Ignore });
                Text(def.Names.Local(), TextStyle.Small, new Vector2(8, 1), new Vector2(150, 11), UiPalette.Cream, parent: card);
                Text(PillarName(def.Pillar), TextStyle.Muted, new Vector2(150, 2), new Vector2(ListX - 18 - 156, 10), PillarColor(def.Pillar), HorizontalAlignment.Right, card);
                Text(RealmPanel.Effects(def.Effects), TextStyle.Muted, new Vector2(8, 13), new Vector2(ListX - 18 - 14, 10), UiPalette.Jade, parent: card);
                int t = kept[i];
                Clickable(card, () => Select(t));
            }
            else
            {
                Panel card = Widgets.Panel("well", new Vector2(10, y), new Vector2(ListX - 18, slotH - 3));
                _body!.AddChild(card);
                Text(Loc.T("빈 자리, 오른쪽에서 고른다"), TextStyle.Muted, new Vector2(8, 8), new Vector2(ListX - 32, 10), parent: card);
            }
        }

        // What the next age brings.
        float below = Top + 20 + Math.Max(slots, kept.Count) * slotH;
        int now = world.CultureAgeOf(f);
        string next = now + 1 < world.AgeList.Count
            ? Loc.F("{0}에 들면 자리가 {1}개로 는다 (교리 {2}개)", world.AgeList[now + 1].Names.Local(), world.AgeList[now + 1].Slots, world.AgeList[now + 1].Doctrines)
            : Loc.T("마지막 시대: 자리가 가장 많다");
        Wrapped(next, TextStyle.Muted, new Vector2(12, below), new Vector2(ListX - 22, 24), UiPalette.Sky);
        if (kept.Count >= slots)
        {
            Wrapped(Loc.T("자리가 차면 D로 하나를 내려놓고 새 전통을 받아들일 수 있다"), TextStyle.Muted, new Vector2(12, below + 26), new Vector2(ListX - 22, 24));
        }

        DrawCatalogue(world, f);
    }

    private void Select(int tradition)
    {
        _pillar = -1;
        _rows.Clear();
        _pick = Math.Max(0, Order(_run!.World, _run.ViewFaction).IndexOf(tradition));
    }

    /// <summary>The traditions in the order the list shows them: those the court may take now, then those it keeps, then the rest, each by pillar and content order.</summary>
    private List<int> Order(CampaignWorld world, int f) =>
        Enumerable.Range(0, world.TraditionList.Count)
            .Where(t => _pillar < 0 || (int)world.TraditionList[t].Pillar == _pillar)
            .OrderBy(t => world.TraditionObstacle(f, t) switch { null => 0, TraditionBlock.Renown or TraditionBlock.Slots => 1, TraditionBlock.Kept => 2, _ => 3 })
            .ThenBy(t => world.TraditionList[t].Pillar)
            .ThenBy(t => t)
            .ToList();

    private void DrawCatalogue(CampaignWorld world, int f)
    {
        const int x = ListX;
        _rows.Clear();
        _rows.AddRange(Order(world, f));
        _pick = Math.Clamp(_pick, 0, Math.Max(0, _rows.Count - 1));
        string filter = _pillar < 0 ? Loc.T("모든 기둥") : PillarName((TraditionPillar)_pillar);
        Text(Loc.F("전통 일람, {0}", filter), TextStyle.Small, new Vector2(x, Top + 2), new Vector2(220, 11), UiPalette.GoldHi);
        Text(Loc.T("◂ ▸ 기둥"), TextStyle.Muted, new Vector2(W - 120, Top + 3), new Vector2(110, 10), align: HorizontalAlignment.Right);
        const int rowH = 14;
        int fit = (Bottom - (Top + 16)) / rowH;
        int first = Math.Clamp(_pick - fit + 2, 0, Math.Max(0, _rows.Count - fit));
        for (int i = first; i < _rows.Count && i < first + fit; i++)
        {
            int t = _rows[i];
            TraditionDef def = world.TraditionList[t];
            TraditionBlock? why = world.TraditionObstacle(f, t);
            float y = Top + 16 + (i - first) * rowH;
            Panel row = Widgets.Panel(i == _pick ? "card_selected" : "card", new Vector2(x, y), new Vector2(W - x - 10, rowH - 1), i == _pick ? 1f : 0.55f);
            _body!.AddChild(row);
            int index = i;
            Clickable(row, () => _pick = index);
            row.AddChild(new ColorRect { Position = new Vector2(3, 4), Size = new Vector2(4, 4), Color = PillarColor(def.Pillar), MouseFilter = MouseFilterEnum.Ignore });
            Color ink = why switch { null => UiPalette.Cream, TraditionBlock.Kept => UiPalette.Jade, TraditionBlock.Renown or TraditionBlock.Slots => UiPalette.CreamLo, _ => UiPalette.Muted };
            Text(def.Names.Local() + (def.StartCultures.Contains(world.Factions[f].Culture) ? " ◆" : string.Empty), TextStyle.Small, new Vector2(11, 0), new Vector2(170, 11), ink, parent: row);
            string state = why switch
            {
                null => Loc.F("명성 {0}, Enter", world.TraditionCostOf(f, t)),
                TraditionBlock.Kept => Loc.T("지키는 중"),
                TraditionBlock.Slots => Loc.F("명성 {0} 듦", world.TraditionCostOf(f, t)),
                _ => Why(world, f, t, why.Value),
            };
            Text(state, TextStyle.Muted, new Vector2(180, 1), new Vector2(row.Size.X - 186, 10), why is null ? UiPalette.GoldHi : why == TraditionBlock.Kept ? UiPalette.Jade : UiPalette.Muted, HorizontalAlignment.Right, row);
        }

        int chosen = Picked();
        if (chosen < 0)
        {
            _detail!.Text = Loc.T("이 기둥에는 전통이 없다");
            return;
        }

        TraditionDef pick = world.TraditionList[chosen];
        string needs = Needs(world, pick);
        _detail!.Text = $"{pick.Names.Local()} ({PillarName(pick.Pillar)}), {RealmPanel.Effects(pick.Effects)}" + (needs.Length > 0 ? ", " + needs : string.Empty)
            + "\n" + (pick.Description?.Local() ?? string.Empty);
    }

    // ---------------------------------------------------------------- ages

    private void DrawAges(CampaignWorld world, int f)
    {
        int now = world.CultureAgeOf(f);
        int known = world.RealmOfFaction(f).Doctrines.Count;
        int count = world.AgeList.Count;
        const int gap = 6;
        float cardW = (W - 20 - gap * (count - 1)) / (float)Math.Max(1, count);
        for (int a = 0; a < count; a++)
        {
            AgeDef age = world.AgeList[a];
            bool reached = a <= now;
            Panel card = Widgets.Panel(a == now ? "card_selected" : "card", new Vector2(10 + a * (cardW + gap), Top + 4), new Vector2(cardW, 132), reached ? 1f : 0.6f);
            _body!.AddChild(card);
            Color ink = a == now ? UiPalette.GoldHi : reached ? UiPalette.Cream : UiPalette.Muted;
            card.AddChild(new ColorRect { Position = new Vector2(1, 1), Size = new Vector2(cardW - 2, 2), Color = reached ? UiPalette.Gold : UiPalette.Line, MouseFilter = MouseFilterEnum.Ignore });
            Text(age.Names.Local(), TextStyle.Heading, new Vector2(6, 6), new Vector2(cardW - 12, 14), ink, parent: card);
            Text(a == 0 ? Loc.T("처음부터") : Loc.F("교리 {0}개", age.Doctrines), TextStyle.Small, new Vector2(6, 24), new Vector2(cardW - 12, 11), reached ? UiPalette.Jade : UiPalette.CreamLo, parent: card);
            Text(Loc.F("전통 자리 {0}", age.Slots), TextStyle.Small, new Vector2(6, 37), new Vector2(cardW - 12, 11), UiPalette.Sky, parent: card);
            Wrapped(age.Description?.Local() ?? string.Empty, TextStyle.Muted, new Vector2(6, 54), new Vector2(cardW - 12, 72), parent: card);
            if (a == now)
            {
                Text(Loc.T("지금"), TextStyle.Muted, new Vector2(cardW - 50, 7), new Vector2(44, 10), UiPalette.GoldHi, HorizontalAlignment.Right, card);
            }
        }

        // Progress toward the next age, and what the newer traditions wait for.
        float y = Top + 146;
        if (now + 1 < count)
        {
            AgeDef next = world.AgeList[now + 1];
            int from = world.AgeList[now].Doctrines;
            Text(Loc.F("익힌 교리 {0}개, {1}까지 {2}개 더", known, next.Names.Local(), Math.Max(0, next.Doctrines - known)), TextStyle.Small, new Vector2(12, y), new Vector2(W - 24, 11), UiPalette.Cream);
            Meter(new Vector2(12, y + 15), W - 24, known - from, next.Doctrines - from, UiPalette.Gold);
            if (world.AgeEarnedBy(f) > now)
            {
                Text(Loc.T("새 시대가 이달 그믐에 열린다"), TextStyle.Muted, new Vector2(12, y + 24), new Vector2(W - 24, 10), UiPalette.Jade);
            }
        }
        else
        {
            Text(Loc.F("익힌 교리 {0}개, 마지막 시대에 이르렀다", known), TextStyle.Small, new Vector2(12, y), new Vector2(W - 24, 11), UiPalette.GoldHi);
        }

        int waiting = Enumerable.Range(0, world.TraditionList.Count).Count(t => world.TraditionList[t].NeedsAge > now);
        _detail!.Text = Loc.F("교리는 나라 화면(N)의 학문으로 익힌다, 다음 시대를 기다리는 전통 {0}개", waiting)
            + "\n" + Loc.T("시대가 바뀌어도 지키던 전통은 그대로 남는다");
    }

    // ---------------------------------------------------------------- acceptance

    private void DrawAcceptance(CampaignWorld world, int f)
    {
        IReadOnlyList<ContentId> foreign = world.ForeignCulturesOf(f);
        int speed = world.RealmStatOf(f, RealmStat.Acceptance);
        Text(Loc.T("다스리는 다른 문화"), TextStyle.Small, new Vector2(12, Top + 2), new Vector2(240, 11), UiPalette.GoldHi);
        Text(Loc.F("융화 속도 {0}{1}%", speed >= 0 ? "+" : string.Empty, speed), TextStyle.Small, new Vector2(W - 210, Top + 2), new Vector2(200, 11), speed > 0 ? UiPalette.Jade : UiPalette.Muted, HorizontalAlignment.Right);
        if (foreign.Count == 0)
        {
            Wrapped(Loc.T("우리 땅에는 우리 문화만 산다. 다른 문화의 고을을 얻으면 그 문화와 조금씩 섞여 간다."), TextStyle.Small, new Vector2(12, Top + 20), new Vector2(W - 24, 40), UiPalette.Muted);
        }

        const int rowH = 26;
        int fit = (Bottom - (Top + 18)) / rowH;
        for (int i = 0; i < foreign.Count && i < fit; i++)
        {
            ContentId culture = foreign[i];
            int accepted = world.AcceptanceOf(f, culture);
            int regions = Enumerable.Range(0, world.Regions.Count).Count(r => world.Regions[r].Owner == f && !world.IsSea(r) && world.RegionData(r).Culture == culture);
            int order = CampaignWorld.ForeignCultureOrder + (CampaignWorld.AcceptedCultureOrder - CampaignWorld.ForeignCultureOrder) * accepted / CampaignWorld.FullAcceptance;
            Panel row = Widgets.Panel(accepted >= CampaignWorld.FullAcceptance ? "card_selected" : "card", new Vector2(10, Top + 18 + i * rowH), new Vector2(W - 20, rowH - 3));
            _body!.AddChild(row);
            Text(CultureName(world, culture), TextStyle.Small, new Vector2(8, 1), new Vector2(150, 11), UiPalette.Cream, parent: row);
            Text(Loc.F("고을 {0}곳", regions), TextStyle.Muted, new Vector2(8, 12), new Vector2(150, 10), parent: row);
            Meter(new Vector2(170, 9), 260, accepted, CampaignWorld.FullAcceptance, accepted >= CampaignWorld.FullAcceptance ? UiPalette.Gold : UiPalette.Jade, row);
            Text(accepted >= CampaignWorld.FullAcceptance ? Loc.T("한 식구") : Loc.F("융화 {0}%", accepted), TextStyle.Small, new Vector2(436, 5), new Vector2(70, 11), accepted >= CampaignWorld.FullAcceptance ? UiPalette.GoldHi : UiPalette.Jade, HorizontalAlignment.Right, row);
            Text(Loc.F("질서 {0}{1}", order >= 0 ? "+" : string.Empty, order), TextStyle.Small, new Vector2(510, 5), new Vector2(W - 20 - 516, 11), order < 0 ? UiPalette.Vermilion : UiPalette.Jade, HorizontalAlignment.Right, row);
        }

        _detail!.Text = Loc.F("다른 문화의 고을은 질서 {0}에서 시작해, 융화가 차면 {1}까지 오른다, 고을이 많을수록 빨리 섞인다", CampaignWorld.ForeignCultureOrder, "+" + CampaignWorld.AcceptedCultureOrder)
            + "\n" + Loc.T("열린 화덕, 선물의 법도 같은 전통이 융화를 앞당긴다, 땅을 잃으면 다달이 조금씩 잊힌다");
    }
}
