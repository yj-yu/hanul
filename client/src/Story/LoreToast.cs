using System;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Story;

/// <summary>A small notice that slides in when the viewer learns a lore entry; clicking it opens the codex there.</summary>
public partial class LoreToast : Button
{
    internal static readonly Rect2 MapDock = new(200, 34, 240, 20);
    private Rect2 _dock = MapDock;
    private Tween? _arrival;
    private readonly LoreNoticeBatch _batch = new();
    private int _lore = -1;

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
            _batch.Dismiss();
            _arrival?.Kill();
            _arrival = null;
            Position = _dock.Position;
            Visible = false;
            Opened?.Invoke(_lore);
        };
    }

    /// <summary>A conversation keeps its header clear until the player is back in the world.</summary>
    internal void SetCovered(bool covered)
    {
        if (_batch.Covered == covered)
        {
            return;
        }

        _batch.SetCovered(covered);
        if (covered)
        {
            _arrival?.Kill();
            _arrival = null;
            Position = _dock.Position;
        }

        Visible = _batch.Visible;
        if (Visible)
        {
            Modulate = new Color(1f, 1f, 1f, _batch.Opacity);
        }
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
        if (Visible)
        {
            Modulate = new Color(1f, 1f, 1f, _batch.Opacity);
        }
    }

    /// <summary>Shows that a lore entry was learnt; a second one within the time adds to the count instead.</summary>
    public void Announce(int lore, string name)
    {
        bool chime = _batch.Announce();
        Visible = _batch.Visible;
        Modulate = Colors.White;
        if (_batch.Extra > 0)
        {
            Text = Loc.F("새 이야기: {0} 외 {1}", name, _batch.Extra);
        }
        else
        {
            Text = Loc.F("새 이야기: {0}", name);
        }

        if (chime)
        {
            _arrival?.Kill();
            Position = _dock.Position;
            _arrival = UiFx.SlideIn(this, new Vector2(0, -3));
            GameAudio.Play("bookFlip2", -10f, 100);
        }

        TooltipText = Text + "\n" + Loc.T("눌러서 도감에서 읽기");
        _lore = lore;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        _batch.Advance((float)delta);
        if (_batch.Opacity < 1f)
        {
            Modulate = new Color(1f, 1f, 1f, _batch.Opacity);
        }

        if (!_batch.Visible)
        {
            Visible = false;
        }
    }
}
