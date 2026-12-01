using System;
using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Story;

/// <summary>A small notice that slides in when the viewer learns a lore entry; clicking it opens the codex there.</summary>
public partial class LoreToast : Button
{
    private const float ShowSeconds = 4.5f;
    internal static readonly Rect2 MapDock = new(200, 34, 240, 20);
    private Rect2 _dock = MapDock;
    private Tween? _arrival;
    private bool _covered;
    private float _left;
    private int _lore = -1;
    private int _extra;

    /// <summary>Raised with the lore index when the notice is clicked.</summary>
    public event Action<int>? Opened;

    public override void _Ready()
    {
        Position = _dock.Position;
        Size = _dock.Size;
        FocusMode = FocusModeEnum.None;
        ClipText = true;
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddThemeStyleboxOverride("normal", UiKit.Box("chip_gold"));
        AddThemeStyleboxOverride("hover", UiKit.Box("chip_gold"));
        AddThemeStyleboxOverride("pressed", UiKit.Box("chip_gold"));
        AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        AddThemeFontOverride("font", PixelFont.Bold);
        AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
        foreach (string slot in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
        {
            AddThemeColorOverride(slot, UiPalette.OnGold);
        }

        Icon = UiKit.Icon("book");
        AddThemeConstantOverride("h_separation", 4);
        Visible = false;
        Pressed += () =>
        {
            _left = 0f;
            Visible = false;
            Opened?.Invoke(_lore);
        };
    }

    /// <summary>A conversation keeps its header clear until the player is back in the world.</summary>
    internal void SetCovered(bool covered)
    {
        if (_covered == covered)
        {
            return;
        }

        _covered = covered;
        if (covered)
        {
            _arrival?.Kill();
            _arrival = null;
            Position = _dock.Position;
        }

        Visible = !covered && _left > 0f;
    }

    /// <summary>Places the notice outside the active exploration frame.</summary>
    internal void Dock(Rect2 slot)
    {
        if (_dock == slot)
        {
            return;
        }

        _dock = slot;
        _arrival?.Kill();
        _arrival = null;
        Position = slot.Position;
        Size = slot.Size;
        if (Visible && _left > 0.6f)
        {
            Modulate = Colors.White;
        }
    }

    /// <summary>Shows that a lore entry was learnt; a second one within the time adds to the count instead.</summary>
    public void Announce(int lore, string name)
    {
        bool showing = _left > 0f;
        Visible = !_covered;
        Modulate = Colors.White;
        if (showing)
        {
            _extra++;
            Text = Loc.F("새 이야기: {0} 외 {1}", name, _extra);
        }
        else
        {
            _extra = 0;
            Text = Loc.F("새 이야기: {0}", name);
            if (!_covered)
            {
                _arrival = UiFx.SlideIn(this, new Vector2(0, -3));
            }
        }

        TooltipText = Text + "\n" + Loc.T("눌러서 도감에서 읽기");
        _lore = lore;
        _left = ShowSeconds;
        if (!_covered)
        {
            GameAudio.Play("bookFlip2", -10f, 100);
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        _left -= (float)delta;
        if (_left < 0.6f)
        {
            Modulate = new Color(1f, 1f, 1f, Math.Max(0f, _left / 0.6f));
        }

        if (_left <= 0f)
        {
            Visible = false;
        }
    }
}
