using Hanul.Sim.Campaign;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private enum CampWaitKind { Supply, Rest }

    private (int Army, int Camp, int Due, CampWaitKind Kind, Fix64 Before)? _campWait;
    private (int Army, CampWaitKind Kind, Fix64 Before, Fix64 After)? _campReceipt;

    internal static int ArmySupplyCamp(Army army) => army.Node >= 0 ? army.Node : army.EdgeTo;

    internal bool CanReadArmySupplyLine(Army army)
    {
        int camp = ArmySupplyCamp(army);
        return army is { Faction: >= 0, State: ArmyState.Idle or ArmyState.Marching, Outlaw: false }
            && Commands(army) && (uint)camp < (uint)World.RegionCount && !World.IsSea(camp);
    }

    internal bool IsWaitingAtArmyCamp(Army army) => army is { Node: >= 0, State: ArmyState.Idle }
        && (PendingArmyManeuver(army.Id) is null or { Kind: SavedArmyManeuverKind.Halt });

    internal string? ArmySupplyWaitBlock(Army army)
    {
        if (AwaitingBattle is not null || AutoResolvingBattle is not null || !CanReadArmySupplyLine(army) || !IsWaitingAtArmyCamp(army))
            return Loc.T("부대가 고을에서 정지한 뒤 보급을 기다릴 수 있습니다.");
        if (World.SupplyAtArmyCamp(army, army.Node) is not { } supply || supply.RationsAvailable.Sign <= 0)
            return Loc.T("지금 이 고을에서 받을 수 있는 군량이 없습니다.");

        int limit = supply.IsLocal ? CampaignWorld.MaxFoodDays : CampaignWorld.MaxFoodDays - 1;
        return army.Food.FloorToInt() >= limit ? Loc.T("지금은 필요한 군량이 가득하다.") : null;
    }

    private readonly Dictionary<int, SavedSupplyMarch> _supplyMarches = new();

    internal SavedSupplyMarch? SupplyMarchOf(Army army) =>
        _supplyMarches.TryGetValue(army.Id, out SavedSupplyMarch? plan) && plan.Camp == ArmySupplyCamp(army) ? plan : null;

    internal void HaltForSupplyCamp(Army army, int camp)
    {
        SavedArmyManeuver? pending = PendingArmyManeuver(army.Id);
        IReadOnlyList<int> path = army.Pursuing < 0 ? army.Path : Array.Empty<int>();
        if (army.Node >= 0 && pending is { Kind: SavedArmyManeuverKind.March } planned)
        {
            IReadOnlyList<int>? route = planned.Via >= 0
                ? World.MarchThrough(army, camp, planned.Via, planned.Target)?.Path
                : World.FindPath(army, camp, planned.Target);
            path = planned.FixedPath ?? route ?? Array.Empty<int>();
        }
        else if (pending is { Kind: SavedArmyManeuverKind.Pursue })
        {
            path = Array.Empty<int>();
        }

        // An active route can still list the current link's endpoint as its first leg.
        int skip = army.Node < 0 && path.Count > 0 && path[0] == camp ? 1 : 0;
        int[] onward = path.Skip(skip).ToArray();
        SavedSupplyMarch? plan = onward.Length > 0 ? new SavedSupplyMarch(army.Id, camp, onward) : null;
        SubmitArmyHalt(army.Id, plan);
    }

    internal bool CanResumeSupplyMarch(Army army, SavedSupplyMarch plan) =>
        AwaitingBattle is null && AutoResolvingBattle is null && Commands(army)
        && army.Node == plan.Camp && IsWaitingAtArmyCamp(army)
        && World.CanResumeMarch(army, plan.Path);

    internal bool ResumeSupplyMarch(int armyId)
    {
        if (World.ArmyById(armyId) is not { } army || SupplyMarchOf(army) is not { } plan || !CanResumeSupplyMarch(army, plan))
            return false;

        TakeBackMarch(armyId);
        _simulation.Submit(new ArmyMoveCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId,
            Target = World.RegionData(plan.Path[^1]).Id, FixedPath = plan.Path,
        });
        return true;
    }

    private void ApplySupplyMarchOrders()
    {
        foreach (SimCommand command in _simulation.LastCommands)
        {
            if (command.PlayerId != PlayerId)
                continue;

            switch (command)
            {
                case ArmyHaltCommand { SupplyMarch: { } plan }:
                    _supplyMarches[plan.Army] = plan;
                    break;
                case ArmyMoveCommand move:
                    _supplyMarches.Remove(move.ArmyId);
                    break;
                case ArmyPursueCommand pursue:
                    _supplyMarches.Remove(pursue.ArmyId);
                    break;
            }
        }
    }

    private void TrimSupplyMarches()
    {
        if (_supplyMarches.Count == 0)
            return;

        foreach (SavedSupplyMarch plan in _supplyMarches.Values.ToArray())
        {
            if (World.ArmyById(plan.Army) is not { } army || !Commands(army) || ArmySupplyCamp(army) != plan.Camp)
                _supplyMarches.Remove(plan.Army);
        }
    }

    internal (int Due, bool Resting)? ArmyCampWait(int army) =>
        _campWait is { } wait && wait.Army == army ? (wait.Due, wait.Kind == CampWaitKind.Rest) : null;

    internal (Fix64 Before, Fix64 After, bool Rested)? ArmyCampReceipt(int army) =>
        _campReceipt is { } receipt && receipt.Army == army ? (receipt.Before, receipt.After, receipt.Kind == CampWaitKind.Rest) : null;

    internal ArmyCampRest? QuoteArmyRest(Army army, int hours) =>
        AwaitingBattle is null && AutoResolvingBattle is null && _campWait is null
        && CanReadArmySupplyLine(army) && IsWaitingAtArmyCamp(army)
            ? World.ForecastArmyRest(army, hours) : null;

    internal SpoilsRationOffer? QuoteSpoilsRations(Army army, int targetDays = 2) =>
        AwaitingBattle is null && AutoResolvingBattle is null && _campWait is null
        && Hero is { } hero && CanReadArmySupplyLine(army) && PendingArmyManeuver(army.Id) is null
            ? World.SpoilsRationsOf(hero, army, targetDays) : null;

    internal string OrderSpoilsRations(SpoilsRationOffer offer, int targetDays)
    {
        string changed = Loc.T("전리품으로 군량을 살 조건이 달라졌습니다.");
        if (World.ArmyById(offer.Army) is not { } army || QuoteSpoilsRations(army, targetDays) != offer)
            return changed;

        _simulation.Submit(new BuySpoilsRationsCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer, TargetDays = targetDays,
        });

        if (!Time.PlayerPaused)
            return Loc.T("전리품으로 군량을 사도록 지시했습니다.");

        bool bought = false;
        void Observe(CampaignEvent e)
        {
            if (e.Kind == CampaignEventKind.ArmyRationsBoughtWithSpoils && e.ArmyA == offer.Army)
                bought = true;
        }

        EventSeen += Observe;
        try
        {
            if (!StepOnce())
                return Loc.T("전리품으로 군량을 사도록 지시했습니다.");

            return bought ? Loc.F("군량 {0:0.##}일분 구입, 남은 전리품 은 {1}",
                offer.Rations.ToDouble(), offer.SpoilsBefore - offer.Silver) : changed;
        }
        finally
        {
            EventSeen -= Observe;
        }
    }

    internal bool WaitForArmyRest(int armyId, int hours)
    {
        if (World.ArmyById(armyId) is not { } army || QuoteArmyRest(army, hours) is not { } rest)
            return false;

        StartArmyCampWait(army, rest.UntilTick, CampWaitKind.Rest, army.Fatigue);
        return true;
    }

    private void StartArmyCampWait(Army army, int due, CampWaitKind kind, Fix64 before)
    {
        _campReceipt = null;
        _campWait = (army.Id, army.Node, due, kind, before);
        Time.Resume();
    }

    internal bool WaitForArmySupply(int armyId)
    {
        if (_campWait is not null || World.ArmyById(armyId) is not { } army || ArmySupplyWaitBlock(army) is not null)
        {
            return false;
        }

        int midnight = (World.Day + 1) * CampaignWorld.TicksPerDay;
        StartArmyCampWait(army, midnight, CampWaitKind.Supply, army.Food);
        return true;
    }

    internal void CancelArmyCampWait()
    {
        if (_campWait is not null)
        {
            _campWait = null;
            Time.Pause();
        }
        _campReceipt = null;
    }

    private void CheckArmyCampWait()
    {
        if (_campWait is not { } wait)
        {
            return;
        }
        if (World.ArmyById(wait.Army) is not { } army || army.Node != wait.Camp || !Commands(army))
        {
            CancelArmyCampWait();
            return;
        }
        // Upkeep precedes encounters, so an army can finish its rest before a battle on the same tick.
        if (World.Tick >= wait.Due)
        {
            _campWait = null;
            Fix64 after = wait.Kind == CampWaitKind.Rest ? army.Fatigue : army.Food;
            _campReceipt = (army.Id, wait.Kind, wait.Before, after);
            Time.Pause();
        }
        else if (!CanReadArmySupplyLine(army) || !IsWaitingAtArmyCamp(army))
        {
            CancelArmyCampWait();
        }
    }
}
