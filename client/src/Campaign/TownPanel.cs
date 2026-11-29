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

    private static readonly string[] PageNames = { "할 일", "사람", "노름", "사업", "직업", "솜씨" };

    private static readonly (string Title, int X)[][] Columns =
    {
        new[] { ("곳", 10), ("할 일", 60), ("시간", 210), ("은", 244), ("가망", 276), ("얻는 것", 312), ("상태", 500) },
        new[] { ("이름", 10), ("자리", 120), ("세력", 180), ("명성", 270), ("사이", 306), ("성품", 342), ("능력", 430) },
        new[] { ("놀이", 10), ("방법", 50), ("판돈", 380), ("가망", 420), ("상태", 460) },
        new[] { ("사업", 10), ("고을", 110), ("단", 196), ("식구", 220), ("하루", 256), ("번 돈", 292), ("다음", 340), ("상태", 470) },
        new[] { ("직업", 10), ("칭호", 76), ("단", 166), ("녹봉", 190), ("다음 단", 226), ("상태", 470) },
        new[] { ("솜씨", 10), ("단", 92), ("숙련", 118), ("능력", 180), ("하는 일", 210) },
        new[] { ("대할 일", 10), ("은", 140), ("가망", 172), ("얻는 것", 208), ("상태", 500) },
    };

    private enum Page
    {
        Deeds,
        People,
        Games,
        Ventures,
        Callings,
        Skills,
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
    private Label? _result;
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

        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(388, 14), UiPalette.GoldHi);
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

        float below = HeaderHeight + VisibleRows * RowHeight + 6;
        _detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, below), new Vector2(PanelWidth - 24, 62));
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detail.ClipText = true;
        AddChild(_detail);
        _result = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, PanelHeight - 54), new Vector2(PanelWidth - 24, 24), UiPalette.Gold);
        _result.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _result.ClipText = true;
        AddChild(_result);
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

    /// <summary>Shows the panel for the run's hero, on a page by number (0 deeds .. 5 skills) when one is given.</summary>
    public void Open(CampaignRun run, int page = -1)
    {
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

    private void Turn(Page page)
    {
        _page = page;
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

        if (_run.Hero is not { IsAlive: true } hero)
        {
            Close();
            return key.Keycode is Key.T or Key.Escape;
        }

        CampaignWorld world = _run.World;
        switch (key.Keycode)
        {
            case Key.Escape or Key.Backspace when _page == Page.Dealings:
                Turn(Page.People);
                _selected = _peopleSelected;
                Refresh();
                return true;
            case Key.T or Key.Escape:
                Close();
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
        if (_run.Speed <= 0)
        {
            _run.StepOnce();
        }
    }

    private bool DeedsKey(InputEventKey key, CampaignWorld world, Character hero)
    {
        if (Enter(key) && Picked(out int a))
        {
            ActivityDef def = world.ActivityList[a];
            string? why = world.ActivityObstacle(hero, def);
            if (why is null)
            {
                Act(() => _run!.DoActivity(def.Id));
                Notice($"{def.Names.Ko} · {def.Hours}시간");
                GameAudio.Play(def.Cost > 0 ? "handleCoins1" : "click_002", -8f, 100);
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
            InteractionDef def = world.InteractionList[i];
            string? why = world.InteractionObstacle(hero, other, def);
            if (why is null)
            {
                Act(() => _run!.Interact(other.Id, def.Id));
                Notice($"{PeopleText.Object(other.Name)} 향해: {def.Names.Ko}");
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
                Notice(_cheat ? $"속임수를 쓴다 · 들킬 가망 {world.CheatCaughtChance(hero)}%" : "정정당당하게 논다");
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

            if (Enter(key))
            {
                string? why = world.VentureObstacle(hero, venture, selling: false);
                if (why is null)
                {
                    Act(() => _run!.RaiseVenture(id));
                    Notice($"{world.VentureList[venture.Def].Names.Ko}을(를) 키운다 (은 {world.RaiseCost(venture)})");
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
                    Notice($"{world.VentureList[venture.Def].Names.Ko}을(를) 판다");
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
                Notice($"{def.Names.Ko}을(를) 연다 (은 {def.Cost})");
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
            Notice($"{world.CallingList[mine].Names.Ko}의 길을 그만둔다");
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
                Notice($"{def.Names.Ko} 시험을 치른다 · {CampaignWorld.ExamHours}시간");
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
            Notice($"{def.Names.Ko}의 길에 들어선다" + (mine >= 0 ? $" ({world.CallingList[mine].Names.Ko}은 그만둔다)" : string.Empty));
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
                    ? $"{def.Ranks[at + 1].Names.Ko} (솜씨 {def.Ranks[at + 1].SkillLevel}단{(def.Ranks[at + 1].MinFame > 0 ? $"·명성 {def.Ranks[at + 1].MinFame}" : string.Empty)}{(def.Ranks[at + 1].Fee > 0 ? $"·은 {def.Ranks[at + 1].Fee}" : string.Empty)})"
                    : "끝";
                string? why = i == mine ? world.ExamObstacle(hero) : world.TakeCallingObstacle(hero, def);
                string state = i == mine ? (why is null ? "시험 볼 수 있다" : LifeText.Obstacle(why)) : why is null ? "얻을 수 있다" : LifeText.Obstacle(why);
                Color tint = i == mine ? UiPalette.GoldHi : StateTint(why);
                Row(i, tint, def.Names.Ko, def.Ranks[at].Names.Ko, i == mine ? (rank + 1).ToString() : "-", $"{def.Ranks[at].Wage}냥", next, state);
            }
        }
    }

    private static string CallingDetail(CampaignWorld world, Character hero, CallingDef def)
    {
        var ranks = new List<string>();
        for (int r = 0; r < def.Ranks.Count; r++)
        {
            ranks.Add($"{def.Ranks[r].Names.Ko}({def.Ranks[r].Wage}냥)");
        }

        var work = new List<string>();
        foreach (ActivityDef a in world.ActivityList)
        {
            if (a.Requires.Calling == def.Id)
            {
                work.Add(a.Requires.CallingRank > 0 ? $"{a.Names.Ko}({def.Ranks[Math.Min(a.Requires.CallingRank, def.Ranks.Count - 1)].Names.Ko})" : a.Names.Ko);
            }
        }

        string exam = world.CallingOf(hero.Id).Calling >= 0 && world.CallingList[world.CallingOf(hero.Id).Calling] == def && world.ExamCheck(hero) is { } check
            ? $" · 다음 시험 가망 {world.CheckChance(hero, check)}%"
            : string.Empty;
        return $"{def.Text?.Ko ?? string.Empty}\n{string.Join(" → ", ranks)} · 솜씨: {LifeText.SkillName(world, def.Skill)}{exam}\n하는 일: {(work.Count > 0 ? string.Join(", ", work) : "-")}";
    }

    /// <summary>Rebuilds the page from the world; cheap enough to run every frame while open.</summary>
    public void Refresh()
    {
        if (!Visible || _run is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        _rows.Clear();
        _text.Clear();
        _tint.Clear();
        if (_run.Hero is not { IsAlive: true } hero)
        {
            _title!.Text = "저잣거리";
            _detail!.Text = "길 위의 영웅이 있어야 저잣거리를 거닐 수 있다.";
            Lay();
            return;
        }

        int where = world.LocationOf(hero);
        int heat = world.HeatOf(hero.Id);
        string state = world.IsJailed(hero) ? " · 옥중" : world.IsBusy(hero) ? $" · {world.BusyHoursLeft(hero)}시간 바쁨" : string.Empty;
        (int calling, int rank) = world.CallingOf(hero.Id);
        string title = calling >= 0 ? $" · {world.CallingList[calling].Ranks[rank].Names.Ko}" : string.Empty;
        string head = $"{_run.RegionName(where)} 저잣거리{title} · 은 {hero.Silver} · 명성 {hero.Fame} · 시름 {hero.Stress} · 악명 {heat}{(heat >= CampaignWorld.WantedHeat ? "(수배)" : string.Empty)}{state}";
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
            default:
                CollectSkills(world, hero);
                break;
        }

        _title!.Text = _page == Page.Dealings && world.CharacterById(_target) is { } other ? $"{other.Name} · 사이 {other.RelationWith(hero.Id)} · {head}" : head;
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
        _detail!.Text = _rows.Count == 0 ? EmptyText() : Detail(world, hero, _rows[_selected]);
        _result!.Text = LatestNote(world, hero);
        _footer!.Text = _page switch
        {
            Page.Deeds => "↑↓ 고르기 · Enter 하기 · 일마다 시간이 들고 솜씨가 붙는다 · 보라색은 죄가 되는 일 (악명이 쌓이면 포졸이 쫓는다) · Tab 다음 쪽 · T 닫기",
            Page.People => "↑↓ 고르기 · Enter 이 사람을 대한다 (사귀기, 선물, 겨루기, 결투, 가르침 청하기, 뇌물…) · Tab 다음 쪽 · T/Esc 닫기",
            Page.Dealings => "↑↓ 고르기 · Enter 하기 · Esc/Backspace 사람 목록으로 · 사이와 성품이 가망을 바꾼다",
            Page.Games => "↑↓ 놀이 · ←→ 판돈 (Shift 50씩) · Q 고르기 바꾸기 · C 속임수 · Enter 한 판 · 판은 고을이 클수록 크다 · Tab 다음 쪽",
            Page.Callings => "Enter 이 직업을 얻는다 / 내 직업이면 다음 단 시험 · X 그만두기 · 단마다 칭호와 녹봉, 그 직업만 하는 일이 열리고 같은 솜씨의 가망이 커진다 · Tab 다음 쪽",
            Page.Ventures => "Enter 열기 / 키우기 · X 팔기 (값의 절반) · 사업은 날마다 은을 벌고, 죽으면 짝이나 맏이가 잇는다 · Tab 다음 쪽",
            _ => "솜씨는 일을 할수록 오른다 · 단이 오르면 같은 일의 가망이 커지고 새 일이 열린다 · Tab 다음 쪽 · T/Esc 닫기",
        };
        Lay();
        PaintTabs();
    }

    private string EmptyText() => _page switch
    {
        Page.People => "여기에는 말을 걸 만한 사람이 없다. 큰 고을이나 도읍에는 사람이 많다.",
        Page.Deeds => "여기서 할 수 있는 일이 없다.",
        _ => string.Empty,
    };

    private void Row(int id, Color tint, params string[] cells)
    {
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

    private static string StateText(string? why) => why is null ? "할 수 있다" : LifeText.Obstacle(why);

    private void CollectDeeds(CampaignWorld world, Character hero)
    {
        IReadOnlyList<ActivityDef> all = world.ActivityList;
        List<ActivityDef> open = world.ActivitiesFor(hero);
        foreach (ActivityDef def in open.OrderBy(d => VenueOrder(d.Venue)).ThenBy(d => d.Id.Value, StringComparer.Ordinal))
        {
            int index = IndexOf(all, def);
            string? why = world.ActivityObstacle(hero, def);
            string chance = def.Check is { } check ? $"{world.CheckChance(hero, check)}%" : "-";
            Row(index, def.Crime ? (why is null ? UiPalette.Plum : StateTint(why)) : StateTint(why), LifeText.Venue(def.Venue), def.Names.Ko, $"{def.Hours}시간", def.Cost > 0 ? def.Cost.ToString() : "-", chance, LifeText.Effects(world, def.Success), StateText(why));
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
            Row(p.Id, tint, p.Name, PeopleText.Post(p.Post), p.Faction >= 0 ? _run!.FactionName(p.Faction) : "-", p.Fame.ToString(), LifeText.Signed(feeling), PeopleText.Traits(p), PeopleText.Abilities(p));
        }
    }

    private void CollectDealings(CampaignWorld world, Character hero)
    {
        if (world.CharacterById(_target) is not { } other)
        {
            return;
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
            Row(i, tint, def.Names.Ko, def.Cost > 0 ? def.Cost.ToString() : "-", chance, LifeText.Effects(world, def.Success), StateText(why));
        }
    }

    private void CollectGames(CampaignWorld world, Character hero)
    {
        string? why = world.GambleObstacle(hero, _stake);
        int cheat = world.CheatCaughtChance(hero);
        string cheatText = _cheat ? $" · 속임수 (들킬 가망 {cheat}%)" : string.Empty;
        string oddEven = _pick == 1 ? "홀" : "짝";
        string highLow = _pick == 1 ? "대 (8 이상)" : "소 (6 이하)";
        Row(0, StateTint(why), "홀짝", $"주사위 둘의 합이 {oddEven}{cheatText}", _stake.ToString(), _cheat ? $"{100 - cheat}%" : "50%", StateText(why));
        Row(1, StateTint(why), "대소", $"주사위 둘의 합 {highLow}, 7은 판이 먹는다{cheatText}", _stake.ToString(), _cheat ? $"{100 - cheat}%" : "42%", StateText(why));
        int cards = world.CardsDrawn(hero);
        Row(2, StateTint(why), "투전", $"패 {cards}장 중 가장 높은 것으로 판의 두 장 중 높은 것을 이긴다{cheatText}", _stake.ToString(), _cheat ? $"{100 - cheat}%" : $"{CardOdds(cards)}%", StateText(why));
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
            string next = v.Level >= def.MaxLevel ? "다 키움" : $"은 {world.RaiseCost(v)}";
            Row(VentureRowBase + v.Id, UiPalette.GoldHi, def.Names.Ko, _run!.RegionName(v.Region), v.Level.ToString(), v.Members.ToString(), world.VentureIncome(v).ToString(), v.Earned.ToString(), next, why is null ? "키울 수 있다" : LifeText.Obstacle(why));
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

            Row(i, StateTint(why), def.Names.Ko, "여기", "-", "-", $"{def.Income}+", "-", $"은 {def.Cost}", why is null ? "열 수 있다" : LifeText.Obstacle(why));
        }
    }

    private void CollectSkills(CampaignWorld world, Character hero)
    {
        IReadOnlyList<SkillDef> skills = world.SkillList;
        LifeRecord? record = world.LifeOf(hero.Id);
        for (int i = 0; i < skills.Count; i++)
        {
            SkillDef s = skills[i];
            int practice = record is not null && i < record.Practice.Length ? record.Practice[i] : 0;
            int level = LifeRecord.LevelOf(practice);
            string toward = level >= LifeRecord.MaxLevel ? "최고" : $"{practice}/{LifeRecord.LevelPractice[level + 1]}";
            Row(i, level > 0 ? UiPalette.Cream : UiPalette.Muted, s.Names.Ko, level.ToString(), toward, LifeText.AbilityName(s.Ability), s.Text?.Ko ?? string.Empty);
        }
    }

    private string Detail(CampaignWorld world, Character hero, int row)
    {
        switch (_page)
        {
            case Page.Deeds when row >= 0 && row < world.ActivityList.Count:
            {
                ActivityDef def = world.ActivityList[row];
                string text = def.Text is { } t ? LifeText.Fill(_run!, t.Ko, -1, world.LocationOf(hero)) : string.Empty;
                string needs = LifeText.Requirement(world, def.Requires);
                string check = def.Check is { } c ? $"\n판정: {LifeText.AbilityName(c.Ability)}{(c.Skill is not null ? "+" + LifeText.SkillName(world, c.Skill) : string.Empty)} (어려움 {c.Difficulty}) · 실패하면 {(def.Failure.Count > 0 ? LifeText.Effects(world, def.Failure) : "헛걸음")}" : string.Empty;
                return $"{text}{check}{(needs.Length > 0 ? "\n조건: " + needs : string.Empty)}{(def.Crime ? "\n죄가 되는 일이다: 남의 땅에서 하면 악명이 붙는다" : string.Empty)}";
            }

            case Page.People when world.CharacterById(row) is { } p:
            {
                string house = p.Spouse >= 0 && world.CharacterById(p.Spouse) is { } spouse ? $" · 짝 {spouse.Name}" : string.Empty;
                return $"{p.Name} · {PeopleText.Post(p.Post)} · 나이 {p.AgeAt(world.Day, world.DaysPerYear)} · 명성 {p.Fame} · 은 {p.Silver}{house}\n" +
                       $"성품 {PeopleText.Traits(p)} · {PeopleText.Abilities(p)} · 나를 향한 마음 {LifeText.Signed(p.RelationWith(hero.Id))}\n솜씨: {LifeText.SkillsLine(world, p.Id)}";
            }

            case Page.Dealings when row >= 0 && row < world.InteractionList.Count:
            {
                InteractionDef def = world.InteractionList[row];
                string text = def.Text is { } t ? LifeText.Fill(_run!, t.Ko, _target, world.LocationOf(hero)) : string.Empty;
                string fail = def.Failure.Count > 0 ? "\n잘못되면: " + LifeText.Effects(world, def.Failure) : string.Empty;
                string special = def.Special switch
                {
                    InteractionSpecial.Duel => "\n결투: 진 쪽이 명성을 잃고 흉터를 얻을 수 있다",
                    InteractionSpecial.DeathDuel => "\n생사결: 진 쪽은 죽는다. 그 핏줄이 원한을 품는다",
                    InteractionSpecial.Teach => world.CharacterById(_target) is { } teacher && world.TeachableAbility(hero, teacher) is >= 0 and var ability ? $"\n배울 것: {LifeText.AbilityName((Ability)ability)}" : "\n배울 것이 없다",
                    _ => string.Empty,
                };
                return $"{text}{special}{fail}";
            }

            case Page.Games:
                return $"판돈 {_stake} (이 고을 한도 {world.StakeLimit(hero)}) · 이기면 판돈에서 열에 하나를 뗀 만큼 번다 · 노름 솜씨 {world.SkillLevel(hero.Id, world.SkillIndex(GamblingId(world)))}단\n" +
                       "속임수는 판정 없이 이기지만, 들키면 판돈을 잃고 악명과 시름이 붙고 이름이 깎인다.";
            case Page.Ventures when row >= VentureRowBase:
            {
                Venture? v = world.Ventures.FirstOrDefault(x => x.Id == row - VentureRowBase);
                if (v is null)
                {
                    return string.Empty;
                }

                VentureDef def = world.VentureList[v.Def];
                return $"{def.Text?.Ko ?? def.Names.Ko}\n{_run!.DayText(v.FoundedDay)}에 열었다 · {v.Level}/{def.MaxLevel}단 · 식구 {v.Members} · 하루 {world.VentureIncome(v)}냥 · 지금까지 {v.Earned}냥";
            }

            case Page.Ventures when row >= 0 && row < world.VentureList.Count:
            {
                VentureDef def = world.VentureList[row];
                string needs = LifeText.Requirement(world, def.Requires);
                string extra = (def.PerDevelopment > 0 ? $" · 고을 개발에 따라 더" : string.Empty) + (def.PerTenMembers > 0 ? " · 식구가 늘면 더" : string.Empty) + (def.Fame > 0 ? $" · 열흘마다 명성 +{def.Fame}" : string.Empty) + (def.Heat > 0 ? $" · 열흘마다 악명 +{def.Heat}" : string.Empty);
                return $"{def.Text?.Ko ?? string.Empty}\n하루 {def.Income}냥부터{extra}{(def.Skill is not null ? $" · {LifeText.SkillName(world, def.Skill)} 솜씨가 수입을 키운다" : string.Empty)}{(needs.Length > 0 ? "\n조건: " + needs : string.Empty)}";
            }

            case Page.Callings when row >= 0 && row < world.CallingList.Count:
                return CallingDetail(world, hero, world.CallingList[row]);
            case Page.Skills:
                return "지난 일: " + string.Join(" / ", world.LifeNotes.Where(n => n.Person == hero.Id).Reverse().Take(3).Select(n => LifeText.Note(_run!, n)));
            default:
                return string.Empty;
        }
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
