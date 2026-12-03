using System.Collections.Generic;
using Godot;

namespace Hanul.Client.Ui;

/// <summary>A map order preview with a destination, travel time and the consequences of taking the route.</summary>
public sealed partial class PreviewCard : PanelContainer
{
    private const int FrameInset = 6;
    private const int MaxWidth = 204;
    private readonly Label _destination = new();
    private readonly Label _duration = new();
    private readonly VBoxContainer _details = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<Label> _rows = new();
    private Rect2 _frame;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.JourneyInk, UiTheme.CampaignDivider,
            UiTheme.RadiusCard, shadow: 3, content: new[] { 8, 6, 8, 6 }));

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.Space2);
        AddChild(column);

        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        header.AddThemeConstantOverride("separation", UiTheme.Space2);
        column.AddChild(header);
        Widgets.Style(_destination, TextStyle.Heading);
        _destination.AddThemeFontSizeOverride("font_size", UiTheme.JourneyPlaceSize);
        _destination.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _destination.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _destination.MouseFilter = MouseFilterEnum.Ignore;
        header.AddChild(_destination);

        Widgets.Style(_duration, TextStyle.Small, UiPalette.GoldHi);
        _duration.VerticalAlignment = VerticalAlignment.Center;
        _duration.MouseFilter = MouseFilterEnum.Ignore;
        header.AddChild(_duration);

        var divider = new HSeparator { MouseFilter = MouseFilterEnum.Ignore };
        divider.AddThemeStyleboxOverride("separator", new StyleBoxLine { Color = UiTheme.CampaignDivider, Thickness = 1 });
        column.AddChild(divider);
        _details.AddThemeConstantOverride("separation", UiTheme.Space1);
        column.AddChild(_details);
        Resized += AlignToFrame;
        MinimumSizeChanged += FitToFrame;
    }

    /// <summary>Hides the card until a route can be previewed.</summary>
    public void Clear() => Visible = false;

    /// <summary>Shows the card inside the supplied map frame.</summary>
    public void Show(string destination, string duration, IReadOnlyList<(string Text, Color Colour)> lines, Rect2 frame)
    {
        if (frame.Size.X <= 2 * FrameInset || frame.Size.Y <= 2 * FrameInset)
        {
            Clear();
            return;
        }

        _frame = frame;
        _destination.Text = destination;
        _duration.Text = duration;
        for (int i = 0; i < lines.Count; i++)
        {
            if (i == _rows.Count)
            {
                var row = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero);
                row.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _rows.Add(row);
                _details.AddChild(row);
            }

            Label label = _rows[i];
            (string text, Color colour) = lines[i];
            label.Text = text;
            if (label.GetThemeColor("font_color") != colour)
            {
                label.AddThemeColorOverride("font_color", colour);
            }

            label.Visible = true;
        }

        for (int i = lines.Count; i < _rows.Count; i++)
        {
            _rows[i].Visible = false;
        }

        bool appearing = !Visible;
        Visible = true;
        FitToFrame();
        if (appearing)
        {
            UiFx.PopIn(this);
        }
    }

    private void FitToFrame()
    {
        if (Visible)
        {
            Vector2 target = new(Mathf.Min(MaxWidth, _frame.Size.X - 2 * FrameInset), GetCombinedMinimumSize().Y);
            if (Size != target)
            {
                Size = target;
            }
            AlignToFrame();
        }
    }

    private void AlignToFrame()
    {
        if (Visible)
        {
            Position = new Vector2(
                Mathf.Max(_frame.Position.X + FrameInset, _frame.End.X - Size.X - FrameInset),
                Mathf.Max(_frame.Position.Y + FrameInset, _frame.End.Y - Size.Y - FrameInset));
        }
    }
}
