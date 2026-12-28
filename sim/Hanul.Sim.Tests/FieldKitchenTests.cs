using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FieldKitchenTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData(FieldKitchenChoice.Tend)]
    [InlineData(FieldKitchenChoice.Share)]
    public void TheSameReturningColumnCanFeedTheWoundedOrTheVillageExactlyOnce(FieldKitchenChoice choice)
    {
        var (world, army) = AfterBattle();
        int hero = army.General;
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(hero));
        Assert.Equal((hero, army.Id, 12), (offer.Commander, offer.Army, offer.Wounded));
        Assert.True(offer.CanTend && offer.CanShare);
        Assert.Equal(CampaignWorld.BattleWoundBurden(12, army.Strength), (offer.Morale, offer.Fatigue));
        Assert.Equal(army.Strength, offer.Portions);
        Assert.Equal(army.EdgeFrom, offer.Region);
        Assert.True(offer.Witness >= 0);
        ulong beforeAdvice = Hash(world);
        var advice = world.KitchenAdvice(offer);
        Assert.Equal(beforeAdvice, Hash(world));
        Assert.Equal((FieldKitchenChoice.Tend, 100, 100), (advice.Preferred, advice.Coverage, advice.AfterCoverage));
        var town = world.CityAt(offer.Region)!;
        long stock = town.Stock[offer.Commodity];
        var (food, morale, fatigue) = (army.Food, army.Morale, army.Fatigue);

        CampaignWorld resumed = Reload(world, hero);
        Assert.Equal(offer, resumed.FieldKitchenFor(hero));
        Assert.Equal(advice, resumed.KitchenAdvice(offer));
        var order = Order(world, offer, choice);
        bool tend = choice == FieldKitchenChoice.Tend;
        var opposite = tend ? FieldKitchenChoice.Share : FieldKitchenChoice.Tend;
        world.Advance([order, order with { Sequence = 2, Choice = opposite }]);
        resumed.Advance([order]);
        Assert.Equal(Hash(resumed), Hash(world));

        Assert.Equal(food - Fix64.One, army.Food);
        Assert.Equal(morale + Fix64.FromInt(tend ? offer.Morale : 0), army.Morale);
        Assert.Equal(fatigue - Fix64.FromInt(tend ? offer.Fatigue : 0), army.Fatigue);
        long delivered = tend ? 0 : (long)offer.Portions * CampaignWorld.SoldierGrain;
        Assert.Equal(stock + delivered, town.Stock[offer.Commodity]);
        Assert.Equal(offer.Portions, army.Strength);

        CampaignWorld after = Reload(world, hero);
        Assert.Null(after.FieldKitchenFor(hero));
        var personal = tend ? MemoryKind.FieldKitchenWounded : MemoryKind.FieldKitchenVillage;
        var witnessed = tend ? MemoryKind.WitnessedKitchenWounded : MemoryKind.WitnessedKitchenVillage;
        int count = tend ? offer.Wounded : offer.Portions;
        Assert.Contains(new Memory(after.Day, personal, offer.Witness, offer.Region, count), after.SoulOf(hero)!.Memories);
        Assert.Contains(new Memory(after.Day, witnessed, hero, offer.Region, count), after.SoulOf(offer.Witness)!.Memories);
        after.Advance([order with { Tick = after.Tick, Sequence = 3 }]);
        world.Advance([]);
        Assert.Equal(Hash(world), Hash(after));
    }

    [Fact]
    public void WithEveryoneHomeTheVillageCanStillBeFedButThereAreNoWoundsToTreat()
    {
        var (world, army) = AfterBattle(wounded: false);
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(army.General));
        Assert.Equal((95, 0), (offer.Portions, offer.Wounded));
        Assert.False(offer.CanTend);
        Assert.True(offer.CanShare);
        Assert.Equal(FieldKitchenChoice.Keep, world.KitchenAdvice(offer).Preferred);
        Fix64 before = army.Food;
        var town = world.CityAt(offer.Region)!;
        Array.Clear(town.Stock);
        Array.Clear(town.Desired);
        town.Desired[offer.Commodity] = 10_000;
        Assert.False(world.MarketFoodAt(offer.Region).HasRoomToFeedReturnees);
        world.Advance([Order(world, offer, FieldKitchenChoice.Tend)]);
        Assert.Equal(before, army.Food);
        var valid = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(army.General));
        var advice = world.KitchenAdvice(valid);
        Assert.Equal((FieldKitchenChoice.Share, 0, 95), (advice.Preferred, advice.Coverage, advice.AfterCoverage));
        world.Advance([Order(world, valid, FieldKitchenChoice.Share)]);
        Assert.Equal(before - Fix64.One, army.Food);
        Assert.True(world.MarketFoodAt(offer.Region).HasRoomToFeedReturnees);
        Assert.Equal(advice.AfterCoverage, world.MarketFoodAt(offer.Region).Coverage);
    }

    [Theory]
    [InlineData("spouse", true)]
    [InlineData("child", true)]
    [InlineData("captive", false)]
    [InlineData("away", false)]
    [InlineData("travelling", false)]
    [InlineData("unrelated", false)]
    public void OnlyFamilyPresentAtTheFerryCanReceiveTheMeal(string role, bool receives)
    {
        var (world, army) = AfterBattle();
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(army.General));
        Character witness = world.CharacterById(offer.Witness)!;
        Character guest = PlaceGuest(world, offer);
        if (role == "child")
            guest.Mother = witness.Id;
        else if (role != "unrelated")
        {
            witness.Spouse = guest.Id;
            guest.Spouse = witness.Id;
        }
        if (role == "captive")
            guest.HeldBy = 1;
        else if (role == "away")
            guest.Region = army.EdgeTo;
        else if (role == "travelling")
        {
            guest.TravelTo = army.EdgeTo;
            guest.ArriveTick = world.Tick + CampaignWorld.TicksPerDay;
        }
        guest.Stress = role == "child" ? 1 : 12;
        int before = guest.Stress;
        var advice = world.KitchenAdvice(offer);
        Assert.Equal(receives ? guest.Id : -1, advice.Relative);
        Assert.Equal(receives ? FieldKitchenChoice.Share : FieldKitchenChoice.Tend, advice.Preferred);

        world.Advance([Order(world, offer, FieldKitchenChoice.Share)]);
        var saved = Reload(world, army.General);
        Assert.Equal(receives ? Math.Max(0, before - 2) : before, saved.CharacterById(guest.Id)!.Stress);
        var meal = new Memory(world.Day, MemoryKind.KitchenRecipient, army.General, offer.Region, witness.Id);
        Assert.Equal(receives, saved.SoulOf(guest.Id)!.Memories.Contains(meal));
    }

    [Fact]
    public void StressBreaksTheTieBetweenTwoRelativesWithoutAddingAnotherGrainDelivery()
    {
        var (world, army) = AfterBattle();
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(army.General));
        Character first = PlaceGuest(world, offer);
        Character second = PlaceGuest(world, offer, skip: first.Id);
        first.Father = second.Father = offer.Witness;
        first.Stress = second.Stress = 10;
        Assert.Equal(Math.Min(first.Id, second.Id), world.KitchenAdvice(offer).Relative);
        second.Stress++;
        Assert.Equal(second.Id, world.KitchenAdvice(offer).Relative);
        var town = world.CityAt(offer.Region)!;
        long before = town.Stock[offer.Commodity];
        world.Advance([Order(world, offer, FieldKitchenChoice.Share)]);
        Assert.Equal(before + (long)offer.Portions * CampaignWorld.SoldierGrain, town.Stock[offer.Commodity]);
        Assert.Equal((10, 9), (first.Stress, second.Stress));
        Assert.DoesNotContain(world.SoulOf(first.Id)!.Memories, m => m.Kind == MemoryKind.KitchenRecipient);
        Assert.Single(world.SoulOf(second.Id)!.Memories, m => m.Kind == MemoryKind.KitchenRecipient);
    }

    [Fact]
    public void LowReservesOutweighFamilyTiesUnlessTheMarketIsInCrisis()
    {
        var (world, army) = AfterBattle();
        army.Food = Fix64.Two;
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(army.General));
        Character guest = PlaceGuest(world, offer);
        guest.Father = offer.Witness;
        Assert.Equal(FieldKitchenChoice.Keep, world.KitchenAdvice(offer).Preferred);
        Array.Clear(world.CityAt(offer.Region)!.Stock);
        var crisis = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(army.General));
        var advice = world.KitchenAdvice(crisis);
        Assert.Equal(FieldKitchenChoice.Share, advice.Preferred);
        Assert.Equal(guest.Id, advice.Relative);
        world.Advance([Order(world, crisis, FieldKitchenChoice.Tend)]);
        Assert.DoesNotContain(world.SoulOf(guest.Id)!.Memories, m => m.Kind == MemoryKind.KitchenRecipient);
    }

    private static Character PlaceGuest(CampaignWorld world, FieldKitchenOffer offer, int skip = -1)
    {
        Character guest = world.People.First(p => p.IsAlive && p.Id != offer.Witness && p.Id != offer.Commander && p.Id != skip
            && p.Post == CharacterPost.Drifter && p.Army < 0 && p.TravelTo < 0 && p.Follows < 0
            && !world.IsOfficer(p) && world.SoulOf(p.Id) is not null);
        guest.Region = offer.Region;
        return guest;
    }

    [Fact]
    public void KeepingRationsClosesTheKitchenEvenAfterReload()
    {
        var (world, army) = AfterBattle();
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(army.General));
        var before = (army.Food, army.Morale, army.Fatigue, world.CityAt(offer.Region)!.Stock[offer.Commodity]);
        world.Advance([Order(world, offer, FieldKitchenChoice.Keep)]);
        CampaignEvent receipt = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.FieldKitchenSettled);
        Assert.Equal((int)FieldKitchenChoice.Keep, receipt.Value);
        CampaignWorld after = Reload(world, army.General);
        Army column = after.ArmyById(army.Id)!;
        Assert.Null(after.FieldKitchenFor(army.General));
        Assert.Equal(before, (column.Food, column.Morale, column.Fatigue, after.CityAt(offer.Region)!.Stock[offer.Commodity]));
        Assert.DoesNotContain(after.SoulOf(offer.Witness)!.Memories,
            m => m.Kind is MemoryKind.WitnessedKitchenVillage or MemoryKind.WitnessedKitchenWounded);
    }

    [Fact]
    public void TheKitchenClosesOneHourAfterBattleIncludingTimeBeforeASave()
    {
        var (world, army) = AfterBattle();
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(army.General));
        int expiry = offer.Opened + CampaignWorld.TicksPerHour;
        while (world.Tick < expiry - 1)
            world.Advance([]);
        CampaignWorld after = Reload(world, army.General);
        var last = Assert.IsType<FieldKitchenOffer>(after.FieldKitchenFor(army.General));
        after.Advance([]);
        Assert.Equal(expiry, after.Tick);
        Assert.Null(after.FieldKitchenFor(army.General));
        after.Advance([Order(after, last, FieldKitchenChoice.Share)]);
        Assert.DoesNotContain(after.Events, e => e.Kind == CampaignEventKind.FieldKitchenSettled);
    }

    [Fact]
    public void StaleAndInvalidOrdersCannotSpendTheColumnRations()
    {
        var (world, army) = AfterBattle();
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(army.General));
        var order = Order(world, offer, FieldKitchenChoice.Share);
        CampaignWorld control = Reload(world, army.General);
        world.Advance([
            order with { PlayerId = army.Faction },
            order with { Sequence = 2, Offer = offer with { Region = -1 } },
            order with { Sequence = 3, Offer = offer with { Wounded = offer.Wounded + 1 } },
            order with { Sequence = 4, Choice = (FieldKitchenChoice)255 },
        ]);
        control.Advance([]);
        Assert.Equal(Hash(control), Hash(world));

        // Enough rations remain to feed everyone, but the player was quoted an outdated reserve.
        control.ArmyById(army.Id)!.Food = army.Food -= Fix64.One;
        world.Advance([order with { Tick = world.Tick, Sequence = 5 }]);
        control.Advance([]);
        Assert.Equal(Hash(control), Hash(world));
        Assert.NotEqual(offer, world.FieldKitchenFor(army.General));
        Assert.NotNull(world.FieldKitchenFor(army.General));
    }

    [Theory]
    [InlineData("shortage")]
    [InlineData("smaller column")]
    [InlineData("captive witness")]
    [InlineData("departed")]
    public void TheKitchenCannotReappearAfterItsPeopleOrProvisionsHaveGone(string reason)
    {
        var (world, army) = AfterBattle();
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(army.General));
        switch (reason)
        {
            case "shortage": army.Food = Fix64.One - Fix64.Epsilon; break;
            case "smaller column": army.Squads.RemoveAt(0); break;
            case "captive witness": world.CharacterById(offer.Witness)!.HeldBy = 1; break;
            case "departed":
                army.Node = army.EdgeTo;
                army.Path.Clear();
                army.State = ArmyState.Idle;
                break;
        }
        Assert.Null(world.FieldKitchenFor(army.General));
        Fix64 before = army.Food;
        world.Advance([Order(world, offer, FieldKitchenChoice.Share)]);
        Assert.Equal(before, army.Food);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.FieldKitchenSettled);
        Assert.Null(Reload(world, army.General).FieldKitchenFor(army.General));
    }

    private static (CampaignWorld World, Army Army) AfterBattle(bool wounded = true)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header(-1, 0)).AtMaenaru());
        int ferry = world.RegionIndexOf(ContentId.Parse("core:region/maenaru"));
        Army mine = world.Armies.Single(a => a.Faction == 0 && a.Node == ferry);
        int hero = mine.General;
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero), Sequence = 0, CharacterId = hero, Needs = true,
        }]);
        PendingBattle battle = Assert.Single(world.PendingBattles);
        int[] Survivors(int id) => world.ArmyById(id)!.Squads.Select(s => wounded && id == mine.Id ? s.Count / 2 : s.Count).ToArray();
        int[] wounds = wounded ? Enumerable.Repeat(3, mine.Squads.Count).ToArray() : [];
        bool first = mine.Id == battle.ArmyA;
        world.ResolveBattle(battle.Id, new BattleOutcome(first ? 1 : 0, Survivors(battle.ArmyA), Survivors(battle.ArmyB))
        {
            Pledge = new PledgeChoice(mine.Id, BattlePledge.Homecoming),
            SevereWoundsA = first ? wounds : [],
            SevereWoundsB = first ? [] : wounds,
        });
        // The campaign steps after applying battle results, so a defeated column is already on the road.
        world.Advance([]);
        return (world, mine);
    }

    private static FieldKitchenCommand Order(CampaignWorld world, FieldKitchenOffer offer, FieldKitchenChoice choice) =>
        new() { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(offer.Commander), Sequence = 1, Offer = offer, Choice = choice };

    private static CampaignSaveHeader Header(int hero, int tick) => new(CampaignSetup.BorderWarScenario.Value,
        "core:culture/hanmoe", "core:culture/cheonwon", 7, -1, hero, Content.Value.Version, "Maenaru", "", "", tick);

    private static CampaignWorld Reload(CampaignWorld world, int hero)
    {
        byte[] bytes = CampaignSaveFile.Write(Header(hero, world.Tick), new CampaignSaveExtras([], []), world);
        CampaignWorld resumed = CampaignSaveFile.Restore(Content.Value, bytes).World;
        Assert.Equal(Hash(world), Hash(resumed));
        return resumed;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
