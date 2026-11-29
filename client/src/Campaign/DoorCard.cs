using Godot;
using Hanul.Client.Ui;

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
    private const float CardWidth = 320f;
    private const float RowHeight = 15f;

    private readonly List<Button> _rows = new();
    private Label? _title;
    private Label? _body;
    private Label? _hint;
    private Label? _notice;
    private Func<(string Title, string Body, IReadOnlyList<DoorChoice> Choices)>? _provider;
    private IReadOnlyList<DoorChoice> _choices = Array.Empty<DoorChoice>();
    private int _selected;
    private double _refreshIn;
    private double _noticeLeft;

    /// <summary>Raised when the card closes.</summary>
    public event Action? Closed;

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Widgets.Skin(this, "panel_title");
        Size = new Vector2(CardWidth, 70 + MaxChoices * RowHeight + 30);
        MouseFilter = MouseFilterEnum.Stop;
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(12, 6), new Vector2(CardWidth - 24, 14), UiPalette.GoldHi);
        AddChild(_title);
        AddChild(Widgets.Panel("well", new Vector2(8, 25), new Vector2(CardWidth - 16, 42)));
        _body = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(13, 27), new Vector2(CardWidth - 26, 40), UiPalette.Cream);
        _body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_body);
        for (int i = 0; i < MaxChoices; i++)
        {
            int index = i;
            Button row = Widgets.Button(string.Empty, new Vector2(10, 71 + i * RowHeight), new Vector2(CardWidth - 20, RowHeight - 2), small: true);
            row.Alignment = HorizontalAlignment.Left;
            row.ClipText = true;
            row.Pressed += () => Pick(index);
            row.MouseEntered += () => Select(index);
            AddChild(row);
            _rows.Add(row);
        }

        float bottom = 71 + MaxChoices * RowHeight;
        _hint = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, bottom), new Vector2(CardWidth - 24, 12), UiPalette.CreamLo);
        AddChild(_hint);
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, bottom + 12), new Vector2(CardWidth - 24, 12), UiPalette.Jade);
        AddChild(_notice);
        Visible = false;
    }

    /// <summary>Opens the card on a door; the provider is asked for the title, the lines and the choices on every refresh.</summary>
    public void Open(Func<(string Title, string Body, IReadOnlyList<DoorChoice> Choices)> provider)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _selected = 0;
        _notice!.Text = string.Empty;
        Visible = true;
        Refresh();
        UiFx.PopIn(this);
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
                Select((_selected + _choices.Count - 1) % Math.Max(1, _choices.Count));
                break;
            case Key.Down or Key.S:
                Select((_selected + 1) % Math.Max(1, _choices.Count));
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
        if (index >= 0 && index < _choices.Count && index != _selected)
        {
            _selected = index;
            Refresh();
        }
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
        _body!.Text = body;
        for (int i = 0; i < _rows.Count; i++)
        {
            Button row = _rows[i];
            row.Visible = i < _choices.Count;
            if (!row.Visible)
            {
                continue;
            }

            DoorChoice choice = _choices[i];
            string mark = i == _selected ? "▶" : " ";
            string reason = choice.Blocked is { } why ? $"  · {why}" : choice.Hint is { } hint ? $"  · {hint}" : string.Empty;
            row.Text = $"{mark}{i + 1}  {choice.Label}{reason}";
            row.Disabled = choice.Blocked is not null;
            row.MouseFilter = MouseFilterEnum.Stop;
        }

        // The card fits its choices; the hint and the notice sit under the last one.
        float bottom = 71 + Math.Max(1, _choices.Count) * RowHeight + 2;
        _hint!.Position = new Vector2(12, bottom);
        _notice!.Position = new Vector2(12, bottom + 12);
        Size = new Vector2(CardWidth, bottom + 28);
        _hint.Text = Loc.T("↑↓ 고르기 · Enter/숫자 하기 · Esc 닫기");
    }
}
