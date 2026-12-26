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
/// The town screen (고을 살림, Shift+N): a town's classes and their mood, its market with stock and prices, the districts and
/// workshops it can raise, the offices and who sits in them, its policies and taxes, and its guilds. Anyone may look;
/// the keys that change things work only where the player may govern. Every action becomes a command through
/// <see cref="CampaignRun"/>.
/// </summary>
public partial class CityPanel : Panel
{
    private const int PanelWidth = 612;
    private const int PanelHeight = 318;
    private const int HeaderHeight = 49;
    private const int RowHeight = 11;
    private const int VisibleRows = 14;
    private const int DetailTop = HeaderHeight + VisibleRows * RowHeight + 6;
    private const int DetailHeight = 84;
    private const int DeliveryHeight = 20;
    private const int FundSilver = 50;

    // Row ids on the build page: kind * Stride + index.
    private const int Stride = 10_000;
    private const int RowProject = 0;
    private const int RowDistrict = 1;
    private const int RowWorkshopDef = 2;
    private const int RowWorkshop = 3;

    // Row ids on the policy page: policies first, then taxes.
    private const int RowTax = 1;

    private static string[] PageNames => new[] { Loc.T("개요"), Loc.T("장터"), Loc.T("짓기"), Loc.T("관아"), Loc.T("시책"), Loc.T("조합"), Loc.T("상단"), Loc.T("길목") };

    private static (string Title, int X)[][] Columns => new[]
    {
        new[] { (Loc.T("계층"), 10), (Loc.T("사람"), 96), (Loc.T("집"), 150), (Loc.T("민심"), 204), (Loc.T("기본"), 246), (Loc.T("편의"), 286), (Loc.T("사치"), 326), (Loc.T("일"), 366), (Loc.T("오르는 곳"), 440) },
        new[] { (Loc.T("재화"), 10), (Loc.T("갈래"), 96), (Loc.T("쌓임"), 150), (Loc.T("바람"), 206), (Loc.T("값"), 262), (Loc.T("시세"), 306), (Loc.T("만듦"), 350), (Loc.T("씀"), 406), (Loc.T("오감"), 462), (Loc.T("평소 값"), 530) },
        new[] { (Loc.T("짓기"), 10), (Loc.T("갈래"), 138), (Loc.T("값"), 210), (Loc.T("일"), 246), (Loc.T("만드는 것"), 272), (Loc.T("상태"), 470) },
        new[] { (Loc.T("관직"), 10), (Loc.T("맡은 이"), 100), (Loc.T("재주"), 210), (Loc.T("녹봉"), 248), (Loc.T("효과"), 284), (Loc.T("상태"), 500) },
        new[] { (Loc.T("시책"), 10), (Loc.T("갈래"), 110), (Loc.T("유지"), 166), (Loc.T("효과"), 200), (Loc.T("상태"), 500) },
        new[] { (Loc.T("조합"), 10), (Loc.T("계층"), 110), (Loc.T("세력"), 170), (Loc.T("효과"), 214), (Loc.T("상태"), 500) },
        new[] { (Loc.T("상단"), 10), (Loc.T("밑천"), 110), (Loc.T("수레"), 176), (Loc.T("어제 벌이"), 216), (Loc.T("모은 벌이"), 280), (Loc.T("쌓은 곡식"), 350), (Loc.T("상태"), 430) },
        new[] { (Loc.T("이어지는 고을"), 10), (Loc.T("관문을 지키는 곳"), 155), (Loc.T("단계"), 300), (Loc.T("외국 화물세"), 366), (Loc.T("누적 징수"), 484) },
    };

    private enum Page
    {
        Overview,
        Market,
        Build,
        Offices,
        Policies,
        Guilds,
        Houses,
        Roads,
    }

    private CampaignRun? _run;
    private bool _deliveryPaneOpen;
    private Page _page;
    private int _selected;
    private int _scroll;
    private LineEdit? _filter;
    private int _region = -1;
    private Label? _title;
    private Label? _detail;
    private Panel? _delivery;
    private Label? _deliveryLabel;
    private Label? _deliveryStatus;
    private Button? _waitDelivery;
    private bool _marketRowsBuilt;
    private bool _buildRowsBuilt;
    private readonly List<CityProject> _buildProjects = new();
    private bool _marketFoodOnly;
    private int _deliveryCommodity = -1;
    private Passer? _deliveryPasser;
    private Label? _footer;
    private HFlowContainer? _actions;
    private string _actionsFor = string.Empty;
    private Label? _notice;
    private Panel? _highlight;
    private HBoxContainer? _tabs;
    private Tween? _tween;
    private readonly List<Label> _cells = new();
    private readonly List<int> _rows = new();
    private readonly List<string[]> _text = new();
    private readonly List<Color> _tint = new();
    private double _noticeLeft;
    private readonly record struct WorkMarketLink(CityProject Project, int Commodity, string BuildFilter);
    private WorkMarketLink? _workMarketLink;
    private (CityProject Project, int Commodity)? _workDelivery;

    /// <summary>The town on show.</summary>
    public int Region => _region;

    public override void _Ready()
    {
        Position = new Vector2((640 - PanelWidth) / 2f, (360 - PanelHeight) / 2f - 10);
        Size = new Vector2(PanelWidth, PanelHeight);
        Widgets.Skin(this, "panel_title");
        Visible = false;
    }

    private void EnsureControls()
    {
        if (_title is not null) return;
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

        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(HeaderInset, 6), new Vector2(0, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _tabs = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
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
        FitCityHeaderTabs();

        _detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, DetailTop), new Vector2(PanelWidth - 24, DetailHeight));
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_detail);

        _delivery = Widgets.Panel("well", new Vector2(10, DetailTop), new Vector2(PanelWidth - 20, DeliveryHeight - 2));
        _delivery.MouseFilter = MouseFilterEnum.Pass;
        _deliveryLabel = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(4, 1), new Vector2(PanelWidth - 28, 12), UiPalette.Jade);
        _deliveryLabel.Name = "MarketDelivery";
        _deliveryLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _delivery.AddChild(_deliveryLabel);
        _deliveryStatus = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, Vector2.Zero, UiPalette.Jade);
        _deliveryStatus.Name = "MarketDeliveryStatus";
        _deliveryStatus.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _delivery.AddChild(_deliveryStatus);
        _waitDelivery = HotkeyButtons.Make(Loc.T("입고 기다리기"));
        _waitDelivery.Alignment = HorizontalAlignment.Center;
        _waitDelivery.Name = "WaitMarketDelivery";
        _waitDelivery.Pressed += ActOnMarketDelivery;
        _delivery.AddChild(_waitDelivery);
        _delivery.Hide();
        AddChild(_delivery);
        _footer = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(10, PanelHeight - 26), new Vector2(PanelWidth - 20, 24));
        _footer.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _footer.Visible = false;
        AddChild(_footer);
        _actions = PanelChrome.ActionBar(PanelWidth, PanelHeight);
        AddChild(_actions);
        _filter = PanelChrome.FilterField(PanelWidth, PanelHeight, () =>
        {
            CloseQuickMenu();
            _marketRowsBuilt = false;
            _buildRowsBuilt = false;
            _scroll = 0;
            _selected = 0;
            Refresh();
        });
        AddChild(_filter);
        PanelChrome.MakeDraggable(this, "city");
        AddChild(PanelChrome.CloseButton(PanelWidth, "Shift+N / Esc", () =>
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
        }));
        BuildCityHeaderFacts();
        BuildFestivalContest();
        BuildFoodPurchase();
        BuildWorkCancellation();
    }

    public override void _Process(double delta)
    {
        if (_foodOrder is { } order && _run is { } run && run.World.Tick > order.Tick)
        {
            _foodOrder = null;
            string changed = Loc.T("장터의 거래 조건이 바뀌었다.");
            if (_purchaseCard is { IsOpen: true } purchase) purchase.Notice(changed);
            else Notice(changed);
        }
        if (_noticeLeft > 0)
        {
            _noticeLeft -= delta;
            if (_noticeLeft <= 0 && _notice is not null)
            {
                SetCityNotice(string.Empty);
            }
        }
    }

    public override void _ExitTree()
    {
        if (_run is { } run) run.EventSeen -= ObserveFoodOrder;
    }

    /// <summary>Shows the town of a region, or tells the player there is none.</summary>
    public void Open(CampaignRun run, int region, bool showConstruction = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        EnsureControls();
        _deliveryPaneOpen = true;
        if (!ReferenceEquals(run, _run) || region != _region)
        {
            _workCancelCard?.Close();
            _workMarketLink = null;
            _workDelivery = null;
            _workDistrictLink = null;
            _gateDraft = null;
            _gateForecast = null;
            _buildRowsBuilt = false;
        }
        if (!ReferenceEquals(run, _run))
        {
            if (_run is { } previous) previous.EventSeen -= ObserveFoodOrder;
            _purchaseCard?.Close();
            _foodOrder = null;
            run.EventSeen += ObserveFoodOrder;
        }
        _run = run;
        if (region != _region || showConstruction)
        {
            _region = region;
            Turn(showConstruction ? Page.Build : _page);
            if (showConstruction && _filter is not null)
                _filter.Text = string.Empty;
        }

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

    public void Close()
    {
        _deliveryPaneOpen = false;
        CloseQuickMenu();
        _workCancelCard?.Close();
        _purchaseCard?.Close();
        _workMarketLink = null;
        _workDelivery = null;
        _workDistrictLink = null;
        _gateDraft = null;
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

    internal bool ShowsDeliveryAt(int region) => _deliveryPaneOpen && Visible && _region == region;

    /// <summary>Turns to a page by number: 0 overview through 7 roads.</summary>
    public void ShowPage(int page)
    {
        Turn((Page)Math.Clamp(page, 0, PageNames.Length - 1));
        Refresh();
    }

    internal void ShowMarket(bool foodOnly = false)
    {
        Turn(Page.Market);
        _marketFoodOnly = foodOnly;
        Refresh();
    }

    private void Turn(Page page)
    {
        CloseQuickMenu();
        _workCancelCard?.Close();
        _purchaseCard?.Close();
        _marketRowsBuilt = false;
        _buildRowsBuilt = false;
        _marketFoodOnly = false;
        _workMarketLink = null;
        _workDistrictLink = null;
        _page = page;
        _selected = 0;
        _scroll = 0;
        _gateDraft = null;
    }

    private void Notice(string text)
    {
        if (_notice is not null)
        {
            SetCityNotice(text);
            _noticeLeft = 3;
        }
    }

    private void ShowCityOrder(CityOrderResult result, string success, string? sound = null, float volume = -8f)
    {
        Notice(result switch
        {
            CityOrderResult.Applied => success,
            CityOrderResult.BattlePending => Loc.T("전투 처리가 끝난 뒤 다시 시도해 주세요."),
            _ => Loc.T("상황이 바뀌어 명령을 실행할 수 없습니다."),
        });
        if (result == CityOrderResult.Applied && sound is not null)
        {
            GameAudio.Play(sound, volume, 100);
        }
        Refresh();
    }

    private bool Picked(out int row)
    {
        row = _selected >= 0 && _selected < _rows.Count ? _rows[_selected] : -1;
        return row >= 0;
    }

    // ---------------------------------------------------------------- keys

    /// <summary>Keys while the panel is open; returns true when the key was the panel's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        if (_workCancelCard is { IsOpen: true } cancellation && cancellation.HandleKey(key))
        {
            return true;
        }
        if (_purchaseCard is { IsOpen: true } purchase && purchase.HandleKey(key))
        {
            return true;
        }
        if (PanelChrome.FocusFilter(key, _filter))
        {
            return true;
        }

        CampaignWorld world = _run.World;
        switch (key.Keycode)
        {
            case Key.Escape:
            case Key.N when key.ShiftPressed:
                Close();
                GameAudio.Play("bookClose", -8f, 100);
                return true;
            case Key.Tab:
                Turn((Page)(((int)_page + (key.ShiftPressed ? PageNames.Length - 1 : 1)) % PageNames.Length));
                GameAudio.Play("bookFlip1", -10f, 60);
                Refresh();
                return true;
            case Key.M when !key.CtrlPressed && !key.AltPressed && !key.MetaPressed:
                if (key.ShiftPressed ? AdvanceWorkMaterial(world) : ToggleWorkMarket(world))
                    return true;
                break;
            case Key.Up:
                CloseQuickMenu();
                _selected = Math.Max(0, _selected - 1);
                Refresh();
                return true;
            case Key.D when _page == Page.Market && _run.HeroMode:
                DonateFrontierFood(single: key.ShiftPressed);
                return true;
            case Key.B when _page == Page.Market && _run.HeroMode:
            case Key.Enter or Key.KpEnter when _page == Page.Market && _foodPurchase is not null:
                OpenMarketPurchase(fill: key.ShiftPressed);
                return true;
            case Key.Down:
                CloseQuickMenu();
                _selected = Math.Min(Math.Max(0, _rows.Count - 1), _selected + 1);
                Refresh();
                return true;
            case Key.Comma or Key.Period:
                CloseQuickMenu();
                StepTown(world, key.Keycode == Key.Period ? 1 : -1);
                GameAudio.Play("bookFlip1", -10f, 60);
                Refresh();
                return true;
            default:
                break;
        }

        if (world.CityAt(_region) is not City city)
        {
            return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
        }

        bool acts = key.Keycode is Key.Enter or Key.KpEnter or Key.X or Key.P or Key.R or Key.S or Key.F or Key.K or Key.L or Key.Left or Key.Right;
        if (acts && !world.MayGovern(_run.PlayerId, _region))
        {
            Notice(Loc.T("이 고을을 다스릴 권한이 없다 (보기만 할 수 있다)"));
            return true;
        }

        switch (key.Keycode)
        {
            case Key.R:
            {
                int remit = Math.Clamp(city.Remit + (key.ShiftPressed ? -10 : 10), 0, 100);
                if (remit != city.Remit)
                {
                    ShowCityOrder(_run.CityRun(_region, remit, null), Loc.F("나라에 올리는 몫: {0}%", remit));
                }
                return true;
            }

            case Key.S:
            {
                bool steward = !city.Steward;
                ShowCityOrder(_run.CityRun(_region, null, steward),
                    steward ? Loc.T("고을 일을 아전에게 맡긴다") : Loc.T("아전에게 맡기던 일을 직접 챙긴다"));
                return true;
            }
            case Key.F:
                int silver = CityFundingAmount(world);
                if (silver == 0)
                {
                    Notice(Loc.T("보낼 은이 없습니다."));
                    return true;
                }
                ShowCityOrder(_run.CityFund(_region, silver), Loc.T("고을 곳간에 은을 보냈습니다."), "handleCoins1", -6f);
                return true;
            default:
                break;
        }

        return _page switch
        {
            Page.Build => BuildKey(key, world, city),
            Page.Offices => OfficesKey(key, world, city),
            Page.Policies => PoliciesKey(key, world, city),
            Page.Guilds => GuildsKey(key, world, city),
            Page.Houses => HousesKey(key, world),
            Page.Roads => RoadsKey(key, world),
            _ => key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3),
        };
    }

    private void StepTown(CampaignWorld world, int step)
    {
        var towns = new List<int>();
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.CityAt(r) is not null && world.MayGovern(_run!.PlayerId, r))
            {
                towns.Add(r);
            }
        }

        if (towns.Count == 0)
        {
            int f = _run!.ViewFaction;
            for (int r = 0; r < world.RegionCount; r++)
            {
                if (world.CityAt(r) is not null && f >= 0 && world.Regions[r].Owner == f)
                {
                    towns.Add(r);
                }
            }
        }

        if (towns.Count == 0)
        {
            Notice(Loc.T("다스리는 고을이 없다"));
            return;
        }

        int at = towns.IndexOf(_region);
        int next = towns[((at < 0 ? 0 : at + step) % towns.Count + towns.Count) % towns.Count];
        if (next != _region)
        {
            _workMarketLink = null;
            _workDelivery = null;
            _workDistrictLink = null;
            _buildRowsBuilt = false;
            _region = next;
        }
        _selected = 0;
        _scroll = 0;
    }

    private bool ToggleWorkMarket(CampaignWorld world)
    {
        int commodity = -1;
        CityProject? focusWork = null;
        if (_page == Page.Market && _workMarketLink is { } link)
        {
            Turn(Page.Build);
            _workDelivery = (link.Project, link.Commodity);
            focusWork = link.Project;
            if (_filter is not null)
                _filter.Text = world.CityAt(_region)?.Projects.Contains(focusWork) == true ? link.BuildFilter : string.Empty;
        }
        else if (_page == Page.Build && Picked(out int row) && world.CityAt(_region) is { } city)
        {
            if (BuildProjectShown(row) is not { } project || !city.Projects.Contains(project))
                return false;

            int bottleneck = city.Projects.FirstOrDefault() == project ? project.Lacking : -1;
            commodity = NextWorkMarketCommodity(world.CityWorkStockNeeds(city, project), bottleneck);
            if (commodity < 0)
                return false;

            var origin = new WorkMarketLink(project, commodity, _filter?.Text ?? string.Empty);
            Turn(Page.Market);
            _workMarketLink = origin;
            if (_filter is not null)
                _filter.Text = string.Empty;
        }
        else
        {
            return false;
        }

        GameAudio.Play("bookFlip1", -10f, 60);
        Refresh(focusCommodity: commodity, focusWork: focusWork);
        return true;
    }

    private int WorkDeliveryCommodity(City city, CityProject? project, int shortageCommodity)
    {
        if (shortageCommodity < 0 && _workDelivery is { } completed && !city.Projects.Contains(completed.Project)
            && _run!.MarketDeliveryReceipt(_region, completed.Commodity) is not null)
            return completed.Commodity;

        if (project is null)
            return -1;

        if (_workDelivery is { } delivery && delivery.Project == project
            && (_run!.TrackedMarketDelivery(_region, delivery.Commodity) is not null
                || _run.MarketDeliveryReceipt(_region, delivery.Commodity) is not null))
            return delivery.Commodity;

        if (shortageCommodity >= 0)
            _workDelivery = (project, shortageCommodity);

        return shortageCommodity;
    }

    private bool BuildKey(InputEventKey key, CampaignWorld world, City city)
    {
        if (key.Keycode == Key.G && !key.CtrlPressed && !key.AltPressed && !key.MetaPressed)
        {
            NavigateWorkPlanning(world, city, key.ShiftPressed);
            return true;
        }

        if (!Picked(out int row))
        {
            return key.Keycode is Key.X or Key.Enter or Key.KpEnter;
        }

        int kind = row / Stride;
        int index = row % Stride;
        if (key.Keycode == Key.X && kind == RowProject)
        {
            CityProject? project = BuildProjectShown(row);
            if (project is null || !city.Projects.Contains(project))
            {
                Refresh();
                return true;
            }

            OpenWorkCancellation(project);
            return true;
        }

        if (key.Keycode is not (Key.Enter or Key.KpEnter))
        {
            return false;
        }

        if (kind == RowProject)
        {
            Notice(Loc.T("짓고 있는 공사다, X로 멈춘다"));
            return true;
        }

        (CityWorkKind work, int def, int target) = Work(world, city, kind, index);
        string? why = world.WorkObstacle(city, work, def, target);
        if (why is not null)
        {
            Notice(WorkRequirement(world, city, work, def, target, why));
            return true;
        }

        ContentId? id = work switch
        {
            CityWorkKind.District => world.DistrictList[def].Id,
            CityWorkKind.Workshop => world.WorkshopList[def].Id,
            _ => null,
        };
        string success = Loc.F("공사를 시작한다: {0}", WorkName(world, city, work, def, target));
        ShowCityOrder(_run!.CityBuild(_region, work, id, target), success, "handleCoins1", -6f);
        return true;
    }

    private static string BuildAction(CampaignWorld world, City city, int row, bool governs)
    {
        if (!governs || row < 0)
            return string.Empty;

        int kind = row / Stride;
        if (kind == RowProject)
            return Loc.T("X 공사 중단") + PanelChrome.ActionSeparator;

        var (work, definition, target) = Work(world, city, kind, row % Stride);
        if (world.WorkObstacle(city, work, definition, target) is not null)
            return string.Empty;

        return (work == CityWorkKind.Level ? Loc.T("Enter 증축") : Loc.T("Enter 짓기")) + PanelChrome.ActionSeparator;
    }

    private CityProject? BuildProjectShown(int row) => _buildRowsBuilt && (uint)row < (uint)_buildProjects.Count
        ? _buildProjects[row] : null;

    private int CityFundingAmount(CampaignWorld world)
    {
        int player = _run!.PlayerId;
        int hero = CampaignWorld.HeroOf(player);
        int available = hero >= 0 ? world.CharacterById(hero)?.Silver ?? 0
            : (uint)player < world.Factions.Count ? world.Factions[player].Silver : 0;
        return Math.Clamp(available, 0, FundSilver);
    }

    private string GovernanceActions(CampaignWorld world, City city)
    {
        string actions = string.Empty;
        if (city.Remit < 100)
            actions += PanelChrome.ActionSeparator + Loc.T("R 상납 늘리기");
        if (city.Remit > 0)
            actions += PanelChrome.ActionSeparator + Loc.T("Shift+R 상납 줄이기");
        actions += PanelChrome.ActionSeparator + (city.Steward ? Loc.T("S 직접 챙기기") : Loc.T("S 아전에게 맡기기"));
        if (CityFundingAmount(world) is > 0 and var silver)
            actions += PanelChrome.ActionSeparator + Loc.F("F 은 {0} 보내기", silver);
        return actions;
    }

    private bool OfficesKey(InputEventKey key, CampaignWorld world, City city)
    {
        if (!Picked(out int office))
        {
            return false;
        }

        string? obstacle = world.AppointObstacle(city, office, -1);
        if (obstacle is not null && key.Keycode is Key.Enter or Key.KpEnter or Key.P or Key.X)
        {
            Notice(CityText.Obstacle(obstacle));
            return true;
        }

        ContentId id = world.OfficeList[office].Id;
        switch (key.Keycode)
        {
            case Key.Enter or Key.KpEnter:
            {
                ShowCityOrder(_run!.CityAppoint(_region, id, -1, hireClerk: true),
                    Loc.F("{0} 자리에 고을 아전을 들인다", world.OfficeList[office].Names.Local()));
                return true;
            }

            case Key.P:
            {
                Character? next = NextCandidate(world, city, office);
                if (next is null)
                {
                    Notice(Loc.T("지금 임명할 수 있는 조정 인물이 없습니다."));
                    return true;
                }

                ShowCityOrder(_run!.CityAppoint(_region, id, next.Id, hireClerk: false),
                    Loc.F("{0}에게 {1} 자리를 맡긴다", next.Shown(), world.OfficeList[office].Names.Local()));
                return true;
            }

            case Key.X:
                if (city.Offices[office].IsEmpty)
                {
                    return true;
                }

                ShowCityOrder(_run!.CityAppoint(_region, id, -1, hireClerk: false),
                    Loc.F("{0} 자리를 비운다", world.OfficeList[office].Names.Local()));
                return true;
            default:
                return false;
        }
    }

    private (string Actions, string Candidate) OfficeAppointment(CampaignWorld world, City city, int office)
    {
        if (world.AppointObstacle(city, office, -1) is not null)
        {
            return (string.Empty, string.Empty);
        }

        bool empty = city.Offices[office].IsEmpty;
        string actions = empty ? Loc.T("Enter 아전 채용") : Loc.T("Enter 새 아전으로 교체");
        Character? candidate = NextCandidate(world, city, office);
        if (candidate is not null)
        {
            actions += PanelChrome.ActionSeparator + (empty ? Loc.T("P 조정 인물 임명") : Loc.T("P 조정 인물로 교체"));
        }
        if (!empty)
        {
            actions += PanelChrome.ActionSeparator + Loc.T("X 현직 해임");
        }

        string detail = candidate is null ? Loc.T("지금 임명할 수 있는 조정 인물이 없습니다.")
            : Loc.F("임명 후보는 {0}입니다.", candidate.Shown());
        return (actions, detail);
    }

    /// <summary>The next court person after the one in the seat who could take the office, by id.</summary>
    private static Character? NextCandidate(CampaignWorld world, City city, int office)
    {
        int after = city.Offices[office].Person;
        Character? first = null;
        foreach (Character person in world.People)
        {
            if (world.AppointObstacle(city, office, person.Id) is not null)
            {
                continue;
            }

            first ??= person;
            if (person.Id > after)
            {
                return person;
            }
        }

        return first;
    }

    private bool PoliciesKey(InputEventKey key, CampaignWorld world, City city)
    {
        if (!Picked(out int row))
        {
            return false;
        }

        if (row / Stride == RowTax)
        {
            int tax = row % Stride;
            if (key.Keycode is Key.Enter or Key.KpEnter)
            {
                return true;
            }
            if (key.Keycode is not (Key.Left or Key.Right))
            {
                return false;
            }

            TaxDef def = world.TaxList[tax];
            int level = city.TaxLevels[tax] + (key.Keycode == Key.Left ? -1 : 1);
            if ((uint)level >= (uint)def.Levels.Count)
            {
                return true;
            }

            ShowCityOrder(_run!.CityTax(_region, def.Id, level), Loc.F("{0}: {1}단 ({2})", def.Names.Local(), level, Rate(def, level)));
            return true;
        }

        if (key.Keycode is not (Key.Enter or Key.KpEnter))
        {
            return false;
        }

        bool on = !city.Policies[row];
        string? why = on ? world.PolicyObstacle(city, row) : null;
        if (why is not null)
        {
            Notice(CityText.Obstacle(why));
            return true;
        }

        PolicyDef policy = world.PolicyList[row];
        ShowCityOrder(_run!.CityPolicy(_region, policy.Id, on),
            on ? Loc.F("시책을 편다: {0}", policy.Names.Local()) : Loc.F("시책을 거둔다: {0}", policy.Names.Local()), "bookFlip1");
        return true;
    }

    private static string PolicyActions(CampaignWorld world, City city, int row)
    {
        if (row < 0)
        {
            return string.Empty;
        }

        if (row / Stride != RowTax)
        {
            return city.Policies[row] ? Loc.T("Enter 시책 거두기")
                : world.PolicyObstacle(city, row) is null ? Loc.T("Enter 시책 펴기") : string.Empty;
        }

        int tax = row % Stride;
        TaxDef def = world.TaxList[tax];
        int level = city.TaxLevels[tax];
        string lower = level > 0 ? Loc.F("Left 세율 낮추기 ({0})", Rate(def, level - 1)) : string.Empty;
        string raise = level + 1 < def.Levels.Count ? Loc.F("Right 세율 높이기 ({0})", Rate(def, level + 1)) : string.Empty;
        return lower.Length > 0 && raise.Length > 0 ? lower + PanelChrome.ActionSeparator + raise : lower + raise;
    }

    private bool GuildsKey(InputEventKey key, CampaignWorld world, City city)
    {
        if (!Picked(out int def))
        {
            return false;
        }

        GuildAction? action = key.Keycode switch
        {
            Key.Enter or Key.KpEnter => GuildAction.Charter,
            Key.X => GuildAction.Revoke,
            Key.K => GuildAction.Suppress,
            _ => null,
        };
        if (action is null)
        {
            return false;
        }

        if (city.GuildOf(def) is not { } guild)
        {
            Notice(Loc.T("이 고을에는 아직 그 조합이 서지 않았다"));
            return true;
        }

        if (action == (guild.Chartered ? GuildAction.Charter : GuildAction.Revoke))
        {
            return true;
        }

        string name = world.GuildList[def].Names.Local();
        ShowCityOrder(_run!.CityGuild(_region, world.GuildList[def].Id, action.Value), action switch
        {
            GuildAction.Charter => Loc.F("{0}에 특허장을 내린다", name),
            GuildAction.Revoke => Loc.F("{0}의 특허를 거둔다", name),
            _ => Loc.F("해산: {0} (한 해 동안 다시 서지 못한다)", name),
        });
        return true;
    }

    private bool HousesKey(InputEventKey key, CampaignWorld world)
    {
        if (key.Keycode is not (Key.K or Key.L) || !Picked(out int id) || world.MerchantHouseById(id) is not MerchantHouse house || house.Home != _region)
        {
            return false;
        }

        string name = HouseName(house);
        if (key.Keycode == Key.K)
        {
            if (house.Hoarded <= 0)
            {
                Notice(Loc.F("{0}에는 쌓아 둔 곡식이 없다", name));
                return true;
            }

            string success = Loc.F("{0}의 곡식 {1}을 거두어 장에 푼다", name, CityText.MaterialQuantity(house.Hoarded));
            ShowCityOrder(_run!.CityHouse(_region, id, HouseAction.Seize), success, "bookFlip1");
            return true;
        }

        int wait = house.LevyWaitDays(world.Day);
        if (wait > 0)
        {
            Notice(Loc.F("{0}에서는 이번 철에 이미 거두었다 ({1}일 뒤에 다시)", name, wait));
            return true;
        }

        if (house.LevyAmount == 0)
        {
            Notice(Loc.T("이 상단에는 부과할 만한 자본이 없습니다."));
            return true;
        }

        string levy = Loc.F("{0}에 은 {1}을 부과한다", name, CityText.ExactSilver(house.LevyAmount));
        ShowCityOrder(_run!.CityHouse(_region, id, HouseAction.Levy), levy, "handleCoins1", -6f);
        return true;
    }

    private static string HouseName(MerchantHouse house) => Loc.F("{0}씨 상단", house.Shown());

    private static string HouseActions(CampaignWorld world, int region, int row)
    {
        if (world.MerchantHouseById(row) is not { } house || house.Home != region)
        {
            return string.Empty;
        }

        string seize = house.Hoarded > 0 ? Loc.T("K 쌓은 곡식 거두기") : string.Empty;
        string levy = house.LevyWaitDays(world.Day) == 0 && house.LevyAmount > 0 ? Loc.T("L 부과금 걷기") : string.Empty;
        return seize.Length > 0 && levy.Length > 0 ? seize + PanelChrome.ActionSeparator + levy : seize + levy;
    }

    private static string GuildActions(City city, int row)
    {
        if (row < 0 || city.GuildOf(row) is not { } guild)
        {
            return string.Empty;
        }

        return (guild.Chartered ? Loc.T("X 특허 거두기") : Loc.T("Enter 특허 내주기"))
            + PanelChrome.ActionSeparator + Loc.T("K 조합 해산");
    }

    // ---------------------------------------------------------------- rows

    /// <summary>Rebuilds the page from the world; cheap enough to run every frame while open.</summary>
    public void Refresh() => Refresh(focusCommodity: -1);

    private void Refresh(int focusCommodity, CityProject? focusWork = null)
    {
        if (!Visible || _run is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        int previousCommodity = focusCommodity >= 0 ? focusCommodity
            : _marketRowsBuilt && _selected < _rows.Count ? _rows[_selected] : -1;
        int? previousBuildRow = _buildRowsBuilt && Picked(out int buildRow) ? buildRow : null;
        CityProject? previousProject = previousBuildRow is int previous ? BuildProjectShown(previous) : null;
        _marketRowsBuilt = false;
        _buildRowsBuilt = false;
        _rows.Clear();
        _text.Clear();
        _tint.Clear();
        if (world.CityAt(_region) is not City city)
        {
            SetMarketDelivery(world, -1);
            SetMarketFoodTrade(world, -1);
            SetFestivalContest(world, -1);
            PaintCityHeader(Loc.T("고을이 없다"), string.Empty);
            _detail!.Text = Loc.T("지도에서 고을 위에 마우스를 두고 Shift+N을 누르거나, ,/. 로 다스리는 고을을 고른다.");
            SetCityActions(string.Empty);
            Lay();
            return;
        }

        bool governs = world.MayGovern(_run.PlayerId, _region);
        string facts = Loc.F("{0}, {1}명, 곳간 은 {2}", CityText.TierName(world, city.Tier), city.Population.ToString("N0"), CityText.ExactSilver(city.Coffer));
        bool localMarket = _page == Page.Market && _run.Hero is { } trader && _run.StationaryTownOf(trader) == _region;
        if (!governs && !localMarket)
        {
            facts += Loc.T(", 보기만");
        }

        switch (_page)
        {
            case Page.Overview:
                CollectClasses(world, city);
                break;
            case Page.Market:
                CollectMarket(world, city);
                if (_marketFoodOnly)
                {
                    facts = Loc.T("식량 품목") + "   " + facts;
                }
                _marketRowsBuilt = true;
                int previousIndex = previousCommodity >= 0 ? _rows.IndexOf(previousCommodity) : -1;
                if (previousIndex >= 0)
                {
                    _selected = previousIndex;
                }
                break;
            case Page.Build:
                CollectBuild(world, city);
                if (focusWork is not null)
                {
                    int index = city.Projects.IndexOf(focusWork);
                    int wanted = RowProject * Stride + index;
                    _selected = index >= 0 ? _rows.IndexOf(wanted) : -1;
                    if (index >= 0 && _selected < 0 && _filter!.Text.Length > 0)
                    {
                        _filter.Text = string.Empty;
                        _rows.Clear();
                        _text.Clear();
                        _tint.Clear();
                        CollectBuild(world, city);
                        _selected = _rows.IndexOf(wanted);
                    }
                }
                _buildProjects.Clear();
                _buildProjects.AddRange(city.Projects);
                _buildRowsBuilt = true;
                if (focusWork is null && previousBuildRow is int former)
                {
                    int current = previousProject is null ? former : city.Projects.IndexOf(previousProject);
                    _selected = current >= 0 ? _rows.IndexOf(current) : -1;
                    if (_selected < 0)
                    {
                        CloseQuickMenu();
                    }
                }
                facts += Loc.F(", 구역 {0}/{1}", world.DistrictCount(city), world.TierDistricts(city.Tier));
                break;
            case Page.Offices:
                CollectOffices(world, city);
                break;
            case Page.Policies:
                CollectPolicies(world, city);
                break;
            case Page.Roads:
                CollectRoads(world, city);
                break;
            case Page.Houses:
                CollectHouses(world, city);
                facts += Loc.F(", 상단 {0}/{1}", _rows.Count, CampaignWorld.HousesPerTown);
                break;
            default:
                CollectGuilds(world, city);
                break;
        }

        MarketFoodStatus? market = _page == Page.Market ? world.MarketFoodAt(_region) : null;
        PaintCityHeader(_run.RegionName(_region), facts, market);
        SetFestivalContest(world, _page == Page.Overview ? world.Regions[_region].Owner : -1);
        _selected = Math.Clamp(_selected, _page == Page.Build ? -1 : 0, Math.Max(0, _rows.Count - 1));
        if (_selected >= 0 && _selected < _scroll)
        {
            _scroll = _selected;
        }
        else if (_selected >= _scroll + PageVisibleRows)
        {
            _scroll = _selected - PageVisibleRows + 1;
        }

        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _rows.Count - PageVisibleRows));
        int row = Picked(out int selectedRow) ? selectedRow : -1;
        if (_gateDraft is { } draft && (_page != Page.Roads || draft.Way != row || !governs
            || !CanSetGate(world, row, 0) || draft.Current != CurrentGateRate(world, world.Ways[row])))
        {
            _gateDraft = null;
        }

        CityProject? firstWork = city.Projects.FirstOrDefault();
        CityProject? selectedWork = _page == Page.Build ? BuildProjectShown(row)
            : _page == Page.Market ? _workMarketLink?.Project : null;
        bool queuedWork = selectedWork is not null && selectedWork != firstWork;
        IReadOnlyList<CityWorkStockNeed> materialNeeds = selectedWork is not null ? world.CityWorkStockNeeds(city, selectedWork) : [];
        int bottleneck = selectedWork is not null && selectedWork == firstWork ? selectedWork.Lacking : -1;
        int shortageCommodity = _page == Page.Build ? NextWorkMarketCommodity(materialNeeds, bottleneck) : -1;
        bool marketWorkMaterial = _page == Page.Market && materialNeeds.Any(need => need.Commodity == row);
        if (marketWorkMaterial && _workMarketLink is { } link && link.Commodity != row)
            _workMarketLink = link with { Commodity = row };

        int deliveryCommodity = _page switch
        {
            Page.Market => row,
            Page.Build => WorkDeliveryCommodity(city, selectedWork, shortageCommodity),
            _ => -1,
        };
        CityWorkStockNeed match = materialNeeds.FirstOrDefault(need => need.Commodity == deliveryCommodity);
        CityWorkStockNeed? workNeed = match.RequiredPerDay > 0 ? match : null;
        SetMarketDelivery(world, deliveryCommodity, workNeed);
        SetMarketFoodTrade(world, _page == Page.Market ? row : -1);
        _detail!.Text = _page switch
        {
            Page.Overview => Ledger(world, city),
            Page.Roads => RoadDetail(world, row, governs),
            Page.Build when _selected < 0 => Loc.T("장부에서 살펴볼 공사나 건물을 골라 주세요."),
            Page.Houses when row < 0 && _filter!.Text.Length == 0 => Loc.T("상단은 상인이 많고 장사가 되는 고을에 스스로 선다"),
            _ => row < 0 ? string.Empty : Detail(world, city, row),
        };
        if (!queuedWork && workNeed is { } need)
        {
            _detail.Text = Loc.F("{0} 공사 자재, 하루에 {1} 필요, 재고 {2}, 부족 {3}", world.CommodityList[deliveryCommodity].Names.Local(),
                CityText.MaterialQuantity(need.RequiredPerDay), CityText.MaterialQuantity(need.OnHand),
                CityText.MaterialQuantity(need.Shortage)) + "\n" + _detail.Text;
        }
        else if (queuedWork && _page == Page.Build)
        {
            _detail.Text = QueuedWorkMaterialDetail(world, materialNeeds) + _detail.Text;
        }
        else if (marketWorkMaterial && queuedWork && workNeed is { } queuedNeed)
        {
            _detail.Text = QueuedWorkMaterialDetail(world, [queuedNeed]) + _detail.Text;
        }
        if (market is { BlockedRoads: > 0 } supply)
        {
            string destinations = string.Join(", ", world.TradeRoutes
                .Where(route => !route.BySea && (route.A == _region || route.B == _region)
                    && world.TradeWarClosureBetween(route.A, route.B) != WartimeTradeClosure.None)
                .Take(3)
                .Select(route => _run.RegionName(route.A == _region ? route.B : route.A)));
            if (supply.BlockedRoads > 3)
            {
                destinations = Loc.F("{0} 외 {1}곳", destinations, supply.BlockedRoads - 3);
            }
            _detail.Text = Loc.F("교역 중단 지역 {0}", destinations) + "\n" + _detail.Text;
        }
        if (_foodAid is { } foodAid)
        {
            _detail.Text = FrontierFoodAidLine(foodAid) + "\n" + _detail.Text;
        }
        else if (_foodPurchase is { } purchase)
        {
            string storage = world.SpoilsInSatchel(purchase.Commodity) ? ", " + Loc.T("길에서 상할 수 있다") : string.Empty;
            _detail.Text = MarketFoodPurchaseLine(purchase) + storage + "\n" + _detail.Text;
        }

        var office = _page == Page.Offices && governs ? OfficeAppointment(world, city, row) : (Actions: string.Empty, Candidate: string.Empty);
        if (office.Candidate.Length > 0)
        {
            _detail.Text = office.Candidate + "\n" + _detail.Text;
        }
        _detail.TooltipText = _delivery!.Visible ? _detail.Text : string.Empty;

        string common = governs ? GovernanceActions(world, city) : string.Empty;
        string footer = (_page switch
        {
            Page.Overview => Loc.T("계층마다 바라는 재화가 채워지면 민심이 오르고, 집이 넉넉하면 사람이 늘며, 넘치면 윗 계층으로 오른다"),
            Page.Market => (_workMarketLink is null ? string.Empty : Loc.T("M 건설 장부로") + PanelChrome.ActionSeparator)
                + (NextWorkMarketCommodity(materialNeeds, bottleneck, row) >= 0 ? Loc.T("Shift+M 다음 부족 자재") + PanelChrome.ActionSeparator : string.Empty)
                + MarketFoodActions()
                + Loc.T("값은 쌓인 양과 바라는 양으로 정해지고, 상인이 싼 고을에서 비싼 고을로 실어 나른다"),
            Page.Build => (shortageCommodity < 0 ? string.Empty : (queuedWork ? Loc.T("M 대기 공사 자재 시세") : Loc.T("M 부족 자재 시세"))
                + PanelChrome.ActionSeparator)
                + WorkPlanningActions(world, city, row) + BuildAction(world, city, row, governs)
                + Loc.T("구역은 고을이 커질수록 늘고, 공방은 구역 안 자리에 선다"),
            Page.Offices => office.Actions,
            Page.Policies => governs ? PolicyActions(world, city, row) : string.Empty,
            Page.Houses => governs ? HouseActions(world, _region, row) : string.Empty,
            Page.Roads => governs ? RoadActions(world, row) : string.Empty,
            Page.Guilds => governs ? GuildActions(city, row) : string.Empty,
            _ => string.Empty,
        }) + common;
        Lay();
        SetCityActions(footer);
        PaintTabs();
    }

    private void SetCityActions(string footer)
    {
        _footer!.Text = footer;
        if (footer == _actionsFor)
            return;

        _actionsFor = footer;
        PanelChrome.FillActions(_actions!, footer, (key, shift) =>
        {
            if (_page == Page.Market && _foodPurchase is not null && key is Key.Enter or Key.B)
            {
                OpenMarketPurchase(fill: shift);
                return;
            }

            if ((key == Key.G && _page == Page.Build) || key == Key.M)
                _filter?.ReleaseFocus();
            HotkeyButtons.Send(key, shift);
        }, "Tab", "Esc");
    }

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

    private static Color Mood(int approval) => approval >= 60 ? UiPalette.Jade : approval >= 35 ? UiPalette.Cream : UiPalette.Vermilion;

    private void CollectClasses(CampaignWorld world, City city)
    {
        foreach (int k in Enumerable.Range(0, world.ClassList.Count).OrderByDescending(k => world.ClassList[k].Rank).ThenBy(k => k))
        {
            ClassDef def = world.ClassList[k];
            string rises = def.RisesTo is { } up && world.ClassIndexOf(up) is int u && u >= 0 ? world.ClassList[u].Names.Local() : "-";
            Row(k, Mood(city.Approval[k]), def.Names.Local(), city.People[k].ToString("N0"), city.Housing[k].ToString("N0"), city.Approval[k].ToString(),
                CityText.Percent(city.Basic[k]), CityText.Percent(city.Comfort[k]), CityText.Percent(city.Luxury[k]), def.Idle ? Loc.T("놀고먹음") : def.Trades ? Loc.T("장사") : Loc.T("일함"), rises);
        }
    }

    private void SetMarketDelivery(CampaignWorld world, int commodity, CityWorkStockNeed? work = null)
    {
        CampaignRun run = _run!;
        _deliveryCommodity = commodity;
        var wait = run.MarketDeliveryWaitAt(_region);
        int? tracked = run.TrackedMarketDelivery(_region, commodity);
        Passer? next = tracked is int id ? world.PasserById(id) : null;
        if (commodity >= 0 && tracked is null)
        {
            foreach (Passer passer in world.Passers)
            {
                if (passer.To == _region && passer.Goods == commodity && passer.Units > 0 && passer.Start <= world.Tick &&
                    (next is null || passer.Arrive < next.Arrive))
                {
                    next = passer;
                }
            }
        }

        _deliveryPasser = next;
        var receipt = run.MarketDeliveryReceiptAt(_region);
        string viewed = next is { } shipment ? MarketDeliveryEstimate(world, run, shipment, work) : string.Empty;
        if (receipt is { } received && received.Commodity == commodity)
            viewed = run.MarketDeliveryReceiptLine(received.Commodity, received.Units);
        else if (viewed.Length == 0 && work is { Shortage: > 0 })
            viewed = Loc.F("{0} 입고 예정 없음", world.CommodityList[commodity].Names.Local());

        string status = string.Empty;
        if (wait is { } waiting && (waiting.Commodity != commodity || next is null))
        {
            string goods = world.CommodityList[waiting.Commodity].Names.Local();
            status = world.PasserById(waiting.Passer) is { } watched
                ? Loc.F("{0} 입고 대기 중, 약 {1}시간", goods, MarketDeliveryHours(world, watched))
                : Loc.F("{0} 입고를 기다리는 중", goods);
        }
        else if (receipt is { } previous && previous.Commodity != commodity)
            status = run.MarketDeliveryReceiptLine(previous.Commodity, previous.Units);

        bool waitButton = wait is not null || (next is not null && run.CanWaitAtSettlement(_region)
            && (_page != Page.Build || work is { Shortage: > 0 }));
        DrawMarketDelivery(viewed, status, waitButton, wait is not null);
    }

    private void DrawMarketDelivery(string viewed, string status, bool waitButton, bool waiting)
    {
        if (viewed.Length == 0 && status.Length > 0)
            (viewed, status) = (status, string.Empty);
        bool show = viewed.Length > 0;
        bool twoLines = status.Length > 0;
        _delivery!.Visible = show;
        _waitDelivery!.Visible = waitButton;
        _waitDelivery.Text = waiting ? Loc.T("대기 취소") : Loc.T("입고 기다리기");
        float rowHeight = DeliveryHeight - 2;
        float labelWidth = PanelWidth - 28;
        float buttonWidth = 0;
        if (waitButton)
        {
            Vector2 buttonSize = _waitDelivery.GetCombinedMinimumSize().Max(new Vector2(81f, 15f));
            _waitDelivery.Size = buttonSize;
            rowHeight = Math.Max(rowHeight, buttonSize.Y + 4);
            _waitDelivery.Position = new Vector2(PanelWidth - 24 - buttonSize.X, (rowHeight - buttonSize.Y) / 2
                + (twoLines && waiting ? rowHeight : 0));
            buttonWidth = buttonSize.X + 6;
        }
        float stripHeight = twoLines ? rowHeight * 2 : rowHeight;
        _delivery.Size = new Vector2(PanelWidth - 20, stripHeight);
        _deliveryLabel!.Position = new Vector2(4, (rowHeight - 12) / 2);
        _deliveryLabel.Size = new Vector2(labelWidth - (twoLines && waiting ? 0 : buttonWidth), 12);
        _deliveryLabel.Text = viewed;
        _deliveryStatus!.Visible = twoLines;
        _deliveryStatus.Position = _deliveryLabel.Position + new Vector2(0, rowHeight);
        _deliveryStatus.Size = new Vector2(labelWidth - (waiting ? buttonWidth : 0), 12);
        _deliveryStatus.Text = status;
        _delivery.TooltipText = twoLines ? viewed + "\n" + status : viewed;
        int extra = show ? (int)MathF.Ceiling(stripHeight + 3) : 0;
        _detail!.Position = new Vector2(12, DetailTop + extra);
        float lineHeight = _detail.GetThemeFont("font").GetHeight(_detail.GetThemeFontSize("font_size"))
            + _detail.GetThemeConstant("line_spacing");
        _detail.MaxLinesVisible = show ? Math.Max(1, (int)((DetailHeight - extra) / lineHeight)) : -1;
        _detail.Size = new Vector2(PanelWidth - 24, DetailHeight - extra);
        _detail.MouseFilter = show ? MouseFilterEnum.Pass : MouseFilterEnum.Ignore;
    }

    private static string MarketDeliveryEstimate(CampaignWorld world, CampaignRun run, Passer shipment, CityWorkStockNeed? work)
    {
        string goods = world.CommodityList[shipment.Goods].Names.Local();
        string where = world.OnTheRoad(shipment) ? Loc.F("{0}에서 오는 중", run.RegionName(shipment.From))
            : Loc.T("도착, 장부 처리 대기");
        string estimate = Loc.F("다음 입고, {0} {1}짐, {2}, 약 {3}시간", goods, shipment.Units, where, MarketDeliveryHours(world, shipment));
        if (work is { Shortage: > 0 } need)
        {
            long remaining = need.ShortageAfter(shipment.Units * 1000L);
            estimate += ", " + (remaining > 0
                ? Loc.F("입고 뒤에도 {0} 부족 예상", CityText.MaterialQuantity(remaining))
                : Loc.T("입고 후 하루치 확보 예상"));
        }
        return estimate;
    }

    private static int MarketDeliveryHours(CampaignWorld world, Passer shipment) =>
        Math.Max(0, (CampaignWorld.RoadPostingTick(shipment) - world.Tick + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour);

    private void ActOnMarketDelivery()
    {
        if (_run is not { } run)
        {
            return;
        }
        if (run.MarketDeliveryWaitAt(_region) is not null)
        {
            run.CancelMarketDeliveryWait(_region);
        }
        else if (_deliveryPasser is { } passer)
        {
            run.WaitForMarketDelivery(_region, _deliveryCommodity, passer.Id);
        }
        Refresh();
    }

    private void CollectMarket(CampaignWorld world, City city)
    {
        // Dearest first, so what the town lacks is on top.
        IEnumerable<int> goods = Enumerable.Range(0, world.CommodityList.Count);
        if (_marketFoodOnly)
        {
            goods = goods.Where(c => world.CommodityList[c].Kind is CommodityKind.Staple or CommodityKind.Food);
        }
        IEnumerable<int> order = goods.OrderByDescending(c => city.Desired[c] > 0 ? city.Price[c] : -1).ThenBy(c => c);
        foreach (int c in order)
        {
            CommodityDef def = world.CommodityList[c];
            int index = city.Price[c];
            Color tint = index >= 160 ? UiPalette.Vermilion : index <= 60 ? UiPalette.Sky : UiPalette.Cream;
            long moved = city.Moved[c];
            Row(c, tint, (city.Premium[c] > 0 ? "★ " : string.Empty) + def.Names.Local(), CityText.KindName(def.Kind), CityText.Units(city.Stock[c]), CityText.Units(city.Desired[c]), world.PriceOf(city, c).ToString(),
                index + "%", CityText.Units(city.Made[c]), CityText.Units(city.Used[c]), (moved > 0 ? "+" : string.Empty) + CityText.Units(moved), def.Price.ToString());
        }
    }

    private void CollectBuild(CampaignWorld world, City city)
    {
        for (int i = 0; i < city.Projects.Count; i++)
        {
            CityProject work = city.Projects[i];
            string name = work.Kind == CityWorkKind.District ? world.DistrictList[work.Def].Names.Local() : world.WorkshopList[work.Def].Names.Local();
            if (work.Kind == CityWorkKind.Level)
            {
                name += Loc.T(" 늘리기");
            }

            string stage = i > 0 ? Loc.T("기다림") : CityText.Stage(work);
            string slow = i > 0 || work.Lacking == -1 ? string.Empty : work.Lacking == -2 ? Loc.T("일손 모자람") : Loc.F("{0} 모자람", world.CommodityList[work.Lacking].Names.Local());
            Row(RowProject * Stride + i, slow.Length > 0 ? UiPalette.Vermilion : UiPalette.Gold, "▶ " + name, stage, work.Paid.ToString(), work.DaysLeft.ToString(), CityText.Materials(world, city, work), slow.Length > 0 ? slow : Loc.F("{0}일 남음", work.DaysLeft));
        }

        for (int d = 0; d < world.DistrictList.Count; d++)
        {
            DistrictDef def = world.DistrictList[d];
            if (!world.DistrictFits(_region, d))
            {
                continue;
            }

            int have = city.Districts.Count(x => x.Def == d);
            string? why = world.WorkObstacle(city, CityWorkKind.District, d, -1);
            string housing = string.Join(" ", def.Housing.Select(h => world.ClassIndexOf(h.Class) is int k && k >= 0 ? world.ClassList[k].Names.Local() + " " + h.People : string.Empty));
            Row(RowDistrict * Stride + d, why is null ? UiPalette.Cream : UiPalette.Muted, "□ " + def.Names.Local() + (have > 0 ? " ×" + have : string.Empty), Loc.T("구역"),
                world.WorkCost(city, CityWorkKind.District, d, 1).ToString(), world.WorkDays(CityWorkKind.District, d, 1).ToString(), housing.Length > 0 ? Loc.T("집: ") + housing : Loc.F("공방 자리 {0}", def.Slots), why is null ? Loc.T("지을 수 있다") : CityText.Obstacle(why));
        }

        for (int w = 0; w < world.WorkshopList.Count; w++)
        {
            WorkshopDef def = world.WorkshopList[w];
            if (!WorkshopListed(world, city, w))
            {
                continue;
            }

            (CityWorkKind work, int d, int target) = Work(world, city, RowWorkshopDef, w);
            string? why = world.WorkObstacle(city, work, d, target);
            string state = why == CityObstacle.Place && target < 0 ? WorkshopDistrictNeed(world, city, w).Status
                : why is null ? Loc.T("새로 짓기") : CityText.Obstacle(why);
            int levels = city.LevelsOf(w);
            Row(RowWorkshopDef * Stride + w, why is null ? UiPalette.Cream : UiPalette.Muted, "◇ " + def.Names.Local() + (levels > 0 ? Loc.F(" {0}단", levels) : string.Empty),
                world.DistrictIndexOf(def.District) is int di && di >= 0 ? world.DistrictList[di].Names.Local() : "-", world.WorkCost(city, CityWorkKind.Workshop, w, 1).ToString(), world.WorkDays(CityWorkKind.Workshop, w, 1).ToString(),
                CityText.Amounts(world, def.Outputs), state);
        }

        for (int i = 0; i < city.Workshops.Count; i++)
        {
            CityWorkshop shop = city.Workshops[i];
            WorkshopDef def = world.WorkshopList[shop.Def];
            int next = world.NextLevel(city, i);
            string? why = world.WorkObstacle(city, CityWorkKind.Level, -1, i);
            Row(RowWorkshop * Stride + i, why is null ? UiPalette.Jade : UiPalette.Muted, "■ " + def.Names.Local() + Loc.F(" {0}단", shop.Level), Loc.T("늘리기"),
                world.WorkCost(city, CityWorkKind.Level, shop.Def, next).ToString(), world.WorkDays(CityWorkKind.Level, shop.Def, next).ToString(),
                Loc.F("돌아감 {0}/{1}", shop.Running, shop.Level), why is null ? Loc.F("{0}단으로", next) : CityText.Obstacle(why));
        }
    }

    /// <summary>The work a build-page row stands for: kind, definition and target.</summary>
    private static (CityWorkKind Kind, int Def, int Target) Work(CampaignWorld world, City city, int kind, int index)
    {
        switch (kind)
        {
            case RowDistrict:
                return (CityWorkKind.District, index, -1);
            case RowWorkshopDef:
            {
                int district = world.DistrictIndexOf(world.WorkshopList[index].District);
                return (CityWorkKind.Workshop, index, district >= 0 ? world.FreeDistrict(city, district) : -1);
            }

            case RowWorkshop:
                return (CityWorkKind.Level, -1, index);
            default:
                return (city.Projects[index].Kind, city.Projects[index].Def, city.Projects[index].Target);
        }
    }

    private static string WorkName(CampaignWorld world, City city, CityWorkKind kind, int def, int target) => kind switch
    {
        CityWorkKind.District => world.DistrictList[def].Names.Local(),
        CityWorkKind.Workshop => world.WorkshopList[def].Names.Local(),
        _ => world.WorkshopList[city.Workshops[target].Def].Names.Local() + Loc.T(" 늘리기"),
    };

    private void CollectOffices(CampaignWorld world, City city)
    {
        for (int o = 0; o < world.OfficeList.Count; o++)
        {
            OfficeDef def = world.OfficeList[o];
            CityOfficial seat = city.Offices[o];
            bool open = def.Tier <= city.Tier;
            Color tint = !open ? UiPalette.Muted : seat.Person >= 0 ? UiPalette.Gold : seat.IsEmpty ? UiPalette.Vermilion : UiPalette.Cream;
            string state = !open ? CityText.Obstacle(CityObstacle.Tier) : seat.Person >= 0 ? Loc.T("조정 사람") : seat.IsEmpty ? Loc.T("비어 있음") : Loc.F("아전, 청렴 {0}", seat.Honesty);
            Row(o, tint, def.Names.Local(), CityText.Holder(world, city, o), open && !seat.IsEmpty ? world.OfficialAbility(city, o).ToString() : "-", def.Salary.ToString(), CityText.Effects(world, def.Effects), state);
        }
    }

    private void CollectPolicies(CampaignWorld world, City city)
    {
        for (int p = 0; p < world.PolicyList.Count; p++)
        {
            PolicyDef def = world.PolicyList[p];
            bool on = city.Policies[p];
            string? why = on ? null : world.PolicyObstacle(city, p);
            Row(p, on ? UiPalette.Jade : why is null ? UiPalette.Cream : UiPalette.Muted, (on ? "● " : "○ ") + def.Names.Local(), CityText.GroupName(def.Group), def.Upkeep.ToString(), CityText.Effects(world, def.Effects),
                p == city.EmergencyFoodPolicy ? Loc.T("곡물난 대응 중") : on ? Loc.T("펴는 중")
                    : why is null ? Loc.T("펼 수 있다") : CityText.Obstacle(why));
        }

        for (int t = 0; t < world.TaxList.Count; t++)
        {
            TaxDef def = world.TaxList[t];
            int level = city.TaxLevels[t];
            Row(RowTax * Stride + t, level == 0 ? UiPalette.Muted : UiPalette.Gold, "◆ " + def.Names.Local(), CityText.BaseName(def.Base), "-",
                Loc.F("{0}단 / {1}, 세율 {2}, 민심 {3}", level, def.Levels.Count - 1, Rate(def, level), def.Levels[level].Approval),
                level == 0 ? Loc.T("최저 단계") : level == def.Levels.Count - 1 ? Loc.T("최고 단계") : string.Empty);
        }
    }

    private static string Rate(TaxDef def, int level) => def.Base == TaxBase.Head ? Loc.F("1천 명당 {0}푼", def.Levels[level].Rate) : (def.Levels[level].Rate / 10.0) + "%";

    private void CollectGuilds(CampaignWorld world, City city)
    {
        for (int g = 0; g < world.GuildList.Count; g++)
        {
            GuildDef def = world.GuildList[g];
            CityGuild? guild = city.GuildOf(g);
            string cls = world.ClassIndexOf(def.Class) is int k && k >= 0 ? world.ClassList[k].Names.Local() : "-";
            bool banned = city.GuildBanUntil[g] > world.Day;
            string state = guild is null ? banned ? Loc.F("해산됨, {0}일 뒤까지", city.GuildBanUntil[g] - world.Day) : Loc.F("{0}명, 공방 {1}단이면 선다", def.People, def.Levels)
                : guild.Chartered ? Loc.T("특허 조합") : Loc.T("서 있음");
            Color tint = guild is null ? UiPalette.Muted : guild.Chartered ? UiPalette.Gold : UiPalette.Cream;
            Row(g, tint, def.Names.Local(), cls, guild?.Influence.ToString() ?? "-", CityText.Effects(world, guild is { Chartered: true } ? def.Effects.Concat(def.Charter).ToList() : def.Effects), state);
        }
    }

    private void CollectHouses(CampaignWorld world, City city)
    {
        foreach (MerchantHouse house in world.HousesAt(_region))
        {
            bool hoards = house.Hoarded > 0;
            Color tint = hoards ? UiPalette.Vermilion : house.LastProfit > 0 ? UiPalette.Jade : UiPalette.Cream;
            string state = hoards ? Loc.T("곡식을 쌓아 두는 중") : house.Capital < 0 ? Loc.T("빚에 몰림") : Loc.F("{0}일째", world.Day - house.FoundedDay);
            Row(house.Id, tint, HouseName(house), CityText.Silver(house.Capital), house.Carts.ToString(), CityText.Silver(house.LastProfit), CityText.Silver(house.Earned),
                hoards ? CityText.Units(house.Hoarded) : "-", state);
        }
    }

    /// <summary>The famous makes the town holds now, by name.</summary>
    private static string Specialties(CampaignWorld world, City city) =>
        string.Join(", ", Enumerable.Range(0, world.SpecialtyList.Count).Where(s => city.Famed[s]).Select(s => world.SpecialtyList[s].Names.Local()));

    // ---------------------------------------------------------------- detail

    private string Ledger(CampaignWorld world, City city)
    {
        long next = world.TierPopulation(city.Tier + 1);
        string tier = Loc.F("다음 등급 {0}: {1}명", CityText.TierName(world, city.Tier + 1), next.ToString("N0"));
        string money = Loc.F("하루 세수 은 {0}, 유지비 {1}, 새어 나간 돈 {2}, 나라에 올린 은 {3} ({4}%)", CityText.Silver(city.LastTaxes), CityText.Silver(city.LastUpkeep), CityText.Silver(city.LastSkimmed), city.LastRemitted, city.Remit);
        string trade = Loc.F("교역 은 {0}, 길 위 짐 {1}, 질서 {2}{3}, 민심 {4}", CityText.Silver(city.TradeValue), city.TradeCapacity, city.OrderBonus >= 0 ? "+" : string.Empty, city.OrderBonus, city.AverageApproval);
        int beaten = world.TradeRoutes.Count(r => !r.BySea && (r.A == city.Region || r.B == city.Region) && world.WayTradePercent(r) > 100);
        int wild = world.TradeRoutes.Count(r => !r.BySea && (r.A == city.Region || r.B == city.Region) && world.WayTradePercent(r) < 100);
        if (beaten + wild > 0)
        {
            trade += ", " + Loc.F("다져진 장삿길 {0}, 거친 장삿길 {1}", beaten, wild);
        }

        int[] incomingRates = world.TradeRoutes.Select(route =>
        {
            int supplier = route.A == city.Region ? route.B : route.B == city.Region ? route.A : -1;
            int way = supplier >= 0 && !route.BySea ? world.WayBetween(supplier, city.Region) : -1;
            return way >= 0 && world.RouteOpen(route) && world.Regions[supplier].Owner != world.Ways[way].TollBy
                ? world.CargoTollPermille(world.Ways[way]) : 0;
        }).Where(rate => rate > 0).ToArray();
        if (incomingRates.Length > 0)
        {
            trade += Loc.F(", 과세 수입로 {0}, 화물세 최대 {1:0.#}%", incomingRates.Length, incomingRates.Max() / 10.0);
        }

        string steward = city.Steward ? Loc.T("아전이 고을 일을 맡아 비면 사람을 들이고 모자란 것을 짓는다.") : Loc.T("고을 일을 직접 챙긴다.");
        string owing = city.Owing > 0 ? Loc.F(" 밀린 녹봉 은 {0}.", CityText.Silver(city.Owing)) : string.Empty;
        string harvest = Loc.F("올해 거둠 {0} ({1}%), 매점 {2}%", CityText.HarvestName(city.Harvest), city.Harvest, world.SpeculationOf(city));
        string famed = Specialties(world, city);
        if (famed.Length > 0)
        {
            harvest += ", " + Loc.F("명품: {0}", famed);
        }

        if (city.Shock >= 0 && city.ShockUntil > world.Day)
        {
            string shock = world.ShockList[city.Shock].Names.Local();
            harvest += ", " + (city.ShockEcho
                ? Loc.F("이웃 고을 소문: {0} ({1}일 남음)", shock, city.ShockUntil - world.Day)
                : Loc.F("장터 파동: {0} ({1}일 남음)", shock, city.ShockUntil - world.Day));
        }

        if (city.Garrison > 0)
        {
            harvest += ", " + Loc.F("주둔 군사 {0}명, 군수 {1}%, 조정이 치른 은 {2}", city.Garrison.ToString("N0"), city.Provisioned / 10, city.LastArmyPaid);
        }

        return tier + "\n" + money + "\n" + trade + "\n" + harvest + "\n" + Mood(world, city) + "\n" + steward + owing;
    }

    /// <summary>What the season and the war do to the market now: goods sought or shunned, and whether the gates are shut.</summary>
    private static string Mood(CampaignWorld world, City city)
    {
        var parts = new List<string>();
        if (world.CurrentSeason is { } season)
        {
            var dearer = new List<string>();
            var cheaper = new List<string>();
            for (int c = 0; c < world.CommodityList.Count; c++)
            {
                if (world.CommodityList[c].Seasons.TryGetValue(season.Id, out int percent) && percent != 0)
                {
                    (percent > 0 ? dearer : cheaper).Add(world.CommodityList[c].Names.Local());
                }
            }

            string line = Loc.F("계절: {0}", season.Names.Local());
            if (dearer.Count > 0)
            {
                line += ", " + Loc.F("많이 찾는 것 {0}", string.Join(", ", dearer));
            }

            if (cheaper.Count > 0)
            {
                line += ", " + Loc.F("안 팔리는 것 {0}", string.Join(", ", cheaper));
            }

            parts.Add(line);
        }

        if (city.Peril >= 2)
        {
            parts.Add(Loc.T("적군이 고을 땅에 들어 성문을 닫았다: 길이 끊기고 사람들이 곡식과 병장기를 사재기한다"));
        }
        else if (city.Peril == 1)
        {
            parts.Add(Loc.T("이웃 고을에 적군이 있어 곡식과 병장기 값이 오른다"));
        }

        if (city.Hard > 0)
        {
            parts.Add(Loc.F("흉한 때라 {0}을 찾는다", Sought(world, def => def.Hard)));
        }

        if (city.Holy > 0)
        {
            string sought = Sought(world, def => def.Holy);
            parts.Add(city.Holy >= 2 ? Loc.F("순례객이 몰려 {0}이 잘 팔린다", sought) : Loc.F("성지라 {0}이 잘 팔린다", sought));
        }

        return string.Join(", ", parts);
    }

    /// <summary>The goods a want lifts, by name, the most sought first (at most four).</summary>
    private static string Sought(CampaignWorld world, Func<CommodityDef, int> want)
    {
        var names = world.CommodityList.Where(def => want(def) > 0).OrderByDescending(want).Take(4).Select(def => def.Names.Local());
        return string.Join(", ", names);
    }

    private string Detail(CampaignWorld world, City city, int row)
    {
        switch (_page)
        {
            case Page.Market:
            {
                CommodityDef def = world.CommodityList[row];
                string spoil = def.Spoil > 0 ? Loc.F(", 날마다 {0}‰ 상한다", def.Spoil) : string.Empty;
                return (def.Description?.Local() ?? def.Names.Local()) + "\n" + Loc.F("{0}, 등급 {1}부터, 평소 값 {2}푼{3}", CityText.KindName(def.Kind), def.Tier, def.Price, spoil)
                    + "\n" + Loc.F("쌓인 양은 바라는 양의 {0}일치를 넘기면 값이 내리고, 모자라면 오른다 (평소 값의 25%~400%).", CampaignWorld.CoverDays)
                    + (def.Army > 0 ? "\n" + Loc.F("군사 1천 명이 하루 {0}씩 산다.", def.Army) : string.Empty)
                    + (city.Premium[row] > 0 ? "\n" + Loc.F("★ 이 고을의 명품이라 밖에서 {0}% 더 비싸게 팔린다.", city.Premium[row]) : string.Empty);
            }

            case Page.Build:
            {
                int kind = row / Stride;
                int index = row % Stride;
                string plan = WorkPlan(world, city, row);
                if (kind == RowDistrict)
                {
                    DistrictDef d = world.DistrictList[index];
                    return plan + (d.Description?.Local() ?? d.Names.Local()) + "\n" + Loc.F("공방 자리 {0}, 효과: {1}", d.Slots, CityText.Effects(world, d.Effects))
                        + "\n" + Loc.F("자재: {0}, 일손 품팔이 {1}명", CityText.Amounts(world, d.Materials), d.Labour);
                }

                int def = kind == RowWorkshop ? city.Workshops[index].Def : kind == RowWorkshopDef ? index : city.Projects[index].Def;
                if (kind == RowProject && city.Projects[index].Kind == CityWorkKind.District)
                {
                    return world.DistrictList[def].Description?.Local() ?? world.DistrictList[def].Names.Local();
                }

                WorkshopDef w = world.WorkshopList[def];
                string cls = world.ClassIndexOf(w.Class) is int k && k >= 0 ? world.ClassList[k].Names.Local() : "-";
                return plan + (w.Description?.Local() ?? w.Names.Local()) + "\n"
                    + Loc.F("한 단에 {0} {1}명, 들어가는 것: {2}, 나오는 것: {3}, 유지 {4}", cls, w.Workers, CityText.Amounts(world, w.Inputs), CityText.Amounts(world, w.Outputs), w.Upkeep)
                    + "\n" + Loc.F("효과: {0}", CityText.Effects(world, w.Effects)) + (w.MaxLevel > 0 ? Loc.F(", 최대 {0}단", w.MaxLevel) : string.Empty)
                    + ", " + Loc.F("자재: {0}, 일손 품팔이 {1}명", CityText.Amounts(world, w.Materials), w.Labour);
            }

            case Page.Offices:
            {
                OfficeDef def = world.OfficeList[row];
                return (def.Description?.Local() ?? def.Names.Local()) + "\n" + Loc.F("재주: {0}, 등급 {1}부터, 녹봉 {2}푼/일", CityText.AbilityName(def.Ability), def.Tier, def.Salary)
                    + "\n" + Loc.T("조정 사람을 앉히면 그의 재주가 쓰이고, 아전은 값싸지만 청렴이 낮으면 돈이 샌다.");
            }

            case Page.Policies:
            {
                if (row / Stride == RowTax)
                {
                    TaxDef tax = world.TaxList[row % Stride];
                    string levels = string.Join(" / ", tax.Levels.Select((l, i) => Loc.F("{0}단 {1} (민심 {2})", i, Rate(tax, i), l.Approval)));
                    return (tax.Description?.Local() ?? tax.Names.Local()) + "\n" + levels;
                }

                PolicyDef def = world.PolicyList[row];
                string mood = string.Join(", ", def.Approval.Select(a => (a.Class is { } c && world.ClassIndexOf(c) is int k && k >= 0 ? world.ClassList[k].Names.Local() : Loc.T("모두")) + (a.Value >= 0 ? " +" : " ") + a.Value));
                string description = (def.Description?.Local() ?? def.Names.Local()) + "\n" + Loc.F("효과: {0}", CityText.Effects(world, def.Effects))
                    + (mood.Length > 0 ? "\n" + Loc.F("민심: {0}", mood) : string.Empty);
                if (!city.Policies[row] && world.PolicyObstacle(city, row) is null)
                {
                    for (int i = 0; i < world.PolicyList.Count; i++)
                    {
                        if (city.Policies[i] && world.PolicyList[i].Group == def.Group)
                        {
                            return Loc.F("이 시책을 펴면 {0} 시책이 끝납니다.", world.PolicyList[i].Names.Local()) + "\n" + description;
                        }
                    }
                }
                return description;
            }

            case Page.Houses:
            {
                if (world.MerchantHouseById(row) is not MerchantHouse house)
                {
                    return string.Empty;
                }

                string hoard = house.Hoarded > 0 ? Loc.F(", 곡식 {0}을 은 {1}에 사 쌓아 두었다", CityText.Units(house.Hoarded), CityText.Silver(house.HoardCost)) : string.Empty;
                string loan = house.LentTo >= 0
                    ? "\n" + Loc.F("{0}에 전쟁 빚 은 {1}을 빌려주었다 ({2}일째, {3}일이 지나면 떼인 것으로 친다)", _run!.FactionName(house.LentTo), CityText.Silver(house.Lent), world.Day - house.LentDay, CampaignWorld.LoanTermDays)
                    : string.Empty;
                int levyDays = house.LevyWaitDays(world.Day);
                string credit = Loc.F("새 전쟁 대출 한도, 상단 자본의 {0}%", world.LoanShareOf(house));
                string levy = house.LevyAmount > 0 ? Loc.F("부과하면 은 {0}을 걷습니다.", CityText.ExactSilver(house.LevyAmount))
                    : Loc.T("이 상단에는 부과할 만한 자본이 없습니다.");
                if (levyDays > 0)
                {
                    credit += ", " + Loc.F("최근 부과금의 영향 {0}일 남음", levyDays);
                    levy = Loc.F("부과금은 {0}일 뒤에 다시 걷을 수 있습니다.", levyDays);
                }

                return levy + "\n" + Loc.F("{0}: {1}일에 섰다, 수레 {2}대가 고을 길에서 짐을 나르고 벌이를 나눈다{3}", HouseName(house), house.FoundedDay, house.Carts, hoard) + loan
                    + "\n" + credit
                    + "\n" + Loc.T("흉년에 곡식 값이 아직 덜 올랐으면 사 모으고, 값이 크게 뛰거나 풍년이 들거나 매점을 금하면 내다 판다.");
            }

            case Page.Guilds:
            {
                GuildDef def = world.GuildList[row];
                string wants = def.Wants is { } p && world.PolicyIndexOf(p) is int pi && pi >= 0 ? Loc.F(", 바라는 시책: {0}", world.PolicyList[pi].Names.Local()) : string.Empty;
                string detail = (def.Description?.Local() ?? def.Names.Local()) + "\n" + Loc.F("특허를 내리면: {0}{1}", CityText.Effects(world, def.Charter), wants);
                return detail + "\n" + (city.GuildOf(row) is null ? Loc.T("조합은 계층이 크고 공방이 많으면 스스로 선다")
                    : Loc.T("해산하면 해당 계층의 민심이 떨어지고, 조합은 한 해 동안 다시 서지 못합니다."));
            }

            default:
                return string.Empty;
        }
    }

    // ---------------------------------------------------------------- layout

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

        int last = Math.Min(_rows.Count, _scroll + PageVisibleRows);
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

        _highlight!.Visible = _selected >= 0 && _rows.Count > 0;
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
            if (click.Position.Y >= HeaderHeight && click.Position.Y < HeaderHeight + PageVisibleRows * RowHeight && row >= 0 && row < _rows.Count)
            {
                bool activate = row == _selected && click.DoubleClick;
                _selected = row;
                GameAudio.Play("tick_001", -12f, 60);
                Refresh();

                if (activate && _page == Page.Market)
                {
                    OpenMarketPurchase(fill: click.ShiftPressed);
                }
                else if (activate && _page != Page.Roads)
                {
                    HotkeyButtons.Send(Key.Enter);
                }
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

    private void CloseQuickMenu()
    {
        if (GetNodeOrNull<Control>("QuickMenu") is { } menu)
        {
            menu.Hide();
            menu.QueueFree();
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
}
