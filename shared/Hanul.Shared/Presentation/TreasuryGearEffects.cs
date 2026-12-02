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
        int stage = CampaignWorld.StageOf(item);
        return new TreasuryGearEffects(
            def.AttackPercent + (def.Slot == ItemSlot.Weapon ? 3 * stage : 0),
            def.HpPercent + (def.Slot == ItemSlot.Armour ? 3 * stage : 0),
            def.Defense,
            def.SpeedPercent + (def.Slot == ItemSlot.Mount ? 2 * stage : 0));
    }
}
