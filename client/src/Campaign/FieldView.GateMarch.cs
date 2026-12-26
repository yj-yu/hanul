using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // The first and last paces are on the regional ground. The orders, clock and
    // progress strip belong to the march from the very first simulation tick.
    private bool OnGateMarch => _march.HasValue && !OnWay;
    private bool GateInbound => _march?.To == _region;
    private bool JourneyHeader => OnWay || OnGateMarch;
    private float GateDistance { get; set; }

    private const float GateStart = 12f;
    // Both sides can determine the join from the edge alone, including a
    // paused load that has never built the neighbouring town. Keep the
    // middle of very short links available to the wilderness and encounters.
    private static float GateFraction(CampaignWorld world, ArmyRoad leg)
    {
        float length = (float)world.LinkLength(leg.From, leg.To).ToDouble();
        return length > 20f ? 2f / length : .1f;
    }

    private (Army Army, int Tick, int Gate, int Other, bool Inbound)? _gateSurvey;
    private bool _gateClear;
    private Army? _gateQuarry;
    private (CampaignRun Run, int Gate, int Other)? _gateTried;

    // A single company ahead can share the same ground, even after we
    // cancel pursuit and finish this leg. Derive this from live positions
    // so re-entering the field mid-step doesn't need a remembered click.
    private Army? GateQuarry(ArmyRoad leg)
    {
        bool clear = leg.Progress <= .5f
            ? ClearGateMarch(leg, leg.From, leg.To)
            : ClearGateMarch(leg, leg.To, leg.From);
        return clear ? _gateQuarry : null;
    }

    // On a recall the same road is measured from the opposite end.
    private float GateQuarryGap(ArmyRoad leg, Army quarry) =>
        DepartureDistance(quarry) - (WayWidth - 68f) * (quarry.EdgeFrom == leg.From ? leg.Progress : 1f - leg.Progress);

    // Oncoming troops, contact and a contested gate still need the road
    // view and its combat controls. Never hide a second threat at a fork.
    private bool ClearGateMarch(ArmyRoad leg, int gate, int other)
    {
        var run = _run!;
        if (Peek || run.Autoplay || run.AwaitingBattle != null || run.AutoResolvingBattle != null
            || run.Explorer?.Regions[gate] == RegionKnowledge.Unknown)
            return false;
        var world = run.World;
        bool inbound = gate == leg.To;
        var key = (leg.Army, world.Tick, gate, other, inbound);
        if (_gateSurvey == key) return _gateClear;
        _gateSurvey = key;
        _gateClear = false;
        _gateQuarry = null;
        if (inbound && leg.Army.Pursuing >= 0) return false;
        // A known quarry may already be miles up this very road. The
        // commander still has to file through the gate to follow it.
        bool distant = !inbound && leg.Army.Pursuing >= 0
            && world.ArmyById(leg.Army.Pursuing) is { IsAlive: true, Node: < 0, AtSea: false,
                State: ArmyState.Marching } target
            && target.EdgeFrom == gate && target.EdgeTo == other
            && run.Explorer?.Regions[other] != RegionKnowledge.Unknown
            && world.Hostile(leg.Army, target) && GateQuarryGap(leg, target) > 210f;
        for (int i = 0; i < world.Armies.Count; i++)
        {
            var rival = world.Armies[i];
            if (rival == leg.Army || !rival.IsAlive || rival.AtSea
                || distant && rival.Id == leg.Army.Pursuing) continue;
            bool close = rival.Node == gate;
            if (rival.Node < 0 && rival.State == ArmyState.Marching)
            {
                if (rival.EdgeFrom == gate)
                    close = ArmyRoad.LinkProgress(world, rival) < .34f;
                else if (rival.EdgeTo == gate)
                    close = ArmyRoad.LinkProgress(world, rival) > .66f;
            }
            if (!close || !world.Hostile(leg.Army, rival)) continue;
            // Once the fleeing column has gone beyond the town road,
            // do not send a returning commander back to the wilderness.
            // A column coming towards the gate must still trigger contact.
            if (inbound && rival.Node < 0 && rival.State == ArmyState.Marching
                && rival.EdgeFrom == gate && rival.EdgeTo == other
                && DepartureDistance(rival) > 210f) continue;
            if (_gateQuarry != null || rival.Node >= 0 || rival.EdgeFrom != gate || rival.EdgeTo != other
                || rival.Strength <= 0 || run.Explorer?.Regions[other] == RegionKnowledge.Unknown) return false;
            float gap = GateQuarryGap(leg, rival);
            if (gap is < 25f or > 210f) return false;
            _gateQuarry = rival;
        }
        if (leg.Army.Pursuing >= 0 && (!distant || _gateQuarry != null) && _gateQuarry?.Id != leg.Army.Pursuing) return false;
        return _gateClear = true;
    }

    // Reconstruct from the live edge on V and load. Turning around exchanges
    // the endpoints, but leaves the point on the same branch unchanged.
    private bool FollowGateMarch(ArmyRoad leg, bool entering = false)
    {
        bool inbound = leg.Progress > .5f;
        int gate = inbound ? leg.To : leg.From;
        int other = inbound ? leg.From : leg.To;
        float phase = (inbound ? 1f - leg.Progress : leg.Progress) / GateFraction(_run!.World, leg);
        if (phase > 1f || !ClearGateMarch(leg, gate, other)) return false;

        bool samePath = !entering && OnGateMarch && _region == gate && _march is { } previous
            && previous.Way == leg.Way && previous.Army == leg.Army;
        if (!samePath)
        {
            // A bay or a crowded yard can block this end. Remember a failed
            // layout so the next tick does not rebuild both fields again.
            var branch = (_run, gate, other);
            if (!entering && OnWay && _gateTried == branch) return false;
            if (entering || OnWay || _region != gate) LayOut(gate);
            _gateTried = branch;
            if (!PrepareGatePath(other) || PlaceMuster(leg.Army.FullStrength) == 0) return false;
            _gateTried = null;
        }

        // Approach the long road's smaller ground scale gradually. The
        // derivative stays positive, and turning back retraces every point.
        float distance = Mathf.Lerp(GateStart, GateSpan, phase + .86f * phase * phase * (1f - phase));

        if (!samePath || _wayFrom != leg.From || _wayTo != leg.To)
        {
            ClearCrossroads();
            _chaseOffer = null;
            _sortieCompany = null;
            _wayHeaderStamp = null;
            _wayFrom = leg.From;
            _wayTo = leg.To;
            _wayRiver = _waySea = false;
            _reverseFord = FordRunsLeft(_run.World, leg.From, leg.To);
            if (!ContinuesMarch(leg)) _marchFacesLeft = _reverseFord;
            _nearGate = false;
            _nearExit = null;
            _nearSite = null;
            _nearPasser = null;
            _card!.Hide();
            _road!.Hide();
            SetFieldAction(null);
            CancelFieldWalk();
            ResetGateGuide();
            ResetFieldTrail();
        }

        float travelled = Mathf.Abs(distance - GateDistance);
        _march = leg;
        GateDistance = distance;
        _hero = GatePoint(distance, out var heading);
        FaceTravel(inbound ? -heading : heading);
        _moving = samePath && travelled > .001f && _run.Time.Running && !UiFx.Still;
        if (_moving) AdvanceFieldStride(travelled);
        return true;
    }

    internal Func<int, int, float, Vector2>? AtlasRoadBearing { private get; set; }

    private readonly record struct MarchView(Vector2 Tangent, Vector2 Bearing, float Weight, bool Inbound);

    // Use the same geographical heading on the two pieces of terrain. Sample
    // across several files rather than steering the camera with every foot.
    private MarchView MarchFraming(CampaignWorld world)
    {
        if (!JourneyHeader || OnContact || _waySea || Peek) return default;
        float progress = WayProgress();
        bool inbound = progress > .5f;
        int gate = inbound ? _wayTo : _wayFrom;
        int other = inbound ? _wayFrom : _wayTo;
        float along = inbound ? 1f - progress : progress;
        float weight = 0f;
        Vector2 tangent;
        if (OnGateMarch)
        {
            weight = Mathf.SmoothStep(GateSpan * .48f, GateSpan, GateDistance);
            // Several exits share the first steps under the arch. Aim along
            // the branch beyond the fork, then pick up the last straight.
            Vector2 branch = GateFeet(Mathf.Min(190f, GateSpan)) - GateFeet(45f);
            Vector2 end = GateFeet(GateSpan + 34f) - GateFeet(GateSpan - 56f);
            tangent = branch.Normalized().Lerp(end.Normalized(), weight);
        }
        else
        {
            // The middle of a pass is built left to right. Keep this axis
            // through small bends, even when the commander reverses course.
            tangent = _reverseFord == inbound ? Vector2.Right : Vector2.Left;
            if (_march is { } leg && along < GateFraction(world, leg) + .14f
                && ClearGateMarch(leg, gate, other))
            {
                float join = GateFraction(world, leg);
                weight = 1f - Mathf.SmoothStep(join, join + .14f, along);
                float step = inbound ? -.031f : .031f;
                Vector2 road = RoadAt(progress + step) - RoadAt(progress - step);
                tangent = tangent.Lerp(road.Normalized(), weight);
            }
        }
        Vector2 bearing = AtlasRoadBearing?.Invoke(gate, other, along) ?? default;
        if (AtlasRoadBearing == null)
        {
            var a = world.RegionData(gate).Position;
            var b = world.RegionData(other).Position;
            bearing = new Vector2(b.X - a.X, b.Y - a.Y);
        }
        return new(tangent.Normalized(), bearing, weight, inbound);
    }

    private Vector2 GateFraming()
    {
        // Stay with the rear when the commander rounds a corner. Near the
        // join the framing follows the same tangent as the road camera.
        Vector2 rear = GateFeet(Mathf.Max(0f, GateDistance - 100f));
        return (rear - _hero) * .31f;
    }
}
