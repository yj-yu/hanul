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
/// The town screen (저잣거리) of the hero's-rise mode: what the hero can do where they stand (taverns, markets, smithies,
/// temples, alleys and wilds), the people there and what to do with each, the gambling house, the hero's ventures and the
/// skills and log of the town life. Pure presentation: every action becomes a command through <see cref="CampaignRun"/>.
/// </summary>
public partial class TownPanel : Panel
{
    private const int PanelWidth = 612;
    private const int PanelHeight = 318;
    private const int HeaderHeight = 38;
    private const int RowHeight = 11;
    private const int VisibleRows = 14;
    private const int MarketShiftRow = int.MaxValue;
    private const int GeneralTechniqueRow = int.MaxValue - 2;
    private readonly List<GeneralTraining> _techniqueRows = new();
    private SkillDef? _trainingFilter;
    private string? _practiceTechnique;
    private GeneralTraining? _trainingComparison;
    private CampaignRun.PracticeAppointment? _presentedReadyPractice;

    private static string[] PageNames => new[] { Loc.T("할 일"), Loc.T("사람"), Loc.T("노름"), Loc.T("사업"), Loc.T("직업"), Loc.T("솜씨"), Loc.T("소식") };

    private static (string Title, int X)[][] Columns => new[]
    {
        new[] { (Loc.T("곳"), 10), (Loc.T("할 일"), 60), (Loc.T("시간"), 210), (Loc.C("col", "은"), 244), (Loc.T("가망"), 276), (Loc.T("얻는 것"), 312), (Loc.T("상태"), 500) },
        new[] { (Loc.T("이름"), 10), (Loc.T("자리"), 120), (Loc.T("세력"), 180), (Loc.T("명성"), 270), (Loc.T("사이"), 306), (Loc.T("성품"), 342), (Loc.T("능력"), 430) },
        new[] { (Loc.T("놀이"), 10), (Loc.T("방법"), 50), (Loc.T("판돈"), 380), (Loc.T("가망"), 420), (Loc.T("상태"), 460) },
        new[] { (Loc.T("사업"), 10), (Loc.T("고을"), 110), (Loc.T("단"), 196), (Loc.T("식구"), 220), (Loc.T("하루"), 256), (Loc.T("번 돈"), 292), (Loc.T("다음"), 340), (Loc.T("상태"), 470) },
        new[] { (Loc.T("직업"), 10), (Loc.T("칭호"), 76), (Loc.T("단"), 166), (Loc.T("녹봉"), 190), (Loc.T("다음 단"), 226), (Loc.T("상태"), 470) },
        new[] { (Loc.T("솜씨"), 10), (Loc.T("단"), 92), (Loc.T("숙련"), 118), (Loc.T("능력"), 180), (Loc.T("하는 일"), 210) },
        new[] { (Loc.T("때"), 10), (Loc.T("누가"), 80), (Loc.T("무슨 일"), 170) },
        new[] { (Loc.T("대할 일"), 10), (Loc.C("col", "은"), 140), (Loc.T("가망"), 172), (Loc.T("얻는 것"), 208), (Loc.T("상태"), 500) },
    };

    private enum Page
    {
        Deeds,
        People,
        Games,
        Ventures,
        Callings,
        Skills,
        News,
        Dealings,
    }

    private CampaignRun? _run;
    private Page _page;
    private int _selected;
    private int _scroll;
    private int _target = -1;
    private int _peopleSelected;
    private int _stake = 10;
    private int _pick = 1;
    private bool _cheat;
    private int _lastTick = -1;
    private Label? _title;
    private Label? _detail;
    private ScrollContainer? _detailScroll;
    private (int Hero, Page Page, int Row)? _detailScrollContext;
    private GeneralSkillIcon? _techniqueIcon;
    private Label? _result;
    private string? _techniqueNotice;
    private string? _techniqueNoticeSkill;
    private int _techniqueNoticeHero = -1;
    private Button? _viewTechniqueGrowth;
    private Label? _footer;
    private HFlowContainer? _actions;
    private string _actionsFor = string.Empty;
    private Button? _welcomeInn;
    private Venture? _innForWelcome;
    private MarketShiftQuote? _marketShiftOffer;
    private Button? _acceptMarketWork;
    private Label? _notice;
    private Panel? _highlight;
    private HBoxContainer? _tabs;
    private Tween? _tween;
    private readonly List<Label> _cells = new();
    private readonly List<int> _rows = new();
    private readonly List<string[]> _text = new();
    private LineEdit? _filter;
    private readonly List<Color> _tint = new();
    private double _noticeLeft;
    private Action? _returnToHero;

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

        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(388, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _tabs = new HBoxContainer { Position = new Vector2(PanelWidth - 26 - PageNames.Length * 34, 5), MouseFilter = MouseFilterEnum.Ignore };
        _tabs.AddThemeConstantOverride("separation", 2);
        _title.Size = new Vector2(_tabs.Position.X - _title.Position.X - 8, _title.Size.Y);
        _title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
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

        float below = HeaderHeight + VisibleRows * RowHeight + 6;
        _detailScroll = new ScrollContainer
        {
            Name = "TownDetailScroll",
            Position = new Vector2(12, below),
            Size = new Vector2(PanelWidth - 24, 62),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            MouseFilter = MouseFilterEnum.Ignore,
            MouseForcePassScrollEvents = false,
        };
        Widgets.StyleVerticalScroll(_detailScroll);
        _detail = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero);
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _detailScroll.AddChild(_detail);
        AddChild(_detailScroll);
        _techniqueIcon = new GeneralSkillIcon { Position = new Vector2(12, below + 2), Size = new Vector2(15, 15), Visible = false };
        AddChild(_techniqueIcon);
        _result = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, PanelHeight - 54), new Vector2(PanelWidth - 24, 24), UiPalette.Gold);
        _result.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _result.ClipText = true;
        AddChild(_result);
        _viewTechniqueGrowth = HotkeyButtons.Make(Loc.T("전투 기술 보기"));
        _viewTechniqueGrowth.Position = new Vector2(PanelWidth - 137, PanelHeight - 54);
        _viewTechniqueGrowth.Size = new Vector2(125, 21);
        _viewTechniqueGrowth.Hide();
        _viewTechniqueGrowth.Pressed += () =>
        {
            if (Visible && _viewTechniqueGrowth.Visible && _techniqueNoticeSkill is { } skill)
            {
                _techniqueNoticeSkill = null;
                FocusGeneralTechnique(skill);
            }
        };
        AddChild(_viewTechniqueGrowth);
        _footer = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(10, PanelHeight - 26), new Vector2(PanelWidth - 20, 24));
        _footer.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _footer.Visible = false;
        AddChild(_footer);
        _actions = PanelChrome.ActionBar(PanelWidth, PanelHeight);
        AddChild(_actions);
        _welcomeInn = HotkeyButtons.Make(Loc.T("숙박 대접"), keyCaption: "H");
        _welcomeInn.Position = new Vector2(132, PanelHeight - 27);
        _welcomeInn.Size = new Vector2(92, 16);
        _welcomeInn.Visible = false;
        _welcomeInn.Pressed += () =>
        {
            if (Visible && _page == Page.Ventures && _innForWelcome is { } inn && _run?.Hero is { IsAlive: true } host)
            {
                WelcomeInnVisitor(_run.World, host, inn);
            }
        };
        AddChild(_welcomeInn);
        _filter = PanelChrome.FilterField(PanelWidth, PanelHeight, () =>
        {
            _scroll = 0;
            _selected = 0;
            Refresh();
        });
        AddChild(_filter);
        PanelChrome.MakeDraggable(this, "town");
        AddChild(PanelChrome.CloseButton(PanelWidth, "T / Esc", () =>
        {
            CloseFromPlayer();
            GameAudio.Play("bookClose", -8f, 100);
        }));
        _acceptMarketWork = HotkeyButtons.Make(Loc.T("공동 근무 시작"), keyCaption: "Enter");
        _acceptMarketWork.Position = new Vector2(PanelWidth - 180, below + 30);
        _acceptMarketWork.Size = new Vector2(164, 18);
        _acceptMarketWork.Visible = false;
        _acceptMarketWork.Pressed += () =>
        {
            if (Visible && _page == Page.Dealings && Picked(out int row) && row == MarketShiftRow
                && _run?.Hero is { } hero && _run.World.CharacterById(_target) is { } other)
            {
                AcceptMarketShift(_run.World, hero, other);
            }
        };
        AddChild(_acceptMarketWork);
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(PanelWidth - 330, 20), new Vector2(320, 12), UiPalette.Gold, HorizontalAlignment.Right);
        AddChild(_notice);
        BuildMarketLedgers();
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

    /// <summary>Shows the panel for the run's hero, on a page by number (0 deeds .. 4 skills) when one is given.</summary>
    /// <summary>The venue the deeds page is narrowed to (a building the hero walked into), or null for every place in town.</summary>
    public string? VenueFilter { get; set; }

    public void Open(CampaignRun run, int page = -1)
    {
        _returnToHero = null;
        if (_run != run)
        {
            _run?.StopPracticeWait();
            _detailScrollContext = null;
            _presentedReadyPractice = null;
            _techniqueNotice = _techniqueNoticeSkill = null;
        }
        _run = run ?? throw new ArgumentNullException(nameof(run));
        bool wasOpen = Visible && _tween is null;
        Visible = true;
        if (page >= 0)
        {
            Turn((Page)Math.Clamp(page, 0, PageNames.Length - 1));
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

    /// <summary>Keeps a technique milestone beside the activity result until the player closes the town panel.</summary>
    internal void ShowTechniqueProgress(string message, string skill)
    {
        _techniqueNoticeHero = _run?.HeroId ?? -1;
        _techniqueNotice = message;
        _techniqueNoticeSkill = skill;
    }

    public void Close() => Close(animate: true);

    private void CloseFromPlayer()
    {
        Action? returnToHero = _returnToHero;
        Close(animate: returnToHero is null);
        returnToHero?.Invoke();
    }

    private void Close(bool animate)
    {
        _returnToHero = null;
        _run?.StopPracticeWait();
        _techniqueNotice = _techniqueNoticeSkill = null;
        _trainingJourneyCard?.Close();
        _journeySearch = null;
        _marketLedger?.Hide();
        VenueFilter = null;
        _trainingFilter = null;
        _practiceTechnique = null;
        _detailScrollContext = null;
        if (!Visible)
        {
            return;
        }

        _tween?.Kill();
        if (!animate)
        {
            HideTown();
            return;
        }

        PivotOffset = Size / 2;
        _tween = CreateTween().SetParallel();
        _tween.TweenProperty(this, "modulate:a", 0f, 0.10);
        _tween.TweenProperty(this, "scale", new Vector2(0.96f, 0.96f), 0.10);
        _tween.Chain().TweenCallback(Callable.From(HideTown));
    }

    private void HideTown()
    {
        Visible = false;
        Modulate = Colors.White;
        Scale = Vector2.One;
        _tween = null;
    }

    private void Turn(Page page)
    {
        _trainingJourneyCard?.Close();
        _run?.StopPracticeWait();
        _page = page;
        _trainingFilter = null;
        _practiceTechnique = null;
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

    /// <summary>Keys while the panel is open; returns true when the key was the panel's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        if (_trainingJourneyCard?.HandleKey(key) == true || PanelChrome.FocusFilter(key, _filter))
        {
            return true;
        }

        if (_run.Hero is not { IsAlive: true } hero)
        {
            Close();
            return key.Keycode is Key.T or Key.Escape;
        }

        if (HandleMarketLedgerKey(key))
        {
            return true;
        }

        CampaignWorld world = _run.World;
        switch (key.Keycode)
        {
            case Key.Pageup or Key.Pagedown when _detailScrollContext is not null && _detailScroll is { } detail:
                detail.ScrollVertical += (key.Keycode == Key.Pageup ? -1 : 1) * (int)detail.Size.Y;
                return true;
            case Key.Escape or Key.Backspace when _trainingFilter is not null:
                ContentId practice = _trainingFilter.Id;
                Turn(Page.Skills);
                Refresh();
                int choice = _techniqueRows.FindIndex(training => training.PracticeSkill.Id == practice);
                int trainingRow = _rows.IndexOf(GeneralTechniqueRow - Math.Max(0, choice));
                if (trainingRow >= 0)
                {
                    _selected = trainingRow;
                    Refresh();
                }
                return true;
            case Key.Escape or Key.Backspace when _page == Page.Dealings:
                Turn(Page.People);
                _selected = _peopleSelected;
                Refresh();
                return true;
            case Key.T or Key.Escape:
                CloseFromPlayer();
                GameAudio.Play("bookClose", -8f, 100);
                return true;
            case Key.Tab:
            {
                int at = _page == Page.Dealings ? (int)Page.People : (int)_page;
                Turn((Page)((at + (key.ShiftPressed ? PageNames.Length - 1 : 1)) % PageNames.Length));
                GameAudio.Play("bookFlip1", -10f, 60);
                Refresh();
                return true;
            }

            case Key.Up:
                _selected = Math.Max(0, _selected - 1);
                Refresh();
                return true;
            case Key.Down:
                _selected = Math.Min(Math.Max(0, _rows.Count - 1), _selected + 1);
                Refresh();
                return true;
            default:
                break;
        }

        return _page switch
        {
            Page.Deeds => DeedsKey(key, world, hero),
            Page.People => PeopleKey(key),
            Page.Dealings => DealingsKey(key, world, hero),
            Page.Games => GamesKey(key, world, hero),
            Page.Ventures => VenturesKey(key, world, hero),
            Page.Callings => CallingsKey(key, world, hero),
            Page.Skills => SkillsKey(key, world, hero),
            _ => key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3),
        };
    }

    private static bool Enter(InputEventKey key) => key.Keycode is Key.Enter or Key.KpEnter or Key.E;

    private bool Picked(out int row)
    {
        row = _selected >= 0 && _selected < _rows.Count ? _rows[_selected] : -1;
        return row >= 0;
    }

    /// <summary>Sends a command and, while the map stands still, runs one tick so it takes effect at once.</summary>
    private void Act(Action submit)
    {
        _lastTick = _run!.World.Tick;
        submit();
        if (!_run.Time.Running)
        {
            _run.StepOnce();
        }
    }

    private bool TogglePracticeWait()
    {
        if (!Visible || _page != Page.Deeds || _trainingFilter is null || _run is not { } run)
        {
            return false;
        }

        if (run.WaitingForPractice is not null)
        {
            run.StopPracticeWait();
        }
        else if (!Picked(out int lesson) || !run.WaitForPractice(lesson))
        {
            return false;
        }

        Refresh();
        return true;
    }

    private bool DeedsKey(InputEventKey key, CampaignWorld world, Character hero)
    {
        if (key is { Keycode: Key.X, CtrlPressed: false, ShiftPressed: false, AltPressed: false }
            && _trainingFilter is not null && Picked(out int planned) && _run!.CancelTrainingVisitHere(planned))
        {
            Notice(Loc.T("예정한 수련을 취소했다."));
            Refresh();
            return true;
        }

        if (key is { Keycode: Key.G, CtrlPressed: false, ShiftPressed: false, AltPressed: false }
            && Picked(out int blocked) && BlockedPlannedTraining(_run!, hero, blocked) is { } training)
        {
            OpenTrainingJourneyCard(_run!, hero, training);
            return true;
        }

        if (key is { Keycode: Key.W, CtrlPressed: false, ShiftPressed: false, AltPressed: false } && TogglePracticeWait())
        {
            return true;
        }

        if (Enter(key) && Picked(out int a))
        {
            ActivityDef def = world.ActivityList[a];
            string? why = world.ActivityObstacle(hero, def);
            if (why is null)
            {
                Act(() => _run!.DoActivity(def.Id));
                Notice(Loc.F("{0}, {1}시간", def.Names.Local(), def.Hours));
                GameAudio.Play(def.Cost > 0 ? "handleCoins1" : "click_002", -8f, 100);
            }
            else
            {
                Notice(ActivityStatus(world, hero, def, why));
                GameAudio.Play("error_001", -10f, 100);
            }

            return true;
        }

        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private bool PeopleKey(InputEventKey key)
    {
        if (Enter(key) && Picked(out int person))
        {
            _target = person;
            _peopleSelected = _selected;
            Turn(Page.Dealings);
            GameAudio.Play("bookFlip2", -10f, 80);
            Refresh();
            return true;
        }

        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private bool DealingsKey(InputEventKey key, CampaignWorld world, Character hero)
    {
        if (Enter(key) && Picked(out int i) && world.CharacterById(_target) is { } other)
        {
            if (i == MarketShiftRow)
            {
                AcceptMarketShift(world, hero, other);
                return true;
            }

            InteractionDef def = world.InteractionList[i];
            string? why = world.InteractionObstacle(hero, other, def);
            if (why is null)
            {
                Act(() => _run!.Interact(other.Id, def.Id));
                Notice(Loc.F("{0} 향해: {1}", PeopleText.Object(other.Shown()), def.Names.Local()));
                GameAudio.Play(def.Special is InteractionSpecial.Duel or InteractionSpecial.DeathDuel or InteractionSpecial.Spar ? "drawKnife1" : "select_001", -8f, 100);
            }
            else
            {
                Notice(LifeText.Obstacle(why));
                GameAudio.Play("error_001", -10f, 100);
            }

            return true;
        }

        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private void AcceptMarketShift(CampaignWorld world, Character hero, Character other)
    {
        if (_marketShiftOffer is not { } offer || world.QuoteMarketShift(hero, other) != offer)
        {
            Notice(Loc.T("공동 근무를 할 수 없다."));
            GameAudio.Play("error_001", -10f, 100);
            return;
        }

        Act(() => _run!.ShareMarketShift(offer));
        Notice(Loc.F("{0}시간, 각 {1}냥", offer.Hours, offer.Wage));
        GameAudio.Play("handleCoins1", -8f, 100);
    }

    private bool GamesKey(InputEventKey key, CampaignWorld world, Character hero)
    {
        int limit = Math.Max(1, Math.Min(world.StakeLimit(hero), hero.Silver));
        switch (key.Keycode)
        {
            case Key.Left or Key.Right:
            {
                int step = key.ShiftPressed ? 50 : _stake >= 50 ? 10 : 5;
                _stake = Math.Clamp(_stake + (key.Keycode == Key.Right ? step : -step), 1, limit);
                Refresh();
                return true;
            }

            case Key.Q:
                _pick = 1 - _pick;
                Refresh();
                return true;
            case Key.C:
                _cheat = !_cheat;
                Notice(_cheat ? Loc.F("속임수를 쓴다, 들킬 가망 {0}%", world.CheatCaughtChance(hero)) : Loc.T("정정당당하게 논다"));
                Refresh();
                return true;
            default:
                break;
        }

        if (Enter(key) && Picked(out int game))
        {
            string? why = world.GambleObstacle(hero, _stake);
            if (why is null)
            {
                int stake = _stake;
                int pick = _pick;
                bool cheat = _cheat;
                Act(() => _run!.Gamble((GambleGame)game, stake, pick, cheat));
                GameAudio.Play("handleCoins2", -6f, 100);
            }
            else
            {
                Notice(LifeText.Obstacle(why));
                GameAudio.Play("error_001", -10f, 100);
            }

            return true;
        }

        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private bool VenturesKey(InputEventKey key, CampaignWorld world, Character hero)
    {
        if (!Picked(out int row))
        {
            return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
        }

        // Rows of the hero's own ventures carry the venture id plus one, negated; founding rows the definition index.
        if (row >= VentureRowBase)
        {
            int id = row - VentureRowBase;
            Venture? venture = world.Ventures.FirstOrDefault(v => v.Id == id);
            if (venture is null)
            {
                return true;
            }

            if (key.Keycode == Key.H && world.IsInn(venture))
            {
                WelcomeInnVisitor(world, hero, venture);
                return true;
            }

            if (Enter(key))
            {
                string? why = world.VentureObstacle(hero, venture, selling: false);
                if (why is null)
                {
                    Act(() => _run!.RaiseVenture(id));
                    Notice(Loc.F("{0}을(를) 키운다 (은 {1})", world.VentureList[venture.Def].Names.Local(), world.RaiseCost(venture)));
                    GameAudio.Play("handleCoins1", -6f, 100);
                }
                else
                {
                    Notice(LifeText.Obstacle(why));
                }

                return true;
            }

            if (key.Keycode == Key.X)
            {
                string? why = world.VentureObstacle(hero, venture, selling: true);
                if (why is null)
                {
                    Act(() => _run!.SellVenture(id));
                    Notice(Loc.F("{0}을(를) 판다", world.VentureList[venture.Def].Names.Local()));
                    GameAudio.Play("handleCoins2", -6f, 100);
                }
                else
                {
                    Notice(LifeText.Obstacle(why));
                }

                return true;
            }
        }
        else if (Enter(key))
        {
            VentureDef def = world.VentureList[row];
            string? why = world.FoundObstacle(hero, def);
            if (why is null)
            {
                Act(() => _run!.FoundVenture(def.Id));
                Notice(Loc.F("{0}을(를) 연다 (은 {1})", def.Names.Local(), def.Cost));
                GameAudio.Play("confirmation_001", -6f, 100);
            }
            else
            {
                Notice(LifeText.Obstacle(why));
                GameAudio.Play("error_001", -10f, 100);
            }

            return true;
        }

        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private const int VentureRowBase = 1 << 20;

    private bool CallingsKey(InputEventKey key, CampaignWorld world, Character hero)
    {
        (int mine, _) = world.CallingOf(hero.Id);
        if (key.Keycode == Key.X && mine >= 0)
        {
            Act(() => _run!.LeaveCalling());
            Notice(Loc.F("{0}의 길을 그만둔다", world.CallingList[mine].Names.Local()));
            return true;
        }

        if (!Enter(key) || !Picked(out int c))
        {
            return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
        }

        CallingDef def = world.CallingList[c];
        if (c == mine)
        {
            string? why = world.ExamObstacle(hero);
            if (why is null)
            {
                Act(() => _run!.SitCallingExam());
                Notice(Loc.F("{0} 시험을 치른다, {1}시간", def.Names.Local(), CampaignWorld.ExamHours));
                GameAudio.Play("bookFlip2", -8f, 100);
            }
            else
            {
                Notice(LifeText.Obstacle(why));
                GameAudio.Play("error_001", -10f, 100);
            }

            return true;
        }

        string? not = world.TakeCallingObstacle(hero, def);
        if (not is null)
        {
            Act(() => _run!.TakeCalling(def.Id));
            Notice(Loc.F("{0}의 길에 들어선다", def.Names.Local()) + (mine >= 0 ? Loc.F(" ({0}은 그만둔다)", world.CallingList[mine].Names.Local()) : string.Empty));
            GameAudio.Play("confirmation_001", -6f, 100);
        }
        else
        {
            Notice(LifeText.Obstacle(not));
            GameAudio.Play("error_001", -10f, 100);
        }

        return true;
    }

    private void CollectCallings(CampaignWorld world, Character hero)
    {
        (int mine, int rank) = world.CallingOf(hero.Id);
        IReadOnlyList<CallingDef> all = world.CallingList;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < all.Count; i++)
            {
                if ((i == mine) != (pass == 0))
                {
                    continue;
                }

                CallingDef def = all[i];
                int at = i == mine ? rank : 0;
                string next = at + 1 < def.Ranks.Count
                    ? Loc.F("{0} (솜씨 {1}단{2}{3})", def.Ranks[at + 1].Names.Local(), def.Ranks[at + 1].SkillLevel,
                        def.Ranks[at + 1].MinFame > 0 ? Loc.F(", 명성 {0}", def.Ranks[at + 1].MinFame) : string.Empty,
                        def.Ranks[at + 1].Fee > 0 ? Loc.F(", 은 {0}", def.Ranks[at + 1].Fee) : string.Empty)
                    : Loc.T("끝");
                string? why = i == mine ? world.ExamObstacle(hero) : world.TakeCallingObstacle(hero, def);
                string state = i == mine ? (why is null ? Loc.T("시험 볼 수 있다") : LifeText.Obstacle(why)) : why is null ? Loc.T("얻을 수 있다") : LifeText.Obstacle(why);
                Color tint = i == mine ? UiPalette.GoldHi : StateTint(why);
                Row(i, tint, def.Names.Local(), def.Ranks[at].Names.Local(), i == mine ? (rank + 1).ToString() : "-", Loc.F("{0}냥", def.Ranks[at].Wage), next, state);
            }
        }
    }

    /// <summary>What the townsfolk of the town did lately, newest first.</summary>
    private void CollectNews(CampaignWorld world, int where)
    {
        if (world.SchoolLessonAt(where) is { } lesson)
        {
            Row(int.MaxValue, UiPalette.Jade, _run!.DayText(lesson.Day), _run.PersonName(lesson.Teacher),
                Loc.F("학당 수업, {0} 배움: {1} +1", _run.PersonName(lesson.Student), PeopleText.Ability(lesson.Ability)));
        }

        IReadOnlyList<LifeNote> news = world.TownNewsOf(where);
        for (int i = news.Count - 1; i >= 0; i--)
        {
            LifeNote note = news[i];
            string who = note.Kind is LifeNoteKind.Hardship or LifeNoteKind.Remembered ? Loc.T("고을") : world.CharacterById(note.Person)?.Shown() ?? Loc.T("누군가");
            Row(i, UiPalette.Cream, _run!.DayText(note.Tick / CampaignWorld.TicksPerDay), who, LifeText.Note(_run, note));
        }
    }

    private static string CallingDetail(CampaignWorld world, Character hero, CallingDef def)
    {
        var ranks = new List<string>();
        for (int r = 0; r < def.Ranks.Count; r++)
        {
            ranks.Add(Loc.F("{0}({1}냥)", def.Ranks[r].Names.Local(), def.Ranks[r].Wage));
        }

        var work = new List<string>();
        foreach (ActivityDef a in world.ActivityList)
        {
            if (a.Requires.Calling == def.Id)
            {
                work.Add(a.Requires.CallingRank > 0 ? $"{a.Names.Local()}({def.Ranks[Math.Min(a.Requires.CallingRank, def.Ranks.Count - 1)].Names.Local()})" : a.Names.Local());
            }
        }

        string exam = world.CallingOf(hero.Id).Calling >= 0 && world.CallingList[world.CallingOf(hero.Id).Calling] == def && world.ExamCheck(hero) is { } check
            ? Loc.F(", 다음 시험 가망 {0}%", world.CheckChance(hero, check))
            : string.Empty;
        return Loc.F("{0}\n{1}, 솜씨: {2}{3}\n하는 일: {4}", def.Text?.Local() ?? string.Empty, string.Join(" → ", ranks), LifeText.SkillName(world, def.Skill), exam, work.Count > 0 ? string.Join(", ", work) : "-");
    }

    /// <summary>Rebuilds the page from the world; cheap enough to run every frame while open.</summary>
    public void Refresh()
    {
        if (!Visible || _run is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        int previousActivity = _trainingFilter is not null && Picked(out int previousRow) ? previousRow : -1;
        _rows.Clear();
        _text.Clear();
        _tint.Clear();
        _innForWelcome = null;
        _marketShiftOffer = null;
        _trainingComparison = null;
        if (_run.Hero is not { IsAlive: true } hero)
        {
            _viewTechniqueGrowth!.Hide();
            _welcomeInn!.Visible = false;
            _title!.Text = Loc.T("저잣거리");
            PresentTownDetail(Loc.T("길 위의 영웅이 있어야 저잣거리를 거닐 수 있다."), null, null);
            Lay();
            return;
        }

        int where = world.LocationOf(hero);
        int heat = world.HeatOf(hero.Id);
        string state = world.IsJailed(hero) ? Loc.T(", 옥중") : world.IsBusy(hero) ? Loc.F(", {0}시간 바쁨", world.BusyHoursLeft(hero)) : string.Empty;
        (int calling, int rank) = world.CallingOf(hero.Id);
        string title = calling >= 0 ? ", " + world.CallingList[calling].Ranks[rank].Names.Local() : string.Empty;
        int repute = world.ReputeIn(hero.Id, where);
        string head = Loc.F("{0} 저잣거리, 은 {1}, 명성 {2}, 시름 {3}, 악명 {4}{5}{6}", _run.RegionName(where) + title, hero.Silver, hero.Fame, hero.Stress, heat, (heat >= CampaignWorld.WantedHeat ? Loc.T("(수배)") : string.Empty), state)
            + Loc.F(", 평판 {0} ({1:+0;-0;0})", LifeText.ReputeWord(repute), repute)
            + (LifeText.HardshipsOf(world, where, boons: false) is { Length: > 0 } hard ? Loc.F(", 재해: {0}", hard) : string.Empty)
            + (LifeText.HardshipsOf(world, where, boons: true) is { Length: > 0 } good ? Loc.F(", 경사: {0}", good) : string.Empty)
            + (LifeText.MemoryOf(world, where) is { Length: > 0 } memory ? Loc.F(", 민심: {0}", memory) : string.Empty);
        switch (_page)
        {
            case Page.Deeds:
                CollectDeeds(world, hero);
                break;
            case Page.People:
                CollectPeople(world, hero, where);
                break;
            case Page.Dealings:
                CollectDealings(world, hero);
                break;
            case Page.Games:
                CollectGames(world, hero);
                break;
            case Page.Ventures:
                CollectVentures(world, hero);
                break;
            case Page.Callings:
                CollectCallings(world, hero);
                break;
            case Page.News:
                CollectNews(world, where);
                break;
            default:
                CollectSkills(world, hero);
                break;
        }

        if (_page == Page.Deeds && _trainingFilter is { } practice)
        {
            head = Loc.F("{0} 수련", practice.Names.Local()) + $", {head}";
        }
        else if (VenueFilter is not null && _page == Page.Deeds)
        {
            head = $"{LifeText.Venue(VenueFilter)}, {head}";
        }

        _title!.Text = _page == Page.Dealings && world.CharacterById(_target) is { } other ? Loc.F("{0}, 사이 {1}, {2}", other.Shown(), other.RelationWith(hero.Id), head) : head;
        int retained = previousActivity >= 0 ? _rows.IndexOf(previousActivity) : -1;
        if (_page == Page.Deeds && _run.ReadyPractice is { } ready && _trainingFilter?.Id == ready.Skill
            && _presentedReadyPractice != ready)
        {
            int lessonRow = _rows.IndexOf(ready.Lesson);
            if (lessonRow >= 0)
            {
                retained = lessonRow;
                _presentedReadyPractice = ready;
                Notice(Loc.F("{0} 수련을 시작할 수 있습니다.", world.ActivityList[ready.Lesson].Names.Local()));
            }
            else if (_filter is { Text.Length: > 0 } search)
            {
                search.SetDeferred(LineEdit.PropertyName.Text, string.Empty);
            }
        }
        _selected = retained >= 0 ? retained : Math.Clamp(_selected, 0, Math.Max(0, _rows.Count - 1));
        if (_selected < _scroll)
        {
            _scroll = _selected;
        }
        else if (_selected >= _scroll + VisibleRows)
        {
            _scroll = _selected - VisibleRows + 1;
        }

        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _rows.Count - VisibleRows));
        bool hasRow = Picked(out int selectedRow);
        var training = _page == Page.Skills && hasRow ? TrainingAtRow(selectedRow) : null;
        bool techniqueSelected = training is not null;
        var travelTechnique = training ?? (_page == Page.Deeds && hasRow
            ? BlockedPlannedTraining(_run, hero, selectedRow) : null);
        bool travelTraining = travelTechnique is { NextPracticeLevel: > 0 }
            && TrainingJourneys(_run, hero, travelTechnique).Count > 0;
        bool scrollDetail = techniqueSelected || _page == Page.Deeds && _trainingFilter is not null && hasRow;
        PresentTownDetail(hasRow ? Detail(world, hero, selectedRow) : EmptyText(),
            training?.Signature.Kind,
            scrollDetail ? (hero.Id, _page, selectedRow) : null);
        _welcomeInn!.Visible = _innForWelcome is not null;
        string townResult = VenueFilter == "school" && world.SchoolLessonAt(where) is { } schoolLesson
            ? Loc.F("학당에서 {0} 지도, {1}: {2} +1", _run.PersonName(schoolLesson.Teacher),
                _run.PersonName(schoolLesson.Student), PeopleText.Ability(schoolLesson.Ability))
            : LatestNote(world, hero);
        if (hero.Id != _techniqueNoticeHero)
            _techniqueNotice = _techniqueNoticeSkill = null;
        bool viewTechnique = _page != Page.Skills && _techniqueNoticeSkill is not null
            && _run.AwaitingBattle is null && _run.AutoResolvingBattle is null && _run.StationaryTownOf(hero) >= 0;
        _viewTechniqueGrowth!.Visible = viewTechnique;
        _result!.Size = new Vector2(PanelWidth - (viewTechnique ? 154 : 24), 24);
        _result.Text = _techniqueNotice is { } technique && townResult.Length > 0
            ? $"{technique}\n{townResult}" : _techniqueNotice ?? townResult;
        ActivityDef? selectedActivity = _page == Page.Deeds && Picked(out int activityRow) ? world.ActivityList[activityRow] : null;
        bool canDoActivity = selectedActivity is not null && world.ActivityObstacle(hero, selectedActivity) is null;
        _footer!.Text = _page switch
        {
            Page.Deeds when _trainingFilter is not null && _run.WaitingForPractice is not null
                => Loc.T("↑↓ 고르기  /  W 대기 취소  /  Esc 솜씨로 돌아가기"),
            Page.Deeds when _trainingFilter is not null && selectedActivity is not null && _run.CanWaitForPractice(selectedActivity)
                => Loc.T("↑↓ 고르기  /  W 일이 끝날 때까지 대기  /  Esc 솜씨로 돌아가기"),
            Page.Deeds when _trainingFilter is not null && canDoActivity
                => Loc.T("↑↓ 고르기  /  Enter 수련하기  /  Esc 솜씨로 돌아가기"),
            Page.Deeds when _trainingFilter is not null => Loc.T("↑↓ 고르기  /  Esc 솜씨로 돌아가기"),
            Page.Deeds when !canDoActivity => Loc.T("↑↓ 고르기  /  Tab 다음 쪽  /  T/Esc 닫기"),
            Page.Deeds => Loc.T("↑↓ 고르기  /  Enter 하기  /  일마다 시간이 들고 솜씨가 붙는다  /  보라색은 죄가 되는 일 (악명이 쌓이면 포졸이 쫓는다)  /  Tab 다음 쪽  /  T 닫기"),
            Page.People => Loc.T("↑↓ 고르기  /  Enter 이 사람을 대한다 (사귀기, 선물, 겨루기, 결투, 가르침 청하기, 뇌물…)  /  Tab 다음 쪽  /  T/Esc 닫기"),
            Page.Dealings => Loc.T("↑↓ 고르기  /  Enter 하기  /  Esc 사람 목록으로  /  사이와 성품이 가망을 바꾼다"),
            Page.Games => Loc.T("↑↓ 놀이  /  ←→ 판돈 (Shift 50씩)  /  Q 고르기 바꾸기  /  C 속임수  /  Enter 한 판  /  판은 고을이 클수록 크다  /  Tab 다음 쪽"),
            Page.Callings => Loc.T("Enter 이 직업을 얻는다 / 내 직업이면 다음 단 시험  /  X 그만두기  /  단마다 칭호와 녹봉, 그 직업만 하는 일이 열리고 같은 솜씨의 가망이 커진다  /  Tab 다음 쪽"),
            Page.News => Loc.T("이 고을 사람들의 근래 소식  /  가장 새 소식이 위에  /  Tab 다음 쪽  /  T/Esc 닫기"),
            Page.Ventures => Loc.T("Enter 열기 / 키우기  /  X 팔기 (값의 절반)  /  사업은 날마다 은을 벌고, 죽으면 짝이나 맏이가 잇는다  /  Tab 다음 쪽"),
            Page.Skills when training is { Learned: false } potential
                && TrainingToFind(world, hero, potential) is not null => Loc.T("Enter 수련 찾기  /  Tab 다음 쪽  /  T/Esc 닫기"),
            Page.Skills when training is { Learned: true, Replaces: not null } loadout
                && CanToggleDefault(world, hero, loadout)
                => TechniqueActions(loadout, TrainingToFind(world, hero, loadout) is not null),
            Page.Skills when training is { Learned: true } signature
                && TrainingToFind(world, hero, signature) is not null => Loc.T("R 추가 수련 찾기  /  T/Esc 닫기"),
            Page.Skills when Picked(out int selectedLesson) && selectedLesson == TeaHouseLessonRow
                && _teaHouseOffer.HasValue => Loc.T("Enter 찻집 수업 듣기  /  Tab 다음 쪽  /  T/Esc 닫기"),
            _ => Loc.T("솜씨는 일을 할수록 오른다  /  단이 오르면 같은 일의 가망이 커지고 새 일이 열린다  /  Tab 다음 쪽  /  T/Esc 닫기"),
        };
        string actions = _returnToHero is not null && _trainingFilter is null && _page != Page.Dealings
            ? $"{_footer.Text}  /  {Loc.T("Esc 일과로 돌아가기")}" : _footer.Text;
        if (travelTraining)
            actions += $"  /  {Loc.T("G 다른 고을 수련 찾기")}";
        if (training is not null && TrainingDojo(world, hero, training) is not null)
            actions += $"  /  {Loc.T("H 도장 수련 보기")}";
        if (_page == Page.Deeds && _trainingFilter is not null && hasRow && selectedRow == _run.TrainingVisitHere())
            actions += $"  /  {Loc.T("X 수련 계획 취소")}";
        if (actions != _actionsFor)
        {
            _actionsFor = actions;
            PanelChrome.FillActions(_actions!, actions, (key, shift) =>
            {
                if (key == Key.W && !shift)
                    TogglePracticeWait();
                else
                    HotkeyButtons.Send(key, shift);
            }, "Tab", "T", "T/Esc");
        }

        _acceptMarketWork!.Visible = _page == Page.Dealings && _marketShiftOffer.HasValue && Picked(out int offerRow) && offerRow == MarketShiftRow;
        RefreshMarketLedgers(world, hero);
        Lay();
        PaintTabs();
    }

    private string EmptyText() => _page switch
    {
        Page.People => Loc.T("여기에는 말을 걸 만한 사람이 없다. 큰 고을이나 도읍에는 사람이 많다."),
        Page.Deeds when _trainingFilter is not null => Loc.T("조건에 맞는 수련이 없다."),
        Page.Deeds => Loc.T("여기서 할 수 있는 일이 없다."),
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

    private static Color StateTint(string? why) => why switch
    {
        null => UiPalette.Cream,
        "busy" or "encounter" => UiPalette.CreamLo,
        "silver" => UiPalette.Vermilion,
        _ => UiPalette.Muted,
    };

    private static string StateText(string? why) => why is null ? Loc.T("할 수 있다") : LifeText.Obstacle(why);

    private static string ActivityStatus(CampaignWorld world, Character hero, ActivityDef activity, string? why) => why switch
    {
        "busy" => Loc.F("다른 일이 끝나기까지 {0}시간", world.BusyHoursLeft(hero)),
        "silver" => Loc.F("은 {0} 부족", activity.Cost + activity.Requires.MinSilver - hero.Silver),
        _ => StateText(why),
    };

    internal static string PlannedTrainingStatus(CampaignWorld world, Character hero, ActivityDef activity, string? obstacle)
    {
        string status = ActivityStatus(world, hero, activity, obstacle);
        if (obstacle == "busy" && world.RequireObstacle(hero, activity.Requires, activity.Cost) is { } requirement)
            status += ", " + ActivityStatus(world, hero, activity, requirement);
        return status;
    }

    private void CollectDeeds(CampaignWorld world, Character hero)
    {
        IReadOnlyList<ActivityDef> all = world.ActivityList;
        SkillDef? practice = _trainingFilter;
        GeneralTraining? training = practice is not null
            && world.GeneralTrainingForPractice(hero, practice.Id, _practiceTechnique) is { NextPracticeLevel: > 0 } focused
            ? focused : null;
        _trainingComparison = training;
        int planned = practice is not null ? _run!.TrainingVisitHere() : -1;
        List<ActivityDef> offered = world.ActivitiesFor(hero);
        if (planned >= 0 && !offered.Contains(all[planned]))
            offered.Add(all[planned]);

        var choices = offered
            .Where(def => practice is not null ? def.PracticeGain(practice.Id).Max > 0 : VenueFilter is null || def.Venue == VenueFilter)
            .Select(def => (Def: def, Obstacle: world.ActivityObstacle(hero, def), Practice: training?.PreviewPractice(def)));
        var ranked = choices.OrderBy(choice => practice is not null && choice.Obstacle is not null)
            .ThenByDescending(choice => choice.Practice?.Milestone)
            .ThenByDescending(choice => choice.Practice is { Milestone: TechniqueMilestone.FurtherPractice } progress ? progress.MinimumGain : 0)
            .ThenBy(choice => choice.Practice.HasValue ? choice.Def.Hours : 0)
            .ThenBy(choice => choice.Practice.HasValue ? choice.Def.Cost : 0)
            .ThenBy(choice => VenueOrder(choice.Def.Venue))
            .ThenBy(choice => choice.Def.Id.Value, StringComparer.Ordinal);
        foreach (var (def, why, preview) in ranked)
        {
            int index = IndexOf(all, def);
            string chance = def.Check is { } check ? $"{world.CheckChance(hero, check)}%" : "-";
            string gains = practice is not null ? LifeText.TrainingGains(world, def, practice) : LifeText.Effects(world, def.Success);
            string result = why is null && training is not null && preview is { } resultPreview
                ? GeneralSkillText.PracticeResult(training, resultPreview)
                : index == planned ? PlannedTrainingStatus(world, hero, def, why) : ActivityStatus(world, hero, def, why);
            Color tint = why is not null ? StateTint(why)
                : def.Crime ? UiPalette.Plum
                : preview is { Milestone: TechniqueMilestone.Guaranteed } ? UiPalette.Jade : UiPalette.Cream;
            Row(index, tint, LifeText.Venue(def.Venue), def.Names.Local(), Loc.F("{0}시간", def.Hours),
                def.Cost > 0 ? def.Cost.ToString() : "-", chance, gains, result);
        }
    }

    private static readonly string[] Venues = { "tavern", "market", "smithy", "temple", "school", "yard", "office", "harbour", "alley", "wilds" };

    private static int VenueOrder(string venue)
    {
        int at = Array.IndexOf(Venues, venue);
        return at < 0 ? Venues.Length : at;
    }

    private static int IndexOf<T>(IReadOnlyList<T> list, T item)
        where T : class
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    private void CollectPeople(CampaignWorld world, Character hero, int where)
    {
        if (where < 0)
        {
            return;
        }

        int day = world.Day;
        IReadOnlyList<Character> people = world.People;
        var here = new List<Character>();
        for (int i = 0; i < people.Count; i++)
        {
            Character p = people[i];
            if (p.Id != hero.Id && p.IsAlive && p.IsAdultAt(day, world.DaysPerYear) && world.LocationOf(p) == where)
            {
                here.Add(p);
            }
        }

        foreach (Character p in here.OrderByDescending(p => p.Fame).ThenBy(p => p.Id))
        {
            int feeling = p.RelationWith(hero.Id);
            Color tint = feeling >= 30 ? UiPalette.Jade : feeling <= -30 ? UiPalette.Vermilion : UiPalette.Cream;
            Row(p.Id, tint, p.Shown(), PeopleText.Post(p.Post), p.Faction >= 0 ? _run!.FactionName(p.Faction) : "-", p.Fame.ToString(), LifeText.Signed(feeling), PeopleText.Traits(p), PeopleText.Abilities(p));
        }
    }

    private void CollectDealings(CampaignWorld world, Character hero)
    {
        if (world.CharacterById(_target) is not { } other)
        {
            return;
        }

        _marketShiftOffer = world.QuoteMarketShift(hero, other);
        if (_marketShiftOffer is { } offer)
        {
            Row(MarketShiftRow, UiPalette.Jade,
                offer.Returning ? Loc.T("장터에서 다시 일하기") : Loc.T("장터 공동 근무"), "-", "-",
                Loc.F("{0}시간, 각 {1}냥", offer.Hours, offer.Wage), StateText(null));
        }

        IReadOnlyList<InteractionDef> all = world.InteractionList;
        for (int i = 0; i < all.Count; i++)
        {
            InteractionDef def = all[i];
            string? why = world.InteractionObstacle(hero, other, def);
            if (why is "post")
            {
                continue;
            }

            bool rolls = def.Ability is not null || def.Special != InteractionSpecial.None;
            string chance = rolls ? $"{world.InteractionChance(hero, other, def)}%" : "-";
            Color tint = def.Special == InteractionSpecial.DeathDuel || def.Crime ? (why is null ? UiPalette.Vermilion : UiPalette.Muted) : StateTint(why);
            Row(i, tint, def.Names.Local(), def.Cost > 0 ? def.Cost.ToString() : "-", chance, LifeText.Effects(world, def.Success), StateText(why));
        }
    }

    private void CollectGames(CampaignWorld world, Character hero)
    {
        string? why = world.GambleObstacle(hero, _stake);
        int cheat = world.CheatCaughtChance(hero);
        string cheatText = _cheat ? Loc.F(", 속임수 (들킬 가망 {0}%)", cheat) : string.Empty;
        string oddEven = _pick == 1 ? Loc.T("홀") : Loc.T("짝");
        string highLow = _pick == 1 ? Loc.T("대 (8 이상)") : Loc.T("소 (6 이하)");
        Row(0, StateTint(why), Loc.T("홀짝"), Loc.F("주사위 둘의 합이 {0}{1}", oddEven, cheatText), _stake.ToString(), _cheat ? $"{100 - cheat}%" : "50%", StateText(why));
        Row(1, StateTint(why), Loc.T("대소"), Loc.F("주사위 둘의 합 {0}, 7은 판이 먹는다{1}", highLow, cheatText), _stake.ToString(), _cheat ? $"{100 - cheat}%" : "42%", StateText(why));
        int cards = world.CardsDrawn(hero);
        Row(2, StateTint(why), Loc.T("투전"), Loc.F("패 {0}장 중 가장 높은 것으로 판의 두 장 중 높은 것을 이긴다{1}", cards, cheatText), _stake.ToString(), _cheat ? $"{100 - cheat}%" : $"{CardOdds(cards)}%", StateText(why));
    }

    /// <summary>The odds in a hundred of beating the house's best of two cards (1..10) with the best of n cards.</summary>
    private static int CardOdds(int n)
    {
        int wins = 0;
        int total = 0;
        for (int mine = 1; mine <= 10; mine++)
        {
            int pMine = Pow(mine, n) - Pow(mine - 1, n);
            for (int house = 1; house <= 10; house++)
            {
                int pHouse = house * house - (house - 1) * (house - 1);
                total += pMine * pHouse;
                if (mine > house)
                {
                    wins += pMine * pHouse;
                }
            }
        }

        return total == 0 ? 0 : wins * 100 / total;

        static int Pow(int b, int e)
        {
            int r = 1;
            for (int i = 0; i < e; i++)
            {
                r *= b;
            }

            return r;
        }
    }

    private void CollectVentures(CampaignWorld world, Character hero)
    {
        foreach (Venture v in world.VenturesOf(hero.Id))
        {
            VentureDef def = world.VentureList[v.Def];
            string? why = world.VentureObstacle(hero, v, selling: false);
            string next = v.Level >= def.MaxLevel ? Loc.T("다 키움") : Loc.F("은 {0}", world.RaiseCost(v));
            Row(VentureRowBase + v.Id, UiPalette.GoldHi, def.Names.Local(), _run!.RegionName(v.Region), v.Level.ToString(), v.Members.ToString(), world.VentureIncome(v).ToString(), v.Earned.ToString(), next, why is null ? Loc.T("키울 수 있다") : LifeText.Obstacle(why));
        }

        IReadOnlyList<VentureDef> all = world.VentureList;
        for (int i = 0; i < all.Count; i++)
        {
            VentureDef def = all[i];
            string? why = world.FoundObstacle(hero, def);
            if (why is "venture")
            {
                continue;
            }

            Row(i, StateTint(why), def.Names.Local(), Loc.T("여기"), "-", "-", $"{def.Income}+", "-", Loc.F("은 {0}", def.Cost), why is null ? Loc.T("열 수 있다") : LifeText.Obstacle(why));
        }
    }

    private bool SkillsKey(InputEventKey key, CampaignWorld world, Character hero)
    {
        if ((Enter(key) || key.Keycode is Key.R or Key.G or Key.H) && Picked(out int row)
            && TrainingAtRow(row) is { } training)
        {
            SkillDef? local = TrainingToFind(world, hero, training);
            if (key.Keycode == Key.H && TrainingDojo(world, hero, training) is { } dojo)
            {
                Close();
                TrainingDojoRequested?.Invoke(dojo.Id, training.Signature.Id);
            }
            else if ((training.Learned ? key.Keycode == Key.R : Enter(key)) && local is { } practice)
            {
                ShowTechniquePractice(practice, training.Signature.Id);
            }
            else if (key.Keycode == Key.G)
            {
                OpenTrainingJourneyCard(_run!, hero, training);
            }
            else if (Enter(key) && training is { Learned: true, Replaces: not null } && CanToggleDefault(world, hero, training))
            {
                Act(() => _run!.SetGeneralTechnique(!training.Equipped));
                Refresh();
            }
            return true;
        }

        return TeaHouseLessonKey(key, world, hero);
    }

    internal void OpenGeneralTechnique(CampaignRun run, Action? returnToHero = null, string? skill = null)
    {
        Open(run, (int)Page.Skills);
        _returnToHero = returnToHero;
        FocusGeneralTechnique(skill);
    }

    private void FocusGeneralTechnique(string? skill)
    {
        if (_filter is { } search)
        {
            search.Text = string.Empty;
            search.ReleaseFocus();
        }

        Turn(Page.Skills);
        Refresh();
        int index = skill is null ? 0 : _techniqueRows.FindIndex(training => training.Signature.Id == skill);
        if (index >= 0 && _rows.IndexOf(GeneralTechniqueRow - index) is >= 0 and var row)
        {
            _selected = row;
            Refresh();
        }
    }

    internal void OpenBattlePractice(CampaignRun run, GeneralTraining training, ActivityDef lesson)
    {
        Open(run);
        ShowTechniquePractice(training.PracticeSkill, training.Signature.Id);
        int row = _rows.IndexOf(IndexOf(run.World.ActivityList, lesson));
        if (row >= 0)
        {
            _selected = row;
            Refresh();
        }
    }

    internal bool OpenReadyPractice(CampaignRun run, CampaignRun.PracticeAppointment ready)
    {
        if (run.ReadyPractice != ready || run.Hero is not { } hero || run.PracticeSkillOf(hero, ready.Lesson) is not { } practice)
        {
            return false;
        }

        Open(run);
        _presentedReadyPractice = null;
        ShowTechniquePractice(practice, run.PlannedTechniqueFor(ready.Lesson));
        return true;
    }

    internal bool OpenTrainingVisit(CampaignRun run, int lesson)
    {
        if (lesson < 0 || run.TrainingVisitHere() != lesson || run.Hero is not { } hero || run.PracticeSkillOf(hero, lesson) is not { } practice)
            return false;

        Open(run);
        _presentedReadyPractice = run.ReadyPractice;
        ShowTechniquePractice(practice, run.PlannedTechniqueFor(lesson));
        int row = _rows.IndexOf(lesson);
        if (row < 0)
            return false;
        _selected = row;
        Refresh();
        return true;
    }

    private void ShowTechniquePractice(SkillDef practice, string? technique = null)
    {
        Turn(Page.Deeds);
        _trainingFilter = practice;
        _practiceTechnique = technique;
        if (_filter is { } search)
        {
            search.Text = string.Empty;
            search.ReleaseFocus();
        }
        Refresh();
    }

    private static string TechniqueActions(GeneralTraining training, bool canPractise)
    {
        string use = training.Equipped ? Loc.T("Enter 기존 기술 쓰기") : Loc.T("Enter 수련 기술 쓰기");
        string practise = canPractise ? $"  /  {Loc.T("R 추가 수련 찾기")}" : string.Empty;
        return $"{use}{practise}  /  {Loc.T("T/Esc 닫기")}";
    }

    private static bool CanToggleDefault(CampaignWorld world, Character hero, GeneralTraining training) =>
        world.GeneralTrainingOf(hero)?.Technique == training.Technique;

    private static SkillDef? TrainingToFind(CampaignWorld world, Character hero, GeneralTraining? training = null) =>
        (training ?? world.GeneralTrainingOf(hero)) is { NextPracticeLevel: > 0 } candidate
        && world.ActivityList.Any(a => a.PracticeGain(candidate.PracticeSkill.Id).Max > 0
            && world.ActivityOffered(hero, a))
            ? candidate.PracticeSkill : null;

    private static DojoDef? TrainingDojo(CampaignWorld world, Character hero, GeneralTraining training) =>
        training.NextPracticeLevel <= 0 || hero.TravelTo >= 0 ? null
            : world.DojosAt(world.LocationOf(hero)).Select(index => world.DojoDefs[index])
                .FirstOrDefault(dojo => dojo.Curriculum?.Skill == training.PracticeSkill.Id && world.DojoPracticeOf(hero, dojo).HasValue);

    private void CollectSkills(CampaignWorld world, Character hero)
    {
        CollectTeaHouseLesson(world, hero);
        _techniqueRows.Clear();
        foreach (GeneralTraining training in world.GeneralTrainingOptionsOf(hero))
        {
            int row = GeneralTechniqueRow - _techniqueRows.Count;
            _techniqueRows.Add(training);
            int required = training.Technique.RequiredLevel;
            string rank = training.Learned ? training.Signature.Rank.ToString()
                : $"{Math.Min(training.Level, required)}/{required}";
            string status = training.Learned
                ? (training.Equipped ? Loc.T("사용 중") : Loc.T("습득"))
                : training.PracticeSkill.Names.Local();
            Row(row, training.Learned ? UiPalette.Cream : UiPalette.CreamLo,
                training.Technique.Skill.Names.Local(), rank, status, string.Empty,
                training.Technique.Skill.Description?.Local() ?? string.Empty);
        }

        IReadOnlyList<SkillDef> skills = world.SkillList;
        LifeRecord? record = world.LifeOf(hero.Id);
        for (int i = 0; i < skills.Count; i++)
        {
            SkillDef s = skills[i];
            int practice = record is not null && i < record.Practice.Length ? record.Practice[i] : 0;
            int level = LifeRecord.LevelOf(practice);
            string toward = level >= LifeRecord.MaxLevel ? Loc.T("최고") : $"{practice}/{LifeRecord.LevelPractice[level + 1]}";
            Row(i, level > 0 ? UiPalette.Cream : UiPalette.Muted, s.Names.Local(), level.ToString(), toward, LifeText.AbilityName(s.Ability), s.Text?.Local() ?? string.Empty);
        }
    }

    private GeneralTraining? TrainingAtRow(int row)
    {
        int index = GeneralTechniqueRow - row;
        return (uint)index < (uint)_techniqueRows.Count ? _techniqueRows[index] : null;
    }

    private void WelcomeInnVisitor(CampaignWorld world, Character hero, Venture inn)
    {
        if (world.InnWelcomeCandidate(hero, inn) is not { } guest)
        {
            Notice(Loc.T("지금 대접할 수 있는 길손이 없다"));
            return;
        }
        Act(() => _run!.WelcomeInnGuest(inn.Id, guest.Id));
        Notice(Loc.F("{0}에게 주막에서 묵을 자리를 내주었다", guest.Shown()));
    }

    private string InnGuestDetail(CampaignWorld world, Character hero, Venture inn)
    {
        string text = string.Empty;
        if (world.InnLastParty(inn) is { } party)
        {
            string guests = _run!.PersonName(party.Regular);
            if (party.Fellow >= 0)
            {
                guests += $", {_run.PersonName(party.Fellow)}";
            }

            text += party.Present ? Loc.F("\n지금 묵는 손님 {0}", guests) : Loc.F("\n지난 손님 {0}, {1}", guests, _run.DayText(party.Day));
        }

        if (world.InnExpectedGuest(inn) is { } expected)
        {
            text += Loc.F("\n먼저 대접한 길손 {0}", expected.Shown());
        }
        else if (world.InnWelcomeCandidate(hero, inn) is { } newGuest)
        {
            _innForWelcome = inn;
            text += Loc.F("\n오늘 찾아온 길손 {0}", newGuest.Shown());
        }

        return text;
    }

    private string Detail(CampaignWorld world, Character hero, int row)
    {
        switch (_page)
        {
            case Page.Deeds when row >= 0 && row < world.ActivityList.Count:
            {
                ActivityDef def = world.ActivityList[row];
                string text = def.Text is { } t ? LifeText.Fill(_run!, t.Local(), -1, world.LocationOf(hero)) : string.Empty;
                string needs = LifeText.Requirement(world, def.Requires);
                string check = def.Check is { } c ? Loc.F("\n판정: {0}{1} (어려움 {2}), 실패하면 {3}", LifeText.AbilityName(c.Ability), (c.Skill is not null ? "+" + LifeText.SkillName(world, c.Skill) : string.Empty), c.Difficulty, (def.Failure.Count > 0 ? LifeText.Effects(world, def.Failure) : Loc.T("헛걸음"))) : string.Empty;
                string details = $"{text}{check}{(needs.Length > 0 ? Loc.T("\n조건: ") + needs : string.Empty)}{(def.Crime ? Loc.T("\n죄가 되는 일이다: 남의 땅에서 하면 악명이 붙는다") : string.Empty)}";
                if (_trainingComparison is { } training)
                {
                    string forecast = GeneralSkillText.PracticeForecast(training, def);
                    string? obstacle = world.ActivityObstacle(hero, def);
                    string status = obstacle is null ? string.Empty
                        : (row == _run!.TrainingVisitHere() ? PlannedTrainingStatus(world, hero, def, obstacle)
                            : ActivityStatus(world, hero, def, obstacle)) + "\n";
                    return $"{status}{forecast}\n{details}";
                }

                return details;
            }

            case Page.People when world.CharacterById(row) is { } p:
            {
                string house = p.Spouse >= 0 && world.CharacterById(p.Spouse) is { } spouse ? Loc.F(", 짝 {0}", spouse.Shown()) : string.Empty;
                return Loc.F("{0}, {1}, 나이 {2}, 명성 {3}, 은 {4}{5}\n", p.Shown(), PeopleText.Post(p.Post), p.AgeAt(world.Day, world.DaysPerYear), p.Fame, p.Silver, house) +
                       Loc.F("성품 {0}, {1}, 나를 향한 마음 {2}\n솜씨: {3}", PeopleText.Traits(p), PeopleText.Abilities(p), LifeText.Signed(p.RelationWith(hero.Id)), LifeText.SkillsLine(world, p.Id));
            }

            case Page.Dealings when row == MarketShiftRow && _marketShiftOffer is { } offer
                && world.CharacterById(offer.Partner) is { } partner:
            {
                string who = PeopleText.With(partner.Shown());
                string work = offer.Returning
                    ? Loc.F("지난번 함께 일한 {0} 다시 일한다.", who)
                    : Loc.F("{0} 함께 장터 짐을 나른다.", who);
                return work + "\n" + Loc.F("고을 금고가 두 사람에게 각각 {0}냥을 지급한다.", offer.Wage);
            }
            case Page.Dealings when row >= 0 && row < world.InteractionList.Count:
            {
                InteractionDef def = world.InteractionList[row];
                string text = def.Text is { } t ? LifeText.Fill(_run!, t.Local(), _target, world.LocationOf(hero)) : string.Empty;
                string fail = def.Failure.Count > 0 ? Loc.T("\n잘못되면: ") + LifeText.Effects(world, def.Failure) : string.Empty;
                string special = def.Special switch
                {
                    InteractionSpecial.Duel => Loc.T("\n결투: 진 쪽이 명성을 잃고 흉터를 얻을 수 있다"),
                    InteractionSpecial.DeathDuel => Loc.T("\n생사결: 진 쪽은 죽는다. 그 핏줄이 원한을 품는다"),
                    InteractionSpecial.Teach => world.CharacterById(_target) is { } teacher && world.TeachableAbility(hero, teacher) is >= 0 and var ability ? Loc.F("\n배울 것: {0}", LifeText.AbilityName((Ability)ability)) : Loc.T("\n배울 것이 없다"),
                    _ => string.Empty,
                };
                return $"{text}{special}{fail}";
            }

            case Page.Games:
                return Loc.F("판돈 {0} (이 고을 한도 {1}), 이기면 판돈에서 열에 하나를 뗀 만큼 번다, 노름 솜씨 {2}단\n", _stake, world.StakeLimit(hero), world.SkillLevel(hero.Id, world.SkillIndex(GamblingId(world)))) +
                       Loc.T("속임수는 판정 없이 이기지만, 들키면 판돈을 잃고 악명과 시름이 붙고 이름이 깎인다.");
            case Page.Ventures when row >= VentureRowBase:
            {
                Venture? v = world.Ventures.FirstOrDefault(x => x.Id == row - VentureRowBase);
                if (v is null)
                {
                    return string.Empty;
                }

                VentureDef def = world.VentureList[v.Def];
                string facts = Loc.F("{0}\n{1}에 열었다, {2}/{3}단, 식구 {4}, 하루 {5}냥, 지금까지 {6}냥", def.Text?.Local() ?? def.Names.Local(), _run!.DayText(v.FoundedDay), v.Level, def.MaxLevel, v.Members, world.VentureIncome(v), v.Earned);
                string guests = world.IsInn(v) ? InnGuestDetail(world, hero, v).TrimStart() : string.Empty;
                return guests.Length > 0 ? $"{guests}\n{facts}" : facts;
            }

            case Page.Ventures when row >= 0 && row < world.VentureList.Count:
            {
                VentureDef def = world.VentureList[row];
                string needs = LifeText.Requirement(world, def.Requires);
                string extra = (def.PerDevelopment > 0 ? Loc.T(", 고을 개발에 따라 더") : string.Empty) + (def.PerTenMembers > 0 ? Loc.T(", 식구가 늘면 더") : string.Empty) + (def.Fame > 0 ? Loc.F(", 열흘마다 명성 +{0}", def.Fame) : string.Empty) + (def.Heat > 0 ? Loc.F(", 열흘마다 악명 +{0}", def.Heat) : string.Empty);
                return Loc.F("{0}\n하루 {1}냥부터{2}{3}{4}", def.Text?.Local() ?? string.Empty, def.Income, extra, (def.Skill is not null ? Loc.F(", {0} 솜씨가 수입을 키운다", LifeText.SkillName(world, def.Skill)) : string.Empty), (needs.Length > 0 ? Loc.T("\n조건: ") + needs : string.Empty));
            }

            case Page.Callings when row >= 0 && row < world.CallingList.Count:
                return CallingDetail(world, hero, world.CallingList[row]);
            case Page.News:
                return Loc.T("고을 사람들도 저마다 직업을 얻고, 시험을 보고, 가게를 연다. 오랜만에 돌아오면 그새 달라진 것이 보인다.");
            case Page.Skills when row == TeaHouseLessonRow && _teaHouseOffer is { } lesson:
                return TeaHouseLessonDetail(world, lesson);
            case Page.Skills when TrainingAtRow(row) is { } training:
                return GeneralTechniqueDetail(world, hero, training);
            case Page.Skills:
                return Loc.T("지난 일: ") + string.Join(" / ", world.LifeNotes.Where(n => n.Person == hero.Id).Reverse().Take(3).Select(n => LifeText.Note(_run!, n)));
            default:
                return string.Empty;
        }
    }

    private void PresentTownDetail(string text, GeneralSkillKind? kind, (int Hero, Page Page, int Row)? context)
    {
        _techniqueIcon!.Visible = kind.HasValue;
        _techniqueIcon.SetKind(kind);
        int inset = kind.HasValue ? 20 : 0;
        var scroll = _detailScroll!;
        scroll.Position = new Vector2(12 + inset, scroll.Position.Y);
        scroll.Size = new Vector2(PanelWidth - 24 - inset, scroll.Size.Y);
        scroll.VerticalScrollMode = context.HasValue ? ScrollContainer.ScrollMode.Auto : ScrollContainer.ScrollMode.Disabled;
        scroll.MouseFilter = context.HasValue ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        if (_detail!.Text != text)
            _detail.Text = text;
        if (_detailScrollContext != context)
        {
            _detailScrollContext = context;
            scroll.ScrollVertical = 0;
        }
    }

    private string GeneralTechniqueDetail(CampaignWorld world, Character hero, GeneralTraining training)
    {
        if (!training.Learned)
        {
            string requirement = training.Level >= training.Technique.RequiredLevel
                ? Loc.F("{0} 수련을 한 번 더 하면 배운다.", training.PracticeSkill.Names.Local())
                : Loc.F("{0} {1}단에 익힌다.", training.PracticeSkill.Names.Local(), training.Technique.RequiredLevel);
            string aptitude = world.FacetName(training.Aptitude) is { } facet
                ? Loc.F("{0} 성향과 어울리는 기술이다.", facet.Names.Local())
                : string.Empty;
            string progress = GeneralSkillText.PracticeProgress(training);
            string availability = TrainingDojo(world, hero, training) is { } dojo
                ? Loc.F("{0}에서도 수련할 수 있다.", dojo.Names.Local()) + " "
                : TrainingToFind(world, hero, training) is null ? Loc.T("이 고을에는 지금 맞는 수련이 없다.") + " " : string.Empty;
            string incumbent = training.Replaces is { } existing
                ? "\n" + Loc.F("현재 전투 {0}번 칸", training.Slot + 1) + "  /  " + LoadoutLine(existing)
                : string.Empty;
            return $"{aptitude} {requirement} {progress}\n{LoadoutLine(training.Signature)}{incumbent}\n{availability}{training.Technique.TrainingHint.Local()}";
        }

        string mastery = GeneralSkillText.MasteryProgress(training);
        string flourish = GeneralSkillText.Flourish(training.Signature);
        if (flourish.Length > 0)
            mastery = $"{mastery}. {flourish}";

        GeneralSkill chosen = training.Equipped ? training.Signature : training.Replaces ?? training.Signature;
        string active = CanToggleDefault(world, hero, training)
            ? Loc.F("전투 {0}번 칸에서 ‘{1}’ 사용 중", training.Slot + 1, chosen.Names.Local())
            : Loc.F("출전 전에 고르면 {0}번 칸에 장착된다.", training.Slot + 1);
        string comparison = training.Replaces is { } culture ? $"\n{LoadoutLine(culture)}" : string.Empty;
        string next = GeneralSkillText.NextMasteryEffects(training);
        string forecast = next.Length == 0 ? string.Empty : $"\n{next}";
        string fieldLesson = _run!.RecentBattlePractice(hero, training) is { } last
            ? "\n" + Loc.F("지난 실전, {0}에서 {1}회 중 {2}회 효과", _run.RegionName(last.Review.Region), last.Use.Casts, last.Use.EffectiveCasts)
            : string.Empty;
        return $"{active}\n{mastery}{forecast}\n{LoadoutLine(training.Signature)}{comparison}{fieldLesson}";

        static string LoadoutLine(GeneralSkill skill) =>
            $"{skill.Names.Local()}  /  {GeneralSkillText.Effect(skill)}  /  {GeneralSkillText.Terms(skill)}";
    }

    private static ContentId GamblingId(CampaignWorld world)
    {
        foreach (SkillDef s in world.SkillList)
        {
            if (s.Role == "gambling")
            {
                return s.Id;
            }
        }

        return world.SkillList.Count > 0 ? world.SkillList[0].Id : default;
    }

    /// <summary>The newest line of the hero's town life since the last action from this panel, or the newest at all.</summary>
    private string LatestNote(CampaignWorld world, Character hero)
    {
        IReadOnlyList<LifeNote> notes = world.LifeNotes;
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            if (notes[i].Person == hero.Id)
            {
                string fresh = notes[i].Tick >= _lastTick && _lastTick >= 0 ? "▶ " : string.Empty;
                return fresh + LifeText.Note(_run!, notes[i]);
            }
        }

        return string.Empty;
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
            header.Text = !used ? string.Empty : (_trainingComparison is not null, c) switch
            {
                (true, 4) => Loc.T("성공률"),
                (true, 6) => Loc.T("수련 결과"),
                _ => columns[c].Title,
            };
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

        _highlight!.Visible = _rows.Count > 0;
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

        int shown = _page == Page.Dealings ? (int)Page.People : (int)_page;
        for (int i = 0; i < _tabs.GetChildCount(); i++)
        {
            var box = _tabs.GetChild<PanelContainer>(i);
            bool on = i == shown;
            box.AddThemeStyleboxOverride("panel", UiKit.Box(on ? "tab_active" : "tab", 1));
            box.GetChild<Label>(0).AddThemeColorOverride("font_color", on ? UiPalette.OnGold : UiPalette.Muted);
        }
    }
}
