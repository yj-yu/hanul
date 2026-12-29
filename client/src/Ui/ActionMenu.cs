using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Shared.Actions;
using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Ui;

/// <summary>
/// Opens on the hero, a person or a place. The context and the conversation stay beside the action list while
/// the player changes categories or types a wish. Every option comes from the action registry.
/// </summary>
public partial class ActionMenu : Control
{
    private const int CardWidth = 268;
    private const int CardHeight = 30;
    private const int Cards = 7;
    private const int ContextWidth = 312;
    private const int PortraitSize = 46;
    private static readonly Vector2 PortraitPosition = new(10, 9);

    private CampaignRun? _run;
    private ActionContext? _context;
    private List<ActionOption> _options = new();
    private List<ActionOption> _shown = new();
    private List<ActionOption> _pageOptions = new();
    private ActionListPage _page;
    private Button? _previousPage;
    private Button? _nextPage;
    private Label? _pageLabel;
    private HashSet<ActionOption> _picks = new();
    private ActionCategory? _category;
    private int _selected;
    private Label? _title;
    private Label? _subtitle;
    private Label? _presence;
    private CampaignRun.PersonContact _personContact;
    private Panel? _contextPanel;
    private Control? _contextFace;
    private Button? _recommendedButton;
    private Label? _listTitle;
    private VBoxContainer? _list;
    private Label? _said;
    private Label? _reply;
    private Label? _replyAction;
    private ActionOption? _replyActionOption;
    private ScrollContainer? _replyScroll;
    private LineEdit? _input;
    private HBoxContainer? _chips;
    private readonly List<(ActionCategory Category, Button Button, Label Count)> _categoryButtons = new();
    private Tween? _tween;
    private string? _lastTopic;
    private int _repeats;
    private int _turns;
    private int _conversationBeganAt = -1;
    private int _orderRequest;
    private double _refreshDelay;
    private int _optionsTick;
    private bool _recommendedView;
    private bool _directSearchView;
    private bool _offeredVerbView;

    /// <summary>Raised with a hotkey id when a chosen option is a key to press; the scene presses it after closing.</summary>
    public event Action<string>? HotkeyChosen;
    internal event Action<RetirementQuote>? RetirementRequested;

    /// <summary>Whether the menu is up.</summary>
    public bool IsOpen => Visible;

    private static TextureRect VenueEmblem(string venue)
    {
        string name = venue switch
        {
            "market" => "silver",
            "smithy" => "hammer",
            "temple" => "pagoda",
            "tavern" => "lantern",
            "alley" => "lamp",
            "school" => "book",
            "yard" or "barracks" => "sword",
            "office" => "seal",
            "wilds" => "sprout",
            _ => "map",
        };
        Texture2D? painted = UiKit.Painted(name);
        Vector2 size = Vector2.One * (painted is null ? 36f : 48f);
        return new TextureRect
        {
            Name = "VenueEmblem",
            Texture = painted ?? UiKit.Icon(name),
            Position = PortraitPosition + (Vector2.One * PortraitSize - size) / 2f,
            Size = size,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
        };
    }

    public override void _Ready()
    {
        Position = Vector2.Zero;
        Size = new Vector2(640, 360);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;

        var dim = new ColorRect { Size = Size, Color = new Color(UiPalette.Void, 0.72f), MouseFilter = MouseFilterEnum.Stop };
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
            {
                Close();
            }
        };
        _backdrop = dim;
        AddChild(dim);

        _contextPanel = Widgets.Panel("panel_title", new Vector2(16, 14), new Vector2(ContextWidth, 290));
        _contextPanel.MouseFilter = MouseFilterEnum.Stop;
        AddChild(_contextPanel);
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(65, 14), new Vector2(ContextWidth - 75, 20), UiPalette.GoldHi);
        _title.ClipText = true;
        _title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _contextPanel.AddChild(_title);
        _subtitle = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(65, 36), new Vector2(ContextWidth - 75, 12));
        _subtitle.ClipText = true;
        _contextPanel.AddChild(_subtitle);
        _presence = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(65, 49), new Vector2(ContextWidth - 75, 12), UiPalette.CreamLo);
        _presence.ClipText = true;
        _presence.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _contextPanel.AddChild(_presence);

        _recommendedButton = Widgets.Button(Loc.T("지금 추천"), new Vector2(10, 65), new Vector2(ContextWidth - 20, 21), icon: "scroll", small: true);
        _recommendedButton.Alignment = HorizontalAlignment.Left;
        _recommendedButton.Pressed += ReturnToRecommendations;
        AddCategoryKey(_recommendedButton, "0", ContextWidth - 20);
        _contextPanel.AddChild(_recommendedButton);

        ActionCategory[] all = Enum.GetValues<ActionCategory>();
        const int categoryWidth = 144;
        for (int i = 0; i < all.Length; i++)
        {
            ActionCategory category = all[i];
            Vector2 at = new(10 + i % 2 * (categoryWidth + 4), 90 + i / 2 * 25);
            Button button = Widgets.Button(ActionText.Category(category), at, new Vector2(categoryWidth, 21), icon: ActionText.Icon(category), small: true);
            button.Alignment = HorizontalAlignment.Left;
            button.Pressed += () => Show(category);
            AddCategoryKey(button, (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), categoryWidth);
            var count = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(categoryWidth - 56, 0), new Vector2(22, 21), align: HorizontalAlignment.Right);
            count.VerticalAlignment = VerticalAlignment.Center;
            button.AddChild(count);
            _contextPanel.AddChild(button);
            _categoryButtons.Add((category, button, count));
        }

        _replyScroll = new ScrollContainer
        {
            Name = "ActionReplyScroll",
            Position = new Vector2(12, 174),
            Size = new Vector2(ContextWidth - 24, 76),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        _contextPanel.AddChild(_replyScroll);
        Widgets.StyleVerticalScroll(_replyScroll);
        var messages = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
        messages.AddThemeConstantOverride("separation", 4);
        _replyScroll.AddChild(messages);
        _said = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _said.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _said.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _said.MaxLinesVisible = 2;
        _said.Hide();
        messages.AddChild(_said);
        _reply = Widgets.Text(string.Empty, TextStyle.Body, Vector2.Zero);
        _reply.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        messages.AddChild(_reply);
        _replyAction = Widgets.Text(string.Empty, TextStyle.Muted, Vector2.Zero);
        _replyAction.Hide();
        messages.AddChild(_replyAction);

        // The list on the right: recommendations, a group, or the answers to a typed wish.
        var side = Widgets.Panel("panel_title", new Vector2(340, 14), new Vector2(CardWidth + 16, 290));
        side.MouseFilter = MouseFilterEnum.Stop;
        _choices = side;
        AddChild(side);
        _listTitle = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(CardWidth - 30, 16), UiPalette.GoldHi);
        _listTitle.ClipText = true;
        side.AddChild(_listTitle);
        side.AddChild(PanelChrome.CloseButton(CardWidth + 16, "Esc", Close));
        _list = new VBoxContainer { Position = new Vector2(8, 30), Size = new Vector2(CardWidth, 254), MouseFilter = MouseFilterEnum.Ignore };
        _list.AddThemeConstantOverride("separation", 4);
        side.AddChild(_list);

        _previousPage = Widgets.Button("<", new Vector2(8, 270), new Vector2(42, 18), small: true, padding: 2);
        _nextPage = Widgets.Button(">", new Vector2(CardWidth - 34, 270), new Vector2(42, 18), small: true, padding: 2);
        _previousPage.TooltipText = "Page Up";
        _nextPage.TooltipText = "Page Down";
        _previousPage.Pressed += () => ChangePage(-1);
        _nextPage.Pressed += () => ChangePage(1);
        _pageLabel = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(52, 271), new Vector2(CardWidth - 88, 16), UiPalette.Muted, HorizontalAlignment.Center);
        _pageLabel.MouseFilter = MouseFilterEnum.Ignore;
        side.AddChild(_previousPage);
        side.AddChild(_nextPage);
        side.AddChild(_pageLabel);

        var talk = Widgets.Panel("panel", new Vector2(16, 308), new Vector2(608, 46));
        talk.MouseFilter = MouseFilterEnum.Stop;
        AddChild(talk);
        _input = new LineEdit
        {
            Position = new Vector2(8, 10),
            Size = new Vector2(592, 26),
            PlaceholderText = string.Empty,
            ClearButtonEnabled = true,
            CaretBlink = true,
        };
        _input.AddThemeStyleboxOverride("normal", UiKit.Box("well", 3));
        _input.AddThemeStyleboxOverride("focus", UiKit.Box("card_selected", 3));
        _input.AddThemeFontOverride("font", PixelFont.Large);
        _input.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize + 1);
        _input.AddThemeColorOverride("font_color", UiPalette.Cream);
        _input.AddThemeColorOverride("font_placeholder_color", UiPalette.Muted);
        _input.TextSubmitted += Ask;
        talk.AddChild(_input);

        // Things the person has most to say about now, one click to say them.
        _chips = new HBoxContainer { Position = new Vector2(10, 258), Size = new Vector2(ContextWidth - 20, 22), MouseFilter = MouseFilterEnum.Ignore };
        _chips.AddThemeConstantOverride("separation", 4);
        _contextPanel.AddChild(_chips);
        BuildHistory(talk);
    }

    /// <summary>Opens the menu on the actor alone, a person (id) or a town place.</summary>
    public void Open(CampaignRun run, int person = -1, string? venue = null, string? ask = null, TownView? street = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        LeaveStreet();
        _orderRequest++;
        CloseHistory(restoreFocus: false);
        _run = run;
        run.WarmSense();
        _context = run.ActionContextFor(person, venue);
        if (_context is null)
        {
            Close();
            return;
        }

        if (street != null && ask == null && _context.Person is { } speaker
            && _context.Actor.Id == run.HeroId && CurrentContact() == CampaignRun.PersonContact.Town
            && street.BeginStreetConversation(speaker.Id))
            _street = street;

        Visible = true;
        _recommendedButton!.Text = _context.Person is null ? Loc.T("지금 추천") : Loc.T("말 걸기");
        UpdateHistoryButton();
        Reload();
        _category = null;
        ResumeConversation();
        _said!.Hide();
        _recalledNews = false;
        SetReply(Greeting());
        _input!.PlaceholderText = Placeholder();
        ShowSuggestions();
        _input!.Text = ask ?? string.Empty;
        ShowRecommended();
        if (_recalledNews) OfferNewsWalk();
        if (!string.IsNullOrWhiteSpace(ask))
        {
            Ask(ask);
        }

        if (!UiFx.Still)
        {
            _tween?.Kill();
            Modulate = new Color(1f, 1f, 1f, 0f);
            _tween = CreateTween();
            _tween.TweenProperty(this, "modulate:a", 1f, UiTheme.Quick);
            for (int i = 0; i < _categoryButtons.Count; i++)
            {
                UiFx.PopIn(_categoryButtons[i].Button, 0.03 * i);
            }
        }

    }

    /// <summary>Puts the caret in the wish box.</summary>
    public void FocusAsk()
    {
        if (_input is { Editable: true } input)
        {
            input.GrabFocus();
        }
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        _orderRequest++;
        CloseHistory(restoreFocus: false);
        _input?.ReleaseFocus();
        Visible = false;
        LeaveStreet();
    }

    /// <summary>Keys while open (the wish box takes its own typing); returns true when the key was the menu's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!Visible)
        {
            return false;
        }

        if (HandleHistoryKey(key))
        {
            return true;
        }

        if (_input is { } input && input.HasFocus())
        {
            if (key.Keycode == Key.Escape)
            {
                input.ReleaseFocus();
                return true;
            }

            return false;
        }

        switch (key.Keycode)
        {
            case Key.Escape:
                Close();
                return true;
            case Key.G when _newsWalk is { Visible: true }:
                if (!key.Echo) TakeNewsWalk();
                return true;
            case Key.Slash:
                FocusAsk();
                return true;
            case >= Key.Key1 and <= Key.Key6:
                var category = _categoryButtons[(int)(key.Keycode - Key.Key1)];
                if (!category.Button.Disabled)
                {
                    Show(category.Category);
                }
                return true;
            case Key.Key0 or Key.Backspace:
                ReturnToRecommendations();
                return true;
            case Key.Pageup:
                ChangePage(-1);
                return true;
            case Key.Pagedown:
                ChangePage(1);
                return true;
            case Key.Up:
                Select(_page.MoveSelection(_selected, -1));
                return true;
            case Key.Down:
                Select(_page.MoveSelection(_selected, 1));
                return true;
            case Key.Enter or Key.KpEnter or Key.E:
                if (_page.SelectedItem(_shown, _selected) is { } selected)
                {
                    Run(selected);
                }

                return true;
            default:
                return true;
        }
    }

    private static void AddCategoryKey(Button button, string key, float width)
    {
        button.ExpandIcon = true;
        button.AddThemeConstantOverride("icon_max_width", 12);
        button.SetDeferred(Control.PropertyName.Size, new Vector2(width, 21));
        var shortcut = Widgets.Text($"[{key}]", TextStyle.Muted, new Vector2(width - 28, 0), new Vector2(20, 21), align: HorizontalAlignment.Right);
        shortcut.VerticalAlignment = VerticalAlignment.Center;
        button.AddChild(shortcut);
    }

    private void SetReply(string text)
    {
        ClearNewsWalk();
        _reply!.Text = text;
        _reply.Visible = _street?.ShowSpokenReply(text) != true;
        _contextPanel!.AccessibilityDescription = _reply.Visible ? string.Empty : text;
        ClearReplyAction();
        _replyScroll!.ScrollVertical = 0;
    }

    private void ClearReplyAction()
    {
        _replyActionOption = null;
        _replyAction!.Hide();
    }

    public override void _Process(double delta)
    {
        if (!Visible || _run is null || _context is null) return;
        if (_street != null && !_street.AdvanceStreetConversation((float)delta))
        {
            Close();
            return;
        }
        if (_road != null)
        {
            FollowRoadSpeaker();
            if (!Visible) return;
        }
        if (_streetOrder != null) ResolveStreetOrder();
        if (_street != null) FitStreetContext();
        if (_run.World.Tick == _optionsTick) return;
        _refreshDelay -= delta;
        if (_refreshDelay > 0) return;
        _refreshDelay = 0.5;

        var fresh = _run.ActionContextFor(_context.Person?.Id ?? -1, _context.Venue);
        if (fresh is null || fresh.Actor.Id != _context.Actor.Id || fresh.Person?.Id != _context.Person?.Id
            || fresh.Person is { IsAlive: false })
        {
            Close();
            return;
        }
        _context = fresh;
        var contact = CurrentContact();
        bool changedContact = contact != _personContact;
        var options = OfferedOptions(fresh, contact);
        _optionsTick = _run.World.Tick;
        if (changedContact || !_options.SequenceEqual(options))
        {
            Reload(options);
            RefreshList();
        }
        else if (fresh.Person is not null)
        {
            PresentContact(contact);
        }

        if (changedContact)
        {
            ResumeConversation();
            _said!.Hide();
            _recalledNews = false;
            SetReply(Greeting());
            if (_recalledNews) OfferNewsWalk();
            ShowSuggestions();
            _input!.PlaceholderText = Placeholder();
        }
    }

    private void Reload(List<ActionOption>? options = null)
    {
        if (_run is null || _context is null)
        {
            return;
        }

        // The person may have walked off or the hero's purse changed: ask the registry again.
        _context = _run.ActionContextFor(_context.Person?.Id ?? -1, _context.Venue) ?? _context;
        _optionsTick = _run.World.Tick;
        PresentContact(CurrentContact());
        _options = options ?? OfferedOptions(_context, _personContact);
        Character actor = _context.Actor;
        Character? other = _context.Person;
        _title!.Text = other is not null ? other.Shown() : _context.Venue is { } venue ? LifeText.Venue(venue) : actor.Shown();
        _subtitle!.Text = other is not null
            ? $"{PeopleText.Post(other.Post)}    {_run.CultureName(other.Culture)}"
            : Loc.F("은 {0}    명성 {1}    시름 {2}", actor.Silver, actor.Fame, actor.Stress);
        if (_contextFace is { } previousFace)
        {
            _contextPanel!.RemoveChild(previousFace);
            previousFace.QueueFree();
        }

        _contextFace = other is null && _context.Venue is { } place
            ? VenueEmblem(place)
            : Widgets.Portrait(FaceArt.ForHud(PortraitArt.ForCharacter(_run.World, other ?? actor, _run.HeroId, 64)),
                PortraitSize, other is null ? UiPalette.Gold : UiPalette.Jade, PortraitPosition, maxHeight: PortraitSize, animate: false);
        _contextFace.MouseFilter = MouseFilterEnum.Ignore;
        _contextPanel!.AddChild(_contextFace);

        int slot = 0;
        foreach ((ActionCategory category, Button button, Label count) in _categoryButtons)
        {
            int open = _options.Count(o => o.Open && o.Entry.Category == category);
            button.Visible = open > 0;
            if (button.Visible)
            {
                button.Position = new Vector2(10 + slot % 2 * 148, 90 + slot / 2 * 25);
                slot++;
            }
            count.Text = open.ToString(System.Globalization.CultureInfo.InvariantCulture);
            count.Visible = open > 0;
            button.Disabled = open == 0;
            button.TooltipText = Loc.F("지금 가능한 행동 {0}가지", open);
        }
    }

    private CampaignRun.PersonContact CurrentContact()
    {
        if (_run is not { } run || _context?.Person is not { } other) return CampaignRun.PersonContact.Away;
        return run.BesideGate(_context.Actor, other)
            ? CampaignRun.PersonContact.Road : run.ContactWith(_context.Actor, other);
    }

    private List<ActionOption> OfferedOptions(ActionContext context, CampaignRun.PersonContact contact) =>
        _run!.Advisor.Options(context).Where(o => o.Open && _run.CanOffer(o.Entry) && CanUseOption(context, contact, o)).ToList();

    private static bool CanUseOption(ActionContext context, CampaignRun.PersonContact contact, ActionOption option) =>
        context.Person is null || contact == CampaignRun.PersonContact.Town
        || contact == CampaignRun.PersonContact.Road && option.RoadFood.HasValue;

    private void PresentContact(CampaignRun.PersonContact contact)
    {
        _personContact = contact;
        Character? other = _context?.Person;
        _presence!.Visible = other is not null;
        bool canSpeak = other is null || contact != CampaignRun.PersonContact.Away;
        _recommendedButton!.Visible = canSpeak && _road == null;
        _input!.Editable = canSpeak;
        _input.Visible = canSpeak;
        if (!canSpeak)
        {
            _input.ReleaseFocus();
        }

        if (other is null || _run is null)
        {
            return;
        }

        Character actor = _context!.Actor;
        string availability = contact switch
        {
            CampaignRun.PersonContact.Town => Loc.F("{0}에서 만남", _run.RegionName(_run.World.LocationOf(actor))),
            CampaignRun.PersonContact.Companion => Loc.T("곁에서 동행 중"),
            CampaignRun.PersonContact.Road => Loc.T("길에서 마주침"),
            _ => Loc.T("지금은 곁에 없다"),
        };
        BondKind bond = _run.World.BondOf(actor, other);
        string relationship = bond != BondKind.None ? SoulText.Bond(bond) : other.RelationWith(actor.Id) switch
        {
            >= 40 => Loc.T("우호적"),
            <= -40 => Loc.T("경계하는 사이"),
            _ => SoulText.Bond(BondKind.None),
        };
        _presence.Text = $"{availability} / {relationship}";
        _presence.TooltipText = _presence.Text;
        _presence.MouseFilter = MouseFilterEnum.Pass;
    }

    private string Greeting()
    {
        if (_context?.Person is { } other)
        {
            if (_personContact == CampaignRun.PersonContact.Away)
            {
                return Loc.T("다시 만나면 말을 걸 수 있다.");
            }

            Character actor = _context.Actor;
            Memory? personalMemorial = _run is { } visit && visit.World.RememberedMemorial(other.Id, actor.Id, days: 30) is { } memory
                && !visit.ConversationsWith(actor.Id, other.Id).Any(turn => turn.Tick / CampaignWorld.TicksPerDay > memory.Day) ? memory : null;
            if (_run is { } run && actor.TravelTo < 0)
            {
                int town = run.World.LocationOf(actor);
                if (town >= 0 && run.StationaryTownOf(other) == town)
                {
                    if (run.HeroMode && run.StationaryTownOf(actor) == town
                        && run.SagaGreetingsAt(town).TryGetValue(other.Id, out var greeting))
                    {
                        return $"“{greeting.Local()}”";
                    }

                    if (_personContact == CampaignRun.PersonContact.Town
                        && run.World.FavorProvisionsFrom(actor, other) > 0)
                    {
                        return Loc.T("“먼 길을 가시나 봅니다. 지난번에 도와주신 일이 마음에 걸려서요. 길에서 드실 걸 좀 챙겨 두었어요.”");
                    }

                    if (_personContact == CampaignRun.PersonContact.Town
                        && run.World.PersonalSupportAskedOf(actor, other) is { } request)
                    {
                        return request.Silver > 0
                            ? Loc.F("“생활비가 은 {0}푼쯤 모자라오. 조금 보태 줄 수 있겠소?”", request.Silver)
                            : Loc.T("“잠깐 내 이야기 좀 들어주시겠소? 혼자 생각하다 보니 마음이 영 답답해서.”");
                    }

                    if (run.World.RecentGuidedHomecoming(other.Id, actor.Id, town) is not null)
                    {
                        return Loc.T("“알려 주신 길을 따라 무사히 집에 돌아왔어요. 여기서 다시 뵙네요.”");
                    }

                    if (run.World.RecentMarketReliefWitness(other.Id, town, actor.Id) is { } relief)
                    {
                        return $"“{SoulText.MarketReliefGreeting(relief, actor.Id)}”";
                    }

                    if (_options.Any(option => option.FoodReunion.HasValue))
                        return Loc.T("“잠깐만요. 그날 길에서 밥을 나눠 주셨죠? 장터에 닿으면 꼭 다시 뵙고 싶었어요.”");

                    if (_options.FirstOrDefault(option => option.RoadDirections.HasValue)?.RoadDirections is { } reunion)
                        return Loc.F("“{0}에는 무사히 다녀오셨어요? 그 길이 영 마음에 걸렸거든요.”", run.RegionName(reunion.Destination));

                    if (run.World.RemembersRoadGreeting(other.Id, actor.Id))
                    {
                        return Loc.F("{0}: 길에서 뵌 분이군요. 여기서 또 만나네요.", other.Shown());
                    }

                    if (personalMemorial is null && HouseWeddingGreeting(run, actor, other) is { } marriedGreeting)
                        return marriedGreeting;

                    if (_personContact == CampaignRun.PersonContact.Town && run.World.HouseTruceEndOf(actor, other) > 0)
                    {
                        return run.World.HouseMeetingWith(actor, other) is { Kind: "house_truce_review" }
                            ? Loc.T("“곧 약속한 날이 끝납니다. 그 뒤에는 서로 어떻게 지내면 좋겠습니까?”")
                            : Loc.T("“우리 집안이 한 약속은 기억하고 있습니다. 지난 일은 오늘 꺼내지 맙시다.”");
                    }

                    if (_personContact == CampaignRun.PersonContact.Town && SoulText.HouseSupportGreeting(run, other, actor) is { } gratitude)
                    {
                        return $"“{gratitude}”";
                    }

                    if (_personContact == CampaignRun.PersonContact.Town && personalMemorial is null
                        && run.World.InheritedMemorialFor(other, actor) is { } inherited)
                    {
                        string fallen = run.PersonName(inherited.Fallen);
                        return inherited.Included
                            ? Loc.F("“어른들에게 들었어요. 댁에서 {0}의 이름을 기억해 주셨다지요.”", fallen)
                            : Loc.F("“어른들이 그날 {0}의 이름을 기다렸다고 했습니다. 끝내 불리지 않았지요.”", fallen);
                    }

                    if (_personContact == CampaignRun.PersonContact.Town && personalMemorial is null
                        && HousePeaceGreeting(run, actor, other) is { } peaceGreeting)
                        return peaceGreeting;

                    if (_personContact == CampaignRun.PersonContact.Town && personalMemorial is null
                        && run.World.HouseMeetingWith(actor, other) is { } meeting)
                    {
                        return meeting.Tie.Regard < 0
                            ? Loc.T("“댁의 어른들은 그날 일을 어떻게 말씀하시던가요?”")
                            : Loc.T("“어릴 때 댁 이야기를 들었습니다. 두 집안이 어려울 때 서로 의지했다지요.”");
                    }
                }
            }

            if (_run is { } memorialRun && personalMemorial is { } memorial)
            {
                string fallen = memorialRun.PersonName(memorial.Value);
                return memorial.Kind switch
                {
                    MemoryKind.HonoredMyFallen => Loc.F("“{0}의 이름을 불러 주셨지요. 그 일은 잊지 않겠습니다.”", fallen),
                    MemoryKind.HeardMyFallenHonored => Loc.F("“장터에서 위령제 이야기를 들었어요. {0}도 함께 기려 주셨다지요. 이제야 그날 일을 집에서 이야기할 수 있겠어요.”", fallen),
                    _ => Loc.F("“{0}도 그 싸움터에서 죽었소. 우리 쪽 이름은 하나도 부르지 않더군요.”", fallen),
                };
            }

            if (_personContact is not CampaignRun.PersonContact.Town && _run is { } family
                && HouseWeddingGreeting(family, actor, other) is { } weddingGreeting)
                return weddingGreeting;

            if (_run is { } meetingRun && meetingRun.World.RememberedSpoils(other.Id, actor.Id) is { } spoils
                && meetingRun.World.Day - spoils.Day <= SpoilsConversationDays
                && !meetingRun.ConversationsWith(actor.Id, other.Id).Any(turn => turn.Tick / CampaignWorld.TicksPerDay > spoils.Day))
            {
                return spoils.Kind switch
                {
                    MemoryKind.SpoilsCaredForTroops => Loc.T("“지난 싸움 뒤에 병사들부터 챙기셨지요. 저도 그 자리에 있었습니다.”"),
                    MemoryKind.SpoilsKeptAuthority => Loc.T("“지난번에 몫을 남겨 두셨지요. 다음 출전에 쓸 은도 있어야 하니까요.”"),
                    MemoryKind.SpoilsSpentTooFreely => Loc.T("“그날은 다들 좋아했지요. 그래도 다음 싸움에 쓸 몫은 남겨 두셨으면 합니다.”"),
                    _ => Loc.T("“지난번 전리품 말입니다. 목숨을 건 병사들 몫이 너무 적지 않았습니까?”"),
                };
            }

            if (_run is { } news && _personContact == CampaignRun.PersonContact.Town
                && news.World.SharedMemorialHeardAt(actor.Id, news.World.LocationOf(other)) is { } rite
                && !news.ConversationsWith(actor.Id, other.Id).Any(turn => turn.Tick / CampaignWorld.TicksPerDay >= rite.Day))
            {
                return Loc.F("“{0}에서 양편의 이름을 불러 주셨다지요. 여기 장터까지 그 이야기가 돌더군요.”",
                    news.RegionName(rite.Region));
            }

            if (_run?.CompanyGreeting(actor, other) is { } answer) return answer;

            // Named townsfolk speak here. Keep their usual choices and
            // any interrupted conversation when they take over a cart.
            if (_personContact == CampaignRun.PersonContact.Town && personalMemorial is null
                && _run is { } visitRun && visitRun.HeroId == actor.Id
                && visitRun.MarketGrain(visitRun.World.LocationOf(actor)) is { } crew
                && (other.Id == crew.Giver || other.Id == crew.Receiver)
                && visitRun.StationaryTownOf(other) == crew.Town
                && _street?.SpokenIntroduction(other.Id) == null && visitRun.OngoingConversation(actor.Id) != other.Id
                && !visitRun.ConversationsWith(actor.Id, other.Id).Any(turn => turn.Tick >= crew.Start))
            {
                string mate = visitRun.PersonName(other.Id == crew.Giver ? crew.Receiver : crew.Giver);
                string line = Loc.F(visitRun.World.Tick < crew.Until
                    ? "성문에 두고 간 쌀은 {0} 제가 나르고 있어요."
                    : "성문에 두고 간 쌀은 {0} 제가 장터에 옮겨 뒀어요.", PeopleText.With(mate));
                return $"“{line}”";
            }

            int relation = other.RelationWith(actor.Id);
            if (_run is { } campaign && HasRecentReunion(campaign, actor, other))
            {
                return relation switch
                {
                    >= 40 => Loc.T("“다시 뵈니 반갑소. 지난번에 나눈 말이 생각나는군요.”"),
                    <= -40 => Loc.T("“또 찾아왔소? 이번엔 무슨 일이오?”"),
                    _ => Loc.T("“지난번에 뵌 분이군요. 오늘은 무슨 일로 오셨소?”"),
                };
            }

            if (_street != null && StreetGreeting() is { } localGreeting)
                return localGreeting;

            return relation switch
            {
                >= 40 => Loc.T("“마침 잘 오셨소. 요즘은 어떻게 지내시오?”"),
                <= -40 => Loc.T("“무슨 일로 날 찾으셨소?”"),
                _ => Loc.T("“반갑소. 무슨 일로 오셨소?”"),
            };
        }

        return _context?.Venue is { } venue ? Loc.F("{0}에서 무엇을 할까?", LifeText.Venue(venue)) : Loc.T("이제 무엇을 할까?");
    }

    private static string? HousePeaceGreeting(CampaignRun run, Character actor, Character other)
    {
        if (!actor.IsAdultAt(run.World.Day, run.World.DaysPerYear) || !other.IsAdultAt(run.World.Day, run.World.DaysPerYear)
            || run.World.HousePeaceBetween(actor, other) is not { } account)
            return null;

        string town = run.RegionName(account.Peace.Region);
        bool guarded = other.RelationWith(actor.Id) <= -20;
        if (!account.FeudDay.HasValue && !guarded && run.World.SoulOf(other.Id)?.Memories.LastOrDefault(memory =>
                (memory.Kind is MemoryKind.BackedHeirUnderHousePeace or MemoryKind.BackedHeirWhoHeardBothHouses)
                && memory.Other == actor.Id && memory.Value == account.Peace.Day)
                is { Kind: MemoryKind.BackedHeirUnderHousePeace or MemoryKind.BackedHeirWhoHeardBothHouses } backing
            && !run.ConversationsWith(actor.Id, other.Id).Any(turn => turn.Tick / CampaignWorld.TicksPerDay >= backing.Day))
            return Loc.T(backing.Kind == MemoryKind.BackedHeirWhoHeardBothHouses
                ? "“상속받던 날 우리 집 이야기도 해 주셨지요. 그 말을 듣고 댁 편에 서기로 했습니다.”"
                : "“그날 댁의 상속에 힘을 보탠 건, 어른들이 어렵게 맺은 약속을 저도 지키고 싶어서였소.”");
        if (!account.FeudDay.HasValue && !guarded && run.World.SoulOf(other.Id)?.Memories.Any(m =>
            m.Kind == MemoryKind.SharedHousePeaceMeal && m.Other == actor.Id && m.Value == account.Peace.Day) == true)
            return Loc.T("“지난번에 같이 밥 먹었죠. 어른들도 처음엔 이렇게 마주 앉았겠지요.”");
        if (run.ConversationsWith(actor.Id, other.Id).Any(turn =>
            turn.Tick / CampaignWorld.TicksPerDay >= (account.FeudDay ?? account.Peace.Day)))
            return null;
        if (account.FeudDay.HasValue)
            return guarded
                ? Loc.F("“{0}에서 화해한 이야기는 들었습니다. 그 뒤에 무슨 일이 있었는지도 잊지 않았고요.”", town)
                : Loc.F("“우리 두 집안이 {0}에서 한 번 화해했지요. 이번에도 서로의 말을 들어 볼 수 있을까요?”", town);
        if (guarded)
            return Loc.F("“두 집안이 {0}에서 화해한 건 알고 있습니다. 오늘은 무슨 일로 오셨습니까?”", town);
        return other.Id == account.Peace.DelegateA || other.Id == account.Peace.DelegateB
            ? Loc.F("“{0}에서 화해한 뒤로 마음이 한결 놓였습니다. 댁에서도 그렇게 느끼십니까?”", town)
            : Loc.F("“어른들이 {0}에서 두 집안이 화해한 이야기를 해 주셨어요. 덕분에 이렇게 인사도 나누네요.”", town);
    }

    private static string? HouseWeddingGreeting(CampaignRun run, Character actor, Character spouse)
    {
        if (run.World.RememberedHouseWedding(spouse, actor) is not { } account
            || run.ConversationsWith(actor.Id, spouse.Id).Any(turn =>
                turn.Tick / CampaignWorld.TicksPerDay > (account.FeudDay ?? account.Wedding.Day)))
            return null;

        return FreeTalk.Answer(run.World, "house_wedding", spouse, actor) is { } reply
            ? $"“{LifeText.Said(run, reply.Line, reply.Memory, spouse, actor, run.World.LocationOf(spouse))}”"
            : null;
    }

    private void ReturnToRecommendations()
    {
        _orderRequest++;
        ShowRecommended();
    }

    private void ShowRecommended() => ShowRecommended(selectFirst: true);

    private void ShowRecommended(bool selectFirst)
    {
        if (_run is null || _context is null)
        {
            return;
        }

        _category = null;
        List<ActionOption> picks;
        if (_context.Person is not null)
        {
            picks = ActionAdvisor.ConversationStarters(_context, _options);
            // Keep a free greeting selected. Never displace a personal request
            // or arm a paid invitation when the player just opens a conversation.
            if (_options.FirstOrDefault(o => o.Entry.Builtin?.Verb == "hire_companion") is { } invitation)
            {
                if (picks.Count == 0)
                {
                    picks.Add(invitation);
                    selectFirst = false;
                }
                else if (picks[0].Entry.Key == "core:interaction/chat")
                {
                    int advice = picks.FindIndex(o => o.Entry.Key == "core:interaction/ask_advice");
                    if (advice >= PageCapacity - 2 && picks.Count >= PageCapacity) picks.RemoveAt(advice);
                    picks.Insert(1, invitation);
                }
            }
        }
        else
        {
            // Rank only currently offered actions, without filling spare slots with
            // actions the advisor would not recommend.
            picks = _run.Advisor.Recommended(_context, _options, 4);
        }
        _picks = _context.Person is null ? picks.ToHashSet() : new();
        string heading = _personContact == CampaignRun.PersonContact.Away && _context.Person is not null
            ? Loc.T("교류")
            : _recommendedButton!.Text;
        Fill(heading, picks, selectFirst, recommended: true);
    }

    private bool IsPersonalSupport(ActionEntry entry) =>
        ActionAdvisor.IsPersonalSupport(_run!.World, entry);

    private void Show(ActionCategory category, bool selectFirst = true, int requestedPage = 0)
    {
        _orderRequest++;
        _category = category;
        _picks = _run!.Advisor.CategoryHighlights(_context!, _options, _category).ToHashSet();
        Fill(ActionText.Category(category), _options.Where(o => o.Entry.Category == category).ToList(),
            selectFirst, requestedPage: requestedPage);
    }

    private async void AskMind(CampaignRun run, string text, int request, int actor)
    {
        int faction = run.OrderFaction;
        (List<string> generals, List<string> places) = run.OrderWords();
        string? restated = await CampaignRun.Mind.RestateOrdersAsync(text, generals, places, Loc.IsEnglish, CancellationToken.None);
        if (restated is null || !IsInstanceValid(this) || !Visible || run != _run || request != _orderRequest
            || faction != run.OrderFaction || run.Actor?.Id != actor)
        {
            return;
        }

        if (run.GiveRestatedOrders(restated) is { } ordered && _reply is not null)
        {
            SetReply(Loc.F("명령을 내렸다: {0}", ordered));
            GameAudio.Play("bookFlip1", -10f, 100);
        }
    }

    private static string QuotedSearch(string text) => Loc.IsEnglish ? $"“{text}”" : $"「{text}」";

    private void Ask(string text)
    {
        if (_run is null || _context is null || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (_context.Person is not null && CurrentContact() == CampaignRun.PersonContact.Away)
        {
            RefreshUnavailablePerson();
            return;
        }

        int request = ++_orderRequest;
        _input?.ReleaseFocus();
        _said!.Text = QuotedSearch(ShortQuestion(text));
        _said.Visible = _context.Person is not null;
        if (_run.GiveOrders(text, out bool prohibited) is { } ordered)
        {
            // A sentence that names a place or an army and says what to do is an order, not a wish.
            SetReply(Loc.F("명령을 내렸다: {0}", ordered));
            GameAudio.Play("bookFlip1", -10f, 100);
            return;
        }

        if (prohibited && _context.Person is null)
        {
            SetReply(Loc.T("군에 새 명령을 내리지 않았다."));
            _input!.Text = string.Empty;
            ShowRecommended(selectFirst: false);
            return;
        }

        List<ActionMatch> matches = _run.Search.Search(text, _options, Cards);
        if (_context.Person is { } other && TalkTo(other, text, matches))
        {
            return;
        }

        ShowSearchResults(text, matches);
        if (_context.Person is null && _run.OrderFaction >= 0 && CampaignRun.Mind.HasModel)
        {
            AskMind(_run, text, request, _context.Actor.Id);
        }
    }

    private void ShowSearchResults(string text, List<ActionMatch> matches)
    {
        ActionCatalog catalog = _run!.Advisor.Catalog;
        float[] intents = _run.Search.IntentScores(text);
        // A wish with no matching action may show advice, but must not arm unrelated work for Enter.
        var (best, selectFirst) = ActionSearch.PresentationFor(intents, _options, matches);
        if (!selectFirst)
        {
            bool wantsSomeone = best >= 0 && intents[best] >= ActionSearch.Floor && catalog.Entries.Any(e => e.Target == ActionTarget.Person && e.Intents.Contains(best));
            SetReply(wantsSomeone && _context!.Person is null
                ? Loc.F("「{0}」은 사람에게 하는 일이다. 마을에서 상대를 눌러 보자.", catalog.Intents[best].Names.Local())
                : Loc.T("딱 맞는 일은 모르겠다. 대신 지금 할 만한 일은 이렇다."));
            ShowRecommended(selectFirst: selectFirst);
            return;
        }

        ActionMatch top = matches[0];
        SetReply(top.Intent >= 0
            ? Loc.F("「{0}」 쪽이구나. 이런 일이 있다.", catalog.Intents[top.Intent].Names.Local())
            : Loc.F("「{0}」 같은 일을 말하는구나.", top.Option.Entry.Names.Local()));

        _category = null;
        _picks = new HashSet<ActionOption>();
        Fill(QuotedSearch(text.Trim()), matches.Select(m => m.Option).ToList(), selectFirst: selectFirst,
            directSearch: _context!.Person is null);
        GameAudio.UiConfirm();
    }

    /// <summary>
    /// Words typed to a person are first taken as speech: the closest topic is found and the person answers as
    /// themselves. A topic that leads to an interaction (a drink, an insult) puts that card first, ready for Enter.
    /// Words that plainly ask for something to do rather than say go on to the action search.
    /// </summary>
    private bool TalkTo(Character other, string text, List<ActionMatch> matches)
    {
        FreeTalk talk = _run!.Talk;
        TopicMatch heard = talk.Understand(text);
        TopicDef? topic = heard.Topic;
        if (topic is null && matches.Count > 0 && matches[0].Score >= 0.5f)
        {
            return false;
        }

        if (topic is not null && topic.Interaction is null && matches.Count > 0 && matches[0].Intent >= 0 && matches[0].Score > heard.Score + 0.1f)
        {
            return false;
        }

        return AnswerTopic(other, text, topic, matches);
    }

    private bool AnswerTopic(Character other, string text, TopicDef? topic, IReadOnlyList<ActionMatch> matches)
    {
        if (_run is null || _context is null)
        {
            return false;
        }

        if (CurrentContact() == CampaignRun.PersonContact.Away)
        {
            RefreshUnavailablePerson();
            return true;
        }

        if (_conversationBeganAt >= 0 && _run.World.Tick - _conversationBeganAt >= RecentConversationTicks)
        {
            ResumeConversation();
        }

        string name = topic?.Name ?? FreeTalk.Unclear;
        _repeats = name == _lastTopic && topic is not null ? _repeats + 1 : 0;
        _lastTopic = name;
        string said = _repeats >= 2 ? FreeTalk.Repeat : name;
        Character me = _context!.Actor;
        _turns++;
        if (FreeTalk.Answer(_run.World, said, other, me, _turns) is not { } pick)
        {
            return false;
        }

        string line = LifeText.Said(_run, pick.Line, pick.Memory, other, me, _run.World.LocationOf(other));
        string speaker = other.Shown();
        _street?.RespondInStreet(true);
        SetReply($"“{line}”");
        _run.RememberConversation(me.Id, other.Id, speaker, text, line);
        if (_conversationBeganAt < 0)
        {
            _conversationBeganAt = _run.World.Tick;
        }
        if (said != FreeTalk.Repeat && topic?.Interaction is { } interaction && Leads(interaction) is { } option)
        {
            _category = null;
            _picks = new HashSet<ActionOption> { option };
            Fill(QuotedSearch(text.Trim()), new[] { option }.Concat(matches.Select(m => m.Option).Where(o => o != option)).Take(Cards).ToList());
            // The prompt belongs to this particular armed card, not to the reply forever.
            _replyActionOption = option;
            _replyAction!.Text = $"Enter  {option.Entry.Names.Local()}";
            _replyAction.Show();
        }
        else
        {
            // A conversational reply is not an invitation to run the previous action with Enter.
            ShowRecommended(selectFirst: false);
        }

        _input!.Text = string.Empty;
        _input.PlaceholderText = Placeholder();
        ShowSuggestions();
        GameAudio.Play(topic is null ? "error_001" : "select_001", -14f, 100);
        return true;
    }

    /// <summary>The option of the interaction a topic leads to, if the person in view offers it.</summary>
    private ActionOption? Leads(string interaction)
    {
        foreach (ActionOption option in _options)
        {
            if (option.Entry.Kind == ActionKind.Interaction && option.Entry.Index < _run!.World.InteractionList.Count
                && _run.World.InteractionList[option.Entry.Index].Id.Name == interaction)
            {
                return option;
            }
        }

        return null;
    }

    /// <summary>
    /// Chips under the ring with a person in view: a way of saying each topic they have most to say about now (a fresh
    /// grief, an aim, a faith), and greetings when nothing stands out. A click says it.
    /// </summary>
    private void ShowSuggestions()
    {
        if (_chips is null)
        {
            return;
        }

        foreach (Node child in _chips.GetChildren())
        {
            _chips.RemoveChild(child);
            child.QueueFree();
        }

        if (_run is null || _context?.Person is not { } other || _personContact == CampaignRun.PersonContact.Away)
        {
            return;
        }

        foreach (TopicDef topic in SuggestedTopics(other))
        {
            IReadOnlyList<string> ways = Loc.IsEnglish ? topic.Examples.En : topic.Examples.Ko;
            if (ways.Count == 0)
            {
                continue;
            }

            // A different way of saying it each turn, so the chips read like a person's own words.
            string words = ways[(_turns + topic.Name.Length) % Math.Min(ways.Count, 6)];
            Button chip = Widgets.Button(words, Vector2.Zero, new Vector2(0, 18), small: true);
            ClipTips.Inline(chip, this, words);
            chip.ClipText = true;
            chip.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            chip.CustomMinimumSize = new Vector2(40, 18);
            chip.Pressed += () =>
            {
                _orderRequest++;
                _said!.Hide();
                AnswerTopic(other, words, topic, Array.Empty<ActionMatch>());
            };
            _chips.AddChild(chip);
            if (!UiFx.Still)
            {
                UiFx.PopIn(chip, 0.04 * _chips.GetChildCount());
            }
        }
    }

    private List<TopicDef> SuggestedTopics(Character other)
    {
        Character actor = _context!.Actor;
        var topics = _run!.Talk.Suggest(_run.World, other, actor, 5)
            .Where(topic => topic.Name != _lastTopic && (topic.Name != "spouse" || actor.Spouse != other.Id))
            .Take(3).ToList();
        foreach (string name in new[] { "how_are_you", "aim", "drink" })
        {
            if (topics.Count < 3 && name != _lastTopic && _run.Talk.Find(name) is { } extra && !topics.Contains(extra))
            {
                topics.Add(extra);
            }
        }

        return topics;
    }

    /// <summary>The wish box's hint: with a person in view, a few things they have most to say about now.</summary>
    private string Placeholder()
    {
        if (_run is null || _context?.Person is not { } other)
        {
            return Loc.T("하고 싶은 일을 말로 적어 보세요 (예: 돈 좀 벌고 싶어, 술 한잔, 결혼하고 싶다), Enter");
        }

        if (_personContact == CampaignRun.PersonContact.Away)
        {
            return Loc.T("지금은 곁에 없다");
        }

        var hints = SuggestedTopics(other)
            .Select(t => Loc.IsEnglish ? t.Examples.En.FirstOrDefault() : t.Examples.Ko.FirstOrDefault())
            .OfType<string>().Where(h => h.Length > 0).ToList();
        if (hints.Count == 0)
        {
            hints = Loc.IsEnglish ? new List<string> { "how are you", "what's your dream", "fancy a drink" } : new List<string> { "요즘 어떻게 지내시오?", "꿈이 뭐요?", "술 한잔 하시겠소?" };
        }

        return Loc.F("{0}에게 말을 걸어 보세요 (예: {1}), Enter", other.Shown(), string.Join(" / ", hints));
    }

    internal void ShowOfferedVerb(string verb)
    {
        if (_options.FirstOrDefault(option => option.Entry.Builtin?.Verb == verb) is not { } option)
        {
            Close();
            return;
        }

        _category = null;
        _picks.Clear();
        Fill(ActionText.Category(option.Entry.Category), new List<ActionOption> { option }, offeredVerb: true);
    }

    private void Fill(string title, List<ActionOption> options, bool selectFirst = true, bool recommended = false,
        int requestedPage = 0, bool directSearch = false, bool offeredVerb = false)
    {
        ClearReplyAction();
        _recommendedView = recommended;
        _directSearchView = directSearch;
        _offeredVerbView = offeredVerb;
        _recommendedButton!.AddThemeStyleboxOverride("normal", UiKit.Box(recommended ? "button_selected" : "button"));
        foreach ((ActionCategory category, Button button, Label _) in _categoryButtons)
        {
            bool selected = _category == category;
            button.AddThemeStyleboxOverride("normal", UiKit.Box(selected ? "button_selected" : "button"));
            button.AddThemeColorOverride("font_color", selected ? UiPalette.GoldHi : UiPalette.Cream);
        }

        _listTitle!.Text = title;
        _pageOptions = options;
        RenderPage(requestedPage, selectFirst);
    }

    private void ChangePage(int delta)
    {
        ActionListPage next = ActionListPage.Create(_pageOptions.Count, PageCapacity, _page.Index + delta);
        if (next.Index != _page.Index)
        {
            RenderPage(next.Index);
        }
    }

    private void RenderPage(int index, bool selectFirst = true)
    {
        _page = ActionListPage.Create(_pageOptions.Count, PageCapacity, index);
        VBoxContainer list = _list!;
        foreach (Node child in list.GetChildren())
        {
            // Detach now: queued cards must not participate in keyboard selection for the new page.
            list.RemoveChild(child);
            child.QueueFree();
        }

        _shown = _pageOptions.Skip(_page.Start).Take(_page.Length).ToList();
        ActionCatalog catalog = _run!.Advisor.Catalog;
        for (int i = 0; i < _shown.Count; i++)
        {
            list.AddChild(Card(_shown[i], catalog, i));
        }

        if (_shown.Count == 0)
        {
            string empty = ActionListPage.EmptyState(_directSearchView, _recommendedView, _options.Count > 0) switch
            {
                ActionListEmptyState.NoSearchMatches => Loc.T("검색과 일치하는 행동이 없다."),
                ActionListEmptyState.FindOtherActions => Loc.T("다른 행동 찾기"),
                _ => Loc.T("지금 여기서는 할 수 있는 일이 없다."),
            };
            list.AddChild(Widgets.Text(empty, TextStyle.Muted, Vector2.Zero, new Vector2(CardWidth, 14)));
        }

        bool multiple = _page.Count > 1;
        _previousPage!.Visible = multiple;
        _nextPage!.Visible = multiple;
        _pageLabel!.Visible = multiple;
        _previousPage.Disabled = _page.Index == 0;
        _nextPage.Disabled = _page.Index == _page.Count - 1;
        _nextPage.TooltipText = _nextPage.Disabled ? "Page Down"
            : "Page Down, " + Loc.F("… 그 밖에 {0}가지", _pageOptions.Count - _page.Start - _page.Length);
        _pageLabel.Text = $"{_page.Index + 1} / {_page.Count}";
        if (_street != null || _road != null) LayoutStreet();
        Select(_page.DefaultSelection(selectFirst));
    }

    private Control Card(ActionOption option, ActionCatalog catalog, int index)
    {
        var card = new Panel
        {
            CustomMinimumSize = new Vector2(CardWidth, CardHeight),
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Stop,
        };
        Widgets.Skin(card, "card");
        card.AddChild(new TextureRect
        {
            Texture = UiKit.Icon(ActionText.Icon(option.Entry.Category)),
            Position = new Vector2(6, 10),
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
        });
        Color tone = option.Open ? UiPalette.Cream : UiPalette.Muted;
        var name = Widgets.Text(option.Entry.Names.Local(), TextStyle.Small, new Vector2(20, 2), new Vector2(CardWidth - 60, 13), tone);
        name.ClipText = true;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        card.AddChild(name);
        name.SetDeferred(Control.PropertyName.Size, new Vector2(CardWidth - 60, 13));
        // Recommendation may assign a different valid need to the same offered action.
        // Match the complete live offer apart from that presentation-only reason.
        ActionOption? advice = _picks.FirstOrDefault(p => (p with { Reason = option.Reason }) == option);
        bool recommended = advice is not null;
        string detail = option switch
        {
            { Entry.Builtin.Verb: "hire_companion" } when _run is { } run && _context?.Person is { } guest
                => CompanyTerms(run.World, _context.Actor, guest),
            _ when IsPersonalSupport(option.Entry) && _context?.Person is { } benefactor
                && _run!.World.InteractionList[option.Entry.Index].Special == InteractionSpecial.AcceptFavorProvisions
                => Loc.F("길양식 {0}끼", _run.World.FavorProvisionsFrom(_context.Actor, benefactor)),
            _ when IsPersonalSupport(option.Entry) && _context?.Person is { } resident
                && _run!.World.PersonalSupportAskedOf(_context.Actor, resident) is { } request
                => _run.World.InteractionList[option.Entry.Index].Special == InteractionSpecial.DeclinePersonalSupport
                    ? Loc.T("이번에는 돕기 어렵다고 말한다.")
                    : request.Silver > 0 ? Loc.F("생활비로 은 {0}푼을 건넨다.", request.Silver) : Loc.T("잠시 곁에 앉아 이야기를 듣는다."),
            { Entry.Builtin.Verb: "discuss_house_tie" } when _run is { } run && _context?.Person is { } person
                && run.World.HouseTruceEndOf(_context.Actor, person) is > 0 and var ends => Loc.F("휴전 {0}일 남음", ends - run.World.Day),
            { Entry.Builtin.Verb: "discuss_house_tie" } when _run is { } run && _context?.Person is { } person
                && run.World.HouseMeetingWith(_context.Actor, person) is { Kind: "house_feud_mediation" }
                => Loc.T("중재자와 함께 다음 회담을 준비합니다."),
            { Entry.Builtin.Verb: "discuss_house_tie" } when _run is { } run && _context?.Person is { } person
                && run.World.HouseMeetingWith(_context.Actor, person) is { Kind: "house_feud" } meeting
                && run.World.HousePeaceBetween(_context.Actor, person) is { FeudDay: not null, Peace: var peace }
                && peace.HouseA == meeting.Tie.HouseA && peace.HouseB == meeting.Tie.HouseB
                => Loc.F("{0}에서 맺은 화해를 다시 이야기할 수 있다.", run.RegionName(peace.Region)),
            { Entry.Builtin.Verb: "request_house_aid" } => Loc.F("최대 은 {0}푼. 도움 여부는 상대가 결정한다.",
                CampaignWorld.HouseAidRequestLimit),
            { Entry.Builtin.Verb: "propose", Open: true } when _run is { } run && _context?.Person is { } formerSuitor
                && run.World.ReopenedHouseMatch(_context.Actor, formerSuitor) => Loc.T("두 가문이 화해해 예전에 막혔던 혼담을 다시 꺼낼 수 있다."),
            { Entry.Builtin.Verb: "propose", Open: true } when _run is { } run && _context?.Person is { } suitor
                && run.World.HouseMarriagePeace(_context.Actor, suitor) is { SharedMeal: var sharedMeal } =>
                sharedMeal ? Loc.T("화해를 기리며 나눈 식사가 혼담에 힘이 됩니다.")
                    : Loc.T("두 가문의 화해가 혼담에 힘이 됩니다."),
            { Entry.Builtin.Verb: "propose" } when _context?.Person is { } partner =>
                Loc.F("청혼을 받아들일 가능성 {0}%", _run!.World.ProposalChance(_context.Actor, partner, 0)),
            { ReliefHandoff: { } handoff } when _run is { } run && run.World.MissionById(handoff.MissionId) is { } delivery =>
                Loc.F("{0} → {1} 구호", run.PersonName(handoff.SuccessorId), run.RegionName(delivery.Region)),
            { PeaceMeal: { } meal } when _run is { } run =>
                Loc.F("{0}의 화해, 은 {1}, {2}시간, 서로의 관계 +{3}", run.RegionName(meal.Peace.Region),
                    CampaignWorld.HousePeaceMealSilver, CampaignWorld.HousePeaceMealHours, CampaignWorld.HousePeaceMealRegard),
            { FoodReunion: { } meeting } when _run is { } journey =>
                Loc.F("{0}에서 나눈 식량 이야기", journey.RegionName(meeting.GiftOrigin)),
            { RoadDirections: { } reunion } when _run is { } journey =>
                Loc.F("{0}에 다녀온 이야기", journey.RegionName(reunion.Destination)),
            { PilgrimAccount: { } account } when _run is { } run =>
                Loc.F("{0} 순례, {1}시간", run.RegionName(account.Shrine), CampaignWorld.PilgrimAccountHours),
            { RoadFood: { } gift } when _run is { } run =>
                Loc.F("망태에서 {0} 한 몫", run.World.CommodityList[gift.Commodity].Names.Local()),
            { Welcome: { Choice: MarketWelcomeChoice.Provisions } provisions } => Loc.F("길양식 {0}끼", provisions.Amount),
            { Welcome: { Choice: MarketWelcomeChoice.RoadWarning } warning } when _run is { } run =>
                Loc.F("{0}에 본 산적 소식을 여행 일지에 남긴다.", run.DayOf(warning.WarningDay * CampaignWorld.TicksPerDay)),
            { Welcome: { } welcome } => Loc.F("마을 은혜 +{0}", welcome.Amount),
            { RumourAftermath: { Choice: RumourAftermathChoice.AskForGoodWord, Repute: > 0 } word } =>
                Loc.F("이 고을 평판 +{0}", word.Repute),
            { RumourAftermath: { Choice: RumourAftermathChoice.KeepPrivate, Regard: > 0 } privateTalk } =>
                Loc.F("호감 +{0}", privateTalk.Regard),
            { HomeRoad: { Via: >= 0 } road } when _run is { } run =>
                Loc.F("{0} 경유, {1}행", run.RegionName(road.Via), run.RegionName(road.Home)),
            { HomeRoad: { } road } when _run is { } run => Loc.F("돌아갈 고을은 {0}", run.RegionName(road.Home)),
            _ => ActionText.Meta(advice ?? option, catalog, recommended, _context?.Person?.Shown() ?? Loc.T("상대")),
        };
        var meta = Widgets.Text(detail, TextStyle.Muted, new Vector2(20, 15), new Vector2(CardWidth - 26, 12),
            option.Open ? recommended ? UiPalette.Gold : UiPalette.Muted : UiPalette.Vermilion);
        meta.ClipText = true;
        meta.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        card.AddChild(meta);
        meta.SetDeferred(Control.PropertyName.Size, new Vector2(CardWidth - 26, 12));
        if (recommended)
        {
            var chip = Widgets.Chip("chip_gold");
            chip.Position = new Vector2(CardWidth - 38, 3);
            chip.AddChild(Widgets.Text(Loc.T("추천"), TextStyle.Small, Vector2.Zero, null, UiPalette.OnGold));
            chip.MouseFilter = MouseFilterEnum.Ignore;
            card.AddChild(chip);
        }

        if (option.Entry.Text is { } text)
        {
            string hint = text.Local().Replace("{other}", _context?.Person?.Shown() ?? Loc.T("상대"), StringComparison.Ordinal);
            if (option.ReliefHandoff.HasValue || option.RoadFood.HasValue || option.HomeRoad.HasValue || option.Welcome.HasValue || option.RumourAftermath.HasValue
                || option.RoadDirections.HasValue || option.FoodReunion.HasValue || option.PeaceMeal.HasValue || option.PilgrimAccount.HasValue
                || option.Entry.Builtin?.Verb is "hire_companion" or "request_house_aid" or "propose" || IsPersonalSupport(option.Entry))
            {
                hint += "\n" + detail;
            }
            ClipTips.Inline(card, this, hint, meta);
        }

        card.MouseEntered += () => Select(index);
        card.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Run(option);
                AcceptEvent();
            }
        };
        return card;
    }

    private void Select(int index)
    {
        _selected = index < 0 ? -1 : Math.Min(index, _shown.Count - 1);
        if (_replyActionOption is { } hinted && _page.SelectedItem(_shown, _selected) != hinted)
        {
            ClearReplyAction();
        }
        int i = 0;
        foreach (Node child in _list!.GetChildren())
        {
            if (child is Panel card && i < _shown.Count)
            {
                Widgets.Skin(card, i == _selected ? "card_selected" : "card");
                i++;
            }
        }
    }

    private void RefreshUnavailablePerson()
    {
        Reload();
        _said!.Hide();
        SetReply(_personContact == CampaignRun.PersonContact.Away ? Greeting() : Loc.T("지금은 할 수 없다"));
        _input!.PlaceholderText = Placeholder();
        ShowSuggestions();
        RefreshList();
    }

    private void RefreshUnavailableAction()
    {
        Reload();
        RefreshList();
    }

    private void RefreshList(bool afterSuccess = false)
    {
        bool categoryHasOffers = _category is { } active && _options.Any(o => o.Entry.Category == active);
        if (ActionListPage.ShouldReturnToRecommendations(_recommendedView, _category.HasValue,
            categoryHasOffers, _directSearchView, afterSuccess))
        {
            ShowRecommended(selectFirst: false);
            return;
        }

        int page = _page.Index;
        // Keep someone reading a category or search result in that list when its options change.
        if (_category is { } category)
        {
            _pageOptions = _options.Where(o => o.Entry.Category == category).ToList();
        }
        else
        {
            _pageOptions = ActionSearch.RefreshResults(_pageOptions, _options);
            if (ActionListPage.ShouldLeaveExpiredOffer(_offeredVerbView, _pageOptions.Count > 0))
            {
                ShowRecommended(selectFirst: false);
                return;
            }
        }
        _picks = _run!.Advisor.CategoryHighlights(_context!, _options, _category).ToHashSet();
        RenderPage(page, selectFirst: false);
    }

    private void Run(ActionOption option)
    {
        _orderRequest++;
        if (_run is null)
        {
            return;
        }

        if (_context is not null && !CanUseOption(_context, CurrentContact(), option))
        {
            RefreshUnavailablePerson();
            return;
        }

        int submitted = _run.World.Tick;
        CampaignRun.ActionExecution result = _run.RunAction(option);
        if (result.Blocked)
        {
            SetReply(result.Message);
            GameAudio.Play("error_001", -10f, 100);
            RefreshUnavailableAction();
            return;
        }

        if (result.Retirement is { } retirement)
        {
            Close();
            RetirementRequested?.Invoke(retirement);
            return;
        }

        GameAudio.Play(option.Entry.Cost > 0 ? "handleCoins1" : "confirmation_001", -8f, 100);
        if (result.Hotkey is { } hotkey)
        {
            Close();
            HotkeyChosen?.Invoke(hotkey);
            return;
        }

        if (result.CloseMenu)
        {
            Close();
            return;
        }

        SetReply(result.Message);
        if (_street != null && (option.Entry.Kind == ActionKind.Interaction || option.Entry.Builtin?.Verb == "hire_companion"))
        {
            _streetOrder = (submitted, option, _orderRequest);
            ResolveStreetOrder();
        }
        Reload();
        // Refresh the list, but never arm a different action just because the previous one succeeded.
        // A second confirmation must follow an explicit selection, just as after a blocked action.
        RefreshList(afterSuccess: true);
    }
}
