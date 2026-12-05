using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Shared.Sense;

namespace Hanul.Client.Ui;

/// <summary>
/// The command bar (` key): one line to type anything into ("내 아내 어디 있지", "save", "여우 설화", "돈 벌 일") and the
/// screens, deeds, codex entries, places and people it may mean, found by meaning with the sentence model and by name,
/// updated as the player types. Enter or a click takes the chosen line; the scene does what it points at.
/// </summary>
public partial class CommandBar : Control
{
    private const int Width = 420;
    private const int RowHeight = 24;
    private const int Rows = 9;

    private CampaignRun? _run;
    private LineEdit? _input;
    private VBoxContainer? _list;
    private Label? _hint;
    private List<CommandHit> _hits = new();
    private int _selected;
    private Tween? _tween;

    /// <summary>Raised with the chosen line after the bar has closed.</summary>
    public event Action<CommandHit>? Chosen;

    /// <summary>Whether the bar is up.</summary>
    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Position = Vector2.Zero;
        Size = new Vector2(640, 360);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;

        var dim = new ColorRect { Size = Size, Color = new Color(UiPalette.Void, 0.6f), MouseFilter = MouseFilterEnum.Stop };
        dim.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
            {
                Close();
            }
        };
        AddChild(dim);

        float left = (640 - Width) / 2f;
        var head = Widgets.Panel("panel_title", new Vector2(left, 40), new Vector2(Width, 44));
        head.MouseFilter = MouseFilterEnum.Stop;
        AddChild(head);
        head.AddChild(new TextureRect { Texture = UiKit.Icon("star"), Position = new Vector2(10, 7), TextureFilter = TextureFilterEnum.Nearest, MouseFilter = MouseFilterEnum.Ignore });
        head.AddChild(Widgets.Text(Loc.T("무엇이든 찾기"), TextStyle.Heading, new Vector2(24, 2), new Vector2(200, 14), UiPalette.GoldHi));
        _hint = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(150, 4), new Vector2(Width - 160, 12), UiPalette.Muted, HorizontalAlignment.Right);
        _hint.ClipText = true;
        head.AddChild(_hint);
        _input = new LineEdit
        {
            Position = new Vector2(8, 19),
            Size = new Vector2(Width - 16, 20),
            ClearButtonEnabled = true,
            CaretBlink = true,
        };
        _input.AddThemeStyleboxOverride("normal", UiKit.Box("well", 3));
        _input.AddThemeStyleboxOverride("focus", UiKit.Box("card_selected", 3));
        _input.AddThemeFontOverride("font", PixelFont.Large);
        _input.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize + 1);
        _input.AddThemeColorOverride("font_color", UiPalette.Cream);
        _input.AddThemeColorOverride("font_placeholder_color", UiPalette.Muted);
        _input.TextChanged += Refresh;
        _input.TextSubmitted += _ => Take(_selected);
        _input.GuiInput += OnInputKey;
        head.AddChild(_input);

        _list = new VBoxContainer { Position = new Vector2(left, 88), Size = new Vector2(Width, Rows * (RowHeight + 3)), MouseFilter = MouseFilterEnum.Ignore };
        _list.AddThemeConstantOverride("separation", 3);
        AddChild(_list);
    }

    /// <summary>Opens the bar with the caret in it; starts the sentence model warming if it has not yet.</summary>
    public void Open(CampaignRun run)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        run.WarmSense();
        Visible = true;
        _input!.Text = string.Empty;
        _input.PlaceholderText = Loc.T("화면, 할 일, 도감, 서책, 고을, 사람을 말로 찾기 (예: 저장, 돈 벌 일, 여우 이야기, 내 아내)");
        Refresh(string.Empty);
        _input.GrabFocus();
        if (!UiFx.Still)
        {
            _tween?.Kill();
            Modulate = new Color(1f, 1f, 1f, 0f);
            _tween = CreateTween();
            _tween.TweenProperty(this, "modulate:a", 1f, UiTheme.Quick);
        }

        GameAudio.Play("bookOpen", -12f, 100);
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        _input?.ReleaseFocus();
        Visible = false;
    }

    /// <summary>Keys while open; the bar keeps them all so nothing behind it answers.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!Visible)
        {
            return false;
        }

        if (key.Keycode == Key.Escape)
        {
            Close();
        }
        else if (_input is { } input && !input.HasFocus())
        {
            input.GrabFocus();
        }

        return true;
    }

    private void OnInputKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key)
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.Up:
                Select(_selected - 1);
                _input!.AcceptEvent();
                break;
            case Key.Down or Key.Tab:
                Select(_selected + (key.Keycode == Key.Tab && key.ShiftPressed ? -1 : 1));
                _input!.AcceptEvent();
                break;
            case Key.Escape:
                Close();
                _input!.AcceptEvent();
                break;
            case Key.Quoteleft when _input!.Text.Length == 0:
                Close();
                _input.AcceptEvent();
                break;
        }
    }

    private void Refresh(string words)
    {
        if (_run is null || _list is null)
        {
            return;
        }

        _hits = _run.Find(words, Rows);
        _hint!.Text = Loc.T("↑↓ 선택 / Enter 열기 / Esc 닫기");
        foreach (Node child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        for (int i = 0; i < _hits.Count; i++)
        {
            _list.AddChild(Row(_hits[i], i));
        }

        if (_hits.Count == 0 && words.Trim().Length > 0)
        {
            var none = Widgets.Panel("panel", Vector2.Zero, new Vector2(Width, RowHeight));
            none.CustomMinimumSize = new Vector2(Width, RowHeight);
            none.AddChild(Widgets.Text(Loc.T("맞는 것을 찾지 못했다. 다르게 말해 보세요."), TextStyle.Muted, new Vector2(10, 5), new Vector2(Width - 20, 12)));
            _list.AddChild(none);
        }

        Select(string.IsNullOrWhiteSpace(words) ? -1 : 0);
    }

    private Control Row(CommandHit hit, int index)
    {
        var row = new Panel { CustomMinimumSize = new Vector2(Width, RowHeight), MouseFilter = MouseFilterEnum.Stop };
        Widgets.Skin(row, "card");
        row.AddChild(new TextureRect
        {
            Texture = UiKit.Icon(IconOf(hit.Kind)),
            Position = new Vector2(7, 7),
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
        });
        var kind = Widgets.Text(KindName(hit.Kind), TextStyle.Muted, new Vector2(20, 5), new Vector2(44, 12), UiPalette.Gold);
        kind.ClipText = true;
        row.AddChild(kind);
        var name = Widgets.Text(hit.Text, TextStyle.Small, new Vector2(66, 4), new Vector2(Width - 200, 14), UiPalette.Cream);
        name.ClipText = true;
        row.AddChild(name);
        var detail = Widgets.Text(hit.Detail, TextStyle.Muted, new Vector2(Width - 134, 5), new Vector2(124, 12), UiPalette.Muted, HorizontalAlignment.Right);
        detail.ClipText = true;
        row.AddChild(detail);
        row.MouseEntered += () => Select(index);
        row.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Take(index);
                AcceptEvent();
            }
        };
        if (!UiFx.Still)
        {
            UiFx.PopIn(row, 0.015 * index);
        }

        return row;
    }

    private void Select(int index)
    {
        _selected = Math.Clamp(index, -1, _hits.Count - 1);
        int i = 0;
        foreach (Node child in _list!.GetChildren())
        {
            if (child is Panel row && i < _hits.Count)
            {
                Widgets.Skin(row, i == _selected ? "card_selected" : "card");
                i++;
            }
        }
    }

    private void Take(int index)
    {
        if (index < 0 && _hits.Count > 0)
        {
            Select(0);
            return;
        }
        if (index < 0 || index >= _hits.Count)
        {
            GameAudio.Play("error_001", -12f, 100);
            return;
        }

        CommandHit hit = _hits[index];
        if (hit.Entry is { Kind: MeaningKind.Menu } entry && _run!.CommandAvailable?.Invoke(entry.Handle) == false)
        {
            RestoreAfterFailure(Loc.T("지금은 할 수 없다"));
            return;
        }

        Close();
        GameAudio.Play("select_001", -10f, 100);
        Chosen?.Invoke(hit);
    }

    internal void RestoreAfterFailure(string message)
    {
        Visible = true;
        Refresh(_input!.Text);
        _input.GrabFocus();
        _hint!.Text = message;
    }

    private static string IconOf(MeaningKind? kind) => kind switch
    {
        MeaningKind.Menu => "seal",
        MeaningKind.Place => "map",
        MeaningKind.Person => "heart",
        MeaningKind.Lore => "scroll",
        MeaningKind.Book => "book",
        _ => "star",
    };

    private static string KindName(MeaningKind? kind) => kind switch
    {
        MeaningKind.Menu => Loc.T("화면"),
        MeaningKind.Place => Loc.T("고을"),
        MeaningKind.Person => Loc.T("사람"),
        MeaningKind.Lore => Loc.T("도감"),
        MeaningKind.Book => Loc.T("서책"),
        _ => Loc.T("할 일"),
    };
}
