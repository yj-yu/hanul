using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Vector2[]? _newsPreview;
    private float _newsFlight;
    private bool _newsWingVisible;

    // A preview belongs only to the conversation. It never replaces an
    // interrupted walk or gives WalkStep a destination to act on.
    internal void PreviewNewsWalk(Vector2[] lane)
    {
        _newsPreview = lane.Length > 1 ? lane : null;
        _newsFlight = 0f;
    }

    internal void EndNewsPreview() => _newsPreview = null;

    private void FoldNewsWing(TownSpatialView view)
    {
        if (!_newsWingVisible) return;
        view.HideWaySwallow();
        _newsWingVisible = false;
    }

    private void StageNewsWing(TownSpatialView view, float delta)
    {
        if (_streetSpeaker == null) EndNewsPreview();
        float passed = _newsPreview != null ? 0f : StreetProgress();
        var lane = _newsPreview ?? (passed >= 0f ? _streetWalk : null);
        bool preview = _newsPreview != null;
        bool rejoining = _outboundRoad is { Sortie: not null } trip && trip.From != trip.To;
        bool flying = preview || (lane != null && _streetSpeaker == null && !HasDetour && (FollowingStreetNews || rejoining));
        // The ordinary street clock stops while speaking. Only the paper
        // bird and the light on this lane need a clock of their own.
        bool still = UiFx.Still || GameOptions.LowGraphics;
        if (flying && !still) _newsFlight += delta;
        view.ShowRoadRibbon(lane, flying ? _newsFlight : _time, passed);
        if (!flying || lane == null)
        {
            if (CanTurnCompany && _companySize > 0)
            {
                view.ShowWaySwallow(_companyFile[0].Feet, Vector2.Down, _time, still || !_moving,
                    rise: 21f, scale: .72f);
                _newsWingVisible = true;
            }
            else FoldNewsWing(view);
            return;
        }

        // WalkStep consumes the head of the route. Start at the current feet,
        // tracing just the next two tiles even on the longest road to the gate.
        float ahead = preview && !still ? Tile * (1f + 1.25f * Mathf.SmoothStep(0f, .62f, _newsFlight))
            : Tile * 2.25f;
        Vector2 at = _hero, heading = Vector2.Zero;
        int next = preview ? 1 : lane.Length - _walkPath.Count;
        for (int i = next; i < lane.Length && ahead > 0; i++)
        {
            Vector2 leg = lane[i] - at;
            float length = leg.Length();
            if (length < .001f) continue;
            heading = leg / length;
            at += heading * Mathf.Min(ahead, length);
            ahead -= length;
        }
        // Don't let a last short step (or the speaker standing on the
        // outgoing path) put the wings directly over either face.
        bool visiting = !preview && WalkingToContact;
        float foldAt = visiting ? 10f : Tile;
        if (at.DistanceSquaredTo(_hero) < foldAt * foldAt
            || _streetSpeaker is { } npc && at.DistanceSquaredTo(npc.Position) < Tile * Tile)
            FoldNewsWing(view);
        else
        {
            // On entry the ridge and first row of trees can cover the whole
            // short walk. Clear the roof, then settle above the two speakers.
            float rise = visiting ? Mathf.Lerp(27f, 12f, Mathf.SmoothStep(0, 4 * Tile, passed)) : 0f;
            view.ShowStreetSwallow(_hero, at, heading, _newsFlight, still, rise);
            _newsWingVisible = true;
        }
    }
}

internal sealed partial class TownSpatialView
{
    internal void ShowStreetSwallow(Vector2 walker, Vector2 feet, Vector2 direction, float seconds, bool still, float rise)
    {
        ShowWaySwallow(feet, direction, seconds, still, rise: rise);
        var body = _waySwallow!.Body;
        // On a road coming towards the camera the reply box and the walking
        // prompt can both cover the bird. Climb above the walker's shoulders
        // without sliding the shadow off the paving or changing the camera.
        float gap = (ProjectToView(body.Position).Y - GroundToView(walker).Y) / ActorZoom;
        body.Position += Vector3.Up * Mathf.Clamp(gap + 23f, 0f, 34f);
        body.Scale = Vector3.One * Mathf.Lerp(.9f, .7f, Mathf.SmoothStep(1.25f, 2.3f, ActorZoom));
    }
}
