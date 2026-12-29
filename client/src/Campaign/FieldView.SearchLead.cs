using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly record struct SearchLead(int Id, Vector2 Feet, Vector2 Heading, float Walked, bool Moving,
        bool Homeward = false, float Lift = 0);
    private SearchLead? _searchLead;
    private int _searchVolunteer = -1;
    private VergeWalk? _searchWalk;
    private readonly Queue<Vector2> _searchApproach = new();
    private float _searchTarget;
    private RoadGuide? SearchRoad => _guide is { Returning: false, Directions.HasSearcher: true } road ? road : null;

    // The neighbourhood, culture and sprites are fixed for one field layout.
    // Resolve the local name once, including on loading a halt without a tip.
    private (int Key, string Language, string Label)? _searchLabel;

    private string SearchName(int key)
    {
        if (key >= 0) return _run!.PersonName(key);
        if (_searchLabel is { } saved && saved.Key == key && saved.Language == Loc.Language) return saved.Label;
        if (_sprites == null || !SearchNeighbour.TryRead(key, out var neighbour)) return "";
        string label = TownView.SearchNeighbourLabel(_run!.World, OnWay ? _wayFrom : _region, neighbour, _sprites);
        _searchLabel = (key, Loc.Language, label);
        return label;
    }

    private bool AvailableSearcher(CampaignWorld world, int town, int key)
    {
        if (key < 0) return SearchNeighbour.TryRead(key, out var neighbour) && _sprites != null
            && neighbour.Look < _sprites.FolkLooks.Count;
        return world.CharacterById(key) is { IsAlive: true, Army: < 0, TravelTo: < 0, Follows: < 0 } person
            && _run!.StationaryTownOf(person) == town && !world.IsBusy(person);
    }

    // GrainWatchLeader scans the town. Reuse the rally clock and recheck on commitment.
    private int SearchVolunteer(CampaignRun run, RallyReport? report)
    {
        if (report is not { Won: false } loss || !loss.Local && loss.Offer.Hero != run.HeroId
            || !_exits.Exists(e => e.Region == loss.Offer.To && !e.ToSea)) return -1;
        var road = run.World.Ways[loss.Offer.Way];
        if (road.Remains < CampaignWorld.SpentStock || run.World.WildOf(road).Remains == null) return -1;
        return GateVolunteer(run, loss);
    }

    private bool CanJoinSearch => CanMeetCart && _guide == null && !_crossingPorters
        && _searchLead is { Homeward: false } && _rallyReport is { Won: false };

    private bool CanToggleSearch => TownWalkAllowed && _searchLead is { Homeward: false } && SearchRoad is { Landed: false }
        && (_followingSwallow || !_moving && _walkTo == null);

    private void TakeSearchRoad()
    {
        if (CanToggleSearch) { ToggleSwallowWalk(); return; }
        if (!CanJoinSearch || _searchLead is not { } lead || _run is not { } run || _rallyReport is not { } report) return;
        if (run.World.RallyAt(_region) != report || SearchVolunteer(run, report) != lead.Id)
        {
            _rallyStamp = null;
            return;
        }
        BeginSwallowRoad(report.Offer.To);
        AttachDirections(new TownDirections(_region, report.Offer.To, run.HeroId,
            SearchName(lead.Id), -1, null, Searcher: lead.Id));
    }

    private bool SearchLeadKey(InputEventKey key)
    {
        if (!key.Pressed || key.CtrlPressed || key.MetaPressed || key.AltPressed) return false;
        bool act = key.Keycode is Key.E or Key.Enter or Key.KpEnter;
        if (key.ShiftPressed)
        {
            if (key.Keycode != Key.E || !(CanJoinSearch || CanToggleSearch)) return false;
        }
        else if (!CanToggleSearch || !(act || _followingSwallow && key.Keycode == Key.Escape)) return false;
        if (!key.Echo) TakeSearchRoad();
        return true;
    }

    private string? SearchLeadAction()
    {
        if (WalkingSearchHome && _seeking == null && _searchLead is { Homeward: true } bearer)
        {
            var who = SearchName(bearer.Id);
            return Loc.IsEnglish ? $"E Stop    {who}" : $"E 멈춤    {who}";
        }
        if (!CanToggleSearch || _searchLead is not { } lead) return null;
        string name = SearchName(lead.Id);
        if (_followingSwallow) return Loc.IsEnglish ? $"E Stop    {name}" : $"E 멈춤    {name}";
        return Loc.IsEnglish ? $"E Follow {name}" : $"E {name} 따라가기";
    }

    private bool ClickSearchLead(Vector2 at)
    {
        if (PointedStreetSearcher(at) is { } worker)
        {
            WalkToTownGate(square: true, worker: worker);
            return true;
        }
        if (_searchLead is { Homeward: true } bearer && TownWalkAllowed && WaitingSearcher == bearer.Id
            && PointedSign(at) == null && HitsSearchLead(at))
        {
            if (WalkingSearchHome) CancelFieldWalk();
            else if (_nearGate) CrossTownGate(_region, square: true, venue: null);
            else WalkToTownGate(square: true);
            return true;
        }
        if (!(CanJoinSearch || CanToggleSearch) || SpatialActive && (_spatialDirty || _spatial!.OrbitDragging))
            return false;
        if (!HitsSearchLead(at) && !(CanJoinSearch && (_rallyHit.HasPoint(at) || HitsWreck(at)))) return false;
        TakeSearchRoad();
        return true;
    }

    private bool HitsWreck(Vector2 at)
    {
        if (CartState >= 0 || ColumnCartFeet is not { } feet) return false;
        if (SpatialActive) return _spatial!.HitsFieldWreck(at);
        var bounds = FlatRallyBounds(feet, CartSize, TownSpatialView.RallyCartOffset);
        return TownSpatialView.RallyInk(TownSpatialView.RallyCartTexture(-1, 0),
            (at - bounds.Position) / TownSpatialView.RallyCartScale);
    }

    private bool FollowSearchParty(CampaignWorld world, Character hero)
    {
        var old = _searchLead;
        var road = SearchRoad;
        int home = WaitingSearcher;
        int id = home != -1 ? home
            : road?.Directions?.Searcher ?? (_guide == null && ColumnCartFeet != null ? _searchVolunteer : -1);
        if (road != _searchWalk?.Guide) _searchWalk = null;
        if (id == -1 || id == hero.Id || Peek || OnWay || _sea || _postcardFrame
            || _gateGuide is { Visible: true } guide && guide.Person.Id == id
            || !AvailableSearcher(world, _region, id) || id >= 0 && _run!.DayPay(id) is { Left: true })
        {
            _searchLead = null;
            _searchWalk = null;
            return old.HasValue;
        }

        if (home != -1)
        {
            _searchLead = WalkSearchHome(id, old);
            return old != _searchLead;
        }

        if (road == null)
        {
            _searchLead = WalkSearchSortie(id, old);
            return old != _searchLead;
        }

        // Keep the same feet through a pause. On a deliberate detour relinquish
        // the local guide, so a later E can still open a gate or a different exit.
        if (!_followingSwallow && (_walkTo != null || _moving && (!road.Landed || _nearExit != road.Exit)))
        {
            if (road.Personal) road.Directions = null;
            else _guide = null;
            _searchLead = null;
            _searchWalk = null;
            return true;
        }

        var lead = old is { Homeward: false } same && same.Id == id ? same
            : new SearchLead(id, SearchGateFoot(), Vector2.Down, 0, false);
        if (_followingSwallow && _searchWalk == null && _litSteps is { Length: > 1 } path)
        {
            var planned = PlanVergeWalk(road, path);
            if (!JoinSearchLane(lead, planned))
            {
                road.Directions = null;
                _searchLead = null;
                return true;
            }
            if (_searchSortie is { } trip && trip.Id == id) trip.Distance = trip.End;
            _searchWalk = planned;
        }
        var feet = lead.Feet;
        if (_searchWalk is { } walk && (_followingSwallow || road.Landed))
        {
            _searchTarget += _localRouteTravelled;
            float step = _localRouteTravelled * 1.65f;
            feet = StepSearchApproach(feet, ref step);
            if (_searchApproach.Count == 0)
            {
                walk.AdvanceTo(Math.Min(_searchTarget, walk.Distance + step));
                feet = walk.Feet;
            }
        }
        float stride = feet.DistanceTo(lead.Feet);
        var heading = stride > .01f ? lead.Feet.DirectionTo(feet) : feet.DirectionTo(_hero);
        _searchLead = new(id, feet, heading, lead.Walked + stride, stride > .01f);
        return old != _searchLead;
    }

    private Vector2 StepSearchApproach(Vector2 feet, ref float step)
    {
        while (step > 0 && _searchApproach.TryPeek(out var next))
        {
            var reached = feet.MoveToward(next, step);
            step -= feet.DistanceTo(reached);
            feet = reached;
            if (feet != next) break;
            _searchApproach.Dequeue();
        }
        return feet;
    }
}
