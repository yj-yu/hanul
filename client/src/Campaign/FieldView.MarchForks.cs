using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly Dictionary<(int Gate, bool North), Vector2[]> _marchForks = new();
    private const float GateDepartureStart = 91f;
    private readonly List<(Vector2 Feet, Vector2 Heading)> _leavingFiles = new(OpposingLimit);
    private (Vector2[] Path, Army Quarry, int Tick, int Count, int Scouts, bool Still)? _quarrySample;
    private (Army Own, int Tick, int Gate, Vector2[] Road, bool Low, int Preferred, Vector2 Hero, Army? Other)? _departureSample;

    // Lay out the approaches once, independently of who is on them. Beyond
    // either end, known roads sharing a bank use the same first stretch.
    private void LayMarchForks(CampaignWorld world)
    {
        _marchForks.Clear();
        if (MarchArmy is not { AtSea: false }) return;
        Extend(_wayFrom, !_reverseFord);
        Extend(_wayTo, _reverseFord);
        if (_marchForks.Count > 0)
            _decor.RemoveAll(d => (d.Feet.X < 200f || d.Feet.X > WayWidth - 200f) && NearRoad(d.Feet, 11f));

        void Extend(int gate, bool left)
        {
            foreach (int to in world.LinksOf(gate))
            {
                if (!ThroughRoad(world, gate, to, left) || world.IsSea(to)) continue;
                var key = (gate, North: world.RegionData(to).Position.Y < world.RegionData(gate).Position.Y);
                if (_marchForks.ContainsKey(key)) continue;
                // Follow the ledge on a mountain pass. Do not bridge ponds
                // or cross the channel just to connect a background road.
                // The oblique field carries the ledge 370 units beyond
                // each milestone. Split at the last rail and keep files on
                // that continuation, clear of the player's converging ranks.
                // The flat view ends at the milestone, so show its approach.
                var fork = new Vector2[UseSpatial ? 37 : 17];
                for (int i = 0; i < fork.Length; i++)
                {
                    float t = i / (fork.Length - 1f);
                    float x = UseSpatial ? Mathf.Lerp(76f, -302f, t) : Mathf.Lerp(116f, 5f, t);
                    if (!left) x = WayWidth - x;
                    float y = RoadPoint((x - 34f) / (WayWidth - 68f)).Y;
                    float bend = Mathf.SmoothStep(0f, UseSpatial ? .21f : .48f, t) * (_wayCliffs ? 26f : 58f);
                    Vector2 p = new(x, key.North ? y - bend : y + bend);
                    if (!ClearFork(p)) break;
                    fork[i] = p;
                }
                if (fork[^1] == default) continue;
                _marchForks.Add(key, fork);
                // Share terrain grading, clearance and foot tests with the
                // main track. This does not introduce any new travel exits.
                _roads.Add(fork);
                _roadIsHighway.Add(false);
            }
        }
    }

    private bool ClearFork(Vector2 at)
    {
        if (UseSpatial && (at.X < 4 || at.X > WayWidth - 4))
            return _mountainRelief?.OnLedge(at) ?? (!IsWater(at) && !InMud(at));
        return DryWayGround(at) && !CrowdsFord(at);
    }

    private bool ThroughRoad(CampaignWorld world, int from, int to, bool left) =>
        to != _wayFrom && to != _wayTo && FordRunsLeft(world, from, to) == left
        && _run!.Explorer?.Regions[from] != RegionKnowledge.Unknown
        && _run.Explorer?.Regions[to] != RegionKnowledge.Unknown;

    // Use the same length as a march on the departing army's own field.
    private float DepartureDistance(Army army) => (WayWidth - 68f) * ArmyRoad.LinkProgress(_run!.World, army);

    private Army? DepartingColumn(Army own)
    {
        if (_run == null || _roads.Count == 0 || Peek || OnContact || OnGateMarch) return null;
        int gate = _region;
        if (_march is { } leg)
        {
            // Reach of the fork is independent of how much space we reserved
            // for the player's rear files on the road.
            if (Mathf.Min(leg.Progress, 1f - leg.Progress) * _roadDistance[^1] > 425f) return null;
            gate = leg.Progress < .5f ? leg.From : leg.To;
        }
        if (_run.Explorer?.Regions[gate] == RegionKnowledge.Unknown) return null;
        CampaignWorld world = _run.World;
        // The map and the field favour the same standard when more than
        // one company leaves the gate. Read paused orders once per sample.
        int preferred = _run.PendingArmyManeuver(own.Id) is { Kind: SavedArmyManeuverKind.Pursue } order
            ? order.Target : own.Pursuing;
        if (_departureSample is { } cached && cached.Own == own && cached.Tick == world.Tick
            && cached.Gate == gate && cached.Road == _roads[0] && cached.Low == GameOptions.LowGraphics
            && cached.Preferred == preferred && cached.Hero == _hero)
            return cached.Other;

        _quarrySample = null;
        _leavingFiles.Clear();
        Army? leaving = null;
        Vector2[]? path = null;
        foreach (Army other in world.Armies)
        {
            if (other.Node >= 0 || other.EdgeFrom != gate || other.State != ArmyState.Marching || other.AtSea
                || !other.IsAlive || other.Strength <= 0 || !world.Hostile(own, other)
                || _run.Explorer?.Regions[other.EdgeTo] == RegionKnowledge.Unknown
                || DepartureDistance(other) > 210f) continue;
            if (leaving != null && (leaving.Id == preferred || other.Id != preferred
                && (leaving.Strength > other.Strength || leaving.Strength == other.Strength && leaving.Id < other.Id))) continue;
            if (OnWay)
            {
                int to = other.EdgeTo;
                if (!ThroughRoad(world, gate, to, gate == _exits[0].Region)
                    || !_marchForks.TryGetValue((gate, world.RegionData(to).Position.Y < world.RegionData(gate).Position.Y),
                        out var fork)) continue;
                path = fork;
            }
            else
            {
                int index = _exits.FindIndex(e => e.Region == other.EdgeTo);
                if (index < 0 || index >= _roads.Count) continue;
                if (_gateLane?.Branch != index) _gateLane = (index, BranchLane(index));
                path = _gateLane.Value.Lane;
            }
            leaving = other;
        }

        if (leaving != null && path != null)
        {
            // The flat camera stops at the milestone. Fit the short visible
            // leg to the screen edge but preserve the file spacing and gait.
            float front = (OnWay ? 52f : GateDepartureStart) + DepartureDistance(leaving) * (OnWay && !UseSpatial ? .65f : 1f);
            int count = Math.Min(leaving.Strength, GameOptions.LowGraphics ? 4 : OpposingLimit);
            for (int i = 0; i < count; i++)
            {
                float remaining = front - FileSpacing * i;
                if (remaining < (OnWay ? 29f : 65f)) break;
                for (int k = 1; k < path.Length; k++)
                {
                    Vector2 edge = path[k] - path[k - 1];
                    float length = edge.Length();
                    if (remaining > length) { remaining -= length; continue; }
                    Vector2 feet = path[k - 1] + edge.Normalized() * remaining;
                    if (OnWay ? ClearFork(feet) && feet.DistanceSquaredTo(_hero) > 17f * 17f
                        : PlaceDepartingFile(ref feet, edge, i))
                        _leavingFiles.Add((feet, edge));
                    break;
                }
            }
        }
        if (_leavingFiles.Count == 0) leaving = null;
        _departureSample = (own, world.Tick, gate, _roads[0], GameOptions.LowGraphics, preferred, _hero, leaving);
        return leaving;
    }

    // At the first step the bearer is still on the branch seen from the
    // square. At the last step the lead is the actual separation of the
    // armies on this edge, expressed at the road's scale. No local timer.
    private float GateQuarryDistance(Army quarry, out float gap)
    {
        gap = GateQuarryGap(_march!.Value, quarry);
        float t = Mathf.Clamp((GateDistance - GateStart) / (GateSpan - GateStart), 0f, 1f);
        float start = GateDepartureStart + DepartureDistance(quarry);
        float end = Mathf.Min(_gateLengths[^1], GateSpan + Mathf.Max(25f, gap * GateFileScale(GateSpan)));
        return Mathf.Lerp(Mathf.Min(start, end), end, t);
    }

    private bool PlaceQuarryFiles(Army quarry, float front, int scouts, ReadOnlySpan<int> ranks)
    {
        int count = Math.Min(quarry.Strength, GameOptions.LowGraphics ? 4 : OpposingLimit);
        var sample = (_gatePath, quarry, _run!.World.Tick, count, scouts, Ui.UiFx.Still);
        if (_quarrySample == sample) return _leavingFiles.Count != 0;
        _quarrySample = sample;
        // The prior gate sample owned this buffer. Recompute that sample if
        // a turn takes us back to the square on the same tick.
        _departureSample = null;
        _leavingFiles.Clear();
        float scale = GateFileScale(GateDistance);
        float space = 25f + (scouts == 0 ? 0f : FileGap(scouts - 1));
        for (int i = 0; i < count; i++)
        {
            float station = front - FileSpacing * scale * i;
            if (station < 65f || station < GateDistance + scale * space) break;
            Vector2 feet = GatePoint(station, out var heading);
            if (PlaceDepartingFile(ref feet, heading, i, ranks)) _leavingFiles.Add((feet, heading));
        }
        return _leavingFiles.Count != 0;
    }

    // Keep the files on the actual branch, not on top of each other at a
    // switchback. Stagger their feet on the two shoulders of the same lane.
    // On a narrow bridge, close up to the centre or skip the blocked sample.
    private bool PlaceDepartingFile(ref Vector2 feet, Vector2 edge, int file, ReadOnlySpan<int> ranks = default)
    {
        var side = edge.Normalized().Orthogonal() * (file % 2 == 0 ? 1 : -1);
        ReadOnlySpan<int> offsets = [4, 0, -4, 8, -8];
        foreach (int offset in offsets)
        {
            var at = feet + side * offset;
            if (!ClearDeparture(at, ranks)) continue;
            feet = at;
            return true;
        }
        return false;
    }

    private bool ClearDeparture(Vector2 at, ReadOnlySpan<int> ranks)
    {
        if (!Walkable(at) || at.DistanceSquaredTo(_hero) < 17 * 17 || _rackFeet?.DistanceSquaredTo(at) < 19 * 19)
            return false;
        foreach (var (other, _) in _leavingFiles)
            if (other.DistanceSquaredTo(at) < 13 * 13) return false;
        if (ranks.IsEmpty)
        {
            foreach (var foot in _musterFeet)
                if (foot.DistanceSquaredTo(at) < 15 * 15) return false;
        }
        else
        {
            for (int i = 0; i < ranks.Length; i++)
                if (ranks[i] >= 0 && _gateFiles[i].Feet.DistanceSquaredTo(at) < 15 * 15) return false;
        }
        foreach (var foot in _watchFeet)
            if (foot?.DistanceSquaredTo(at) < 15 * 15) return false;
        foreach (var post in _posts)
            if (post?.Fire?.DistanceSquaredTo(at) < 16 * 16) return false;
        foreach (var light in _townLights)
            if (light.Feet.DistanceSquaredTo(at) < 13 * 13) return false;
        foreach (var prop in _decor)
            if (prop.Feet.DistanceSquaredTo(at) < 9 * 9) return false;
        return true;
    }
}
