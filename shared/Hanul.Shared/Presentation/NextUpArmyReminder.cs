using Hanul.Sim.Campaign;

namespace Hanul.Shared.Presentation;

/// <summary>The army and reason displayed by a Next Up reminder, not the army's fluctuating food count.</summary>
public readonly record struct NextUpArmyReminder(int ArmyId, bool ShortFood, int IdleNode)
{
    private const int ShortFoodDays = 3;

    public static NextUpArmyReminder? Resolve(Army army, bool commanded, bool rulesCourt)
    {
        if (!commanded || !army.IsAlive || army.Militia || army.State == ArmyState.InBattle)
            return null;

        if (army.Food.FloorToInt() < ShortFoodDays)
            return new NextUpArmyReminder(army.Id, true, -1);
        if (rulesCourt && army.State == ArmyState.Idle && army.Node >= 0 && !army.Raiding)
            return new NextUpArmyReminder(army.Id, false, army.Node);
        return null;
    }

    public string Identity => ShortFood ? $"army:{ArmyId}:food" : $"army:{ArmyId}:idle:{IdleNode}";
}
