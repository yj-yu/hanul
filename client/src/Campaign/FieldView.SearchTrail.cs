using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private WayNode? _searchSite;
    private Vector2? _spentWreck;
    private int _returningSearcher = -1;
    private readonly List<Vector2> _searchLights = [];
    private (int Id, Vector2 Feet, Vector2 Facing, bool Moving, float Walked, bool AtSite)? _searchWalker;
    private int _searchJoin;
    private bool _searchPartyOut;
    private int _searchOrdered = -1;
    private bool FollowingLights => _searchSite != null && _pendingNode == _searchSite && _walkTo.HasValue;

    private void ClearSearchTrail()
    {
        if (FollowingLights) CancelFieldWalk();
        _searchOrdered = -1;
        _spentWreck = null;
        _returningSearcher = -1;
        _searchSite = null;
        _searchWalker = null;
        _searchLights.Clear();
        _searchPartyOut = false;
    }

    private bool RecentLoss(CampaignWorld world) =>
        world.RallyAt(_wayFrom) is { Won: false } loss && loss.Offer.Way == _way
        && loss.Offer.To == _wayTo && world.Day - loss.Offer.Day is 0 or 1;

    // Leave space between the searcher and the bandit fire. Find the same
    // shoulder after load without rolling the wild encounters a second time.
    private Vector2? WreckShoulder()
    {
        foreach (float station in new[] { .43f, .39f, .57f, .5f })
        {
            var road = RoadAt(station);
            var at = road + new Vector2(0, 43);
            if (DryWayGround(at) && !CrowdsFord(at) && DryWayGround(at + Vector2.Down * 14)
                && DryWayGround(at + new Vector2(-23, -6)) && CanWalkStraight(road, at + Vector2.Down * 14))
                return at;
        }
        var usual = RoadPoint(.5f) + new Vector2(18, 22);
        return DryWayGround(usual) ? usual : null;
    }

    // Bind the sign and the wreck to the real gather spot, including a bank or
    // hillside chosen by OpenSpot. Do not consume a single layout random number.
    private void MarkSearchTrail(CampaignWorld world, WayNode site)
    {
        if (_waySea || _march != null) return;
        _searchSite = site;
        _searchJoin = Mathf.Clamp(Mathf.RoundToInt((site.Feet.X - _wayRoad[0].X)
            / (_wayRoad[^1].X - _wayRoad[0].X) * (_wayRoad.Length - 1)), 0, _wayRoad.Length - 1);
        if (!RecentLoss(world)) return;

        _searchPartyOut = true;
        int step = _reverseFord ? -1 : 1;
        float next = 64;
        for (int i = step == 1 ? 0 : _wayRoad.Length - 1; i != _searchJoin; i += step)
        {
            var road = _wayRoad[i];
            float distance = _reverseFord ? _roadDistance[^1] - _roadDistance[i] : _roadDistance[i];
            if (distance < next || road.DistanceSquaredTo(site.Feet) < 48 * 48) continue;
            var post = road + Vector2.Up * 18;
            if (!DryWayGround(post)) post = road + Vector2.Down * 18;
            if (!DryWayGround(post) || CrowdsFord(post)) continue;
            _searchLights.Add(post);
            next = distance + 90;
        }
    }

    private bool CanFollowLights => CanUseRoadControls && !_resuming && _searchSite is { Used: false }
        && _run is { Hero: { } hero, Autoplay: false, ReadyAfterRoadWake: false } run
        && run.World.Tick != _searchOrdered && hero.Region == _wayFrom && hero.TravelTo == _wayTo
        && run.World.WayOfTraveller(hero) == _way && run.World.WayfarerOf(hero.Id) is not { Held: true }
        && !run.World.IsBusy(hero) && run.World.RoadRestUntil(hero) == null
        && run.World.Ways[_way].Remains >= CampaignWorld.SpentStock;

    private void FollowLights()
    {
        if (_searchSite is not { } site || !CanFollowLights) return;
        // Use the ordinary halt and free walk. R still returns to the paid
        // journey's true position, even when the camp ahead is hostile.
        var lane = new List<Vector2>();
        int step = _hero.X <= _wayRoad[_searchJoin].X ? 1 : -1;
        for (int i = step == 1 ? 0 : _wayRoad.Length - 1; i != _searchJoin; i += step)
            lane.Add(_wayRoad[i]);
        lane.Add(_wayRoad[_searchJoin]);
        var approach = site.Feet + Vector2.Down * 14;
        lane.Add(DryWayGround(approach) ? approach : site.Feet);
        if (WalkAlongLane(lane.ToArray())) _pendingNode = site;
    }

    // The trip and the work are separate decisions. Keep the scene visible
    // while considering the hours, and charge only from within actual reach.
    private string SearchAction(CampaignWorld world, Character hero)
    {
        if (!HaltedOnWay(world, hero))
            return Loc.IsEnglish ? "E Approach wreckage" : "E 잔해 곁에 멈추기";
        var remains = world.WildOf(world.Ways[_way]).Remains!;
        int index = world.CommodityIndexOf(remains.Commodity);
        string item = index >= 0 ? world.CommodityList[index].Names.Local() : remains.Commodity.Name;
        return Loc.IsEnglish ? $"E Salvage {item}  {remains.Hours}h" : $"E {item} 수색  {remains.Hours}시간";
    }

    private void SearchAtFeet()
    {
        if (!CanFollowLights || _searchSite is not { } site || _run?.Hero is not { } hero) return;
        var world = _run.World;
        if (!HaltedOnWay(world, hero)) { FollowLights(); return; }
        if (_hero.DistanceSquaredTo(site.Feet) >= Reach * Reach) return;
        if (world.GatherObstacle(hero, _way, site.Def) is { } why)
        {
            Toast(WildText.Obstacle(why));
            return;
        }
        CancelFieldWalk();
        _searchOrdered = world.Tick;
        _run.GatherWithSearcher(_way, _searchWalker?.Id ?? -1);
        StepPausedField(_run);
    }

    // Read the displayed walker before a ground click cancels the path.
    // A second click on the lantern stops the walk just as E does.
    private bool ClickSearchWalker(Vector2 screen)
    {
        if (!CanFollowLights || !HitsSearchWalker(screen)) return false;
        if (FollowingLights) CancelFieldWalk();
        else if (_nearNode == _searchSite) SearchAtFeet();
        else FollowLights();
        return true;
    }

    private bool ClickSearchTrail(Vector2 at, Vector2 screen)
    {
        if (!CanFollowLights) return false;
        if (SpatialActive && _searchPartyOut && _spatial!.HitsFieldWreck(screen))
        {
            if (_nearNode == _searchSite && !FollowingLights) SearchAtFeet();
            else FollowLights();
            return true;
        }
        if (!(SpatialActive ? _spatial!.HitsSearchLight(screen)
                : _searchLights.Exists(point => (point + Vector2.Up * 9).DistanceSquaredTo(at) < 12 * 12)))
            return false;
        FollowLights();
        return true;
    }

    // Keep the person who actually showed us the gate. Another neighbour
    // taking tomorrow's watch does not replace them on a walk in progress.
    private bool AdvanceSearchTrail(CampaignWorld world, Character hero, float delta)
    {
        if (_spentWreck.HasValue)
        {
            if (_way < 0 || _march != null || !RecentLoss(world))
            {
                ClearSearchTrail();
                return true;
            }
            return WalkSearcherHome(world, delta);
        }
        if (_searchSite is not { } site) return false;
        if (_way < 0 || _march != null)
        {
            ClearSearchTrail();
            return true;
        }
        if (site.Used || world.Ways[_way].Remains < CampaignWorld.SpentStock)
        {
            bool spent = world.Ways[_way].Remains < CampaignWorld.SpentStock;
            if (spent) _leavings.Clear();
            site.Used = true;
            if (_spatialGatherModels.TryGetValue(site, out var model)) model.Hide();
            var departing = _searchWalker;
            ClearSearchTrail();
            if (spent && RecentLoss(world))
            {
                _spentWreck = site.Feet;
                _searchWalker = departing;
                _returningSearcher = _searchJoin;
            }
            return true;
        }
        if (_searchPartyOut && !RecentLoss(world))
        {
            _searchPartyOut = false;
            _searchLights.Clear();
        }
        var prior = _searchWalker;
        // The run imports older halts once and retires the leg as soon as
        // the bearer changes duty. A previous frame is never an invitation.
        if (!_searchPartyOut || _run!.SearchLeg is not { } trail || trail.Way != _way
            || trail.Hero != hero.Id || !AvailableSearcher(world, _wayFrom, trail.Searcher))
        {
            _searchWalker = null;
            return prior.HasValue;
        }
        int resident = trail.Searcher;
        if (prior?.Id != resident) prior = null;

        // Walk a few paces ahead along the same bends as the player. Wait at
        // the remains rather than turning around if the player walks past.
        var join = _wayRoad[_searchJoin];
        var stand = site.Feet + new Vector2(-23, -6);
        if (!DryWayGround(stand)) stand = join;
        bool near = trail.AtSite || prior is { AtSite: true } || _hero.DistanceSquaredTo(site.Feet) < 62 * 62;
        float dx = join.X - _hero.X;
        float x = _hero.X + Mathf.Clamp(dx, -46, 46);
        var lead = RoadPoint((x - _wayRoad[0].X) / (_wayRoad[^1].X - _wayRoad[0].X));
        var goal = near ? stand : lead;
        var from = prior?.Feet ?? goal;
        var feet = from.MoveToward(goal, delta * HeroSpeed * 1.6f * _run!.Time.LocalWalkMultiplier);
        if (!CanWalkStraight(from, feet)) feet = from;
        float moved = feet.DistanceTo(from);
        bool working = near && feet.DistanceSquaredTo(stand) < 1;
        if (delta > 0f && working && !trail.AtSite)
            _run!.SearchLeg = trail with { AtSite = true };
        var facing = working ? site.Feet - feet : moved > .01f ? feet - from : join - feet;
        _searchWalker = (resident, feet, facing.Normalized(), moved > .01f, (prior?.Walked ?? 0) + moved, working);
        return prior != _searchWalker;
    }

    private bool WalkSearcherHome(CampaignWorld world, float delta)
    {
        if (_searchWalker is not { } who) return false;
        if ((uint)_returningSearcher >= (uint)_wayRoad.Length || !AvailableSearcher(world, _wayFrom, who.Id))
        {
            _searchWalker = null;
            return true;
        }
        var goal = _wayRoad[_returningSearcher];
        var feet = who.Feet.MoveToward(goal, HeroSpeed * delta * _run!.Time.LocalWalkMultiplier);
        if (!CanWalkStraight(who.Feet, feet))
        {
            _searchWalker = null;
            return true;
        }
        if (feet == goal) _returningSearcher += _reverseFord ? 1 : -1;
        _searchWalker = (who.Id, feet, who.Feet.DirectionTo(goal), true, who.Walked + who.Feet.DistanceTo(feet), false);
        return true;
    }

    private void OrderFlatSearchLights(List<(float Y, Action Draw)> order)
    {
        if (SpatialActive) return;
        if (_spentWreck is { } at)
        {
            order.Add((FieldDepth(at), () => DrawLeaving(at - _camera)));
        }
        foreach (var point in _searchLights)
        {
            if (!InView(point, 24)) continue;
            order.Add((FieldDepth(point), () =>
            {
                var foot = (point - _camera).Round();
                DrawRect(new Rect2(foot.X - 1, foot.Y - 16, 2, 16), new Color("512e28"));
                DrawRect(new Rect2(foot.X, foot.Y - 15, 7, 3), new Color("60c7da"));
                DrawRect(new Rect2(foot.X - 3, foot.Y - 11, 6, 7), new Color("b43d25"));
                DrawRect(new Rect2(foot.X - 2, foot.Y - 10, 4, 4), new Color("ffcf62"));
            }));
        }
    }
}
