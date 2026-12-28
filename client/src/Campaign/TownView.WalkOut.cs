using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Only a completed town walk may pass a destination to the field.
    // A halted company can still see the route, but has no queued exit.
    internal Action<TownDirections>? FollowTownRoad { get; set; }
    private TownDirections? _outboundRoad;
    private TownDirections? _pausedSortie;
    private TownDirections? _barracksWalk, _barracksPost;
    internal int? MusterDestination => _inside?.Venue != "barracks" ? null
        : TownCompany is { } led ? MusterRoute(led.Id)?.To : _barracksPost?.To;
    internal Action? SortieMap { get; set; }
    private Army? SortieArmy => StreetSortie?.Sortie is int id
        && TownCompany is { } army && army.Id == id ? army : null;

    // Stepping out to reconsider keeps the way back only on this doorstep.
    // Store directions, never the keeper request, a company or a march order.
    private (Placed Door, TownDirections? Road, int? Speaker)? _musterAtSill;

    private void RememberMusterAtSill()
    {
        // Dismissing the officer keeps command. The standard can still
        // point to the same road even after visiting another building.
        if (_inside?.Venue == "barracks" && _outboundRoad == null && TownCompany is { } company
            && MusterRoute(company.Id) is { } trip && CanContinue(trip))
            _returnPost = trip;
        _musterAtSill = _inside is { Venue: "barracks" } door && _outboundRoad == null
            && (_barracksPost != null || _musterForNews.HasValue) && _run?.Hero is { Army: < 0 }
            ? (door, _barracksPost, _musterForNews) : null;
    }

    private void RecheckMusterAtSill(Placed door)
    {
        if (door.Venue == "barracks" && _returnPost is { } post && OpenPost(post))
        {
            if (post.News == null) _barracksPost = post with { Sortie = null };
            else if (post.News is { Speaker: >= 0 } news && _run!.NewsFrom(news.Speaker) == news)
                _musterForNews = news.Speaker;
        }
        if (_musterAtSill is not { } last) return;
        _musterAtSill = null;
        if (last.Door != door || _run is not { Hero: { Army: < 0 } } run) return;
        if (last.Road is { } road && road.Hero == run.HeroId && road.From == _region
            && run.CanMusterForRoad(_region, road.To))
            _barracksPost = road;
        else if (last.Speaker is int speaker && run.NewsFrom(speaker) != null)
            _musterForNews = speaker;
    }

    // A change of command is real only after the simulation accepts it.
    // Keep the destination at this door, never a previous leader's orders.
    internal void HandBackCompany(int region, GateDuty before, Army army)
    {
        if (_region != region || _inside?.Venue != "barracks" || _run is not { Hero.Army: < 0 } run) return;
        _returnPost = null;
        if (_barracksPost is { } road && !run.CanMusterForRoad(region, road.To)) _barracksPost = null;
        RememberRelief(before);
        RelieveHall(before, army);
    }

    internal void LeadToGate(int army) => BeginDeparture(MusterRoute(army)
        ?? new TownDirections(_region, _region, _run!.HeroId, "", -1, null) { Sortie = army });

    // Show, carry and finally use the same route. Check again after a tick.
    private TownDirections? MusterRoute(int army)
    {
        if (_inside?.Venue != "barracks") return null;
        if (_barracksPost is { } post && post.From == _region && _run!.CanLeadToPost(army, post))
            return post with { Sortie = army };
        if (_musterForNews is int speaker && _run!.NewsFrom(speaker) is { } news
            && _run.NewsRoad(_region, news) is >= 0 and var next)
            return TownDirections.ForNews(_region, next, army, news);
        return null;
    }

    private void ShowHaltedCompany(TownDirections trip, string? nearby = null)
    {
        bool officer = trip.Sortie != null && (Inside || (LocalGate && _postHall != null
            && (nearby == null || _atDoor == _postHall)));
        if (officer) nearby = Loc.IsEnglish ? "Back to the officer" : "교관에게 돌아가기";
        string road = trip.From == trip.To
            ? (Loc.IsEnglish ? "To the gate" : "성문으로")
            : (Loc.IsEnglish ? $"To the {_run!.RegionName(trip.To)} road" : $"{_run!.RegionName(trip.To)} 방면으로");
        ShowRoadChoice(nearby, road, officer);
    }

    private bool HaltCaptionAt(Vector2 at) =>
        TownActionBounds()?.HasPoint(at) == true && (Inside || CanOpenTownGuide)
        && (((_pausedSortie != null || _pausedContact != null) && _townActionLayout is { Post: true })
            || (!Inside && _walkingToPlaza && _outboundRoad?.Sortie != null));

    private bool OfferingOfficer => _pausedSortie?.Sortie != null && CanOpenTownGuide
        && _townActionCaption!.Visible && _townActionLayout is { Officer: true };

    private void ReturnToOfficer()
    {
        if (_postHall == null || _pausedSortie is not { } trip || !CanContinue(trip)) return;
        // Only replace the halt once a path back to the officer exists.
        if (!TryGuidedDoor(_postHall))
        {
            _pausedSortie = trip;
            ReportGuideWalkFailure();
            return;
        }
        _meetInstructor = true;
        _returnPost = OpenPost(trip) ? trip : null;
    }

    private bool CanReachGate(TownDirections tip) => tip.Sortie.HasValue
        ? CanOpenTownGuide && FollowTownRoad != null && CanContinue(tip)
        : CanWalkOutToRoad(tip.To);

    private bool CanWalkOutToRoad(int region) =>
        CanOpenTownGuide && FollowTownRoad != null && region >= 0 && region != _region
        && _run is { Autoplay: false, Sleeping: false, AwaitingBattle: null,
            Hero: { IsAlive: true, Army: < 0, TravelTo: < 0 } hero } run
        && run.StationaryTownOf(hero) == _region && run.World.TravelLinksOf(_region).Contains(region);

    private bool WalkOutToRoad(TownDirections tip, List<Vector2I>? route = null)
    {
        if (!CanReachGate(tip) || _plan == null || (route ?? GateRoute()) is not { } path) return false;
        ClearWalk();
        foreach (var tile in path) _walkPath.Add(TileCentre(tile));
        _returnPost = null;
        _outboundRoad = tip;
        _walkingToPlaza = true;
        LightStreetWalk();
        return true;
    }

    private List<Vector2I>? GateRoute(Vector2I? origin = null)
    {
        Vector2I here = origin ?? TileOf(_hero);
        foreach (Vector2I gate in TownGates())
        {
            if (here == gate) return [gate];
            var street = PathTo(here, gate);
            if (street.Count == 0 || street.Any(p => _blocked[Index(p)]))
                street = PathTo(here, gate, streetsOnly: false);
            if (street.Count > 0) return street;
        }
        return null;
    }

    // Let the file form at the threshold and close up under the arch.
    // The middle of a long avenue retains the normal guided pace.
    private float SortiePace(float speed)
    {
        float nearest = Mathf.Min(StreetProgress(), StreetDistanceLeft());
        return speed * Mathf.Lerp(.68f, _run!.Time.Running ? 1f : 1.28f,
            Mathf.SmoothStep(Tile, 5 * Tile, nearest));
    }

    private bool ResumeSortie(Vector2 screen)
    {
        if (_pausedSortie is not { } trip || !AtDetourMark(screen)) return false;
        if (!CanContinue(trip)) { ClearWalk(); return false; }
        BeginDeparture(trip);
        return true;
    }

    private IEnumerable<Vector2I> TownGates()
    {
        // Trace the main approach in reverse. Unwalled villages and expanded
        // towns also have open streets ending at the edge of the plan.
        Vector2I entrance = _roadGate?.Arch ?? TileOf(StartPoint());
        var plan = _plan!;
        var exits = new List<Vector2I>();
        for (int i = 0; i < _street.Length; i++)
        {
            if (!_street[i] || _blocked[i]) continue;
            Vector2I at = new(i % plan.Width, i / plan.Width);
            if (IsTownExit(at)) exits.Add(at);
        }

        return exits.OrderBy(p => plan[p.X, p.Y] != TownTile.Gate)
            .ThenBy(p => (p - entrance).LengthSquared());
    }

    private void ReachOutboundGate(TownDirections tip)
    {
        // Time may have advanced during the walk. No ride or fare is committed
        // here. The milestone still checks passage when the player departs.
        if (!IsTownExit(TileOf(_hero)) || !CanReachGate(tip) || _run!.HeroId != tip.Hero) return;
        if (tip.Searcher != -1 && SearcherOnTrail(tip.To) != tip.Searcher)
            tip = tip with { Searcher = -1, Who = "" };
        if (tip.Sortie != null && tip.From != tip.To ? !OpenPost(tip)
            : tip.News is { } news && (!CanContinue(tip) || _run.NewsRoad(_region, news) != tip.To))
        {
            DispatchChanged();
            return;
        }
        GameAudio.Play("creak1", -12f, 150);
        FollowTownRoad?.Invoke(tip);
    }
}
