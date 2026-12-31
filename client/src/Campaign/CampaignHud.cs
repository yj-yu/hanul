using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The campaign map's heads-up display in the UI kit: a top bar of chips (standing, date, speed), the portrait,
/// a titled info card with icon stats, the chronicle with its newest line sliding in, key hints with an F1 help
/// sheet, and the encounter card. The scene feeds it text; it owns only presentation.
/// </summary>
public sealed partial class CampaignHud : Control
{
    private const int ViewWidth = 640;
    private const int ViewHeight = 360;
    private const int InfoX = 508;
    private const int InfoY = 100;
    private const int InfoWidth = 128;
    private const int InfoHeight = 162;
    private const int LogLines = 2;
    private const int HeadingLineHeight = 14;
    private const int PromptInset = 12;
    internal Func<bool?>? ContactCardSide { get; set; }
    private const int PromptWidth = 300;
    private const int PromptHeight = 104;
    private const int FieldPromptHeight = 146;
    private const int SurveyPromptHeight = 256;
    private const int SiegePromptWidth = 338;
    private const int SiegePromptHeight = 194;
    private const int PromptTechniqueHeight = 28;
    private const int PromptTechniqueChoiceHeight = 24;
    private const int PromptAutoReviewHeight = 24;
    private const int LogWidth = 338;
    private const int LogInset = 9;
    private const int LogFirstRow = 17;
    private const int LogRowHeight = 12;
    private const int PortraitSize = 34;
    internal const int PortraitLeft = ViewWidth - 44;
    private const int NextUpLeft = PortraitLeft - 6 - 92;
    internal static readonly Rect2 TravelNoticeDock = new(InfoX, InfoY + InfoHeight + 11, InfoWidth, 20);

    private readonly HBoxContainer _bar = new() { Position = new Vector2(6, 5), MouseFilter = MouseFilterEnum.Ignore };
    private readonly Dictionary<string, (PanelContainer Chip, Label Text, TextureRect Icon)> _chips = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (PanelContainer Chip, HBoxContainer Row)> _tallies = new(StringComparer.Ordinal);
    private readonly List<(HBoxContainer Row, Label Stamp, Label Headline)> _logRows = new();
    private readonly List<(TextureRect Icon, Label Value)> _stats = new();
    private Label? _infoTitle;
    private Label? _infoSub;
    private ColorRect? _infoHeaderRule;
    private int _infoTitleExtra;
    private float _infoBodyHeight;
    private (int TitleExtra, bool HasSubtitle, int Stats, float BodyHeight, int LocalRows, bool FollowAction, bool SupplyAction, bool WithdrawAction)? _infoLayout;
    private Label? _infoBody;
    private ScrollContainer? _infoScroll;
    private ColorRect? _infoFooterRule;
    private VBoxContainer? _localActions;
    private Button? _followAction;
    private Button? _supplyAction;
    private Button? _withdrawArmyOrders;
    private (int Army, int Traveller, int Region)? _infoSubject;
    private GridContainer? _statGrid;
    private Label? _hash;
    private Panel? _prompt;
    private Label? _promptTitle;
    private Label? _promptText;
    private Button? _promptFight;
    private Button? _promptAuto;
    private Button? _promptCancel;
    private ColorRect? _promptShade;
    private Button? _promptDefensiveFight;
    private Label? _promptOpeningSpirit;
    private Label? _promptAutoReview;
    private bool _promptConfirmingAuto;
    private bool _promptResolvingAuto;
    private ProgressBar? _promptAutoProgress;
    private Label? _promptTechniqueTitle;
    private Button? _promptTechniqueSwap;
    private readonly GeneralSkillIcon[] _promptTechniqueIcons = new GeneralSkillIcon[GeneralArchetype.MaxSkills];
    private readonly Label[] _promptTechniques = new Label[GeneralArchetype.MaxSkills];
    private IReadOnlyList<GeneralSkill>? _shownTechniques;
    private bool _shownTechniqueOption;
    private TextureRect? _promptMap;
    private Label? _promptSurvey;
    private Label? _promptMapLegend;
    private CampaignSiegeBrief? _shownSiegeBrief;
    private CampaignFieldSurvey? _shownFieldSurvey;
    private WarSpirit? _shownOpeningSpirit;
    private string? _promptLanguage;
    private Panel? _helpSheet;
    private Panel? _explorationHelp;
    private CommandDock? _dock;
    internal IEnumerable<CommandDock.PhoneAction> PhoneActions => _dock?.PhoneActions() ?? [];
    private Panel? _log;
    private Panel? _infoPanel;
    private HBoxContainer? _mapCommands;
    private Button? _mapNextArmy;
    private Button? _mapMarch;
    private Label? _mapMarchHint;
    private Control? _portraitFrame;

    /// <summary>The always-visible "다음 할 일" button beside the portrait.</summary>
    public NextUp? NextUp { get; private set; }

    /// <summary>Raised with a chip's key when the player clicks it (the speed chip cycles the clock).</summary>
    public event Action<string>? ChipClicked;
    private Label? _logTitle;
    private ChronicleEntry? _lastNewest;
    private int _lastNewestCount;
    private int _lastVersion = -1;

    /// <summary>The full chronicle (Z, or a click on the short log).</summary>
    public ChronicleView? ChronicleBook { get; private set; }

    /// <summary>Raised when the player clicks the short log, asking for the full chronicle.</summary>
    public event Action? ChronicleClicked;

    /// <summary>Raised when the encounter card's "fight on the field" button is pressed.</summary>
    public event Action? FightPressed;
    internal event Action? TechniquePressed;

    internal event Action? DefensiveFightPressed;
    internal event Action? SupplyPressed;
    internal event Action<int>? WithdrawArmyOrdersPressed;

    /// <summary>Raised when the encounter card's "let the AI fight" button is pressed.</summary>
    public event Action? AutoPressed;
    internal event Action? CancelAutoPressed;

    /// <summary>Builds every piece; <paramref name="hints"/> is the key hint strip, <paramref name="help"/> the F1 sheet.</summary>
    public void Build(HotkeyScope[] scopes, string help, Action<string> choose)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(ViewWidth, ViewHeight);
        AddChild(_bar);
        _bar.AddThemeConstantOverride("separation", 4);
        _bar.Size = new Vector2(NextUpLeft - _bar.Position.X - 6, 0);

        Panel info = Widgets.Panel("campaign_plate", new Vector2(InfoX, InfoY), new Vector2(InfoWidth, InfoHeight), 0.97f);
        AddChild(info);
        _infoPanel = info;
        _infoTitle = AddClippedLine(info, string.Empty, TextStyle.Heading, new Rect2(9, 5, InfoWidth - 18, 16),
            UiPalette.Cream, UiTheme.CampaignHeadingSize);
        _infoTitle.MouseFilter = MouseFilterEnum.Pass;
        _infoTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _infoTitle.MaxLinesVisible = 2;
        _infoSub = AddClippedLine(info, string.Empty, TextStyle.Small, new Rect2(9, 22, InfoWidth - 18, 11), UiTheme.JourneySecondary);
        _infoSub.MouseFilter = MouseFilterEnum.Pass;
        _infoHeaderRule = new ColorRect
        {
            Position = new Vector2(8, 34), Size = new Vector2(InfoWidth - 16, 1),
            Color = UiTheme.CampaignDivider, MouseFilter = MouseFilterEnum.Ignore,
        };
        info.AddChild(_infoHeaderRule);
        _statGrid = new GridContainer { Columns = 2, Position = new Vector2(9, 38), Size = new Vector2(InfoWidth - 18, 24), MouseFilter = MouseFilterEnum.Ignore };
        _statGrid.AddThemeConstantOverride("h_separation", 6);
        _statGrid.AddThemeConstantOverride("v_separation", 1);
        info.AddChild(_statGrid);
        for (int i = 0; i < 4; i++)
        {
            HBoxContainer cell = Widgets.IconText("silver", string.Empty);
            cell.CustomMinimumSize = new Vector2((InfoWidth - 24) / 2f, 11);
            _statGrid.AddChild(cell);
            _stats.Add(((TextureRect)cell.GetChild(0), (Label)cell.GetChild(1)));
        }

        _infoScroll = new ScrollContainer
        {
            Name = "MapDetails",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        info.AddChild(_infoScroll);
        Widgets.StyleVerticalScroll(_infoScroll);
        _infoBody = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero);
        _infoBody.AddThemeFontSizeOverride("font_size", UiTheme.CampaignReadingSize);
        _infoBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var readingColumn = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
        readingColumn.AddThemeConstantOverride("margin_right", 4);
        _infoScroll.AddChild(readingColumn);
        readingColumn.AddChild(_infoBody);
        _infoFooterRule = new ColorRect
        {
            Size = new Vector2(InfoWidth - 16, 1),
            Color = UiTheme.CampaignDivider,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        info.AddChild(_infoFooterRule);
        _localActions = new VBoxContainer
        {
            Name = "LocalMapActions",
            Position = new Vector2(8, InfoHeight - 42),
            Size = new Vector2(InfoWidth - 16, 38),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _localActions.AddThemeConstantOverride("separation", 2);
        _localActions.AddChild(HotkeyButtons.ForId("hero.town"));
        _localActions.AddChild(HotkeyButtons.ForId("hero.fields"));
        info.AddChild(_localActions);
        _localActions.Hide();
        _followAction = HotkeyButtons.Make(Loc.T("부대 따라가기"), keyCaption: Hotkeys.Caption("map.follow"));
        _followAction.CustomMinimumSize = new Vector2(0, 17);
        _followAction.Pressed += () => choose("map.follow");
        info.AddChild(_followAction);
        _followAction.SetDeferred(Control.PropertyName.Size, new Vector2(InfoWidth - 16, 17));
        _followAction.Hide();
        _supplyAction = HotkeyButtons.Make(Loc.T("군량과 휴식"), "food");
        _supplyAction.Name = "ArmySupplyAction";
        _supplyAction.Pressed += () => SupplyPressed?.Invoke();
        info.AddChild(_supplyAction);
        _supplyAction.SetDeferred(Control.PropertyName.Size, new Vector2(InfoWidth - 16, 17));
        _supplyAction.Hide();
        _withdrawArmyOrders = HotkeyButtons.Make(Loc.T("대기 명령 취소"));
        _withdrawArmyOrders.Name = "WithdrawArmyOrders";
        _withdrawArmyOrders.TooltipText = Loc.T("이 부대의 대기 중인 행군, 정지, 추격 명령을 취소합니다.");
        _withdrawArmyOrders.Pressed += () =>
        {
            if (_infoSubject is { Army: >= 0 } subject)
                WithdrawArmyOrdersPressed?.Invoke(subject.Army);
        };
        info.AddChild(_withdrawArmyOrders);
        _withdrawArmyOrders.SetDeferred(Control.PropertyName.Size, new Vector2(InfoWidth - 16, 17));
        _withdrawArmyOrders.Hide();

        // Keep the world visible: two recent headlines in a compact activity feed.
        // The full history is still one click or Z away.
        Panel log = Widgets.Panel("campaign_note", new Vector2(6, 294), new Vector2(LogWidth, 42), 0.98f);
        log.ClipContents = true;
        log.MouseFilter = MouseFilterEnum.Stop;
        log.MouseDefaultCursorShape = CursorShape.PointingHand;
        log.TooltipText = Loc.T("연대기") + "  [Z]";
        log.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                ChronicleClicked?.Invoke();
                log.AcceptEvent();
            }
        };
        AddChild(log);
        _log = log;
        log.AddChild(new TextureRect { Texture = UiKit.Icon("scroll"), Position = new Vector2(8, 6), MouseFilter = MouseFilterEnum.Ignore });
        _logTitle = AddClippedLine(log, Loc.T("연대기"), TextStyle.Small, new Rect2(20, 4, LogWidth - 30, 12), UiTheme.JourneySecondary);
        _logTitle.AddThemeFontOverride("font", PixelFont.Bold);
        for (int i = 0; i < LogLines; i++)
        {
            var row = new HBoxContainer
            {
                Position = new Vector2(LogInset, LogFirstRow + i * LogRowHeight),
                Size = new Vector2(LogWidth - 2 * LogInset, LogRowHeight),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            row.AddThemeConstantOverride("separation", 5);
            log.AddChild(row);
            Label stamp = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiTheme.JourneySecondary);
            row.AddChild(stamp);
            Label headline = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero);
            headline.AddThemeFontSizeOverride("font_size", UiTheme.CampaignReadingSize);
            headline.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            headline.ClipText = true;
            headline.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            row.AddChild(headline);
            _logRows.Add((row, stamp, headline));
        }

        _hash = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(LogWidth - 132, 4), new Vector2(122, 12), new Color(UiPalette.Muted, 0.55f), HorizontalAlignment.Right);
        log.AddChild(_hash);

        _dock = new CommandDock { Position = new Vector2(6, ViewHeight - UiTheme.CommandDockHeight - 4), Size = new Vector2(ViewWidth - 12, UiTheme.CommandDockHeight) };
        AddChild(_dock);
        _dock.Build(choose, scopes);

        NextUp = new NextUp { Position = new Vector2(NextUpLeft, 8) };
        AddChild(NextUp);

        _helpSheet = Widgets.Panel("panel_title", new Vector2(70, 70), new Vector2(500, 120));
        _helpSheet.Visible = false;
        _helpSheet.AddChild(Widgets.Text(Loc.T("조작법"), TextStyle.Heading, new Vector2(12, 7), color: UiPalette.GoldHi));
        Label helpText = Widgets.Text(help, TextStyle.Small, new Vector2(12, 26), new Vector2(476, 88));
        helpText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _helpSheet.AddChild(helpText);
        AddChild(_helpSheet);

        BuildPrompt();
        ChronicleBook = new ChronicleView();
        BuildExplorationHelp();
        BuildMapCommands(choose);
    }

    private void BuildMapCommands(Action<string> choose)
    {
        _mapCommands = new HBoxContainer
        {
            Name = "MapCommands",
            Position = new Vector2(12, 269),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _mapCommands.AddThemeConstantOverride("separation", 4);
        AddChild(_mapCommands);
        _mapNextArmy = Add("map.next_army", Loc.T("부대 선택"), Loc.T("지휘할 수 있는 부대를 차례로 고릅니다."));
        _mapMarch = Add("map.march_target", Loc.T("행군"), Loc.T("행군을 누르고 지도에서 목적지를 클릭합니다. 목적지를 바로 우클릭해도 됩니다."));
        _mapMarch.ToggleMode = true;
        Add("map.zoom_out", Loc.T("축소"), Loc.T("축소"));
        Add("map.zoom_in", Loc.T("확대"), Loc.T("확대"));
        Add("map.home", Loc.T("지도 전체"), Loc.T("지도를 처음 구도로 되돌립니다."));
        _mapMarchHint = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiTheme.JourneySecondary);
        _mapMarchHint.VerticalAlignment = VerticalAlignment.Center;
        _mapCommands.AddChild(_mapMarchHint);

        Button Add(string id, string caption, string tooltip)
        {
            string keys = id switch
            {
                "map.zoom_out" => "−",
                "map.zoom_in" => "=",
                _ => Hotkeys.Caption(id),
            };
            Button button = HotkeyButtons.Make(caption, keyCaption: keys);
            button.Name = id.Replace('.', '_');
            button.TooltipText = $"{tooltip}  [{keys}]";
            button.Pressed += () => choose(id);
            _mapCommands.AddChild(button);
            return button;
        }
    }

    internal void PresentMapCommands(bool show, bool canSelect, bool canMarch, bool picking)
    {
        _mapCommands!.Visible = show;
        if (!show)
        {
            return;
        }

        _mapNextArmy!.Visible = canSelect;
        _mapMarch!.Visible = canMarch;
        _mapMarch.SetPressedNoSignal(picking);
        _mapMarchHint!.Visible = canMarch;
        _mapMarchHint.Text = picking ? Loc.T("목적지 클릭, Esc 취소") : Loc.T("목적지 우클릭");
    }

    private static Label AddClippedLine(Control parent, string text, TextStyle style, Rect2 bounds, Color color, int? size = null)
    {
        var label = Widgets.Text(text, style, bounds.Position, color: color);
        if (size is int fontSize)
        {
            label.AddThemeFontSizeOverride("font_size", fontSize);
        }
        label.ClipText = true;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        parent.AddChild(label);
        label.Size = bounds.Size;
        return label;
    }

    /// <summary>
    /// Puts a command under one of the dock's big menus. Other features (the codex, the saga) use this to sit beside
    /// the built-in commands without editing the dock.
    /// </summary>
    public Button AddAction(string label, string icon, string tooltip, Action onPress, MenuGroup group = MenuGroup.Life, Func<bool>? available = null)
    {
        ArgumentNullException.ThrowIfNull(onPress);
        return _dock!.Add(group, label, null, onPress, tooltip, available);
    }

    // Built-in commands do not need to expose a button to their caller.
    internal void RegisterAction(string label, string icon, string tooltip, Action onPress, MenuGroup group = MenuGroup.Life, Func<bool>? available = null) =>
        _dock!.RegisterAction(group, label, onPress, tooltip, available);

    public void SetExplorationFocus(bool focused, bool exploring)
    {
        if (_infoPanel is { } info)
        {
            if (exploring && info.Visible)
            {
                _infoSubject = default;
            }
            info.Visible = !exploring;
        }
        if (_log is not null)
        {
            _log.Visible = !focused;
        }
        if (!exploring && _explorationHelp is { Visible: true } help)
        {
            help.Hide();
        }
    }

    /// <summary>Tells the dock which table commands apply now; the rest hide from their menus.</summary>
    public void CommandsApply(Func<string, bool> applies)
    {
        if (_dock is not null)
        {
            _dock.Applies = applies;
            _dock.Refresh();
        }
    }

    /// <summary>Closes an open dock menu; true when one was open, so Esc stops there.</summary>
    public bool CloseMenu() => _dock?.Close() ?? false;

    /// <summary>Opens one of the dock's menus.</summary>
    public void ShowMenu(MenuGroup group) => _dock?.Show(group);


    /// <summary>Sets a chip of the top bar; chips appear in the order first set and hide when text is empty.</summary>
    public void Chip(string key, string icon, string text, string piece = "chip", string? tooltip = null)
    {
        if (!_chips.TryGetValue(key, out var chip))
        {
            PanelContainer box = Widgets.Chip(piece);
            HBoxContainer row = Widgets.IconText(icon, text, TextStyle.Small, piece == "chip" ? UiPalette.Cream : UiPalette.OnGold);
            box.AddChild(row);
            box.GuiInput += input =>
            {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && ChipClicked is not null)
                {
                    ChipClicked(key);
                    box.AcceptEvent();
                }
            };
            _bar.AddChild(box);
            chip = (box, (Label)row.GetChild(1), (TextureRect)row.GetChild(0));
            // Keep the crown and zoom visible beside Next Up even with a long English rank.
            if (key == "standing")
            {
                box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                chip.Text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                chip.Text.ClipText = true;
                chip.Text.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            }
            _chips[key] = chip;
            UiFx.PopIn(box);
        }

        chip.Chip.Visible = text.Length > 0;
        if (chip.Text.Text != text)
        {
            chip.Text.Text = text;
        }

        UiKit.SetIcon(chip.Icon, icon);
        if (key == "standing")
            tooltip ??= text;
        if (tooltip is not null)
        {
            chip.Chip.MouseFilter = MouseFilterEnum.Pass;
            chip.Chip.TooltipText = tooltip;
        }
    }

    /// <summary>
    /// A chip of painted resource icons with their numbers (silver 116, renown 11 ...), each with its own tooltip; an
    /// empty list hides it.
    /// </summary>
    public void Tally(string key, IReadOnlyList<(string Icon, string Value, string Tip)> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (!_tallies.TryGetValue(key, out var tally))
        {
            PanelContainer box = Widgets.Chip("chip");
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 7);
            box.AddChild(row);
            _bar.AddChild(box);
            tally = (box, row);
            _tallies[key] = tally;
            UiFx.PopIn(box);
        }

        tally.Chip.Visible = items.Count > 0;
        while (tally.Row.GetChildCount() > items.Count)
        {
            Node last = tally.Row.GetChild(tally.Row.GetChildCount() - 1);
            tally.Row.RemoveChild(last);
            last.QueueFree();
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (i >= tally.Row.GetChildCount())
            {
                HBoxContainer cell = Widgets.IconText(items[i].Icon, items[i].Value, TextStyle.Small, UiPalette.Cream);
                cell.AddThemeConstantOverride("separation", 2);
                cell.MouseFilter = MouseFilterEnum.Pass;
                tally.Row.AddChild(cell);
            }

            var item = tally.Row.GetChild<HBoxContainer>(i);
            UiKit.SetIcon(item.GetChild<TextureRect>(0), items[i].Icon);
            Label value = item.GetChild<Label>(1);
            if (value.Text != items[i].Value)
            {
                value.Text = items[i].Value;
            }

            item.TooltipText = items[i].Tip;
        }
    }

    /// <summary>The portrait of the ruler or the hero in the top right corner.</summary>
    public void Portrait(Texture2D? picture, Color trim)
    {
        _portraitFrame?.QueueFree();
        _portraitFrame = Widgets.Portrait(FaceArt.ForHud(picture), PortraitSize, trim, new Vector2(PortraitLeft, 4), maxHeight: PortraitSize, animate: false);
        AddChild(_portraitFrame);
        UiFx.PopIn(_portraitFrame);
    }

    /// <summary>Fills the info card: a title, a muted subtitle, up to four icon stats and free text below.</summary>
    public void Info(string title, string subtitle, IReadOnlyList<(string Icon, string Value)> stats,
        string body, (int Army, int Traveller, int Region) subject, bool localActions, string? followAction, bool supplyAction, bool withdrawAction, bool held)
    {
        ArgumentNullException.ThrowIfNull(stats);
        if (_infoTitle!.Text != title)
        {
            _infoTitle.Text = title;
            const int headingSize = UiTheme.CampaignHeadingSize;
            int size = PixelFont.Title.GetStringSize(title, fontSize: headingSize).X > InfoWidth - 18 ? headingSize - 2 : headingSize;
            _infoTitle.AddThemeFontSizeOverride("font_size", size);
            int lines = _infoTitle.GetLineCount();
            while (lines > 2 && size > 10)
            {
                _infoTitle.AddThemeFontSizeOverride("font_size", --size);
                lines = _infoTitle.GetLineCount();
            }

            _infoTitleExtra = lines > 1 ? HeadingLineHeight : 0;
            _infoTitle.Size = new Vector2(InfoWidth - 18, 16 + _infoTitleExtra);
            _infoTitle.TooltipText = lines > 2 ? title : string.Empty;

        }

        if (_infoSub!.Text != subtitle)
        {
            _infoSub.Text = subtitle;
            _infoSub.TooltipText = PixelFont.Small.GetStringSize(subtitle, fontSize: PixelFont.SmallSize).X > InfoWidth - 18
                ? subtitle : string.Empty;
        }
        for (int i = 0; i < _stats.Count; i++)
        {
            bool shown = i < stats.Count;
            _stats[i].Icon.GetParent<Control>().Visible = shown;
            if (shown)
            {
                UiKit.SetIcon(_stats[i].Icon, stats[i].Icon);
                _stats[i].Value.Text = stats[i].Value;
                Control cell = _stats[i].Icon.GetParent<Control>();
                cell.MouseFilter = MouseFilterEnum.Pass;
                cell.TooltipText = StatTip(stats[i].Icon, subject.Army >= 0);
            }
        }

        bool hasSubtitle = subtitle.Length > 0;
        float heading = (hasSubtitle ? 34f : 22f) + _infoTitleExtra;
        float top = heading + (stats.Count == 0 ? 4f : stats.Count <= 2 ? 18f : 30f);
        if (_infoBody!.Text != body)
        {
            _infoBody.Text = body;
            _infoBodyHeight = MeasureInfoBody(body);
        }

        if (followAction is not null)
        {
            _followAction!.Text = followAction;
            _followAction.TooltipText = followAction + "  [F]";
        }

        bool follow = followAction is not null;
        int mapRows = (follow ? 1 : 0) + (supplyAction ? 1 : 0);
        int localRows = !localActions ? 0 : held ? 1 : 2;
        int rows = localActions ? localRows : mapRows + (withdrawAction ? 1 : 0);
        float footer = rows == 0 ? 7f : 6f + rows * 19f;
        float bodyHeight = Mathf.Min(_infoBodyHeight, InfoHeight - top - footer);
        var layout = (_infoTitleExtra, hasSubtitle, stats.Count, bodyHeight, localRows, follow, supplyAction, withdrawAction);
        if (_infoLayout != layout)
        {
            _infoLayout = layout;
            float height = top + bodyHeight + footer;
            _infoSub.Visible = hasSubtitle;
            _infoSub.Position = new Vector2(9, 22 + _infoTitleExtra);
            _infoHeaderRule!.Position = new Vector2(8, heading);
            _statGrid!.Position = new Vector2(9, heading + 4f);
            _infoPanel!.Size = new Vector2(InfoWidth, height);
            _infoScroll!.Position = new Vector2(9, top);
            _infoScroll.Size = new Vector2(InfoWidth - 18, bodyHeight);
            _infoScroll.Visible = bodyHeight > 0f;
            _infoFooterRule!.Position = new Vector2(8, height - footer);
            _infoFooterRule.Visible = rows > 0;
            _localActions!.Position = new Vector2(8, height - footer + 4f);
            _localActions.Visible = localActions;
            _localActions.GetChild<Button>(0).Visible = localRows == 2;
            _followAction!.Position = _localActions.Position;
            _followAction.Visible = follow;
            _supplyAction!.Position = _localActions.Position + new Vector2(0, follow ? 19 : 0);
            _supplyAction.Visible = supplyAction;
            _withdrawArmyOrders!.Position = _localActions.Position + new Vector2(0, mapRows * 19f);
            _withdrawArmyOrders.Visible = withdrawAction;
        }
        if (_infoSubject != subject)
        {
            _infoSubject = subject;
            _infoScroll!.ScrollVertical = 0;
        }
    }

    private static float MeasureInfoBody(string body)
    {
        if (body.Length == 0)
        {
            return 0f;
        }

        using var paragraph = new TextParagraph
        {
            Width = InfoWidth - 22f,
            BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive,
        };
        paragraph.AddString(body, PixelFont.Small, UiTheme.CampaignReadingSize, Loc.Language);
        return Mathf.Ceil(paragraph.GetSize().Y) + paragraph.GetLineCount() + 1f;
    }

    private static string StatTip(string icon, bool army) => icon switch
    {
        "men" when !army => Loc.T("이 고을에서 모을 수 있는 병사 수"),
        "food" when !army => Loc.T("이 고을에 남은 식량과 저장 한도"),
        "men" => Loc.T("병력: 지금 남은 병사 / 정원, 고을에서 징집하거나 용병을 사서 채운다"),
        "food" => Loc.T("군량: 며칠 버틸 수 있는지, 바닥나면 사기가 무너지고 병사가 흩어진다"),
        "morale" => Loc.T("사기: 높을수록 오래 버틴다, 이기면 오르고, 굶거나 지면 떨어진다"),
        "fatigue" => Loc.T("피로: 오래 행군하면 쌓인다, 멈춰 쉬면 풀린다"),
        "castle" => Loc.T("성벽: 높을수록 빼앗는 데 오래 걸린다"),
        "crown" => Loc.T("수도: 잃으면 나라가 크게 흔들린다"),
        _ => string.Empty,
    };

    /// <summary>
    /// Shows the chronicle's newest headlines: the day once in the heading and the hour on each line, repeats as
    /// "×N", routine news folded into a count (the full chronicle lists it). A new line slides in, older ones fade.
    /// </summary>
    public void Chronicle(ChronicleBook book, Func<int, string> dayOf, string hash)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(dayOf);
        _hash!.Text = hash;
        _hash.Visible = hash.Length > 0;
        _logTitle!.Size = new Vector2(hash.Length > 0 ? LogWidth - 156 : LogWidth - 30, 12);
        ChronicleBook?.Feed(book);
        if (book.Version == _lastVersion)
        {
            return;
        }

        List<ChronicleEntry> heads = book.Headlines(LogLines);
        ChronicleEntry? newest = heads.Count > 0 ? heads[^1] : null;
        bool grew = _lastVersion >= 0 && newest is not null && (!ReferenceEquals(newest, _lastNewest) || newest.Count != _lastNewestCount);
        _lastVersion = book.Version;
        _lastNewest = newest;
        _lastNewestCount = newest?.Count ?? 0;

        string today = newest is { Tick: >= 0 } ? dayOf(newest.Tick) : string.Empty;
        int routine = book.RoutineSince(heads.Count > 0 ? heads[0] : null);
        string title = today.Length > 0 ? $"{Loc.T("연대기")}, {today}" : Loc.T("연대기");
        _logTitle!.Text = routine > 0 ? $"{title}, {Loc.F("일상 소식 {0}건 접음 (Z)", routine)}" : title;

        for (int i = 0; i < LogLines; i++)
        {
            var (_, time, headline) = _logRows[i];
            if (i >= heads.Count)
            {
                time.Hide();
                headline.Text = i == 0 ? Loc.T("아직 아무 일도 없다") : string.Empty;
                continue;
            }

            ChronicleEntry entry = heads[i];
            string stamp = entry.Tick < 0 ? string.Empty : dayOf(entry.Tick) == today ? CampaignRun.HourOf(entry.Tick) : $"{dayOf(entry.Tick)} {CampaignRun.HourOf(entry.Tick)}";
            time.Text = stamp;
            time.Visible = stamp.Length > 0;
            headline.Text = entry.Shown;
            int age = heads.Count - 1 - i;
            Color colour = entry.Weight == ChronicleWeight.Major ? (age == 0 ? UiPalette.GoldHi : UiPalette.Gold)
                : age <= 0 ? UiPalette.Cream : age == 1 ? UiPalette.CreamLo : UiPalette.Muted;
            headline.AddThemeColorOverride("font_color", colour);
        }

        if (grew)
        {
            int at = heads.Count - 1;
            HBoxContainer row = _logRows[at].Row;
            row.Position = new Vector2(LogInset, LogFirstRow + at * LogRowHeight);
            UiFx.SlideIn(row, new Vector2(-6, 0), 0, UiTheme.Normal);
        }
    }

    internal static float EncounterMapEdge(bool cardOnLeft) =>
        cardOnLeft ? PromptInset + SiegePromptWidth : ViewWidth - PromptInset - SiegePromptWidth;

    /// <summary>Shows or hides the encounter card.</summary>
    internal void Prompt(string? text, CampaignSiegeBrief? siege = null, WarSpirit? openingSpirit = null,
        CampaignFieldSurvey? survey = null, IReadOnlyList<GeneralSkill>? techniques = null,
        bool techniqueOption = false, bool confirmAuto = false, bool resolvingAuto = false, bool? cardOnLeft = null,
        CampaignPledgeBrief? pledge = null)
    {
        bool show = text is not null;
        // Prompt runs before the exploration dock refreshes on a battle tick.
        bool? roadCardLeft = show ? ContactCardSide?.Invoke() : null;
        if (!show)
            pledge = null;
        bool beganConfirming = confirmAuto && !_promptConfirmingAuto;
        if (!ReferenceEquals(_shownSiegeBrief, siege) || !ReferenceEquals(_shownFieldSurvey, survey)
            || !ReferenceEquals(_shownOpeningSpirit, openingSpirit) || !ReferenceEquals(_shownTechniques, techniques)
            || _shownTechniqueOption != techniqueOption || _shownPledge != pledge || _promptLanguage != Loc.Language
            || _promptConfirmingAuto != confirmAuto || _promptResolvingAuto != resolvingAuto)
        {
            _shownPledge = pledge;
            UpdateEncounterBrief(siege, openingSpirit, survey, techniques, techniqueOption, confirmAuto, resolvingAuto);
        }

        if (show)
        {
            Panel prompt = _prompt!;
            float x = (roadCardLeft ?? cardOnLeft) switch
            {
                true => PromptInset,
                false => ViewWidth - PromptInset - prompt.Size.X,
                null => (ViewWidth - prompt.Size.X) / 2f,
            };
            // Leave the route and the clock readable above the encounter.
            float y = roadCardLeft.HasValue ? Math.Min(96f, ViewHeight - 32f - prompt.Size.Y) : prompt.Position.Y;
            prompt.Position = new Vector2(x, Math.Max(4f, y));
        }

        if (!show || beganConfirming || resolvingAuto)
            _deploymentCard?.Close();
        _promptShade!.Visible = show;
        if (show) _promptShade.Color = new Color(UiPalette.Void, roadCardLeft.HasValue ? .08f : .33f);
        if (show && !_prompt!.Visible)
        {
            _prompt.Visible = true;
            UiFx.PopIn(_prompt);
        }
        else if (!show)
        {
            _prompt!.Visible = false;
        }

        if (text is not null)
        {
            _promptText!.Text = text;
            bool choosing = !confirmAuto && !resolvingAuto;
            _promptFight!.Visible = choosing;
            _promptTechniqueSwap!.Visible = choosing && techniqueOption;
            _promptPledge!.Visible = choosing && pledge.HasValue;
            _promptDefensiveFight!.Visible = choosing && openingSpirit is not null && siege is null;
            _promptCancel!.Visible = confirmAuto && !resolvingAuto;
            _promptAuto!.Visible = !resolvingAuto;
            if (beganConfirming)
            {
                _promptCancel.GrabFocus();
            }
        }
    }

    /// <summary>Opens or closes the F1 help sheet.</summary>
    public void ToggleHelp()
    {
        _helpSheet!.Visible = !_helpSheet.Visible;
        if (_helpSheet.Visible)
        {
            UiFx.PopIn(_helpSheet);
        }
    }

    internal bool HelpOpen => _explorationHelp is { Visible: true } || _helpSheet is { Visible: true };

    internal bool CloseHelp()
    {
        if (_explorationHelp is { Visible: true } exploration)
        {
            exploration.Hide();
            return true;
        }
        if (_helpSheet is { Visible: true } map)
        {
            map.Hide();
            return true;
        }
        return false;
    }

    private readonly List<(Label Action, Label Key)> _explorationBindings = new();
    private const int ExplorationHelpRows = 8;
    private const float ExplorationHelpRowHeight = 19f;
    private const float ExplorationHelpColumnWidth = 168f;
    private const float ExplorationHelpGutter = 16f;
    private const float ExplorationHelpLeft = 13f;
    private const float ExplorationHelpRight = 633f;
    private Label? _explorationCameraHeading;
    private Button? _explorationHelpClose;
    private Button? _explorationHelpCameraButton;

    public event Action? ExplorationCameraRequested;

    private void BuildExplorationHelp()
    {
        _explorationHelp = Widgets.Panel("panel_glass", Vector2.Zero, Vector2.Zero);
        _explorationHelp.Name = "ExplorationControlsHelp";
        _explorationHelp.MouseFilter = MouseFilterEnum.Stop;
        _explorationHelp.ZIndex = 12;
        _explorationHelp.Hide();
        AddChild(_explorationHelp);
        _explorationHelp.AddChild(Widgets.Text(Loc.T("탐험 조작"), TextStyle.Heading,
            new Vector2(ExplorationHelpLeft, 9f), color: UiPalette.GoldHi));
        _explorationHelpClose = Widgets.Button("×", Vector2.Zero, new Vector2(20f, 18f), small: true, padding: UiTheme.Space1);
        _explorationHelpClose.TooltipText = Loc.T("닫기") + "  [Esc]";
        _explorationHelpClose.AccessibilityName = Loc.T("닫기");
        _explorationHelpClose.Pressed += () => CloseHelp();
        _explorationHelp.AddChild(_explorationHelpClose);

        _explorationHelp.AddChild(Widgets.Text(Loc.T("이동과 상호작용"), TextStyle.Small,
            new Vector2(ExplorationHelpLeft, 34f), color: UiTheme.JourneySecondary));
        _explorationCameraHeading = Widgets.Text(Loc.T("카메라"), TextStyle.Small,
            new Vector2(ExplorationHelpLeft + ExplorationHelpColumnWidth + ExplorationHelpGutter, 34f),
            color: UiTheme.JourneySecondary);
        _explorationHelp.AddChild(_explorationCameraHeading);

        for (int i = 0; i < ExplorationHelpRows * 2; i++)
        {
            float x = ExplorationHelpLeft + i / ExplorationHelpRows * (ExplorationHelpColumnWidth + ExplorationHelpGutter);
            float y = 50f + i % ExplorationHelpRows * ExplorationHelpRowHeight;
            var action = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(x, y), new Vector2(ExplorationHelpColumnWidth, 14f));
            action.ClipText = true;
            action.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            action.VerticalAlignment = VerticalAlignment.Center;
            action.MouseFilter = MouseFilterEnum.Pass;
            _explorationHelp.AddChild(action);
            Panel cap = Widgets.Panel("well", new Vector2(x, y), new Vector2(25f, 14f));
            cap.MouseFilter = MouseFilterEnum.Pass;
            _explorationHelp.AddChild(cap);
            var key = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(3f, 0f), new Vector2(19f, 14f), UiPalette.GoldHi, HorizontalAlignment.Center);
            key.VerticalAlignment = VerticalAlignment.Center;
            key.ClipText = true;
            key.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            cap.AddChild(key);
            _explorationBindings.Add((action, key));
        }

        _explorationHelpCameraButton = Widgets.Button(Loc.T("카메라 설정 열기"), Vector2.Zero,
            new Vector2(ExplorationHelpColumnWidth, 20f), small: true, padding: UiTheme.Space1);
        _explorationHelpCameraButton.FocusMode = FocusModeEnum.All;
        _explorationHelpCameraButton.AddThemeStyleboxOverride("focus", UiTheme.Flat(Colors.Transparent, UiPalette.GoldHi, UiTheme.RadiusSmall));
        _explorationHelpCameraButton.Pressed += () =>
        {
            CloseHelp();
            ExplorationCameraRequested?.Invoke();
        };
        _explorationHelp.AddChild(_explorationHelpCameraButton);
    }

    internal void ToggleExplorationHelp(bool town, bool onRoad, TownSpatialView? camera, bool canSellCatch, bool canSearch, int? guidePrice)
    {
        if (CloseHelp())
        {
            return;
        }

        foreach (var (action, key) in _explorationBindings)
        {
            action.Hide();
            key.GetParent<Panel>().Hide();
        }

        int travel = 0;
        int view = ExplorationHelpRows;
        Bind(travel++, Loc.T("이동"), Loc.T("WASD, 방향키, 클릭"));
        Bind(travel++, Loc.T("상호작용"), "E");
        if (town)
        {
            Bind(travel++, Loc.T("행동 찾기"), "/");
        }
        else
        {
            if (onRoad)
                Bind(travel++, Loc.T("여행 재개"), "R");
            else if (canSearch)
                Bind(travel++, Loc.T("수색"), "F");
            Bind(travel++, Loc.T("여행 일지"), "U");
            if (guidePrice is int price)
                Bind(travel++, Loc.F("길잡이 고용 (은 {0})", price), "G");
            if (canSellCatch)
                Bind(travel++, Loc.T("잡은 것 판매"), "M");
        }

        Bind(travel++, Loc.T("여행 화면 보기"), "F8");
        Bind(travel++, Loc.T("돌아가기"), "Esc");
        bool hasCamera = camera is not null;
        _explorationCameraHeading!.Visible = hasCamera;
        _explorationHelpCameraButton!.Visible = hasCamera;
        if (hasCamera)
        {
            Bind(view++, Loc.T("카메라 회전"), "[  ]");
            Bind(view++, Loc.T("카메라 기울기"), "Shift + [  ]");
            Bind(view++, Loc.T("휠 드래그"), Loc.T("가운데 버튼"));
            Bind(view++, Loc.T("확대와 축소"), Loc.T("휠 또는 PgUp / PgDn"));
            if (camera!.CanUseScenicView)
                Bind(view++, Loc.T("풍경 시점"), "F7");
            Bind(view++, Loc.T("시점 초기화"), "Home");
        }

        int rows = Math.Max(travel, view - ExplorationHelpRows + (hasCamera ? 1 : 0));
        float width = 2f * ExplorationHelpLeft + ExplorationHelpColumnWidth * (hasCamera ? 2f : 1f)
            + (hasCamera ? ExplorationHelpGutter : 0f);
        float height = 55f + rows * ExplorationHelpRowHeight;
        _explorationHelpClose!.Position = new Vector2(width - 28f, 8f);
        _explorationHelpCameraButton.Position = new Vector2(_explorationCameraHeading.Position.X,
            50f + (view - ExplorationHelpRows) * ExplorationHelpRowHeight);
        _explorationHelp!.Size = new Vector2(width, height);
        _explorationHelp.Position = new Vector2(ExplorationHelpRight - width, 331f - height);
        _explorationHelp.Show();
        UiFx.PopIn(_explorationHelp);

        void Bind(int index, string action, string shortcut)
        {
            var (label, key) = _explorationBindings[index];
            label.Text = action;
            key.Text = shortcut;
            label.Show();
            Panel cap = key.GetParent<Panel>();
            cap.Show();
            float keyTextWidth = key.GetThemeFont("font").GetStringSize(shortcut, fontSize: key.GetThemeFontSize("font_size")).X;
            float width = Mathf.Clamp(Mathf.Ceil(keyTextWidth) + 8f, 20f, 114f);
            float actionWidth = ExplorationHelpColumnWidth - width - 5f;
            cap.Position = new Vector2(label.Position.X + ExplorationHelpColumnWidth - width, label.Position.Y);
            cap.Size = new Vector2(width, 14f);
            cap.TooltipText = keyTextWidth > width - 6f ? shortcut : string.Empty;
            key.Size = new Vector2(width - 6f, 14f);
            label.Size = new Vector2(actionWidth, 14f);
            float textWidth = label.GetThemeFont("font").GetStringSize(action, fontSize: label.GetThemeFontSize("font_size")).X;
            label.TooltipText = textWidth > actionWidth ? action : string.Empty;
        }
    }

    private void UpdateEncounterBrief(CampaignSiegeBrief? siege, WarSpirit? openingSpirit, CampaignFieldSurvey? survey,
        IReadOnlyList<GeneralSkill>? techniques, bool techniqueOption, bool confirmAuto, bool resolvingAuto)
    {
        if (!ReferenceEquals(_shownSiegeBrief, siege) || !ReferenceEquals(_shownFieldSurvey, survey))
        {
            _promptMap!.Texture = siege?.DrawMap() ?? survey?.DrawMap();
            _shownSiegeBrief = siege;
            _shownFieldSurvey = survey;
        }

        bool showSiege = siege is not null;
        bool showSurvey = !showSiege && survey is not null;
        bool showOpening = !showSiege && openingSpirit is not null;
        _shownOpeningSpirit = openingSpirit;
        _shownTechniques = techniques;
        _shownTechniqueOption = techniqueOption;
        _promptConfirmingAuto = confirmAuto;
        _promptResolvingAuto = resolvingAuto;
        bool showAutoReview = confirmAuto || resolvingAuto;
        bool hasOrders = techniqueOption || _shownPledge.HasValue;
        int width = showSiege || showSurvey || hasOrders ? SiegePromptWidth : PromptWidth;
        int baseHeight = showSiege ? SiegePromptHeight : showSurvey ? SurveyPromptHeight : showOpening ? FieldPromptHeight : PromptHeight;
        if (showAutoReview && showOpening)
        {
            // Use the space freed by the defensive deployment button to keep the field briefing compact.
            baseHeight -= PromptAutoReviewHeight;
        }
        int height = baseHeight + (techniques is { Count: > 0 } ? PromptTechniqueHeight : 0)
            + (showAutoReview ? PromptAutoReviewHeight : hasOrders ? PromptTechniqueChoiceHeight : 0);
        PresentEncounterTechniques(techniques, width, baseHeight - 31);
        if (techniqueOption)
        {
            _promptTechniqueSwap!.Position = new Vector2(12, height - 58);
            _promptTechniqueSwap.Size = new Vector2(_shownPledge.HasValue ? width / 2f - 14 : width - 24, 20);
            _promptTechniqueSwap.Text = Loc.T("출전 기술 고르기") + "  " + Hotkeys.Caption("call.technique");
        }
        if (_shownPledge is { } pledge)
            PresentPledge(pledge, width, height, techniqueOption);
        _prompt!.Position = new Vector2(_prompt.Position.X, Math.Max(4f, (ViewHeight - height) / 2f - 20));
        _prompt.Size = new Vector2(width, height);
        _promptText!.Size = new Vector2(width - 24, 36);
        _promptFight!.Position = new Vector2(12, height - 32);
        _promptAuto!.Position = new Vector2(width / 2f + 2, height - 32);
        _promptCancel!.Position = _promptFight.Position;
        _promptFight.ClipText = _promptAuto.ClipText = true;
        _promptFight.Size = _promptAuto.Size = _promptCancel.Size = new Vector2(width / 2f - 14, 22);
        string fightLabel = Loc.T("직접 지휘");
        _promptFight.Text = fightLabel + "  " + Hotkeys.Caption("call.fight");
        _promptFight.TooltipText = _promptFight.Text;
        _promptCancel.Text = Loc.T("취소") + "  " + Hotkeys.Caption("call.menu");
        _promptAuto.Text = (confirmAuto ? Loc.T("자동 전투 확정") : Loc.T("자동 전투")) + "  " + Hotkeys.Caption("call.auto");
        _promptAuto.TooltipText = confirmAuto ? Loc.T("지금 결과를 계산하고 전투를 끝낸다.") : Loc.T("직접 지휘 없이 전투 결과를 계산한다.");
        _promptAutoProgress!.Visible = resolvingAuto;
        _promptAutoReview!.Visible = showAutoReview;
        if (showAutoReview)
        {
            _promptAutoReview.Position = new Vector2(12, height - 56);
            _promptAutoReview.Size = new Vector2(width - 24, PromptAutoReviewHeight - 2);
            _promptAutoReview.Text = resolvingAuto ? Loc.T("자동 전투 결과를 계산하는 중입니다") : siege switch
            {
                { Attacking: true } => Loc.T("성벽을 공격합니다. 확정하면 승패와 병력 손실이 기록됩니다."),
                { Attacking: false } => Loc.T("성벽을 지킵니다. 확정하면 승패와 병력 손실이 기록됩니다."),
                null => Loc.T("양군이 자동으로 싸웁니다. 확정하면 승패와 병력 손실이 기록됩니다."),
            };
        }
        if (resolvingAuto)
        {
            _promptAutoProgress.Position = new Vector2(12, height - 27);
            _promptAutoProgress.Size = new Vector2(width - 24, 6);
        }
        _promptTitle!.Text = siege is null ? Loc.T("조우!") : siege.Attacking ? Loc.T("공성 공격") : Loc.T("공성 방어");
        if (showAutoReview && _shownPledge is { Selected: not BattlePledge.None } signed)
            _promptTitle.Text += "   " + PledgeName(signed.Selected);
        _promptMap!.Visible = showSiege || showSurvey;
        _promptMap.Size = showSurvey ? Vector2.One * CampaignFieldSurvey.MapSize : new Vector2(CampaignSiegeBrief.MapWidth, CampaignSiegeBrief.MapHeight);
        _promptSurvey!.Visible = showSiege || showSurvey;
        _promptMapLegend!.Visible = showSiege || showSurvey;
        _promptMapLegend.Position = showSurvey ? new Vector2(136, 117) : new Vector2(12, 146);
        _promptMapLegend.Size = new Vector2(showSurvey ? width - 148 : width - 24, showSurvey ? 46 : 12);
        _promptOpeningSpirit!.Visible = showOpening;
        _promptOpeningSpirit.Position = new Vector2(12, showSurvey ? 176 : 64);
        _promptOpeningSpirit.Size = new Vector2(width - 24, 22);
        _promptDefensiveFight!.Visible = showOpening;
        _promptDefensiveFight.Position = new Vector2(12, showSurvey ? 200 : 88);
        _promptDefensiveFight.Size = new Vector2(width - 24, 22);
        if (showOpening)
        {
            _promptOpeningSpirit.Text = CampaignScene.SpiritLine(openingSpirit!);
            _promptOpeningSpirit.TooltipText = _promptOpeningSpirit.Text;
            _promptDefensiveFight.Text = Loc.T("방어선으로 출전") + "  " + Hotkeys.Caption("call.defend");
            _promptDefensiveFight.TooltipText = Loc.T("보병은 적을 마주 보고 한 줄로, 궁병은 그 뒤, 기병은 양 날개에 선다");
        }
        if (siege is not null)
        {
            _promptSurvey.Text = string.Join("\n",
                $"{CampaignScene.TerrainName(siege.Field.Terrain)}, {BattleWeatherFx.NameOf(siege.Weather)}",
                Loc.F("성문 폭 {0}칸, 문루 두께 {1}칸", siege.Works.GateHalfWidth * 2, siege.Works.Thickness),
                Loc.F("성문 내구도 {0}, 망루 {1}개", siege.GateHp, siege.Works.Towers),
                Loc.F("충차 {0}, 공성탑 {1}, 사다리 {2}", siege.Kit.Rams, siege.Kit.Towers, siege.Kit.Ladders));
            string crew = siege.CrewLimit switch
            {
                SiegeCrewLimit.Rations => Loc.T("공격군의 배급 부족으로 공성탑 운용 제한"),
                SiegeCrewLimit.Fatigue => Loc.T("공격군의 피로로 공성탑 운용 제한"),
                SiegeCrewLimit.RationsAndFatigue => Loc.T("공격군의 배급 부족과 피로로 공성탑 운용 제한"),
                _ => string.Empty,
            };
            if (crew.Length > 0)
            {
                _promptSurvey.Text += "\n" + crew;
            }

            _promptMapLegend.Text = Loc.T("회색 성벽, 황색 성문, 파란 수로, 청록 여울");
        }
        else if (showSurvey)
        {
            _promptSurvey.Text = string.Join("\n",
                survey!.Surveyor is { } name ? Loc.F("{0}의 귀환병 약도", name) : Loc.T("지역 주민이 전한 야전 약도"),
                Loc.F("{0}, 은혜 {1}", CampaignScene.TerrainName(survey!.Field.Terrain), survey.Gratitude),
                Loc.T("아군은 약도의 왼쪽에서 출전한다"));
            _promptMapLegend.Text = survey.Field.IsFlat
                ? Loc.T("여울과 은폐 지형이 없는 들판")
                : string.Join("\n", Loc.T("청록 여울, 파랑 물, 황토 고지"), Loc.T("녹색 숲, 회녹색 늪, 연갈색 길"));
        }

        _promptLanguage = Loc.Language;
    }

    private void PresentEncounterTechniques(IReadOnlyList<GeneralSkill>? techniques, int width, int top)
    {
        int count = Math.Min(techniques?.Count ?? 0, _promptTechniques.Length);
        _promptTechniqueTitle!.Visible = count > 0;
        _promptTechniqueTitle.Position = new Vector2(12, top);
        _promptTechniqueTitle.Text = Loc.T("출전 기술");
        float rowWidth = (width - 24f) / Math.Max(1, count);
        for (int i = 0; i < _promptTechniques.Length; i++)
        {
            Label line = _promptTechniques[i];
            GeneralSkillIcon icon = _promptTechniqueIcons[i];
            line.Visible = icon.Visible = i < count;
            if (!line.Visible)
            {
                continue;
            }

            GeneralSkill skill = techniques![i];
            string name = skill.Names.Local();
            string key = KeyBinds.Label(KeyBinds.Of(i == 0 ? GeneralKey.Skill1 : GeneralKey.Skill2));
            float left = 12 + rowWidth * i;
            icon.SetKind(skill.Kind);
            icon.Position = new Vector2(left, top + 11);
            line.Position = new Vector2(left + 15, top + 11);
            line.Size = new Vector2(rowWidth - 21, 13);
            line.Text = $"{key}  {name}";
            line.TooltipText = EncounterTechniqueDetails(skill);
        }
    }

    private static string EncounterTechniqueDetails(GeneralSkill skill)
    {
        string label = skill.Rank > 0 ? Loc.F("‘{0}’ 숙련 {1}단계", skill.Names.Local(), skill.Rank) : skill.Names.Local();
        string details = $"{label}\n{GeneralSkillText.Effect(skill)}\n{GeneralSkillText.Terms(skill)}";
        string flourish = GeneralSkillText.Flourish(skill);
        return flourish.Length > 0 ? $"{details}\n{flourish}" : details;
    }

    private void BuildPrompt()
    {
        _promptShade = new ColorRect
        {
            Color = new Color(UiPalette.Void, 0.33f), Size = new Vector2(ViewWidth, ViewHeight),
            MouseFilter = MouseFilterEnum.Stop, Visible = false,
        };
        AddChild(_promptShade);
        _prompt = Widgets.Panel("panel_title", new Vector2((ViewWidth - PromptWidth) / 2f, (ViewHeight - PromptHeight) / 2f - 20),
            new Vector2(PromptWidth, PromptHeight));
        _prompt.Name = "EncounterPrompt";
        _prompt.MouseFilter = MouseFilterEnum.Stop;
        _prompt.Visible = false;
        AddChild(_prompt);
        _prompt.AddChild(new TextureRect { Texture = UiKit.Icon("sword"), Position = new Vector2(12, 10), MouseFilter = MouseFilterEnum.Ignore });
        _promptTitle = Widgets.Text(Loc.T("조우!"), TextStyle.Title, new Vector2(25, 4), color: UiPalette.Vermilion);
        _promptTitle.Name = "EncounterTitle";
        _prompt.AddChild(_promptTitle);
        _promptText = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 28), new Vector2(PromptWidth - 24, 36));
        _promptText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _prompt.AddChild(_promptText);
        _promptMap = new TextureRect
        {
            Name = "SiegeMap",
            Position = new Vector2(12, 64),
            Size = new Vector2(CampaignSiegeBrief.MapWidth, CampaignSiegeBrief.MapHeight),
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _prompt.AddChild(_promptMap);
        _promptSurvey = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(136, 66), new Vector2(SiegePromptWidth - 148, 78));
        _promptSurvey.Name = "SiegeSurvey";
        _promptSurvey.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _promptSurvey.Hide();
        _prompt.AddChild(_promptSurvey);
        _promptMapLegend = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(12, 146), new Vector2(SiegePromptWidth - 24, 12));
        _promptMapLegend.Hide();
        _prompt.AddChild(_promptMapLegend);
        _promptOpeningSpirit = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 64), new Vector2(PromptWidth - 24, 22), UiPalette.GoldHi);
        _promptOpeningSpirit.Name = "OpeningSpirit";
        _promptOpeningSpirit.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _promptOpeningSpirit.MouseFilter = MouseFilterEnum.Pass;
        _promptOpeningSpirit.Hide();
        _prompt.AddChild(_promptOpeningSpirit);
        _promptAutoReview = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
        _promptAutoReview.Name = "AutoBattleReview";
        _promptAutoReview.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _promptAutoReview.Hide();
        _prompt.AddChild(_promptAutoReview);
        _promptAutoProgress = new ProgressBar
        {
            Name = "AutoBattleProgress",
            Indeterminate = true,
            ShowPercentage = false,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _promptAutoProgress.AddThemeStyleboxOverride("background",
            UiTheme.Flat(UiPalette.Muted.Darkened(0.65f), Colors.Transparent, UiTheme.RadiusSmall, borderWidth: 0));
        _promptAutoProgress.AddThemeStyleboxOverride("fill", UiTheme.Flat(UiPalette.GoldHi, Colors.Transparent, UiTheme.RadiusSmall));
        _prompt.AddChild(_promptAutoProgress);
        _promptTechniqueTitle = Widgets.Text(string.Empty, TextStyle.Muted, Vector2.Zero);
        _promptTechniqueTitle.Hide();
        _prompt.AddChild(_promptTechniqueTitle);
        for (int i = 0; i < _promptTechniques.Length; i++)
        {
            Label line = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
            line.Name = $"EncounterTechnique{i + 1}";
            line.ClipText = true;
            line.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            line.MouseFilter = MouseFilterEnum.Pass;
            line.Hide();
            var icon = new GeneralSkillIcon { Size = new Vector2(12, 12), Visible = false };
            _promptTechniqueIcons[i] = icon;
            _prompt.AddChild(icon);
            _promptTechniques[i] = line;
            _prompt.AddChild(line);
        }

        _promptDefensiveFight = Widgets.Button(string.Empty, new Vector2(12, 88), new Vector2(PromptWidth - 24, 22), icon: "sword");
        _promptDefensiveFight.Name = "DefensiveOpening";
        _promptDefensiveFight.Pressed += () => DefensiveFightPressed?.Invoke();
        _promptDefensiveFight.Hide();
        _prompt.AddChild(_promptDefensiveFight);
        _promptTechniqueSwap = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(PromptWidth - 24, 20));
        _promptTechniqueSwap.Name = "EncounterTechniquePicker";
        _promptTechniqueSwap.Pressed += () => TechniquePressed?.Invoke();
        _promptTechniqueSwap.ClipText = true;
        _promptTechniqueSwap.Hide();
        _prompt.AddChild(_promptTechniqueSwap);
        _promptPledge = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(PromptWidth - 24, 20), icon: "seal", small: true);
        _promptPledge.Name = "EncounterPledge";
        _promptPledge.Pressed += OpenPledge;
        _promptPledge.ClipText = true;
        _promptPledge.Hide();
        _prompt.AddChild(_promptPledge);
        _promptFight = Widgets.Button(string.Empty, new Vector2(12, PromptHeight - 32),
            new Vector2(PromptWidth / 2f - 14, 22), primary: true, icon: "sword");
        _promptFight.Pressed += () => FightPressed?.Invoke();
        _prompt.AddChild(_promptFight);
        _promptCancel = Widgets.Button(string.Empty, _promptFight.Position, _promptFight.Size);
        _promptCancel.FocusMode = FocusModeEnum.All;
        _promptCancel.AddThemeStyleboxOverride("focus", UiTheme.Flat(Colors.Transparent, UiPalette.GoldHi, UiTheme.RadiusSmall, borderWidth: 1));
        _promptCancel.Pressed += () => CancelAutoPressed?.Invoke();
        _prompt.AddChild(_promptCancel);
        _promptCancel.Hide();
        _promptAuto = Widgets.Button(string.Empty, new Vector2(PromptWidth / 2f + 2, PromptHeight - 32),
            new Vector2(PromptWidth / 2f - 14, 22), icon: "play");
        _promptAuto.Pressed += () => AutoPressed?.Invoke();
        _prompt.AddChild(_promptAuto);
    }
}
