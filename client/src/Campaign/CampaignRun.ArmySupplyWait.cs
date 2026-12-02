using Hanul.Sim.Campaign;
using Hanul.Sim.Numerics;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private (int Army, int Camp, int Due, Fix64 Food)? _armySupplyWait;
    private (int Army, Fix64 Before, Fix64 After)? _armySupplyReceipt;

    internal bool CanReadArmySupplyLine(Army army) =>
        army is { Faction: >= 0, Node: >= 0, State: ArmyState.Idle, Outlaw: false }
        && Commands(army) && !World.IsSea(army.Node) && World.Regions[army.Node].Owner != army.Faction;

    internal int? ArmySupplyWaitDue(int army) =>
        _armySupplyWait is { } wait && wait.Army == army ? wait.Due : null;

    internal (Fix64 Before, Fix64 After)? ArmySupplyReceipt(int army) =>
        _armySupplyReceipt is { } receipt && receipt.Army == army ? (receipt.Before, receipt.After) : null;

    internal bool WaitForArmySupply(int armyId)
    {
        if (AwaitingBattle is not null || World.ArmyById(armyId) is not { } army || !CanReadArmySupplyLine(army)
            || World.SupplyDepotOf(army) is null || army.Food.FloorToInt() >= CampaignWorld.MaxFoodDays - 1)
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
        else if (!CanReadArmySupplyLine(army))
        {
            CancelArmySupplyWait();
        }
    }
}
