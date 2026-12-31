using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

// Keep labels for the largest page actually visited. A short page needs
// neither the empty rows below it nor columns from every other tab.
internal sealed class PanelTable
{
    private readonly List<Label> _labels = new();
    private (string Title, int X)[] _columns = [];
    internal IReadOnlyList<(string Title, int X)> Titles => _columns;
    private int _right, _top, _step, _used, _shown;

    public void Begin(Control owner, (string Title, int X)[] columns, int width, int top, int rowHeight)
    {
        _columns = columns;
        _right = width - 10;
        _top = top;
        _step = rowHeight;
        _used = 0;
        for (int i = 0; i < columns.Length; i++)
            Write(owner, i, top - rowHeight - 3, columns[i].Title, UiPalette.Muted);
    }

    public void Row(Control owner, int row, string[] text, Color tint)
    {
        for (int i = 0; i < _columns.Length && i < text.Length; i++)
            Write(owner, i, _top + row * _step - 1, text[i], tint);
    }

    public void End()
    {
        for (int i = _used; i < _shown; i++) _labels[i].Hide();
        _shown = _used;
    }

    private void Write(Control owner, int column, int y, string text, Color tint)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (_used == _labels.Count)
        {
            var label = new Label { ClipText = true, MouseFilter = Control.MouseFilterEnum.Ignore };
            PixelFont.Apply(label, small: true);
            owner.AddChild(label);
            _labels.Add(label);
        }
        var item = _labels[_used++];
        int x = _columns[column].X;
        int end = column + 1 < _columns.Length ? _columns[column + 1].X - 2 : _right;
        item.Position = new Vector2(x, y);
        item.Size = new Vector2(end - x, _step);
        item.Text = text;
        item.AddThemeColorOverride("font_color", tint);
        item.Show();
    }
}
