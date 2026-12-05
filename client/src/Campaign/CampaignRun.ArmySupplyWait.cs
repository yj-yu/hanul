using Hanul.Sim.Campaign;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private (int Army, int Camp, int Due, Fix64 Food)? _armySupplyWait;
    private (int Army, Fix64 Before, Fix64 After)? _armySupplyReceipt;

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

    internal int? ArmySupplyWaitDue(int army) =>
        _armySupplyWait is { } wait && wait.Army == army ? wait.Due : null;

    internal (Fix64 Before, Fix64 After)? ArmySupplyReceipt(int army) =>
        _armySupplyReceipt is { } receipt && receipt.Army == army ? (receipt.Before, receipt.After) : null;

    internal bool WaitForArmySupply(int armyId)
    {
        if (World.ArmyById(armyId) is not { } army || ArmySupplyWaitBlock(army) is not null)
        {
            return false;
        }

        _armySupplyReceipt = null;
        int midnight = (World.Day + 1) * CampaignWorld.TicksPerDay;
        _armySupplyWait = (army.Id, army.Node, midnight, army.Food);
        Time.Resume();
        return true;
    }

    internal void CancelArmySupplyWait()
    {
        if (_armySupplyWait is not null)
        {
            _armySupplyWait = null;
            Time.Pause();
        }
        _armySupplyReceipt = null;
    }

    private void CheckArmySupplyWait()
    {
        if (_armySupplyWait is not { } wait)
        {
            return;
        }
        if (World.ArmyById(wait.Army) is not { } army || army.Node != wait.Camp || !Commands(army))
        {
            CancelArmySupplyWait();
            return;
        }
        // The daily debit and delivery precede any encounter found on the same tick.
        if (World.Tick >= wait.Due)
        {
            _armySupplyWait = null;
            _armySupplyReceipt = (army.Id, wait.Food, army.Food);
            Time.Pause();
        }
        else if (!CanReadArmySupplyLine(army) || !IsWaitingAtArmyCamp(army))
        {
            CancelArmySupplyWait();
        }
    }
}
