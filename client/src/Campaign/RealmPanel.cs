using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The realm screen (내정) of the campaign map: the court's lands with their development and order, the works a region
/// can raise, the doctrine tree, the edicts, the affairs waiting for an answer and the race to victory, with the keys
/// that build, study, proclaim, tax and answer. Pure presentation: every action becomes a command through <see cref="CampaignRun"/>.
/// </summary>
public partial class RealmPanel : Panel
{
    private const int PanelWidth = 612;
    private const int PanelHeight = 318;
    private const int HeaderHeight = 38;
    private const int RowHeight = 11;
    private const int VisibleRows = 15;

    private static readonly string[] PageNames = { "영지", "건설", "교리", "칙령", "나랏일", "승리" };

    private static readonly (string Title, int X)[][] Columns =
    {
        new[] { ("고을", 10), ("개발", 104), ("성장", 136), ("질서", 186), ("수입", 240), ("건물", 272), ("공사", 306), ("방침", 404), ("산물", 470) },
        new[] { ("건물", 10), ("값", 122), ("일", 156), ("유지", 180), ("효과", 210), ("상태", 470) },
        new[] { ("교리", 10), ("갈래", 132), ("단", 172), ("학문", 194), ("효과", 232), ("상태", 470) },
        new[] { ("칙령", 10), ("유지", 110), ("효과", 144), ("상태", 470) },
        new[] { ("나랏일", 10), ("고을", 150), ("기한", 260), ("답", 310) },
        new[] { ("세력", 10), ("땅", 150), ("번영", 220), ("질서", 290), ("천추의 대업", 330) },
    };

    private enum Page
    {
        Lands,
        Works,
        Doctrines,
        Edicts,
        Affairs,
        Victory,
    }

    private CampaignRun? _run;
    private Page _page;
    private int _selected;
    private int _scroll;
    private int _region = -1;
    private Label? _title;
    private Label? _detail;
    private Label? _footer;
    private Label? _notice;
    private Panel? _highlight;
    private HBoxContainer? _tabs;
    private Tween? _tween;
    private readonly List<Label> _cells = new();
    private readonly List<int> _rows = new();
    private readonly List<string[]> _text = new();
    private readonly List<Color> _tint = new();
    private double _noticeLeft;

    public override void _Ready()
    {
        Position = new Vector2((640 - PanelWidth) / 2f, (360 - PanelHeight) / 2f - 10);
        Size = new Vector2(PanelWidth, PanelHeight);
        Widgets.Skin(this, "panel_title");
        Visible = false;
        AddChild(Widgets.Panel("well", new Vector2(6, HeaderHeight - RowHeight - 5), new Vector2(PanelWidth - 12, RowHeight + 3)));
        for (int i = 0; i < VisibleRows; i += 2)
        {
            AddChild(new ColorRect { Position = new Vector2(8, HeaderHeight + i * RowHeight - 1), Size = new Vector2(PanelWidth - 16, RowHeight), Color = new Color(1f, 1f, 1f, 0.035f), MouseFilter = MouseFilterEnum.Ignore });
        }

        AddChild(new ColorRect { Position = new Vector2(8, HeaderHeight + VisibleRows * RowHeight + 2), Size = new Vector2(PanelWidth - 16, 1), Color = new Color(UiPalette.Line, 0.8f), MouseFilter = MouseFilterEnum.Ignore });
        AddChild(new ColorRect { Position = new Vector2(8, PanelHeight - 29), Size = new Vector2(PanelWidth - 16, 1), Color = new Color(UiPalette.Line, 0.5f), MouseFilter = MouseFilterEnum.Ignore });
        _highlight = Widgets.Panel("card_selected", Vector2.Zero, new Vector2(PanelWidth - 12, RowHeight + 2));
        _highlight.Visible = false;
        AddChild(_highlight);

        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(372, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _tabs = new HBoxContainer { Position = new Vector2(PanelWidth - 8 - PageNames.Length * 34, 5), MouseFilter = MouseFilterEnum.Ignore };
        _tabs.AddThemeConstantOverride("separation", 2);
        AddChild(_tabs);
        foreach (string name in PageNames)
        {
            var tab = new Label { Text = name, CustomMinimumSize = new Vector2(28, 12), HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            Widgets.Style(tab, TextStyle.Small);
            var box = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            box.AddThemeStyleboxOverride("panel", UiKit.Box("tab", 1));
            box.AddChild(tab);
            _tabs.AddChild(box);
        }

        _detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, HeaderHeight + VisibleRows * RowHeight + 6), new Vector2(PanelWidth - 24, 84));
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_detail);
        _footer = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(10, PanelHeight - 26), new Vector2(PanelWidth - 20, 24));
        _footer.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_footer);
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(PanelWidth - 330, 20), new Vector2(320, 12), UiPalette.Gold, HorizontalAlignment.Right);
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

    /// <summary>Shows the panel for the run's player faction, on the affairs page when one is waiting.</summary>
    public void Open(CampaignRun run, bool affairs = false)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        bool wasOpen = Visible && _tween is null;
        Visible = true;
        if (affairs)
        {
            Turn(Page.Affairs);
        }

        if (!wasOpen && !UiFx.Still)
        {
            _tween?.Kill();
            PivotOffset = Size / 2;
            Modulate = new Color(1f, 1f, 1f, 0f);
            Scale = new Vector2(0.94f, 0.94f);
            _tween = CreateTween().SetParallel();
            _tween.TweenProperty(this, "modulate:a", 1f, 0.12);
            _tween.TweenProperty(this, "scale", Vector2.One, 0.18).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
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

    /// <summary>Turns to a page by number: 0 lands, 1 works, 2 doctrines, 3 edicts, 4 affairs, 5 victory.</summary>
    public void ShowPage(int page)
    {
        Turn((Page)Math.Clamp(page, 0, PageNames.Length - 1));
        Refresh();
    }

    private void Turn(Page page)
    {
        _page = page;
        _selected = 0;
        _scroll = 0;
    }

    /// <summary>Keys while the panel is open; returns true when the key was the panel's.</summary>
    public bool HandleKey(InputEventKey key, int hoverRegion)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        CampaignWorld world = _run.World;
        int f = _run.ViewFaction;
        if (f < 0 || _run.HeroMode && world.RulerOf(f)?.Id != _run.HeroId)
        {
            if (key.Keycode is Key.N or Key.Escape)
            {
                Close();
                return true;
            }

            Notice("나라를 다스리는 것은 군주의 일이다");
            return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
        }

        switch (key.Keycode)
        {
            case Key.N or Key.Escape:
                Close();
                GameAudio.Play("bookClose", -8f, 100);
                return true;
            case Key.Tab:
                Turn((Page)(((int)_page + (key.ShiftPressed ? PageNames.Length - 1 : 1)) % PageNames.Length));
                GameAudio.Play("bookFlip1", -10f, 60);
                Refresh();
                return true;
            case Key.Up:
                _selected = Math.Max(0, _selected - 1);
                Refresh();
                return true;
            case Key.Down:
                _selected = Math.Min(Math.Max(0, _rows.Count - 1), _selected + 1);
                Refresh();
                return true;
            case Key.T:
            {
                TaxLevel next = (TaxLevel)(((int)world.RealmOfFaction(f).Tax + 1) % 3);
                _run.Tax(next);
                Notice($"세율: {CampaignRun.TaxName(next)}");
                return true;
            }

            case Key.Left or Key.Right when _page == Page.Works:
                StepRegion(world, f, key.Keycode == Key.Right ? 1 : -1);
                Refresh();
                return true;
            case Key.G when hoverRegion >= 0 && world.Regions[hoverRegion].Owner == f:
                _region = hoverRegion;
                Turn(Page.Works);
                Refresh();
                return true;
            default:
                break;
        }

        return _page switch
        {
            Page.Lands => LandsKey(key, world, f),
            Page.Works => WorksKey(key, world, f),
            Page.Doctrines => DoctrinesKey(key, world, f),
            Page.Edicts => EdictsKey(key, world, f),
            Page.Affairs => AffairsKey(key, world, f),
            _ => key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3),
        };
    }

    private bool Picked(out int row)
    {
        row = _selected >= 0 && _selected < _rows.Count ? _rows[_selected] : -1;
        return row >= 0;
    }

    private bool LandsKey(InputEventKey key, CampaignWorld world, int f)
    {
        if (key.Keycode == Key.R && Picked(out int at))
        {
            if (world.CanRaiseArmy(f, at))
            {
                Notice($"{_run!.RegionName(at)}에서 군대를 일으킨다 (은 {world.RaisePrice(f, at)})");
                _run.RaiseArmy(at);
                GameAudio.Play("handleCoins", -6f, 100);
            }
            else
            {
                Notice(world.FieldArmiesOf(f) >= world.ArmyCapOf(f) ? $"군대는 {world.ArmyCapOf(f)}개까지 (고을 셋마다 하나 더)"
                    : world.Regions[at].Recruits < CampaignWorld.RaiseMinimum ? $"장정이 {CampaignWorld.RaiseMinimum}명은 있어야 한다"
                    : !world.IsSeat(at) && world.RealmOf(at).Development < 3 ? "도읍이나 개발 3 이상인 고을에서만"
                    : "은이 모자라거나 적이 성 밖에 있다");
            }

            return true;
        }

        if (key.Keycode == Key.F && Picked(out int land))
        {
            int wait = world.FocusWait(land);
            if (wait > 0)
            {
                Notice($"방침을 바꾼 지 얼마 안 됐다 · {wait}일 뒤에 다시");
                return true;
            }

            // The next focus the court may set here, wrapping round through "none".
            int count = world.FocusList.Count;
            int current = world.RealmOf(land).Focus;
            for (int step = 1; step <= count + 1; step++)
            {
                int next = (current + 1 + step) % (count + 1) - 1;
                if (world.FocusObstacle(f, land, next) is null)
                {
                    _run!.SetFocus(land, next >= 0 ? world.FocusList[next].Id : null);
                    Notice(next >= 0 ? $"{_run.RegionName(land)}의 방침: {world.FocusList[next].Names.Ko} ({Effects(world.FocusList[next].Effects)})" : $"{_run.RegionName(land)}의 방침을 거두었다");
                    GameAudio.Play("bookFlip1", -8f, 100);
                    return true;
                }
            }

            Notice("지금 고를 수 있는 방침이 없다");
            return true;
        }

        if (key.Keycode is Key.Enter or Key.KpEnter or Key.E && Picked(out int region))
        {
            _region = region;
            Turn(Page.Works);
            Refresh();
            return true;
        }

        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private bool WorksKey(InputEventKey key, CampaignWorld world, int f)
    {
        if (key.Keycode is Key.H && _region >= 0 && world.RealmOf(_region).Project >= 0)
        {
            int price = world.HurryPrice(_region);
            if (world.CanHurry(f, _region))
            {
                _run!.HurryBuild(_region);
                Notice($"은 {price}을 들여 공사를 서두른다 · 내일 끝난다");
            }
            else
            {
                Notice(price > 0 ? $"서두르려면 은 {price}이 든다" : "더 서두를 수 없다");
            }

            return true;
        }

        if (key.Keycode is Key.X && _region >= 0 && world.RealmOf(_region).Project >= 0)
        {
            _run!.CancelBuild(_region);
            Notice("공사를 멈췄다 (은 절반을 돌려받음)");
            return true;
        }

        if (key.Keycode is Key.Enter or Key.KpEnter or Key.E && Picked(out int b))
        {
            BuildCheck check = world.CanBuild(f, _region, b);
            if (check == BuildCheck.Ok)
            {
                _run!.Build(_region, world.BuildingList[b].Id);
                Notice($"{world.BuildingList[b].Names.Ko} 공사를 시작한다");
                GameAudio.Play("handleCoins", -6f, 100);
            }
            else
            {
                Notice(CheckText(world, f, _region, b, check));
            }

            return true;
        }

        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private bool DoctrinesKey(InputEventKey key, CampaignWorld world, int f)
    {
        if (key.Keycode is Key.Enter or Key.KpEnter or Key.E && Picked(out int d))
        {
            if (world.CanResearch(f, d))
            {
                _run!.Research(world.DoctrineList[d].Id);
                Notice($"{world.DoctrineList[d].Names.Ko}에 학문을 모은다");
                GameAudio.Play("bookFlip2", -8f, 80);
            }
            else
            {
                Notice(world.RealmOfFaction(f).Known[d] ? "이미 세운 교리다" : "앞선 교리를 먼저 세워야 한다");
            }

            return true;
        }

        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private bool EdictsKey(InputEventKey key, CampaignWorld world, int f)
    {
        if (key.Keycode is Key.Enter or Key.KpEnter or Key.E && Picked(out int e))
        {
            EdictDef def = world.EdictList[e];
            if (world.RealmOfFaction(f).Edicts.Contains(e))
            {
                _run!.Edict(def.Id, enact: false);
                Notice($"{def.Names.Ko}을(를) 거둔다 · {def.Cooldown}일 동안 다시 펼 수 없다");
            }
            else if (world.CanEnact(f, e))
            {
                _run!.Edict(def.Id, enact: true);
                Notice($"{def.Names.Ko} 반포");
                GameAudio.Play("handleCoins", -6f, 100);
            }
            else
            {
                Notice(EdictState(world, f, e));
            }

            return true;
        }

        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private bool AffairsKey(InputEventKey key, CampaignWorld world, int f)
    {
        int option = key.Keycode switch { Key.Key1 => 0, Key.Key2 => 1, Key.Key3 => 2, Key.Key4 => 3, _ => -1 };
        if (option >= 0 && Picked(out int index) && index < world.PendingAffairs.Count)
        {
            PendingAffair affair = world.PendingAffairs[index];
            AffairDef def = world.AffairList[affair.Affair];
            if (option >= def.Options.Count)
            {
                return true;
            }

            if (!world.CanAfford(f, def.Options[option]))
            {
                Notice("은이 모자란다");
                return true;
            }

            _run!.AnswerAffair(affair.Id, option);
            Notice($"「{def.Names.Ko}」: {def.Options[option].Names.Ko}");
            GameAudio.Play("bookClose", -8f, 100);
            return true;
        }

        return key.Keycode is not Key.Space;
    }

    private void StepRegion(CampaignWorld world, int f, int step)
    {
        var held = new List<int>();
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.Regions[r].Owner == f && !world.RegionData(r).IsSea)
            {
                held.Add(r);
            }
        }

        if (held.Count == 0)
        {
            return;
        }

        int at = held.IndexOf(_region);
        _region = held[((at < 0 ? 0 : at + step) % held.Count + held.Count) % held.Count];
        _selected = 0;
        _scroll = 0;
    }

    private void Notice(string text)
    {
        if (_notice is not null)
        {
            _notice.Text = text;
            _noticeLeft = 3;
        }
    }

    /// <summary>Rebuilds the page from the world; cheap enough to run every frame while open.</summary>
    public void Refresh()
    {
        if (!Visible || _run is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        int f = _run.ViewFaction;
        _rows.Clear();
        _text.Clear();
        _tint.Clear();
        if (f < 0 || f >= world.Factions.Count)
        {
            _title!.Text = "다스릴 나라가 없다";
            Lay();
            return;
        }

        if (_region < 0 || world.Regions[_region].Owner != f)
        {
            _region = world.CapitalOf(f);
        }

        FactionRealm realm = world.RealmOfFaction(f);
        string court = _run.FactionName(f);
        int balance = realm.LastIncome - realm.LastUpkeep - realm.LastWages;
        string money = $"은 {world.Factions[f].Silver} ({(balance >= 0 ? "+" : string.Empty)}{balance}/일)";
        switch (_page)
        {
            case Page.Lands:
                CollectLands(world, f);
                _title!.Text = $"{court} 영지 · {world.RegionsHeld(f)}고을 · {money} · {CampaignRun.TaxName(realm.Tax)}";
                break;
            case Page.Works:
                CollectWorks(world, f);
                _title!.Text = _region >= 0
                    ? $"{_run.RegionName(_region)} 건설 · 건물 {world.RealmOf(_region).Buildings.Count}/{world.SlotsOf(_region)} · 개발 {world.RealmOf(_region).Development} · {money}"
                    : "건설";
                break;
            case Page.Doctrines:
                CollectDoctrines(world, f);
                _title!.Text = $"{court} 교리 · 학문 {realm.Learning} (+{world.LearningPerDay(f)}/일) · 세운 교리 {realm.Doctrines.Count}";
                break;
            case Page.Edicts:
                CollectEdicts(world, f);
                _title!.Text = $"{court} 칙령 · 자리 {realm.Edicts.Count}/{world.EdictSlotsOf(f)} · {money}";
                break;
            case Page.Affairs:
                CollectAffairs(world, f);
                _title!.Text = $"{court} 나랏일 · 기다리는 일 {_rows.Count}";
                break;
            default:
                CollectVictory(world, f);
                _title!.Text = world.Victor >= 0
                    ? $"{_run.FactionName(world.Victor)} {CampaignRun.VictoryName(world.VictoryKind)} ({_run.DayText(world.VictoryDay)})"
                    : $"승리의 길 · 정복 {world.Victory.ConquestPercent}% · 번영 {world.ProsperityTarget} · 대업 {world.Victory.WonderDays}일";
                break;
        }

        _selected = Math.Clamp(_selected, 0, Math.Max(0, _rows.Count - 1));
        if (_selected < _scroll)
        {
            _scroll = _selected;
        }
        else if (_selected >= _scroll + VisibleRows)
        {
            _scroll = _selected - VisibleRows + 1;
        }

        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _rows.Count - VisibleRows));
        _detail!.Text = _rows.Count == 0 ? EmptyText() : Detail(world, f, _rows[_selected]);
        _footer!.Text = _page switch
        {
            Page.Lands => "↑↓ 고르기 · Enter 그 고을 건설로 · F 방침 바꾸기 · R 그 고을에서 군대 일으키기 · 지도 위 고을에 마우스를 두고 G · T 세율 · Tab 다음 쪽 · N/Esc 닫기",
            Page.Works => "↑↓ 고르기 · Enter 짓기 · H 은으로 서두르기 · X 공사 멈추기 · ←→ 다른 고을 · 개발도가 오르면 자리가 늘고, 도읍은 자리가 둘 더 있다 · Tab 다음 쪽",
            Page.Doctrines => "Enter 이 교리에 학문 모으기 · 문화마다 세 갈래 고유 교리가 있고, 마지막 교리가 천추의 대업을 연다 · Tab 다음 쪽",
            Page.Edicts => "Enter 반포/거두기 · 칙령은 날마다 은이 들고, 곳간이 비면 가장 비싼 것부터 멈춘다 · 거둔 칙령은 한동안 다시 펼 수 없다 · Tab 다음 쪽",
            Page.Affairs => "↑↓ 일 고르기 · 1~4 답하기 · 기한까지 답하지 않으면 첫째 답으로 정해진다 · Tab 다음 쪽",
            _ => "정복: 땅의 몫을 차지 · 번영: 개발도 합과 고른 질서 · 천추: 문화의 마지막 교리로 대업을 세우고 지켜낸다 · Tab 다음 쪽 · N/Esc 닫기",
        };
        Lay();
        PaintTabs();
    }

    private string EmptyText() => _page switch
    {
        Page.Affairs => "지금은 조정에 올라온 나랏일이 없다. 고을의 질서와 계절, 전쟁과 곳간에 따라 일이 생긴다.",
        _ => string.Empty,
    };

    private void Row(int id, Color tint, params string[] cells)
    {
        _rows.Add(id);
        _text.Add(cells);
        _tint.Add(tint);
    }

    private void CollectLands(CampaignWorld world, int f)
    {
        var lands = new List<int>();
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.Regions[r].Owner == f && !world.RegionData(r).IsSea)
            {
                lands.Add(r);
            }
        }

        lands.Sort((a, b) => world.IsSeat(a) != world.IsSeat(b) ? (world.IsSeat(a) ? -1 : 1) : world.RealmOf(a).Order.CompareTo(world.RealmOf(b).Order));
        foreach (int r in lands)
        {
            RegionRealm realm = world.RealmOf(r);
            string trend = realm.OrderTarget > realm.Order ? "↑" : realm.OrderTarget < realm.Order ? "↓" : string.Empty;
            string project = realm.Project >= 0 ? $"{world.BuildingList[realm.Project].Names.Ko} {realm.ProjectDays}일" : "-";
            string goods = string.Join(" ", world.RealmGoodsOf(r).Select(g => world.GoodsList[g].Names.Ko));
            Color tint = realm.Order < CampaignWorld.RebelOrder ? UiPalette.Vermilion : realm.Order < 40 ? UiPalette.Gold : UiPalette.Cream;
            string focus = realm.Focus >= 0 ? world.FocusList[realm.Focus].Names.Ko : "-";
            Row(r, tint, (world.IsSeat(r) ? "★" : string.Empty) + _run!.RegionName(r), realm.Development.ToString(), $"{realm.Growth}/{CampaignWorld.GrowthNeeded(realm.Development)}",
                $"{realm.Order}{trend}{realm.OrderTarget}", world.RegionIncome(r).ToString(), $"{realm.Buildings.Count}/{world.SlotsOf(r)}", project, focus, goods);
        }
    }

    private void CollectWorks(CampaignWorld world, int f)
    {
        if (_region < 0)
        {
            return;
        }

        RegionRealm realm = world.RealmOf(_region);
        var order = new List<int>();
        for (int b = 0; b < world.BuildingList.Count; b++)
        {
            BuildingDef def = world.BuildingList[b];
            if (realm.Buildings.Contains(b) || (def.Culture is { } c && c != world.Factions[f].Culture))
            {
                continue;
            }

            order.Add(b);
        }

        order.Sort((a, b) =>
        {
            int ra = Rank(world.CanBuild(f, _region, a));
            int rb = Rank(world.CanBuild(f, _region, b));
            return ra != rb ? ra.CompareTo(rb) : world.BuildingList[a].Cost.CompareTo(world.BuildingList[b].Cost);
        });

        foreach (int b in realm.Buildings)
        {
            BuildingDef def = world.BuildingList[b];
            Row(b, UiPalette.Jade, "■ " + def.Names.Ko, "-", "-", def.Upkeep.ToString(), Effects(def.Effects), "서 있음");
        }

        foreach (int b in order)
        {
            BuildingDef def = world.BuildingList[b];
            BuildCheck check = world.CanBuild(f, _region, b);
            string state = realm.Project == b ? $"공사 중 {realm.ProjectDays}일" : CheckText(world, f, _region, b, check);
            Color tint = check is BuildCheck.Ok ? UiPalette.Cream : check is BuildCheck.Silver or BuildCheck.NoSlot or BuildCheck.Busy ? UiPalette.CreamLo : UiPalette.Muted;
            Row(b, def.Wonder ? UiPalette.GoldHi : tint, (def.Wonder ? "◆ " : string.Empty) + def.Names.Ko, world.BuildPrice(f, b).ToString(), def.Days.ToString(), def.Upkeep.ToString(), Effects(def.Effects), state);
        }

        static int Rank(BuildCheck check) => check switch
        {
            BuildCheck.Ok => 0,
            BuildCheck.Silver or BuildCheck.NoSlot or BuildCheck.Busy => 1,
            BuildCheck.Doctrine or BuildCheck.Development or BuildCheck.Upgrade => 2,
            _ => 3,
        };
    }

    private void CollectDoctrines(CampaignWorld world, int f)
    {
        ContentId culture = world.Factions[f].Culture;
        FactionRealm realm = world.RealmOfFaction(f);
        var list = new List<int>();
        for (int d = 0; d < world.DoctrineList.Count; d++)
        {
            DoctrineDef def = world.DoctrineList[d];
            if (def.Culture is null || def.Culture == culture)
            {
                list.Add(d);
            }
        }

        list.Sort((a, b) =>
        {
            DoctrineDef x = world.DoctrineList[a];
            DoctrineDef y = world.DoctrineList[b];
            return x.Tier != y.Tier ? x.Tier.CompareTo(y.Tier) : x.Branch != y.Branch ? x.Branch.CompareTo(y.Branch) : (x.Culture is null).CompareTo(y.Culture is null);
        });

        foreach (int d in list)
        {
            DoctrineDef def = world.DoctrineList[d];
            string state = realm.Known[d] ? "세움"
                : realm.Researching == d ? $"연구 중 {Math.Min(realm.Learning, def.Cost)}/{def.Cost}"
                : world.CanResearch(f, d) ? "세울 수 있음"
                : "선행: " + string.Join(", ", def.Requires.Where(r => !realm.Known[world.DoctrineIndexOf(r)]).Select(r => world.DoctrineList[world.DoctrineIndexOf(r)].Names.Ko));
            Color tint = realm.Known[d] ? UiPalette.Jade : realm.Researching == d ? UiPalette.GoldHi : world.CanResearch(f, d) ? UiPalette.Cream : UiPalette.Muted;
            string name = (def.Apex ? "◆ " : def.Culture is not null ? "● " : string.Empty) + def.Names.Ko;
            Row(d, tint, name, BranchName(def.Branch), def.Tier.ToString(), def.Cost.ToString(), Effects(def.Effects), state);
        }
    }

    private void CollectEdicts(CampaignWorld world, int f)
    {
        ContentId culture = world.Factions[f].Culture;
        FactionRealm realm = world.RealmOfFaction(f);
        for (int e = 0; e < world.EdictList.Count; e++)
        {
            EdictDef def = world.EdictList[e];
            if (def.Culture is { } c && c != culture)
            {
                continue;
            }

            bool on = realm.Edicts.Contains(e);
            Color tint = on ? UiPalette.Jade : world.CanEnact(f, e) ? UiPalette.Cream : UiPalette.Muted;
            Row(e, tint, (def.Culture is not null ? "● " : string.Empty) + def.Names.Ko, $"{def.Upkeep}/일", Effects(def.Effects), on ? "시행 중" : EdictState(world, f, e));
        }
    }

    private void CollectAffairs(CampaignWorld world, int f)
    {
        IReadOnlyList<PendingAffair> pending = world.PendingAffairs;
        for (int i = 0; i < pending.Count; i++)
        {
            PendingAffair affair = pending[i];
            if (affair.Faction != f)
            {
                continue;
            }

            AffairDef def = world.AffairList[affair.Affair];
            int left = affair.DueDay - world.Day;
            Row(i, left <= 3 ? UiPalette.Vermilion : UiPalette.Cream, def.Names.Ko, _run!.RegionName(affair.Region), $"{left}일", string.Join(" / ", def.Options.Select((o, k) => $"{k + 1} {o.Names.Ko}")));
        }
    }

    private void CollectVictory(CampaignWorld world, int f)
    {
        int land = 0;
        for (int r = 0; r < world.RegionCount; r++)
        {
            land += world.RegionData(r).IsSea ? 0 : 1;
        }

        int need = (land * world.Victory.ConquestPercent + 99) / 100;
        for (int g = 0; g < world.Factions.Count; g++)
        {
            int held = world.RegionsHeld(g);
            if (held == 0 && g != f)
            {
                continue;
            }

            FactionRealm realm = world.RealmOfFaction(g);
            string work;
            int wonder = Enumerable.Range(0, world.BuildingList.Count).FirstOrDefault(b => world.BuildingList[b].Wonder && world.BuildingList[b].Culture == world.Factions[g].Culture, -1);
            if (realm.WonderDay >= 0)
            {
                work = $"서 있음 {world.Day - realm.WonderDay}/{world.Victory.WonderDays}일";
            }
            else if (wonder >= 0 && Enumerable.Range(0, world.RegionCount).Any(r => world.RealmOf(r).Project == wonder))
            {
                int at = Enumerable.Range(0, world.RegionCount).First(r => world.RealmOf(r).Project == wonder);
                work = $"짓는 중 {world.RealmOf(at).ProjectDays}일 남음";
            }
            else if (wonder >= 0 && world.BuildingList[wonder].Doctrine is { } apex && realm.Known[world.DoctrineIndexOf(apex)])
            {
                work = "대업을 열었다";
            }
            else
            {
                work = $"교리 {realm.Doctrines.Count}";
            }

            Color tint = g == f ? UiPalette.GoldHi : world.Victor == g ? UiPalette.Jade : UiPalette.Cream;
            Row(g, tint, _run!.FactionName(g), $"{held}/{need}", $"{world.ProsperityOf(g)}/{world.ProsperityTarget}", world.AverageOrder(g).ToString(), work);
        }
    }

    private string Detail(CampaignWorld world, int f, int row)
    {
        switch (_page)
        {
            case Page.Lands:
            {
                RegionRealm realm = world.RealmOf(row);
                OrderBreakdown o = world.OrderBreakdownOf(row);
                var parts = new List<string> { $"바탕 {o.Base}" };
                Add(parts, "문화", o.Culture);
                Add(parts, "도읍", o.Seat);
                Add(parts, "태수", o.Governor);
                Add(parts, "세율", o.Tax);
                Add(parts, "건물·교리·칙령", o.Works);
                Add(parts, "산물", o.Goods);
                Add(parts, "전쟁 피로", o.Weariness);
                Add(parts, "정복의 상처", o.Conquest);
                Add(parts, "약탈", o.Raids);
                Add(parts, "붐빔", o.Crowding);
                Add(parts, "넓은 영토", o.Sprawl);
                string buildings = realm.Buildings.Count == 0 ? "없음" : string.Join(", ", realm.Buildings.Select(b => world.BuildingList[b].Names.Ko));
                return $"{world.RegionData(row).Names.Ko} · 질서가 {Math.Clamp(o.Total, 0, 100)}로 향한다: {string.Join(" · ", parts)}\n"
                    + $"건물: {buildings} · 성장 +{world.GrowthPerDay(row)}/일 · 장정 {world.Regions[row].Recruits} (+{world.RecruitsPerDay(row)}/일) · 성벽 {world.WallsOf(row)}\n"
                    + (realm.Focus >= 0 ? $"방침 {world.FocusList[realm.Focus].Names.Ko}: {Effects(world.FocusList[realm.Focus].Effects)}" : "방침 없음 (F로 정하기)")
                    + (world.FocusWait(row) > 0 ? $" · {world.FocusWait(row)}일 뒤 바꿀 수 있음 · " : " · ")
                    + $"군대 {world.FieldArmiesOf(f)}/{world.ArmyCapOf(f)} · 이 고을에서 일으키면 은 {world.RaisePrice(f, row)} · 병사 녹봉 하루 {world.WagesOf(f)}"
                    + (realm.Order < CampaignWorld.RebelOrder ? "\n질서가 무너지면 반란이 일어나고, 더 떨어지면 옛 주인에게 돌아설 수 있다." : string.Empty);
            }

            case Page.Works:
            {
                BuildingDef def = world.BuildingList[row];
                var needs = new List<string>();
                if (def.Doctrine is { } d)
                {
                    needs.Add("교리 " + world.DoctrineList[world.DoctrineIndexOf(d)].Names.Ko);
                }

                if (def.Upgrades is { } u)
                {
                    needs.Add(world.BuildingList[world.BuildingIndexOf(u)].Names.Ko + "을(를) 고쳐 짓는다");
                }

                if (def.Good is { } g)
                {
                    needs.Add("산물 " + (world.GoodsList.FirstOrDefault(x => x.Id == g)?.Names.Ko ?? g.Name));
                }

                if (def.Terrain.Count > 0)
                {
                    needs.Add("지형 " + string.Join("/", def.Terrain.Select(TerrainName)));
                }

                if (def.Development > 0)
                {
                    needs.Add($"개발 {def.Development}");
                }

                if (def.Seat)
                {
                    needs.Add("도읍");
                }

                return $"{def.Names.Ko}: {def.Description?.Ko}\n효과 {Effects(def.Effects)}{(needs.Count > 0 ? " · 조건: " + string.Join(", ", needs) : string.Empty)}"
                    + (def.Wonder ? "\n천추의 대업: 세우고 지켜 내면 천추 승리. 세상에 하나뿐이다." : string.Empty);
            }

            case Page.Doctrines:
            {
                DoctrineDef def = world.DoctrineList[row];
                return $"{def.Names.Ko} ({BranchName(def.Branch)} {def.Tier}단): {def.Description?.Ko}\n효과 {Effects(def.Effects)}"
                    + (def.Requires.Count > 0 ? " · 선행 " + string.Join(", ", def.Requires.Select(r => world.DoctrineList[world.DoctrineIndexOf(r)].Names.Ko)) : string.Empty)
                    + Opens(world, def.Id);
            }

            case Page.Edicts:
            {
                EdictDef def = world.EdictList[row];
                return $"{def.Names.Ko}: {def.Description?.Ko}\n효과 {Effects(def.Effects)} · 하루 은 {def.Upkeep} · 거두면 {def.Cooldown}일 뒤에 다시"
                    + (def.Doctrine is { } d ? $" · 교리 {world.DoctrineList[world.DoctrineIndexOf(d)].Names.Ko} 필요" : string.Empty);
            }

            case Page.Affairs:
            {
                PendingAffair affair = world.PendingAffairs[row];
                AffairDef def = world.AffairList[affair.Affair];
                var text = new StringBuilder($"{def.Names.Ko} ({_run!.RegionName(affair.Region)}): {def.Description.Ko}");
                for (int o = 0; o < def.Options.Count; o++)
                {
                    text.Append($"\n{o + 1}. {def.Options[o].Names.Ko} — {AffairText(world, def.Options[o].Effect)}");
                }

                return text.ToString();
            }

            default:
            {
                FactionRealm realm = world.RealmOfFaction(row);
                return $"{_run!.FactionName(row)}: 고을 {world.RegionsHeld(row)} · 번영 {world.ProsperityOf(row)} · 평균 질서 {world.AverageOrder(row)} · 교리 {realm.Doctrines.Count} · 칙령 {realm.Edicts.Count} · {CampaignRun.TaxName(realm.Tax)} · 하루 수입 {realm.LastIncome}, 유지 {realm.LastUpkeep}, 녹봉 {realm.LastWages}";
            }
        }

        static void Add(List<string> parts, string name, int value)
        {
            if (value != 0)
            {
                parts.Add($"{name} {(value > 0 ? "+" : string.Empty)}{value}");
            }
        }
    }

    private static string Opens(CampaignWorld world, ContentId doctrine)
    {
        var opens = new List<string>();
        opens.AddRange(world.BuildingList.Where(b => b.Doctrine == doctrine).Select(b => b.Names.Ko));
        opens.AddRange(world.EdictList.Where(e => e.Doctrine == doctrine).Select(e => e.Names.Ko));
        return opens.Count > 0 ? "\n여는 것: " + string.Join(", ", opens) : string.Empty;
    }

    private void Lay()
    {
        (string Title, int X)[] columns = Columns[(int)_page];
        int stride = VisibleRows + 1;
        while (_cells.Count < Columns.Max(c => c.Length) * stride)
        {
            var label = new Label { ClipText = true, MouseFilter = MouseFilterEnum.Ignore };
            PixelFont.Apply(label, small: true);
            label.AddThemeColorOverride("font_color", _cells.Count % stride == 0 ? UiPalette.Muted : UiPalette.Cream);
            AddChild(label);
            _cells.Add(label);
        }

        int last = Math.Min(_rows.Count, _scroll + VisibleRows);
        for (int c = 0; c < _cells.Count / stride; c++)
        {
            bool used = c < columns.Length;
            float x = used ? columns[c].X : 0;
            float width = used ? (c + 1 < columns.Length ? columns[c + 1].X - columns[c].X - 2 : PanelWidth - 10 - columns[c].X) : 0;
            Label header = _cells[c * stride];
            header.Visible = used;
            header.Position = new Vector2(x, HeaderHeight - RowHeight - 4);
            header.Size = new Vector2(width, RowHeight);
            header.Text = used ? columns[c].Title : string.Empty;
            for (int r = 0; r < VisibleRows; r++)
            {
                Label cell = _cells[c * stride + 1 + r];
                int i = _scroll + r;
                cell.Visible = used && i < last;
                cell.Position = new Vector2(x, HeaderHeight + r * RowHeight - 3);
                cell.Size = new Vector2(width, RowHeight);
                if (cell.Visible)
                {
                    string text = c < _text[i].Length ? _text[i][c] : string.Empty;
                    if (cell.Text != text)
                    {
                        cell.Text = text;
                    }

                    cell.AddThemeColorOverride("font_color", i == _selected ? UiPalette.GoldHi : _tint[i]);
                }
            }
        }

        _highlight!.Visible = _rows.Count > 0;
        _highlight.Position = new Vector2(6, HeaderHeight + (_selected - _scroll) * RowHeight - 2);
    }

    private void PaintTabs()
    {
        if (_tabs is null)
        {
            return;
        }

        for (int i = 0; i < _tabs.GetChildCount(); i++)
        {
            var box = _tabs.GetChild<PanelContainer>(i);
            bool on = i == (int)_page;
            box.AddThemeStyleboxOverride("panel", UiKit.Box(on ? "tab_active" : "tab", 1));
            box.GetChild<Label>(0).AddThemeColorOverride("font_color", on ? UiPalette.OnGold : UiPalette.Muted);
        }
    }

    // ---------------------------------------------------------------- words

    private static string BranchName(DoctrineBranch branch) => branch switch
    {
        DoctrineBranch.Statecraft => "치국",
        DoctrineBranch.Economy => "경제",
        DoctrineBranch.War => "군사",
        _ => "학문",
    };

    public static string TerrainName(Terrain terrain) => terrain switch
    {
        Terrain.Plain => "평야",
        Terrain.River => "강가",
        Terrain.Coast => "해안",
        Terrain.Forest => "숲",
        Terrain.Hills => "구릉",
        Terrain.Mountain => "산",
        Terrain.Steppe => "초원",
        Terrain.Desert => "사막",
        _ => "밀림",
    };

    public static string Effects(IReadOnlyList<RealmModifier> effects) =>
        effects.Count == 0 ? "-" : string.Join(" ", effects.Select(Effect));

    private static string Effect(RealmModifier m)
    {
        string v = (m.Value > 0 ? "+" : string.Empty) + m.Value;
        string text = m.Stat switch
        {
            RealmStat.Income => $"수입{v}%",
            RealmStat.Silver => $"은{v}/일",
            RealmStat.Order => $"질서{v}",
            RealmStat.Growth => $"성장{v}",
            RealmStat.Learning => $"학문{v}",
            RealmStat.Recruits => $"징집{v}%",
            RealmStat.Food => $"곳간{v}%",
            RealmStat.Walls => $"성벽{v}",
            RealmStat.EdictSlots => $"칙령자리{v}",
            RealmStat.Slots => $"건물자리{v}",
            RealmStat.Rest => $"휴식사기{v}",
            RealmStat.BuildCost => $"공사비-{m.Value}%",
            _ => m.Stat.ToString(),
        };
        return text + (m.Terrain is { } t ? $"({TerrainName(t)})" : string.Empty) + (m.Seat ? "(도읍)" : string.Empty);
    }

    private static string AffairText(CampaignWorld world, AffairEffect e)
    {
        string Plain(AffairEffect x)
        {
            var parts = new List<string>();
            void Add(string name, int value, string unit = "")
            {
                if (value != 0)
                {
                    parts.Add($"{name} {(value > 0 ? "+" : string.Empty)}{value}{unit}");
                }
            }

            Add("은", x.Silver);
            Add("질서", x.Order);
            Add("온 나라 질서", x.RealmOrder);
            Add("개발", x.Development);
            Add("학문", x.Learning);
            Add("장정", x.Recruits);
            Add("곡식", x.Food);
            Add("명망", x.Prestige);
            Add("전쟁 피로", x.Weariness);
            if (x.Rebels)
            {
                parts.Add("반란이 일어난다");
            }

            if (x.Building is { } b && world.BuildingIndexOf(b) is int i and >= 0)
            {
                parts.Add(world.BuildingList[i].Names.Ko + " 세움");
            }

            if (x.Modifiers.Count > 0)
            {
                parts.Add($"{x.Days}일간 {Effects(x.Modifiers)}");
            }

            return parts.Count == 0 ? "아무 일 없음" : string.Join(", ", parts);
        }

        return e.Otherwise is null ? Plain(e) : $"{e.Chance}%: {Plain(e)} / 아니면: {Plain(e.Otherwise)}";
    }

    private static string CheckText(CampaignWorld world, int f, int region, int b, BuildCheck check)
    {
        BuildingDef def = world.BuildingList[b];
        return check switch
        {
            BuildCheck.Ok => "지을 수 있음",
            BuildCheck.NotHeld => "우리 땅이 아니다",
            BuildCheck.Busy => "다른 공사 중",
            BuildCheck.Standing => "이미 있다",
            BuildCheck.Culture => "다른 문화의 것",
            BuildCheck.Doctrine => "교리: " + world.DoctrineList[world.DoctrineIndexOf(def.Doctrine!.Value)].Names.Ko,
            BuildCheck.Seat => "도읍에만",
            BuildCheck.Terrain => "지형이 맞지 않음",
            BuildCheck.Good => "산물: " + (world.GoodsList.FirstOrDefault(x => x.Id == def.Good)?.Names.Ko ?? "?"),
            BuildCheck.Development => $"개발 {def.Development} 필요",
            BuildCheck.Upgrade => world.BuildingList[world.BuildingIndexOf(def.Upgrades!.Value)].Names.Ko + " 먼저",
            BuildCheck.Wonder => "세상에 이미 섰다",
            BuildCheck.NoSlot => "자리 없음",
            BuildCheck.Silver => "은 부족",
            _ => "-",
        };
    }

    private static string EdictState(CampaignWorld world, int f, int e)
    {
        EdictDef def = world.EdictList[e];
        FactionRealm realm = world.RealmOfFaction(f);
        if (def.Doctrine is { } d && !realm.Known[world.DoctrineIndexOf(d)])
        {
            return "교리: " + world.DoctrineList[world.DoctrineIndexOf(d)].Names.Ko;
        }

        if (world.Day < realm.EdictReadyDay[e])
        {
            return $"{realm.EdictReadyDay[e] - world.Day}일 뒤";
        }

        if (realm.Edicts.Count >= world.EdictSlotsOf(f))
        {
            return "자리 없음";
        }

        return world.Factions[f].Silver < def.Upkeep * 10 ? "은 부족" : "펼 수 있음";
    }
}
