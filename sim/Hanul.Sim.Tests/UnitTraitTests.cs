using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Unit tags that change the fighting: pikes against mounts and shots that pierce armour.</summary>
public class UnitTraitTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void KnownTagsBecomeTraitsAndUnknownTagsAreKeptAsText()
    {
        UnitTraits traits = UnitTraitNames.Parse(new[] { "melee", "anti_cavalry", "festival_favourite" });

        Assert.Equal(UnitTraits.Melee | UnitTraits.AntiCavalry, traits);
        Assert.Equal(UnitTraits.None, UnitTraitNames.Parse(new[] { "festival_favourite" }));
    }

    [Fact]
    public void EverySpearIsAPikeAndEveryRiderIsMounted()
    {
        foreach (Culture culture in Content.Value.Cultures)
        {
            foreach (UnitType unit in Content.Value.UnitsOf(culture.Id))
            {
                if (unit.Role == UnitRole.Spear)
                {
                    Assert.True((unit.Traits & UnitTraits.AntiCavalry) != 0, $"{unit.Id} is a spear without anti_cavalry");
                }

                if (unit.Role == UnitRole.Cavalry)
                {
                    Assert.True((unit.Traits & UnitTraits.Mounted) != 0, $"{unit.Id} rides without mounted");
                }
            }
        }
    }

    [Fact]
    public void PikesHurtMountsAndFootmenAlike()
    {
        UnitType pike = Unit("core:unit/hanmoe_spear");
        UnitType horse = Unit("core:unit/cheonwon_cavalry");
        UnitType elephant = Unit("core:unit/mahadipa_cavalry");
        UnitType footman = Unit("core:unit/cheonwon_infantry");

        Assert.Equal(pike.Stats.Attack - horse.Stats.Defense / 2 + BattleWorld.AntiCavalryBonus, BattleWorld.MeleeDamage(pike, horse, charging: false, roll: 0));
        Assert.Equal(pike.Stats.Attack - elephant.Stats.Defense / 2 + BattleWorld.AntiCavalryBonus, BattleWorld.MeleeDamage(pike, elephant, charging: false, roll: 0));
        Assert.Equal(pike.Stats.Attack - footman.Stats.Defense / 2, BattleWorld.MeleeDamage(pike, footman, charging: false, roll: 0));
    }

    [Fact]
    public void AChargeIntoPikesKeepsHalfItsWeight()
    {
        UnitType horse = Unit("core:unit/cheonwon_cavalry");
        UnitType pike = Unit("core:unit/hanmoe_spear");
        UnitType footman = Unit("core:unit/hanmoe_infantry");

        Assert.True(horse.Stats.Charge >= 2, "the test needs a charging unit");
        Assert.Equal(horse.Stats.Attack - pike.Stats.Defense / 2 + horse.Stats.Charge / 2, BattleWorld.MeleeDamage(horse, pike, charging: true, roll: 0));
        Assert.Equal(horse.Stats.Attack - footman.Stats.Defense / 2 + horse.Stats.Charge, BattleWorld.MeleeDamage(horse, footman, charging: true, roll: 0));
        Assert.Equal(horse.Stats.Attack - pike.Stats.Defense / 2, BattleWorld.MeleeDamage(horse, pike, charging: false, roll: 0));
    }

    [Fact]
    public void ArmourPiercingShotsIgnoreDefence()
    {
        UnitType crossbow = Unit("core:unit/eldmark_archer");
        UnitType bow = Unit("core:unit/hanmoe_archer");
        UnitType elephant = Unit("core:unit/mahadipa_cavalry");

        Assert.True((crossbow.Traits & UnitTraits.ArmorPiercing) != 0, "the Eldmark archer should pierce armour");
        Assert.Equal(UnitTraits.None, bow.Traits & UnitTraits.ArmorPiercing);
        Assert.Equal(crossbow.Stats.Attack + 2, BattleWorld.ShotDamage(crossbow, elephant, roll: 2));
        Assert.Equal(bow.Stats.Attack - elephant.Stats.Defense / 2 + 2, BattleWorld.ShotDamage(bow, elephant, roll: 2));
    }

    [Fact]
    public void DamageNeverDropsBelowOne()
    {
        UnitType levy = Unit("core:unit/mahadipa_spear");
        UnitType knight = Unit("core:unit/eldmark_cavalry");

        Assert.True(BattleWorld.MeleeDamage(levy, knight, charging: false, roll: 0) >= 1);
        Assert.True(BattleWorld.ShotDamage(Unit("core:unit/mahadipa_archer"), knight, roll: 0) >= 1);
    }

    private static UnitType Unit(string id)
    {
        return Content.Value.GetUnit(ContentId.Parse(id));
    }
}
