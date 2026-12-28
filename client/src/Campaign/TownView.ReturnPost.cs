using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The banner remembers a place, never a queued command. A visit to a
    // neighbour can interrupt the walk without spending a tick on the road.
    private TownDirections? _returnPost;
    private bool OpenPost(TownDirections trip) =>
        trip.Sortie is int id && trip.To != trip.From && CanContinue(trip)
        && (trip.News is { } news ? _run!.NewsRoad(_region, news) == trip.To : _run!.CanLeadToPost(id, trip));

    private bool CanTurnCompany => _returnPost != null && CanOpenTownGuide && !Card.Visible
        && _streetSpeaker == null && !HasDetour && _outboundRoad == null
        && (_firstWalkCaption != null || (_walkPath.Count == 0 && _pendingNpc == null));

    private bool AtRestWithPost => CanTurnCompany && !_moving && !_walkingToPlaza;
    private void ShowPostActions(string? nearby)
    {
        string town = _run!.RegionName(_returnPost!.To);
        string road = Loc.IsEnglish ? $"Back to the {town} road" : $"{town} 이정표로";
        ShowRoadChoice(nearby, road);
    }

    private bool OfferingPost => AtRestWithPost && _townActionCaption!.Visible && _townActionLayout is { Post: true };

    private bool AtStandard(Vector2 at)
    {
        if (!CanTurnCompany) return false;
        if (TownActionBounds()?.HasPoint(at) == true) return OfferingPost;
        return PointsAtCompanyFlag(at) || (SpatialActive && _spatial!.WaySwallowPoint is { } bird
            && at.DistanceTo(bird) <= Mathf.Max(8f, _zoom * 9f));
    }

    private bool ClickStandard(Vector2 at)
    {
        if (!AtStandard(at)) return false;
        if (OnLocalAction(at))
            InteractOnStreet();
        else ReturnToStandard();
        return true;
    }

    private void ReturnToStandard()
    {
        if (_returnPost is not { } post) return;
        if (OpenPost(post)) BeginDeparture(post);
        else
        {
            _returnPost = null;
            DispatchChanged();
        }
    }
}
