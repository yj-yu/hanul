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
/// Stratagems and talk (계책·소문, Shift+R). The stratagems page lists the nine stratagems with what each costs and asks,
/// lets the player pick a target (and, for a provocation, who takes the blame), shows the odds, and tries it as the
/// player's schemer; the plots under way and the ambushes laid are listed under it. The talk page shows what is said
/// where the schemer stands, swollen as it has travelled, with a mark on what smells planted, and the talk the schemer
/// planted with how far it has run. Pure presentation: actions go through <see cref="CampaignRun"/>.
/// </summary>
public partial class StratagemScreen : Panel
{
    private const int W = 600;
    private const int H = 316;
    private const int ListW = 176;
    private const int Row = 20;
    private const int ListTop = 30;

    private static string[] PageNames => new[] { Loc.T("계책"), Loc.T("소문") };

    private CampaignRun? _run;
    private int _page;
    private int _selected;
    private int _target;
    private int _other;
    private string _built = string.Empty;
    private Label? _title;
    private HBoxContainer? _tabs;
    private Control? _body;
    private Label? _hint;
    private Label? _notice;
    private double _noticeLeft;
    private Tween? _tween;

    public override void _Ready()
    {
        Position = new Vector2((640 - W) / 2f, (360 - H) / 2f - 8);
        Size = new Vector2(W, H);
        Widgets.Skin(this, "panel_title");
        Visible = false;
        ZIndex = 20;
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(360, 14), UiPalette.GoldHi);
        AddChild(_title);
        _tabs = PanelChrome.TabStrip(PageNames, W - 30, 5, index =>
        {
            _page = index;
            _built = string.Empty;
            GameAudio.Play("bookFlip1", -10f, 60);
            Refresh();
        });
        AddChild(_tabs);
        _body = new Control { Position = Vector2.Zero, Size = Size, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_body);
        _hint = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(10, H - 16), new Vector2(W - 20, 12), UiPalette.Muted);
        _hint.ClipText = true;
        AddChild(_hint);
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(W - 330, H - 30), new Vector2(320, 12), UiPalette.Gold, HorizontalAlignment.Right);
        AddChild(_notice);
        PanelChrome.MakeDraggable(this, "stratagems");
        AddChild(PanelChrome.CloseButton(W, "Shift+R / Esc", Close));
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

    public void Open(CampaignRun run, int page = 0)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        _page = Math.Clamp(page, 0, 1);
        bool wasOpen = Visible;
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
        Visible = false;
        GameAudio.Play("bookClose", -8f, 100);
    }

    private void Notice(string text)
    {
        if (_notice is not null)
        {
            _notice.Text = text;
            _noticeLeft = 3;
        }
    }

    // ---------------------------------------------------------------- data

    private static WileKind[] Kinds => Enum.GetValues<WileKind>();

    /// <summary>Whom (or what) the stratagem can be aimed at from where the schemer stands, best candidates first.</summary>
    private List<int> Targets(WileKind kind, Character schemer)
    {
        CampaignWorld world = _run!.World;
        var list = new List<int>();
        switch (kind)
        {
            case WileKind.Slander:
                list.AddRange(world.People
                    .Where(p => p.IsAlive && p.Id != schemer.Id && p.IsAdultAt(world.Day, world.DaysPerYear) && (p.Id == schemer.Nemesis || p.Post is CharacterPost.Ruler or CharacterPost.General)
                        && (p.Faction != schemer.Faction || p.Faction < 0))
                    .OrderByDescending(p => p.Id == schemer.Nemesis).ThenByDescending(p => p.Fame).ThenBy(p => p.Id).Take(16).Select(p => p.Id));
                break;
            case WileKind.Praise:
                list.Add(schemer.Id);
                list.AddRange(world.People
                    .Where(p => p.IsAlive && p.Id != schemer.Id && p.IsAdultAt(world.Day, world.DaysPerYear)
                        && ((schemer.Faction >= 0 && p.Faction == schemer.Faction && p.Post != CharacterPost.Prisoner) || p.Follows == schemer.Id))
                    .OrderByDescending(p => p.Post == CharacterPost.Ruler).ThenByDescending(p => p.Fame).ThenBy(p => p.Id).Take(15).Select(p => p.Id));
                break;
            case WileKind.Provoke:
            case WileKind.Unrest:
                for (int f = 0; f < world.Factions.Count; f++)
                {
                    if (world.RulerOf(f) is not null && (kind == WileKind.Provoke || f != schemer.Faction))
                    {
                        list.Add(f);
                    }
                }

                break;
            case WileKind.Discord:
            case WileKind.Defect:
                list.AddRange(world.People
                    .Where(p => p.IsAlive && p.Faction >= 0 && p.Faction != schemer.Faction && p.Post is CharacterPost.General or CharacterPost.Governor or CharacterPost.Courtier
                        && !world.IsHero(p.Id) && p.IsAdultAt(world.Day, world.DaysPerYear))
                    .OrderBy(p => p.Post == CharacterPost.General ? 0 : 1).ThenBy(p => p.Loyalty).ThenBy(p => p.Id).Take(16).Select(p => p.Id));
                break;
            case WileKind.Sabotage:
            case WileKind.FalseOrders:
            {
                int here = world.LocationOf(schemer);
                list.AddRange(world.Armies
                    .Where(a => a.IsAlive && !a.Militia && here >= 0 && world.Hops(here, a.Node >= 0 ? a.Node : a.EdgeTo) <= CampaignWorld.PlotReach
                        && (a.Outlaw || (schemer.Faction >= 0 && a.Faction >= 0 && world.AtWar(schemer.Faction, a.Faction))))
                    .OrderBy(a => world.Hops(here, a.Node >= 0 ? a.Node : a.EdgeTo)).ThenBy(a => a.Id).Take(16).Select(a => a.Id));
                break;
            }

            case WileKind.Ambush:
            {
                int here = world.LocationOf(schemer);
                if (here >= 0)
                {
                    list.Add(here);
                    list.AddRange(world.LinksOf(here).Where(r => world.RegionData(r).Kind == RegionKind.Land).OrderBy(r => r));
                }

                break;
            }
        }

        return list;
    }

    /// <summary>For a provocation, the courts that can take the blame: every other court with a ruler.</summary>
    private List<int> Blamed(int soured)
    {
        CampaignWorld world = _run!.World;
        var list = new List<int>();
        for (int f = 0; f < world.Factions.Count; f++)
        {
            if (f != soured && world.RulerOf(f) is not null)
            {
                list.Add(f);
            }
        }

        return list;
    }

    private string TargetName(WileKind kind, int target)
    {
        CampaignRun run = _run!;
        return kind switch
        {
            WileKind.Provoke or WileKind.Unrest => run.FactionName(target),
            WileKind.Sabotage or WileKind.FalseOrders => run.ArmyName(target),
            WileKind.Ambush => run.RegionName(target),
            _ => run.PersonName(target),
        };
    }

    // ---------------------------------------------------------------- drawing

    public void Refresh()
    {
        if (!Visible || _run is null || _body is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        Character? schemer = _run.Schemer;
        string key = $"{_page}|{_selected}|{_target}|{_other}|{world.Day}|{world.Plots.Count}|{world.Rumours.Count}|{schemer?.Silver}|{Loc.IsEnglish}";
        if (key == _built)
        {
            return;
        }

        _built = key;
        foreach (Node child in _body.GetChildren())
        {
            child.QueueFree();
        }

        PanelChrome.PaintTabs(_tabs!, _page);
        if (schemer is null)
        {
            _title!.Text = Loc.T("계책");
            return;
        }

        _title!.Text = Loc.F("{0}의 계책 · 계책력 {1}", schemer.Shown(), world.CunningOf(schemer));
        if (_page == 0)
        {
            DrawStratagems(world, schemer);
        }
        else
        {
            DrawTalk(world, schemer);
        }
    }

    private void DrawStratagems(CampaignWorld world, Character schemer)
    {
        CampaignRun run = _run!;
        WileKind[] kinds = Kinds;
        _selected = Math.Clamp(_selected, 0, kinds.Length - 1);
        _body!.AddChild(Widgets.Panel("well", new Vector2(8, ListTop - 4), new Vector2(ListW, H - ListTop - 18)));
        int cunning = world.CunningOf(schemer);
        for (int index = 0; index < kinds.Length; index++)
        {
            WileKind kind = kinds[index];
            StratagemDef? def = world.StratagemOf(kind);
            float y = ListTop + (index * Row) + (def?.Ploy == false ? 8 : 0);
            if (index == 0 || (def is { Ploy: false } && world.StratagemOf(kinds[index - 1])?.Ploy == true))
            {
                _body.AddChild(Widgets.Text(def?.Ploy == false ? Loc.T("암계") : Loc.T("소문 퍼뜨리기"), TextStyle.Muted, new Vector2(14, y - 11), new Vector2(ListW - 12, 10), UiPalette.Muted));
            }

            if (index == _selected)
            {
                _body.AddChild(new ColorRect { Position = new Vector2(10, y - 2 + 4), Size = new Vector2(ListW - 4, Row - 2), Color = new Color(UiPalette.CardHi, 0.9f), MouseFilter = MouseFilterEnum.Ignore });
            }

            bool able = def is not null && cunning >= def.Cunning;
            Label name = Widgets.Text(run.WileName(kind), TextStyle.Small, new Vector2(16, y + 4), new Vector2(ListW - 70, 12),
                !able ? UiPalette.Muted : def!.Ploy ? UiPalette.Sky : UiPalette.Plum);
            name.ClipText = true;
            _body.AddChild(name);
            _body.AddChild(Widgets.Text(Loc.F("은 {0}", def?.Cost ?? 0), TextStyle.Small, new Vector2(ListW - 54, y + 4), new Vector2(50, 12), UiPalette.Gold, HorizontalAlignment.Right));
            int at = index;
            var hit = new Control { Position = new Vector2(10, y + 2), Size = new Vector2(ListW - 4, Row - 2), MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
            hit.GuiInput += input =>
            {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    _selected = at;
                    _target = 0;
                    _other = 0;
                    Refresh();
                }
            };
            _body.AddChild(hit);
        }

        DrawDetail(world, schemer, kinds[_selected]);
    }

    private void DrawDetail(CampaignWorld world, Character schemer, WileKind kind)
    {
        CampaignRun run = _run!;
        StratagemDef? def = world.StratagemOf(kind);
        if (def is null)
        {
            return;
        }

        float x = ListW + 18;
        float w = W - x - 10;
        float top = ListTop - 2;
        _body!.AddChild(Widgets.Text(def.Names.Local(), TextStyle.Heading, new Vector2(x, top), new Vector2(w, 16), def.Ploy ? UiPalette.Sky : UiPalette.Plum));
        Label text = Widgets.Text(def.Description.Local(), TextStyle.Small, new Vector2(x, top + 18), new Vector2(w, 38), UiPalette.CreamLo);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _body.AddChild(text);
        text.Size = new Vector2(w, 38);
        string terms = def.Ploy
            ? Loc.F("은 {0} · 곧바로 퍼진다 · 필요한 계책력 {1}", def.Cost, def.Cunning)
            : Loc.F("은 {0} · {1}일 걸림 · 필요한 계책력 {2}", def.Cost, def.Days, def.Cunning);
        _body.AddChild(Widgets.Text(terms, TextStyle.Small, new Vector2(x, top + 58), new Vector2(w, 12), UiPalette.Gold));

        List<int> targets = Targets(kind, schemer);
        _target = targets.Count == 0 ? 0 : Math.Clamp(_target, 0, targets.Count - 1);
        int target = targets.Count == 0 ? -1 : targets[_target];
        int other = -1;
        var rows = new List<(string Text, Color Colour)>
        {
            (targets.Count == 0 ? Loc.T("A 대상: 지금 노릴 만한 상대가 없다") : Loc.F("A 대상: {0}  ({1}/{2})", TargetName(kind, target), _target + 1, targets.Count), targets.Count == 0 ? UiPalette.Muted : UiPalette.Cream),
        };
        if (kind == WileKind.Provoke && target >= 0)
        {
            List<int> blamed = Blamed(target);
            _other = blamed.Count == 0 ? 0 : Math.Clamp(_other, 0, blamed.Count - 1);
            other = blamed.Count == 0 ? -1 : blamed[_other];
            rows.Add((Loc.F("S 누구의 모욕이라 할까: {0}", other >= 0 ? run.FactionName(other) : "-"), UiPalette.Cream));
        }

        if (target >= 0 && TargetLine(world, kind, target) is { } about)
        {
            rows.Add((about, UiPalette.CreamLo));
        }

        if (!def.Ploy && target >= 0)
        {
            int odds = world.StratagemOdds(schemer, kind, target);
            rows.Add((Loc.F("성공 가능성 {0}%", odds), odds >= 60 ? UiPalette.Jade : odds >= 35 ? UiPalette.Gold : UiPalette.Vermilion));
        }
        else if (def.Ploy)
        {
            rows.Add((Loc.F("소문이 닿는 거리 {0}고을 · 멀리 갈수록 부풀고, 눈 밝은 이가 있는 곳에서는 들통날 수 있다", def.Reach + world.CunningOf(schemer) / 25), UiPalette.CreamLo));
        }

        float y = top + 74;
        foreach ((string line, Color colour) in rows)
        {
            Label label = Widgets.Text(line, TextStyle.Small, new Vector2(x, y), new Vector2(w, 12), colour);
            label.ClipText = true;
            _body.AddChild(label);
            y += 14;
        }

        string? obstacle = target < 0 ? "target" : world.StratagemObstacle(schemer, kind, target, other, run.StratagemPurse);
        Button go = Widgets.Button(def.Ploy ? Loc.T("Enter 퍼뜨린다") : Loc.T("Enter 꾸민다"), new Vector2(x, y + 4), new Vector2(110, 20), primary: obstacle is null, small: true);
        go.Disabled = obstacle is not null;
        go.Pressed += Try;
        _body.AddChild(go);
        if (obstacle is not null)
        {
            _body.AddChild(Widgets.Text(ObstacleWords(obstacle), TextStyle.Small, new Vector2(x + 118, y + 8), new Vector2(w - 120, 12), UiPalette.Vermilion));
        }

        y += 32;
        _body.AddChild(Widgets.Text(Loc.F("꾸미는 일 ({0}/{1})", world.PlotsOf(schemer.Id), CampaignWorld.MaxPlotsPerPerson), TextStyle.Small, new Vector2(x, y), new Vector2(w, 12), UiPalette.GoldHi));
        y += 14;
        foreach (Plot plot in world.Plots.Where(p => p.Owner == schemer.Id))
        {
            int left = Math.Max(0, plot.ReadyDay - world.Day);
            _body.AddChild(Widgets.Text(Loc.F("· {0} — {1}, {2}일 남음", run.WileName(plot.Kind), TargetName(plot.Kind, plot.Target), left), TextStyle.Small, new Vector2(x + 4, y), new Vector2(w - 4, 12), UiPalette.CreamLo));
            y += 12;
        }

        if (schemer.Faction >= 0)
        {
            foreach (Ambush ambush in world.Ambushes.Where(a => a.Faction == schemer.Faction))
            {
                _body.AddChild(Widgets.Text(Loc.F("· 복병: {0}, {1}일 더 숨어 있다", run.RegionName(ambush.Region), Math.Max(0, ambush.Until - world.Day)), TextStyle.Small, new Vector2(x + 4, y), new Vector2(w - 4, 12), UiPalette.Jade));
                y += 12;
            }
        }

        _hint!.Text = Loc.T("↑↓ 계책 · A 대상 · S 탓할 나라 · Enter 실행 · Tab 소문 · Esc 닫기");
    }

    /// <summary>A line about the target that the choice turns on: loyalty for a general, food and the general's wits for an army, the ground for an ambush.</summary>
    private string? TargetLine(CampaignWorld world, WileKind kind, int target)
    {
        switch (kind)
        {
            case WileKind.Discord:
            case WileKind.Defect:
            case WileKind.Slander:
            case WileKind.Praise:
            {
                Character? person = world.CharacterById(target);
                return person is null ? null : Loc.F("{0} · 명성 {1} · 충성 {2} · 계책력 {3}", _run!.FactionName(person.Faction), person.Fame, person.Loyalty, world.CunningOf(person));
            }

            case WileKind.Sabotage:
            case WileKind.FalseOrders:
            {
                Army? army = world.ArmyById(target);
                if (army is null)
                {
                    return null;
                }

                string wits = world.CharacterById(army.General) is { } general ? world.CunningOf(general).ToString(System.Globalization.CultureInfo.InvariantCulture) : "-";
                return Loc.F("{0}명 · 군량 {1}일 · 적장 계책력 {2}", army.Strength, army.Food.FloorToInt(), wits);
            }

            case WileKind.Ambush:
            {
                int ground = world.AmbushGround(target);
                return ground >= 15 ? Loc.T("숲과 언덕이라 숨기 좋다") : ground > 0 ? Loc.T("물가라 숨을 곳이 조금 있다") : Loc.T("탁 트인 땅이라 숨기 어렵다");
            }

            case WileKind.Provoke:
            case WileKind.Unrest:
                return Loc.F("{0}의 군주: {1}", _run!.FactionName(target), _run.PersonName(world.RulerOf(target)?.Id ?? -1));
        }

        return null;
    }

    private void DrawTalk(CampaignWorld world, Character schemer)
    {
        CampaignRun run = _run!;
        int here = world.LocationOf(schemer);
        float x = 12;
        float w = W - 24;
        float y = ListTop;
        _body!.AddChild(Widgets.Text(here >= 0 ? Loc.F("{0}에서 들리는 말", run.RegionName(here)) : Loc.T("들리는 말"), TextStyle.Small, new Vector2(x, y), new Vector2(w, 12), UiPalette.GoldHi));
        y += 15;
        List<Rumour> heard = here >= 0 ? world.RumoursHeardAt(here, 7) : new List<Rumour>();
        if (heard.Count == 0)
        {
            _body.AddChild(Widgets.Text(Loc.T("요즘은 조용하다."), TextStyle.Small, new Vector2(x + 4, y), new Vector2(w, 12), UiPalette.Muted));
            y += 14;
        }

        foreach (Rumour rumour in heard)
        {
            bool fishy = world.SeesThrough(schemer, rumour);
            int tone = CampaignWorld.RumourTone(rumour.Kind);
            string mark = rumour.Planter == schemer.Id ? Loc.T("〔내가 퍼뜨림〕 ") : fishy ? Loc.T("〔수상하다〕 ") : string.Empty;
            Label line = Widgets.Text(mark + "「" + SoulText.RumourAt(run, rumour, here) + "」", TextStyle.Small, new Vector2(x + 4, y), new Vector2(w - 4, 12),
                fishy ? UiPalette.Vermilion : tone > 0 ? UiPalette.GoldHi : tone < 0 ? UiPalette.Cream : UiPalette.CreamLo);
            line.ClipText = true;
            line.TooltipText = SoulText.RumourAt(run, rumour, here);
            _body.AddChild(line);
            y += 13;
        }

        y += 8;
        List<Rumour> mine = world.Rumours.Where(r => r.Planter == schemer.Id).Reverse().Take(5).ToList();
        _body.AddChild(Widgets.Text(Loc.T("내가 퍼뜨린 소문"), TextStyle.Small, new Vector2(x, y), new Vector2(w, 12), UiPalette.GoldHi));
        y += 15;
        if (mine.Count == 0)
        {
            _body.AddChild(Widgets.Text(Loc.T("아직 없다. 계책 쪽에서 소문을 퍼뜨려 보자."), TextStyle.Small, new Vector2(x + 4, y), new Vector2(w, 12), UiPalette.Muted));
        }

        foreach (Rumour rumour in mine)
        {
            Label line = Widgets.Text(Loc.F("· {0} — {1}고을에 퍼짐 · {2}일 전", SoulText.Rumour(run, rumour), rumour.Regions.Count, world.Day - rumour.Day), TextStyle.Small,
                new Vector2(x + 4, y), new Vector2(w - 4, 12), UiPalette.Sky);
            line.ClipText = true;
            _body.AddChild(line);
            y += 13;
        }

        _hint!.Text = Loc.T("소문은 길을 따라, 나그네와 군대를 따라 퍼진다 · 계책력 55면 심은 소문을 알아챈다 · Tab 계책 · Esc 닫기");
    }

    private static string ObstacleWords(string obstacle) => obstacle switch
    {
        "cunning" => Loc.T("계책력이 모자라다"),
        "silver" => Loc.T("은이 모자라다"),
        "cooldown" => Loc.F("소문은 {0}일에 한 번만 퍼뜨릴 수 있다", CampaignWorld.PloyCooldownDays),
        "busy" => Loc.F("이미 {0}가지 일을 꾸미고 있다", CampaignWorld.MaxPlotsPerPerson),
        "already" => Loc.T("이미 꾸미고 있다"),
        "far" => Loc.T("너무 멀다"),
        "peace" => Loc.T("전쟁 중일 때만 쓸 수 있다"),
        "unable" => Loc.T("지금은 손쓸 수 없다"),
        _ => Loc.T("노릴 수 없는 상대다"),
    };

    private void Try()
    {
        if (_run?.Schemer is not { } schemer)
        {
            return;
        }

        CampaignWorld world = _run.World;
        WileKind kind = Kinds[Math.Clamp(_selected, 0, Kinds.Length - 1)];
        List<int> targets = Targets(kind, schemer);
        if (targets.Count == 0)
        {
            GameAudio.Play("error_004", -10f, 200);
            return;
        }

        int target = targets[Math.Clamp(_target, 0, targets.Count - 1)];
        int other = -1;
        if (kind == WileKind.Provoke)
        {
            List<int> blamed = Blamed(target);
            other = blamed.Count == 0 ? -1 : blamed[Math.Clamp(_other, 0, blamed.Count - 1)];
        }

        if (world.StratagemObstacle(schemer, kind, target, other, _run.StratagemPurse) is { } obstacle)
        {
            Notice(ObstacleWords(obstacle));
            GameAudio.Play("error_004", -10f, 200);
            return;
        }

        _run.TryStratagem(schemer.Id, kind, target, other);
        _run.StepOnce();
        _built = string.Empty;
        Notice(world.StratagemOf(kind)?.Ploy == true ? Loc.T("소문이 퍼지기 시작했다.") : Loc.T("계책을 꾸미기 시작했다. 무르익으면 기별이 온다."));
        GameAudio.Play("confirmation_002", -6f, 200);
        Refresh();
    }

    // ---------------------------------------------------------------- input

    /// <summary>Keys while the screen is open; returns true when the key was the screen's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        switch (key.Keycode)
        {
            case Key.Escape:
                Close();
                return true;
            case Key.R when key.ShiftPressed:
                Close();
                return true;
            case Key.Tab:
                _page = 1 - _page;
                break;
            case Key.Up when _page == 0:
                _selected = Math.Max(0, _selected - 1);
                _target = 0;
                _other = 0;
                break;
            case Key.Down when _page == 0:
                _selected = Math.Min(Kinds.Length - 1, _selected + 1);
                _target = 0;
                _other = 0;
                break;
            case Key.A when _page == 0:
                if (_run.Schemer is { } schemer)
                {
                    int count = Targets(Kinds[_selected], schemer).Count;
                    _target = count == 0 ? 0 : (_target + (key.ShiftPressed ? count - 1 : 1)) % count;
                    _other = 0;
                }

                break;
            case Key.S when _page == 0:
                _other++;
                if (_run.Schemer is { } who && Kinds[_selected] == WileKind.Provoke)
                {
                    List<int> targets = Targets(WileKind.Provoke, who);
                    int soured = targets.Count == 0 ? -1 : targets[Math.Clamp(_target, 0, targets.Count - 1)];
                    _other %= Math.Max(1, Blamed(soured).Count);
                }

                break;
            case Key.Enter or Key.KpEnter when _page == 0:
                Try();
                return true;
            default:
                return true;
        }

        _built = string.Empty;
        Refresh();
        return true;
    }
}
