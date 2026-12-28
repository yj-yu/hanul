using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // One edge sample per frame for the route, both renderers and the header.
    // The hero has no personal TravelTo while leading an army.
    private ArmyRoad? _march;
    private Army? ContactEnemy { get; set; }
    internal bool OnContact => Active && Visible && (ContactEnemy != null || GateContact != null);
    internal bool ContactCardLeft => !UseSpatial && _hero.X > FieldWidth * .5f;

    // The encounter changes Marching to InBattle before the player answers.
    // Keep the last leg only for a genuine meeting on that same edge.
    private bool HoldRoadEncounter(CampaignWorld world)
    {
        if (_march is not { } last || last.Army is not { State: ArmyState.InBattle, Node: < 0 } army
            || last.From != army.EdgeFrom || last.To != army.EdgeTo)
            return false;

        // The world locks both armies at the meeting tick. CampaignRun can
        // pick up the pending battle on the next frame, even at normal speed.
        var fight = _run?.AutoResolvingBattle ?? _run?.AwaitingBattle;
        if (fight == null)
            foreach (var pending in world.PendingBattles)
                if (pending.ArmyA == army.Id || pending.ArmyB == army.Id)
                {
                    fight = pending;
                    break;
                }
        if (fight == null) return false;
        int rival = fight.ArmyA == army.Id ? fight.ArmyB : fight.ArmyB == army.Id ? fight.ArmyA : -1;
        if (rival < 0 || world.ArmyById(rival) is not { IsAlive: true } enemy) return false;

        if (OnGateMarch) BeginMarch(last);
        bool arrived = ContactEnemy != enemy;
        ContactEnemy = enemy;
        _march = last with { Progress = ArmyRoad.LinkProgress(world, army) };
        _hero = RoadAt(MarchProgress);
        _moving = false;
        if (arrived) SetMarchHeader(army);
        HideMarchOrders();
        SetFieldAction(null);
        return true;
    }

    private Army? MarchArmy => _march?.Army;
    private float MarchProgress => _march?.Progress ?? 0f;

    private bool _marchFacesLeft;
    private bool ReverseTrack => MarchArmy != null ? _marchFacesLeft : _reverseFord;

    private bool ContinuesMarch(ArmyRoad leg) => _march is { } last && last.Army == leg.Army
        && last.Way == leg.Way && last.From == leg.From && last.To == leg.To;

    private void OrientMarchTrack()
    {
        // Follow the whole road axis, not each bend. Keep the previous direction
        // while the player orbits through an almost end-on view.
        Vector2 axis = _reverseFord ? Vector2.Left : Vector2.Right;
        if (OnGateMarch)
        {
            axis = _gatePath[^1] - _gatePath[0];
            if (GateInbound) axis = -axis;
        }
        // At the join the camera follows the visible files. The whole
        // road can point to the opposite side of the screen on a bend.
        if (_marchView.Weight > 0f && SpatialActive)
        {
            var forward = _marchView.Inbound ? -_marchView.Tangent : _marchView.Tangent;
            axis = axis.Normalized().Lerp(forward, _marchView.Weight);
        }
        // A near-vertical road can straddle zero as the two camera
        // bearings line up. Apply the threshold in screen angle, not zoom.
        float side = FieldScreenDirection(axis.Normalized()).Normalized().X;
        if (Math.Abs(side) < .32f || _marchFacesLeft == (side < 0)) return;
        _marchFacesLeft = side < 0;
        FitWayProgress();
        _headerPlate!.QueueRedraw();
    }

    private void BeginMarch(ArmyRoad leg)
    {
        // Preserve the last readable direction when the same column
        // leaves the gate nearly vertical on screen.
        bool continuing = OnGateMarch && ContinuesMarch(leg);
        ContactEnemy = null;
        _march = leg;
        _region = leg.From;
        _nearPasser = null;
        _nearBeast = null;
        _nearNode = null;
        _nearSite = null;
        _nearExit = null;
        _nearGate = false;
        _roadActionRider = null;
        _card!.Hide();
        _shoreDepartureCard?.Close();
        HideRoadWake();
        HideRoadCamp();
        HideTrailMeal();
        _roadReturnButton?.Hide();
        _turnButton?.Hide();
        _reportedRoadRetreatButton?.Hide();
        _road!.Hide();
        SetFieldAction(null);
        LayOutWay(leg.Way, leg.From, leg.To);
        if (!continuing) _marchFacesLeft = _reverseFord;
        _hero = RoadAt(leg.Progress);
        _moving = false;
        ResetFieldTrail();
        FaceFord();
    }

    private void FollowMarch(ArmyRoad leg, float delta)
    {
        if (FollowGateMarch(leg))
        {
            UpdateMarchOrders(leg.Army);
            return;
        }
        // A reversal keeps the same way number but has opposite endpoints.
        if (OnGateMarch || !ContinuesMarch(leg))
        {
            BeginMarch(leg);
        }
        else
        {
            var last = _march!.Value;
            _march = leg;
            Vector2 next = RoadAt(leg.Progress);
            Vector2 step = next - _hero;
            _hero = next;
            _moving = step.LengthSquared() > 0.000001f;
            if (_moving)
            {
                FaceTravel(step);
                AdvanceFieldStride(Mathf.Abs(RoadDistance(leg.Progress) - RoadDistance(last.Progress)));
            }
        }

        AdvanceFordKeeper(delta);
        MoveBeasts(delta);
        UpdateMarchOrders(leg.Army);
    }
}
