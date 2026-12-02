using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Shared.Actions;
using Hanul.Shared.Talk;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Ui;

/// <summary>
/// The interaction menu: opened on the hero, a person or a town place, it rings six big groups (대화·관계, 일·생계,
/// 전쟁·군사, 내정·경영, 여행·탐험, 생활) around the one in view, leads with what the hero needs now, and takes a wish
/// typed in plain words ("돈 좀 벌고 싶어") that the run's search answers with the closest things to do. Every option
/// comes from the run's one action registry and is done through <see cref="CampaignRun.RunAction"/>.
/// </summary>
public partial class ActionMenu : Control
{
    private const int CardWidth = 268;
    private const int CardHeight = 30;
    private const int Cards = 7;
    private static readonly Vector2 Hub = new(176, 160);
    private const float Radius = 96f;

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
    private Control? _hubFace;
    private Label? _listTitle;
    private VBoxContainer? _list;
    private Label? _said;
    private Label? _reply;
    private LineEdit? _input;
    private HBoxContainer? _chips;
    private readonly List<(ActionCategory Category, Button Button, Label Count)> _petals = new();
    private Tween? _tween;
    private string? _lastTopic;
    private int _repeats;
    private int _turns;
    private int _orderRequest;

    /// <summary>Raised with a hotkey id when a chosen option is a key to press; the scene presses it after closing.</summary>
    public event Action<string>? HotkeyChosen;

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
            Position = Hub - size / 2f,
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
        AddChild(dim);

        // The ring: faint spokes, six petals, the one in view in the middle.
        var ring = new Control { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(ring);
        ActionCategory[] all = Enum.GetValues<ActionCategory>();
        for (int i = 0; i < all.Length; i++)
        {
            Vector2 at = Petal(i, all.Length);
            var spoke = new Line2D { Width = 1, DefaultColor = new Color(UiPalette.Line, 0.7f), Points = new[] { Hub, Hub + (at - Hub) * 0.78f } };
            ring.AddChild(spoke);
        }

        var disc = Widgets.Panel("panel_title", Hub - new Vector2(44, 44), new Vector2(88, 88));
        ring.AddChild(disc);
        var head = Widgets.Panel("panel", new Vector2(16, 14), new Vector2(240, 36));
        AddChild(head);
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 3), new Vector2(220, 16), UiPalette.GoldHi);
        _title.ClipText = true;
        head.AddChild(_title);
        _subtitle = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(10, 20), new Vector2(220, 12));
        _subtitle.ClipText = true;
        head.AddChild(_subtitle);

        for (int i = 0; i < all.Length; i++)
        {
            ActionCategory category = all[i];
            Vector2 at = Petal(i, all.Length);
            Button petal = Widgets.Button(ActionText.Category(category), at - new Vector2(46, 15), new Vector2(92, 30), icon: ActionText.Icon(category), small: true);
            petal.TooltipText = $"{ActionText.Category(category)}  [{i + 1}]";
            petal.Pressed += () => Show(category);
            var count = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo, align: HorizontalAlignment.Center);
            var badge = Widgets.Chip();
            badge.Position = new Vector2(72, -7);
            badge.MouseFilter = MouseFilterEnum.Ignore;
            badge.AddChild(count);

            petal.AddChild(badge);
            AddChild(petal);
            _petals.Add((category, petal, count));
        }

        // The list on the right: recommendations, a group, or the answers to a typed wish.
        var side = Widgets.Panel("panel_title", new Vector2(352, 14), new Vector2(CardWidth + 16, 290));
        side.MouseFilter = MouseFilterEnum.Stop;
        AddChild(side);
        _listTitle = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(CardWidth - 30, 16), UiPalette.GoldHi);
        _listTitle.ClipText = true;
        side.AddChild(_listTitle);
        Button close = PanelChrome.CloseButton(CardWidth + 16, "Esc", Close);
        // This overlay reaches the viewport edge, so keep the close button inside its header.
        close.Position = new Vector2(CardWidth - 16, close.Position.Y);
        side.AddChild(close);
        _list = new VBoxContainer { Position = new Vector2(8, 30), Size = new Vector2(CardWidth, 254), MouseFilter = MouseFilterEnum.Ignore };
        _list.AddThemeConstantOverride("separation", 4);
        side.AddChild(_list);

        _previousPage = Widgets.Button("<", new Vector2(8, 270), new Vector2(42, 18), small: true);
        _nextPage = Widgets.Button(">", new Vector2(CardWidth - 34, 270), new Vector2(42, 18), small: true);
        _previousPage.FocusMode = FocusModeEnum.None;
        _nextPage.FocusMode = FocusModeEnum.None;
        _previousPage.TooltipText = "Page Up";
        _nextPage.TooltipText = "Page Down";
        _previousPage.Pressed += () => ChangePage(-1);
        _nextPage.Pressed += () => ChangePage(1);
        _pageLabel = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(52, 271), new Vector2(CardWidth - 88, 16), UiPalette.Muted, HorizontalAlignment.Center);
        _pageLabel.MouseFilter = MouseFilterEnum.Ignore;
        side.AddChild(_previousPage);
        side.AddChild(_nextPage);
        side.AddChild(_pageLabel);

        // The talk line at the bottom: what was asked, what came back, and the box to ask in.
        var talk = Widgets.Panel("panel", new Vector2(16, 308), new Vector2(608, 46));
        talk.MouseFilter = MouseFilterEnum.Stop;
        AddChild(talk);
        _said = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(10, 4), new Vector2(588, 12));
        _said.ClipText = true;
        talk.AddChild(_said);
        _reply = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(10, 4), new Vector2(588, 12), UiPalette.Gold);
        _reply.ClipText = true;
        talk.AddChild(_reply);
        _input = new LineEdit
        {
            Position = new Vector2(8, 20),
            Size = new Vector2(592, 20),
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
        _chips = new HBoxContainer { Position = new Vector2(16, 284), Size = new Vector2(330, 20), MouseFilter = MouseFilterEnum.Ignore };
        _chips.AddThemeConstantOverride("separation", 4);
        AddChild(_chips);
        BuildHistory(talk);
    }

    /// <summary>Opens the menu on the actor alone, a person (id) or a town place.</summary>
    public void Open(CampaignRun run, int person = -1, string? venue = null, string? ask = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        _orderRequest++;
        if (!ReferenceEquals(_run, run))
        {
            _history.Clear();
        }
        CloseHistory(restoreFocus: false);
        _run = run;
        run.WarmSense();
        _context = run.ActionContextFor(person, venue);
        if (_context is null)
        {
            Close();
            return;
        }

        Visible = true;
        UpdateHistoryButton();
        Reload();
        _category = null;
        _lastTopic = null;
        _repeats = 0;
        _turns = 0;
        _said!.Text = string.Empty;
        _reply!.Text = Greeting();
        _input!.PlaceholderText = Placeholder();
        ShowSuggestions();
        _reply.Position = new Vector2(10, 4);
        _input!.Text = ask ?? string.Empty;
        ShowRecommended();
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
            for (int i = 0; i < _petals.Count; i++)
            {
                UiFx.PopIn(_petals[i].Button, 0.03 * i);
            }
        }

    }

    /// <summary>Puts the caret in the wish box.</summary>
    public void FocusAsk() => _input?.GrabFocus();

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
            case Key.Slash:
                FocusAsk();
                return true;
            case >= Key.Key1 and <= Key.Key6:
                Show(_petals[(int)(key.Keycode - Key.Key1)].Category);
                return true;
            case Key.Key0 or Key.Backspace:
                ShowRecommended();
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
                if (_selected >= 0 && _selected < _shown.Count)
                {
                    Run(_shown[_selected]);
                }

                return true;
            default:
                return true;
        }
    }

    private static Vector2 Petal(int i, int count)
    {
        float angle = -Mathf.Pi / 2 + i * Mathf.Tau / count;
        return Hub + new Vector2(Mathf.Cos(angle) * Radius * 1.12f, Mathf.Sin(angle) * Radius * 0.92f);
    }

    private void Reload()
    {
        if (_run is null || _context is null)
        {
            return;
        }

        // The person may have walked off or the hero's purse changed: ask the registry again.
        _context = _run.ActionContextFor(_context.Person?.Id ?? -1, _context.Venue) ?? _context;
        _options = _run.Advisor.Options(_context);
        Character actor = _context.Actor;
        Character? other = _context.Person;
        _title!.Text = other is not null ? other.Shown() : _context.Venue is { } venue ? LifeText.Venue(venue) : actor.Shown();
        _subtitle!.Text = other is not null
            ? Loc.F("사이 {0} · 명성 {1}", actor.RelationWith(other.Id), other.Fame)
            : Loc.F("은 {0} · 명성 {1} · 시름 {2}", actor.Silver, actor.Fame, actor.Stress);
        _hubFace?.QueueFree();
        _hubFace = other is null && _context.Venue is { } place
            ? VenueEmblem(place)
            : Widgets.Portrait(FaceArt.ForHud(PortraitArt.ForCharacter(_run.World, other ?? actor, _run.HeroId, 64)),
                64, other is null ? UiPalette.Gold : UiPalette.Jade, Hub - new Vector2(35, 35), maxHeight: 64);
        _hubFace.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_hubFace);
        MoveChild(_hubFace, 2);

        foreach ((ActionCategory category, Button button, Label count) in _petals)
        {
            int open = _options.Count(o => o.Open && o.Entry.Category == category);
            int all = _options.Count(o => o.Entry.Category == category);
            count.Text = open.ToString(System.Globalization.CultureInfo.InvariantCulture);
            ((Control)count.GetParent()).Visible = open > 0;
            button.Disabled = all == 0;

        }
    }

    private string Greeting()
    {
        if (_context?.Person is { } other)
        {
            Character actor = _context.Actor;
            if (_run is { } run && actor.TravelTo < 0 && run.World.RemembersRoadGreeting(other.Id, actor.Id))
            {
                int town = run.World.LocationOf(actor);
                if (town >= 0 && run.StationaryTownOf(other) == town)
                {
                    return Loc.F("{0}: 길에서 뵌 분이군요. 여기서 또 만나네요.", other.Shown());
                }
            }

            return Loc.F("{0}에게 무엇을 할까? 아래 칸에 하고 싶은 말을 적어도 된다.", other.Shown());
        }

        return _context?.Venue is { } venue ? Loc.F("{0}에서 무엇을 할까?", LifeText.Venue(venue)) : Loc.T("이제 무엇을 할까?");
    }

    private void ShowRecommended() => ShowRecommended(selectFirst: true);

    private void ShowRecommended(bool selectFirst)
    {
        if (_run is null || _context is null)
        {
            return;
        }

        _category = null;
        List<ActionOption> picks = _run.Advisor.Recommended(_context, 4);
        _picks = new HashSet<ActionOption>(picks);
        // Do not pad meaningful recommendations with arbitrary available actions.
        // The category buttons and typed search still expose the full catalog.
        var rest = _options.Where(o => o.Open && !picks.Contains(o) && o.Score > 0).Take(Math.Max(0, 4 - picks.Count));
        Fill(Loc.T("지금 추천"), picks.Concat(rest).ToList(), selectFirst);
    }

    private void Show(ActionCategory category)
    {
        _orderRequest++;
        _category = category;
        _picks = new HashSet<ActionOption>(_run!.Advisor.Recommended(_context!, 4));
        Fill(ActionText.Category(category), _options.Where(o => o.Entry.Category == category).ToList());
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
            _reply.Text = Loc.F("명령을 내렸다: {0}", ordered);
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

        int request = ++_orderRequest;
        _input?.ReleaseFocus();
        _said!.Text = Loc.F("나: {0}", text.Trim());
        _reply!.Position = new Vector2(10, 4);
        _said.Visible = false;
        if (_run.GiveOrders(text, out bool prohibited) is { } ordered)
        {
            // A sentence that names a place or an army and says what to do is an order, not a wish.
            _reply.Text = Loc.F("명령을 내렸다: {0}", ordered);
            GameAudio.Play("bookFlip1", -10f, 100);
            return;
        }

        if (prohibited && _context.Person is null)
        {
            _reply.Text = Loc.T("군에 새 명령을 내리지 않았다.");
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
        int best = Array.IndexOf(intents, intents.Max());

        // The wish is plainly about something none of the options here serve (wedding someone while no one is in view):
        // say what it needs instead of offering the nearest unrelated work.
        bool elsewhere = best >= 0 && intents[best] >= ActionSearch.Floor && !_options.Any(o => o.Entry.Intents.Contains(best))
            && (matches.Count == 0 || intents[best] >= matches[0].Score - 0.02f);
        if (matches.Count == 0 || elsewhere)
        {
            bool wantsSomeone = best >= 0 && intents[best] >= ActionSearch.Floor && catalog.Entries.Any(e => e.Target == ActionTarget.Person && e.Intents.Contains(best));
            _reply!.Text = wantsSomeone && _context!.Person is null
                ? Loc.F("「{0}」은 사람에게 하는 일이다. 마을에서 상대를 눌러 보자.", catalog.Intents[best].Names.Local())
                : Loc.T("딱 맞는 일은 모르겠다. 대신 지금 할 만한 일은 이렇다.");
            ShowRecommended();
            return;
        }

        ActionMatch top = matches[0];
        _reply!.Text = top.Intent >= 0
            ? Loc.F("「{0}」 쪽이구나. 이런 일이 있다.", catalog.Intents[top.Intent].Names.Local())
            : Loc.F("「{0}」 같은 일을 말하는구나.", top.Option.Entry.Names.Local());

        _category = null;
        _picks = new HashSet<ActionOption>();
        Fill(QuotedSearch(text.Trim()), matches.Select(m => m.Option).ToList());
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
        _reply!.Text = $"{speaker}: “{line}”";
        RememberConversation(me.Id, other.Id, speaker, text, line);
        if (topic?.Interaction is { } interaction && Leads(interaction) is { } option)
        {
            _reply.Text += Loc.F("  · Enter {0}", option.Entry.Names.Local());
            _category = null;
            _picks = new HashSet<ActionOption> { option };
            Fill(QuotedSearch(text.Trim()), new[] { option }.Concat(matches.Select(m => m.Option).Where(o => o != option)).Take(Cards).ToList());
            Select(0);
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
            child.QueueFree();
        }

        if (_run is null || _context?.Person is not { } other)
        {
            return;
        }

        var topics = _run.Talk.Suggest(_run.World, other, _context.Actor, 3);
        foreach (string name in new[] { "how_are_you", "aim", "drink" })
        {
            if (topics.Count < 3 && _run.Talk.Find(name) is { } extra && !topics.Contains(extra) && extra.Name != _lastTopic)
            {
                topics.Add(extra);
            }
        }

        foreach (var topic in topics.Where(t => t.Name != _lastTopic).Take(3))
        {
            IReadOnlyList<string> ways = Loc.IsEnglish ? topic.Examples.En : topic.Examples.Ko;
            if (ways.Count == 0)
            {
                continue;
            }

            // A different way of saying it each turn, so the chips read like a person's own words.
            string words = ways[(_turns + topic.Name.Length) % Math.Min(ways.Count, 6)];
            Button chip = Widgets.Button(words, Vector2.Zero, new Vector2(0, 18), small: true);
            chip.TooltipText = words;
            chip.ClipText = true;
            chip.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            chip.CustomMinimumSize = new Vector2(40, 18);
            chip.Pressed += () =>
            {
                _input!.Text = words;
                Ask(words);
            };
            _chips.AddChild(chip);
            if (!UiFx.Still)
            {
                UiFx.PopIn(chip, 0.04 * _chips.GetChildCount());
            }
        }
    }

    /// <summary>The wish box's hint: with a person in view, a few things they have most to say about now.</summary>
    private string Placeholder()
    {
        if (_run is null || _context?.Person is not { } other)
        {
            return Loc.T("하고 싶은 일을 말로 적어 보세요 (예: 돈 좀 벌고 싶어, 술 한잔, 결혼하고 싶다) · Enter");
        }

        var hints = _run.Talk.Suggest(_run.World, other, _context.Actor, 3)
            .Select(t => Loc.IsEnglish ? t.Examples.En.FirstOrDefault() : t.Examples.Ko.FirstOrDefault())
            .OfType<string>().Where(h => h.Length > 0).ToList();
        if (hints.Count == 0)
        {
            hints = Loc.IsEnglish ? new List<string> { "how are you", "what's your dream", "fancy a drink" } : new List<string> { "요즘 어떻게 지내시오?", "꿈이 뭐요?", "술 한잔 하시겠소?" };
        }

        return Loc.F("{0}에게 말을 걸어 보세요 (예: {1}) · Enter", other.Shown(), string.Join(" / ", hints));
    }

    private void Fill(string title, List<ActionOption> options, bool selectFirst = true)
    {
        foreach ((ActionCategory category, Button button, Label _) in _petals)
        {
            bool selected = _category == category;
            button.AddThemeStyleboxOverride("normal", UiKit.Box(selected ? "button_selected" : "button"));
            button.AddThemeColorOverride("font_color", selected ? UiPalette.GoldHi : UiPalette.Cream);
        }

        _listTitle!.Text = title;
        _pageOptions = options;
        RenderPage(0, selectFirst);
    }

    private void ChangePage(int delta)
    {
        ActionListPage next = ActionListPage.Create(_pageOptions.Count, Cards, _page.Index + delta);
        if (next.Index != _page.Index)
        {
            RenderPage(next.Index);
        }
    }

    private void RenderPage(int index, bool selectFirst = true)
    {
        _page = ActionListPage.Create(_pageOptions.Count, Cards, index);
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
            list.AddChild(Widgets.Text(Loc.T("지금 여기서는 할 수 있는 일이 없다."), TextStyle.Muted, Vector2.Zero, new Vector2(CardWidth, 14)));
        }

        bool multiple = _page.Count > 1;
        _previousPage!.Visible = multiple;
        _nextPage!.Visible = multiple;
        _pageLabel!.Visible = multiple;
        _previousPage.Disabled = _page.Index == 0;
        _nextPage.Disabled = _page.Index == _page.Count - 1;
        _nextPage.TooltipText = _nextPage.Disabled ? "Page Down"
            : "Page Down · " + Loc.F("… 그 밖에 {0}가지", _pageOptions.Count - _page.Start - _page.Length);
        _pageLabel.Text = $"{_page.Index + 1} / {_page.Count}";
        Select(_page.DefaultSelection(selectFirst));
    }

    private Control Card(ActionOption option, ActionCatalog catalog, int index)
    {
        var card = new Panel { CustomMinimumSize = new Vector2(CardWidth, CardHeight), MouseFilter = MouseFilterEnum.Stop };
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
        card.AddChild(name);
        bool recommended = _picks.Contains(option);
        string detail = option.ReliefHandoff is { } handoff && _run is { } run && run.World.MissionById(handoff.MissionId) is { } delivery
            ? Loc.F("{0} → {1} 구호", run.PersonName(handoff.SuccessorId), run.RegionName(delivery.Region))
            : ActionText.Meta(option, catalog, recommended, _context?.Person?.Shown() ?? Loc.T("상대"));
        var meta = Widgets.Text(detail, TextStyle.Muted, new Vector2(20, 15), new Vector2(CardWidth - 26, 12),
            option.Open ? recommended ? UiPalette.Gold : UiPalette.Muted : UiPalette.Vermilion);
        meta.ClipText = true;
        card.AddChild(meta);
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
            card.TooltipText = text.Local().Replace("{other}", _context?.Person?.Shown() ?? Loc.T("상대"), StringComparison.Ordinal);
            if (option.ReliefHandoff.HasValue)
            {
                card.TooltipText += "\n" + detail;
            }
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

    private void Run(ActionOption option)
    {
        _orderRequest++;
        if (_run is null)
        {
            return;
        }

        string line = _run.RunAction(option, out string? hotkey);
        if (!option.Open)
        {
            _reply!.Text = line;
            GameAudio.Play("error_001", -10f, 100);
            return;
        }

        GameAudio.Play(option.Entry.Cost > 0 ? "handleCoins1" : "confirmation_001", -8f, 100);
        if (hotkey is not null)
        {
            Close();
            HotkeyChosen?.Invoke(hotkey);
            return;
        }

        _reply!.Text = option.CraftSale.HasValue ? line : Loc.F("{0} 한다.", line);
        Reload();
        if (_category is { } category)
        {
            Show(category);
        }
        else
        {
            ShowRecommended();
        }
    }
}
