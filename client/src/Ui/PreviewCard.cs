using System.Collections.Generic;
using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// A compact preview of what an order would do before it is given, placed inside the map frame.
/// </summary>
public sealed partial class PreviewCard : PanelContainer
{
    private readonly VBoxContainer _column = new() { MouseFilter = MouseFilterEnum.Ignore };
    private string _shown = string.Empty;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.SurfaceRaised, UiTheme.HairlineStrong, UiTheme.RadiusCard, shadow: 6, content: new[] { 5, 2, 5, 3 }));
        _column.AddThemeConstantOverride("separation", 0);
        AddChild(_column);
    }

    /// <summary>Hides the card.</summary>
    public void Clear()
    {
        Visible = false;
        _shown = string.Empty;
    }

    /// <summary>Shows the card at the bottom of the supplied frame and rebuilds it when its words change.</summary>
    public void Show(string title, Color titleColour, IReadOnlyList<(string Text, Color Colour)> lines, Rect2 frame)
    {
        string key = title + string.Concat(System.Linq.Enumerable.Select(lines, l => "\n" + l.Text));
        if (key != _shown)
        {
            _shown = key;
            foreach (Node child in _column.GetChildren())
            {
                _column.RemoveChild(child);
                child.QueueFree();
            }

            _column.AddChild(Widgets.Text(title, TextStyle.Small, Vector2.Zero, color: titleColour));
            foreach ((string text, Color colour) in lines)
            {
                _column.AddChild(Widgets.Text(text, TextStyle.Muted, Vector2.Zero, color: colour));
            }

            Size = Vector2.Zero;
            Size = GetCombinedMinimumSize();
        }

        bool appearing = !Visible;
        Visible = true;
        Position = new Vector2(
            Mathf.Max(frame.Position.X + 4, frame.End.X - Size.X - 4),
            Mathf.Max(frame.Position.Y + 4, frame.End.Y - Size.Y - 4));
        if (appearing)
        {
            UiFx.PopIn(this);
        }
    }
}
