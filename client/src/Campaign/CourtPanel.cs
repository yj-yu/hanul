using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The court screen of the campaign map: the player's people on one page, drifters within reach on another, the
/// prisoners they hold on a third and the mercenary bands the selected army can hire on a fourth, with the keys that
/// hire, appoint, wed, tutor, free, execute, engage or dismiss them.
/// Pure presentation: every action becomes a command through <see cref="CampaignRun"/>.
/// </summary>
public partial class CourtPanel : Panel
{
    private const int PanelWidth = 612;
    private const int PanelHeight = 318;
    private const int HeaderHeight = 38;
    private const int RowHeight = 11;
    private const int VisibleRows = 15;
    private const int PortraitSize = 64;
    private const int SpriteSize = 48;

    // English words run longer than the Korean, so English play gets its own column stops where they would clip.
    private static (string Title, int X)[] CourtColumns => Loc.IsEnglish
        ? new[] { (Loc.T("이름"), 10), (Loc.T("나이"), 94), (Loc.T("직책"), 114), (Loc.T("능력"), 164), (Loc.T("충성"), 300), (Loc.T("명성"), 330), (Loc.T("성격"), 358), (Loc.T("자리"), 446) }
        : new[] { (Loc.T("이름"), 10), (Loc.T("나이"), 104), (Loc.T("직책"), 128), (Loc.T("능력"), 162), (Loc.T("충성"), 300), (Loc.T("명성"), 330), (Loc.T("성격"), 360), (Loc.T("자리"), 420) };

    private static (string Title, int X)[] DrifterColumns => new[]
    {
        (Loc.T("이름"), 10), (Loc.T("나이"), 104), (Loc.T("성별"), 128), (Loc.T("능력"), 162), (Loc.T("성격"), 300), (Loc.T("자리"), 360), (Loc.T("값"), 470), (Loc.T("가망"), 510),
    };

    private static (string Title, int X)[] RoadColumns => new[]
    {
        (Loc.T("이름"), 10), (Loc.T("나이"), 104), (Loc.T("성별"), 128), (Loc.T("능력"), 162), (Loc.T("성격"), 300), (Loc.T("자리"), 360), (Loc.T("사이"), 470), (Loc.T("청혼/길벗"), 510),
    };

    private static (string Title, int X)[] PrisonerColumns => new[]
    {
        (Loc.T("이름"), 10), (Loc.T("나이"), 104), (Loc.T("세력"), 128), (Loc.T("능력"), 190), (Loc.T("충성"), 330), (Loc.T("성격"), 360), (Loc.T("잡힌 지"), 420), (Loc.T("가망"), 510),
    };

    private static (string Title, int X)[] BandColumns => new[]
    {
        (Loc.T("겨레"), 10), (Loc.T("용병단"), 70), (Loc.T("규모"), 200), (Loc.T("특성"), 240), (Loc.T("평판"), 300), (Loc.T("값"), 370), (Loc.T("상태"), 420),
    };

    private static (string Title, int X)[] HouseColumns => new[]
    {
        (Loc.T("가문"), 10), (Loc.T("격"), 100), (Loc.T("명망"), 172), (Loc.T("가주"), 215), (Loc.T("후계"), 318), (Loc.T("식구"), 420), (Loc.T("대"), 452), (Loc.T("본거지"), 484),
    };

    private static (string Title, int X)[] TreasuryColumns => new[]
    {
        (Loc.T("이름"), 22), (Loc.T("격"), 112), (Loc.T("종류"), 150), (Loc.T("효과"), 192), (Loc.T("주인"), 318), (Loc.T("내력"), 418), (Loc.T("가보"), 452), (Loc.T("있는 곳"), 506),
    };

    private static (string Title, int X)[] DiplomacyColumns => new[]
    {
        (Loc.T("세력"), 10), (Loc.T("관계"), 118), (Loc.T("우리 쪽 호감"), 168), (Loc.T("저쪽 호감"), 240), (Loc.T("휴전"), 304), (Loc.T("전력"), 352), (Loc.T("피로"), 404), (Loc.T("오간 제안"), 446),
    };

    private static (string Title, int X)[] MissionColumns => new[]
    {
        (Loc.T("임무"), 10), (Loc.T("목표"), 96), (Loc.T("보상 (은, 명망, 공적)"), 262), (Loc.T("기한"), 392), (Loc.T("맡은 이"), 436), (Loc.T("상태"), 548),
    };

    private readonly List<Character> _rows = new();
    private readonly List<Mission> _missions = new();
    private readonly List<BandRow> _bands = new();
    private readonly List<House> _houses = new();
    private readonly List<Item> _treasury = new();
    private readonly List<int> _courts = new();
    private LineEdit? _filter;
    private UnitSprites? _sprites;
    private TextureRect? _sprite;
    private int _spriteOf = -1;
    private readonly List<Label> _columns = new();

    // A small picture of each item in front of its name on the treasury page.
    private readonly List<TextureRect> _rowIcons = new();
    private CampaignRun? _run;
    private Page _page;
    private int _selected;
    private int _scroll;
    private int _portraitOf = -1;
    private Label? _title;
    private Label? _detail;
    private Label? _footer;
    private Label? _notice;
    private Panel? _highlight;
    private HBoxContainer? _tabs;
    private HFlowContainer? _actions;
    private string _actionsFor = string.Empty;
    private Control? _portrait;
    private Color _accent = Colors.White;
    private int _noticeFrames;
    private Tween? _tween;

    /// <summary>Which list the panel shows.</summary>
    public enum Page
    {
        Court,
        Drifters,
        Prisoners,
        Mercenaries,
        House,
        Treasury,
        Diplomacy,
        Missions,
        Intrigue,
    }

    /// <summary>The army whose bands the mercenary page shows; the scene sets it to the selected army each frame.</summary>
    public int ArmyId { get; set; } = -1;

    /// <summary>The person under the cursor, if any.</summary>
    public Character? Selected => _selected >= 0 && _selected < _rows.Count ? _rows[_selected] : null;

    public override void _Ready()
    {
        Position = new Vector2((640 - PanelWidth) / 2f, (360 - PanelHeight) / 2f - 10);
        Size = new Vector2(PanelWidth, PanelHeight);
        Widgets.Skin(this, "panel_title");
        Visible = false;

        // Zebra stripes under the rows and a dark band under the column titles: the table reads at a glance.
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

        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(PanelWidth - 18 - 9 * 38, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);

        _tabs = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _tabs.AddThemeConstantOverride("separation", 2);
        AddChild(_tabs);
        foreach (string name in new[] { Loc.C("tab", "궁정"), Loc.C("tab", "유랑객"), Loc.C("tab", "포로"), Loc.C("tab", "용병"), Loc.C("tab", "가문"), Loc.C("tab", "보물고"), Loc.C("tab", "외교"), Loc.C("tab", "임무"), Loc.C("tab", "음모") })
        {
            var tab = new Label { Text = name, CustomMinimumSize = new Vector2(36, 12), HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            Widgets.Style(tab, TextStyle.Small);
            var box = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, TooltipText = name };
            box.AddThemeStyleboxOverride("panel", UiKit.Box("tab", 1));
            box.AddChild(tab);
            int index = _tabs.GetChildCount();
            box.GuiInput += input =>
            {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    TurnTo((Page)index);
                    box.AcceptEvent();
                }
            };
            _tabs.AddChild(box);
        }

        // Tabs take their natural width (English words run longer), and the title gets what is left.
        float tabsWidth = _tabs.GetCombinedMinimumSize().X;
        _tabs.Position = new Vector2(PanelWidth - 8 - tabsWidth, 5);
        _title.Size = new Vector2(Math.Max(60, PanelWidth - 26 - tabsWidth), 14);

        _detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(10 + PortraitSize + 12, HeaderHeight + VisibleRows * RowHeight + 8), new Vector2(PanelWidth - PortraitSize - 32, 74));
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
            Refresh();
        });
        AddChild(_filter);
        PanelChrome.MakeDraggable(this, "court");

        AddChild(PanelChrome.CloseButton(PanelWidth, "C / Esc", () =>
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
        }));

        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(PanelWidth - 330, HeaderHeight + VisibleRows * RowHeight + 6), new Vector2(320, 12), UiPalette.Gold, HorizontalAlignment.Right);
        AddChild(_notice);
        BuildCompanyBudget();
    }

    /// <summary>Lights the tab of the page on show; the rest stay ink.</summary>
    private void PaintTabs()
    {
        if (_tabs is null)
        {
            return;
        }

        // Tab order follows the Tab key: court, drifters, prisoners, mercenaries, house, treasury, diplomacy, missions.
        int active = (int)_page;
        for (int i = 0; i < _tabs.GetChildCount(); i++)
        {
            var box = _tabs.GetChild<PanelContainer>(i);
            bool on = i == active;
            box.AddThemeStyleboxOverride("panel", UiKit.Box(on ? "tab_active" : "tab", 1));
            Label label = box.GetChild<Label>(0);
            label.AddThemeColorOverride("font_color", on ? UiPalette.OnGold : UiPalette.CreamLo);
            label.AddThemeColorOverride("font_shadow_color", on ? Colors.Transparent : new Color(0f, 0f, 0f, 0.4f));
        }
    }

    /// <summary>Shows the panel for the run's player faction.</summary>
    public void Open(CampaignRun run, Color accent, int? missionBoard = null, int? missionId = null)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        _missionBoard = missionBoard;
        _missionId = missionId;
        _accent = accent;
        bool wasOpen = Visible && _tween is null;
        Visible = true;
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

    /// <summary>Fades the panel out and hides it.</summary>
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

    /// <summary>Turns to the page named "court", "drifters" or "prisoners".</summary>
    /// <summary>Screenshot tooling: the page name may end in ":row" to pick a row.</summary>
    public void Show(string page)
    {
        int row = 0;
        if (page.IndexOf(':') is var colon and > 0)
        {
            row = int.Parse(page[(colon + 1)..], System.Globalization.CultureInfo.InvariantCulture);
            page = page[..colon];
        }

        ShowPage(page);
        Move(row);
    }

    private void ShowPage(string page)
    {
        _page = page switch { "drifters" => Page.Drifters, "prisoners" => Page.Prisoners, "mercenaries" => Page.Mercenaries, "house" => Page.House, "treasury" => Page.Treasury, "diplomacy" => Page.Diplomacy, "missions" => Page.Missions, "intrigue" => Page.Intrigue, _ => Page.Court };
        _selected = 0;
        _scroll = 0;
        Refresh();
    }

    /// <summary>Rebuilds the lists from the world; cheap enough to run every frame while open.</summary>
    public void Refresh()
    {
        if (!Visible || _run is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        int f = _run.ViewFaction;
        if (f < 0 && _page != Page.Missions)
        {
            // A hero on the road has no court to look at: only the people standing where they stand, and the board of the land they stand in.
            _page = Page.Drifters;
        }

        Character? keep = Selected;
        _rows.Clear();
        switch (_page)
        {
            case Page.Court:
                foreach (Character person in world.People)
                {
                    if (person.IsAlive && person.Faction == f)
                    {
                        _rows.Add(person);
                    }
                }

                _rows.Sort((a, b) => Rank(a.Post) != Rank(b.Post) ? Rank(a.Post).CompareTo(Rank(b.Post)) : a.Id.CompareTo(b.Id));
                break;
            case Page.Drifters when f < 0:
                CollectRoad(world);
                break;
            case Page.Drifters:
                foreach (Character person in world.People)
                {
                    if (person.IsAlive && person.Post == CharacterPost.Drifter && person.Region >= 0
                        && (world.Regions[person.Region].Owner == f || world.FactionArmyAt(person.Region, f)))
                    {
                        _rows.Add(person);
                    }
                }

                _rows.Sort((a, b) => b.AbilitySum != a.AbilitySum ? b.AbilitySum.CompareTo(a.AbilitySum) : a.Id.CompareTo(b.Id));
                break;
            case Page.Mercenaries:
                CollectBands(world, f);
                break;
            case Page.House:
                CollectHouses(world, f);
                break;
            case Page.Treasury:
                CollectTreasury(world, f);
                break;
            case Page.Diplomacy:
                CollectCourts(world, f);
                break;
            case Page.Missions:
                CollectMissions(world, Board(world, f));
                break;
            case Page.Intrigue:
                CollectIntrigue(world, f);
                break;
            default:
                foreach (Character person in world.People)
                {
                    if (person.IsAlive && person.Post == CharacterPost.Prisoner && person.HeldBy == f)
                    {
                        _rows.Add(person);
                    }
                }

                break;
        }

        DropUnmatched(world, f);
        int count = RowCount;
        if (_page is Page.Mercenaries or Page.House or Page.Treasury or Page.Diplomacy or Page.Missions or Page.Intrigue)
        {
            _selected = Math.Min(_selected, Math.Max(0, count - 1));
        }
        else if (keep is not null)
        {
            int index = _rows.IndexOf(keep);
            _selected = index >= 0 ? index : Math.Min(_selected, Math.Max(0, _rows.Count - 1));
        }
        else
        {
            _selected = Math.Min(_selected, Math.Max(0, _rows.Count - 1));
        }

        if (_selected < _scroll)
        {
            _scroll = _selected;
        }
        else if (_selected >= _scroll + VisibleRows)
        {
            _scroll = _selected - VisibleRows + 1;
        }

        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, count - VisibleRows));

        Character? ruler = world.RulerOf(f);
        string page = _page switch { Page.Court => Loc.T("궁정"), Page.Drifters => Loc.T("유랑객"), Page.Prisoners => Loc.C("page", "포로"), Page.House => Loc.T("가문"), Page.Treasury => Loc.T("보물고"), Page.Diplomacy => Loc.T("외교"), Page.Missions => Loc.T("임무"), _ => Loc.T("용병") };
        Faction? faction = f >= 0 ? world.Factions[f] : null;
        Character? hero = _run.Hero;
        PaintCompanyBudget(world, _page == Page.Drifters && faction is null ? hero : null);
        int roadTitleWidth = _companyBudget.Companions > 0 ? 326 : PanelWidth - 20;
        _title!.Size = new Vector2(faction is null ? roadTitleWidth : PanelWidth - 18 - 9 * 38, 14);
        _title.Text = faction is null ? (_page == Page.Missions ? RoadBoardTitle(world) : RoadTitle(world, hero)) : _page switch
        {
            Page.Intrigue => IntrigueTitle(world, f),
            Page.Court or Page.House when world.RegencyOf(f) is { } regency =>
                Loc.F("섭정 {0}, 왕위 계승 예정 {1}", ruler?.Shown() ?? Loc.T("공석"), _run.PersonName(regency.Heir)),
            Page.Missions when _missionBoard.HasValue => RoadBoardTitle(world),
            Page.Missions => Loc.F("{0} 임무, 열림 {1}, 진행 {2}, {3}", _run.FactionName(f), _missions.Count(m => m.State == MissionState.Open), _missions.Count(m => m.State == MissionState.Taken), ServiceLine(world, f)),
            Page.Mercenaries => Loc.F("{0} 용병, {1}, 은 {2}", _run.FactionName(f), (ArmyOf(world, f) is { } shown ? _run.ArmyName(shown.Id) + ", " + _run.RegionName(shown.Node) : Loc.T("부대를 고르지 않음")), faction.Silver),
            Page.House => Loc.F("{0} 가문, 계승법 {1}, {2}가문, 은 {3}", _run.FactionName(f), PeopleText.LawName(world.SuccessionLawOf(f)), _houses.Count, faction.Silver),
            Page.Treasury => Loc.F("{0} 보물고, {1}점, 은 {2}", _run.FactionName(f), _treasury.Count, faction.Silver),
            Page.Diplomacy => Loc.F("{0} 외교, 전쟁 {1}, 동맹 {2}, 피로 {3}, 은 {4}", _run.FactionName(f), _courts.Count(g => world.AtWar(f, g)), _courts.Count(g => world.Allied(f, g)), world.WearinessOf(f), faction.Silver),
            _ => Loc.F("{0} {1}, 군주 {2}, 은 {3}, {4}명", _run.FactionName(f), page, (ruler is null ? Loc.T("공석") : ruler.Shown()), faction.Silver, _rows.Count),
        };
        _tabs!.Visible = f >= 0;
        LayColumns(world, f);
        int detailX = 10 + PortraitSize + 12 + (_page == Page.Mercenaries ? SpriteSize + 8 : 0);
        _detail!.Position = new Vector2(detailX, _detail.Position.Y);
        _detail.Size = new Vector2(PanelWidth - detailX - 12, _detail.Size.Y);
        _highlight!.Visible = count > 0;
        _highlight.Position = new Vector2(6, HeaderHeight + (_selected - _scroll) * RowHeight - 2);
        PaintTabs();
        Describe(world, f);
        _footer!.Text = _page switch
        {
            Page.Court when _run.HeroMode && !_run.RulesCourt => Loc.T("↑↓ 고르기  /  W 청혼 (Shift+W: 은 100 선물)  /  궁정을 움직이는 일은 군주의 것, 임무는 임무 쪽(Tab)  /  C/Esc 닫기"),
            Page.Court => Loc.T("↑↓ 고르기  /  G 선택 부대의 장수로  /  T 마우스 아래 지역의 총독으로  /  F 마우스 아래 지역을 봉토로  /  V 신하로 물리기  /  W 군주와 혼인  /  N 후계 지명  /  I 선물  /  1~5 아이 교육  /  Q 혼처 견주기  /  Tab 다음 쪽  /  C/Esc 닫기"),
            Page.Treasury => Loc.T("E 고른 물건 착용/해제  /  선물은 궁정 쪽에서 사람을 고르고 I  /  이긴 장수가 전리품을 얻고, 금고는 성을 빼앗은 군주가 열며, 가보는 가주에게 이어진다  /  Tab 다음 쪽  /  C/Esc 닫기"),
            Page.House => Loc.T("가문은 식구의 승리, 자리, 혼인으로 명망을 쌓는다  /  궁정 쪽에서 N 으로 후계를 세우고, 다른 궁정과 혼인하면 두 해 휴전  /  ↑↓ 고르기  /  Tab 다음 쪽  /  C/Esc 닫기"),
            Page.Drifters when f < 0 => Loc.T("↑↓ 고르기  /  E 길벗 삼기(거절하면 열흘)  /  X 길벗 보내기  /  S 의형제 맺기(정 60 넘는 길벗)  /  N 뒤를 맡기기(혈족이나 길벗; 내가 쓰러지면 이야기를 잇는다)  /  W 청혼 (Shift+W: 은 100 선물)  /  1~4 길 위의 사건에 답  /  C/Esc 닫기"),
            Page.Drifters when _run.HeroMode && !_run.RulesCourt => Loc.T("↑↓ 고르기  /  E 길벗 삼기  /  X 길벗 보내기  /  S 의형제 맺기  /  N 뒤를 맡기기  /  W 청혼 (Shift+W: 은 100 선물)  /  1~4 사건에 답  /  등용은 군주의 일  /  Tab 다음 쪽  /  C/Esc 닫기"),
            Page.Drifters => Loc.T("↑↓ 고르기  /  E 등용(은을 치르고 설득; 거절하면 열흘을 기다린다)  /  Tab 다음 쪽  /  C/Esc 닫기"),
            Page.Prisoners => Loc.T("↑↓ 고르기  /  L 풀어주기  /  K 회유해 등용  /  R 몸값 요구  /  X 처형  /  Tab 다음 쪽  /  C/Esc 닫기"),
            Page.Diplomacy => Loc.T("D 선전포고  /  P 화친 제의 (Shift: 은 200 얹어서)  /  R 조공 요구  /  L 할양 요구  /  A 동맹 제의  /  B 동맹 파기  /  G 은 100 선물  /  Y/N 받은 제안에 답하기  /  전쟁은 휴전이 막고, 공격받은 쪽의 동맹이 참전한다  /  Tab 다음 쪽"),
            Page.Intrigue => Loc.T("표적(궁정 쪽에서 고른 이)에게 M 암살  /  U 유혹  /  H 회유  /  마우스 아래 땅에 F 명분 날조  /  K 첩보망  /  Z 표적을 첩보 담당으로  /  1~4 사건 답  /  Y/N 파벌  /  R 폭로  /  L/S/J 약점  /  P 명분 전쟁  /  Shift+1~5 유산  /  Tab"),
            Page.Missions when f < 0 => Loc.T("E 맡기  /  X 포기  /  심부름은 다른 곳에서 떠나 그 땅에 닿으면, 호위는 사람을 거느리고 닿으면, 천거는 그 사람을 길벗으로 삼아 궁정의 세자리까지 데려가면 완수  /  홀몸이면 지도 우클릭으로 이웃 고을로 간다  /  Tab 곁의 사람  /  C/Esc 닫기"),
            Page.Missions => _run.RulesCourt
                ? Loc.T("E 지도에서 고른 부대의 장수에게 맡기기  /  X 거두기  /  조정은 매일 도적 토벌, 침입자 축출, 공략을 내걸고, 해낸 이에게 은, 명망, 공적을 준다  /  공적이 쌓이면 격이 오르고(궁정 쪽 F) 봉토를 내릴 수 있다  /  Tab 다음 쪽")
                : Loc.T("E 맡기  /  X 포기  /  부대를 이끌고 이 궁정을 섬기거나 의뢰를 받은 몸이어야 한다  /  도적 토벌은 그 도적떼를 흩으면, 축출은 침입자가 없는 그 땅에 서 있으면, 공략은 그 땅이 떨어질 때 서 있으면 완수  /  공적이 쌓이면 격이 오르고 봉토를 받는다  /  Tab 다음 쪽"),
            _ => Loc.T("지도에서 내 부대를 고르면 그 땅에 사는 겨레의 용병단이 보인다  /  ↑↓ 고르기  /  E 고용  /  D 해산  /  Tab 다음 쪽  /  C/Esc 닫기"),
        };

        if (_footer.Text != _actionsFor)
        {
            _actionsFor = _footer.Text;
            PanelChrome.FillActions(_actions!, _footer.Text, "Tab", "C/Esc");
        }

        if (_noticeFrames > 0 && --_noticeFrames == 0)
        {
            _notice!.Text = string.Empty;
        }
    }

    /// <summary>Handles a key while the panel is open; returns false for keys the map should still see.</summary>
    public bool HandleKey(InputEventKey key, int selectedArmy, int hoverRegion)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_run is null)
        {
            return false;
        }

        if (PanelChrome.FocusFilter(key, _filter))
        {
            return true;
        }

        CampaignWorld world = _run.World;
        int f = _run.ViewFaction;
        Character? person = Selected;
        switch (key.Keycode)
        {
            case Key.C:
            case Key.Escape:
                Close();
                GameAudio.Play("bookClose", -8f, 100);
                return true;
            case Key.Tab:
                if (f < 0)
                {
                    // On the road there are two pages: the people standing here, and the board of the land they stand in.
                    _page = _page == Page.Missions ? Page.Drifters : Page.Missions;
                    _selected = 0;
                    _scroll = 0;
                    GameAudio.PlayOneOf("bookFlip", 3, -10f, 100);
                    Refresh();
                    return true;
                }

                _page = (Page)(((int)_page + 1) % 9);
                _selected = 0;
                _scroll = 0;
                GameAudio.PlayOneOf("bookFlip", 3, -10f, 100);
                Refresh();
                return true;
            case Key.Up:
                Move(-1);
                return true;
            case Key.Down:
                Move(1);
                return true;
            case Key.Pageup:
                Move(-VisibleRows);
                return true;
            case Key.Pagedown:
                Move(VisibleRows);
                return true;
            case Key.Q:
                PinBlood(world);
                return true;
            default:
                break;
        }

        if (_page == Page.Missions)
        {
            return HandleMissionKey(key, world, Board(world, f), selectedArmy);
        }

        if (_page == Page.Intrigue)
        {
            return HandleIntrigueKey(key, world, f, hoverRegion);
        }

        if (_run.HeroMode && !_run.RulesCourt)
        {
            if (key.Keycode == Key.W && _page is Page.Drifters or Page.Court)
            {
                return ProposeAsHero(world, person, key.ShiftPressed ? 100 : 0);
            }

            if (_page == Page.Drifters && key.Keycode == Key.E)
            {
                return HireAsHero(world, person);
            }

            if (_page == Page.Drifters && key.Keycode == Key.X)
            {
                return DismissAsHero(world, person);
            }

            if (_page == Page.Drifters && key.Keycode == Key.S)
            {
                return SwearAsHero(world, person);
            }

            if (_page == Page.Drifters && key.Keycode == Key.N)
            {
                return NameSuccessorAsHero(world, person);
            }

            if (_page == Page.Drifters && key.Keycode is >= Key.Key1 and <= Key.Key4)
            {
                return AnswerRoadEvent(world, (int)(key.Keycode - Key.Key1));
            }

            if (key.Keycode is >= Key.A and <= Key.Z or >= Key.Key0 and <= Key.Key9)
            {
                Notice(f < 0 ? Loc.T("길 위에서는 E 길벗 삼기, X 보내기, S 의형제, N 뒤를 맡기기, W 청혼, 1~4 사건 답") : Loc.T("군주만이 궁정을 움직인다, 임무 쪽(Tab)에서 임무를 맡을 수 있다"));
                return true;
            }

            return false;
        }

        if (_page == Page.Mercenaries)
        {
            return HandleBandKey(key, world, f);
        }

        if (_page == Page.Treasury)
        {
            return HandleTreasuryKey(key, world, f);
        }

        if (_page == Page.Diplomacy)
        {
            return HandleDiplomacyKey(key, world, f);
        }

        if (person is null)
        {
            return key.Keycode is Key.E or Key.G or Key.T or Key.F or Key.V or Key.W or Key.L or Key.K or Key.X;
        }

        switch (_page)
        {
            case Page.Drifters when key.Keycode == Key.E:
                if (person.TravelTo >= 0)
                {
                    Notice(Loc.F("{0}, 도착하면 등용을 제안할 수 있다.", person.Shown()));
                }
                else if (world.Day - person.LastApproach < CampaignWorld.RefusalDays)
                {
                    Notice(Loc.F("{0} 아직 문을 닫고 있다 ({1}일)", PeopleText.Topic(person.Shown()), CampaignWorld.RefusalDays - (world.Day - person.LastApproach)));
                }
                else if (world.Factions[f].Silver < CampaignWorld.RecruitCost(person))
                {
                    Notice(Loc.F("은이 모자란다 (필요 {0})", CampaignWorld.RecruitCost(person)));
                }
                else
                {
                    _run.Recruit(person.Id);
                    Notice(Loc.F("{0}에게 사람을 보냈다", person.Shown()));
                    GameAudio.PlayInterface("click", 3, -8f);
                }

                return true;
            case Page.Court when key.Keycode == Key.G:
                if (selectedArmy < 0 || world.ArmyById(selectedArmy) is not { IsAlive: true } army || army.Faction != f)
                {
                    Notice(Loc.T("먼저 지도에서 내 부대를 고른다"));
                }
                else if (person.Post is CharacterPost.Ruler or CharacterPost.Child or CharacterPost.Prisoner)
                {
                    Notice(Loc.F("{0} 장수로 세울 수 없다", PeopleText.Topic(PeopleText.Post(person.Post))));
                }
                else
                {
                    _run.Appoint(person.Id, CharacterPost.General, army.Id);
                    Notice(Loc.F("{0} {1}의 장수로 (부대가 쉬고 있고 같은 땅이어야 한다)", PeopleText.Object(person.Shown()), _run.ArmyName(army.Id)));
                    GameAudio.Play("metalClick", -6f, 100);
                }

                return true;
            case Page.Court when key.Keycode == Key.F:
                switch (hoverRegion < 0 ? "region" : world.GrantObstacle(f, person, hoverRegion))
                {
                    case "region":
                        Notice(Loc.T("마우스를 내 지역 위에 두고 누른다"));
                        break;
                    case "seat":
                        Notice(Loc.T("도읍은 군주의 것이다"));
                        break;
                    case "held":
                        Notice(Loc.F("{0}에는 이미 봉토의 주인({1})이 있다", _run.RegionName(hoverRegion), world.FiefHolderOf(hoverRegion)?.Name));
                        break;
                    case "court":
                        Notice(Loc.F("{0} 봉토를 받을 수 없다", PeopleText.Topic(PeopleText.Post(person.Post))));
                        break;
                    case "rank":
                        Notice(Loc.F("격이 {0} 이상이어야 한다 (지금 {1}, 공적 {2}/{3})", _run.RankTitle(f, Character.FiefRank), _run.RankTitle(person), person.Merit, Character.RankMerit[Character.FiefRank]));
                        break;
                    case "own":
                        Notice(Loc.F("{0} 이미 {1}을 봉토로 쥐고 있다", PeopleText.Topic(person.Shown()), _run.RegionName(person.Fief)));
                        break;
                    default:
                        _run.GrantFief(person.Id, hoverRegion);
                        Notice(Loc.F("{0}에게 {1} 봉토로 내린다, 수입의 1/4이 그의 몫이 된다", person.Shown(), PeopleText.Object(_run.RegionName(hoverRegion))));
                        GameAudio.Play("bookOpen", -8f, 100);
                        break;
                }

                return true;
            case Page.Court when key.Keycode == Key.T:
                if (hoverRegion < 0 || world.Regions[hoverRegion].Owner != f)
                {
                    Notice(Loc.T("마우스를 내 지역 위에 두고 누른다"));
                }
                else if (person.Post is CharacterPost.Ruler or CharacterPost.Child or CharacterPost.Prisoner)
                {
                    Notice(Loc.F("{0} 총독으로 세울 수 없다", PeopleText.Topic(PeopleText.Post(person.Post))));
                }
                else
                {
                    _run.Appoint(person.Id, CharacterPost.Governor, hoverRegion);
                    ContentId land = world.RegionData(hoverRegion).Culture;
                    bool native = person.Culture == land && land != world.Factions[f].Culture && world.AcceptanceOf(f, land) < CampaignWorld.FullAcceptance;
                    Notice(Loc.F("{0} {1}의 총독으로", PeopleText.Object(person.Shown()), _run.RegionName(hoverRegion)) + (native ? Loc.T(", 이 땅 출신이라 융화가 빨라진다") : string.Empty));
                    GameAudio.Play("metalClick", -6f, 100);
                }

                return true;
            case Page.Court when key.Keycode == Key.V:
                if (person.Post is CharacterPost.General or CharacterPost.Governor)
                {
                    _run.Appoint(person.Id, CharacterPost.Courtier, -1);
                    Notice(Loc.F("{0} 자리에서 물렸다", PeopleText.Object(person.Shown())));
                }
                else
                {
                    Notice(Loc.T("장수나 총독만 물릴 수 있다"));
                }

                return true;
            case Page.Court when key.Keycode == Key.W:
                Character? ruler = world.RulerOf(f);
                if (ruler is null || ruler.Spouse >= 0)
                {
                    Notice(Loc.T("군주는 이미 배우자가 있다"));
                }
                else if (person.Id == ruler.Id || person.Sex == ruler.Sex || person.Spouse >= 0 || !person.IsAdultAt(world.Day, world.DaysPerYear))
                {
                    Notice(Loc.T("혼인할 수 없는 상대다"));
                }
                else
                {
                    _run.Propose(ruler.Id, person.Id);
                    Notice(Loc.F("{0} {1}에게 청혼했다", PeopleText.Subject(ruler.Shown()), person.Shown()));
                    GameAudio.Play("question_001", -8f, 100);
                }

                return true;
            case Page.Court when key.Keycode == Key.I:
            {
                Character? giver = world.RulerOf(f);
                Item? spare = giver is null ? null : SpareOf(world, giver, person);
                if (giver is null || person.Id == giver.Id)
                {
                    Notice(Loc.T("군주가 자기 물건을 신하에게 내린다"));
                }
                else if (person.Post is CharacterPost.Child or CharacterPost.Prisoner or CharacterPost.Drifter)
                {
                    Notice(Loc.T("아이, 포로, 유랑객에게는 선물을 내리지 않는다"));
                }
                else if (spare is null)
                {
                    Notice(Loc.T("군주에게 내어줄 남는 물건이 없다 (보물고 쪽에서 살핀다)"));
                }
                else
                {
                    _run.GiveItem(spare.Id, person.Id);
                    Notice(Loc.F("{0}에게 {1} 내린다, 충성과 정이 오른다", person.Shown(), PeopleText.Object(_run.ItemName(spare.Id))));
                    GameAudio.Play("bookOpen", -8f, 100);
                }

                return true;
            }

            case Page.Court when key.Keycode == Key.N:
                Character? lord = world.RulerOf(f);
                if (world.RegencyOf(f) is not null)
                {
                    Notice(Loc.T("섭정은 왕위 계승자를 바꿀 수 없다."));
                }
                else if (lord is null || person.Id == lord.Id)
                {
                    Notice(Loc.T("군주가 자기 핏줄이나 가문 사람을 후계로 세운다"));
                }
                else if (person.House != lord.House && person.Father != lord.Id && person.Mother != lord.Id)
                {
                    Notice(Loc.T("군주의 핏줄이거나 같은 가문이어야 후계가 된다"));
                }
                else if (person.Post == CharacterPost.Prisoner)
                {
                    Notice(Loc.T("포로는 후계가 될 수 없다"));
                }
                else
                {
                    _run.NameHeir(person.Id);
                    Notice(Loc.F("{0} 후계로 세운다, 계승법 {1}", PeopleText.Object(person.Shown()), PeopleText.LawName(world.SuccessionLawOf(f))));
                    GameAudio.Play("bookOpen", -8f, 100);
                }

                return true;
            case Page.Court when key.Keycode is >= Key.Key1 and <= Key.Key5:
                if (person.Post != CharacterPost.Child)
                {
                    Notice(Loc.T("아이만 가르칠 수 있다"));
                }
                else
                {
                    var focus = (Ability)(key.Keycode - Key.Key1);
                    _run.Educate(person.Id, focus);
                    Notice(Loc.F("{0}에게 {1} 가르친다", person.Shown(), PeopleText.Object(PeopleText.Ability(focus))));
                    GameAudio.Play("bookOpen", -8f, 100);
                }

                return true;
            case Page.Prisoners when key.Keycode == Key.L:
                _run.DecidePrisoner(person.Id, PrisonerFate.Release);
                Notice(Loc.F("{0} 풀어주었다", PeopleText.Object(person.Shown())));
                GameAudio.Play("metalLatch", -6f, 100);
                return true;
            case Page.Prisoners when key.Keycode == Key.K:
                if (world.Day - person.LastApproach < CampaignWorld.RefusalDays)
                {
                    Notice(Loc.F("{0} 아직 입을 열지 않는다 ({1}일)", PeopleText.Topic(person.Shown()), CampaignWorld.RefusalDays - (world.Day - person.LastApproach)));
                }
                else
                {
                    _run.DecidePrisoner(person.Id, PrisonerFate.Recruit);
                    Notice(Loc.F("{0} 회유했다", PeopleText.Object(person.Shown())));
                    GameAudio.PlayInterface("click", 3, -8f);
                }

                return true;
            case Page.Prisoners when key.Keycode == Key.R:
                if (person.Faction < 0 || person.Faction == f)
                {
                    Notice(Loc.T("몸값을 치를 궁정이 없다"));
                }
                else
                {
                    _run.DecidePrisoner(person.Id, PrisonerFate.Ransom);
                    Notice(Loc.F("{0}에 {1}의 몸값 은 {2}을 요구했다, 사흘 안에 답이 온다", _run.FactionName(person.Faction), person.Shown(), world.RansomPrice(person)));
                    GameAudio.PlayInterface("click", 3, -8f);
                }

                return true;
            case Page.Prisoners when key.Keycode == Key.X:
                _run.DecidePrisoner(person.Id, PrisonerFate.Execute);
                Notice(Loc.F("{0} 처형했다", PeopleText.Object(person.Shown())));
                GameAudio.Play("chop", -4f, 100);
                return true;
            default:
                return key.Keycode is Key.E or Key.G or Key.T or Key.F or Key.V or Key.W or Key.L or Key.K or Key.X
                    || key.Keycode is >= Key.Key1 and <= Key.Key5;
        }
    }

    /// <summary>Opens a page from a tab click, as the Tab key would.</summary>
    private void TurnTo(Page page)
    {
        if (_run is null || (_run.ViewFaction < 0 && page is not (Page.Drifters or Page.Missions)))
        {
            return;
        }

        _page = page;
        _selected = 0;
        _scroll = 0;
        GameAudio.PlayOneOf("bookFlip", 3, -10f, 100);
        Refresh();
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
            int rows = RowCount;
            if (click.Position.Y >= HeaderHeight && row >= 0 && row < rows)
            {
                _selected = row;
                GameAudio.Play("tick_001", -12f, 60);
                Refresh();
            }

            AcceptEvent();
        }
        else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp })
        {
            Move(-1);
            AcceptEvent();
        }
        else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown })
        {
            Move(1);
            AcceptEvent();
        }
    }

    /// <summary>Lines on the open page: people, bands or houses.</summary>
    private int RowCount => _page switch { Page.Mercenaries => _bands.Count, Page.House => _houses.Count, Page.Treasury => _treasury.Count, Page.Diplomacy => _courts.Count, Page.Missions => _missions.Count, Page.Intrigue => _intrigue.Count, _ => _rows.Count };

    private void Move(int delta)
    {
        int rows = RowCount;
        if (rows == 0)
        {
            return;
        }

        _selected = Math.Clamp(_selected + delta, 0, rows - 1);
        GameAudio.Play("tick_001", -12f, 60);
        Refresh();
    }

    private void Notice(string text)
    {
        _notice!.Text = text;
        _noticeFrames = 240;
    }

    /// <summary>One line of the mercenary page: an offer (Band >= 0) at the army's region or a band already serving (Squad >= 0).</summary>
    private readonly record struct BandRow(int People, int Band, int Squad);

    private Army? ArmyOf(CampaignWorld world, int f) =>
        ArmyId >= 0 && world.ArmyById(ArmyId) is { IsAlive: true } army && army.Faction == f ? army : null;

    private void CollectBands(CampaignWorld world, int f)
    {
        _bands.Clear();
        Army? army = ArmyOf(world, f);
        if (army is null)
        {
            return;
        }

        for (int s = 0; s < army.Squads.Count; s++)
        {
            if (army.Squads[s].Mercenary)
            {
                _bands.Add(new BandRow(army.Squads[s].People, -1, s));
            }
        }

        if (army.Node < 0)
        {
            return;
        }

        IReadOnlyList<int> peoples = world.RegionPeoples(army.Node);
        for (int p = 0; p < peoples.Count; p++)
        {
            int bands = world.FolkOf(peoples[p]).Bands.Count;
            for (int b = 0; b < bands; b++)
            {
                _bands.Add(new BandRow(peoples[p], b, -1));
            }
        }
    }

    private string[] BandCells(CampaignWorld world, int f, BandRow row)
    {
        Folk folk = world.FolkOf(row.People);
        int standing = world.Standing(f, row.People);
        string opinion = $"{PeopleText.Standing(CampaignWorld.BandOf(standing))} {standing:+0;-0;0}";
        if (row.Squad >= 0)
        {
            Army army = ArmyOf(world, f)!;
            ArmySquad squad = army.Squads[row.Squad];
            UnitType serving = _run!.Content.GetUnit(squad.Unit);
            return new[] { folk.Names.Local(), Trim(serving.Names.Local(), 12), $"{squad.Count}/{squad.Full}", PeopleText.UnitTrait(folk.Trait), opinion, "-", Loc.T("복무 중") };
        }

        MercenaryBand offer = folk.Bands[row.Band];
        UnitType unit = _run!.Content.GetUnit(offer.Unit);
        int price = world.BandPrice(f, row.People, row.Band);
        string? obstacle = world.HireObstacle(f, ArmyOf(world, f), row.People, row.Band);
        string state = obstacle switch
        {
            null => Loc.T("고용 가능"),
            "hostile" => Loc.T("거절한다"),
            "silver" => Loc.T("은 부족"),
            "full" => Loc.T("자리 없음"),
            "army" => Loc.T("부대가 쉬어야 한다"),
            _ => Loc.T("여기 없음"),
        };
        return new[] { folk.Names.Local(), Trim(unit.Names.Local(), 12), offer.Size.ToString(System.Globalization.CultureInfo.InvariantCulture), PeopleText.UnitTrait(folk.Trait), opinion, price < 0 ? "-" : price.ToString(System.Globalization.CultureInfo.InvariantCulture), state };
    }

    /// <summary>Houses with a living member in the court, the most renowned first.</summary>
    private void CollectHouses(CampaignWorld world, int f)
    {
        _houses.Clear();
        var present = new HashSet<int>();
        foreach (Character person in world.People)
        {
            if (person.IsAlive && person.Faction == f && person.House >= 0)
            {
                present.Add(person.House);
            }
        }

        foreach (House house in world.Houses)
        {
            if (present.Contains(house.Id))
            {
                _houses.Add(house);
            }
        }

        _houses.Sort((a, b) => b.Prestige != a.Prestige ? b.Prestige.CompareTo(a.Prestige) : a.Id.CompareTo(b.Id));
    }

    private string[] HouseCells(CampaignWorld world, House house)
    {
        Character? head = world.CharacterById(house.Head);
        Character? heir = world.CharacterById(house.Heir);
        return new[]
        {
            Trim(house.Shown(), 10), PeopleText.RankName(house.Rank), house.Prestige.ToString(System.Globalization.CultureInfo.InvariantCulture),
            head is null ? "—" : Trim(head.Shown(), 11), heir is null ? "—" : Trim(heir.Shown(), 11),
            world.LivingMembers(house).ToString(System.Globalization.CultureInfo.InvariantCulture),
            house.Generations.ToString(System.Globalization.CultureInfo.InvariantCulture),
            house.Seat >= 0 ? Trim(_run!.RegionName(house.Seat), 10) : "—",
        };
    }

    private void DescribeHouse(CampaignWorld world, int f)
    {
        if (_selected < 0 || _selected >= _houses.Count)
        {
            _detail!.Text = Loc.T("궁정에 가문이 없다.");
            RemovePortrait();
            return;
        }

        House house = _houses[_selected];
        int key = -3 - house.Id;
        if (_portraitOf != key || _portrait is null)
        {
            RemovePortrait();
            _portrait = PortraitArt.Framed(FaceArt.Of(_run!.World, house.Head) ?? (Texture2D?)PortraitArt.General(house.Culture, PortraitSize), PortraitSize, _accent, new Vector2(10, HeaderHeight + VisibleRows * RowHeight - 3));
            AddChild(_portrait);
            _portraitOf = key;
            // The house's arms hang on the corner of its head's portrait, the way a house is known at a glance.
            Heraldry.Shared.Badge(_portrait, world, _run.Content, world.CharacterById(house.Head), new Vector2(PortraitSize, PortraitSize));
        }

        Character? head = world.CharacterById(house.Head);
        Character? heir = world.CharacterById(house.Heir);
        int living = world.LivingMembers(house);
        var text = new StringBuilder();
        text.Append(Loc.F("{0} 가문, {1}, 명망 {2}, {3}대, 식구 {4}명(어른 {5})", house.Shown(), PeopleText.RankName(house.Rank), house.Prestige, house.Generations, living, world.GrownMembers(house)));
        if (house.Seat >= 0)
        {
            text.Append(", ").Append(Loc.F("본거지 {0}", _run!.RegionName(house.Seat)));
        }

        text.Append('\n').Append(Loc.F("가주 {0}", head is null ? Loc.T("없음") : Loc.F("{0} ({1}, {2}세)", head.Shown(), PeopleText.Post(head.Post), world.AgeOf(head))))
            .Append(", ").Append(Loc.F("후계 {0}", heir is null ? Loc.T("정해지지 않음") : heir.Shown()));
        if (world.IsRulingHouse(house))
        {
            text.Append(", ").Append(Loc.F("계승법 {0}", PeopleText.LawName(world.SuccessionLawOf(f))));
        }

        foreach (var relation in world.HouseRelationsOf(house.Id).OrderByDescending(item => item.PactDays)
                     .ThenByDescending(item => Math.Abs(item.Regard)).Take(3))
        {
            string name = world.HouseById(relation.OtherHouse)?.Shown() ?? "?";
            text.Append('\n').Append(relation.PactDays > 0 ? Loc.F("가문 동맹 {0}, {1}일 남음", name, relation.PactDays)
                : relation.Regard > 0 ? Loc.F("{0} 가문에 입은 은혜", name) : Loc.F("{0} 가문과 맺힌 원한", name));
        }

        var members = new List<string>();
        foreach (Character person in world.People)
        {
            if (person.IsAlive && person.House == house.Id && person.Faction == f && members.Count < 8)
            {
                members.Add($"{person.ShownGiven()}({PeopleText.Post(person.Post)})");
            }
        }

        text.Append('\n').Append(Loc.T("식구: ")).Append(members.Count == 0 ? Loc.T("없음") : string.Join(", ", members));
        if (living > members.Count)
        {
            text.Append(Loc.F(" 외 {0}명", living - members.Count));
        }

        _detail!.Text = text.ToString();
    }

    private void DescribeBand(CampaignWorld world, int f)
    {
        if (_selected < 0 || _selected >= _bands.Count)
        {
            _detail!.Text = ArmyOf(world, f) switch
            {
                null => Loc.T("지도에서 내 부대를 고른 뒤 열면, 그 부대가 머무는 땅에 사는 겨레의 용병단이 여기 보인다."),
                { Node: < 0 } => Loc.T("부대가 길 위에 있다. 땅에 멈춰 쉬면 그곳 겨레의 용병단이 보인다."),
                _ => Loc.T("이 땅에는 겨레의 마을이 없다. 산골, 숲, 바닷가, 사막, 늪지의 마을을 찾아가 보라."),
            };
            RemovePortrait();
            return;
        }

        BandRow row = _bands[_selected];
        Folk folk = world.FolkOf(row.People);
        ContentId unitId = row.Squad >= 0 ? ArmyOf(world, f)!.Squads[row.Squad].Unit : folk.Bands[row.Band].Unit;
        UnitType unit = _run!.Content.GetUnit(unitId);
        ShowBand(folk.Id, unitId);

        var text = new StringBuilder();
        text.Append(folk.Names.Local()).Append(' ').Append(unit.Names.Local()).Append(", ").Append(PeopleText.UnitTrait(folk.Trait)).Append(": ").Append(PeopleText.UnitTraitRule(folk.Trait)).Append('\n');
        text.Append(Loc.F(
                "체력 {0} 공격 {1} 방어 {2} 속도 {3:0.0} 사거리 {4:0.0} 사기 {5}, 유지비 {6}",
                unit.Stats.Hp,
                unit.Stats.Attack,
                unit.Stats.Defense,
                unit.Stats.Speed.ToDouble(),
                unit.Stats.Range.ToDouble(),
                unit.Stats.Morale,
                unit.Stats.Upkeep)).Append('\n');
        text.Append(PeopleText.Marriage(folk.Marriage)).Append(". ").Append(folk.Description?.Local() ?? string.Empty);
        _detail!.Text = text.ToString();
    }

    /// <summary>The people's face in the portrait frame and one of the band's painted sell-swords beside it.</summary>
    private void ShowBand(ContentId people, ContentId unit)
    {
        _sprites ??= UnitSprites.Load();
        int key = HashCode.Combine(people.Value, unit.Value);
        if (_portrait is not null && _portraitOf == -2 && _spriteOf == key)
        {
            return;
        }

        RemovePortrait();
        var at = new Vector2(10, HeaderHeight + VisibleRows * RowHeight + 6);
        _portrait = PortraitArt.Framed(PortraitArt.People(people, PortraitSize), PortraitSize, _accent, at);
        AddChild(_portrait);

        // The band's painted sell-sword (tools/artsheets), one of the people's figures picked by the band; the unit's
        // battle sprite where the people has none.
        int pick = 0;
        foreach (char ch in unit.Name)
        {
            pick = pick * 31 + ch;
        }

        if (Bestiary.Shared.MercOf(people, pick & 0xffff) is { } figure)
        {
            _sprite = new TextureRect
            {
                Texture = figure,
                Position = at + new Vector2(PortraitSize + 8, PortraitSize + 4 - SpriteSize),
                Size = new Vector2(SpriteSize, SpriteSize),
                StretchMode = TextureRect.StretchModeEnum.Keep,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            AddChild(_sprite);
        }
        else if ((_sprites.ForDirectionalUnit(unit, rear: false) ?? _sprites.ForUnit(unit)) is { } sheet)
        {
            Image image = sheet.GetImage().GetRegion(new Rect2I(0, 0, _sprites.FrameSize, _sprites.FrameSize));
            image.Resize(SpriteSize, SpriteSize, Image.Interpolation.Nearest);
            _sprite = new TextureRect
            {
                Texture = ImageTexture.CreateFromImage(image),
                Position = at + new Vector2(PortraitSize + 8, PortraitSize + 4 - SpriteSize),
                Size = new Vector2(SpriteSize, SpriteSize),
                StretchMode = TextureRect.StretchModeEnum.Keep,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            AddChild(_sprite);
        }

        _portraitOf = -2;
        _spriteOf = key;
    }

    private bool HandleBandKey(InputEventKey key, CampaignWorld world, int f)
    {
        if (key.Keycode is not (Key.E or Key.D))
        {
            return false;
        }

        Army? army = ArmyOf(world, f);
        if (army is null)
        {
            Notice(Loc.T("먼저 지도에서 내 부대를 고른다"));
            return true;
        }

        if (_selected < 0 || _selected >= _bands.Count)
        {
            Notice(Loc.T("고를 용병단이 없다"));
            return true;
        }

        BandRow row = _bands[_selected];
        Folk folk = world.FolkOf(row.People);
        if (key.Keycode == Key.E)
        {
            if (row.Band < 0)
            {
                Notice(Loc.T("이미 복무 중인 용병단이다"));
                return true;
            }

            string? obstacle = world.HireObstacle(f, army, row.People, row.Band);
            switch (obstacle)
            {
                case null:
                    _run!.HireBand(army.Id, folk.Id, row.Band);
                    Notice(Loc.F("{0} {1} 은 {2}에 들였다", folk.Names.Local(), PeopleText.Object(_run.Content.GetUnit(folk.Bands[row.Band].Unit).Names.Local()), world.BandPrice(f, row.People, row.Band)));
                    GameAudio.PlayOneOf("handleCoins", 2, -6f, 100);
                    break;
                case "hostile":
                    Notice(Loc.F("{0} {1}에게 아무것도 팔지 않는다", PeopleText.Topic(folk.Names.Local()), _run!.FactionName(f)));
                    break;
                case "silver":
                    Notice(Loc.F("은이 모자란다 (필요 {0})", world.BandPrice(f, row.People, row.Band)));
                    break;
                case "full":
                    Notice(Loc.F("한 부대는 용병단을 {0}개까지만 거느린다", CampaignWorld.MaxBandsPerArmy));
                    break;
                case "army":
                    Notice(Loc.T("부대가 땅에 멈춰 쉬고 있어야 한다"));
                    break;
                default:
                    Notice(Loc.F("{0} 이 땅에 살지 않는다", PeopleText.Topic(folk.Names.Local())));
                    break;
            }

            return true;
        }

        if (row.Squad < 0)
        {
            Notice(Loc.T("아직 들이지 않은 용병단이다"));
        }
        else
        {
            _run!.DismissBand(army.Id, row.Squad);
            Notice(Loc.F("{0} 용병단을 내보냈다 (평판 -{1})", folk.Names.Local(), CampaignWorld.DismissStandingLoss));
            GameAudio.Play("bookClose", -8f, 100);
        }

        return true;
    }

    private static int Rank(CharacterPost post) => post switch
    {
        CharacterPost.Ruler => 0,
        CharacterPost.General => 1,
        CharacterPost.Governor => 2,
        CharacterPost.Courtier => 3,
        CharacterPost.Prisoner => 4,
        CharacterPost.Child => 5,
        _ => 6,
    };

    private void LayColumns(CampaignWorld world, int f)
    {
        (string Title, int X)[] columns = _page switch
        {
            Page.Court => CourtColumns,
            Page.Drifters => RoadView ? RoadColumns : DrifterColumns,
            Page.Prisoners => PrisonerColumns,
            Page.House => HouseColumns,
            Page.Treasury => TreasuryColumns,
            Page.Diplomacy => DiplomacyColumns,
            Page.Missions => MissionColumns,
            Page.Intrigue => IntrigueColumns,
            _ => BandColumns,
        };
        // One label per cell, each on its own row, so rows sit exactly RowHeight apart and line up with the highlight.
        while (_columns.Count < columns.Length * (VisibleRows + 1))
        {
            var label = new Label { ClipText = true, MouseFilter = MouseFilterEnum.Ignore };
            PixelFont.Apply(label, small: true);
            label.AddThemeColorOverride("font_color", _columns.Count % (VisibleRows + 1) == 0 ? UiPalette.Muted : UiPalette.Cream);
            AddChild(label);
            _columns.Add(label);
        }

        int last = Math.Min(RowCount, _scroll + VisibleRows);
        int stride = VisibleRows + 1;
        for (int c = 0; c < _columns.Count / stride; c++)
        {
            bool used = c < columns.Length;
            float x = used ? columns[c].X : 0;
            float width = used ? (c + 1 < columns.Length ? columns[c + 1].X - columns[c].X - 2 : PanelWidth - 10 - columns[c].X) : 0;
            Label header = _columns[c * stride];
            header.Visible = used;
            header.Position = new Vector2(x, HeaderHeight - RowHeight - 3);
            header.Size = new Vector2(width, RowHeight);
            header.Text = used ? columns[c].Title : string.Empty;
            for (int r = 0; r < VisibleRows; r++)
            {
                Label cell = _columns[c * stride + 1 + r];
                cell.Visible = used && _scroll + r < last;
                cell.Position = new Vector2(x, HeaderHeight + r * RowHeight - 1);
                cell.Size = new Vector2(width, RowHeight);
            }
        }

        while (_rowIcons.Count < VisibleRows)
        {
            var icon = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                MouseFilter = MouseFilterEnum.Ignore,
                Size = new Vector2(RowHeight, RowHeight),
            };
            AddChild(icon);
            _rowIcons.Add(icon);
        }

        for (int r = 0; r < VisibleRows; r++)
        {
            TextureRect icon = _rowIcons[r];
            int row = _scroll + r;
            icon.Texture = _page == Page.Treasury && row < last ? ItemIcons.For(world.ItemDefOf(_treasury[row]).Id) : null;
            icon.Visible = icon.Texture is not null;
            icon.Position = new Vector2(9, HeaderHeight + r * RowHeight - 1);
        }

        for (int i = _scroll; i < last; i++)
        {
            string[] cells = CellsAt(world, f, i);

            for (int c = 0; c < columns.Length; c++)
            {
                Label cell = _columns[c * stride + 1 + (i - _scroll)];
                string text = c < cells.Length ? cells[c] : string.Empty;
                if (cell.Text != text)
                {
                    cell.Text = text;
                }

                cell.AddThemeColorOverride("font_color", i == _selected ? UiPalette.GoldHi : UiPalette.Cream);
            }
        }
    }

    /// <summary>The cells of row <paramref name="i"/> on the current page.</summary>
    private string[] CellsAt(CampaignWorld world, int f, int i) => _page switch
    {
        Page.Mercenaries => BandCells(world, f, _bands[i]),
        Page.House => HouseCells(world, _houses[i]),
        Page.Treasury => TreasuryCells(world, _treasury[i]),
        Page.Diplomacy => DiplomacyCells(world, f, _courts[i]),
        Page.Missions => MissionCells(world, _missions[i]),
        Page.Intrigue => _intrigue[i].Cells,
        Page.Court => CourtCells(world, f, _rows[i]),
        Page.Drifters => RoadView ? RoadCells(world, _rows[i]) : DrifterCells(world, f, _rows[i]),
        _ => PrisonerCells(world, f, _rows[i]),
    };

    /// <summary>Removes the rows the filter field does not match, so every page searches the same way.</summary>
    private void DropUnmatched(CampaignWorld world, int f)
    {
        string? filter = _filter?.Text;
        if (string.IsNullOrWhiteSpace(filter))
        {
            return;
        }

        for (int i = RowCount - 1; i >= 0; i--)
        {
            if (PanelChrome.Matches(filter, CellsAt(world, f, i)))
            {
                continue;
            }

            switch (_page)
            {
                case Page.Mercenaries: _bands.RemoveAt(i); break;
                case Page.House: _houses.RemoveAt(i); break;
                case Page.Treasury: _treasury.RemoveAt(i); break;
                case Page.Diplomacy: _courts.RemoveAt(i); break;
                case Page.Missions: _missions.RemoveAt(i); break;
                case Page.Intrigue: _intrigue.RemoveAt(i); break;
                default: _rows.RemoveAt(i); break;
            }
        }
    }

    private string[] CourtCells(CampaignWorld world, int f, Character person)
    {
        string post = person.Post == CharacterPost.Prisoner ? Loc.F("포로({0})", _run!.FactionName(person.HeldBy)) : PeopleText.Post(person.Post);
        if (person.Post == CharacterPost.Child && person.Education >= 0)
        {
            post = Loc.F("아이({0})", PeopleText.Ability((Ability)person.Education));
        }

        if (world.RulerOf(f) is { } lord && world.HouseOf(lord)?.Heir == person.Id)
        {
            post += Loc.T(", 후계");
        }

        if (person.Rank > 0 && person.Post is not (CharacterPost.Ruler or CharacterPost.Child))
        {
            post += $", {Trim(_run!.RankTitle(person), 5)}";
        }

        if (person.Fief >= 0)
        {
            post += Loc.T(", 봉");
        }

        return new[]
        {
            Trim(person.Shown(), 10), world.AgeOf(person).ToString(System.Globalization.CultureInfo.InvariantCulture), post, PeopleText.Abilities(person),
            person.Loyalty.ToString(System.Globalization.CultureInfo.InvariantCulture), person.Fame.ToString(System.Globalization.CultureInfo.InvariantCulture),
            PeopleText.Traits(person), Trim(Where(world, person), 20),
        };
    }

    private string[] DrifterCells(CampaignWorld world, int f, Character person)
    {
        int wait = CampaignWorld.RefusalDays - (world.Day - person.LastApproach);
        string chance = wait > 0 ? Loc.F("거절 {0}일", wait) : $"{world.RecruitChance(f, person)}%";
        return new[]
        {
            Trim(person.Shown(), 10), world.AgeOf(person).ToString(System.Globalization.CultureInfo.InvariantCulture), PeopleText.Sex(person.Sex), PeopleText.Abilities(person),
            PeopleText.Traits(person), Trim(Where(world, person), 14), CampaignWorld.RecruitCost(person).ToString(System.Globalization.CultureInfo.InvariantCulture), chance,
        };
    }

    /// <summary>Whether the drifters page shows the hero's company rather than a court's recruits: a hero who rules no court.</summary>
    private bool RoadView => _run is { HeroMode: true, RulesCourt: false };

    /// <summary>Everybody grown and free standing where the hero stands, the hero's friends first.</summary>
    private void CollectRoad(CampaignWorld world)
    {
        Character? hero = _run!.Hero;
        int at = hero is null ? -1 : world.LocationOf(hero);
        if (hero is null || at < 0)
        {
            return;
        }

        foreach (Character person in world.People)
        {
            if (person.IsAlive && person.Id != hero.Id && person.Post is not (CharacterPost.Child or CharacterPost.Prisoner) && world.LocationOf(person) == at)
            {
                _rows.Add(person);
            }
        }

        _rows.Sort((a, b) => hero.RelationWith(b.Id) != hero.RelationWith(a.Id) ? hero.RelationWith(b.Id).CompareTo(hero.RelationWith(a.Id)) : a.Id.CompareTo(b.Id));
    }

    /// <summary>The court whose board is read: the player's own, or on the road the owner of the land the hero stands in; -1 on nobody's land.</summary>
    private int? _missionBoard;
    private int? _missionId;

    private int Board(CampaignWorld world, int f)
    {
        if (_missionBoard is int board)
        {
            return board;
        }

        if (f >= 0)
        {
            return f;
        }

        int at = _run!.Hero is { } hero ? world.LocationOf(hero) : -1;
        return at >= 0 ? world.Regions[at].Owner : -1;
    }

    private string RoadBoardTitle(CampaignWorld world)
    {
        Character? hero = _run!.Hero;
        int at = hero is null ? -1 : world.LocationOf(hero);
        string where = at >= 0 ? _run.RegionName(at) : Loc.T("길 위");
        int board = Board(world, -1);
        if (board < 0)
        {
            return Loc.F("임무판, {0}, 주인 없는 땅에는 임무가 걸리지 않는다", where);
        }

        return Loc.F("{0} 임무판, {1}, 열림 {2}, 진행 {3}, 심부름, 호위, 천거는 길손도 맡는다", _run.FactionName(board), where, _missions.Count(m => m.State == MissionState.Open), _missions.Count(m => m.State == MissionState.Taken));
    }

    private string RoadTitle(CampaignWorld world, Character? hero)
    {
        if (hero is null)
        {
            return Loc.T("길 위");
        }

        int at = world.LocationOf(hero);
        string where = at >= 0 ? _run!.RegionName(at) : Loc.T("길 위");
        string spouse = hero.Spouse >= 0 ? Loc.F(", 배우자 {0}", _run!.PersonName(hero.Spouse)) : Loc.T(", 미혼");
        string company = Loc.F(", 길벗 {0}/{1}", _companyBudget.Companions, CampaignWorld.CompanionSlots(hero));
        if (_companyBudget.Companions > 0)
        {
            return $"{hero.Shown()}, {where}{company}";
        }
        return Loc.F("{0}, {1}, {2}, 곁에 {3}명, 은 {4}{5}{6}", hero.Shown(), PeopleText.Post(hero.Post), where, _rows.Count, hero.Silver, spouse, company);
    }

    private string[] RoadCells(CampaignWorld world, Character person)
    {
        Character? hero = _run!.Hero;
        string relation = hero is null ? "-" : (hero.RelationWith(person.Id) >= 0 ? "+" : string.Empty) + hero.RelationWith(person.Id).ToString(System.Globalization.CultureInfo.InvariantCulture);
        string chance = hero is null ? "-" : world.ProposeObstacle(hero, person, 0) switch
        {
            null => $"{world.ProposalChance(hero, person, 0)}%",
            "wait" => Loc.F("거절 {0}일", CampaignWorld.RefusalDays - (world.Day - person.LastApproach)),
            "wed" => Loc.T("나는 기혼"),
            "taken" => Loc.T("기혼"),
            "age" => Loc.T("어림"),
            "kin" => Loc.T("혈육"),
            "state" => Loc.T("군주"),
            "hero" => Loc.T("영웅"),
            "place" => Loc.T("다른 곳"),
            _ => "-",
        };
        string ride = hero is null ? "-" : world.NamedSuccessorOf(hero.Id) == person.Id ? Loc.T("뒤를 이을 이") : person.Post == CharacterPost.Companion && person.Follows == hero.Id ? (hero.IsSwornTo(person.Id) ? Loc.T("의형제") : Loc.T("길벗")) : world.CompanionObstacle(hero, person) switch
        {
            null => $"{world.CompanionChance(hero, person)}%",
            "wait" => Loc.T("거절"),
            "full" => Loc.T("자리 없음"),
            "silver" => Loc.T("은 부족"),
            "hero" => Loc.T("영웅"),
            "place" => Loc.T("다른 곳"),
            _ => "-",
        };
        return new[]
        {
            Trim(person.Shown(), 10), world.AgeOf(person).ToString(System.Globalization.CultureInfo.InvariantCulture), PeopleText.Sex(person.Sex), PeopleText.Abilities(person),
            PeopleText.Traits(person),
            Trim(person.Faction >= 0 ? $"{_run.FactionName(person.Faction)} {PeopleText.Post(person.Post)}" : person.Post == CharacterPost.Companion ? $"{(hero is not null && hero.IsSwornTo(person.Id) ? Loc.T("의형제") : Loc.T("길벗"))}, {PeopleText.Role(CampaignWorld.RoleOf(person))}" : PeopleText.Post(person.Post), 14),
            relation, $"{chance}/{ride}",
        };
    }

    /// <summary>E on the road: the hero asks the selected drifter to ride along; the gift is paid only on a yes.</summary>
    private bool HireAsHero(CampaignWorld world, Character? person)
    {
        Character? hero = _run!.Hero;
        if (hero is null)
        {
            return true;
        }

        if (person is null)
        {
            Notice(Loc.T("길벗으로 삼을 사람을 고른다"));
            return true;
        }

        string? obstacle = world.CompanionObstacle(hero, person);
        if (obstacle is not null)
        {
            Notice(obstacle switch
            {
                "self" => Loc.T("자기 자신은 길벗이 될 수 없다"),
                "state" => Loc.T("아이나 포로는 길벗을 두지 못한다"),
                "post" => person.Post == CharacterPost.Companion && person.Follows == hero.Id ? Loc.T("이미 내 길벗이다 (X로 보낸다)") : Loc.T("길 위의 떠돌이만 길벗으로 삼을 수 있다"),
                "hero" => Loc.T("다른 영웅은 스스로 길을 간다"),
                "age" => Loc.T("아직 어리다"),
                "full" => Loc.F("길벗 자리가 다 찼다 ({0}명), 명망이 오르거나 부대를 이끌면 늘어난다", CampaignWorld.CompanionSlots(hero)),
                "place" => Loc.T("같은 땅에 서 있어야 길벗으로 삼을 수 있다"),
                "silver" => Loc.F("길벗으로 맞을 은이 모자란다 (필요 {0})", world.HireFee(hero, person)),
                "wait" => Loc.F("거절당한 뒤 열흘은 기다려야 한다 ({0}일)", CampaignWorld.RefusalDays - (world.Day - person.LastApproach)),
                _ => Loc.T("지금은 길벗으로 삼을 수 없다"),
            });
            return true;
        }

        _run.HireCompanion(person.Id);
        Notice(Loc.F("{0} 길벗으로 청했다, 가망 {1}%, 은 {2}, 하루 은 {3}", PeopleText.Topic(person.Shown()), world.CompanionChance(hero, person), world.HireFee(hero, person), world.WageOf(hero, person)));
        GameAudio.PlayInterface("click", 3, -8f);
        return true;
    }

    /// <summary>S on the road: the hero swears kinship with the selected companion.</summary>
    private bool SwearAsHero(CampaignWorld world, Character? person)
    {
        Character? hero = _run!.Hero;
        if (hero is null)
        {
            return true;
        }

        if (person is null)
        {
            Notice(Loc.T("의형제를 맺을 길벗을 고른다"));
            return true;
        }

        string? obstacle = world.SwearObstacle(hero, person);
        if (obstacle is not null)
        {
            Notice(obstacle switch
            {
                "self" => Loc.T("자기 자신하고는 의형제를 맺지 못한다"),
                "state" => Loc.T("아이나 포로는 의형제를 맺지 못한다"),
                "post" => Loc.T("내 길벗만 의형제로 맺을 수 있다"),
                "sworn" => Loc.T("이미 의형제다"),
                "full" => Loc.F("의형제는 {0}명까지다", CampaignWorld.SwornLimit),
                "bond" => Loc.F("서로의 정이 {0} 넘게 깊어야 한다 (나 {1}, 상대 {2})", CampaignWorld.SwornRelation, hero.RelationWith(person.Id), person.RelationWith(hero.Id)),
                _ => Loc.T("지금은 의형제를 맺을 수 없다"),
            });
            return true;
        }

        _run.SwearKinship(person.Id);
        Notice(Loc.F("{0} 의형제로 맺었다, 급료 없이 함께 가고 어떤 앙금에도 떠나지 않는다", PeopleText.Topic(person.Shown())));
        GameAudio.PlayInterface("click", 3, -8f);
        return true;
    }

    /// <summary>N on the road: the hero names the selected kinsman or companion to take up their story after them.</summary>
    private bool NameSuccessorAsHero(CampaignWorld world, Character? person)
    {
        Character? hero = _run!.Hero;
        if (hero is null)
        {
            return true;
        }

        if (person is null)
        {
            Notice(Loc.T("뒤를 맡길 사람을 고른다 — 자식, 배우자, 형제, 의형제, 길벗"));
            return true;
        }

        string? obstacle = world.SuccessorObstacle(hero, person);
        if (obstacle is not null)
        {
            Notice(obstacle switch
            {
                "self" => Loc.T("자기 자신에게 뒤를 맡길 수는 없다"),
                "state" => Loc.T("아이, 포로, 다른 주인공에게는 뒤를 맡기지 못한다"),
                "post" => Loc.T("자식, 배우자, 형제, 의형제, 길벗에게만 뒤를 맡길 수 있다"),
                "successor" => Loc.T("이미 이 사람에게 뒤를 맡겼다"),
                _ => Loc.T("지금은 뒤를 맡길 수 없다"),
            });
            return true;
        }

        _run.NameSuccessor(person.Id);
        Notice(Loc.F("{0} 뒤를 맡겼다, 내가 쓰러지면 이야기는 이 사람에게로 이어진다", PeopleText.Object(person.Shown())));
        GameAudio.Play("bookOpen", -8f, 100);
        return true;
    }

    /// <summary>X on the road: the hero sends the selected companion away.</summary>
    private bool DismissAsHero(CampaignWorld world, Character? person)
    {
        Character? hero = _run!.Hero;
        if (hero is null)
        {
            return true;
        }

        if (person is null || person.Post != CharacterPost.Companion || person.Follows != hero.Id)
        {
            Notice(Loc.T("내 길벗을 골라야 보낼 수 있다"));
            return true;
        }

        _run.DismissCompanion(person.Id);
        Notice(Loc.F("{0} 보냈다, {1}에 남는다", PeopleText.Object(person.Shown()), _run.RegionName(Math.Max(0, world.LocationOf(hero)))));
        GameAudio.PlayInterface("click", 3, -8f);
        return true;
    }

    /// <summary>1~4 on the road: the hero answers the event of the road waiting on them.</summary>
    private bool AnswerRoadEvent(CampaignWorld world, int option)
    {
        PendingCourtEvent? pending = _run!.HeroPendingEvent();
        if (pending is null)
        {
            Notice(Loc.T("답할 사건이 없다"));
            return true;
        }

        CourtEventDef def = world.Content.GetCourtEvent(pending.EventId);
        if (option < 0 || option >= def.Options.Count)
        {
            Notice(Loc.F("이 사건의 답은 1~{0}", def.Options.Count));
            return true;
        }

        _run.ChooseCourtEvent(pending.Id, option);
        Notice(Loc.F("{0}: {1} 쪽을 택했다", def.Names.Local(), def.Options[option].Names.Local()));
        GameAudio.PlayInterface("click", 3, -8f);
        return true;
    }

    /// <summary>W: the hero asks the selected person for their hand, with a gift paid only on a yes.</summary>
    private bool ProposeAsHero(CampaignWorld world, Character? person, int gift)
    {
        Character? hero = _run!.Hero;
        if (hero is null)
        {
            return true;
        }

        if (person is null)
        {
            Notice(Loc.T("청혼할 사람을 고른다"));
            return true;
        }

        string? obstacle = world.ProposeObstacle(hero, person, gift);
        if (obstacle is not null)
        {
            Notice(obstacle switch
            {
                "self" => Loc.T("자기 자신에게는 청혼하지 않는다"),
                "post" => Loc.T("아이나 포로와는 혼인하지 않는다"),
                "state" => Loc.T("군주의 혼인은 나라의 일이다"),
                "hero" => Loc.T("다른 영웅은 스스로 짝을 고른다"),
                "wed" => Loc.T("이미 배우자가 있다"),
                "taken" => Loc.F("{0} 이미 혼인한 몸이다", PeopleText.Topic(person.Shown())),
                "sex" => Loc.T("짝이 될 수 없는 사이다"),
                "age" => Loc.T("아직 어리다"),
                "kin" => Loc.T("혈육과는 혼인하지 않는다"),
                "silver" => Loc.F("선물할 은이 모자란다 (필요 {0})", gift),
                "place" => Loc.T("같은 땅에 서 있어야 청혼할 수 있다"),
                "wait" => Loc.F("거절당한 뒤 열흘은 기다려야 한다 ({0}일)", CampaignWorld.RefusalDays - (world.Day - person.LastApproach)),
                _ => Loc.T("지금은 청혼할 수 없다"),
            });
            return true;
        }

        _run.ProposeAsHero(person.Id, gift);
        Notice(Loc.F("{0} 청혼했다{1}, 가망 {2}%", PeopleText.Topic(person.Shown()), (gift > 0 ? Loc.F(" (은 {0}을 얹어)", gift) : string.Empty), world.ProposalChance(hero, person, gift)));
        GameAudio.PlayInterface("click", 3, -8f);
        return true;
    }

    private string[] PrisonerCells(CampaignWorld world, int f, Character person)
    {
        int wait = CampaignWorld.RefusalDays - (world.Day - person.LastApproach);
        string chance = wait > 0 ? Loc.F("침묵 {0}일", wait) : Loc.T("회유 가능");
        return new[]
        {
            Trim(person.Shown(), 10), world.AgeOf(person).ToString(System.Globalization.CultureInfo.InvariantCulture), Trim(_run!.FactionName(person.Faction), 8), PeopleText.Abilities(person),
            person.Loyalty.ToString(System.Globalization.CultureInfo.InvariantCulture), PeopleText.Traits(person), Loc.F("{0}일", world.Day - person.HeldSince), chance,
        };
    }

    private string Where(CampaignWorld world, Character person)
    {
        if (person.Army >= 0)
        {
            return _run!.ArmyName(person.Army);
        }

        if (person.Governs >= 0)
        {
            return Loc.F("{0} 다스림", _run!.RegionName(person.Governs));
        }

        int region = world.LocationOf(person);
        return region >= 0 ? _run!.RegionName(region) : Loc.T("길 위");
    }

    private void Describe(CampaignWorld world, int f)
    {
        if (_page == Page.Mercenaries)
        {
            DescribeBand(world, f);
            return;
        }

        if (_page == Page.House)
        {
            DescribeHouse(world, f);
            return;
        }

        if (_page == Page.Treasury)
        {
            DescribeTreasury(world, f);
            return;
        }

        if (_page == Page.Diplomacy)
        {
            DescribeCourt(world, f);
            return;
        }

        if (_page == Page.Missions)
        {
            DescribeMission(world, Board(world, f));
            return;
        }

        if (_page == Page.Intrigue)
        {
            DescribeIntrigue(world, f);
            return;
        }

        Character? person = Selected;
        if (person is null)
        {
            _detail!.Text = _page switch
            {
                Page.Court => Loc.T("궁정이 비었다."),
                Page.Drifters when f < 0 => Loc.T("곁에 아무도 없다. 마을이나 궁정이 있는 땅으로 가면 사람을 만난다."),
                Page.Drifters => Loc.T("내 땅이나 내 부대가 머무는 땅에 유랑객이 없다. 부대를 움직이면 새 얼굴을 만난다."),
                _ => Loc.T("잡아 둔 포로가 없다. 적장의 부대를 무너뜨리면 사로잡을 수 있다."),
            };
            RemovePortrait();
            return;
        }

        if (_portraitOf != person.Id || _portrait is null)
        {
            RemovePortrait();
            _portrait = PortraitArt.Framed(PortraitArt.StoryHero(_run!.World, person, _run.HeroId, PortraitSize, bust: true) ?? FaceArt.Of(_run.World, person) ?? (Texture2D?)PortraitArt.General(person.Culture, PortraitSize), PortraitSize, _accent, new Vector2(10, HeaderHeight + VisibleRows * RowHeight - 3));
            AddChild(_portrait);
            _portraitOf = person.Id;
            Heraldry.Shared.Badge(_portrait, _run.World, _run.Content, person, new Vector2(PortraitSize, PortraitSize));
        }

        _mark = person.Id;
        var text = new StringBuilder();
        if (RoadView && _run!.HeroPendingEvent() is { } pending)
        {
            CourtEventDef def = world.Content.GetCourtEvent(pending.EventId);
            text.Append("⚑ ").Append(def.Names.Local()).Append(" — ").Append(_run.CourtEventText(pending)).Append(' ');
            for (int o = 0; o < def.Options.Count; o++)
            {
                text.Append(o + 1).Append(' ').Append(def.Options[o].Names.Local()).Append(o + 1 < def.Options.Count ? ", " : string.Empty);
            }

            text.Append(" (").Append(Math.Max(0, pending.ExpiresDay - world.Day)).Append(Loc.T("일 남음)\n"));
        }

        if (_companyBudget.Selected is { } wage)
        {
            text.Append(CompanyWageLine(person, wage)).Append('\n');
        }

        text.Append(Loc.F("{0} ({1}, {2}세, {3}) ", person.Shown(), PeopleText.Sex(person.Sex), world.AgeOf(person), _run!.CultureName(person.Culture)));
        Character? spouse = world.CharacterById(person.Spouse);
        text.Append(spouse is null ? Loc.T("미혼") : Loc.F("배우자 {0}", spouse.Shown())).Append(", ").Append(Loc.F("자녀 {0}명", person.Children));
        if (person.Battles > 0)
        {
            text.Append(", ").Append(Loc.F("{0}전 {1}승", person.Battles, person.Victories));
        }

        if (world.BackgroundOf(person) is { } background)
        {
            text.Append(", ").Append(Loc.F("출신 {0} (승리로 {1} 성장)", background.Names.Local(), PeopleText.Ability(world.GrowthOf(person))));
        }

        if (person.Post == CharacterPost.Companion && person.Follows == _run.HeroId)
        {
            CompanionRole role = CampaignWorld.RoleOf(person);
            text.Append(Loc.T(", 길벗 ")).Append(PeopleText.Role(role)).Append(": ").Append(PeopleText.RoleRule(role));
        }

        Character? ruler = world.RulerOf(f);
        if (ruler is not null && ruler.Id != person.Id)
        {
            int relation = person.RelationWith(ruler.Id);
            text.Append(", ").Append(Loc.F("군주와의 사이 {0:+0;-0;+0}", relation));
        }

        if (person.Stress > 0 || person.Afflictions != Affliction.None)
        {
            text.Append(Loc.T(", 스트레스 ")).Append(person.Stress).Append('(').Append(IntrigueText.StressBand(person.Stress)).Append(')');
            if (person.Afflictions != Affliction.None)
            {
                text.Append(' ').Append(IntrigueText.Afflictions(person.Afflictions));
            }
        }

        if (world.CourtFactionOf(person.Id) is { } faction)
        {
            text.Append(", ").Append(IntrigueText.Faction(faction.Kind));
        }


        if (person.Post == CharacterPost.Drifter && f >= 0 && !RoadView)
        {
            text.Append(", ").Append(Loc.F("등용 값 {0} / 가망 {1}%", CampaignWorld.RecruitCost(person), world.RecruitChance(f, person)));
        }
        else if (RoadView && _run!.Hero is { } suitor && world.ProposeObstacle(suitor, person, 0) is null)
        {
            text.Append(Loc.T(", 청혼 가망 ")).Append(world.ProposalChance(suitor, person, 0)).Append(Loc.T("% (은 100 선물이면 ")).Append(world.ProposalChance(suitor, person, 100)).Append("%)");
        }

        var held = new List<Item>();
        if (world.ItemsOf(person, held) > 0)
        {
            var gear = new List<string>();
            foreach (Item item in held)
            {
                ItemDef def = world.ItemDefOf(item);
                gear.Add(def.Names.Local() + (item.Heirloom >= 0 ? Loc.T("(가보)") : string.Empty) + (item.Equipped || def.Slot == ItemSlot.Treasure ? string.Empty : Loc.T(", 보관")));
            }

            text.Append(Loc.T(", 지님: ")).Append(string.Join(", ", gear));
        }

        AppendBlood(text, world, person);
        text.Append('\n').Append(Hint(person));
        if (person.Deeds.Count > 0)
        {
            text.Append('\n').Append(Loc.T("행적: "));
            int from = Math.Max(0, person.Deeds.Count - 3);
            for (int d = person.Deeds.Count - 1; d >= from; d--)
            {
                Deed deed = person.Deeds[d];
                text.Append(_run.DayText(deed.Day)).Append(' ').Append(_run.DescribeDeed(deed));
                if (d > from)
                {
                    text.Append(", ");
                }
            }
        }

        _detail!.Text = text.ToString();
    }

    /// <summary>The ruler's best piece they do not wear and may give: an heirloom only to one of its house, and first one for a slot the receiver has empty.</summary>
    private Item? SpareOf(CampaignWorld world, Character giver, Character to)
    {
        Item? best = null;
        int bestScore = -1;
        foreach (Item item in world.Items)
        {
            if (item.Owner != giver.Id || item.Equipped || (item.Heirloom >= 0 && item.Heirloom != to.House))
            {
                continue;
            }

            ItemDef def = world.ItemDefOf(item);
            int score = def.Tier * 10 + (def.Slot != ItemSlot.Treasure && world.EquippedIn(to, def.Slot) is null ? 5 : 0);
            if (score > bestScore)
            {
                bestScore = score;
                best = item;
            }
        }

        return best;
    }

    /// <summary>Items of the court: held by its living people, or lying in a region it owns.</summary>
    private void CollectTreasury(CampaignWorld world, int f)
    {
        _treasury.Clear();
        foreach (Item item in world.Items)
        {
            Character? owner = world.CharacterById(item.Owner);
            bool ours = owner is not null
                ? owner.IsAlive && owner.Faction == f
                : item.Region >= 0 && item.Region < world.RegionCount && world.Regions[item.Region].Owner == f;
            if (ours)
            {
                _treasury.Add(item);
            }
        }

        _treasury.Sort((a, b) =>
        {
            int ta = world.ItemDefOf(a).Tier;
            int tb = world.ItemDefOf(b).Tier;
            return tb != ta ? tb.CompareTo(ta) : a.Id.CompareTo(b.Id);
        });
    }

    private string[] TreasuryCells(CampaignWorld world, Item item)
    {
        ItemDef def = world.ItemDefOf(item);
        Character? owner = world.CharacterById(item.Owner);
        string place = owner is null ? Loc.F("{0} 어딘가", _run!.RegionName(item.Region)) : Where(world, owner);
        return new[]
        {
            Trim(def.Names.Local(), 13), PeopleText.TierName(def.Tier), PeopleText.SlotName(def.Slot), Trim(PeopleText.Effects(def), 17),
            owner is null ? "—" : Trim(owner.ShownGiven(), 7) + (item.Equipped ? Loc.T(", 착용") : string.Empty),
            item.Legend > 0 ? Loc.F("{0}승", item.Legend) : "—",
            item.Heirloom >= 0 ? Trim(world.HouseById(item.Heirloom)?.Shown() ?? "?", 6) : "—",
            Trim(place, 10),
        };
    }

    /// <summary>Frame colour for an item tier: plain, jade, gold, vermilion.</summary>
    private static Color TierColour(int tier) => tier switch
    {
        <= 1 => UiPalette.Muted,
        2 => UiPalette.Jade,
        3 => UiPalette.Gold,
        _ => UiPalette.Vermilion,
    };

    private void DescribeTreasury(CampaignWorld world, int f)
    {
        if (_selected < 0 || _selected >= _treasury.Count)
        {
            _detail!.Text = Loc.T("보물고가 비었다. 싸움에서 이기면 전리품을, 성을 빼앗으면 금고를 얻는다.");
            RemovePortrait();
            return;
        }

        Item item = _treasury[_selected];
        ItemDef def = world.ItemDefOf(item);
        Character? owner = world.CharacterById(item.Owner);
        ImageTexture? icon = ItemIcons.For(def.Id);
        if (icon is not null)
        {
            // The item's own picture, framed in its tier's colour; the key keeps items apart from people.
            int key = -1000 - item.Id;
            if (_portraitOf != key || _portrait is null)
            {
                RemovePortrait();
                _portrait = PortraitArt.Framed(icon, PortraitSize, TierColour(def.Tier), new Vector2(10, HeaderHeight + VisibleRows * RowHeight + 6));
                AddChild(_portrait);
                _portraitOf = key;
            }
        }
        else if (owner is null)
        {
            RemovePortrait();
        }
        else if (_portraitOf != owner.Id || _portrait is null)
        {
            RemovePortrait();
            _portrait = PortraitArt.Framed(FaceArt.Of(_run!.World, owner) ?? (Texture2D?)PortraitArt.General(owner.Culture, PortraitSize), PortraitSize, _accent, new Vector2(10, HeaderHeight + VisibleRows * RowHeight - 3));
            AddChild(_portrait);
            _portraitOf = owner.Id;
        }

        var text = new StringBuilder();
        text.Append(def.Names.Local()).Append(", ").Append(PeopleText.TierName(def.Tier)).Append(' ').Append(PeopleText.SlotName(def.Slot))
            .Append(", ").Append(PeopleText.Effects(def)).Append(", ").Append(Loc.F("값 은 {0}", def.Value));
        if (def.Culture is { } origin)
        {
            text.Append(", ").Append(Loc.F("{0} 솜씨", _run!.CultureName(origin)));
        }

        if (owner is not null && def.Set is { } setId && world.Content.TryGetItemSet(setId, out ItemSetDef? set))
        {
            int worn = world.SetsWorn(owner).Where(w => w.Set.Id == setId).Select(w => w.Pieces).FirstOrDefault();
            int pieces = world.Content.Items.Count(i => i.Set == setId);
            text.Append(", ").Append(Loc.F("세트 {0} {1}/{2}", set!.Names.Local(), worn, pieces));
        }

        if (def.Description is not null)
        {
            text.Append('\n').Append(def.Description.Local());
        }

        if (PeopleText.WarBannerBonus(item) is { } banner)
        {
            text.Append('\n').Append(banner);
        }

        text.Append('\n');
        text.Append(owner is null ? Loc.F("{0}에 버려져 있다, 땅을 쥔 군주가 거둔다", _run!.RegionName(item.Region)) : Loc.F("주인 {0} ({1}){2}", owner.Shown(), PeopleText.Post(owner.Post), (item.Equipped ? Loc.T(", 착용 중") : def.Slot == ItemSlot.Treasure ? Loc.T(", 간직함") : Loc.T(", 보관 중"))));
        if (item.Legend > 0)
        {
            text.Append(", ").Append(Loc.F("이 물건과 함께 {0}번 이겼다", item.Legend));
        }

        if (item.Heirloom >= 0)
        {
            text.Append(", ").Append(Loc.F("{0} 가문의 가보: 가주에게 이어진다", world.HouseById(item.Heirloom)?.Shown() ?? "?"));
        }

        _detail!.Text = text.ToString();
    }

    /// <summary>The other courts, enemies first, then by index.</summary>
    private void CollectMissions(CampaignWorld world, int f)
    {
        _missions.Clear();
        foreach (Mission mission in world.Missions)
        {
            if (mission.OfferedTo >= 0 && mission.OfferedTo != _run!.HeroId && !(_run.RulesCourt && f == _run.ViewFaction))
            {
                continue;
            }

            if (mission.Faction == f && (!_missionId.HasValue || mission.Id == _missionId.Value) && (!mission.Closed || world.Day - mission.ClosedDay <= 3))
            {
                _missions.Add(mission);
            }
        }

        int hero = _run!.HeroId;
        _missions.Sort((a, b) =>
        {
            int ra = a.State == MissionState.Taken && a.Assignee == hero ? 0 : a.State == MissionState.Open ? 1 : a.State == MissionState.Taken ? 2 : 3;
            int rb = b.State == MissionState.Taken && b.Assignee == hero ? 0 : b.State == MissionState.Open ? 1 : b.State == MissionState.Taken ? 2 : 3;
            return ra != rb ? ra.CompareTo(rb) : a.Id.CompareTo(b.Id);
        });
    }

    /// <summary>The player's own standing at the court, for the title of the missions page.</summary>
    private string ServiceLine(CampaignWorld world, int f)
    {
        Character? hero = _run!.Hero;
        if (hero is null)
        {
            int ranked = world.People.Count(p => p.IsAlive && p.Faction == f && p.Rank > 0);
            int fiefs = world.People.Count(p => p.IsAlive && p.Faction == f && p.Fief >= 0);
            return Loc.F("격 있는 신하 {0}, 봉토 {1}, 은 {2}", ranked, fiefs, world.Factions[f].Silver);
        }

        if (hero.Faction != f)
        {
            return Loc.T("의뢰로 묶인 몸, 공적은 입조해야 쌓인다");
        }

        string next = hero.Rank < Character.MaxRank ? $"/{Character.RankMerit[hero.Rank + 1]}" : string.Empty;
        string fief = hero.Fief >= 0 ? Loc.F(", 봉토 {0}", _run.RegionName(hero.Fief)) : string.Empty;
        return Loc.F("{0}, 공적 {1}{2}{3}", _run.RankTitle(hero), hero.Merit, next, fief);
    }

    private static string ReliefDeliveryDescription(CampaignWorld world, Mission mission)
    {
        ReliefDeliveryProfile profile = world.ReliefDefinitionOf(mission)?.Delivery ?? ReliefDeliveryProfile.Default;
        var text = new StringBuilder(Loc.F("기한 안에 도착하면 위기를 최대 {0}일 단축한다.", profile.ShortenDays));
        if (profile.Food > 0)
        {
            text.Append(Loc.F(", 저장 식량 최대 +{0}", profile.Food));
        }

        if (profile.Order > 0)
        {
            text.Append(Loc.F(", 지역 질서 최대 +{0}", profile.Order));
        }

        text.Append('\n').Append(Loc.T("길손도 맡을 수 있다. 다른 이가 먼저 구호하면 의뢰는 거둬진다."));
        return text.ToString();
    }

    private string[] MissionCells(CampaignWorld world, Mission mission)
    {
        int left = mission.DueDay - world.Day;
        string due = mission.Closed ? $"{PeopleText.MissionStateName(mission.State)}" : left >= 0 ? Loc.F("{0}일", left) : Loc.T("지남");
        string who = mission.Assignee >= 0 ? Trim(_run!.PersonName(mission.Assignee), 10) : "—";
        if (mission.Assignee == _run!.HeroId && mission.Assignee >= 0)
        {
            who = Loc.T("나");
        }
        else if (mission.State == MissionState.Open && mission.OfferedTo >= 0)
        {
            who = mission.OfferedTo == _run.HeroId ? Loc.T("나에게") : Loc.F("{0}에게", Trim(_run.PersonName(mission.OfferedTo), 8));
        }

        return new[]
        {
            PeopleText.MissionName(mission.Kind), Trim(_run.MissionTarget(mission), 18), $"{mission.RewardSilver}, {mission.RewardFame}, {mission.Merit}", due, who,
            PeopleText.MissionStateName(mission.State),
        };
    }

    private void DescribeMission(CampaignWorld world, int f)
    {
        RemovePortrait();
        if (f < 0)
        {
            _detail!.Text = Loc.T("주인 없는 땅에는 임무판이 없다. 궁정이 다스리는 고을로 가면 그 조정의 임무판이 열린다.");
            return;
        }

        if (_selected < 0 || _selected >= _missions.Count)
        {
            _detail!.Text = Loc.T("내걸린 임무가 없다. 도적떼가 땅에 들거나, 적이 쳐들어오거나, 전쟁이 나면 조정이 임무를 내걸고, 틈틈이 심부름, 호위, 천거도 내건다.");
            return;
        }

        Mission mission = _missions[_selected];
        var text = new StringBuilder();
        text.Append(PeopleText.MissionName(mission.Kind)).Append(": ").Append(_run!.MissionTarget(mission));
        text.Append(Loc.T(", 보상 은 ")).Append(mission.RewardSilver).Append(Loc.T(", 명망 ")).Append(mission.RewardFame).Append(Loc.T(", 공적 ")).Append(mission.Merit);
        text.Append(", ").Append(world.Day - mission.IssuedDay).Append(Loc.T("일 전에 내걸림"));
        if (!mission.Closed)
        {
            text.Append(Loc.T(", 기한 ")).Append(Math.Max(0, mission.DueDay - world.Day)).Append(Loc.T("일"));
        }

        if (mission.Assignee >= 0)
        {
            text.Append(", ").Append(_run.PersonName(mission.Assignee)).Append(mission.State == MissionState.Taken ? Loc.T(" 진행 중") : $" ({PeopleText.MissionStateName(mission.State)})");
        }

        if (_run.QuestText(mission) is { } story)
        {
            text.Append('\n').Append(story);
        }

        text.Append('\n').Append(mission.Kind switch
        {
            MissionKind.HuntOutlaws => Loc.T("그 도적떼를 쫓아가 흩으면 완수. 현상금과 노획물은 따로 받는다."),
            MissionKind.DriveOut => Loc.T("침입자가 하나도 남지 않은 그 땅에 내 부대가 서 있으면 완수. 땅이 떨어지면 실패."),
            MissionKind.Courier => Loc.T("다른 곳에서 길을 떠나 기한 안에 그 땅에 닿으면 완수. 홀몸이면 지도 우클릭으로 이웃 고을씩 간다. 길손도 맡을 수 있다."),
            MissionKind.Escort => Loc.T("사람을 그만큼 거느린 부대로 그 땅에 닿으면 완수. 부대를 잃으면 실패. 길손도 맡을 수 있다."),
            MissionKind.DeliverRelief => ReliefDeliveryDescription(world, mission),
            MissionKind.Introduce => Loc.T("그 사람을 찾아가 길벗으로 삼고(E), 이 궁정의 세자리까지 데려가면 완수. 조정이 그 사람을 신하로 거둔다. 다른 궁정이 먼저 거두면 거둬진다."),
            _ => Loc.T("그 땅이 떨어지는 순간 내 부대가 그 땅에 서 있으면 완수. 화친이 맺어지면 거둬진다."),
        });
        Character? hero = _run.Hero;
        if (hero is not null && mission.Kind == MissionKind.DeliverRelief && mission.State == MissionState.Taken
            && mission.Assignee == hero.Id && world.Content.Oaths.FirstOrDefault(o => o.Kind == OathKind.ReliefDelivery) is { } vow
            && world.OathObstacle(hero, vow) is null)
        {
            text.Append('\n').Append(Loc.F("Y로 서약을 살펴본다. {0}을 지키면 보수 은 {1}이 추가 구호에 쓰인다.",
                vow.Names.Local(), mission.RewardSilver));
        }

        if (hero is not null && mission.State == MissionState.Open)
        {
            text.Append(' ').Append(world.TakeObstacle(hero, mission) switch
            {
                null when mission.OfferedTo == hero.Id && mission.Kind == MissionKind.DeliverRelief =>
                    Loc.T("나에게 온 구호 의뢰다. E로 맡을 수 있다."),
                null when mission.OfferedTo == hero.Id => Loc.T("지난 임무를 마친 나에게 이어진 임무다. E로 맡을 수 있다."),
                null => Loc.T("E로 맡을 수 있다."),
                "other" when mission.Kind == MissionKind.DeliverRelief => Loc.T("다른 사람에게 맡긴 구호다."),
                "other" => Loc.T("지난 임무를 마친 다른 사람에게 이어진 임무라 내가 맡을 수 없다."),
                "busy" => Loc.T("이미 맡은 임무가 있다."),
                "army" => Loc.T("부대를 이끌어야 맡을 수 있다."),
                "men" => Loc.F("사람이 모자란다 ({0}명 이상).", mission.Needs),
                "here" => Loc.T("이미 그 땅에 서 있다. 다른 곳에서 떠나야 한다."),
                "self" => Loc.T("내가 바로 그 사람이다."),
                "side" when mission.Public => Loc.T("포로, 아이, 길벗은 맡지 못하고, 이 궁정과 싸우는 쪽의 사람도 안 된다."),
                "side" => Loc.T("이 궁정을 섬기거나 의뢰를 받은 몸이어야 한다."),
                _ => string.Empty,
            });
        }

        _detail!.Text = text.ToString();
    }

    private bool HandleMissionKey(InputEventKey key, CampaignWorld world, int f, int selectedArmy)
    {
        if (key.Keycode is not (Key.E or Key.X))
        {
            return false;
        }

        if (_selected < 0 || _selected >= _missions.Count)
        {
            return true;
        }

        Mission mission = _missions[_selected];
        Character? actor = _run!.RulesCourt
            ? (selectedArmy >= 0 && world.ArmyById(selectedArmy) is { IsAlive: true } army && army.Faction == f ? world.CharacterById(army.General) : null)
            : _run.Hero;
        if (key.Keycode == Key.E)
        {
            if (actor is null)
            {
                Notice(_run.RulesCourt ? Loc.T("먼저 지도에서 장수가 이끄는 내 부대를 고른다") : Loc.T("영웅이 없다"));
                return true;
            }

            switch (world.TakeObstacle(actor, mission))
            {
                case "state":
                    Notice(Loc.T("이미 닫혔거나 다른 이가 맡은 임무다"));
                    break;
                case "other":
                    Notice(Loc.T("다른 사람에게 이어진 임무다"));
                    break;
                case "side":
                    Notice(_run.RulesCourt ? Loc.T("내 궁정의 장수만 보낼 수 있다") : Loc.T("이 궁정을 섬기거나 의뢰를 받은 몸이어야 한다"));
                    break;
                case "army":
                    Notice(_run.RulesCourt ? Loc.T("부대를 이끄는 장수여야 한다") : Loc.T("부대를 이끌어야 맡을 수 있다 (B로 사람을 모은다)"));
                    break;
                case "busy":
                    Notice(Loc.F("{0} 이미 임무를 맡고 있다", PeopleText.Topic(actor.Shown())));
                    break;
                case "men":
                    Notice(Loc.F("사람이 모자란다, {0}명 이상 거느려야 한다", mission.Needs));
                    break;
                case "here":
                    Notice(Loc.T("이미 그 땅에 서 있다, 다른 곳에서 떠나야 심부름이 된다"));
                    break;
                case "self":
                    Notice(Loc.T("내가 바로 그 사람이다, 천거는 다른 이가 한다"));
                    break;
                default:
                    _run.TakeMission(actor.Id, mission.Id);
                    Notice(Loc.F("{0} {1} 맡는다: {2}", PeopleText.Subject(actor.Shown()), PeopleText.Object(PeopleText.MissionName(mission.Kind)), _run.MissionTarget(mission)));
                    GameAudio.Play("bookOpen", -8f, 100);
                    break;
            }

            return true;
        }

        if (mission.State != MissionState.Taken)
        {
            Notice(Loc.T("진행 중인 임무만 내려놓을 수 있다"));
            return true;
        }

        Character? holder = world.CharacterById(mission.Assignee);
        bool mine = holder is not null && (_run.RulesCourt ? holder.Faction == f : holder.Id == _run.HeroId);
        if (!mine)
        {
            Notice(Loc.T("내가 맡은 임무가 아니다"));
            return true;
        }

        _run.AbandonMission(holder!.Id, mission.Id);
        Notice(Loc.F("{0} 내려놓는다, 조정이 조금 서운해한다", PeopleText.Object(PeopleText.MissionName(mission.Kind))));
        GameAudio.Play("bookClose", -8f, 100);
        return true;
    }

    private void CollectCourts(CampaignWorld world, int f)
    {
        _courts.Clear();
        for (int g = 0; g < world.Factions.Count; g++)
        {
            if (g != f)
            {
                _courts.Add(g);
            }
        }

        _courts.Sort((a, b) =>
        {
            int ra = world.StanceOf(f, a) == Stance.War ? 0 : world.StanceOf(f, a) == Stance.Alliance ? 1 : 2;
            int rb = world.StanceOf(f, b) == Stance.War ? 0 : world.StanceOf(f, b) == Stance.Alliance ? 1 : 2;
            return ra != rb ? ra.CompareTo(rb) : a.CompareTo(b);
        });
    }

    private static string Signed(int value) => value > 0 ? $"+{value}" : value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Offers between us and the court: "←화친 100" for one they made us, "동맹→" for one we made them.</summary>
    private string OffersWith(CampaignWorld world, int f, int g)
    {
        var parts = new List<string>();
        foreach (DiplomaticOffer offer in world.Offers)
        {
            if (offer.From == g && offer.To == f)
            {
                parts.Add($"←{PeopleText.ActionName(offer.Action)}{(offer.Silver > 0 ? " " + offer.Silver : string.Empty)}");
            }
            else if (offer.From == f && offer.To == g)
            {
                parts.Add($"{PeopleText.ActionName(offer.Action)}→");
            }
        }

        return parts.Count == 0 ? "—" : string.Join(" ", parts);
    }

    private string[] DiplomacyCells(CampaignWorld world, int f, int g)
    {
        int truce = world.TruceUntil(f, g) - world.Day;
        string stance = PeopleText.StanceName(world.StanceOf(f, g));
        if (world.AtWar(f, g))
        {
            stance += Loc.F(" {0}일째 {1}", world.Day - world.WarSince(f, g), Signed(world.WarScoreOf(f, g)));
        }

        return new[]
        {
            Trim(_run!.FactionName(g), 12), stance, Signed(world.OpinionOf(f, g)), Signed(world.OpinionOf(g, f)),
            truce > 0 ? Loc.F("{0}일", truce) : "—", world.Strength(g).ToString(System.Globalization.CultureInfo.InvariantCulture),
            world.WearinessOf(g).ToString(System.Globalization.CultureInfo.InvariantCulture), Trim(OffersWith(world, f, g), 14),
        };
    }

    private void DescribeCourt(CampaignWorld world, int f)
    {
        if (_selected < 0 || _selected >= _courts.Count)
        {
            _detail!.Text = Loc.T("다른 궁정이 없다.");
            RemovePortrait();
            return;
        }

        int g = _courts[_selected];
        Character? lord = world.RulerOf(g);
        if (lord is null)
        {
            RemovePortrait();
        }
        else if (_portraitOf != lord.Id || _portrait is null)
        {
            RemovePortrait();
            _portrait = PortraitArt.Framed(FaceArt.Of(_run!.World, lord) ?? (Texture2D?)PortraitArt.General(lord.Culture, PortraitSize), PortraitSize, _accent, new Vector2(10, HeaderHeight + VisibleRows * RowHeight - 3));
            AddChild(_portrait);
            _portraitOf = lord.Id;
        }

        var text = new StringBuilder();
        text.Append(_run!.FactionName(g)).Append(", ").Append(Loc.F("군주 {0}", lord is null ? Loc.T("공석") : lord.Shown()))
            .Append(", ").Append(PeopleText.StanceName(world.StanceOf(f, g)));
        if (world.AtWar(f, g))
        {
            text.Append(Loc.F(" ({0}일째)", world.Day - world.WarSince(f, g)));
            int ours = world.WarGoalOf(f, g);
            int theirs = world.WarGoalOf(g, f);
            text.Append('\n').Append(Loc.F("전쟁 점수 {0}, 우리 목표 {1}{2}, 저쪽 목표 {3}{4}",
                Signed(world.WarScoreOf(f, g)),
                _run.RegionName(ours), world.HoldsWarGoal(f, g) ? Loc.T(" (차지함)") : string.Empty,
                _run.RegionName(theirs), world.HoldsWarGoal(g, f) ? Loc.T(" (빼앗김)") : string.Empty));
            if (world.WarScoreOf(f, g) > 0)
            {
                var tribute = new DiplomaticOffer(-1, f, g, DiplomaticAction.DemandTribute, world.TributeAsked(f, g), -1, world.Day, world.Day + 1);
                var cession = new DiplomaticOffer(-1, f, g, DiplomaticAction.DemandCession, 0, -1, world.Day, world.Day + 1);
                text.Append('\n').Append(Loc.F("R 조공 은 {0}: {1}, L {2} 할양: {3}",
                    tribute.Silver, world.WouldAccept(tribute) ? Loc.T("받아들일 것이다") : Loc.T("아직 버틴다"),
                    _run.RegionName(ours), world.WouldAccept(cession) ? Loc.T("받아들일 것이다") : Loc.T("아직 버틴다")));
            }
        }
        else if (world.AtTruce(f, g))
        {
            text.Append(Loc.F(" (휴전 {0}일 남음)", world.TruceUntil(f, g) - world.Day));
        }

        text.Append(", ").Append(Loc.F("전력 {0} 대 우리 {1}", world.Strength(g), world.Strength(f)))
            .Append(", ").Append(Loc.F("피로 {0}", world.WearinessOf(g))).Append(world.Neighbours(f, g) ? Loc.T(", 국경을 맞댐") : Loc.T(", 멀리 떨어짐"));
        var allies = new List<string>();
        var enemies = new List<string>();
        for (int h = 0; h < world.Factions.Count; h++)
        {
            if (h == g)
            {
                continue;
            }

            if (world.Allied(g, h))
            {
                allies.Add(_run.FactionName(h));
            }
            else if (world.AtWar(g, h))
            {
                enemies.Add(_run.FactionName(h));
            }
        }

        text.Append('\n').Append(Loc.T("동맹: ")).Append(allies.Count == 0 ? Loc.T("없음") : string.Join(", ", allies))
            .Append(Loc.T(", 전쟁 중: ")).Append(enemies.Count == 0 ? Loc.T("없음") : string.Join(", ", enemies));
        foreach (DiplomaticOffer offer in world.Offers)
        {
            if (offer.From == g && offer.To == f)
            {
                text.Append('\n').Append(Loc.T("받은 제안: ")).Append(PeopleText.ActionName(offer.Action));
                if (offer.Action == DiplomaticAction.Ransom)
                {
                    text.Append(' ').Append(Loc.F("{0} 은 {1}", _run.PersonName(offer.Character), offer.Silver));
                }
                else if (offer.Silver > 0)
                {
                    text.Append(Loc.F(" (은 {0})", offer.Silver));
                }

                text.Append(", ").Append(Loc.F("{0}일 안에 Y 받아들임 / N 물리침, 조정의 판단: ", offer.ExpiresDay - world.Day)).Append(world.WouldAccept(offer) ? Loc.T("받을 만하다") : Loc.T("받을 이유가 없다"));
                break;
            }
        }

        _detail!.Text = text.ToString();
    }

    private bool HandleDiplomacyKey(InputEventKey key, CampaignWorld world, int f)
    {
        if (key.Keycode is not (Key.D or Key.P or Key.R or Key.L or Key.A or Key.B or Key.G or Key.Y or Key.N))
        {
            return false;
        }

        if (_selected < 0 || _selected >= _courts.Count)
        {
            return true;
        }

        int g = _courts[_selected];
        string them = _run!.FactionName(g);
        switch (key.Keycode)
        {
            case Key.D:
                if (world.AtWar(f, g))
                {
                    Notice(Loc.F("{0} 이미 전쟁 중이다", PeopleText.With(them)));
                }
                else if (world.AtTruce(f, g))
                {
                    Notice(Loc.F("{0} 휴전 중이다 ({1}일 남음)", PeopleText.With(them), world.TruceUntil(f, g) - world.Day));
                }
                else
                {
                    _run.Diplomacy(g, DiplomaticAction.DeclareWar);
                    Notice(Loc.F("{0}에 전쟁을 선포했다{1}", them, (world.Allied(f, g) ? Loc.T(", 동맹을 깨뜨렸다") : string.Empty)));
                    GameAudio.Play("drawKnife1", -6f, 100);
                }

                break;
            case Key.P:
                if (!world.AtWar(f, g))
                {
                    Notice(Loc.F("{0} 싸우고 있지 않다", PeopleText.With(them)));
                }
                else
                {
                    int silver = key.ShiftPressed ? Math.Min(200, world.Factions[f].Silver) : 0;
                    _run.Diplomacy(g, DiplomaticAction.OfferPeace, silver);
                    Notice(Loc.F("{0}에 화친을 청했다{1}, 사흘 안에 답이 온다", them, (silver > 0 ? Loc.F(", 은 {0}을 얹었다", silver) : string.Empty)));
                    GameAudio.Play("bookOpen", -8f, 100);
                }

                break;
            case Key.R:
            case Key.L:
                if (!world.AtWar(f, g) || world.WarScoreOf(f, g) <= 0)
                {
                    Notice(Loc.F("{0} 상대로 앞서 있지 않다, 조건은 이기고 있을 때만 내건다", them));
                }
                else if (key.Keycode == Key.L && !(world.WarGoalOf(f, g) is int goal && goal >= 0 && world.Regions[goal].Owner == g))
                {
                    Notice(Loc.T("목표한 땅은 이미 저쪽 손에 없다, 조공을 요구하라"));
                }
                else
                {
                    bool land = key.Keycode == Key.L;
                    _run.Diplomacy(g, land ? DiplomaticAction.DemandCession : DiplomaticAction.DemandTribute);
                    Notice(land
                        ? Loc.F("{0}에 {1} 할양을 요구했다, 사흘 안에 답이 온다", them, _run.RegionName(world.WarGoalOf(f, g)))
                        : Loc.F("{0}에 조공 은 {1}을 요구했다, 사흘 안에 답이 온다", them, world.TributeAsked(f, g)));
                    GameAudio.Play("drawKnife1", -10f, 100);
                }

                break;
            case Key.A:
                if (world.StanceOf(f, g) != Stance.Peace)
                {
                    Notice(world.Allied(f, g) ? Loc.F("{0} 이미 동맹이다", PeopleText.With(them)) : Loc.T("전쟁 중인 상대와는 동맹을 맺지 못한다"));
                }
                else
                {
                    _run.Diplomacy(g, DiplomaticAction.ProposeAlliance);
                    Notice(Loc.F("{0}에 동맹을 청했다, 호감이 높고 적을 함께 두어야 받아들인다", them));
                    GameAudio.Play("bookOpen", -8f, 100);
                }

                break;
            case Key.B:
                if (!world.Allied(f, g))
                {
                    Notice(Loc.F("{0} 동맹이 아니다", PeopleText.With(them)));
                }
                else
                {
                    _run.Diplomacy(g, DiplomaticAction.BreakAlliance);
                    Notice(Loc.F("{0}과의 동맹을 깨뜨렸다, 저쪽이 오래 기억할 것이다", them));
                    GameAudio.Play("bookClose", -8f, 100);
                }

                break;
            case Key.G:
                if (world.Factions[f].Silver < 100)
                {
                    Notice(Loc.T("은이 모자란다 (선물은 100)"));
                }
                else
                {
                    _run.Diplomacy(g, DiplomaticAction.SendGift, 100);
                    Notice(Loc.F("{0}에 은 100을 선물로 보냈다, 호감 +10", them));
                    GameAudio.PlayInterface("click", 3, -8f);
                }

                break;
            default:
            {
                DiplomaticOffer? offer = null;
                foreach (DiplomaticOffer pending in world.Offers)
                {
                    if (pending.From == g && pending.To == f)
                    {
                        offer = pending;
                        break;
                    }
                }

                if (offer is null)
                {
                    Notice(Loc.F("{0}에서 온 제안이 없다", them));
                }
                else
                {
                    bool accept = key.Keycode == Key.Y;
                    _run.AnswerOffer(offer.Id, accept);
                    Notice(accept ? Loc.F("{0}의 {1} 제안을 받아들였다", them, PeopleText.ActionName(offer.Action)) : Loc.F("{0}의 {1} 제안을 물리쳤다", them, PeopleText.ActionName(offer.Action)));
                    GameAudio.Play(accept ? "bookOpen" : "bookClose", -8f, 100);
                }

                break;
            }
        }

        return true;
    }

    private bool HandleTreasuryKey(InputEventKey key, CampaignWorld world, int f)
    {
        if (key.Keycode != Key.E)
        {
            return false;
        }

        if (_selected < 0 || _selected >= _treasury.Count)
        {
            return true;
        }

        Item item = _treasury[_selected];
        ItemDef def = world.ItemDefOf(item);
        Character? owner = world.CharacterById(item.Owner);
        if (owner is null || !owner.IsAlive || owner.Faction != f || owner.Post == CharacterPost.Prisoner)
        {
            Notice(Loc.T("내 사람이 쥔 물건만 입히고 벗긴다"));
        }
        else if (def.Slot == ItemSlot.Treasure)
        {
            Notice(Loc.T("보물은 지니는 것이지 입는 것이 아니다"));
        }
        else
        {
            _run!.EquipItem(item.Id, !item.Equipped);
            Notice(item.Equipped ? Loc.F("{0} {1} 벗는다", PeopleText.Subject(owner.Shown()), PeopleText.Object(def.Names.Local())) : Loc.F("{0} {1} 갖춘다", PeopleText.Subject(owner.Shown()), PeopleText.Object(def.Names.Local())));
            GameAudio.Play("metalClick", -6f, 100);
        }

        return true;
    }

    private static string Hint(Character person)
    {
        Ability best = person.BestAbility();
        string gift = best switch
        {
            Ability.Valour => Loc.T("앞장서 싸우는 장수감"),
            Ability.Wisdom => Loc.T("꾀를 내는 참모감"),
            Ability.Command => Loc.T("군을 이끄는 장수감"),
            Ability.Governance => Loc.T("땅을 다스리는 총독감"),
            _ => Loc.T("사람을 모으는 사신감"),
        };
        string temper = person.HasTrait(CharacterTrait.Loyal) ? Loc.T("한번 섬기면 떠나지 않는다")
            : person.HasTrait(CharacterTrait.Ambitious) ? Loc.T("큰 세력을 좇는다")
            : person.HasTrait(CharacterTrait.Greedy) ? Loc.T("은에 약하다")
            : person.HasTrait(CharacterTrait.Wanderer) ? Loc.T("한곳에 오래 있지 못한다")
            : person.HasTrait(CharacterTrait.Cruel) ? Loc.T("포로에게 모질다")
            : person.HasTrait(CharacterTrait.Kind) ? Loc.T("처형을 싫어한다")
            : person.HasTrait(CharacterTrait.Scholarly) ? Loc.T("해마다 지략이 는다")
            : Loc.T("무던한 성품이다");
        return $"{gift}. {temper}.";
    }

    private void RemovePortrait()
    {
        _portrait?.QueueFree();
        _portrait = null;
        _sprite?.QueueFree();
        _sprite = null;
        _portraitOf = -1;
    }

    private static string Trim(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
