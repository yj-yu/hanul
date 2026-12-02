using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class TreasuryGearEffectsTests
{
    [Theory]
    [InlineData(ItemSlot.Weapon, 0, 13, 0, 0, -3, 13, 0, 0, -3)]
    [InlineData(ItemSlot.Weapon, 2, 13, 0, 0, -3, 19, 0, 0, -3)]
    [InlineData(ItemSlot.Armour, 2, 0, 8, 4, -5, 0, 14, 4, -5)]
    [InlineData(ItemSlot.Mount, 3, 0, 0, 0, 8, 0, 0, 0, 14)]
    [InlineData(ItemSlot.Trinket, 3, 0, 0, 2, -2, 0, 0, 2, -2)]
    [InlineData(ItemSlot.Treasure, 3, 0, 0, 0, 0, 0, 0, 0, 0)]
    [InlineData(ItemSlot.Mount, -1, 0, 0, 0, 8, 0, 0, 0, 8)]
    [InlineData(ItemSlot.Weapon, 2, -8, 0, 0, -3, -2, 0, 0, -3)]
    [InlineData(ItemSlot.Armour, 2, 0, -6, 4, -5, 0, 0, 4, -5)]
    public void ShowsBaseModifiersAndOnlyTheMatchingFameBonus(ItemSlot slot, int stage,
        int attack, int hp, int defense, int speed, int expectedAttack, int expectedHp, int expectedDefense, int expectedSpeed)
    {
        var id = ContentId.Parse("core:item/test_gear");
        var def = new ItemDef
        {
            Id = id, Names = new LocalizedText { Ko = "장비", En = "Gear" }, Slot = slot,
            AttackPercent = attack, HpPercent = hp, Defense = defense, SpeedPercent = speed,
        };
        var item = new Item(0, id, 0) { Stage = stage };
        var expected = new TreasuryGearEffects(expectedAttack, expectedHp, expectedDefense, expectedSpeed);
        Assert.Equal(expected, TreasuryGearEffects.Of(def, item));
        item.Equipped = true;
        Assert.Equal(expected, TreasuryGearEffects.Of(def, item)); // preview is useful before equipping too
    }
}
