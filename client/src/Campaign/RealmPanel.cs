using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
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

    private static string[] PageNames => new[] { Loc.T("영지"), Loc.T("건설"), Loc.T("교리"), Loc.T("칙령"), Loc.T("나랏일"), Loc.T("승리") };

    private static (string Title, int X)[][] Columns => new[]
    {
        new[] { (Loc.T("고을"), 10), (Loc.C("col", "개발"), 104), (Loc.T("성장"), 136), (Loc.T("질서"), 186), (Loc.C("col", "수입"), 240), (Loc.C("col", "건물"), 272), (Loc.T("공사"), 306), (Loc.T("방침"), 404), (Loc.T("산물"), 470) },
        new[] { (Loc.T("건물"), 10), (Loc.T("값"), 122), (Loc.T("일"), 156), (Loc.C("col", "유지"), 180), (Loc.T("효과"), 210), (Loc.T("상태"), 470) },
        new[] { (Loc.T("교리"), 10), (Loc.T("갈래"), 132), (Loc.C("col", "단"), 172), (Loc.C("col", "학문"), 194), (Loc.T("효과"), 232), (Loc.T("상태"), 470) },
        new[] { (Loc.T("칙령"), 10), (Loc.C("col", "유지"), 110), (Loc.T("효과"), 144), (Loc.T("상태"), 470) },
        new[] { (Loc.T("나랏일"), 10), (Loc.T("고을"), 150), (Loc.T("기한"), 260), (Loc.T("답"), 310) },
        new[] { (Loc.T("세력"), 10), (Loc.T("땅"), 150), (Loc.T("번영"), 220), (Loc.T("질서"), 290), (Loc.T("천추의 대업"), 330) },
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
    private HFlowContainer? _actions;
    private string _actionsFor = string.Empty;
    private Label? _notice;
    private Panel? _highlight;
    private HBoxContainer? _tabs;
    private Tween? _tween;
    private readonly List<Label> _cells = new();
    private readonly List<int> _rows = new();
    private readonly List<NextUpRealmAffair> _affairRows = new();
    private readonly List<string[]> _text = new();
    private LineEdit? _filter;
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
        _tabs = new HBoxContainer { Position = new Vector2(PanelWidth - 26 - PageNames.Length * 34, 5), MouseFilter = MouseFilterEnum.Ignore };
        _tabs.AddThemeConstantOverride("separation", 2);
        AddChild(_tabs);
        foreach (string name in PageNames)
        {
            var tab = new Label { Text = name, CustomMinimumSize = new Vector2(28, 12), HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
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

        _detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, HeaderHeight + VisibleRows * RowHeight + 6), new Vector2(PanelWidth - 24, 84));
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_detail);
        _footer = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(10, PanelHeight - 26), new Vector2(PanelWidth - 20, 24));
        _footer.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _footer.Visible = false;
        AddChild(_footer);
        _actions = PanelChrome.ActionBar(PanelWidth, PanelHeight);
        AddChild(_actions);
        _filter = PanelChrome.FilterField(PanelWidth, PanelHeight, () =>
        {
            _scroll = 0;
            _selected = 0;
            _affairRows.Clear();
            Refresh();
        });
        AddChild(_filter);
        PanelChrome.MakeDraggable(this, "realm");
        AddChild(PanelChrome.CloseButton(PanelWidth, "N / Esc", () =>
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
        }));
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

    /// <summary>Open the existing affairs page at exactly the affair advertised by Next Up.</summary>
    public bool OpenRecommended(CampaignRun run, NextUpRealmAffair target)
    {
        if (!target.Matches(run.RecommendedAffair(run.World.PendingAffairs.FirstOrDefault(a => a.Id == target.PendingId))))
            return false;

        // A filter left over from a different page must not hide the recommended affair.
        if (_filter is not null)
            _filter.Text = string.Empty;

        Open(run, affairs: true);
        _selected = NextUpRealmAffair.IndexOf(_affairRows, target);
        Refresh();
        return _selected >= 0;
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
        _affairRows.Clear();
    }

    /// <summary>Keys while the panel is open; returns true when the key was the panel's.</summary>
    public bool HandleKey(InputEventKey key, int hoverRegion)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        if (PanelChrome.FocusFilter(key, _filter))
        {
            return true;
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

            Notice(Loc.T("나라를 다스리는 것은 군주의 일이다"));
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
                Notice(Loc.F("세율: {0}", CampaignRun.TaxName(next)));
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
                Notice(Loc.F("{0}에서 군대를 일으킨다 (은 {1})", _run!.RegionName(at), world.RaisePrice(f, at)));
                _run.RaiseArmy(at);
                GameAudio.Play("handleCoins1", -6f, 100);
            }
            else
            {
                Notice(world.FieldArmiesOf(f) >= world.ArmyCapOf(f) ? Loc.F("군대는 {0}개까지 (고을 셋마다 하나 더)", world.ArmyCapOf(f))
                    : world.Regions[at].Recruits < CampaignWorld.RaiseMinimum ? Loc.F("장정이 {0}명은 있어야 한다", CampaignWorld.RaiseMinimum)
                    : !world.IsSeat(at) && world.RealmOf(at).Development < 3 ? Loc.T("도읍이나 개발 3 이상인 고을에서만")
                    : Loc.T("은이 모자라거나 적이 성 밖에 있다"));
            }

            return true;
        }

        if (key.Keycode == Key.J && Picked(out int stricken))
        {
            string? why = world.ReliefObstacle(f, stricken);
            if (why is null)
            {
                Notice(Loc.F("{0}에 곳간을 푼다 (은 {1}), 재해가 {2}일 일찍 걷힌다", _run!.RegionName(stricken), world.ReliefPrice(stricken), CampaignWorld.ReliefDays));
                _run.Relief(stricken);
                GameAudio.Play("handleCoins1", -6f, 100);
            }
            else
            {
                Notice(why == "spared" ? Loc.T("이 고을에는 재해가 들지 않았다") : Loc.F("구휼하려면 은 {0}이 든다", world.ReliefPrice(stricken)));
            }

            return true;
        }

        if (key.Keycode == Key.F && Picked(out int land))
        {
            int wait = world.FocusWait(land);
            if (wait > 0)
            {
                Notice(Loc.F("방침을 바꾼 지 얼마 안 됐다, {0}일 뒤에 다시", wait));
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
                    Notice(next >= 0 ? Loc.F("{0}의 방침: {1} ({2})", _run.RegionName(land), world.FocusList[next].Names.Local(), Effects(world.FocusList[next].Effects)) : Loc.F("{0}의 방침을 거두었다", _run.RegionName(land)));
                    GameAudio.Play("bookFlip1", -8f, 100);
                    return true;
                }
            }

            Notice(Loc.T("지금 고를 수 있는 방침이 없다"));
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
                Notice(Loc.F("은 {0}을 들여 공사를 서두른다, 내일 끝난다", price));
            }
            else
            {
                Notice(price > 0 ? Loc.F("서두르려면 은 {0}이 든다", price) : Loc.T("더 서두를 수 없다"));
            }

            return true;
        }

        if (key.Keycode is Key.X && _region >= 0 && world.RealmOf(_region).Project >= 0)
        {
            _run!.CancelBuild(_region);
            Notice(Loc.T("공사를 멈췄다 (은 절반을 돌려받음)"));
            return true;
        }

        if (key.Keycode is Key.Enter or Key.KpEnter or Key.E && Picked(out int b))
        {
            BuildCheck check = world.CanBuild(f, _region, b);
            if (check == BuildCheck.Ok)
            {
                _run!.Build(_region, world.BuildingList[b].Id);
                Notice(Loc.F("{0} 공사를 시작한다", world.BuildingList[b].Names.Local()));
                GameAudio.Play("handleCoins1", -6f, 100);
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
                Notice(Loc.F("{0}에 학문을 모은다", world.DoctrineList[d].Names.Local()));
                GameAudio.Play("bookFlip2", -8f, 80);
            }
            else
            {
                Notice(world.RealmOfFaction(f).Known[d] ? Loc.T("이미 세운 교리다") : Loc.T("앞선 교리를 먼저 세워야 한다"));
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
                Notice(Loc.F("{0}을(를) 거둔다, {1}일 동안 다시 펼 수 없다", def.Names.Local(), def.Cooldown));
            }
            else if (world.CanEnact(f, e))
            {
                _run!.Edict(def.Id, enact: true);
                Notice(Loc.F("{0} 반포", def.Names.Local()));
                GameAudio.Play("handleCoins1", -6f, 100);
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
        if (option >= 0 && PickedAffair() is { } shown)
        {
            PendingAffair? affair = world.PendingAffairs.FirstOrDefault(a => a.Id == shown.PendingId);
            if (affair is null || !shown.Matches(_run!.RecommendedAffair(affair)))
            {
                Refresh();
                return true;
            }

            AffairDef def = world.AffairList[affair.Affair];
            if (option >= def.Options.Count)
            {
                return true;
            }

            if (!world.CanAfford(f, def.Options[option]))
            {
                Notice(Loc.T("은이 모자란다"));
                return true;
            }

            _run!.AnswerAffair(affair.Id, option);
            Notice($"「{def.Names.Local()}」: {def.Options[option].Names.Local()}");
            GameAudio.Play("bookClose", -8f, 100);
            return true;
        }

        return key.Keycode is not Key.Space;
    }

    private NextUpRealmAffair? PickedAffair() =>
        _selected >= 0 && _selected < _affairRows.Count ? _affairRows[_selected] : null;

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
        NextUpRealmAffair? previousAffair = _page == Page.Affairs ? PickedAffair() : null;
        _rows.Clear();
        _affairRows.Clear();
        _text.Clear();
        _tint.Clear();
        if (f < 0 || f >= world.Factions.Count)
        {
            _title!.Text = Loc.T("다스릴 나라가 없다");
            if (_page == Page.Affairs)
            {
                _selected = -1;
                _detail!.Text = string.Empty;
            }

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
        string money = Loc.F("은 {0} ({1}{2}/일)", world.Factions[f].Silver, (balance >= 0 ? "+" : string.Empty), balance);
        long debt = world.DebtOf(f);
        if (debt > 0)
        {
            money += ", " + Loc.F("상단 빚 은 {0}", CityText.Silver(debt));
        }

        switch (_page)
        {
            case Page.Lands:
                CollectLands(world, f);
                _title!.Text = Loc.F("{0} 영지, {1}고을, {2}, {3}", court, world.RegionsHeld(f), money, CampaignRun.TaxName(realm.Tax));
                break;
            case Page.Works:
                CollectWorks(world, f);
                _title!.Text = _region >= 0
                    ? Loc.F("{0} 건설, 건물 {1}/{2}, 개발 {3}, {4}", _run.RegionName(_region), world.RealmOf(_region).Buildings.Count, world.SlotsOf(_region), world.RealmOf(_region).Development, money)
                    : Loc.T("건설");
                break;
            case Page.Doctrines:
                CollectDoctrines(world, f);
                _title!.Text = Loc.F("{0} 교리, 학문 {1} (+{2}/일), 세운 교리 {3}", court, realm.Learning, world.LearningPerDay(f), realm.Doctrines.Count) + AgeNote(world, f, realm.Doctrines.Count);
                break;
            case Page.Edicts:
                CollectEdicts(world, f);
                _title!.Text = Loc.F("{0} 칙령, 자리 {1}/{2}, {3}", court, realm.Edicts.Count, world.EdictSlotsOf(f), money);
                break;
            case Page.Affairs:
                CollectAffairs(world);
                _title!.Text = Loc.F("{0} 나랏일, 기다리는 일 {1}", court, _rows.Count);
                break;
            default:
                CollectVictory(world, f);
                _title!.Text = world.Victor >= 0
                    ? $"{_run.FactionName(world.Victor)} {CampaignRun.VictoryName(world.VictoryKind)} ({_run.DayText(world.VictoryDay)})"
                    : Loc.F("승리의 길, 정복 {0}%, 번영 {1}, 대업 {2}일", world.Victory.ConquestPercent, world.ProsperityTarget, world.WonderDaysNeeded(f));
                break;
        }

        // Never silently move the selection to a different affair when the world changes.
        if (_page == Page.Affairs)
        {
            _selected = previousAffair is { } shown ? NextUpRealmAffair.IndexOf(_affairRows, shown)
                : _selected < 0 || _rows.Count == 0 ? -1 : 0;
        }
        else
        {
            _selected = Math.Clamp(_selected, 0, Math.Max(0, _rows.Count - 1));
        }

        if (_selected >= 0 && _selected < _scroll)
        {
            _scroll = _selected;
        }
        else if (_selected >= _scroll + VisibleRows)
        {
            _scroll = _selected - VisibleRows + 1;
        }

        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _rows.Count - VisibleRows));
        _detail!.Text = _rows.Count == 0 ? EmptyText()
            : _selected < 0 ? string.Empty : Detail(world, f, _rows[_selected]);
        _footer!.Text = _page switch
        {
            Page.Lands => Loc.T("↑↓ 고르기  /  Enter 그 고을 건설로  /  F 방침 바꾸기  /  R 그 고을에서 군대 일으키기  /  J 재해 든 고을 구휼  /  지도 위 고을에 마우스를 두고 G  /  T 세율  /  Tab 다음 쪽  /  N/Esc 닫기"),
            Page.Works => Loc.T("↑↓ 고르기  /  Enter 짓기  /  H 은으로 서두르기  /  X 공사 멈추기  /  ←→ 다른 고을  /  개발도가 오르면 자리가 늘고, 도읍은 자리가 둘 더 있다  /  Tab 다음 쪽"),
            Page.Doctrines => Loc.T("Enter 이 교리에 학문 모으기  /  교리가 쌓이면 문화의 새 시대가 열려 전통 자리가 는다(Shift+T)  /  마지막 교리가 천추의 대업을 연다  /  Tab 다음 쪽"),
            Page.Edicts => Loc.T("Enter 반포/거두기  /  칙령은 날마다 은이 들고, 곳간이 비면 가장 비싼 것부터 멈춘다  /  거둔 칙령은 한동안 다시 펼 수 없다  /  Tab 다음 쪽"),
            Page.Affairs => Loc.T("↑↓ 일 고르기  /  1~4 답하기  /  기한까지 답하지 않으면 첫째 답으로 정해진다  /  Tab 다음 쪽"),
            _ => Loc.T("정복: 땅의 몫을 차지  /  번영: 개발도 합과 고른 질서  /  천추: 문화의 마지막 교리로 대업을 세우고 지켜낸다  /  Tab 다음 쪽  /  N/Esc 닫기"),
        };
        Lay();
        if (_footer.Text != _actionsFor)
        {
            _actionsFor = _footer.Text;
            PanelChrome.FillActions(_actions!, _footer.Text, "Tab", "N/Esc");
        }

        PaintTabs();
    }

    /// <summary>The cultural age the doctrines have brought, and how many more open the next (Shift+T shows the rest).</summary>
    private static string AgeNote(CampaignWorld world, int f, int known)
    {
        if (world.AgeList.Count == 0)
        {
            return string.Empty;
        }

        int age = world.CultureAgeOf(f);
        return age + 1 < world.AgeList.Count
            ? ", " + Loc.F("{0}, 다음 시대까지 교리 {1}개", world.AgeList[age].Names.Local(), Math.Max(0, world.AgeList[age + 1].Doctrines - known))
            : ", " + world.AgeList[age].Names.Local();
    }

    private string EmptyText() => _page switch
    {
        Page.Affairs => Loc.T("지금은 조정에 올라온 나랏일이 없다. 고을의 질서와 계절, 전쟁과 곳간에 따라 일이 생긴다."),
        _ => string.Empty,
    };

    private void Row(int id, Color tint, params string[] cells)
    {
        if (!PanelChrome.Matches(_filter?.Text, cells))
        {
            return;
        }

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
            string project = realm.Project >= 0 ? Loc.F("{0} {1}일", world.BuildingList[realm.Project].Names.Local(), realm.ProjectDays) : "-";
            if (world.ConstructionHoldDays(r) is > 0 and var hold)
            {
                project = world.BuildingList[realm.Project].Names.Local() + " " + Loc.F("공사 중단 최대 {0}일", hold);
            }
            string goods = string.Join(" ", world.RealmGoodsOf(r).Select(g => world.GoodsList[g].Names.Local()));
            string hard = LifeText.HardshipsOf(world, r, boons: false);
            string good = LifeText.HardshipsOf(world, r, boons: true);
            if (good.Length > 0)
            {
                goods = goods.Length > 0 ? $"{good}, {goods}" : good;
            }

            string memory = LifeText.MemoryOf(world, r);
            if (memory.Length > 0)
            {
                goods = goods.Length > 0 ? $"{memory}, {goods}" : memory;
            }

            if (hard.Length > 0)
            {
                goods = goods.Length > 0 ? $"{hard}, {goods}" : hard;
            }

            Color tint = hard.Length > 0 && realm.Order < 40 ? UiPalette.Vermilion : realm.Order < CampaignWorld.RebelOrder ? UiPalette.Vermilion : realm.Order < 40 ? UiPalette.Gold : UiPalette.Cream;
            string focus = realm.Focus >= 0 ? world.FocusList[realm.Focus].Names.Local() : "-";
            Row(r, tint, (world.IsSeat(r) ? "★" : string.Empty) + _run!.RegionName(r), realm.Development.ToString(), $"{realm.Growth}/{CampaignWorld.GrowthNeeded(realm.Development)}",
                trend.Length == 0 ? realm.Order.ToString() : $"{realm.Order}{trend}{realm.OrderTarget}", world.RegionIncome(r).ToString(), $"{realm.Buildings.Count}/{world.SlotsOf(r)}", project, focus, goods);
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
            Row(b, UiPalette.Jade, "■ " + def.Names.Local(), "-", "-", def.Upkeep.ToString(), Effects(def.Effects), Loc.T("서 있음"));
        }

        foreach (int b in order)
        {
            BuildingDef def = world.BuildingList[b];
            BuildCheck check = world.CanBuild(f, _region, b);
            string state = realm.Project != b ? CheckText(world, f, _region, b, check)
                : world.ConstructionHoldDays(_region) is > 0 and var hold ? Loc.F("공사 중단 최대 {0}일", hold)
                : Loc.F("공사 중 {0}일", realm.ProjectDays);
            Color tint = check is BuildCheck.Ok ? UiPalette.Cream : check is BuildCheck.Silver or BuildCheck.NoSlot or BuildCheck.Busy ? UiPalette.CreamLo : UiPalette.Muted;
            Row(b, def.Wonder ? UiPalette.GoldHi : tint, (def.Wonder ? "◆ " : string.Empty) + def.Names.Local(), world.BuildPrice(f, b).ToString(), world.BuildDays(f, b).ToString(), def.Upkeep.ToString(), Effects(def.Effects), state);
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
            string state = realm.Known[d] ? Loc.T("세움")
                : realm.Researching == d ? Loc.F("연구 중 {0}/{1}", Math.Min(realm.Learning, def.Cost), def.Cost)
                : world.CanResearch(f, d) ? Loc.T("세울 수 있음")
                : Loc.T("선행: ") + string.Join(", ", def.Requires.Where(r => !realm.Known[world.DoctrineIndexOf(r)]).Select(r => world.DoctrineList[world.DoctrineIndexOf(r)].Names.Local()));
            Color tint = realm.Known[d] ? UiPalette.Jade : realm.Researching == d ? UiPalette.GoldHi : world.CanResearch(f, d) ? UiPalette.Cream : UiPalette.Muted;
            string name = (def.Apex ? "◆ " : def.Culture is not null ? "● " : string.Empty) + def.Names.Local();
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
            Row(e, tint, (def.Culture is not null ? "● " : string.Empty) + def.Names.Local(), Loc.F("{0}/일", def.Upkeep), Effects(def.Effects), on ? Loc.T("시행 중") : EdictState(world, f, e));
        }
    }

    private void CollectAffairs(CampaignWorld world)
    {
        foreach (PendingAffair affair in world.PendingAffairs)
        {
            if (_run!.RecommendedAffair(affair) is not { } target)
                continue;

            AffairDef def = world.AffairList[affair.Affair];
            int left = affair.DueDay - world.Day;
            int count = _rows.Count;
            Row(affair.Id, left <= 3 ? UiPalette.Vermilion : UiPalette.Cream, def.Names.Local(), _run!.RegionName(affair.Region), Loc.F("{0}일", left), string.Join(" / ", def.Options.Select((o, k) => $"{k + 1} {o.Names.Local()}")));
            if (_rows.Count > count)
                _affairRows.Add(target);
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
                work = Loc.F("서 있음 {0}/{1}일", world.Day - realm.WonderDay, world.WonderDaysNeeded(g));
            }
            else if (wonder >= 0 && Enumerable.Range(0, world.RegionCount).Any(r => world.RealmOf(r).Project == wonder))
            {
                int at = Enumerable.Range(0, world.RegionCount).First(r => world.RealmOf(r).Project == wonder);
                work = world.ConstructionHoldDays(at) is > 0 and var hold
                    ? Loc.F("공사 중단 최대 {0}일", hold)
                    : Loc.F("짓는 중 {0}일 남음", world.RealmOf(at).ProjectDays);
            }
            else if (wonder >= 0 && world.BuildingList[wonder].Doctrine is { } apex && realm.Known[world.DoctrineIndexOf(apex)])
            {
                work = Loc.T("대업을 열었다");
            }
            else
            {
                work = Loc.F("교리 {0}", realm.Doctrines.Count);
            }

            Color tint = g == f ? UiPalette.GoldHi : world.Victor == g ? UiPalette.Jade : UiPalette.Cream;
            Row(g, tint, _run!.FactionName(g), $"{held}/{need}", $"{world.ProsperityOf(g)}/{world.ProsperityTarget}", world.AverageOrder(g).ToString(), work);
        }
    }

    /// <summary>Who lives in a held region: their culture and how far the court accepts it, their faith, and whether a native governs them.</summary>
    private static string PeopleLine(CampaignWorld world, int f, int region)
    {
        ContentId culture = world.RegionData(region).Culture;
        string cultureName = world.Content.Cultures.FirstOrDefault(c => c.Id == culture)?.Names.Local() ?? culture.Value;
        int accepted = world.AcceptanceOf(f, culture);
        string line = culture == world.Factions[f].Culture
            ? Loc.F("백성 {0} (우리 문화)", cultureName)
            : Loc.F("백성 {0} (융화 {1}%)", cultureName, accepted);
        int faith = world.FaithOfRegion(region);
        if (faith >= 0 && faith < world.FaithList.Count)
        {
            line += faith == world.FaithOfFaction(f)
                ? Loc.F(", 신앙 {0} (같은 믿음)", world.FaithList[faith].Names.Local())
                : Loc.F(", 신앙 {0} (다른 믿음)", world.FaithList[faith].Names.Local());
        }

        if (culture != world.Factions[f].Culture && accepted < CampaignWorld.FullAcceptance)
        {
            line += world.GovernedByKin(region)
                ? Loc.T(", 이 땅 출신 태수가 융화를 앞당긴다")
                : Loc.T(", 이 땅 출신을 태수로 두면 융화가 빨라진다");
        }

        return line;
    }

    private string Detail(CampaignWorld world, int f, int row)
    {
        switch (_page)
        {
            case Page.Lands:
            {
                RegionRealm realm = world.RealmOf(row);
                OrderBreakdown o = world.OrderBreakdownOf(row);
                var parts = new List<string> { Loc.F("바탕 {0}", o.Base) };
                Add(parts, Loc.T("문화"), o.Culture);
                Add(parts, Loc.T("도읍"), o.Seat);
                Add(parts, Loc.T("태수"), o.Governor);
                Add(parts, Loc.T("세율"), o.Tax);
                Add(parts, Loc.T("건물, 교리, 칙령"), o.Works);
                Add(parts, Loc.T("산물"), o.Goods);
                Add(parts, Loc.T("신앙"), o.Faith);
                Add(parts, Loc.T("전쟁 피로"), o.Weariness);
                Add(parts, Loc.T("정복의 상처"), o.Conquest);
                Add(parts, Loc.T("약탈"), o.Raids);
                Add(parts, Loc.T("붐빔"), o.Crowding);
                Add(parts, Loc.T("넓은 영토"), o.Sprawl);
                Add(parts, Loc.T("마을 어울림"), o.Town);
                string buildings = realm.Buildings.Count == 0 ? Loc.T("없음") : string.Join(", ", realm.Buildings.Select(b => world.BuildingList[b].Names.Local()));
                return Loc.F("{0}, 질서가 {1}로 향한다: {2}\n", world.RegionData(row).Names.Local(), Math.Clamp(o.Total, 0, 100), string.Join(", ", parts))
                    + Loc.F("건물: {0}, 성장 +{1}/일, 장정 {2} (+{3}/일), 성벽 {4}\n", buildings, world.GrowthPerDay(row), world.Regions[row].Recruits, world.RecruitsPerDay(row), world.WallsOf(row))
                    + (realm.Focus >= 0 ? Loc.F("방침 {0}: {1}", world.FocusList[realm.Focus].Names.Local(), Effects(world.FocusList[realm.Focus].Effects)) : Loc.T("방침 없음 (F로 정하기)"))
                    + (world.FocusWait(row) > 0 ? Loc.F(", {0}일 뒤 바꿀 수 있음, ", world.FocusWait(row)) : ", ")
                    + Loc.F("군대 {0}/{1}, 이 고을에서 일으키면 은 {2}, 병사 녹봉 하루 {3}", world.FieldArmiesOf(f), world.ArmyCapOf(f), world.RaisePrice(f, row), world.WagesOf(f))
                    + "\n" + PeopleLine(world, f, row)
                    + (realm.Order < CampaignWorld.RebelOrder ? Loc.T("\n질서가 무너지면 반란이 일어나고, 더 떨어지면 옛 주인에게 돌아설 수 있다.") : string.Empty);
            }

            case Page.Works:
            {
                BuildingDef def = world.BuildingList[row];
                var needs = new List<string>();
                if (def.Doctrine is { } d)
                {
                    needs.Add(Loc.T("교리 ") + world.DoctrineList[world.DoctrineIndexOf(d)].Names.Local());
                }

                if (def.Upgrades is { } u)
                {
                    needs.Add(world.BuildingList[world.BuildingIndexOf(u)].Names.Local() + Loc.T("을(를) 고쳐 짓는다"));
                }

                if (def.Good is { } g)
                {
                    needs.Add(Loc.T("산물 ") + (world.GoodsList.FirstOrDefault(x => x.Id == g)?.Names.Local() ?? g.Name));
                }

                if (def.Terrain.Count > 0)
                {
                    needs.Add(Loc.T("지형 ") + string.Join("/", def.Terrain.Select(TerrainName)));
                }

                if (def.Development > 0)
                {
                    needs.Add(Loc.F("개발 {0}", def.Development));
                }

                if (def.Seat)
                {
                    needs.Add(Loc.T("도읍"));
                }

                return Loc.F("{0}: {1}\n효과 {2}{3}", def.Names.Local(), def.Description?.Local(), Effects(def.Effects), (needs.Count > 0 ? Loc.T(", 조건: ") + string.Join(", ", needs) : string.Empty))
                    + (def.Wonder ? Loc.T("\n천추의 대업: 세우고 지켜 내면 천추 승리. 세상에 하나뿐이다.") : string.Empty);
            }

            case Page.Doctrines:
            {
                DoctrineDef def = world.DoctrineList[row];
                return Loc.F("{0} ({1} {2}단): {3}\n효과 {4}", def.Names.Local(), BranchName(def.Branch), def.Tier, def.Description?.Local(), Effects(def.Effects))
                    + (def.Requires.Count > 0 ? Loc.T(", 선행 ") + string.Join(", ", def.Requires.Select(r => world.DoctrineList[world.DoctrineIndexOf(r)].Names.Local())) : string.Empty)
                    + Opens(world, def.Id);
            }

            case Page.Edicts:
            {
                EdictDef def = world.EdictList[row];
                return Loc.F("{0}: {1}\n효과 {2}, 하루 은 {3}, 거두면 {4}일 뒤에 다시", def.Names.Local(), def.Description?.Local(), Effects(def.Effects), def.Upkeep, def.Cooldown)
                    + (def.Doctrine is { } d ? Loc.F(", 교리 {0} 필요", world.DoctrineList[world.DoctrineIndexOf(d)].Names.Local()) : string.Empty);
            }

            case Page.Affairs:
            {
                PendingAffair? affair = world.PendingAffairs.FirstOrDefault(a => a.Id == row);
                if (affair is null || PickedAffair() is not { } shown || !shown.Matches(_run!.RecommendedAffair(affair)))
                    return string.Empty;

                AffairDef def = world.AffairList[affair.Affair];
                var text = new StringBuilder($"{def.Names.Local()} ({_run!.RegionName(affair.Region)}): {def.Description.Local()}");
                for (int o = 0; o < def.Options.Count; o++)
                {
                    text.Append($"\n{o + 1}. {def.Options[o].Names.Local()} — {AffairText(world, def.Options[o].Effect)}");
                }

                return text.ToString();
            }

            default:
            {
                FactionRealm realm = world.RealmOfFaction(row);
                return Loc.F("{0}: 고을 {1}, 번영 {2}, 평균 질서 {3}, 교리 {4}, 칙령 {5}, {6}, 하루 수입 {7}, 유지 {8}, 녹봉 {9}", _run!.FactionName(row), world.RegionsHeld(row), world.ProsperityOf(row), world.AverageOrder(row), realm.Doctrines.Count, realm.Edicts.Count, CampaignRun.TaxName(realm.Tax), realm.LastIncome, realm.LastUpkeep, realm.LastWages);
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
        opens.AddRange(world.BuildingList.Where(b => b.Doctrine == doctrine).Select(b => b.Names.Local()));
        opens.AddRange(world.EdictList.Where(e => e.Doctrine == doctrine).Select(e => e.Names.Local()));
        return opens.Count > 0 ? Loc.T("\n여는 것: ") + string.Join(", ", opens) : string.Empty;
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
            header.Position = new Vector2(x, HeaderHeight - RowHeight - 3);
            header.Size = new Vector2(width, RowHeight);
            header.Text = used ? columns[c].Title : string.Empty;
            for (int r = 0; r < VisibleRows; r++)
            {
                Label cell = _cells[c * stride + 1 + r];
                int i = _scroll + r;
                cell.Visible = used && i < last;
                cell.Position = new Vector2(x, HeaderHeight + r * RowHeight - 1);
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

        _highlight!.Visible = _selected >= 0 && _selected < _rows.Count;
        _highlight.Position = new Vector2(6, HeaderHeight + (_selected - _scroll) * RowHeight - 2);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } menuClick)
        {
            // A right click picks the row and opens its actions beside the pointer.
            _GuiInput(new InputEventMouseButton { Pressed = true, ButtonIndex = MouseButton.Left, Position = menuClick.Position });
            PanelChrome.QuickMenu(this, _actions, menuClick.Position);
            AcceptEvent();
            return;
        }

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            int row = (int)((click.Position.Y - HeaderHeight) / RowHeight) + _scroll;
            if (click.Position.Y >= HeaderHeight && click.Position.Y < HeaderHeight + VisibleRows * RowHeight && row >= 0 && row < _rows.Count)
            {
                if (row == _selected && click.DoubleClick)
                {
                    // A double click does what Enter does on the row.
                    HotkeyButtons.Send(Key.Enter);
                }

                _selected = row;
                GameAudio.Play("tick_001", -12f, 60);
                Refresh();
            }

            AcceptEvent();
        }
        else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            int step = wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1;
            _selected = Math.Clamp(_selected + step, 0, Math.Max(0, _rows.Count - 1));
            Refresh();
            AcceptEvent();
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
            var box = _tabs.GetChild<PanelContainer>(i);
            bool on = i == (int)_page;
            box.AddThemeStyleboxOverride("panel", UiKit.Box(on ? "tab_active" : "tab", 1));
            box.GetChild<Label>(0).AddThemeColorOverride("font_color", on ? UiPalette.OnGold : UiPalette.Muted);
        }
    }

    // ---------------------------------------------------------------- words

    private static string BranchName(DoctrineBranch branch) => branch switch
    {
        DoctrineBranch.Statecraft => Loc.T("치국"),
        DoctrineBranch.Economy => Loc.T("경제"),
        DoctrineBranch.War => Loc.T("군사"),
        _ => Loc.T("학문"),
    };

    public static string TerrainName(Terrain terrain) => terrain switch
    {
        Terrain.Plain => Loc.T("평야"),
        Terrain.River => Loc.T("강가"),
        Terrain.Coast => Loc.T("해안"),
        Terrain.Forest => Loc.T("숲"),
        Terrain.Hills => Loc.T("구릉"),
        Terrain.Mountain => Loc.T("산"),
        Terrain.Steppe => Loc.T("초원"),
        Terrain.Desert => Loc.T("사막"),
        _ => Loc.T("밀림"),
    };

    public static string Effects(IReadOnlyList<RealmModifier> effects) =>
        effects.Count == 0 ? "-" : string.Join(" ", effects.Select(Effect));

    private static string Effect(RealmModifier m)
    {
        string v = (m.Value > 0 ? "+" : string.Empty) + m.Value;
        string text = m.Stat switch
        {
            RealmStat.Income => Loc.F("수입{0}%", v),
            RealmStat.Silver => Loc.F("은{0}/일", v),
            RealmStat.Order => Loc.F("질서{0}", v),
            RealmStat.Growth => Loc.F("성장{0}", v),
            RealmStat.Learning => Loc.F("학문{0}", v),
            RealmStat.Recruits => Loc.F("징집{0}%", v),
            RealmStat.Food => Loc.F("곳간{0}%", v),
            RealmStat.Walls => Loc.F("성벽{0}", v),
            RealmStat.EdictSlots => Loc.F("칙령자리{0}", v),
            RealmStat.Slots => Loc.F("건물자리{0}", v),
            RealmStat.Rest => Loc.F("휴식사기{0}", v),
            RealmStat.BuildCost => Loc.F("공사비-{0}%", m.Value),
            RealmStat.Authority => Loc.F("권위{0}/일", v),
            RealmStat.Council => Loc.F("대신 역량{0}%", v),
            RealmStat.Reform => Loc.F("개혁 속도{0}%", v),
            RealmStat.ForeignOrder => Loc.F("이속 질서{0}", v),
            RealmStat.Sprawl => Loc.F("영토 한도{0}", v),
            RealmStat.Commerce => Loc.F("고을 교역{0}%", v),
            RealmStat.Hoarding => Loc.F("곡식 매점{0}%", v),
            RealmStat.Conversion => Loc.F("포교{0}/일", v),
            RealmStat.Piety => Loc.F("신앙심{0}/열흘", v),
            RealmStat.Tolerance => Loc.F("관용{0}%", v),
            RealmStat.Acceptance => Loc.F("융화{0}%", v),
            _ => m.Stat.ToString(),
        };
        return text + (m.Terrain is { } t ? $"({TerrainName(t)})" : string.Empty) + (m.Seat ? Loc.T("(도읍)") : string.Empty);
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
            Add(Loc.T("질서"), x.Order);
            Add(Loc.T("온 나라 질서"), x.RealmOrder);
            Add(Loc.C("col", "개발"), x.Development);
            Add(Loc.C("col", "학문"), x.Learning);
            Add(Loc.T("장정"), x.Recruits);
            Add(Loc.T("곡식"), x.Food);
            Add(Loc.T("명망"), x.Prestige);
            Add(Loc.T("전쟁 피로"), x.Weariness);
            Add(Loc.T("권위"), x.Authority);
            Add(Loc.T("신앙심"), x.Piety);
            foreach (BlocShift shift in x.Blocs)
            {
                int bloc = world.BlocIndexOf(shift.Bloc);
                Add(bloc >= 0 ? world.BlocList[bloc].Names.Local() : shift.Bloc.Value, shift.Value);
            }
            if (x.Rebels)
            {
                parts.Add(Loc.T("반란이 일어난다"));
            }

            if (x.Building is { } b && world.BuildingIndexOf(b) is int i and >= 0)
            {
                parts.Add(world.BuildingList[i].Names.Local() + Loc.T(" 세움"));
            }

            if (x.Modifiers.Count > 0)
            {
                parts.Add(Loc.F("{0}일간 {1}", x.Days, Effects(x.Modifiers)));
            }

            return parts.Count == 0 ? Loc.T("아무 일 없음") : string.Join(", ", parts);
        }

        return e.Otherwise is null ? Plain(e) : Loc.F("{0}%: {1} / 아니면: {2}", e.Chance, Plain(e), Plain(e.Otherwise));
    }

    private static string CheckText(CampaignWorld world, int f, int region, int b, BuildCheck check)
    {
        BuildingDef def = world.BuildingList[b];
        return check switch
        {
            BuildCheck.Ok => Loc.T("지을 수 있음"),
            BuildCheck.NotHeld => Loc.T("우리 땅이 아니다"),
            BuildCheck.Busy => Loc.T("다른 공사 중"),
            BuildCheck.Standing => Loc.T("이미 있다"),
            BuildCheck.Culture => Loc.T("다른 문화의 것"),
            BuildCheck.Doctrine => Loc.T("교리: ") + world.DoctrineList[world.DoctrineIndexOf(def.Doctrine!.Value)].Names.Local(),
            BuildCheck.Seat => Loc.T("도읍에만"),
            BuildCheck.Terrain => Loc.T("지형이 맞지 않음"),
            BuildCheck.Good => Loc.T("산물: ") + (world.GoodsList.FirstOrDefault(x => x.Id == def.Good)?.Names.Local() ?? "?"),
            BuildCheck.Development => Loc.F("개발 {0} 필요", def.Development),
            BuildCheck.Upgrade => world.BuildingList[world.BuildingIndexOf(def.Upgrades!.Value)].Names.Local() + Loc.T(" 먼저"),
            BuildCheck.Wonder => Loc.T("세상에 이미 섰다"),
            BuildCheck.NoSlot => Loc.T("자리 없음"),
            BuildCheck.Silver => Loc.T("은 부족"),
            _ => "-",
        };
    }

    private static string EdictState(CampaignWorld world, int f, int e)
    {
        EdictDef def = world.EdictList[e];
        FactionRealm realm = world.RealmOfFaction(f);
        if (def.Doctrine is { } d && !realm.Known[world.DoctrineIndexOf(d)])
        {
            return Loc.T("교리: ") + world.DoctrineList[world.DoctrineIndexOf(d)].Names.Local();
        }

        if (world.Day < realm.EdictReadyDay[e])
        {
            return Loc.F("{0}일 뒤", realm.EdictReadyDay[e] - world.Day);
        }

        if (realm.Edicts.Count >= world.EdictSlotsOf(f))
        {
            return Loc.T("자리 없음");
        }

        return world.Factions[f].Silver < def.Upkeep * 10 ? Loc.T("은 부족") : Loc.T("펼 수 있음");
    }
}
