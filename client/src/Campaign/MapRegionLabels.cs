using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

/// <summary>Places region names in screen space and retains shaped text between redraws.</summary>
internal sealed class MapRegionLabels
{
    internal enum Rank { Hover, Destination, Capital, Town }

    private const int NameSize = 9;
    private static readonly Color Outline = new("#19201f");
    private readonly Rect2 _bounds;
    private readonly Dictionary<string, Caption> _captions = new(StringComparer.Ordinal);
    private readonly List<Candidate> _candidates = new();
    private readonly List<Placement> _placed = new();
    private (Vector2[] Regions, Vector2 Camera, float Zoom, int Hover, int Destination, string Language)? _view;
    private StyleBox? _pinSurface;

    private readonly record struct Caption(TextLine Line, Vector2 Size);
    private readonly record struct Candidate(Vector2 Point, float Radius, string Name, Rank Priority);
    private readonly record struct Placement(Caption Caption, Rect2 Bounds, Rank Priority);

    public MapRegionLabels(Rect2 frame) => _bounds = frame.Grow(-3f);

    public bool Begin(Vector2[] regions, Vector2 camera, float zoom, int hover, int destination)
    {
        string language = Loc.Language;
        var view = (regions, camera, zoom, hover, destination, language);
        if (_view == view)
        {
            return false;
        }

        if (_view?.Language != language)
        {
            Release();
        }

        _view = view;
        _candidates.Clear();
        _placed.Clear();
        return true;
    }

    public void Add(Vector2 point, float radius, string name, Rank rank)
    {
        if (_bounds.Grow(12f).HasPoint(point))
        {
            _candidates.Add(new Candidate(point, radius, name, rank));
        }
    }

    public void Place()
    {
        PlaceRank(Rank.Hover);
        PlaceRank(Rank.Destination);
        PlaceRank(Rank.Capital);
        PlaceRank(Rank.Town);
    }

    public void Draw(CanvasItem canvas, bool pins)
    {
        Rid item = canvas.GetCanvasItem();
        foreach (Placement label in _placed)
        {
            if ((label.Priority <= Rank.Destination) != pins)
            {
                continue;
            }

            var textOffset = new Vector2(pins ? 4f : 2f, 1f);
            Vector2 origin = label.Bounds.Position + textOffset;
            if (pins)
            {
                _pinSurface ??= UiKit.Box("campaign_plate");
                canvas.DrawStyleBox(_pinSurface, label.Bounds);
            }
            else
            {
                label.Caption.Line.DrawOutline(item, origin, 1, Outline);
            }

            Color color = label.Priority == Rank.Destination ? UiPalette.GoldHi : Colors.White;
            label.Caption.Line.Draw(item, origin, color);
        }
    }

    public void Release()
    {
        foreach (Caption caption in _captions.Values)
        {
            caption.Line.Dispose();
        }

        _captions.Clear();
        _placed.Clear();
        _view = null;
    }

    private void PlaceRank(Rank rank)
    {
        foreach (Candidate candidate in _candidates)
        {
            if (candidate.Priority != rank)
            {
                continue;
            }

            Caption caption = Shape(candidate.Name);
            bool pin = rank <= Rank.Destination;
            Vector2 size = caption.Size + new Vector2(pin ? 8f : 4f, 3f);
            float left = Mathf.Round(candidate.Point.X - size.X * 0.5f);
            if (pin && size.X <= _bounds.Size.X)
            {
                left = Mathf.Clamp(left, _bounds.Position.X, _bounds.End.X - size.X);
            }

            float below = candidate.Point.Y + candidate.Radius + 3f;
            if (!TryPlace(new Rect2(left, below, size.X, size.Y), caption, rank) && pin)
            {
                float above = candidate.Point.Y - candidate.Radius - size.Y - 3f;
                TryPlace(new Rect2(left, above, size.X, size.Y), caption, rank);
            }
        }
    }

    private bool TryPlace(Rect2 bounds, Caption caption, Rank rank)
    {
        if (!_bounds.Encloses(bounds))
        {
            return false;
        }

        Rect2 gap = bounds.Grow(1f);
        foreach (Placement label in _placed)
        {
            if (gap.Intersects(label.Bounds))
            {
                return false;
            }
        }

        _placed.Add(new Placement(caption, bounds, rank));
        return true;
    }

    private Caption Shape(string name)
    {
        if (!_captions.TryGetValue(name, out Caption caption))
        {
            var line = new TextLine();
            line.AddString(name, PixelFont.Small, NameSize, Loc.Language);
            caption = new Caption(line, line.GetSize().Ceil());
            _captions.Add(name, caption);
        }

        return caption;
    }
}
