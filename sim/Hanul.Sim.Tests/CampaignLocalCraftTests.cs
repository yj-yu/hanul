using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignLocalCraftTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Smith = ContentId.Parse("core:calling/smith");
    private static readonly ContentId Smithing = ContentId.Parse("core:skill/smithing");
    private static readonly ContentId ForgeSword = ContentId.Parse("core:activity/forge_sword");
    private static readonly ContentId Iron = ContentId.Parse("core:item/iron_sword");

    [Fact]
    public void ARealForgingBecomesTheNamedBuyersEquippedItemAndTheBuyerPaysOnce()
    {
        var (world, maker, buyer, item) = SetUp();
        var before = Copy(world);
        Character restoredMaker = before.CharacterById(maker.Id)!;
        Character restoredBuyer = before.CharacterById(buyer.Id)!;
        Assert.Equal(Hash(world), Hash(before));

        LocalCraftSaleQuote quote = Assert.IsType<LocalCraftSaleQuote>(world.OfferLocalCraft(maker, buyer));
        Assert.Equal(quote, before.OfferLocalCraft(restoredMaker, restoredBuyer));
        Assert.Equal(item.Id, quote.Item);
        Assert.Equal(Iron, quote.Gear.Id);
        Assert.Equal(30, quote.Silver);
        int makerSilver = maker.Silver;
        int buyerSilver = buyer.Silver;
        SellLocalCraftCommand cmd = Order(world, maker, quote);
        world.Advance([cmd, cmd with { Sequence = cmd.Sequence + 1 }]);
        before.Advance([cmd, cmd with { Sequence = cmd.Sequence + 1 }]);
        Assert.Equal(Hash(world), Hash(before));
        Assert.Equal(makerSilver + 30, maker.Silver);
        Assert.Equal(buyerSilver - 30, buyer.Silver);
        Assert.Equal(buyer.Id, item.Owner);
        Assert.Same(item, world.EquippedIn(buyer, ItemSlot.Weapon));
        Assert.Equal(maker.Id, item.Maker);
        Assert.Equal(ItemMarkKind.Made, item.Marks[0].Kind);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.LocalCraftSold && e.Value == item.Id && e.CharacterB == buyer.Id);

        CampaignWorld saved = Copy(world);
        Assert.Equal(Hash(world), Hash(saved));
        Assert.Equal(item.Id, saved.EquippedIn(saved.CharacterById(buyer.Id)!, ItemSlot.Weapon)?.Id);
        world.Plunder(buyer, maker, buyer.Region);
        Assert.Equal(maker.Id, item.Owner);
        Assert.Null(world.OfferLocalCraft(maker, buyer));
    }

    [Fact]
    public void ABetterForgedTierUsesTheExistingReplacementRule()
    {
        var (world, maker, buyer, _) = SetUp();
        Item worn = world.Forge(Content.Value.GetItem(Iron), buyer);
        ContentId spearRecipe = ContentId.Parse("core:activity/forge_spear");
        ContentId spearDef = ContentId.Parse("core:item/steel_spear");
        world.LifeOf(maker.Id)!.CallingRank = 1;
        world.Advance([new DoActivityCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(maker.Id), Sequence = 3, Activity = spearRecipe,
        }]);
        Item spear = Assert.Single(world.Items, item => item.Def == spearDef && item.Maker == maker.Id);
        WaitForWork(world, maker);
        LocalCraftSaleQuote quote = Assert.IsType<LocalCraftSaleQuote>(world.OfferLocalCraft(maker, buyer));
        Assert.Equal(90, quote.Silver);
        Assert.Equal(spear.Id, quote.Item);
        world.Advance([Order(world, maker, quote)]);
        Assert.Same(spear, world.EquippedIn(buyer, ItemSlot.Weapon));
        Assert.Equal(buyer.Id, worn.Owner);
        Assert.False(worn.Equipped);
    }

    [Theory]
    [InlineData("price")]
    [InlineData("buyer travelling")]
    [InlineData("different town")]
    [InlineData("seller travelling")]
    [InlineData("same tier")]
    [InlineData("buyer silver")]
    [InlineData("stale equipped")]
    [InlineData("heirloom")]
    [InlineData("hostile")]
    public void AChangedOfferCannotMoveTheItemOrEitherPurse(string rejected)
    {
        var (world, maker, buyer, item) = SetUp();
        LocalCraftSaleQuote quote = Assert.IsType<LocalCraftSaleQuote>(world.OfferLocalCraft(maker, buyer));
        SellLocalCraftCommand cmd = Order(world, maker, quote);
        switch (rejected)
        {
            case "price":
                cmd = cmd with { Silver = quote.Silver - 1 };
                break;
            case "buyer travelling":
                buyer.TravelTo = world.LinksOf(buyer.Region).First();
                buyer.ArriveTick = world.Tick + 200;
                break;
            case "different town":
                buyer.Region = world.LinksOf(buyer.Region).First(world.HasTown);
                break;
            case "seller travelling":
                maker.TravelTo = world.LinksOf(maker.Region).First();
                maker.ArriveTick = world.Tick + 200;
                break;
            case "same tier":
                world.Forge(Content.Value.GetItem(Iron), buyer);
                break;
            case "buyer silver":
                buyer.Silver = quote.Silver - 1;
                break;
            case "stale equipped":
                item.Equipped = !item.Equipped;
                break;
            case "heirloom":
                item.Heirloom = 0;
                break;
            default:
                buyer.ChangeRelation(maker.Id, -100);
                break;
        }
        CampaignWorld control = Copy(world);
        world.ClearEvents();
        world.Advance([cmd]);
        control.Advance([]);
        Assert.Equal(Hash(control), Hash(world));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.LocalCraftSold);
        Assert.Equal(maker.Id, item.Owner);
    }

    [Fact]
    public void DroppingOrPassingThroughAnotherOwnerConsumesOnlyTheNewRetailEligibility()
    {
        var (world, maker, buyer, item) = SetUp();
        int where = maker.Region;
        CampaignWorld.Drop(item, where);
        Assert.Equal(ItemMarkKind.Made, item.Marks[0].Kind);
        Assert.Same(item, world.LostPieceOf(maker));
        var droppedCopy = Copy(world);
        Assert.Equal(Hash(world), Hash(droppedCopy));
        // Recover via the established ownership transition without starting a rare artifact event.
        item.Owner = buyer.Id;
        world.Plunder(buyer, maker, where);
        Assert.Null(world.OfferLocalCraft(maker, buyer));

        ActivityDef recipe = world.ActivityList.First(activity => activity.Id == ForgeSword);
        world.PerformActivity(maker, recipe);
        Item newer = world.Items.Last(craft => craft.Owner == maker.Id && craft.Marks.Count > 0 && craft.Marks[0].Kind == ItemMarkKind.LocalCraft);
        world.Plunder(maker, buyer, where);
        Assert.Equal(buyer.Id, newer.Owner);
        Assert.Equal(ItemMarkKind.Made, newer.Marks[0].Kind);
        world.Plunder(buyer, maker, where);
        Assert.Null(world.OfferLocalCraft(maker, buyer));

        Item acquired = world.Forge(Content.Value.GetItem(Iron), maker);
        Assert.Equal(-1, acquired.Maker);
        Assert.Null(world.OfferLocalCraft(maker, buyer));
    }

    private static (CampaignWorld World, Character Maker, Character Buyer, Item Item) SetUp()
    {
        CampaignWorld world = CampaignWorld.Create(Setup);
        Character maker = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && world.CityAt(p.Region) is not null
            && p.IsAdultAt(world.Day, world.DaysPerYear) && world.EquippedIn(p, ItemSlot.Weapon) is null);
        Character buyer = world.People.First(p => p.Id != maker.Id && p.IsAlive && p.Post == CharacterPost.Drifter
            && p.IsAdultAt(world.Day, world.DaysPerYear) && world.EquippedIn(p, ItemSlot.Weapon) is null);
        int player = CampaignWorld.HeroPlayerId(maker.Id);
        buyer.Region = maker.Region;
        buyer.Silver = 150;
        maker.Silver = 400;
        maker.Set(Ability.Valour, 100);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = maker.Id }]);
        world.Advance([new TakeCallingCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Calling = Smith }]);
        world.LifeOf(maker.Id)!.Practice[world.SkillIndex(Smithing)] = 1000;
        WaitForWork(world, maker);
        world.Advance([new DoActivityCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Activity = ForgeSword }]);
        Item item = Assert.Single(world.Items, i => i.Owner == maker.Id && i.Maker == maker.Id && i.Def == Iron);
        Assert.Equal(ItemMarkKind.LocalCraft, item.Marks[0].Kind);
        Assert.Same(item, world.EquippedIn(maker, ItemSlot.Weapon));
        WaitForWork(world, maker);
        return (world, maker, buyer, item);
    }

    private static void WaitForWork(CampaignWorld world, Character hero)
    {
        while (world.IsBusy(hero))
        {
            world.Advance([]);
        }
    }

    private static SellLocalCraftCommand Order(CampaignWorld world, Character seller, LocalCraftSaleQuote quote) => new()
    {
        Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(seller.Id), Sequence = 10,
        Item = quote.Item, Buyer = quote.Buyer, Region = quote.Region, Silver = quote.Silver,
        EquippedBySeller = quote.EquippedBySeller,
    };

    private static CampaignSetup Setup => CampaignSetup.BorderWar(Content.Value, 8,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));

    private static CampaignWorld Copy(CampaignWorld source)
    {
        var writer = new SimWriter();
        source.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(Setup);
        copy.Load(new SimReader(writer.ToArray()));
        return copy;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        hash.Add(world.Tick);
        world.WriteHash(hash);
        return hash.Finish();
    }
}
