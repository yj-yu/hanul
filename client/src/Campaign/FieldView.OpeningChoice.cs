using Godot;

namespace Hanul.Client.Campaign;

internal enum FirstRoadChoice { None, Host, Convoy, Town, Traveller }

internal readonly record struct FirstRoadAim(FirstRoadChoice Choice, string Name, int Person = -1,
    Vector2? Anchor = null, string? Destination = null, int Region = -1);

public partial class FieldView
{
    private (int First, int End) _openingHostSlots, _openingTravellerSlots;
    private bool _openingRoadReady;

    // The suspended field owns the actual walkers and cart. Keep the traveller a
    // few strides ahead on their own lane, without advancing the campaign clock.
    private void StageOpeningRoad()
    {
        _openingRoadReady = false;
        _openingHostSlots = _openingTravellerSlots = default;
        if (_run is not { Hero: { } hero } run || !_hasTown || _sea || OnWay) return;
        SurveyCrossroads(AtJunction);
        UpdateRally(run.World);
        TendTraveller(run.World, hero, 1f / 3f);
        if (_traveller is { } walker)
        {
            walker.Invitation = .24f;
            walker.Moving = false;
            walker.Stride = 0f;
        }
        _openingRoadReady = true;
    }

    private bool ShowingFirstRoad => _openingRoadReady && !Active && _openingShot == 2
        && _openingStep == DepartureStep.Ready && _openingLandscape is { } scene
        && HasOpeningLandscape(scene.Run, _region) && !_spatialDirty && SpatialActive;

    internal FirstRoadAim OpeningRoadKey(bool convoy)
    {
        if (!ShowingFirstRoad) return default;
        var run = _openingLandscape!.Run;
        var view = _spatial!;
        if (!convoy)
        {
            if (_waitingHost is { } host && _waitingFeet is { } feet)
                return new(FirstRoadChoice.Host, run.PersonName(host.Id), host.Id, view.OpeningAnchor(feet, 11f));
            return new(FirstRoadChoice.Town, run.RegionName(_region), Region: _region);
        }
        if (_rallyOffer is { } offer && ColumnCartFeet is { } cart
            && _hero.DistanceSquaredTo(_gate) < 110f * 110f)
            return new(FirstRoadChoice.Convoy, run.RegionName(offer.To), Anchor: view.OpeningAnchor(cart, 9f), Region: offer.To);
        if (_traveller is { Visible: true, Joined: false } walk && _shownTraveller is { } shown && shown.Id == walk.Id)
            return new(FirstRoadChoice.Traveller, run.PersonName(walk.Id), walk.Id,
                view.OpeningAnchor(shown.Feet, 11f), run.RegionName(walk.Offer.To), walk.Offer.To);
        return default;
    }

    internal FirstRoadAim PointOpeningRoad(Vector2 at)
    {
        if (!ShowingFirstRoad || !new Rect2(0, 0, Width, Height).HasPoint(at)) return default;
        var view = _spatial!;
        bool Hit((int First, int End) slots) => view.HitsFieldParty(at, slots.First, slots.End, exactGate: true);
        if (_waitingFeet.HasValue && Hit(_openingHostSlots)) return OpeningRoadKey(false);
        if (_rallyOffer.HasValue && ColumnCartFeet.HasValue
            && (view.HitsFieldCart(at) || Hit((_watchFirstSlot, _watchEndSlot)))) return OpeningRoadKey(true);
        if (_shownTraveller.HasValue && Hit(_openingTravellerSlots)) return OpeningRoadKey(true);
        return default;
    }

    // Enter has now installed the real run and input owner. Commit only the
    // approach. Esc, stopping at the post, and setting out stay ordinary play.
    internal void FollowOpeningRoad(FirstRoadAim aim)
    {
        if (!_openingRoadReady) return;
        _openingRoadReady = false;
        if (!TownWalkAllowed || _walkTo != null || _moving || _spatialDirty
            || _run is not { HeroMode: true, Autoplay: false, AutoResolvingBattle: null,
                Hero: { Army: < 0, Follows: < 0 } hero } run || run.World.Tick != 0
            || _rallyStamp != (run.World, 0, hero.Id, _region) || run.StationaryTownOf(hero) != _region) return;

        switch (aim.Choice)
        {
            case FirstRoadChoice.Host when _waitingFeet.HasValue && _waitingHost?.Id == aim.Person
                && run.GateHostAt(_region) == aim.Person && !run.OnSearchShift(_region, aim.Person):
            case FirstRoadChoice.Town when _region == aim.Region:
                WalkToTownGate(square: true);
                break;
            case FirstRoadChoice.Convoy when _rallyOffer is { } offer && offer.To == aim.Region:
                BeginRallyWalk(offer);
                break;
            case FirstRoadChoice.Traveller when _traveller is { Visible: true, Joined: false } walk
                && walk.Id == aim.Person && walk.Offer.To == aim.Region
                && !run.OnSearchShift(_region, walk.Id):
                FollowTraveller(walk);
                break;
        }
    }
}

internal sealed partial class TownSpatialView
{
    internal Vector2? OpeningAnchor(Vector2 feet, float height)
    {
        if (!TryProjectFieldGround(feet, out _)) return null;
        var point = ProjectToView(SpriteOrigin(feet) + _camera.GlobalTransform.Basis.Y * height);
        return new Rect2(Vector2.Zero, RenderSize).HasPoint(point) ? point : null;
    }
}
