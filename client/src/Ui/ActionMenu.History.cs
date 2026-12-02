using System.Collections.Generic;
using Godot;

namespace Hanul.Client.Ui;

public partial class ActionMenu
{
    private const int HistoryTurnsPerPerson = 5;
    private const int HistoryTotalTurns = 24;
    private const int HistoryQuestionLimit = 768;

    private readonly List<ConversationTurn> _history = new();
    private Button? _historyButton;
    private Control? _historyOverlay;
    private ScrollContainer? _historyScroll;
    private VBoxContainer? _historyRows;
    private bool _historyRestoreInput;

    private readonly record struct ConversationTurn(int Actor, int Person, string Name, string Question, string Answer);

    private void BuildHistory(Control talk)
    {
        _historyButton = Widgets.Button(Loc.T("대화 기록"), new Vector2(512, 10), new Vector2(88, 26), small: true);
        _historyButton.Name = "ConversationHistoryButton";
        _historyButton.TooltipText = $"{_historyButton.Text} · F3";
        _historyButton.FocusMode = FocusModeEnum.None;
        _historyButton.Pressed += OpenHistory;
        _historyButton.Hide();
        talk.AddChild(_historyButton);

        _historyOverlay = new Control
        {
            Name = "ConversationHistory",
            Size = Size,
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false,
        };
        // Put the modal above the campaign HUD, including the tutorial added after the action menu.
        var historyLayer = new CanvasLayer { Layer = (GetCanvasLayerNode()?.Layer ?? 0) + 1 };
        AddChild(historyLayer);
        historyLayer.AddChild(_historyOverlay);
        var backdrop = new ColorRect
        {
            Name = "HistoryBackdrop",
            Size = Size,
            Color = new Color(UiPalette.Void, 0.62f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        backdrop.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
            {
                CloseHistory();
                backdrop.AcceptEvent();
            }
        };
        _historyOverlay.AddChild(backdrop);

        const int width = 520;
        var panel = Widgets.Panel("panel_title", new Vector2(60, 38), new Vector2(width, 274));
        panel.Name = "HistoryPanel";
        panel.MouseFilter = MouseFilterEnum.Stop;
        _historyOverlay.AddChild(panel);
        panel.AddChild(Widgets.Text(Loc.T("최근 대화"), TextStyle.Heading, new Vector2(14, 10), new Vector2(430, 20), UiPalette.GoldHi));

        Button close = PanelChrome.CloseButton(width, "Esc / F3", () => CloseHistory());
        close.Name = "HistoryClose";

        close.FocusMode = FocusModeEnum.None;
        panel.AddChild(close);

        _historyScroll = new ScrollContainer
        {
            Name = "HistoryScroll",
            Position = new Vector2(14, 42),
            Size = new Vector2(width - 28, 216),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        panel.AddChild(_historyScroll);
        Widgets.StyleVerticalScroll(_historyScroll);
        _historyRows = new VBoxContainer
        {
            Name = "HistoryRows",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass,
        };
        _historyRows.AddThemeConstantOverride("separation", 5);
        _historyScroll.AddChild(_historyRows);
    }

    private void UpdateHistoryButton()
    {
        bool enabled = _context?.Person is not null;
        _historyButton!.Visible = enabled;
        _input!.Size = new Vector2(enabled ? 496 : 592, 26);
    }

    private static string ShortQuestion(string text)
    {
        string question = text.Trim();
        if (question.Length > HistoryQuestionLimit)
        {
            int end = char.IsHighSurrogate(question[HistoryQuestionLimit - 1]) ? HistoryQuestionLimit - 1 : HistoryQuestionLimit;
            question = question[..end] + "…";
        }

        return question;
    }

    private void RememberConversation(int actor, int person, string name, string text, string answer)
    {
        _history.Add(new ConversationTurn(actor, person, name, ShortQuestion(text), answer));
        int count = 0;
        for (int i = _history.Count - 1; i >= 0; i--)
        {
            ConversationTurn turn = _history[i];
            if (turn.Actor == actor && turn.Person == person && ++count > HistoryTurnsPerPerson)
            {
                _history.RemoveAt(i);
                break;
            }
        }

        if (_history.Count > HistoryTotalTurns)
        {
            _history.RemoveAt(0);
        }
    }

    private void OpenHistory()
    {
        if (!Visible || _context?.Person is not { } other || _historyOverlay is not { Visible: false })
        {
            return;
        }

        VBoxContainer rows = _historyRows!;
        ClearHistoryRows(rows);

        int actor = _context.Actor.Id;
        for (int i = _history.Count - 1; i >= 0; i--)
        {
            ConversationTurn turn = _history[i];
            if (turn.Actor != actor || turn.Person != other.Id)
            {
                continue;
            }

            if (rows.GetChildCount() > 0)
            {
                rows.AddChild(new HSeparator());
            }

            var pair = new VBoxContainer { Name = "HistoryTurn", MouseFilter = MouseFilterEnum.Pass };
            pair.AddThemeConstantOverride("separation", 2);
            pair.AddChild(HistoryText(Loc.F("나: {0}", turn.Question), UiPalette.Cream));
            pair.AddChild(HistoryText($"{turn.Name}: {turn.Answer}", UiPalette.GoldHi));
            rows.AddChild(pair);
        }

        if (rows.GetChildCount() == 0)
        {
            rows.AddChild(HistoryText(Loc.T("아직 주고받은 말이 없다."), UiPalette.Muted));
        }

        _historyRestoreInput = _input!.HasFocus();
        _input.ReleaseFocus();
        _historyOverlay.Show();
        _historyScroll!.ScrollVertical = 0;
    }

    private static Label HistoryText(string text, Color tone)
    {
        Label label = Widgets.Text(text, TextStyle.Small, Vector2.Zero, color: tone);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.MouseFilter = MouseFilterEnum.Ignore;
        return label;
    }

    private void CloseHistory(bool restoreFocus = true)
    {
        if (_historyOverlay is not { Visible: true })
        {
            return;
        }

        _historyOverlay.Hide();
        ClearHistoryRows(_historyRows!);
        if (_historyRestoreInput && restoreFocus)
        {
            _input?.GrabFocus();
        }
        _historyRestoreInput = false;
    }

    private static void ClearHistoryRows(VBoxContainer rows)
    {
        foreach (Node old in rows.GetChildren())
        {
            rows.RemoveChild(old);
            old.QueueFree();
        }
    }

    // Intercept F3 before the LineEdit and keep navigation inside the history while it is open.
    public override void _Input(InputEvent @event)
    {
        if (!Visible || @event is not InputEventKey { Pressed: true } key)
        {
            return;
        }

        if (HandleHistoryKey(key))
        {
            GetViewport().SetInputAsHandled();
        }
        else if (key.Keycode == Key.Escape && !key.Echo && _input is { } input && input.HasFocus())
        {
            // The focused LineEdit can consume Escape before CampaignScene receives unhandled keys.
            input.ReleaseFocus();
            GetViewport().SetInputAsHandled();
        }
    }

    private bool HandleHistoryKey(InputEventKey key)
    {
        if (_historyOverlay is { Visible: true })
        {
            if (!key.Echo && key.Keycode is Key.Escape or Key.F3)
            {
                CloseHistory();
                return true;
            }

            ScrollContainer scroll = _historyScroll!;
            int page = (int)scroll.Size.Y - 16;
            scroll.ScrollVertical += key.Keycode switch
            {
                Key.Up => -16,
                Key.Down => 16,
                Key.Pageup => -page,
                Key.Pagedown => page,
                _ => 0,
            };
            return true;
        }

        if (key.Keycode == Key.F3 && _historyButton is { Visible: true })
        {
            if (!key.Echo)
            {
                OpenHistory();
            }
            return true;
        }

        return false;
    }
}
