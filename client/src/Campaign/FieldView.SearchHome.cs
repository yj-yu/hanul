using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // The resident is already back in the region. Once the street has taken
    // over their walk, walking out early must not put them at the gate again.
    private int WaitingSearcher =>
        _hasTown && !JourneyHeader && !Peek && !_sea && !InCustody && !_postcardFrame
        && _run is { Autoplay: false } run && run.ReturnedSearcher(_region) is not -1 and var id
        && !run.OnSearchShift(_region, id) ? id : -1;

    private bool WalkingSearchHome => _onTownRoad && _rallyWalk == null && !_crossingPorters
        && _litSteps is { Length: > 1 } path && path[^1].DistanceSquaredTo(_gate) < Reach * Reach;

    private float _searchGreetingSince, _searchGreetingGap;

    // Raise the lantern once to greet the rider. Going round the first bend
    // lowers it back into the walking grip, even on a paused world clock.
    private float SearchGreeting(float walked) => UiFx.Still || GameOptions.LowGraphics
        ? walked == 0 ? 1f : 0f
        : Mathf.SmoothStep(0f, .5f, _time - _searchGreetingSince) * (1f - Mathf.SmoothStep(0f, 20f, walked));

    private string? SearchHomePrompt()
    {
        if (_searchLead is not { Homeward: true } who || who.Feet.DistanceSquaredTo(_hero) > 100 * 100
            || who.Id != WaitingSearcher) return null;
        string name = SearchName(who.Id);
        return Loc.IsEnglish ? $"E Enter town with {name}" : $"E {PeopleText.With(name)} 마을로 들어가기";
    }

    // Follow the player's bends, including a click planner's bridge detour.
    // The resident stays on the road if the player steps off to visit a site.
    private SearchLead WalkSearchHome(int id, SearchLead? previous)
    {
        _searchWalk = null;
        if (previous is not { Homeward: true } walker || walker.Id != id)
        {
            _searchApproach.Clear();
            // Leave room for the raised staff while facing the arriving
            // rider. Let the rider close half a stride at a time.
            _searchGreetingGap = 20f;
            var start = SearchHomeGoal() ?? _gate + Vector2.Down * 10;
            _searchGreetingSince = _time;
            return new(id, start, start.DirectionTo(_hero), 0, false, Homeward: true, Lift: SearchGreeting(0));
        }

        var feet = walker.Feet;
        float step = _localRouteTravelled * 1.55f;
        _searchGreetingGap = Math.Max(0f, _searchGreetingGap - _localRouteTravelled * .5f);
        if (step > 0 && (_guide == null || WalkingSearchHome) && _rallyWalk == null
            && SearchHomeGoal(feet) is { } goal)
        {
            if (CanWalkStraight(feet, goal))
            {
                _searchApproach.Clear();
                feet = feet.MoveToward(goal, step);
            }
            else
            {
                // A shoulder can end at a riverbank. Keep the walker on dry
                // ground until the direct path opens up again across the bridge.
                if (_searchApproach.Count == 0) PlanFieldWalk(feet, goal, _searchApproach);
                feet = StepSearchApproach(feet, ref step);
            }
        }
        float stride = walker.Feet.DistanceTo(feet);
        var heading = stride > .01f ? walker.Feet.DirectionTo(feet) : feet.DirectionTo(_hero);
        float walked = walker.Walked + stride;
        return new(id, feet, heading, walked, stride > .01f, Homeward: true, Lift: SearchGreeting(walked));
    }

    private Vector2? SearchHomeGoal(Vector2? from = null)
    {
        float left = 36f + _searchGreetingGap;
        Vector2 foot = _hero;
        if (WalkingSearchHome && _walkTo is { } first)
        {
            Advance(first);
            foreach (var point in _exitSteps)
            {
                if (left <= 0) break;
                Advance(point);
            }
        }
        else if (_hero.DistanceSquaredTo(_gate) > 45 * 45)
        {
            int branch = TownRoadUnderfoot(out int towardGate);
            if (branch < 0) return null;
            var lane = RegionalRoadPath(branch);
            Advance(Geometry2D.GetClosestPointToSegment(_hero, lane[towardGate], lane[towardGate + 1]));
            for (int i = towardGate; i >= 0 && left > 0; i--) Advance(lane[i]);
        }
        if (left > 0) Advance(_gate + Vector2.Down * 10);

        // Stand just in front of the sentries. Looking along a coastal
        // wall otherwise puts the lifted pennant inside the gate lantern.
        if (foot.DistanceSquaredTo(_gate) < 39 * 39)
        {
            // Keep leading up to the opening when a rack pushes a lamp
            // onto the shoulder. Stay in front of the pillars and check
            // the bearer's own line of travel as well as the road.
            if (WalkingSearchHome && from is { } start)
            {
                // The first town step of the returning worker starts at the
                // arch. Walk there on the field while the visitor is still
                // behind, keeping the ordinary shoulder if the way is busy.
                if (SpatialActive && !_spatialDirty && _spatial!.SurveyedGate is { } gate)
                {
                    Vector2 arch = gate.Landing + (Vector2)gate.Inward * TownGround.Tile;
                    Vector2 threshold = gate.ToField(arch);
                    if (!gate.NearGatePost(arch, 11f) && !NearGatePost(threshold)
                        && !CrowdsEscort(threshold) && Free(threshold) && ClearEntry(start, threshold))
                        return threshold;
                }
                ReadOnlySpan<Vector2> shoulders = [new(28, 12), new(-16, 8), new(-28, 12)];
                foreach (var offset in shoulders)
                {
                    var shoulder = _gate + offset;
                    if (!NearGatePost(shoulder) && !CrowdsEscort(shoulder) && Free(shoulder)
                        && ClearEntry(start, shoulder))
                        return shoulder;
                }
            }
            ReadOnlySpan<Vector2> offsets = [new(-29, 36), new(29, 36), new(-31, 10), new(31, 10)];
            foreach (var offset in offsets)
            {
                var side = _gate + offset;
                if (Free(side)) return side;
            }
        }
        var across = _hero.DirectionTo(foot).Orthogonal() * 12;
        if (Free(foot + across)) return foot + across;
        if (Free(foot - across)) return foot - across;
        return Walkable(foot) ? foot : null;

        void Advance(Vector2 next)
        {
            var at = foot.MoveToward(next, left);
            left = Math.Max(0f, left - foot.DistanceTo(at));
            foot = at;
        }

        bool Free(Vector2 point) => !IsWater(point) && !CrowdsColumn(point) && CanWalkStraight(foot, point)
            && !_townLights.Exists(lamp => lamp.Feet.DistanceSquaredTo(point) < 13 * 13)
            && !_decor.Exists(item => item.Feet.DistanceSquaredTo(point) < 12 * 12);
    }

    private bool ClearEntry(Vector2 start, Vector2 end)
    {
        if (start == end) return true;
        var lane = end - start;
        float length = lane.LengthSquared();
        if (!CanWalkStraight(start, end) || Near(_hero, 14)
            || ReturningPorterFeet is { } porter && Near(porter, 13)) return false;
        for (int i = 0; i < _escortCount; i++)
            if (Near(_escort[i].Feet, 11)) return false;
        foreach (var lamp in _townLights)
            if (Near(lamp.Feet, 10)) return false;
        foreach (var item in _decor)
            if (Near(item.Feet, 10)) return false;
        foreach (var post in _watchFeet)
            if (post is { } feet && Near(feet, 11)) return false;
        return true;

        bool Near(Vector2 at, float gap)
        {
            float t = Mathf.Clamp((at - start).Dot(lane) / length, 0f, 1f);
            return (start + lane * t).DistanceSquaredTo(at) < gap * gap;
        }
    }
}
