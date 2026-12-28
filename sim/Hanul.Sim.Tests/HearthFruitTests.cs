using System.Buffers.Binary;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Serialization;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;

namespace Hanul.Sim.Tests;

public sealed class HearthFruitTests
{
    // Both routes start with the unmodified campaign one morning after the first harvest.
    private static readonly Lazy<byte[]> Parted = new(() =>
    {
        var run = HearthWageTests.OnEve();
        run.StepCampaign();
        var wage = Assert.IsType<HearthWage>(run.World.WageFor(run.Hero));
        Assert.Equal((32400, HearthReason.Neighbours, 0), (wage.Tick, wage.Reason, wage.Spent));
        return run.Save();
    });

    private static Session AtOrchard() => PassCommandTests.Load(Parted.Value);
    private static int Fruit(Session run) => run.World.WareIndexOf(ContentId.Parse("core:ware/fruit"));
    private static HearthJourney Home(Session run) => Assert.IsType<HearthJourney>(run.World.HearthFor(run.Hero));
    private static HearthWage Wage(Session run) => Assert.IsType<HearthWage>(run.World.WageFor(run.Hero));
    private static Character Hero(Session run) => run.World.CharacterById(run.Hero)!;
    private static Character Exile(Session run) => run.World.CharacterById(Home(run).Guest)!;

    [Fact]
    public void TheReturnJourneyHasActualFruitAndAWatchBothPeopleRemember()
    {
        var run = AtOrchard();
        var world = run.World;
        var trip = Home(run);
        var estate = world.ManorAt(trip.Home)!;
        Assert.Equal(3, world.FoodStoredOf(estate) - 3 * world.FoodNeedOf(estate));
        Assert.True(estate.Stores[Fruit(run)] >= 3);
        var memory = Assert.Single(world.SoulOf(run.Hero)!.Memories,
            m => m.Kind == MemoryKind.KitchenWatchReceived && m.Value == trip.From);
        Assert.Contains(new Memory(memory.Day, MemoryKind.KitchenWatchKept, run.Hero, memory.Region, trip.From),
            world.SoulOf(memory.Other)!.Memories);
        Assert.Equal(trip.From, world.LocationOf(world.CharacterById(memory.Other)!));
    }

    private static FruitOffer Offer(Session run) => Assert.IsType<FruitOffer>(run.World.FruitOfferFor(run.Hero));
    private static FruitJourney Shipment(Session run) => Assert.IsType<FruitJourney>(run.World.FruitFor(run.Hero));
    private static CarryHearthFruitCommand Carry(Session run) => new()
    {
        Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 8, Offer = Offer(run),
    };

    private static void AdvanceTo(Session run, int tick)
    {
        while (run.World.Tick < tick)
            run.StepCampaign();
        Assert.Equal(tick, run.World.Tick);
    }

    private static void FinishTrip(Session run)
    {
        int limit = Shipment(run).Tick + 2 * CampaignWorld.TicksPerDay + 1;
        while (run.World.Tick < limit && Shipment(run).Stage == FruitStage.Road)
            run.StepCampaign();
        Assert.NotEqual(FruitStage.Road, Shipment(run).Stage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothRoadsCarryARealPurchaseAndOnlyTheHiredCarrierEarnsAFee(bool alone)
    {
        var run = AtOrchard();
        var world = run.World;
        var trip = Home(run);
        var estate = world.ManorAt(trip.Home)!;
        int fruit = Fruit(run);
        var offer = Offer(run);
        Assert.Equal((trip.Battle, run.Hero, trip.Guest, trip.Army, trip.Home, trip.From, world.Tick),
            (offer.Battle, offer.Hero, offer.Guest, offer.Army, offer.Home, offer.To, offer.Tick));
        Assert.Equal(3, offer.Amount);
        Assert.Equal(offer.Amount * world.SellPrice(estate, fruit), offer.Price);
        Assert.True(offer.Fee > 0);
        Assert.Null(world.FruitFor(run.Hero));
        Assert.Null(world.FruitOfferFor(offer.Guest));
        if (alone)
        {
            AdvanceTo(run, offer.Tick + CampaignWorld.FruitOfferHours * CampaignWorld.TicksPerHour - 1);
            Assert.Null(world.FruitFor(run.Hero));
            Assert.Equal(0, Wage(run).Spent);
        }
        int fruitBefore = estate.Stores[fruit];
        int balance = world.PurseOf(estate);
        int net = estate.LastSilver;
        int guest = Exile(run).Silver;
        int hero = Hero(run).Silver;
        int fee = alone ? 0 : offer.Fee;
        if (alone)
            run.StepCampaign();
        else
            run.Step(Carry(run));

        var road = Shipment(run);
        Assert.Equal((FruitStage.Road, alone, offer.Carer, offer.Amount, offer.Price, fee),
            (road.Stage, road.Alone, road.Carer, road.Amount, road.Price, road.Fee));
        Assert.Equal((offer.Home, offer.To), (road.Home, road.To));
        Assert.Null(world.FruitOfferFor(run.Hero));
        Assert.Equal(fruitBefore - offer.Amount, estate.Stores[fruit]);
        Assert.Equal(3 * world.FoodNeedOf(estate), world.FoodStoredOf(estate));
        Assert.Equal(balance + offer.Price, world.PurseOf(estate));
        Assert.Equal(net + offer.Price, estate.LastSilver);
        Assert.Equal(guest - offer.Price - fee, Exile(run).Silver);
        Assert.Equal(offer.Price + fee, Wage(run).Spent);
        Assert.Equal(hero, Hero(run).Silver);
        if (alone)
            Assert.Equal((trip.Home, trip.From), (run.Column.Node, Exile(run).TravelTo));
        else
            Assert.Equal((ArmyState.Marching, trip.From), (run.Column.State, run.Column.EdgeTo));

        AdvanceTo(run, world.Tick + CampaignWorld.TicksPerHour);
        Assert.Equal(road, Shipment(run));
        var carer = world.CharacterById(offer.Carer)!;
        int fromCarer = carer.RelationWith(offer.Guest);
        int fromGuest = Exile(run).RelationWith(offer.Carer);
        var resumed = run.Reload();
        Assert.Equal(road, Shipment(resumed));
        FinishTrip(run);
        FinishTrip(resumed);
        Assert.Equal(run.Hash(), resumed.Hash());
        var delivered = Shipment(run);
        Assert.Equal(FruitStage.Delivered, delivered.Stage);
        Assert.Equal(offer.To, alone ? world.LocationOf(Exile(run)) : run.Column.Node);
        Assert.Equal(hero + fee, Hero(run).Silver);
        Assert.Equal(guest - offer.Price - fee, Exile(run).Silver);
        Assert.Equal(offer.Price + fee, Wage(run).Spent);
        Assert.Null(world.FruitOfferFor(run.Hero));
        Assert.Equal(fromCarer + offer.Amount, carer.RelationWith(offer.Guest));
        Assert.Equal(fromGuest + offer.Amount, Exile(run).RelationWith(offer.Carer));
        WorldInvariants.Check(world, world.Day);
        var finished = run.Reload();
        finished.StepCampaign();
        Assert.Equal(delivered, Shipment(finished));
        Assert.Equal(hero + fee, Hero(finished).Silver);
        Assert.Equal(fromGuest + offer.Amount, Exile(finished).RelationWith(offer.Carer));
    }

    [Theory]
    [InlineData("faction")]
    [InlineData("army")]
    [InlineData("guest")]
    [InlineData("carer")]
    [InlineData("destination")]
    [InlineData("amount")]
    [InlineData("price")]
    [InlineData("fee")]
    [InlineData("stale")]
    public void AnUnquotedDeliveryCannotSpendTheFormerCompanionsPurse(string fault)
    {
        var run = AtOrchard();
        var command = Carry(run);
        var quote = command.Offer;
        var untouched = run.Reload();
        run.Step(fault switch
        {
            "faction" => command with { PlayerId = run.Column.Faction },
            "army" => command with { Offer = quote with { Army = run.Victor.Id } },
            "guest" => command with { Offer = quote with { Guest = run.Hero } },
            "carer" => command with { Offer = quote with { Carer = quote.Guest } },
            "destination" => command with { Offer = quote with { To = quote.Home } },
            "amount" => command with { Offer = quote with { Amount = quote.Amount + 1 } },
            "price" => command with { Offer = quote with { Price = 0 } },
            "fee" => command with { Offer = quote with { Fee = int.MaxValue } },
            _ => command with { Offer = quote with { Tick = quote.Tick - 1 } },
        });
        untouched.Step();
        Assert.Equal(untouched.Hash(), run.Hash());
        Assert.Null(run.World.FruitFor(run.Hero));
        Assert.Equal(0, Wage(run).Spent);
    }

    [Theory]
    [InlineData("hero")]
    [InlineData("carer")]
    [InlineData("day")]
    [InlineData("region")]
    [InlineData("food")]
    [InlineData("savings")]
    public void ARealWatchAndASurplusMustStillExistWhenTheOrderArrives(string change)
    {
        var run = AtOrchard();
        var world = run.World;
        var command = Carry(run);
        var quote = command.Offer;
        var remembered = world.SoulOf(run.Hero)!.Memories;
        var kept = world.SoulOf(quote.Carer)!.Memories;
        int index = kept.FindIndex(m => m.Kind == MemoryKind.KitchenWatchKept && m.Other == run.Hero);
        Assert.True(index >= 0);
        var estate = world.ManorAt(quote.Home)!;
        switch (change)
        {
            case "hero": remembered.RemoveAll(m => m.Kind == MemoryKind.KitchenWatchReceived); break;
            case "carer": kept.RemoveAt(index); break;
            case "day": kept[index] = kept[index] with { Day = kept[index].Day + 1 }; break;
            case "region": kept[index] = kept[index] with { Region = quote.Home }; break;
            case "food": estate.Stores[Fruit(run)] -= quote.Amount; break;
            case "savings": Exile(run).Silver = 0; break;
        }
        Assert.Null(world.FruitOfferFor(run.Hero));
        int fruit = estate.Stores[Fruit(run)];
        int cash = Exile(run).Silver;
        run.Step(command);
        Assert.Null(world.FruitFor(run.Hero));
        Assert.Equal((fruit, cash, 0), (estate.Stores[Fruit(run)], Exile(run).Silver, Wage(run).Spent));
    }

    [Fact]
    public void TurningBackReturnsOnlyTheUndeliveredFeeToItsOwnerOnce()
    {
        var run = AtOrchard();
        var command = Carry(run);
        var quote = command.Offer;
        var estate = run.World.ManorAt(quote.Home)!;
        int fruit = estate.Stores[Fruit(run)];
        int savings = Exile(run).Silver;
        int purse = Hero(run).Silver;
        run.Step(command);
        var baseline = run.Reload();
        run.Step(command with { Tick = run.World.Tick, Sequence = 9, Offer = quote with { Tick = run.World.Tick } });
        baseline.Step();
        Assert.Equal(baseline.Hash(), run.Hash());
        run.Step(new ArmyMoveCommand
        {
            Tick = run.World.Tick, PlayerId = command.PlayerId, Sequence = 10,
            ArmyId = quote.Army, Target = run.World.RegionData(quote.Home).Id,
        });
        FinishTrip(run);
        Assert.Equal(FruitStage.Lost, Shipment(run).Stage);
        Assert.Equal(purse, Hero(run).Silver);
        Assert.Equal(savings - quote.Price, Exile(run).Silver);
        Assert.Equal(quote.Price, Wage(run).Spent);
        Assert.Equal(fruit - quote.Amount, estate.Stores[Fruit(run)]);
        var copy = run.Reload();
        copy.StepCampaign();
        Assert.Equal(Shipment(run), Shipment(copy));
        Assert.Equal(savings - quote.Price, Exile(copy).Silver);
        Assert.Null(copy.World.FruitOfferFor(run.Hero));
    }

    [Fact]
    public void TheLastCarrierOrderAndThePrivateDepartureCannotBothBuyTheSameGift()
    {
        var run = AtOrchard();
        var deadline = Wage(run).Tick + CampaignWorld.FruitOfferHours * CampaignWorld.TicksPerHour;
        AdvanceTo(run, deadline - 1);
        var command = Carry(run);
        var rest = run.Reload();
        run.Step(command);
        rest.StepCampaign();
        Assert.Equal((deadline, false), (Shipment(run).Departed, Shipment(run).Alone));
        Assert.Equal((deadline, true), (Shipment(rest).Departed, Shipment(rest).Alone));
        Assert.Equal(run.World.ManorAt(command.Offer.Home)!.Stores[Fruit(run)],
            rest.World.ManorAt(command.Offer.Home)!.Stores[Fruit(rest)]);
        Assert.Equal(command.Offer.Fee, Exile(rest).Silver - Exile(run).Silver);
        Assert.Equal(-1, Exile(run).TravelTo);
        Assert.Equal(command.Offer.To, Exile(rest).TravelTo);
    }

    [Fact]
    public void ThePrivateTravellerCanStillBuyOneFruitWhenThereIsNoMoneyLeftForAFee()
    {
        var run = AtOrchard();
        var quote = Offer(run);
        int unit = quote.Price / quote.Amount;
        Exile(run).Silver = unit + CampaignWorld.MealPrice;
        Assert.Null(run.World.FruitOfferFor(run.Hero));
        AdvanceTo(run, quote.Tick + CampaignWorld.FruitOfferHours * CampaignWorld.TicksPerHour);
        var road = Shipment(run);
        Assert.Equal((true, 1, unit, 0), (road.Alone, road.Amount, road.Price, road.Fee));
        Assert.Equal(CampaignWorld.MealPrice, Exile(run).Silver);
        Assert.Equal(unit, Wage(run).Spent);
    }

    [Fact]
    public void HalfRationsCannotCreateASurplusForEitherTraveller()
    {
        var run = AtOrchard();
        var quote = Offer(run);
        var estate = run.World.ManorAt(quote.Home)!;
        estate.Ration = Ration.Half;
        estate.Stores[Fruit(run)] -= quote.Amount;
        Assert.True(run.World.FoodStoredOf(estate) > 3 * run.World.FoodNeedOf(estate));
        Assert.Null(run.World.FruitOfferFor(run.Hero));
        AdvanceTo(run, quote.Tick + CampaignWorld.FruitOfferHours * CampaignWorld.TicksPerHour);
        Assert.Null(run.World.FruitFor(run.Hero));
        Assert.Equal(0, Wage(run).Spent);
    }

    [Fact]
    public void IfTheCarerMovesNoOneElseAtTheGateCanClaimTheParcel()
    {
        var run = AtOrchard();
        var command = Carry(run);
        var carer = run.World.CharacterById(command.Offer.Carer)!;
        int guestCash = Exile(run).Silver, heroCash = Hero(run).Silver;
        int relation = carer.RelationWith(Exile(run).Id);
        run.Step(command);
        carer.Region = command.Offer.Home;
        run.StepCampaign();
        Assert.Equal(FruitStage.Lost, Shipment(run).Stage);
        Assert.Equal(guestCash - command.Offer.Price, Exile(run).Silver);
        Assert.Equal(heroCash, Hero(run).Silver);
        Assert.Equal(relation, carer.RelationWith(Exile(run).Id));
    }

    [Theory]
    [InlineData(0, int.MaxValue)] // No wage decision.
    [InlineData(3, 4)] // Too many fruit.
    [InlineData(4, 0)] // Erasing the carrier's fee.
    [InlineData(6, 1)] // Switching a paid consignment to private travel.
    [InlineData(8, 32400)] // Departure predates acceptance.
    public void ACorruptShipmentCannotBecomeAnotherDelivery(int field, int value)
    {
        var run = AtOrchard();
        run.Step(Carry(run));
        var writer = new SimWriter();
        run.World.Save(writer);
        var bytes = writer.ToArray();
        int tag = bytes.AsSpan().LastIndexOf("FRT1"u8);
        Assert.True(tag > 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(tag + (2 + field) * sizeof(int)), value);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(bytes)));
    }
}
