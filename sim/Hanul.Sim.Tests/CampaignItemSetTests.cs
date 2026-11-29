using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Item sets: pieces of one set worn together add the set's bonuses step by step, a piece put away takes its step
/// back, and every set in the content is reachable by the pieces that name it.
/// </summary>
public sealed class CampaignItemSetTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId BearClan = ContentId.Parse("core:itemset/bear_clan_gear");

    [Fact]
    public void TwoPiecesOfASetAddItsFirstBonusAndTheThirdAddsTheNext()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 11, Hanmoe, Cheonwon));
        Army army = world.Armies.First(a => a.Faction == 0 && a.General >= 0);
        Character general = world.CharacterById(army.General)!;
        foreach (Item item in world.Items.Where(i => i.Owner == general.Id))
        {
            item.Equipped = false;
        }

        general.Set(Ability.Valour, 50);
        general.Set(Ability.Command, 50);
        Item coat = world.Forge(Content.Value.GetItem(ContentId.Parse("core:item/bear_hide_coat")), general);
        Assert.Equal(1, Assert.Single(world.SetsWorn(general)).Pieces);
        Assert.Empty(world.SetBonuses(general));
        int oneValour = world.EffectiveAbility(general, Ability.Valour);

        Item axe = world.Forge(Content.Value.GetItem(ContentId.Parse("core:item/mountain_echo_axe")), general);
        int axeValour = Content.Value.GetItem(axe.Def).Abilities.GetValueOrDefault("valour");
        Assert.Equal(oneValour + axeValour + 2, world.EffectiveAbility(general, Ability.Valour));
        GeneralStats two = world.GeneralStatsFor(army);

        world.Forge(Content.Value.GetItem(ContentId.Parse("core:item/spirit_horn")), general);
        (ItemSetDef set, int pieces) = Assert.Single(world.SetsWorn(general));
        Assert.Equal(BearClan, set.Id);
        Assert.Equal(3, pieces);
        Assert.Equal(2, world.SetBonuses(general).Count());
        GeneralStats three = world.GeneralStatsFor(army);
        Assert.True(three.Hp > two.Hp, $"hp {three.Hp} should beat {two.Hp} with the full set");

        coat.Equipped = false;
        Assert.Single(world.SetBonuses(general));
        Assert.True(world.GeneralStatsFor(army).Hp < three.Hp, "the full-set hp stayed after the coat came off");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void PiecesOfDifferentSetsDoNotMakeASet()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 12, Hanmoe, Cheonwon));
        Character general = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General);
        foreach (Item item in world.Items.Where(i => i.Owner == general.Id))
        {
            item.Equipped = false;
        }

        world.Forge(Content.Value.GetItem(ContentId.Parse("core:item/bear_hide_coat")), general);
        world.Forge(Content.Value.GetItem(ContentId.Parse("core:item/frost_blade")), general);
        Assert.Equal(2, world.SetsWorn(general).Count);
        Assert.Empty(world.SetBonuses(general));
    }

    [Fact]
    public void EverySetHasTheCultureItsPiecesComeFromAndEnoughPiecesForItsLastBonus()
    {
        Assert.NotEmpty(Content.Value.ItemSets);
        foreach (ItemSetDef set in Content.Value.ItemSets)
        {
            List<ItemDef> pieces = Content.Value.Items.Where(i => i.Set == set.Id).ToList();
            Assert.True(pieces.Count >= set.Bonuses[^1].Count, $"{set.Id} cannot be completed");
            Assert.Single(pieces.Select(p => p.Culture).Distinct());
            Assert.Equal(pieces.Count, pieces.Select(p => p.Slot).Distinct().Count());
        }
    }
}
