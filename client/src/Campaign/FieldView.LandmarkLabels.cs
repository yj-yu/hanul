using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly record struct LandmarkLabel(int Site, FieldCaption Caption, Rect2 Bounds, float Distance, bool Emptied);

    private readonly List<LandmarkLabel> _landmarkLabels = new();
    private readonly List<Rect2> _regionalPlaques = new();
    private StyleBoxFlat? _landmarkPlaque;

    private void StageLandmarkLabel(FieldSite site, Vector2 feet, FieldCaption caption, Rect2 bounds, bool emptied)
    {
        if (feet.X > -12f && feet.X < Width + 12f && feet.Y > -12f && feet.Y < Height + 24f)
        {
            _landmarkLabels.Add(new LandmarkLabel(site.Id, caption, bounds, site.Feet.DistanceSquaredTo(_hero), emptied));
        }
    }

    private void DrawLandmarkLabels()
    {
        if (_landmarkLabels.Count == 0)
        {
            return;
        }

        _landmarkLabels.Sort(static (a, b) =>
        {
            int distance = a.Distance.CompareTo(b.Distance);
            return distance != 0 ? distance : a.Site.CompareTo(b.Site);
        });

        foreach (LandmarkLabel label in _landmarkLabels)
        {
            if (FieldActionOverlaps(label.Bounds) || LandmarkLabelCrowded(label.Bounds))
            {
                continue;
            }

            _landmarkPlaque ??= UiTheme.Flat(UiTheme.JourneyInk, UiTheme.CampaignDivider, UiTheme.RadiusSmall);
            DrawFieldTag(label.Caption, label.Bounds, label.Emptied ? UiTheme.JourneySecondary : UiPalette.Cream, _landmarkPlaque);
        }
    }

    private bool LandmarkLabelCrowded(Rect2 bounds)
    {
        foreach (Rect2 plaque in _regionalPlaques)
        {
            if (plaque.Intersects(bounds))
            {
                return true;
            }
        }

        return false;
    }
}
