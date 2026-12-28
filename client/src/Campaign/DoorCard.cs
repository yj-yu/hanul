using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Campaign;

/// <summary>One thing a door of the town offers: its words, why it cannot be done now (null when it can), and what it does.</summary>
public sealed record DoorChoice(string Label, string? Blocked, Action Act, string? Hint = null, bool KeepOpen = false);

/// <summary>
/// The card a town door opens (the office, the barracks…): a title, a few lines on the place, and a list of choices
/// picked with the arrows, a number or the mouse. The scene hands it a provider, asked again whenever the card refreshes,
/// so what it offers always matches the world; any building can get a card the same way.
/// </summary>
public sealed partial class DoorCard : Panel
{
    public const int MaxChoices = 8;
    internal float CardWidth { get; init; } = 320f;
    private const float RowHeight = 17f;
    private const float BodyTop = 25f;
    internal float BodyMaxHeight { get; init; } = 42f;
    // A card that moves as it grows has more room than its current Y suggests.
    internal float? AvailableHeight { get; init; }

    private readonly List<Button> _rows = new();
    private Label? _title;
    private Label? _body;
    private Panel? _well;
    private Label? _notice;
    private Label? _selectedHint;
    private Func<(string Title, string Body, IReadOnlyList<DoorChoice> Choices)>? _provider;
    private IReadOnlyList<DoorChoice> _choices = Array.Empty<DoorChoice>();
    private int _selected;
    private Vector2? _restingPointer;
    private double _refreshIn;
    private double _noticeLeft;

    /// <summary>Raised when the card closes.</summary>
    public event Action? Closed;
    internal event Action? BlockedPick;

    public bool IsOpen => Visible;

    public bool SelectOnHover { get; init; } = true;
    internal float SelectedHintHeight { get; init; }

    public override void _Ready()
    {
        Widgets.Skin(this, "panel_title");
        Size = new Vector2(CardWidth, BodyTop);
        MouseFilter = MouseFilterEnum.Stop;
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(12, 6), new Vector2(CardWidth - 46, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        _title.MouseFilter = MouseFilterEnum.Pass;
        AddChild(_title);
        _well = Widgets.Panel("well", new Vector2(8, BodyTop), new Vector2(CardWidth - 16, BodyMaxHeight));
        AddChild(_well);
        _body = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(13, BodyTop + 2), new Vector2(CardWidth - 26, BodyMaxHeight - 2), UiPalette.Cream);
        _body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _body.ClipText = true;
        _body.MouseFilter = MouseFilterEnum.Pass;
        AddChild(_body);
        for (int i = 0; i < MaxChoices; i++)
        {
            int index = i;
            Button row = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(CardWidth - 20, RowHeight - 2), small: true);
            row.Alignment = HorizontalAlignment.Left;
            row.ClipText = true;
            row.Pressed += () => Pick(index);
            if (SelectOnHover)
            {
                row.MouseEntered += () =>
                {
                    if (_restingPointer != GetGlobalMousePosition()) Select(index);
                };
                row.GuiInput += e =>
                {
                    if (_restingPointer is not { } initial || e is not InputEventMouseMotion
                        || initial == GetGlobalMousePosition()) return;
                    _restingPointer = null;
                    Select(index);
                };
            }
            AddChild(row);
            _rows.Add(row);
        }

        if (SelectedHintHeight > 0)
        {
            _selectedHint = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero,
                new Vector2(CardWidth - 28, SelectedHintHeight), UiPalette.CreamLo);
            _selectedHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _selectedHint.ClipText = true;
            _selectedHint.MouseFilter = MouseFilterEnum.Pass;
            AddChild(_selectedHint);
        }
        _notice = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, new Vector2(CardWidth - 24, 12), UiPalette.Jade);
        _notice.ClipText = true;
        _notice.MouseFilter = MouseFilterEnum.Pass;
        AddChild(_notice);
        Button close = PanelChrome.CloseButton(CardWidth, "Esc", Close);

        close.TooltipText = Loc.T("↑↓ 고르기, Enter/숫자 하기, Esc 닫기");
        AddChild(close);
        if (CounterTop != null) PrepareCounter();
        Visible = false;
    }

    /// <summary>Opens the card on a door; the provider is asked for the title, the lines and the choices on every refresh.</summary>
    public void Open(Func<(string Title, string Body, IReadOnlyList<DoorChoice> Choices)> provider, int selected = 0,
        bool requirePointerMotion = false)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _selected = selected;
        _restingPointer = requirePointerMotion ? GetGlobalMousePosition() : null;
        _notice!.Text = string.Empty;
        _notice.TooltipText = string.Empty;
        _noticeLeft = 0;
        Visible = true;
        Refresh();
        if (CounterTop == null) UiFx.PopIn(this);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        GameAudio.Play("bookClose", -10f, 100);
        Closed?.Invoke();
    }

    /// <summary>A line under the choices that fades after a few seconds.</summary>
    public void Notice(string text)
    {
        _notice!.Text = text;
        _notice.TooltipText = text;
        _noticeLeft = 4;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        if (_noticeLeft > 0 && (_noticeLeft -= delta) <= 0)
        {
            _notice!.Text = string.Empty;
            _notice.TooltipText = string.Empty;
            _refreshIn = 0;
        }

        if ((_refreshIn -= delta) <= 0)
        {
            Refresh();
        }
    }

    /// <summary>Keys while the card is open; it takes every key so the hero does not walk off behind it.</summary>
    public bool HandleKey(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Visible)
        {
            return false;
        }

        switch (key.Keycode)
        {
            case Key.Escape:
                Close();
                break;
            case Key.Up or Key.W:
                Select(CodexNavigation.Step(_selected, _choices.Count, back: true, wrap: true));
                break;
            case Key.Down or Key.S:
                Select(CodexNavigation.Step(_selected, _choices.Count, back: false, wrap: true));
                break;
            case Key.Enter or Key.KpEnter or Key.E or Key.Space:
                Pick(_selected);
                break;
            case >= Key.Key1 and <= Key.Key8:
                Pick((int)(key.Keycode - Key.Key1));
                break;
            case >= Key.Kp1 and <= Key.Kp8:
                Pick((int)(key.Keycode - Key.Kp1));
                break;
            default:
                break;
        }

        return true;
    }

    private void Select(int index)
    {
        if (DoorCardSelection.Change(_selected, index, _choices.Count) is not { } change)
        {
            return;
        }

        // Hover and arrow navigation only repaint the selection. Asking the provider here
        // can replace choices underneath the pointer and needlessly reflow the body.
        _selected = change.Current;
        if (change.Previous >= 0)
        {
            UpdateRowText(change.Previous);
        }
        UpdateRowText(change.Current);
        UpdateSelectedHint();
    }

    private void Pick(int index)
    {
        if (index < 0 || index >= _choices.Count)
        {
            return;
        }

        _selected = index;
        DoorChoice choice = _choices[index];
        if (choice.Blocked is { } why)
        {
            BlockedPick?.Invoke();
            Notice(why);
            GameAudio.Play("error_004", -12f, 120);
            Refresh();
            return;
        }

        GameAudio.Play("select_001", -12f, 150);
        if (!choice.KeepOpen)
        {
            Visible = false;
            Closed?.Invoke();
        }

        choice.Act();
        if (Visible)
        {
            Refresh();
        }
    }

    private void UpdateRowText(int index)
    {
        DoorChoice choice = _choices[index];
        Button row = _rows[index];
        string mark = index == _selected ? "▶" : " ";
        string reason = choice.Blocked is { } why ? $", {why}" : choice.Hint is { } hint ? $", {hint}" : string.Empty;
        row.Text = $"{mark}{index + 1}  {choice.Label}{(SelectedHintHeight > 0 ? string.Empty : reason)}";
        row.TooltipText = choice.Label + reason;
        if (SelectedHintHeight > 0) row.AccessibilityDescription = choice.Blocked ?? choice.Hint ?? string.Empty;
        if (CounterTop != null) HighlightCounterRow(row, index == _selected);
    }

    private void UpdateSelectedHint()
    {
        if (_selectedHint is null)
            return;
        DoorChoice? choice = _choices.Count == 0 ? null : _choices[_selected];
        _selectedHint.Text = choice?.Blocked ?? choice?.Hint ?? string.Empty;
        _selectedHint.TooltipText = _selectedHint.Text;
        if (CounterTop != null) UpdateCounterHint(choice);
    }

    private void Refresh()
    {
        _refreshIn = 0.25;
        if (_provider is null)
        {
            return;
        }

        (string title, string body, IReadOnlyList<DoorChoice> choices) = _provider();
        _choices = choices.Count > MaxChoices ? choices.Take(MaxChoices).ToList() : choices;
        _selected = Math.Clamp(_selected, 0, Math.Max(0, _choices.Count - 1));
        _title!.Text = title;
        _title.TooltipText = title;
        _body!.Text = body;
        _body.TooltipText = body;
        if (CounterTop != null)
        {
            LayoutCounter(CounterTop());
            return;
        }
        float rowTop = BodyTop;
        _well!.Visible = _body.Visible = !string.IsNullOrWhiteSpace(body);
        if (_body.Visible)
        {
            float line = _body.GetThemeFont("font").GetHeight(_body.GetThemeFontSize("font_size"));
            float bodyHeight = Mathf.Clamp(_body.GetLineCount() * line + 7f, 14f, BodyMaxHeight);
            _well.Size = new Vector2(CardWidth - 16, bodyHeight);
            _body.Size = new Vector2(CardWidth - 26, bodyHeight - 2f);
            rowTop += bodyHeight + 4f;
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            Button row = _rows[i];
            row.Visible = i < _choices.Count;
            if (!row.Visible)
            {
                continue;
            }

            DoorChoice choice = _choices[i];
            UpdateRowText(i);
            row.Position = new Vector2(10, rowTop + i * RowHeight);
            row.Disabled = choice.Blocked is not null;
            row.MouseFilter = MouseFilterEnum.Stop;
        }

        float bottom = rowTop + _choices.Count * RowHeight;
        if (_selectedHint is { } hint)
        {
            hint.Position = new Vector2(14, bottom + 4f);
            bottom += hint.Size.Y;
            UpdateSelectedHint();
        }
        _notice!.Visible = _notice.Text.Length > 0;
        float height = bottom + 8f;
        _notice.Position = new Vector2(12, bottom + 2f);
        if (_notice.Visible)
        {
            float noticeHeight = height + _notice.Size.Y;
            if (_body.Visible && GetParent() is Control { ClipContents: true } host
                && noticeHeight > (AvailableHeight ?? host.Size.Y - Position.Y))
            {
                _body.Visible = false;
                _notice.Position = _body.Position;
            }
            else
            {
                height = noticeHeight;
            }
        }

        Size = new Vector2(CardWidth, height);
    }
}
