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
            return new(FirstRoadChoice.Town, run.RegionName(_region), Anchor: view.OpeningGateAnchor(), Region: _region);
        }
        if (_rallyOffer is { } offer && ColumnCartFeet is { } cart
            && _hero.DistanceSquaredTo(_gate) < 110f * 110f)
            return new(FirstRoadChoice.Convoy, run.RegionName(offer.To), Anchor: view.OpeningAnchor(cart, 9f), Region: offer.To);
        if (_traveller is { Visible: true, Joined: false } walk && _shownTraveller is { } shown && shown.Id == walk.Id)
            return new(FirstRoadChoice.Traveller, run.PersonName(walk.Id), walk.Id,
                view.OpeningAnchor(shown.Feet, 11f), run.RegionName(walk.Offer.To), walk.Offer.To);
        return default;
    }

    // Project once, with the same camera that owns the choices. The player
    // and anyone who is not offering a choice still need room in the shot.
    internal List<(FirstRoadChoice Subject, Rect2 Bounds)> OpeningRoadSubjects(Rect2 frame)
    {
        var subjects = new List<(FirstRoadChoice, Rect2)>(6);
        if (!ShowingFirstRoad) return subjects;
        var view = _spatial!;
        void Reserve(FirstRoadChoice subject, Vector2 feet, float side, float height)
        {
            if (view.OpeningSilhouette(frame, feet, side, height) is { } rect)
                subjects.Add((subject, rect));
        }
        Reserve(FirstRoadChoice.None, _hero, 13f, 32f);
        if (_waitingFeet is { } host) Reserve(FirstRoadChoice.Host, host, 16f, 30f);
        if (_shownTraveller is { } walker) Reserve(FirstRoadChoice.Traveller, walker.Feet, 14f, 30f);
        // Include the two escorts and the upright standard behind the cart.
        if (_rallyOffer.HasValue && ColumnCartFeet is { } cart)
            Reserve(FirstRoadChoice.Convoy, cart, 43f, 40f);
        return subjects;
    }

    internal FirstRoadAim PointOpeningRoad(Vector2 at)
    {
        if (!ShowingFirstRoad || !new Rect2(Vector2.Zero, OpeningPixels).HasPoint(at)) return default;
        var view = _spatial!;
        bool Hit((int First, int End) slots) => view.HitsFieldParty(at, slots.First, slots.End, exactGate: true);
        if (_waitingFeet.HasValue && Hit(_openingHostSlots)) return OpeningRoadKey(false);
        if (_rallyOffer.HasValue && ColumnCartFeet.HasValue
            && (view.HitsFieldCart(at) || Hit((_watchFirstSlot, _watchEndSlot)))) return OpeningRoadKey(true);
        if (_shownTraveller.HasValue && Hit(_openingTravellerSlots)) return OpeningRoadKey(true);

        // The prologue borrows the field between draws, when _run is null.
        // A nearby ruin still blocks the gate, just as it would on the road.
        var ray = view.FieldRayAt(at);
        float reach = ray.Far;
        foreach (var site in _sites)
            if (site.Shown(_openingLandscape!.Run, Peek) && _spatialLandmarkBounds.TryGetValue(site.Id, out var box)
                && box is { } solid) ray.Nearer(solid, ref reach);
        return view.HitsOpeningGate(ray, at, reach) ? OpeningRoadKey(false) : default;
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
                // At the threshold, cross just as a local E would. Leaving
                // a one-step arrival pending here lost the street on F5.
                if (_hero.DistanceSquaredTo(_gate) < Reach * Reach)
                    CrossTownGate(_region, square: true, venue: null);
                else WalkToTownGate(square: true);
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
    // Both the tiled arch and the timber gate put their crosspiece at 22.
    // Use the built gate's centre, including the turn into a surveyed street.
    internal Vector2? OpeningGateAnchor()
    {
        var beam = _fieldGateCentre + Vector3.Up * 22f;
        if (!HasFieldGate || _camera.IsPositionBehind(beam)) return null;
        var point = ProjectToView(beam);
        return new Rect2(Vector2.Zero, RenderSize).HasPoint(point) ? point : null;
    }

    internal bool HitsOpeningGate(FieldPickRay ray, Vector2 screen, float reach)
    {
        if (!HasFieldGate) return false;
        // GateRoofAt also calls the long outer walls "gate". Restrict this
        // first choice to the two supports, the roof and the open doorway.
        float half = (SurveyedGate?.Span ?? FieldGateSpan) * .5f;
        bool south = SurveyedGate is { South: true };
        float width = half + (south ? 10f : GatePierSize(TownGround.Tile).X);
        var volume = new Aabb(_fieldGateCentre - new Vector3(width, 0, 21),
            new Vector3(width * 2, south ? GateRidge + 2f : 59f, 42));
        float near = reach;
        if (!ray.Nearer(volume, ref near)) return false;
        var roof = GateRoofAt(ray, ref reach);
        // The measured arch deliberately leaves the space below its beam
        // open for people. Only test that gap after the host and cart.
        var passage = new Aabb(_fieldGateCentre - new Vector3(half, 0, 16), new Vector3(half * 2, 19.5f, 32));
        if (!ray.Nearer(passage, ref reach) &&
            (roof?.Piece != "gate" || !volume.HasPoint(ray.Origin + ray.Direction * reach))) return false;
        var pixel = (screen * _renderDensity).Floor() + Vector2.One * .5f;
        return !FieldCartObscured(_camera.GlobalTransform, ray.Direction, pixel, reach, exactGate: true);
    }

    internal Vector2? OpeningAnchor(Vector2 feet, float height)
    {
        if (!TryProjectFieldGround(feet, out _)) return null;
        var point = ProjectToView(SpriteOrigin(feet) + _camera.GlobalTransform.Basis.Y * height);
        return new Rect2(Vector2.Zero, RenderSize).HasPoint(point) ? point : null;
    }

    internal Rect2? OpeningSilhouette(Rect2 frame, Vector2 feet, float side, float height)
    {
        var origin = SpriteOrigin(feet);
        if (_camera.IsPositionBehind(origin)) return null;
        var basis = _camera.GlobalTransform.Basis;
        var head = ProjectToView(origin + basis.Y * height - basis.X * side);
        var boots = ProjectToView(origin - basis.Y * 4f + basis.X * side);
        if (!head.IsFinite() || !boots.IsFinite()) return null;
        Vector2 scale = frame.Size / (Vector2)RenderSize;
        var box = new Rect2(frame.Position + head * scale, (boots - head) * scale).Abs();
        return frame.Intersects(box) ? box.Grow(4) : null;
    }
}
