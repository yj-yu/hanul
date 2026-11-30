using System.Collections.Generic;
using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// A small card that follows the cursor to say what an order would do before it is given (ui-principles 6): a
/// coloured title and a few short lines. It never takes the mouse.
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

    /// <summary>Shows the card beside <paramref name="cursor"/> (canvas pixels), rebuilding it only when its words change.</summary>
    public void Show(string title, Color titleColour, IReadOnlyList<(string Text, Color Colour)> lines, Vector2 cursor)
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
        Vector2 at = cursor + new Vector2(12, 10);
        at.X = Mathf.Min(at.X, 640 - Size.X - 2);
        at.Y = Mathf.Min(at.Y, 360 - Size.Y - 2);
        Position = at;
        if (appearing)
        {
            UiFx.PopIn(this);
        }
    }
}
