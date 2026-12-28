using System.Buffers.Binary;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;

namespace Hanul.Sim.Tests;

public sealed class HearthJourneyTests
{
    // Recreate the playable fourth slot once. Each test gets its own world and fresh AI.
    private static readonly Lazy<byte[]> Joined = new(() => PassCommandTests.InviteExile(talk: true).Run.Save());
    private static readonly Lazy<byte[]> Gate = new(ReachGate);
    private static readonly Lazy<byte[]> OrchardEve = new(ReachOrchardEve);

    private static Session AtFerry() => PassCommandTests.Load(Joined.Value);
    private static Session AtGate() => PassCommandTests.Load(Gate.Value);
    private static PassCommand Flight(Session run) => Assert.IsType<PassCommand>(run.World.LastPassCommand(run.Hero));
    private static HearthJourney Journey(Session run) => Assert.IsType<HearthJourney>(run.World.HearthFor(run.Hero));

    private static HearthCommand Choose(Session run, HearthChoice choice) => new()
    {
        Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 7,
        Journey = Journey(run), Choice = choice,
    };

    private static void AdvanceTo(Session run, int tick)
    {
        while (run.World.Tick < tick)
            run.StepCampaign();
        Assert.Equal(tick, run.World.Tick);
    }

    private static byte[] ReachGate()
    {
        var run = AtFerry();
        run.Step(Choose(run, HearthChoice.Depart));
        AdvanceTo(run, 9800);
        Assert.Equal(HearthStage.Gate, Journey(run).Stage);
        return run.Save();
    }

    private static byte[] ReachOrchardEve()
    {
        var run = AtGate();
        run.Step(Choose(run, HearthChoice.Levy));
        AdvanceTo(run, 11599);
        run.Step(Choose(run, HearthChoice.Cook));
        AdvanceTo(run, Journey(run).Until);
        var trip = Journey(run);
        Assert.Equal((HearthStage.Lit, 1), (trip.Stage, trip.Returned));
        Assert.Null(run.World.HearthOpening(trip));

        AdvanceTo(run, 14400);
        var orchard = Assert.IsType<ManorBuilding>(run.World.HearthOpening(trip));
        Assert.Equal(run.World.EstateIndexOf(ContentId.Parse("core:estate/orchard")), orchard.Estate);
        Assert.Equal((9, 3), (orchard.Id, orchard.BuildDays));
        int ready = run.World.Tick + orchard.BuildDays * CampaignWorld.TicksPerDay;
        while (run.World.Tick < ready - 1)
        {
            if (run.World.PendingBattles.Count != 0)
                Assert.DoesNotContain(run.World.PendingBattles, b => b.Region == trip.Home);
            run.StepCampaign();
        }
        Assert.Equal((25199, 1), (run.World.Tick, orchard.BuildDays));
        return run.Save();
    }

    [Fact]
    public void TheReturningHouseholderWorksTheNewOrchardOnOpeningDay()
    {
        var run = PassCommandTests.Load(OrchardEve.Value);
        var trip = Journey(run);
        var estate = run.World.ManorAt(trip.Home)!;
        var applicant = Assert.IsType<Commoner>(estate.CommonerById(trip.Household));
        Assert.Same(applicant, run.World.HearthResident(trip));
        // Halving the ration stretches these stores to five days without ending the shortage.
        Assert.Equal(Ration.Half, estate.Ration);
        Assert.Equal(5 * run.World.FoodNeedOf(estate), run.World.FoodStoredOf(estate));
        Assert.Equal((CommonerJob.Idle, -1, 0), (applicant.Job, applicant.Work, applicant.Practice));
        var orchard = Assert.IsType<ManorBuilding>(run.World.HearthOpening(trip));
        var replay = run.Reload();
        run.StepCampaign();
        replay.StepCampaign();
        Assert.Equal(run.Hash(), replay.Hash());
        Assert.True(orchard.Standing);
        Assert.True(orchard.Progress > 0);
        Assert.Same(applicant, Assert.Single(estate.People, c => c.Work == orchard.Id));
        Assert.Same(applicant, run.World.HearthResident(trip));
        Assert.Equal((CommonerJob.Worker, 1), (applicant.Job, applicant.Practice));
        Assert.Null(run.World.HearthOpening(trip));
        var after = run.Reload().World.ManorAt(trip.Home)!.CommonerById(trip.Household)!;
        Assert.Equal((orchard.Id, 1), (after.Work, after.Practice));
    }

    [Theory]
    [InlineData("full")]
    [InlineData("manual")]
    [InlineData("moved-away")]
    [InlineData("cancelled")]
    public void AnOpeningIsRecheckedBeforeTheFirstShift(string change)
    {
        var run = PassCommandTests.Load(OrchardEve.Value);
        var trip = Journey(run);
        var estate = run.World.ManorAt(trip.Home)!;
        var applicant = estate.CommonerById(trip.Household)!;
        var orchard = Assert.IsType<ManorBuilding>(run.World.HearthOpening(trip));
        switch (change)
        {
            case "full":
                estate.Ration = Ration.Normal;
                int bread = run.World.WareIndexOf(ContentId.Parse("core:ware/bread"));
                estate.Stores[bread] += 5 * run.World.FoodNeedOf(estate) - run.World.FoodStoredOf(estate);
                break;
            case "manual": estate.Steward = false; break;
            case "moved-away": estate.People.Remove(applicant); break;
            case "cancelled": estate.Buildings.Remove(orchard); break;
        }
        Assert.Null(run.World.HearthOpening(trip));
        Assert.Equal(change == "moved-away", run.World.HearthResident(trip) is null);
        run.StepCampaign();
        Assert.Equal((CommonerJob.Idle, -1, 0), (applicant.Job, applicant.Work, applicant.Practice));
        Assert.Equal(0, orchard.Progress);
        Assert.Equal(change == "moved-away", estate.CommonerById(trip.Household) is null);
        if (change == "full")
            Assert.NotEqual(applicant.Id, Assert.Single(estate.People, c => c.Work == orchard.Id).Id);
    }

    [Fact]
    public void TheJoinedHouseholderKeepsHerOriginAndWageAcrossALoad()
    {
        var run = AtFerry();
        var world = run.World;
        var flight = Flight(run);
        var guest = Assert.IsType<Character>(world.CharacterById(flight.Exile));
        var hero = Assert.IsType<Character>(world.CharacterById(run.Hero));
        Assert.Equal((6128, 15, 2), (world.Tick, hero.Silver, world.WageOf(hero, guest)));
        Assert.Equal((CharacterPost.Companion, hero.Id, flight.Shelter),
            (guest.Post, guest.Follows, world.LocationOf(guest)));
        Assert.Equal(flight.Shelter, run.Column.Node);
        Assert.NotEqual(run.Column.Faction, world.Regions[flight.Region].Owner);
        var estate = Assert.IsType<Manor>(world.ManorAt(flight.Region));
        Assert.Equal(9, estate.People.Count);
        Assert.Null(estate.CommonerById(9));
        var offer = Journey(run);
        Assert.Equal(HearthStage.Offered, offer.Stage);
        Assert.Equal((flight.Battle, hero.Id, guest.Id, run.Column.Id, flight.Region, flight.Shelter),
            (offer.Battle, offer.Hero, offer.Guest, offer.Army, offer.Home, offer.From));
        Assert.Equal(-1, Snapshot(run).AsSpan().LastIndexOf("HRT1"u8)); // A proposal alone keeps the previous save shape.
        Assert.Equal(Joined.Value, run.Save());
        Assert.Equal(flight, Flight(run.Reload()));
    }

    [Fact]
    public void MarchingBackCrossesTheSameRoadAndPaysTheCompanionAtDaybreak()
    {
        var run = AtFerry();
        var offer = Journey(run);
        run.Step(Choose(run, HearthChoice.Depart));
        Assert.Equal(HearthStage.Road, Journey(run).Stage);
        Assert.Equal((ArmyState.Marching, offer.From, offer.Home),
            (run.Column.State, run.Column.EdgeFrom, run.Column.EdgeTo));
        var restored = run.Reload();
        AdvanceTo(restored, 7200);
        Assert.Equal(13, restored.World.CharacterById(restored.Hero)!.Silver);
        Assert.Equal(40, restored.World.CharacterById(offer.Guest)!.Silver);
        AdvanceTo(restored, 9799);
        Assert.Equal(HearthStage.Road, Journey(restored).Stage);
        restored.StepCampaign();
        var uninterrupted = AtGate();
        Assert.Equal(uninterrupted.Hash(), restored.Hash());
        Assert.Equal(offer.Home, restored.Column.Node);
        Assert.Equal(offer.Home, restored.World.LocationOf(restored.World.CharacterById(offer.Guest)!));
        Assert.NotEqual(restored.Column.Faction, restored.World.Regions[offer.Home].Owner);
    }

    [Theory]
    [InlineData(HearthChoice.Guard, true)]
    [InlineData(HearthChoice.Levy, false)]
    public void TheGateOrderChangesWhichHouseholdsReturnToSupper(HearthChoice choice, bool protect)
    {
        var run = AtGate();
        var home = Journey(run).Home;
        var last = Assert.IsType<Commoner>(run.World.ManorAt(home)!.CommonerById(8));
        var beforeOrder = run.Column.Food;
        run.Step(Choose(run, choice));
        Assert.Equal(protect ? HearthStage.Guarding : HearthStage.Levy, Journey(run).Stage);
        Assert.Equal(protect ? beforeOrder - Fix64.One : beforeOrder, run.Column.Food);

        AdvanceTo(run, 11598);
        int treasury = run.World.Factions[run.Column.Faction].Silver;
        long coffer = run.World.CityAt(home)!.Coffer;
        var replay = run.Reload();
        run.StepCampaign();
        replay.StepCampaign();
        Assert.Equal(run.Hash(), replay.Hash());
        Assert.Equal(run.Column.Faction, run.World.Regions[home].Owner);
        Assert.Single(run.World.Events, e => e.Kind == CampaignEventKind.RegionCaptured && e.Region == home);
        Assert.Equal(!protect, run.World.Events.Any(e => e.Kind == CampaignEventKind.ManorSacked && e.Region == home));
        Assert.Equal(!protect, run.World.Events.Any(e => e.Kind == CampaignEventKind.CitySacked && e.Region == home));
        var result = Journey(run);
        Assert.Equal((HearthStage.Home, protect, 9, protect ? 9 : 7, protect ? 0 : 2),
            (result.Stage, result.Protected, result.Before, result.After, result.Lost));
        long loot = protect ? 0 : coffer * CampaignWorld.SackCofferPercent / 100;
        Assert.Equal(coffer - loot, run.World.CityAt(home)!.Coffer);
        Assert.Equal(treasury + (int)(loot / 100), run.World.Factions[run.Column.Faction].Silver);
        var estate = run.World.ManorAt(home)!;
        Assert.Equal(result.After, estate.People.Count);
        Assert.Equal(protect, estate.CommonerById(last.Id) != null);
        Assert.Equal(protect ? -1 : last.Id, result.Invited);
        Assert.Equal(protect ? null : last.GivenName, run.World.HearthNeighbour(result, family: false));

        var beforeSupper = run.Column.Food;
        var cook = Choose(run, HearthChoice.Cook);
        run.Step(cook);
        Assert.Equal(beforeSupper - Fix64.One, run.Column.Food);
        var supper = Journey(run);
        Assert.Equal(HearthStage.Supper, supper.Stage);
        Assert.Equal(2 * CampaignWorld.TicksPerHour, supper.Until - cook.Tick);
        replay = run.Reload();
        run.Step(cook with { Tick = run.World.Tick, Sequence = 8 });
        replay.Step();
        Assert.Equal(run.Hash(), replay.Hash());
        AdvanceTo(run, supper.Until - 1);
        Assert.Equal(HearthStage.Supper, Journey(run).Stage);
        Assert.Equal(result.After, estate.People.Count);
        int stored = run.World.FoodStoredOf(estate);
        int need = run.World.FoodNeedOf(estate);
        int bread = run.World.WareIndexOf(ContentId.Parse("core:ware/bread"));
        int cakes = estate.Stores[bread];
        AdvanceTo(replay, supper.Until);
        run.StepCampaign();
        Assert.Equal(run.Hash(), replay.Hash());
        var lit = Journey(run);
        Assert.Equal((HearthStage.Lit, protect ? 0 : 1), (lit.Stage, lit.Returned));
        Assert.Equal(protect ? 2 : 1, lit.Food);
        Assert.Equal(need, lit.Stored);
        Assert.Equal(cakes + lit.Stored, estate.Stores[bread]);
        Assert.Equal(stored + lit.Stored, run.World.FoodStoredOf(estate));
        Assert.Equal(result.After + lit.Returned, estate.People.Count);
        var found = Assert.Single(estate.People, c => c.FamilyName == last.FamilyName && c.GivenName == last.GivenName);
        Assert.Equal((last.BirthDay, last.Sex), (found.BirthDay, found.Sex));
        Assert.Equal((last.Brawn, last.Craft, last.Wits, last.Gifted, last.Practice),
            (found.Brawn, found.Craft, found.Wits, found.Gifted, found.Practice));
        Assert.Equal(protect, found.Id == last.Id);
        Assert.Equal(protect ? -1 : found.Id, lit.Household);
        Assert.Null(estate.CommonerById(9)); // The companion cannot also be a resident.
        Assert.Equal(lit, Journey(run.Reload()));
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("substituted")]
    [InlineData("wrong-stage")]
    [InlineData("unknown")]
    public void AnInvalidRequestCannotRedirectTheArmyOrConsumeFood(string fault)
    {
        var run = AtFerry();
        var baseline = run.Reload();
        var cmd = Choose(run, HearthChoice.Depart);
        run.Step(fault switch
        {
            "foreign" => cmd with { PlayerId = run.Column.Faction },
            "substituted" => cmd with { Journey = cmd.Journey with { Guest = run.Hero } },
            "wrong-stage" => cmd with { Choice = HearthChoice.Guard },
            _ => cmd with { Choice = (HearthChoice)255 },
        });
        baseline.Step();
        Assert.Equal(baseline.Hash(), run.Hash());
        Assert.Equal(HearthStage.Offered, Journey(run).Stage);
    }

    [Fact]
    public void LeavingBeforeSupperFinishesNeitherStocksTheGranaryNorReturnsTheNeighbour()
    {
        var run = AtGate();
        run.Step(Choose(run, HearthChoice.Levy));
        AdvanceTo(run, 11599);
        run.Step(Choose(run, HearthChoice.Cook));
        var supper = Journey(run);
        Assert.Equal(HearthStage.Supper, supper.Stage);
        AdvanceTo(run, supper.Until - 1);
        var estate = run.World.ManorAt(supper.Home)!;
        int food = run.World.FoodStoredOf(estate);
        run.Step(new ArmyMoveCommand
        {
            Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 9,
            ArmyId = run.Column.Id, Target = run.World.RegionData(supper.From).Id,
        });
        Assert.Equal(ArmyState.Marching, run.Column.State);
        Assert.Equal(food, run.World.FoodStoredOf(estate));
        Assert.Equal(supper.After, estate.People.Count);
        var broken = Journey(run.Reload());
        Assert.Equal((HearthStage.Broken, 0, 0, 0), (broken.Stage, broken.Stored, broken.Returned, broken.Until));
    }

    [Fact]
    public void AColumnWithLessThanADaysFoodCannotBuyProtection()
    {
        var run = AtGate();
        run.Column.Food = Fix64.Half;
        var baseline = run.Reload();
        Assert.False(run.World.MayVisitHearth(Journey(run), HearthChoice.Guard));
        Assert.True(run.World.MayVisitHearth(Journey(run), HearthChoice.Levy));
        run.Step(Choose(run, HearthChoice.Guard));
        baseline.Step();
        Assert.Equal(baseline.Hash(), run.Hash());
    }

    [Fact]
    public void BreakingThePromiseOnTheCaptureTickDoesNotSpareTheManor()
    {
        var run = AtGate();
        var guard = Choose(run, HearthChoice.Guard);
        run.Step(guard);
        Assert.Equal(HearthStage.Guarding, Journey(run).Stage);
        AdvanceTo(run, 11598);
        run.Step(new DismissCompanionCommand
        {
            Tick = run.World.Tick, PlayerId = guard.PlayerId, CharacterId = guard.Journey.Guest, Sequence = 8,
        });
        Assert.Equal(run.Column.Faction, run.World.Regions[guard.Journey.Home].Owner);
        Assert.Contains(run.World.Events, e => e.Kind == CampaignEventKind.ManorSacked && e.Region == guard.Journey.Home);
        Assert.Equal(HearthStage.Broken, Journey(run.Reload()).Stage);
    }

    [Fact]
    public void ReleasingTheCompanionBreaksThePromiseAndInvalidatesTheGateOrder()
    {
        var run = AtGate();
        var guard = Choose(run, HearthChoice.Guard);
        run.Step(new DismissCompanionCommand
        {
            Tick = run.World.Tick, PlayerId = guard.PlayerId, CharacterId = guard.Journey.Guest, Sequence = 7,
        });
        Assert.Equal(HearthStage.Broken, Journey(run).Stage);
        var replay = run.Reload();
        run.Step(guard with { Tick = run.World.Tick, Sequence = 8 });
        replay.Step();
        Assert.Equal(run.Hash(), replay.Hash());
    }

    [Theory]
    [InlineData(2, 0)] // Guest
    [InlineData(4, 0)] // Home
    [InlineData(13, 1)] // A gate order cannot pre-emptively lose families.
    [InlineData(6, int.MaxValue)] // Unknown stage
    [InlineData(6, (int)HearthStage.Guarding)] // No food was paid.
    public void TheJourneyRejectsContradictoryStoredFields(int field, int value)
    {
        var run = AtGate();
        var gate = Journey(run);
        var corrupt = Snapshot(run);
        int offset = Payload(corrupt, "HRT1"u8);
        int invalid = field switch { 2 => gate.Hero, 4 => gate.From, _ => value };
        BinaryPrimitives.WriteInt32LittleEndian(corrupt.AsSpan(offset + field * sizeof(int)), invalid);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(corrupt)));
    }

    [Fact]
    public void TheFlightCannotNameTheCommanderAsTheDisplacedHouseholder()
    {
        var run = AtFerry();
        var corrupt = Snapshot(run);
        int offset = Payload(corrupt, "PSX1"u8);
        BinaryPrimitives.WriteInt32LittleEndian(corrupt.AsSpan(offset + sizeof(int)), run.Hero);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(corrupt)));
    }

    private static byte[] Snapshot(Session run)
    {
        var writer = new SimWriter();
        run.World.Save(writer);
        return writer.ToArray();
    }

    private static int Payload(byte[] snapshot, ReadOnlySpan<byte> tag)
    {
        int section = snapshot.AsSpan().LastIndexOf(tag);
        Assert.True(section > 0);
        return section + tag.Length + sizeof(int); // Tag and payload length.
    }
}
