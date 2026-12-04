using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private enum RoadsideCaptionPriority { Wildlife, Rider, Consignment }

    private readonly record struct RoadsideCaption(string Name, Vector2 Bottom, float Distance, Color Tint,
        RoadsideCaptionPriority Priority, StyleBoxFlat? Surface);

    private const int RoadsideCaptionLimit = 16;
    private readonly Dictionary<string, FieldCaption> _roadsideCaptions = new(StringComparer.Ordinal);
    private readonly List<RoadsideCaption> _roadsideLabels = new();
    private readonly List<Rect2> _placedRoadsideLabels = new();
    private string? _roadsideCaptionLanguage;
    private Vector2 _roadsideHero;

    private void StageRoadsideCaption(string name, Vector2 bottom, Color tint,
        RoadsideCaptionPriority priority, StyleBoxFlat? surface = null)
    {
        _roadsideLabels.Add(new RoadsideCaption(name, bottom, bottom.DistanceSquaredTo(_roadsideHero), tint, priority, surface));
    }

    private void DrawRoadsideCaptions(Vector2 offset)
    {
        _placedRoadsideLabels.Clear();
        if (_postcardFrame || _roadsideLabels.Count == 0)
        {
            return;
        }

        _roadsideLabels.Sort(static (a, b) =>
        {
            int priority = b.Priority.CompareTo(a.Priority);
            return priority != 0 ? priority : a.Distance.CompareTo(b.Distance);
        });

        string language = Loc.Language;
        if (_roadsideCaptionLanguage != language)
        {
            ClearRoadsideCaptions();
            _roadsideCaptionLanguage = language;
        }

        // Keep clickable destination signs clear even when a traveller or cart passes the milestone.
        foreach (Exit exit in _exits)
        {
            if (ExitInView(exit))
            {
                Rect2 bounds = ExitTag(exit, FieldPoint(exit.Point, offset));
                if (!FieldActionOverlaps(bounds))
                {
                    _placedRoadsideLabels.Add(bounds.Grow(2f));
                }
            }
        }

        foreach (RoadsideCaption label in _roadsideLabels)
        {
            if (!_roadsideCaptions.TryGetValue(label.Name, out FieldCaption? caption))
            {
                if (_roadsideCaptions.Count >= RoadsideCaptionLimit)
                {
                    ClearRoadsideCaptions();
                }
                _roadsideCaptions.Add(label.Name, caption = ShapeFieldCaption(label.Name, language, PixelFont.Small, PixelFont.SmallSize));
            }

            Rect2 bounds = FieldTagBounds(caption, label.Bottom);
            bool crowded = false;
            foreach (Rect2 placed in _placedRoadsideLabels)
            {
                if (placed.Intersects(bounds))
                {
                    crowded = true;
                    break;
                }
            }

            if (!crowded && !FieldActionOverlaps(bounds))
            {
                DrawFieldTag(caption, bounds, label.Tint, label.Surface);
                _placedRoadsideLabels.Add(bounds.Grow(2f));
            }
        }
    }

    private void ClearRoadsideCaptions()
    {
        foreach (FieldCaption caption in _roadsideCaptions.Values)
        {
            caption.Line.Dispose();
        }
        _roadsideCaptions.Clear();
    }

    public override void _ExitTree() => ClearRoadsideCaptions();
}
