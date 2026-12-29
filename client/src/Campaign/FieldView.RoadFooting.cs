using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal SavedRoadFooting? RoadFooting { get; set; }
}

public partial class FieldView
{
    private WayNode? _workedNode;
    private int _workUntil;

    // A halt has two coordinates. Only R returns to the point paid for on the
    // travelling clock. A map glance or a load returns to the local walk.
    private void RememberFooting(CampaignWorld world, Character hero)
    {
        bool pending = _pendingHaltTick == world.Tick && !world.IsHalted(hero);
        var stamp = pending ? world.PendingHaltStamp(hero) : world.RoadHaltStamp(hero);
        if (_waySea || _march != null || stamp is not { } stop)
        {
            _run!.RoadFooting = null;
            _workedNode = null;
            return;
        }
        if (_workedNode != null && world.IsBusy(hero) && world.LifeOf(hero.Id)?.BusyUntil != _workUntil)
            _workedNode = null;
        var site = _workedNode?.Feet ?? default;
        int gather = _workedNode?.Def ?? SavedRoadFooting.NoGather;
        int returning = _run!.RoadFooting is { ReturnAfterWork: > 0 } prior && prior.Way == _way
            && prior.Departure == stop.Departure && prior.Walked == stop.Walked
            && prior.Gather == gather ? prior.ReturnAfterWork : 0;
        _run.RoadFooting = new SavedRoadFooting(hero.Id, _way, stop.Departure, stop.Walked,
            Mathf.RoundToInt(_hero.X * 16), Mathf.RoundToInt(_hero.Y * 16), gather,
            _searchPartyOut ? _searchWalker?.Id ?? -1 : -1,
            Mathf.RoundToInt(site.X * 16), Mathf.RoundToInt(site.Y * 16))
            { ReturnAfterWork = returning, PendingHalt = pending };
    }

    private Vector2 RestoreRoadFooting(float progress)
    {
        var run = _run!;
        var world = run.World;
        if (_waySea || _march != null || run.Hero is not { } hero)
            return WalkingPoint(progress);

        if (run.RoadFooting is { PendingHalt: true } pending && pending.Way == _way && pending.Fits(world, hero.Id))
            _pendingHaltTick = world.Tick;
        else if (world.RoadHaltStamp(hero) == null) return WalkingPoint(progress);

        _workUntil = world.LifeOf(hero.Id)?.BusyUntil ?? 0;
        if (run.RoadFooting is { } saved && saved.Fits(world, hero.Id))
        {
            var feet = new Vector2(saved.X16, saved.Y16) / 16f;
            if (!Walkable(feet)) return WalkingPoint(progress);
            if (saved.Gather != SavedRoadFooting.NoGather)
            {
                // A harvest may have moved the fishing bank. Hide only the
                // original node, never its replacement or another of its kind.
                Vector2 site = new Vector2(saved.SiteX16, saved.SiteY16) / 16f;
                var original = _nodes.Find(node => node.Def == saved.Gather
                    && node.Feet.DistanceSquaredTo(site) < .01f);
                if (original != null) MarkWorked(original);
                else if (Walkable(site)) _workedNode = WorkMemory(saved.Gather, site);
            }
            return feet;
        }

        // Old files do not store a local walk. Only revisit an unambiguous
        // ongoing job. Never execute the order or put loot back on the road.
        if (run.HaltedGather(_way) is int slot)
        {
            WayNode? target = null;
            foreach (var node in _nodes)
            {
                if (node.Def != slot) continue;
                if (target != null) return WalkingPoint(progress);
                target = node;
            }
            if ((target?.Feet ?? (slot < 0 ? _spentWreck : null)) is { } site)
            {
                Vector2 approach = site + Vector2.Down * (slot < 0 ? 14 : 6);
                if (!Walkable(approach)) approach = site;
                if (!Walkable(approach)) return WalkingPoint(progress);
                if (target != null) MarkWorked(target);
                else _workedNode = WorkMemory(slot, site);
                return approach;
            }
        }
        return WalkingPoint(progress);
    }

    // Presentation only. A depleted site never joins the list of available actions.
    private static WayNode WorkMemory(int slot, Vector2 site) => new(slot, site, "") { Used = true };

    private void MarkWorked(WayNode node)
    {
        _workUntil = _run!.World.LifeOf(_run.HeroId)?.BusyUntil ?? 0;
        _workedNode = node;
        node.Used = true;
        if (_spatialGatherModels.TryGetValue(node, out var model)) model.Hide();
    }

    // Use ground distance, not time or velocity. Pausing, reading the map and
    // turning on reduced motion leave the party and the wreck in the same shot.
    private (Vector2 Focus, float Weight)? RoadWorkFraming(CampaignWorld world)
    {
        if (!OnWay || _march != null || _waySea || _run?.Hero is not { } hero
            || !HaltedOnWay(world, hero) || world.WayfarerOf(hero.Id) is { Held: true }
            || world.RoadRestUntil(hero).HasValue || OnContact) return null;
        Vector2? target = _pendingNode?.Feet ?? _cardNode?.Feet ?? _searchSite?.Feet ?? _spentWreck;
        if (_workedNode is { } work && (target == null ||
                work.Feet.DistanceSquaredTo(_hero) < target.Value.DistanceSquaredTo(_hero))) target = work.Feet;
        if (target is not { } site) return null;
        float close = 1f - Mathf.SmoothStep(27f, 139f, _hero.DistanceTo(site));
        return close > 0f ? (_hero.Lerp(site, .4f), close) : null;
    }

    private bool SearchingAtWreck(CampaignWorld world, Character hero) =>
        OnWay && !_moving && _workedNode is { Def: -1 } wreck
        && _hero.DistanceSquaredTo(wreck.Feet) < Reach * Reach && world.Tick < _workUntil && world.LifeOf(hero.Id)?.BusyUntil == _workUntil;
}
