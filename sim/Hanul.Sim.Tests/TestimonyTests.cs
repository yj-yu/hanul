using System.Buffers.Binary;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;
using static Hanul.Sim.Tests.SpouseVisitTests;

namespace Hanul.Sim.Tests;

public sealed class TestimonyTests
{
    // Play the winter defence once. Every test restores its own campaign.
    private static readonly Lazy<byte[]> Kitchen = new(ReachKitchen);
    private static readonly Lazy<byte[]> Porridge = new(() => ReachPeace(FieldKitchenChoice.Tend));
    private static readonly Lazy<byte[]> Market = new(() => ReachPeace(FieldKitchenChoice.Share));
    private static readonly Lazy<byte[]> Reserve = new(() => ReachPeace(FieldKitchenChoice.Keep));

    private static HearthLetter Letter(Session run) => Assert.IsType<HearthLetter>(run.World.LetterFor(run.Hero));
    private static Character Person(Session run, int id) => run.World.CharacterById(id)!;
    private static int Player(Session run) => CampaignWorld.HeroPlayerId(run.Hero);

    private static ArmyMoveCommand March(Session run, int target) => new()
    {
        Tick = run.World.Tick, PlayerId = Player(run), Sequence = 13,
        ArmyId = run.Column.Id, Target = run.World.RegionData(target).Id,
    };

    private static byte[] ReachKitchen()
    {
        // Start from Watch 8, forty ticks before contact. The newer court AI need not replay
        // the same winter offensive months after the crossing covered by SpouseVisitTests.
        var run = PassCommandTests.Load(OfflineCheonchuFixture.Import("Maenaru-514160"));
        var world = run.World;
        Assert.Equal(514160, world.Tick);
        var visit = Assert.IsType<SpouseVisit>(world.SpouseVisitFor(run.Hero));
        Assert.Equal((VisitStage.Home, 1, true, Letter(run).Guest), (visit.Stage, visit.Round, visit.Broken, visit.Cover));
        AdvanceTo(run, 514200);
        var battle = Assert.Single(world.PendingBattles);
        var pledge = new PledgeChoice(run.Column.Id, BattlePledge.Homecoming);
        var terms = Assert.IsType<PledgeOffer>(world.PledgeFor(battle, pledge));
        Assert.Equal((visit.From, 72, 95), (battle.Region, terms.Required, terms.Deployed));
        run.Step(CampaignBattles.FightHeadless(world, battle, 12000, -1, battle.Id, pledge: pledge));
        var kitchen = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(run.Hero));
        Assert.Equal((terms.Witness, 5, 16), (kitchen.Witness, kitchen.Wounded, kitchen.Portions));
        return run.Save();
    }

    private static byte[] ReachPeace(FieldKitchenChoice meal)
    {
        var run = PassCommandTests.Load(Kitchen.Value);
        run.Serve(meal);
        AdvanceTo(run, 529199);
        Assert.Null(run.World.TestimonyFor(run.Hero));
        return run.Save();
    }

    private static Session Eve(FieldKitchenChoice meal = FieldKitchenChoice.Tend) =>
        PassCommandTests.Load(meal switch
        {
            FieldKitchenChoice.Tend => Porridge.Value,
            FieldKitchenChoice.Share => Market.Value,
            _ => Reserve.Value,
        });

    private static Testimony Report(Session run) => Assert.IsType<Testimony>(run.World.TestimonyFor(run.Hero));

    private static Session Listen()
    {
        var run = Eve();
        run.Step();
        Assert.Equal(TestimonyStage.Heard, Report(run).Stage);
        return run;
    }

    private static AnswerTestimonyCommand Answer(Session run, TestimonyChoice choice) => new()
    {
        Tick = run.World.Tick, PlayerId = Player(run), Sequence = 14, Report = Report(run), Choice = choice,
    };

    [Theory]
    [InlineData(FieldKitchenChoice.Tend, 5, 3)]
    [InlineData(FieldKitchenChoice.Share, 16, 2)]
    [InlineData(FieldKitchenChoice.Keep, 0, 1)]
    public void PeaceRequiresAnActualMeetingAndOnlyTheListenerPays(FieldKitchenChoice meal, int portions, int paid)
    {
        var run = Eve(meal);
        var world = run.World;
        var letter = Letter(run);
        var cash = new[] { letter.Carer, letter.Guest }.ToDictionary(id => id, id => Person(run, id).Silver);
        run.Step();
        var report = Report(run);
        Assert.Equal((run.Hero, letter.From, letter.Origin), (report.Hero, report.Town, report.Region));
        Assert.Equal((meal, portions), (report.Meal, report.Portions));
        Assert.Equal((TestimonyStage.Heard, world.Tick, world.Tick + CampaignWorld.TicksPerDay),
            (report.Stage, report.Opened, report.Due));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OfficerLeft &&
            e.CharacterA == report.Witness && e.CharacterB == run.Hero && e.Value == (int)OfficerParting.Peace);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SoulsMet && e.Region == report.Town &&
            (e.CharacterA == report.Witness && e.CharacterB == report.Listener ||
             e.CharacterA == report.Listener && e.CharacterB == report.Witness));
        Assert.Equal(meal == FieldKitchenChoice.Tend ? letter.Carer : letter.Guest, report.Listener);
        Assert.Equal((paid, CampaignWorld.ReliefPlaces - paid), (report.Silver, report.Hands));
        foreach (var (id, before) in cash)
            Assert.Equal(before - (id == report.Listener ? report.Silver : 0), Person(run, id).Silver);
        Assert.Equal(report, Report(run.Reload()));
        Assert.Null(world.TestimonyFor(report.Listener));
    }

    [Theory]
    [InlineData("still serving")]
    [InlineData("no meeting")]
    [InlineData("no oath")]
    [InlineData("different witness")]
    [InlineData("newer promise")]
    public void NeitherAConvenientAddressNorAnUnrelatedRumourIsEvidence(string missing)
    {
        var run = Eve();
        var world = run.World;
        var letter = Letter(run);
        var leader = world.SoulOf(run.Hero)!;
        var broken = leader.Memories.Last(m => m.Kind == MemoryKind.BattlePledgeBroken);
        var witness = world.SoulOf(broken.Other)!;
        switch (missing)
        {
            case "still serving":
                witness.OfficerSince = world.Day;
                break;
            case "no meeting":
                // Both confidants spoke to the witness too recently for another daily encounter.
                foreach (int id in new[] { letter.Carer, letter.Guest })
                {
                    witness.Remember(new Memory(world.Day, MemoryKind.Met, id, letter.From, 1));
                    world.SoulOf(id)!.Remember(new Memory(world.Day, MemoryKind.Met, broken.Other, letter.From, 1));
                }
                break;
            case "no oath":
                Person(run, letter.Carer).Sworn.Remove(letter.Guest);
                Person(run, letter.Guest).Sworn.Remove(letter.Carer);
                break;
            case "different witness":
                leader.Remember(broken with { Day = world.Day, Other = letter.Carer });
                break;
            default:
                witness.Remember(new Memory(world.Day, MemoryKind.WitnessedBattlePledgeKept,
                    run.Hero, broken.Region, broken.Value));
                break;
        }
        run.Step();
        Assert.Null(world.TestimonyFor(run.Hero));
    }

    [Theory]
    [InlineData("another player")]
    [InlineData("another listener")]
    [InlineData("another day")]
    [InlineData("free labour")]
    [InlineData("unknown answer")]
    [InlineData("no supplies")]
    public void ASignatureCannotSpendTheArmyStoresAgainstAnInvalidOffer(string change)
    {
        var run = Listen();
        var command = Answer(run, TestimonyChoice.Supply);
        var report = command.Report;
        if (change == "no supplies")
        {
            run.Column.Food = Fix64.FromFraction(1, 2);
            Assert.False(run.World.CanAnswerTestimony(report, command.Choice));
        }
        command = change switch
        {
            "another player" => command with { PlayerId = CampaignWorld.HeroPlayerId(report.Listener) },
            "another listener" => command with { Report = report with { Listener = report.Witness } },
            "another day" => command with { Report = report with { Opened = report.Opened - CampaignWorld.TicksPerDay } },
            "free labour" => command with { Report = report with { Silver = report.Silver + 1 } },
            "unknown answer" => command with { Choice = (TestimonyChoice)99 },
            _ => command,
        };
        var control = run.Reload();
        run.Step(command);
        control.Step();
        Assert.Equal(control.Hash(), run.Hash());
        Assert.Equal(report, Report(run));
    }

    [Fact]
    public void TwoSignaturesSpendOneDayOfRationsOnlyOnceAndThePledgeRemainsBroken()
    {
        var run = Listen();
        var control = run.Reload();
        var report = Report(run);
        var offer = Answer(run, TestimonyChoice.Supply);
        var repeated = offer with { Sequence = offer.Sequence + 1 };
        var stock = run.World.CityAt(report.Town)!.Stock.Sum();
        var food = run.Column.Food;
        run.World.Advance([offer, repeated]);
        control.World.Advance([offer]);
        var supplied = Report(run);
        Assert.Equal((TestimonyStage.Supplied, 0, run.Column.Strength),
            (supplied.Stage, supplied.Hands, supplied.Grain));
        Assert.Equal(food - Fix64.One, run.Column.Food);
        Assert.Equal(stock + (long)run.Column.Strength * CampaignWorld.SoldierGrain,
            run.World.CityAt(report.Town)!.Stock.Sum());
        Assert.False(run.World.CanAnswerTestimony(report, TestimonyChoice.Leave));
        Assert.Equal(control.Hash(), run.Hash());
        Assert.Equal(supplied, Report(run.Reload()));
        Assert.Equal(MemoryKind.WitnessedBattlePledgeBroken,
            run.World.RememberedPledge(supplied.Witness, run.Hero)?.Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLastTickOfDutyDeterminesWhetherTheTownStillNeedsRecruits(bool stayed)
    {
        var run = Listen();
        var request = Report(run);
        int due = run.World.Tick + 3 * CampaignWorld.TicksPerHour;
        run.Step(Answer(run, TestimonyChoice.Serve));
        Assert.Equal((TestimonyStage.Serving, due), (Report(run).Stage, Report(run).Due));
        AdvanceTo(run, due - 1);
        run = run.Reload();
        if (stayed)
            run.Step();
        var town = run.Column.Node;
        int target = Enumerable.Range(0, run.World.RegionCount)
            .First(r => r != town && run.World.FindPath(run.Column, town, r) is { Count: 1 });
        run.Step(March(run, target));
        Assert.Equal(ArmyState.Marching, run.Column.State);
        Assert.Equal(stayed ? TestimonyStage.Kept : TestimonyStage.Broken, Report(run).Stage);
        Assert.Equal(stayed ? 0 : request.Hands, Report(run).Hands);
        Assert.Equal(Report(run), Report(run.Reload()));
    }

    [Fact]
    public void DutyMayEndExactlyAtMusterButCannotBeginOneTickLater()
    {
        var run = Listen();
        int muster = Report(run).Muster;
        AdvanceTo(run, muster - CampaignWorld.ReliefHours * CampaignWorld.TicksPerHour);
        var late = run.Reload();
        late.Step();
        Assert.False(late.World.CanAnswerTestimony(Report(late), TestimonyChoice.Serve));
        late.Step(Answer(late, TestimonyChoice.Serve));
        Assert.Equal(TestimonyStage.Heard, Report(late).Stage);
        run.Step(Answer(run, TestimonyChoice.Serve));
        AdvanceTo(run, muster - 1);
        var resume = run.Reload();
        Assert.Equal(TestimonyStage.Serving, Report(run).Stage);
        run.Step();
        resume.Step();
        var result = Report(run);
        Assert.Equal((TestimonyStage.Mustered, TestimonyStage.Kept, 0),
            (result.Stage, result.Verdict, result.Diverted));
        Assert.Equal(run.Save(), resume.Save());
        run.Reload();
    }

    [Theory]
    [InlineData(FieldKitchenChoice.Tend, false)]
    [InlineData(FieldKitchenChoice.Share, true)]
    [InlineData(FieldKitchenChoice.Keep, true)]
    public void TownHandsMissOneActualReinforcementThenRejoinThePool(FieldKitchenChoice meal, bool leave)
    {
        var local = Eve(meal);
        local.Step();
        var served = local.Reload();
        var report = Report(local);
        int due = report.Muster;
        if (leave)
            local.Step(Answer(local, TestimonyChoice.Leave));
        served.Step(Answer(served, TestimonyChoice.Serve));
        AdvanceTo(served, due);
        AdvanceTo(local, due - 1);
        local = local.Reload();
        local.Step();
        var muster = Report(local);
        Assert.Equal((TestimonyStage.Mustered, TestimonyStage.Local, report.Hands),
            (muster.Stage, muster.Verdict, muster.Diverted));
        Assert.Equal((TestimonyStage.Kept, 0), (Report(served).Verdict, Report(served).Diverted));
        Assert.Equal(served.Column.Strength - report.Hands, local.Column.Strength);
        var resumed = local.Reload();
        foreach (var run in new[] { local, resumed, served })
        {
            AdvanceTo(run, muster.Due);
            Assert.Equal(TestimonyStage.Closed, Report(run).Stage);
            WorldInvariants.Check(run.World, run.World.Day);
        }
        Assert.Equal(served.Column.Strength, local.Column.Strength);
        Assert.Equal(local.Save(), resumed.Save());
        Assert.Equal(Report(local), Report(local.Reload()));
    }

    [Fact]
    public void LeavingFourHandsInTheWardDoesNotHandTheCapitalToAPeacetimeContractor()
    {
        var run = Eve(FieldKitchenChoice.Keep);
        run.Step();
        AdvanceTo(run, Report(run).Muster);
        var duty = Report(run);
        Assert.Equal((TestimonyStage.Mustered, 4, 69), (duty.Stage, duty.Diverted, run.Column.Strength));

        // Only a hired company will remain at the gate. It has the numbers to take a town,
        // but its employer and the garrison's court have already made peace.
        var company = Assert.Single(run.World.Armies, a => a.IsAlive && a.Node == duty.Town &&
            a.Employer >= 0 && a.Employer != duty.Faction && a.Strength >= CampaignWorld.MinCaptureStrength);
        Assert.False(run.World.Hostile(run.Column, company));
        int deadline = duty.Muster + run.World.CaptureTicksRequired(duty.Town);
        run.Step(March(run, duty.Region));
        Assert.Equal(ArmyState.Marching, run.Column.State);
        AdvanceTo(run, deadline - 1);
        run = run.Reload();
        run.Step();
        var town = run.World.Regions[duty.Town];
        Assert.Equal((duty.Faction, -1, 0), (town.Owner, town.CapturingFaction, town.CaptureTicks));
        Assert.DoesNotContain(run.World.Events, e => e.Kind == CampaignEventKind.RegionCaptured && e.Region == duty.Town);
        Assert.Equal(duty, Report(run));
    }

    private static byte[] Snapshot(Session run)
    {
        var writer = new SimWriter();
        run.World.Save(writer);
        return writer.ToArray();
    }

    [Fact]
    public void AnOlderCampaignHasNoTestimonyTailAndClearsAnyPendingOfferOnRestore()
    {
        var run = Eve();
        var before = Snapshot(run);
        var hash = run.Hash();
        Assert.Equal(-1, before.AsSpan().LastIndexOf("TST1"u8));
        run.Step();
        var heard = Report(run);
        run.World.Load(new SimReader(before));
        Assert.Null(run.World.TestimonyFor(run.Hero));
        Assert.Equal(before, Snapshot(run));
        Assert.Equal(hash, run.Hash());
        run.Step();
        Assert.Equal(heard, Report(run));
    }

    [Theory]
    [InlineData(0, -1)]  // Commander
    [InlineData(1, -1)]  // Witness
    [InlineData(2, -1)]  // Listener
    [InlineData(3, -1)]  // Town
    [InlineData(4, -1)]  // Battlefield
    [InlineData(5, -1)]  // Court
    [InlineData(6, int.MaxValue)] // Future pledge
    [InlineData(7, 99)]  // Meal
    [InlineData(7, 257)] // Int32 must not wrap to a valid byte enum
    [InlineData(8, -1)]  // Portions
    [InlineData(9, 5)]   // Impossible personal contribution
    [InlineData(10, int.MaxValue)] // Future opening
    [InlineData(11, -1)] // Decision before the hearing
    [InlineData(12, 99)] // Unknown stage
    [InlineData(13, 1)]  // Early return to the levy
    [InlineData(14, 1)]  // Supplies before consent
    [InlineData(15, 99)] // Unknown verdict
    public void CorruptReceiptsCannotCreateRecruitsOrPromiseSupport(int field, int value)
    {
        var run = Listen();
        var bytes = Snapshot(run);
        int tag = bytes.AsSpan().LastIndexOf("TST1"u8);
        Assert.True(tag > 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(tag + (field + 2) * sizeof(int)), value);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(bytes)));
    }
}
