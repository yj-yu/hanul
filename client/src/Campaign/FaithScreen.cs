using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The faith screen (신앙, Shift+F): the faith you keep with its doctrines, tenets, virtues and sins, its fervour and
/// its head; your piety and renown and the holy sites to make pilgrimage to or win back; the faiths of the world and
/// how yours regards each; and the faith of your own lands, the priests' work and the holy wars you may call.
/// Pure presentation: every action becomes a command through <see cref="CampaignRun"/>.
/// </summary>
public partial class FaithScreen : Panel
{
    private const int W = 612;
    private const int H = 318;
    private const int Top = 46;
    private const int Bottom = H - 62;

    private static string[] PageNames => new[] { Loc.T("나의 믿음"), Loc.T("세상의 신앙"), Loc.T("영토와 성전") };

    private enum Page
    {
        Mine,
        World,
        Realm,
    }

    private CampaignRun? _run;
    private Page _page;
    private int _siteRegion = -1;
    private int _faith = -1;
    private int _target;
    private string _built = string.Empty;
    private Label? _title;
    private Label? _fervor;
    private ColorRect? _fervorFill;
    private Label? _piety;
    private ColorRect? _pietyFill;
    private Label? _detail;
    private Label? _notice;
    private double _noticeLeft;
    private HBoxContainer? _tabs;
    private HFlowContainer? _actions;
    private string _actionsFor = string.Empty;
    private Control? _body;
    private Tween? _tween;
    private readonly List<int> _faithRows = new();
    private readonly List<int> _targets = new();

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

        // The strip under the title: the faith's fervour and your piety toward the next level.
        AddChild(Widgets.Panel("well", new Vector2(8, 24), new Vector2(W - 16, 18)));
        _fervor = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(14, 27), new Vector2(170, 12), UiPalette.Cream);
        _fervor.ClipText = true;
        AddChild(_fervor);
        (Panel fTrack, ColorRect fFill) = Widgets.Bar(new Vector2(186, 30), new Vector2(96, 6), UiPalette.Vermilion);
        AddChild(fTrack);
        _fervorFill = fFill;
        _piety = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(296, 27), new Vector2(196, 12), UiPalette.GoldHi);
        _piety.ClipText = true;
        AddChild(_piety);
        (Panel pTrack, ColorRect pFill) = Widgets.Bar(new Vector2(494, 30), new Vector2(104, 6), UiPalette.Gold);
        AddChild(pTrack);
        _pietyFill = pFill;

        _body = new Control { Position = Vector2.Zero, Size = Size, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_body);
        AddChild(new ColorRect { Position = new Vector2(8, Bottom + 1), Size = new Vector2(W - 16, 1), Color = new Color(UiPalette.Line, 0.7f), MouseFilter = MouseFilterEnum.Ignore });
        _detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, Bottom + 4), new Vector2(W - 24, 30));
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_detail);
        _actions = PanelChrome.ActionBar(W, H, 0);
        AddChild(_actions);
        PanelChrome.MakeDraggable(this, "faith");
        AddChild(PanelChrome.CloseButton(W, "Shift+F / Esc", () =>
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
        }));
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(W - 330, 44), new Vector2(320, 12), UiPalette.Gold, HorizontalAlignment.Right);
        AddChild(_notice);
        BuildPilgrimAccountButton();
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
    /// <summary>Raised with a lore index when the player asks to read a faith's telling of the creation.</summary>
    public event Action<int>? LoreRequested;
    internal event Func<int, bool>? PilgrimageRouteRequested;

    public void Open(CampaignRun run)
    {
        if (!ReferenceEquals(_run, run))
        {
            _siteRegion = -1;
        }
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

    /// <summary>Turns to a page by number: 0 your faith, 1 the faiths of the world, 2 your lands and holy wars.</summary>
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

    // ---------------------------------------------------------------- who is looking

    private Character? Me(CampaignWorld world) =>
        _run!.HeroId >= 0 ? world.CharacterById(_run.HeroId) : world.RulerOf(_run.ViewFaction);

    /// <summary>True when the commands go out as the realm's ruler (not as a wandering hero).</summary>
    private bool Rules(CampaignWorld world) =>
        _run!.ViewFaction >= 0 && world.RulerOf(_run.ViewFaction) is { } ruler && (_run.HeroId < 0 || ruler.Id == _run.HeroId);

    private bool Forbidden(CampaignWorld world)
    {
        bool rules = Rules(world);
        if (!rules)
        {
            Notice(Loc.T("나라의 제례와 성전은 군주가 정한다"));
        }

        return !rules;
    }

    // ---------------------------------------------------------------- keys

    /// <summary>Keys while the screen is open; returns true when the key was the screen's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        CampaignWorld world = _run.World;
        if (key.Keycode == Key.Escape || (key.Keycode == Key.F && key.ShiftPressed))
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

        if (Me(world) is not { } me || world.FaithList.Count == 0 || world.FaithOf(me) < 0)
        {
            return false;
        }

        bool handled = key.Keycode switch
        {
            Key.R => Rite(world),
            Key.A => Atone(world, me),
            Key.M => ReadLore(world.CreationMythOf(_page == Page.World && _faith >= 0 ? _faith : world.FaithOf(me))),
            Key.B => ReadLore(world.BreakingRecordOf(_page == Page.World && _faith >= 0 ? _faith : world.FaithOf(me))),
            Key.L when _page == Page.Mine => AcceptPilgrimAccount(),
            _ => _page switch
            {
                Page.Mine => MineKey(key, world, me),
                Page.World => WorldKey(key, world, me),
                _ => RealmKey(key, world),
            },
        };
        if (handled)
        {
            _built = string.Empty;
            Refresh();
        }

        return true;
    }

    private bool MineKey(InputEventKey key, CampaignWorld world, Character me)
    {
        int faith = world.FaithOf(me);
        IReadOnlyList<int> holy = world.HolySitesOf(faith);
        IReadOnlyList<int> sites = _run!.HeroId >= 0 && me.Post != CharacterPost.Ruler ? world.PilgrimageSitesOf(faith) : holy;
        switch (key.Keycode)
        {
            case Key.Up:
                _siteRegion = FaithSiteActionPolicy.StepSite(sites, _siteRegion, -1);
                return true;
            case Key.Down:
                _siteRegion = FaithSiteActionPolicy.StepSite(sites, _siteRegion, 1);
                return true;
            case Key.P or Key.Enter or Key.KpEnter:
                // A guest shrine can close between draws. Refresh instead of acting on a different row.
                return FaithSiteActionPolicy.SiteIndex(sites, _siteRegion) < 0
                    || Pilgrimage(world, me, _siteRegion);
            case Key.H:
                return FaithSiteActionPolicy.SiteIndex(sites, _siteRegion) < 0
                    || (holy.Contains(_siteRegion) && HolyWar(world, _siteRegion));
            default:
                return false;
        }
    }

    private bool WorldKey(InputEventKey key, CampaignWorld world, Character me)
    {
        int at = Math.Max(0, _faithRows.IndexOf(_faith));
        switch (key.Keycode)
        {
            case Key.Up:
                _faith = _faithRows.Count == 0 ? -1 : _faithRows[(at + _faithRows.Count - 1) % _faithRows.Count];
                return true;
            case Key.Down:
                _faith = _faithRows.Count == 0 ? -1 : _faithRows[(at + 1) % _faithRows.Count];
                return true;
            case Key.Left or Key.Right:
            {
                int half = (_faithRows.Count + 1) / 2;
                int next = at >= half ? at - half : at + half;
                _faith = _faithRows.Count == 0 ? -1 : _faithRows[Math.Min(next, _faithRows.Count - 1)];
                return true;
            }

            case Key.Enter or Key.KpEnter:
                return Adopt(world, me, _faith);
            default:
                return false;
        }
    }

    private bool RealmKey(InputEventKey key, CampaignWorld world)
    {
        switch (key.Keycode)
        {
            case Key.Up:
                _target = (_target + Math.Max(1, _targets.Count) - 1) % Math.Max(1, _targets.Count);
                return true;
            case Key.Down:
                _target = (_target + 1) % Math.Max(1, _targets.Count);
                return true;
            case Key.H or Key.Enter or Key.KpEnter:
                return _targets.Count > 0 && HolyWar(world, _targets[Math.Clamp(_target, 0, _targets.Count - 1)]);
            default:
                return false;
        }
    }

    // ---------------------------------------------------------------- actions

    private bool Rite(CampaignWorld world)
    {
        if (Forbidden(world))
        {
            return true;
        }

        int f = _run!.ViewFaction;
        int wait = world.LastRiteOf(f) + CampaignWorld.RiteCooldown - world.Day;
        if (wait > 0)
        {
            Notice(Loc.F("큰 제례는 {0}일 뒤에 다시 올릴 수 있다", wait));
        }
        else if (world.Factions[f].Silver < CampaignWorld.RiteSilver)
        {
            Notice(Loc.F("제례에 쓸 은이 모자란다 ({0})", CampaignWorld.RiteSilver));
        }
        else
        {
            _run.HoldRite();
            Notice(Loc.T("큰 제례를 올린다"));
            GameAudio.Play("bookFlip2", -6f, 80);
        }

        return true;
    }

    private bool Atone(CampaignWorld world, Character me)
    {
        if (Forbidden(world))
        {
            return true;
        }

        if (!world.IsExcommunicated(me))
        {
            Notice(Loc.T("속죄할 까닭이 없다"));
        }
        else if (world.PietyOf(me) < CampaignWorld.AtonePiety || world.Factions[_run!.ViewFaction].Silver < CampaignWorld.AtoneSilver)
        {
            Notice(Loc.F("속죄에는 신앙심 {0}과 은 {1}이 든다", CampaignWorld.AtonePiety, CampaignWorld.AtoneSilver));
        }
        else
        {
            _run.Atone();
            Notice(Loc.T("속죄의 예를 올린다"));
            GameAudio.Play("handleCoins1", -8f, 80);
        }

        return true;
    }

    private bool Pilgrimage(CampaignWorld world, Character me, int site, FaithSiteAction? shownOffer = null)
    {
        // Rows can outlive the campaign/hero they were drawn for until the next refresh.
        if (_run is null || !ReferenceEquals(_run.World, world) || !ReferenceEquals(Me(world), me) || !me.IsAlive)
        {
            return true;
        }

        bool walker = _run.HeroId >= 0 && me.Post != CharacterPost.Ruler;
        if (!walker && Forbidden(world))
        {
            return true;
        }

        string? why = world.PilgrimageObstacle(me, site, walker);
        if (shownOffer is { } shown && !FaithSiteActionPolicy.MatchesPilgrimageOffer(shown, walker, me.TravelTo >= 0, Rules(world), why))
        {
            // The caller redraws the site list. Require a fresh click rather than changing the meaning of its button.
            return true;
        }

        if (FaithSiteActionPolicy.CanPlanRoute(walker, me.TravelTo >= 0, why))
        {
            if (PilgrimageRouteRequested?.Invoke(site) == true)
            {
                Close();
            }
            else
            {
                Notice(Loc.T("지도에 알려진 길로 목적지에 닿을 수 없다"));
            }

            return true;
        }

        if (why is not null)
        {
            Notice(PilgrimageWhy(why));
            return true;
        }

        _run.Pilgrimage(world.RegionData(site).Id);
        Notice(walker ? Loc.F("{0}에서 순례의 예를 올린다", _run.RegionName(site)) : Loc.F("성지 {0} 순례를 떠난다 ({1}일)", _run.RegionName(site), CampaignWorld.PilgrimageDays));
        GameAudio.Play("bookFlip2", -6f, 80);
        return true;
    }

    private bool HolyWar(CampaignWorld world, int region)
    {
        if (Forbidden(world))
        {
            return true;
        }

        int f = _run!.ViewFaction;
        string? why = world.HolyWarObstacle(f, region);
        if (why is not null)
        {
            Notice(HolyWarWhy(world, f, why));
            return true;
        }

        _run.HolyWar(world.RegionData(region).Id);
        Notice(Loc.F("{0}에 성전을 선포한다", _run.RegionName(region)));
        GameAudio.Play("handleCoins1", -6f, 70);
        return true;
    }

    private bool Adopt(CampaignWorld world, Character me, int faith)
    {
        if (faith < 0 || Forbidden(world))
        {
            return true;
        }

        if (faith == world.FaithOf(me))
        {
            Notice(Loc.T("이미 지키는 믿음이다"));
        }
        else if (world.FaithList[faith].Secret)
        {
            Notice(Loc.T("숨은 신앙에는 드러내 놓고 귀의할 수 없다"));
        }
        else if (world.PietyOf(me) < world.ConversionCostOf(me, faith))
        {
            Notice(Loc.F("귀의하려면 신앙심 {0}이 든다", world.ConversionCostOf(me, faith)));
        }
        else
        {
            _run!.AdoptFaith(world.FaithList[faith].Id);
            Notice(Loc.F("{0}에 귀의한다", world.FaithList[faith].Names.Local()));
            GameAudio.Play("bookFlip2", -6f, 80);
        }

        return true;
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

    public static string Hostility(int hostility) => hostility switch
    {
        <= 0 => Loc.T("한 믿음"),
        1 => Loc.T("갈라진 형제"),
        2 => Loc.T("이교"),
        _ => Loc.C("faith", "사교"),
    };

    private static Color HostilityColor(int hostility) => hostility switch
    {
        <= 0 => UiPalette.Jade,
        1 => UiPalette.Sky,
        2 => UiPalette.Gold,
        _ => UiPalette.Vermilion,
    };

    public static string PietyLevel(int level) => level switch
    {
        0 => Loc.T("냉담"),
        1 => Loc.T("성실"),
        2 => Loc.T("신실"),
        3 => Loc.T("경건"),
        4 => Loc.T("성스러움"),
        _ => Loc.T("살아 있는 성인"),
    };

    public static string RenownLevel(int level) => level switch
    {
        0 => Loc.T("무명"),
        1 => Loc.T("알려진 이름"),
        2 => Loc.T("존경받는 이름"),
        3 => Loc.T("높은 이름"),
        4 => Loc.T("빛나는 이름"),
        _ => Loc.T("전설"),
    };

    private static string HeadName(FaithHead head) => head switch
    {
        FaithHead.Spiritual => Loc.T("영적 수장"),
        FaithHead.Temporal => Loc.T("세속 수장"),
        _ => Loc.T("수장 없음"),
    };

    private static string StanceName(FaithStance stance) => stance switch
    {
        FaithStance.Pluralist => Loc.T("다원"),
        FaithStance.Zealous => Loc.T("열성"),
        _ => Loc.T("정통"),
    };

    private static string ClergyName(ClergyRule clergy) => clergy == ClergyRule.Lay ? Loc.T("재가 사제") : Loc.T("출가 사제");

    private static string PilgrimageName(PilgrimageRule rule) => rule switch
    {
        PilgrimageRule.Forbidden => Loc.T("순례 금기"),
        PilgrimageRule.Duty => Loc.T("순례 의무"),
        _ => Loc.T("순례 권장"),
    };

    internal static string PilgrimageWhy(string why) => why switch
    {
        "faith" => Loc.T("지키는 믿음이 없다"),
        "forbidden" => Loc.T("이 믿음은 순례를 꺼린다"),
        "site" => Loc.T("이 믿음의 성지가 아니다"),
        "away" => Loc.T("이미 순례길에 있다"),
        "recent" => Loc.T("순례를 다녀온 지 얼마 되지 않았다"),
        "held" => Loc.T("몸이 자유로워져야 순례의 예를 올릴 수 있다."),
        "army" => Loc.T("행군이나 전투를 마친 뒤 예를 올릴 수 있다."),
        "there" => Loc.T("그 성지에 몸소 가 있어야 한다"),
        "silver" => Loc.F("노자가 모자란다 (은 {0})", CampaignWorld.PilgrimageSilver),
        _ => why,
    };

    private static string HolyWarWhy(CampaignWorld world, int f, string why) => why switch
    {
        "faith" => Loc.T("성전을 부를 믿음이 없다"),
        "target" => Loc.T("우리 믿음의 땅이나 성지가 아니거나, 이미 우리 땅이다"),
        "kin" => Loc.T("같은 계통의 믿음끼리는 성전을 부르지 않는다"),
        "truce" => Loc.T("휴전 중인 나라다"),
        "already" => Loc.T("이미 이 땅을 두고 싸우고 있다"),
        "piety" => Loc.F("신앙심이 모자란다 ({0})", world.HolyWarCostOf(f)),
        _ => why,
    };

    private static string Traits(IReadOnlyList<CharacterTrait> traits) => traits.Count == 0 ? "-" : string.Join(", ", traits.Select(PeopleText.Trait));

    private static Color Tint(FaithDef def) => Color.FromString(def.Colour ?? string.Empty, UiPalette.Gold);

    /// <summary>Which telling of the creation (and record of the breaking) a faith keeps, and whether we have heard them.</summary>
    private string MythLine(CampaignWorld world, int faith)
    {
        var parts = new List<string>();
        bool unheard = false;
        int myth = world.CreationMythOf(faith);
        if (myth >= 0)
        {
            unheard |= !_run!.KnowsLore(myth);
            parts.Add(_run!.KnowsLore(myth)
                ? Loc.F("창세 이야기 『{0}』 (M)", world.LoreDefs[myth].Names.Local())
                : Loc.F("창세 이야기 『{0}』 (아직 못 들음)", world.LoreDefs[myth].Names.Local()));
        }

        int breaking = world.BreakingRecordOf(faith);
        if (breaking >= 0)
        {
            unheard |= !_run!.KnowsLore(breaking);
            parts.Add(_run!.KnowsLore(breaking)
                ? Loc.F("깨진 밤의 기록 『{0}』 (B)", world.LoreDefs[breaking].Names.Local())
                : Loc.F("깨진 밤의 기록 『{0}』 (아직 못 들음)", world.LoreDefs[breaking].Names.Local()));
        }

        return parts.Count == 0 ? string.Empty : string.Join(", ", parts) + (unheard ? Loc.T(", 성지를 순례하면 다른 계통의 이야기를 듣고 온다") : string.Empty);
    }

    private bool ReadLore(int lore)
    {
        if (lore < 0)
        {
            Notice(Loc.T("이 믿음에는 따로 전하는 기록이 없다"));
            return false;
        }

        if (!_run!.KnowsLore(lore))
        {
            Notice(Loc.T("그 이야기는 아직 듣지 못했다"));
            return false;
        }

        Close();
        LoreRequested?.Invoke(lore);
        return false;
    }

    private string FamilyName(CampaignWorld world, FaithDef def) =>
        world.Content.FaithFamilies.FirstOrDefault(x => x.Id == def.Family)?.Names.Local() ?? def.Family.Value;

    private string TenetLine(TenetDef tenet)
    {
        var bits = new List<string>();
        if (tenet.Effects.Count > 0)
        {
            bits.Add(RealmPanel.Effects(tenet.Effects));
        }

        if (tenet.HolyWar != 0)
        {
            bits.Add(Loc.F("성전 값 {0}{1}%", tenet.HolyWar > 0 ? "+" : string.Empty, tenet.HolyWar));
        }

        if (tenet.Pilgrimage != 0)
        {
            bits.Add(Loc.F("순례 {0}{1}%", tenet.Pilgrimage > 0 ? "+" : string.Empty, tenet.Pilgrimage));
        }

        if (tenet.Fervor != 0)
        {
            bits.Add(Loc.F("열의 {0}{1}", tenet.Fervor > 0 ? "+" : string.Empty, tenet.Fervor));
        }

        return string.Join(", ", bits);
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
        Character? me = Me(world);
        ShowPilgrimAccount(world, _page == Page.Mine && _run.HeroMode ? me : null);
        if (me is null || world.FaithList.Count == 0 || world.FaithOf(me) < 0)
        {
            _title!.Text = Loc.T("신앙");
            _detail!.Text = Loc.T("지키는 믿음이 없다");
            return;
        }

        int faith = world.FaithOf(me);
        bool rules = Rules(world);
        string key = $"{_page}|{_siteRegion}|{_faith}|{_target}|{world.Day}|{world.Tick / 6}|{faith}|{Loc.IsEnglish}|{me.Id}|{_run.ViewFaction}|{rules}|{me.TravelTo}";
        PaintTabs();
        Strip(world, me, faith);
        if (key == _built)
        {
            return;
        }

        _built = key;
        foreach (Node child in _body.GetChildren())
        {
            child.QueueFree();
        }

        _title!.Text = Loc.F("신앙, {0}", world.FaithList[faith].Names.Local());
        string footer;
        switch (_page)
        {
            case Page.Mine:
                DrawMine(world, me, faith);
                footer = Loc.T("R 큰 제례  /  ↑↓ 성지 고르기  /  P 순례  /  H 성전 선포  /  A 속죄  /  M 창세 이야기  /  B 깨진 밤의 기록  /  Tab 다음 쪽");
                break;
            case Page.World:
                DrawWorld(world, me, faith);
                footer = Loc.T("↑↓←→ 신앙 고르기  /  Enter 귀의 (신앙심이 든다)  /  M 그 믿음의 창세 이야기  /  B 깨진 밤의 기록  /  Tab 다음 쪽");
                break;
            default:
                DrawRealm(world, faith);
                footer = Loc.T("↑↓ 성전 대상 고르기  /  Enter 성전 선포  /  포교는 조정의 대제관 직무가 맡는다  /  Tab 다음 쪽");
                break;
        }

        string actionKey = $"{footer}|{rules}";
        if (_actions is not null && _actionsFor != actionKey)
        {
            _actionsFor = actionKey;
            // Travellers may inspect the court, but must not be offered its commands.
            PanelChrome.FillActions(_actions, footer, FaithSiteActionPolicy.HiddenFooterKeys(rules, _page == Page.Mine));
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

    private void Strip(CampaignWorld world, Character me, int faith)
    {
        int fervor = world.FervorOf(faith);
        int drift = world.FervorTargetOf(faith);
        _fervor!.Text = Loc.F("열의 {0} → {1}", fervor, drift) + (CampaignWorld.HeresyChance(fervor) > 0 ? "  " + Loc.F("이단 위험 {0}%/달", CampaignWorld.HeresyChance(fervor)) : string.Empty);
        _fervor.AddThemeColorOverride("font_color", CampaignWorld.HeresyChance(fervor) > 0 ? UiPalette.Vermilion : UiPalette.Cream);
        _fervorFill!.Size = new Vector2(94f * fervor / CampaignWorld.MaxFervor, 4);
        int piety = world.PietyOf(me);
        int level = CampaignWorld.PietyLevelOf(piety);
        int from = CampaignWorld.PietyLevels[level];
        int to = level + 1 < CampaignWorld.PietyLevels.Length ? CampaignWorld.PietyLevels[level + 1] : from;
        _piety!.Text = Loc.F("신앙심 {0}, {1}  (+{2}/열흘)", piety, PietyLevel(level), world.PietyPerTick(me));
        _pietyFill!.Size = new Vector2(to > from ? 102f * Math.Clamp(piety - from, 0, to - from) / (to - from) : 102f, 4);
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
        // Sized once in the tree with wrapping on, as with clipping.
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

    private void Chip(string text, Color ink, Vector2 at, Control parent, string piece = "chip")
    {
        PanelContainer chip = Widgets.Chip(piece);
        chip.Position = at;
        chip.AddChild(Widgets.Text(text, TextStyle.Small, Vector2.Zero, null, ink));
        parent.AddChild(chip);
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
        }
        else
        {
            frame.AddChild(Widgets.Text("?", TextStyle.Heading, new Vector2(0, size / 2f - 7), new Vector2(size + 2, 14), UiPalette.Muted, HorizontalAlignment.Center));
        }

        (parent ?? _body!).AddChild(frame);
        return frame;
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

    // ---------------------------------------------------------------- your faith

    private void DrawMine(CampaignWorld world, Character me, int faith)
    {
        FaithDef def = world.FaithList[faith];
        Color tint = Tint(def);

        // The faith itself.
        Panel card = Widgets.Panel("card", new Vector2(10, Top + 2), new Vector2(292, 86));
        _body!.AddChild(card);
        card.AddChild(new ColorRect { Position = new Vector2(1, 1), Size = new Vector2(3, 84), Color = tint, MouseFilter = MouseFilterEnum.Ignore });
        Text(def.Names.Local(), TextStyle.Heading, new Vector2(10, 2), new Vector2(276, 14), tint, parent: card);
        Text(FamilyName(world, def) + (def.HeresyOf is { } parent ? ", " + Loc.F("{0}에서 갈라짐", world.FaithList[world.FaithIndexOf(parent)].Names.Local()) : string.Empty),
            TextStyle.Muted, new Vector2(10, 16), new Vector2(276, 10), parent: card);
        Wrapped(def.Description?.Local() ?? string.Empty, TextStyle.Small, new Vector2(10, 27), new Vector2(276, 36), UiPalette.Cream, card);
        var chips = new HBoxContainer { Position = new Vector2(8, 66), MouseFilter = MouseFilterEnum.Ignore };
        chips.AddThemeConstantOverride("separation", 3);
        card.AddChild(chips);
        foreach ((string text, Color ink) in new[]
        {
            (HeadName(def.Head), UiPalette.Cream), (StanceName(def.Stance), def.Stance == FaithStance.Zealous ? UiPalette.Vermilion : def.Stance == FaithStance.Pluralist ? UiPalette.Jade : UiPalette.Cream),
            (ClergyName(def.Clergy), UiPalette.Cream), (PilgrimageName(def.Pilgrimage), UiPalette.Cream),
        })
        {
            PanelContainer chip = Widgets.Chip("chip");
            chip.AddChild(Widgets.Text(text, TextStyle.Small, Vector2.Zero, null, ink));
            chips.AddChild(chip);
        }

        UiFx.PopIn(card, 0);

        // The three tenets.
        IReadOnlyList<TenetDef> tenets = world.TenetsOf(faith);
        const int tenetW = 95;
        for (int t = 0; t < tenets.Count && t < 3; t++)
        {
            Panel tc = Widgets.Panel("card", new Vector2(10 + t * (tenetW + 3), Top + 92), new Vector2(tenetW, 56));
            _body.AddChild(tc);
            Text(tenets[t].Names.Local(), TextStyle.Small, new Vector2(5, 3), new Vector2(tenetW - 10, 11), UiPalette.GoldHi, parent: tc);
            Wrapped(TenetLine(tenets[t]), TextStyle.Muted, new Vector2(5, 15), new Vector2(tenetW - 10, 40), UiPalette.Jade, tc);
            UiFx.PopIn(tc, 0.03 * (t + 1));
        }

        // Virtues and sins, and the head of the faith.
        Text(Loc.T("미덕: ") + Traits(def.Virtues), TextStyle.Small, new Vector2(12, Top + 151), new Vector2(288, 11), UiPalette.Jade);
        Text(Loc.T("죄악: ") + Traits(def.Sins), TextStyle.Small, new Vector2(12, Top + 163), new Vector2(288, 11), UiPalette.Vermilion);
        int headId = world.HeadOfFaith(faith);
        Character? head = headId >= 0 ? world.CharacterById(headId) : null;
        Panel hc = Widgets.Panel("well", new Vector2(10, Top + 177), new Vector2(292, 30));
        _body.AddChild(hc);
        Portrait(world, head, 24, new Vector2(3, 2), head is null ? UiPalette.Line : tint, hc);
        string title = def.HeadTitle?.Local() ?? HeadName(def.Head);
        Text(def.Head == FaithHead.None ? Loc.T("이 믿음에는 수장이 없다") : head is null ? Loc.F("{0}: 비어 있다", title) : Loc.F("{0}: {1}", title, head.Shown()),
            TextStyle.Small, new Vector2(32, 3), new Vector2(256, 11), UiPalette.Cream, parent: hc);
        Text(head is null ? Loc.T("수장이 없으면 열의가 식는다") : head.Faction >= 0 ? _run!.FactionName(head.Faction) + (head.Id == me.Id ? ", " + Loc.T("바로 당신") : string.Empty) : string.Empty,
            TextStyle.Muted, new Vector2(32, 15), new Vector2(256, 11), parent: hc);

        DrawMe(world, me, faith);
        DrawSites(world, me, faith, tint);
    }

    private void DrawMe(CampaignWorld world, Character me, int faith)
    {
        const int x = 308;
        Panel card = Widgets.Panel("card", new Vector2(x, Top + 2), new Vector2(W - x - 10, 58));
        _body!.AddChild(card);
        bool banned = world.IsExcommunicated(me);
        Portrait(world, me, 30, new Vector2(5, 5), banned ? UiPalette.Vermilion : UiPalette.Gold, card);
        Text(me.Shown(), TextStyle.Body, new Vector2(42, 2), new Vector2(150, 14), parent: card);
        int renown = world.RenownLevelOf(me);
        Text(Loc.F("명성 {0}, {1}", me.Fame, RenownLevel(renown)), TextStyle.Small, new Vector2(42, 17), new Vector2(150, 11), UiPalette.Sky, parent: card);
        int from = CampaignWorld.RenownLevels[renown];
        int to = renown + 1 < CampaignWorld.RenownLevels.Length ? CampaignWorld.RenownLevels[renown + 1] : from;
        Meter(new Vector2(42, 30), 100, to > from ? me.Fame - from : 1, to > from ? to - from : 1, UiPalette.Sky, card);
        int level = world.PietyLevelOf(me);
        Text(Loc.F("신앙심 단계 {0}/5", level), TextStyle.Muted, new Vector2(150, 26), new Vector2(130, 10), align: HorizontalAlignment.Right, parent: card);

        string status;
        Color ink = UiPalette.Cream;
        if (banned)
        {
            status = Rules(world) ? Loc.F("파문당했다, A 속죄 (신앙심 {0}, 은 {1})", CampaignWorld.AtonePiety, CampaignWorld.AtoneSilver)
                : Loc.T("나라의 제례와 성전은 군주가 정한다");
            ink = UiPalette.Vermilion;
        }
        else if (world.PilgrimageOf(me) is { } trip)
        {
            status = Loc.F("성지 {0} 순례 중, {1}일 뒤 돌아온다", _run!.RegionName(trip.Site), Math.Max(0, trip.ReturnDay - world.Day));
            ink = UiPalette.Jade;
        }
        else if (world.IsHeadOfFaith(me))
        {
            status = Loc.T("믿음의 수장이다, 신앙심이 더 빨리 쌓인다");
            ink = UiPalette.GoldHi;
        }
        else if (Rules(world))
        {
            int wait = world.LastRiteOf(_run!.ViewFaction) + CampaignWorld.RiteCooldown - world.Day;
            status = wait > 0 ? Loc.F("다음 큰 제례까지 {0}일", wait) : Loc.F("R 큰 제례를 올릴 수 있다 (은 {0})", CampaignWorld.RiteSilver);
            ink = wait > 0 ? UiPalette.Muted : UiPalette.Jade;
        }
        else
        {
            status = Loc.T("성지에 가서 P로 순례의 예를 올린다");
        }

        Text(status, TextStyle.Small, new Vector2(42, 40), new Vector2(W - x - 58, 11), ink, parent: card);
        UiFx.PopIn(card, 0.02);
    }

    private void DrawSites(CampaignWorld world, Character me, int faith, Color tint)
    {
        const int x = 308;
        int f = _run!.ViewFaction;
        bool walker = _run.HeroId >= 0 && me.Post != CharacterPost.Ruler;
        bool rules = Rules(world);
        IReadOnlyList<int> holy = world.HolySitesOf(faith);
        IReadOnlyList<int> sites = walker ? world.PilgrimageSitesOf(faith) : holy;
        int selectedIndex = FaithSiteActionPolicy.SiteIndex(sites, _siteRegion);
        if (selectedIndex < 0)
        {
            selectedIndex = 0;
            _siteRegion = sites.Count == 0 ? -1 : sites[0];
        }
        Text(Loc.T("성지"), TextStyle.Heading, new Vector2(x, Top + 64), new Vector2(80, 14), UiPalette.GoldHi);
        int held = holy.Count(s => world.Regions[s].Owner >= 0 && world.FaithOfFaction(world.Regions[s].Owner) == faith);
        Text(Loc.F("믿음의 손에 {0}/{1}", held, holy.Count), TextStyle.Muted, new Vector2(W - 140, Top + 66), new Vector2(130, 11), align: HorizontalAlignment.Right);
        const int maxRows = 5;
        int first = Math.Max(0, selectedIndex - maxRows + 1);
        for (int i = first; i < sites.Count && i < first + maxRows; i++)
        {
            int site = sites[i];
            bool isGuest = !holy.Contains(site);
            int owner = world.Regions[site].Owner;
            int ownerFaith = owner >= 0 ? world.FaithOfFaction(owner) : -1;
            int hostility = ownerFaith >= 0 ? world.HostilityOf(faith, ownerFaith) : 0;
            Panel row = Widgets.Panel(i == selectedIndex ? "card_selected" : "card", new Vector2(x, Top + 80 + (i - first) * 25), new Vector2(W - x - 10, 23));
            _body!.AddChild(row);
            Clickable(row, () => _siteRegion = site);
            row.AddChild(new ColorRect { Position = new Vector2(1, 1), Size = new Vector2(2, 21), Color = hostility == 0 ? tint : HostilityColor(hostility), MouseFilter = MouseFilterEnum.Ignore });
            Text(_run.RegionName(site) + (i == 0 && world.FaithList[faith].Head == FaithHead.Temporal ? " ★" : string.Empty), TextStyle.Small, new Vector2(7, 1), new Vector2(110, 11), UiPalette.Cream, parent: row);
            string holder = owner < 0 ? Loc.T("주인 없는 땅") : owner == f ? Loc.T("우리 땅") : _run.FactionName(owner);
            string status = isGuest ? ", " + Loc.T("공동 순례처") : ownerFaith >= 0 && owner != f ? ", " + Hostility(hostility) : string.Empty;
            Text(holder + status, TextStyle.Muted, new Vector2(7, 11), new Vector2(150, 10), isGuest || owner == f ? UiPalette.Jade : HostilityColor(hostility), parent: row);
            string? why = world.PilgrimageObstacle(me, site, walker);
            string? war = rules && !isGuest && f >= 0 && owner != f ? world.HolyWarObstacle(f, site) : "target";
            FaithSiteAction offer = FaithSiteActionPolicy.Choose(walker, me.TravelTo >= 0, rules, why, war);
            if (i == selectedIndex && (offer is FaithSiteAction.Rite or FaithSiteAction.Route))
            {
                string caption = offer == FaithSiteAction.Rite ? Loc.F("순례 (은 {0})", CampaignWorld.PilgrimageSilver) : Loc.T("순례길 보기");
                var size = new Vector2(107, 19);
                var action = Widgets.Button(caption, new Vector2(row.Size.X - 113f, 2f), size, primary: true, small: true);
                action.SetDeferred(Control.PropertyName.Size, size);
                action.Pressed += () =>
                {
                    Pilgrimage(world, me, site, offer);
                    _built = string.Empty;
                    Refresh();
                };
                row.AddChild(action);
            }
            else
            {
                string right = offer switch
                {
                    FaithSiteAction.Rite => Loc.F("P 순례 (은 {0})", CampaignWorld.PilgrimageSilver),
                    FaithSiteAction.Route => Loc.T("순례길 보기"),
                    FaithSiteAction.HolyWar => Loc.F("H 성전 (신앙심 {0})", world.HolyWarCostOf(f)),
                    _ when !walker && !rules => Loc.T("나라의 제례와 성전은 군주가 정한다"),
                    _ when walker && why == "there" => Loc.T("현지에서 예식"),
                    _ => PilgrimageWhy(why!),
                };
                Text(right, TextStyle.Muted, new Vector2(150, 6), new Vector2(row.Size.X - 156, 10), offer != FaithSiteAction.None ? UiPalette.GoldHi : null, HorizontalAlignment.Right, row);
            }
        }

        if (sites.Count > 0)
        {
            int chosen = _siteRegion;
            int owner = world.Regions[chosen].Owner;
            string second;
            if (walker)
            {
                second = Loc.F("성지에서 은 {0}을 바쳐 예를 올린다. 신앙심 {1}과 명성 {2}을 얻고 시름이 최대 {3} 줄어든다.",
                    CampaignWorld.PilgrimageSilver, world.PilgrimagePietyOf(faith), CampaignWorld.PilgrimageFame, CampaignWorld.PilgrimageStressRelief);
            }
            else if (rules && owner >= 0 && owner != f && f >= 0)
            {
                string? war = world.HolyWarObstacle(f, chosen);
                second = war is null ? Loc.F("H로 {0}에게 성전을 선포할 수 있다 (신앙심 {1})", _run.FactionName(owner), world.HolyWarCostOf(f)) : Loc.T("성전: ") + HolyWarWhy(world, f, war);
            }
            else
            {
                second = Loc.F("순례: 은 {0}, {1}일, 돌아오면 신앙심과 명성이 오르고 근심이 풀린다", CampaignWorld.PilgrimageSilver, CampaignWorld.PilgrimageDays);
            }

            _detail!.Text = Loc.T("같은 믿음이 지키는 성지가 많을수록 교세와 군주의 신앙심이 오른다.") + "\n" + second
                + "\n" + Loc.T("성지에서는 다른 계통의 창세 이야기도 들을 수 있다.");
        }
        else
        {
            _detail!.Text = Loc.T("이 믿음에는 성지가 없다");
        }
    }

    // ---------------------------------------------------------------- the faiths of the world

    private void DrawWorld(CampaignWorld world, Character me, int mine)
    {
        _faithRows.Clear();
        var families = world.Content.FaithFamilies.OrderBy(x => x.Order).Select(x => x.Id).ToList();
        _faithRows.AddRange(Enumerable.Range(0, world.FaithList.Count)
            .Where(i => !world.FaithList[i].Secret || i == mine)
            .OrderBy(i => families.IndexOf(world.FaithList[i].Family)).ThenBy(i => world.FaithList[i].Order).ThenBy(i => i));
        if (!_faithRows.Contains(_faith))
        {
            _faith = mine;
        }

        var (protectedCount, writtenAccounts) = _faith != mine && Rules(world)
            ? world.PreviewHousePeaceProtectionsAtConversion(me, _faith) : default;
        int half = (_faithRows.Count + 1) / 2;
        int rowH = protectedCount > 0 && half >= 12 ? 16 : 17;
        float colW = (W - 24) / 2f;
        for (int n = 0; n < _faithRows.Count; n++)
        {
            int faith = _faithRows[n];
            FaithDef def = world.FaithList[faith];
            int hostility = world.HostilityOf(mine, faith);
            float x = 10 + (n >= half ? colW + 4 : 0);
            float y = Top + 2 + (n % half) * rowH;
            bool gold = faith == mine && faith != _faith;
            Panel row = Widgets.Panel(faith == _faith ? "card_selected" : gold ? "chip_gold" : "card", new Vector2(x, y), new Vector2(colW, rowH - 1));
            _body!.AddChild(row);
            Clickable(row, () => _faith = faith);
            row.AddChild(new ColorRect { Position = new Vector2(1, 1), Size = new Vector2(3, rowH - 3), Color = Tint(def), MouseFilter = MouseFilterEnum.Ignore });
            Color ink = gold ? UiPalette.OnGold : faith == mine ? UiPalette.GoldHi : UiPalette.Cream;
            Text(def.Names.Local() + (def.HeresyOf is not null ? " ‡" : string.Empty), TextStyle.Small, new Vector2(7, 2), new Vector2(116, 11), ink, parent: row);
            Text(faith == mine ? Loc.T("우리 믿음") : Hostility(hostility), TextStyle.Muted, new Vector2(124, 3), new Vector2(62, 10), faith == mine ? ink : HostilityColor(hostility), parent: row);
            Text(Loc.F("고을 {0}", world.Adherents(faith)), TextStyle.Muted, new Vector2(186, 3), new Vector2(52, 10), gold ? ink : null, HorizontalAlignment.Right, row);
            Meter(new Vector2(244, 6), colW - 250, world.FervorOf(faith), CampaignWorld.MaxFervor, CampaignWorld.HeresyChance(world.FervorOf(faith)) > 0 ? UiPalette.Vermilion : UiPalette.Gold, row);
        }

        if (_faith >= 0)
        {
            FaithDef def = world.FaithList[_faith];
            string tenets = string.Join(", ", world.TenetsOf(_faith).Select(t => t.Names.Local()));
            string sites = string.Join(", ", world.HolySitesOf(_faith).Select(s => _run!.RegionName(s)));
            int headId = world.HeadOfFaith(_faith);
            string head = def.Head == FaithHead.None ? HeadName(def.Head) : (def.HeadTitle?.Local() ?? HeadName(def.Head)) + " " + (headId >= 0 ? _run!.PersonName(headId) : Loc.T("(빈자리)"));
            string cost = _faith == mine ? Loc.T("우리가 지키는 믿음") : def.Secret ? Loc.T("숨은 신앙")
                : !Rules(world) ? Loc.T("나라의 제례와 성전은 군주가 정한다")
                : Loc.F("Enter 귀의: 신앙심 {0}", world.ConversionCostOf(me, _faith));
            if (protectedCount > 0)
            {
                string protection = writtenAccounts == 0
                    ? Loc.F("가문의 화해로 {0}명이 기존 신앙을 지킨다", protectedCount)
                    : Loc.F("화해 덕에 {0}명이 신앙을 지킨다. 이 중 {1}명은 집안 기록을 내민다.", protectedCount, writtenAccounts);
                Text(protection, TextStyle.Small, new Vector2(12, Bottom - 15), new Vector2(W - 24, 12), UiPalette.Jade);
            }

            _detail!.Text = Loc.F("{0} ({1}) — {2}", def.Names.Local(), FamilyName(world, def), def.Description?.Local() ?? string.Empty)
                + "\n" + Loc.F("교의 {0}, 성지 {1}, {2}, {3}, {4}", tenets, sites, head, StanceName(def.Stance), cost)
                + "\n" + MythLine(world, _faith);
        }
    }

    // ---------------------------------------------------------------- your lands and holy wars

    private void DrawRealm(CampaignWorld world, int faith)
    {
        int f = _run!.ViewFaction;
        _targets.Clear();
        if (f < 0)
        {
            Text(Loc.T("섬기는 나라가 없다. 나라의 믿음과 성전은 조정에 들어야 보인다."), TextStyle.Small, new Vector2(12, Top + 6), new Vector2(W - 24, 12), UiPalette.Muted);
            _detail!.Text = string.Empty;
            return;
        }

        // The priests' work.
        Panel card = Widgets.Panel("card", new Vector2(10, Top + 2), new Vector2(292, 62));
        _body!.AddChild(card);
        int other = world.OtherFaithShare(f);
        Text(Loc.F("다른 믿음의 땅 {0}%", other), TextStyle.Heading, new Vector2(6, 3), new Vector2(180, 14), other >= 30 ? UiPalette.Vermilion : UiPalette.GoldHi, parent: card);
        Text(Loc.F("관용 {0}%", world.RealmStatOf(f, RealmStat.Tolerance)), TextStyle.Small, new Vector2(186, 5), new Vector2(100, 11), UiPalette.Sky, HorizontalAlignment.Right, card);
        int target = world.ConversionTargetOf(f);
        int pace = world.ConversionPerDay(f);
        if (target >= 0)
        {
            Text(Loc.F("포교 중: {0} ({1}), 하루 +{2}", _run.RegionName(target), _run.FaithName(world.FaithOfRegion(target)), pace), TextStyle.Small, new Vector2(6, 21), new Vector2(280, 11), pace > 0 ? UiPalette.Jade : UiPalette.Muted, parent: card);
            Meter(new Vector2(6, 35), 280, world.ConversionOf(target), CampaignWorld.ConvertAt, UiPalette.Jade, card);
            int days = pace > 0 ? (CampaignWorld.ConvertAt - world.ConversionOf(target) + pace - 1) / pace : -1;
            Text(days >= 0 ? Loc.F("{0}/{1}, 약 {2}일 뒤 돌아선다", world.ConversionOf(target), CampaignWorld.ConvertAt, days) : Loc.T("포교하는 이가 없다, 대제관에게 포교를 맡기라"),
                TextStyle.Muted, new Vector2(6, 44), new Vector2(280, 10), parent: card);
        }
        else
        {
            Text(Loc.T("온 나라가 우리 믿음을 지킨다"), TextStyle.Small, new Vector2(6, 24), new Vector2(280, 11), UiPalette.Jade, parent: card);
        }

        // The lands of other faiths.
        Text(Loc.T("다른 믿음의 고을"), TextStyle.Small, new Vector2(12, Top + 68), new Vector2(200, 11), UiPalette.GoldHi);
        var lands = Enumerable.Range(0, world.Regions.Count).Where(r => world.Regions[r].Owner == f && world.FaithOfRegion(r) >= 0 && world.FaithOfRegion(r) != faith)
            .OrderByDescending(r => world.HostilityOf(faith, world.FaithOfRegion(r))).ThenBy(r => r).ToList();
        const int landH = 13;
        int fit = (Bottom - (Top + 82)) / landH;
        for (int i = 0; i < lands.Count && i < fit; i++)
        {
            int r = lands[i];
            int hostility = world.HostilityOf(faith, world.FaithOfRegion(r));
            float y = Top + 82 + i * landH;
            bool last = i == fit - 1 && lands.Count > fit;
            Text(last ? Loc.F("…그 밖에 {0}곳", lands.Count - i) : _run.RegionName(r) + (r == target ? " ◂" : string.Empty), TextStyle.Small, new Vector2(14, y), new Vector2(100, 11), r == target ? UiPalette.Jade : UiPalette.Cream);
            if (last)
            {
                break;
            }

            Text(_run.FaithName(world.FaithOfRegion(r)), TextStyle.Muted, new Vector2(114, y + 1), new Vector2(96, 10), HostilityColor(hostility));
            int order = world.OrderBreakdownOf(r).Faith;
            Text(Loc.F("질서 {0}", order), TextStyle.Muted, new Vector2(210, y + 1), new Vector2(50, 10), order < 0 ? UiPalette.Vermilion : UiPalette.Muted, HorizontalAlignment.Right);
            Meter(new Vector2(264, y + 4), 36, world.ConversionOf(r), CampaignWorld.ConvertAt, UiPalette.Jade);
        }

        if (lands.Count == 0)
        {
            Text(Loc.T("없다"), TextStyle.Muted, new Vector2(14, Top + 82), new Vector2(100, 11));
        }

        DrawTargets(world, f, faith);
    }

    private void DrawTargets(CampaignWorld world, int f, int faith)
    {
        const int x = 308;
        bool rules = Rules(world);
        _targets.AddRange(world.HolyWarTargetsOf(f));
        _target = Math.Clamp(_target, 0, Math.Max(0, _targets.Count - 1));
        Text(Loc.T("성전"), TextStyle.Heading, new Vector2(x, Top + 2), new Vector2(80, 14), UiPalette.GoldHi);
        Text(Loc.F("신앙심 {0} 들여 선포", world.HolyWarCostOf(f)), TextStyle.Muted, new Vector2(W - 160, Top + 4), new Vector2(150, 11), align: HorizontalAlignment.Right);
        if (_targets.Count == 0)
        {
            Wrapped(Loc.T("지금 성전을 걸 땅이 없다. 성전은 우리 믿음의 성지나 우리 믿음을 지키는 고을이 이교도의 손에 있을 때 부른다."), TextStyle.Small, new Vector2(x, Top + 22), new Vector2(W - x - 12, 40), UiPalette.Muted);
            _detail!.Text = Loc.T("성전을 부르면 신앙심을 바치고, 그 땅에 대한 성전 명분으로 전쟁이 열린다, 승단과 열의가 오른다");
            return;
        }

        const int rowH = 25;
        int fit = (Bottom - (Top + 20)) / rowH;
        int first = Math.Clamp(_target - fit + 1, 0, Math.Max(0, _targets.Count - fit));
        IReadOnlyList<int> sites = world.HolySitesOf(faith);
        for (int i = first; i < _targets.Count && i < first + fit; i++)
        {
            int r = _targets[i];
            int owner = world.Regions[r].Owner;
            int hostility = world.HostilityOf(faith, world.FaithOfFaction(owner));
            Panel row = Widgets.Panel(i == _target ? "card_selected" : "card", new Vector2(x, Top + 20 + (i - first) * rowH), new Vector2(W - x - 10, rowH - 2));
            _body!.AddChild(row);
            int index = i;
            Clickable(row, () => _target = index);
            bool holy = sites.Contains(r);
            Text(_run!.RegionName(r) + (holy ? " ✦" : string.Empty), TextStyle.Small, new Vector2(6, 1), new Vector2(120, 11), holy ? UiPalette.GoldHi : UiPalette.Cream, parent: row);
            Text(_run.FactionName(owner) + ", " + _run.FaithName(world.FaithOfFaction(owner)), TextStyle.Muted, new Vector2(6, 11), new Vector2(180, 10), HostilityColor(hostility), parent: row);
            string? why = rules ? world.HolyWarObstacle(f, r) : null;
            bool declare = FaithSiteActionPolicy.CanDeclareHolyWar(rules, why);
            string status = !rules ? Loc.T("나라의 제례와 성전은 군주가 정한다")
                : declare ? Loc.T("Enter 선포") : HolyWarWhy(world, f, why!);
            Text(status, TextStyle.Muted, new Vector2(150, 6), new Vector2(row.Size.X - 156, 10), declare ? UiPalette.GoldHi : rules ? UiPalette.Vermilion : UiPalette.Muted, HorizontalAlignment.Right, row);
        }

        int chosen = _targets[_target];
        _detail!.Text = Loc.F("{0}, {1}의 땅, {2}", _run!.RegionName(chosen), _run.FactionName(world.Regions[chosen].Owner), sites.Contains(chosen) ? Loc.T("우리 믿음의 성지") : Loc.T("우리 믿음을 지키는 고을"))
            + "\n" + Loc.T("성전을 부르면 신앙심을 바치고, 그 땅에 대한 성전 명분으로 전쟁이 열린다, 승단과 열의가 오른다");
    }
}
