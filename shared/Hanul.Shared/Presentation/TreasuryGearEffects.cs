using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Shared.Presentation;

/// <summary>Nominal per-item battle modifiers for the treasury, including fame but not set bonuses.
/// HP and attack are percentages before the simulation's integer rounding.</summary>
public readonly record struct TreasuryGearEffects(int AttackPercent, int HpPercent, int Defense, int SpeedPercent)
{
    public static TreasuryGearEffects Of(ItemDef def, Item item)
    {
        var (hp, attack, speed) = CampaignWorld.StageGearPercent(item, def);
        return new TreasuryGearEffects(def.AttackPercent + attack, def.HpPercent + hp, def.Defense, def.SpeedPercent + speed);
    }
}
