using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

/// <summary>
/// The campaign map's heads-up display in the UI kit: a top bar of chips (standing, date, speed), the portrait,
/// a titled info card with icon stats, the chronicle with its newest line sliding in, key hints with an F1 help
/// sheet, and the encounter card with two buttons. The scene feeds it text; it owns only presentation.
/// </summary>
public sealed partial class CampaignHud : Control
{
    private const int ViewWidth = 640;
    private const int ViewHeight = 360;
    private const int InfoX = 508;
    private const int InfoY = 56;
    private const int InfoWidth = 128;
    private const int InfoHeight = 206;
    private const int LogLines = 4;

    private readonly HBoxContainer _bar = new() { Position = new Vector2(6, 5), MouseFilter = MouseFilterEnum.Ignore };
    private readonly Dictionary<string, (PanelContainer Chip, Label Text, TextureRect Icon)> _chips = new(StringComparer.Ordinal);
    private readonly List<Label> _logLabels = new();
    private readonly List<(TextureRect Icon, Label Value)> _stats = new();
    private Label? _infoTitle;
    private Label? _infoSub;
    private Label? _infoBody;
    private GridContainer? _statGrid;
    private Label? _hash;
    private Panel? _prompt;
    private Label? _promptTitle;
    private Label? _promptText;
    private Panel? _helpSheet;
    private HBoxContainer? _actions;
    private Label? _nextStep;
    private string _lastNewest = string.Empty;
    private int _lastCount = -1;

    /// <summary>Raised when the encounter card's "fight on the field" button is pressed.</summary>
    public event Action? FightPressed;

    /// <summary>Raised when the encounter card's "let the AI fight" button is pressed.</summary>
    public event Action? AutoPressed;

    /// <summary>Builds every piece; <paramref name="hints"/> is the key hint strip, <paramref name="help"/> the F1 sheet.</summary>
    public void Build(string hints, string help)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(ViewWidth, ViewHeight);
        AddChild(_bar);
        _bar.AddThemeConstantOverride("separation", 4);

        Panel info = Widgets.Panel("panel_title", new Vector2(InfoX, InfoY), new Vector2(InfoWidth, InfoHeight), 0.97f);
        AddChild(info);
        _infoTitle = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(9, 6), new Vector2(InfoWidth - 18, 14), UiPalette.GoldHi);
        _infoTitle.ClipText = true;
        info.AddChild(_infoTitle);
        _infoSub = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(9, 21), new Vector2(InfoWidth - 18, 12));
        _infoSub.ClipText = true;
        info.AddChild(_infoSub);
        info.AddChild(new ColorRect { Position = new Vector2(8, 34), Size = new Vector2(InfoWidth - 16, 1), Color = new Color(UiPalette.Line, 0.8f), MouseFilter = MouseFilterEnum.Ignore });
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

        _infoBody = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(9, 64), new Vector2(InfoWidth - 18, InfoHeight - 70));
        _infoBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _infoBody.ClipText = true;
        info.AddChild(_infoBody);
        info.AddChild(new ColorRect { Position = new Vector2(8, InfoHeight - 30), Size = new Vector2(InfoWidth - 16, 1), Color = new Color(UiPalette.Line, 0.6f), MouseFilter = MouseFilterEnum.Ignore });
        _nextStep = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(9, InfoHeight - 28), new Vector2(InfoWidth - 18, 24), UiPalette.Gold);
        _nextStep.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        info.AddChild(_nextStep);

        Panel log = Widgets.Panel("panel", new Vector2(6, 270), new Vector2(ViewWidth - 12, 66), 0.96f);
        AddChild(log);
        log.AddChild(new TextureRect { Texture = UiKit.Icon("scroll"), Position = new Vector2(8, 6), MouseFilter = MouseFilterEnum.Ignore });
        log.AddChild(Widgets.Text(Loc.T("연대기"), TextStyle.Muted, new Vector2(20, 4)));
        for (int i = 0; i < LogLines; i++)
        {
            Label line = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(10, 17 + i * 11), new Vector2(ViewWidth - 32, 11));
            line.ClipText = true;
            log.AddChild(line);
            _logLabels.Add(line);
        }

        _hash = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(ViewWidth - 140, 4), new Vector2(122, 12), new Color(UiPalette.Muted, 0.55f), HorizontalAlignment.Right);
        log.AddChild(_hash);

        _actions = new HBoxContainer { Position = new Vector2(6, 339), MouseFilter = MouseFilterEnum.Ignore };
        _actions.AddThemeConstantOverride("separation", 3);
        AddChild(_actions);
        foreach (string entry in hints.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = entry.IndexOf(':', StringComparison.Ordinal);
            string key = colon > 0 ? entry[..colon] : entry;
            string words = colon > 0 ? entry[(colon + 1)..] : entry;
            AddKeyAction(key, words);
        }

        _helpSheet = Widgets.Panel("panel_title", new Vector2(70, 70), new Vector2(500, 120));
        _helpSheet.Visible = false;
        _helpSheet.AddChild(Widgets.Text(Loc.T("조작법"), TextStyle.Heading, new Vector2(12, 7), color: UiPalette.GoldHi));
        Label helpText = Widgets.Text(help, TextStyle.Small, new Vector2(12, 26), new Vector2(476, 88));
        helpText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _helpSheet.AddChild(helpText);
        AddChild(_helpSheet);

        BuildPrompt();
    }

    /// <summary>
    /// Appends a button to the bottom action bar. Other features (the codex, the saga) use this to sit beside the
    /// built-in actions without editing the bar.
    /// </summary>
    public Button AddAction(string label, string icon, string tooltip, Action onPress)
    {
        ArgumentNullException.ThrowIfNull(onPress);
        Button button = ActionButton(label, icon);
        button.TooltipText = tooltip;
        button.Pressed += onPress;
        _actions!.AddChild(button);
        return button;
    }

    /// <summary>The one-line hint under the info card that says what the player can do next.</summary>
    public void NextStep(string text)
    {
        if (_nextStep is not null && _nextStep.Text != text)
        {
            _nextStep.Text = text;
        }
    }

    /// <summary>
    /// A bar button for a hotkey: pressing it feeds the same key to the scene, so the mouse and the keyboard can
    /// never drift apart. Mouse-only entries (clicks) become a quiet label.
    /// </summary>
    private void AddKeyAction(string key, string words)
    {
        Key code = ParseKey(key, out bool shift);
        if (code == Key.None)
        {
            Label hint = Widgets.Text(words, TextStyle.Overlay, Vector2.Zero, color: UiPalette.Muted);
            hint.TooltipText = $"{key}: {words}";
            hint.MouseFilter = MouseFilterEnum.Pass;
            hint.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _actions!.AddChild(hint);
            return;
        }

        Button button = ActionButton(words, null);
        button.TooltipText = $"{words}  [{key}]";
        button.Pressed += () => SendKey(code, shift);
        _actions!.AddChild(button);
    }

    private static Button ActionButton(string label, string? icon)
    {
        Button button = Widgets.Button(label, Vector2.Zero, Vector2.Zero, small: true, icon: icon);
        button.CustomMinimumSize = new Vector2(0, 17);
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
        {
            if (button.GetThemeStylebox(state) is StyleBox box)
            {
                StyleBox copy = (StyleBox)box.Duplicate();
                copy.ContentMarginLeft = 5;
                copy.ContentMarginRight = 5;
                copy.ContentMarginTop = 1;
                copy.ContentMarginBottom = 3;
                button.AddThemeStyleboxOverride(state, copy);
            }
        }

        return button;
    }

    private static void SendKey(Key code, bool shift)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = true, ShiftPressed = shift });
        Input.ParseInputEvent(new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = false, ShiftPressed = shift });
    }

    private static Key ParseKey(string key, out bool shift)
    {
        shift = key.StartsWith("Shift+", StringComparison.Ordinal);
        string name = shift ? key["Shift+".Length..] : key;
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]))
        {
            return name[0] >= '0' && name[0] <= '9' ? Key.Key0 + (name[0] - '0') : Key.A + (char.ToUpperInvariant(name[0]) - 'A');
        }

        return name switch
        {
            "Space" => Key.Space,
            "Tab" => Key.Tab,
            "Enter" => Key.Enter,
            "Esc" => Key.Escape,
            "F1" => Key.F1,
            "Home" => Key.Home,
            _ => Key.None,
        };
    }

    /// <summary>Sets a chip of the top bar; chips appear in the order first set and hide when text is empty.</summary>
    public void Chip(string key, string icon, string text, string piece = "chip", string? tooltip = null)
    {
        if (!_chips.TryGetValue(key, out var chip))
        {
            PanelContainer box = Widgets.Chip(piece);
            HBoxContainer row = Widgets.IconText(icon, text, TextStyle.Small, piece == "chip" ? UiPalette.Cream : UiPalette.OnGold);
            box.AddChild(row);
            _bar.AddChild(box);
            chip = (box, (Label)row.GetChild(1), (TextureRect)row.GetChild(0));
            _chips[key] = chip;
            UiFx.PopIn(box);
        }

        chip.Chip.Visible = text.Length > 0;
        if (chip.Text.Text != text)
        {
            chip.Text.Text = text;
        }

        chip.Icon.Texture = UiKit.Icon(icon);
        if (tooltip is not null)
        {
            chip.Chip.MouseFilter = MouseFilterEnum.Pass;
            chip.Chip.TooltipText = tooltip;
        }
    }

    /// <summary>The portrait of the ruler or the hero in the top right corner.</summary>
    public void Portrait(Texture2D? picture, Color trim)
    {
        Control frame = Widgets.Portrait(picture, 40, trim, new Vector2(ViewWidth - 52, 4));
        AddChild(frame);
        UiFx.PopIn(frame);
    }

    /// <summary>Fills the info card: a title, a muted subtitle, up to four icon stats and free text below.</summary>
    public void Info(string title, string subtitle, IReadOnlyList<(string Icon, string Value)> stats, string body)
    {
        ArgumentNullException.ThrowIfNull(stats);
        _infoTitle!.Text = title;
        _infoSub!.Text = subtitle;
        for (int i = 0; i < _stats.Count; i++)
        {
            bool shown = i < stats.Count;
            _stats[i].Icon.GetParent<Control>().Visible = shown;
            if (shown)
            {
                _stats[i].Icon.Texture = UiKit.Icon(stats[i].Icon);
                _stats[i].Value.Text = stats[i].Value;
                Control cell = _stats[i].Icon.GetParent<Control>();
                cell.MouseFilter = MouseFilterEnum.Pass;
                cell.TooltipText = StatTip(stats[i].Icon);
            }
        }

        float top = stats.Count == 0 ? 38 : stats.Count <= 2 ? 52 : 64;
        _infoBody!.Position = new Vector2(9, top);
        _infoBody.Size = new Vector2(InfoWidth - 18, InfoHeight - top - 34);
        _infoBody.Text = body;
    }

    private static string StatTip(string icon) => icon switch
    {
        "men" => Loc.T("병력: 지금 남은 병사 / 정원 · 고을에서 징집하거나 용병을 사서 채운다"),
        "food" => Loc.T("군량: 며칠 버틸 수 있는지 · 바닥나면 사기가 무너지고 병사가 흩어진다"),
        "morale" => Loc.T("사기: 높을수록 오래 버틴다 · 이기면 오르고, 굶거나 지면 떨어진다"),
        "fatigue" => Loc.T("피로: 오래 행군하면 쌓인다 · 멈춰 쉬면 풀린다"),
        "castle" => Loc.T("성벽: 높을수록 빼앗는 데 오래 걸린다"),
        "crown" => Loc.T("수도: 잃으면 나라가 크게 흔들린다"),
        _ => string.Empty,
    };

    /// <summary>Shows the last lines of the chronicle; a new line slides in and older ones fade.</summary>
    public void Chronicle(IReadOnlyList<string> lines, string hash)
    {
        ArgumentNullException.ThrowIfNull(lines);
        _hash!.Text = hash;
        if (lines.Count == _lastCount && (lines.Count == 0 || lines[^1] == _lastNewest))
        {
            return;
        }

        bool grew = _lastCount >= 0 && lines.Count > _lastCount;
        _lastCount = lines.Count;
        _lastNewest = lines.Count > 0 ? lines[^1] : string.Empty;
        int first = Math.Max(0, lines.Count - LogLines);
        for (int i = 0; i < LogLines; i++)
        {
            int index = first + i;
            Label label = _logLabels[i];
            label.Text = index < lines.Count ? lines[index] : i == 0 && lines.Count == 0 ? Loc.T("아직 아무 일도 없다") : string.Empty;
            int age = Math.Min(lines.Count, LogLines) - 1 - i;
            label.AddThemeColorOverride("font_color", age <= 0 ? UiPalette.Cream : age == 1 ? UiPalette.CreamLo : UiPalette.Muted);
        }

        if (grew && lines.Count > 0)
        {
            int newest = Math.Min(lines.Count, LogLines) - 1;
            Label label = _logLabels[newest];
            label.Position = new Vector2(10, 17 + newest * 11);
            UiFx.SlideIn(label, new Vector2(-10, 0), 0, 0.25);
        }
    }

    /// <summary>Shows or hides the encounter card.</summary>
    public void Prompt(string? text)
    {
        bool show = text is not null;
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

    private void BuildPrompt()
    {
        const int width = 300;
        const int height = 104;
        _prompt = Widgets.Panel("panel_title", new Vector2((ViewWidth - width) / 2f, (ViewHeight - height) / 2f - 20), new Vector2(width, height));
        _prompt.MouseFilter = MouseFilterEnum.Stop;
        _prompt.Visible = false;
        AddChild(_prompt);
        _prompt.AddChild(new TextureRect { Texture = UiKit.Icon("sword"), Position = new Vector2(12, 10), MouseFilter = MouseFilterEnum.Ignore });
        _promptTitle = Widgets.Text(Loc.T("조우!"), TextStyle.Title, new Vector2(25, 4), color: UiPalette.Vermilion);
        _prompt.AddChild(_promptTitle);
        _promptText = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 28), new Vector2(width - 24, 36));
        _promptText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _prompt.AddChild(_promptText);
        Button fight = Widgets.Button(Loc.T("직접 지휘") + "  Enter", new Vector2(12, height - 32), new Vector2(136, 22), primary: true, icon: "sword");
        fight.Pressed += () => FightPressed?.Invoke();
        _prompt.AddChild(fight);
        Button auto = Widgets.Button(Loc.T("자동 전투") + "  A", new Vector2(width - 148, height - 32), new Vector2(136, 22), icon: "play");
        auto.Pressed += () => AutoPressed?.Invoke();
        _prompt.AddChild(auto);
    }
}
