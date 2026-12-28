using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public sealed partial class DoorCard
{
    // Only used for a keeper in a room. Street guides, field orders and the
    // other callers of DoorCard keep their own sizes and keyboard behaviour.
    internal Func<float>? CounterTop { get; init; }
    private StyleBox? _chosenRow, _plainRow;
    private Panel? _aside;

    private void PrepareCounter()
    {
        Widgets.Skin(this, "journey_masthead");
        _title!.AddThemeFontSizeOverride("font_size", UiTheme.JourneyPlaceSize);
        _body!.AddThemeFontSizeOverride("font_size", UiTheme.CampaignReadingSize);
        _body.AddThemeColorOverride("font_color", UiTheme.JourneySecondary);
        _body.AddThemeConstantOverride("line_spacing", 0);
        _body.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _well!.Hide();

        // A single illuminated row makes the current keyboard action legible
        // even when disabled. Every row retains its real Button hit box.
        _plainRow = UiTheme.Flat(Colors.Transparent, Colors.Transparent, 0, 0, content: [5, 0, 3, 0]);
        _chosenRow = UiTheme.Flat(UiTheme.AccentSoft, UiTheme.JourneyBrass, 2, content: [5, 0, 3, 0]);
        foreach (var row in _rows)
        {
            row.AddThemeFontSizeOverride("font_size", UiTheme.CommandTabSize);
            row.AddThemeColorOverride("font_disabled_color", UiPalette.CreamLo);
            row.AddThemeStyleboxOverride("hover", _chosenRow);
            row.AddThemeStyleboxOverride("pressed", _chosenRow);
            row.AddThemeStyleboxOverride("hover_pressed", _chosenRow);
        }

        // Keep long descriptions below the two speakers. Selection, warnings
        // and receipts never displace another action under the mouse.
        _aside = Widgets.Panel("campaign_note", Vector2.Zero, new Vector2(228, 32));
        AddChild(_aside);
        MoveChild(_aside, 0);
        _selectedHint!.VerticalAlignment = VerticalAlignment.Center;
        _notice!.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _notice.VerticalAlignment = VerticalAlignment.Center;
    }

    private void HighlightCounterRow(Button row, bool selected)
    {
        var style = selected ? _chosenRow! : _plainRow!;
        if (row.GetThemeStylebox("normal") == style) return;
        row.AddThemeStyleboxOverride("normal", style);
        row.AddThemeStyleboxOverride("disabled", style);
        row.AddThemeColorOverride("font_color", selected ? UiPalette.GoldHi : UiPalette.Cream);
    }

    private void UpdateCounterHint(DoorChoice? choice)
    {
        bool message = !string.IsNullOrEmpty(_notice!.Text);
        _notice.Visible = message;
        _selectedHint!.Visible = !message && _selectedHint.Text.Length > 0;
        _aside!.Visible = message || _selectedHint.Visible;
        _selectedHint.AddThemeColorOverride("font_color",
            choice?.Blocked != null ? UiPalette.GoldHi : UiPalette.Cream);
    }

    private void LayoutCounter(float clockBottom)
    {
        const float bottom = TownView.Height - 6;
        const float inset = 9f;
        float top = Mathf.Clamp(Mathf.Ceil(clockBottom + 2f), 45f, 54f);
        float line = _body!.GetThemeFont("font").GetHeight(_body.GetThemeFontSize("font_size"));
        _body.Visible = !string.IsNullOrWhiteSpace(_body.Text);
        float bodyHeight = _body.Visible ? Mathf.Ceil(Math.Min(3, _body.GetLineCount()) * line) + 2f : 0f;
        _body.Size = new Vector2(CardWidth - 26, bodyHeight);
        float start = BodyTop + bodyHeight + 5f;
        float stride = Mathf.Min(21f, Mathf.Floor((bottom - top - start - 6f) / Math.Max(1, _choices.Count)));
        for (int i = 0; i < _rows.Count; i++)
        {
            Button row = _rows[i];
            row.Visible = i < _choices.Count;
            if (!row.Visible) continue;
            row.Position = new Vector2(inset, start + i * stride);
            row.Size = new Vector2(CardWidth - 2 * inset, stride - 1);
            row.Disabled = _choices[i].Blocked != null;
            UpdateRowText(i);
        }
        float height = start + _choices.Count * stride + 6;
        Size = new Vector2(CardWidth, height);
        Position = new Vector2(TownView.Width - CardWidth - 6, Mathf.Floor((top + bottom - height) / 2f));
        _aside!.Position = new Vector2(12, bottom - _aside.Size.Y) - Position;
        _notice!.Position = _selectedHint!.Position = _aside.Position + new Vector2(8, 3);
        _notice.Size = _selectedHint.Size = _aside.Size - new Vector2(16, 6);
        UpdateSelectedHint();
    }
}
