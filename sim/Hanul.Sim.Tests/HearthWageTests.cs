using System.Buffers.Binary;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Serialization;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;

namespace Hanul.Sim.Tests;

public sealed class HearthWageTests
{
    // The two columns depart from the same game. Share only bytes, never a live world or its AI.
    private static readonly Lazy<byte[]> Gate = new(ReachGate);
    private static readonly Lazy<byte[]> FirstHarvest = new(() => ReachMorning(HearthChoice.Levy));
    private static readonly Lazy<byte[]> GuardEve = new(() => ReachPayEve(HearthChoice.Guard));
    private static readonly Lazy<byte[]> LevyEve = new(() => ReachPayEve(HearthChoice.Levy));

    internal static Session OnEve(bool guarded = false) => PassCommandTests.Load(guarded ? GuardEve.Value : LevyEve.Value);
    private static HearthJourney Journey(Session run) => Assert.IsType<HearthJourney>(run.World.HearthFor(run.Hero));
    private static Character Hero(Session run) => run.World.CharacterById(run.Hero)!;
    private static Character Guest(Session run) => run.World.CharacterById(Journey(run).Guest)!;

    private static void AdvanceTo(Session run, int tick)
    {
        while (run.World.Tick < tick)
            run.StepCampaign();
        Assert.Equal(tick, run.World.Tick);
    }

    private static void Choose(Session run, HearthChoice choice) => run.Step(new HearthCommand
    {
        Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 7,
        Journey = Journey(run), Choice = choice,
    });

    private static byte[] ReachGate()
    {
        var run = PassCommandTests.InviteExile(talk: true).Run;
        Choose(run, HearthChoice.Depart);
        AdvanceTo(run, 9800);
        Assert.Equal(HearthStage.Gate, Journey(run).Stage);
        return run.Save();
    }

    private static byte[] ReachMorning(HearthChoice choice)
    {
        var run = PassCommandTests.Load(Gate.Value);
        Choose(run, choice);
        AdvanceTo(run, 11599);
        Choose(run, HearthChoice.Cook);
        AdvanceTo(run, 28800);
        return run.Save();
    }

    private static byte[] ReachPayEve(HearthChoice choice)
    {
        var run = PassCommandTests.Load(choice == HearthChoice.Levy ? FirstHarvest.Value : ReachMorning(choice));
        AdvanceTo(run, 32399);
        var trip = Journey(run);
        Assert.Equal((HearthStage.Lit, choice == HearthChoice.Guard), (trip.Stage, trip.Protected));
        Assert.Equal((1, 49, 57, 20), (Hero(run).Silver, Guest(run).Silver, Guest(run).Loyalty, Guest(run).RelationWith(run.Hero)));
        Assert.Equal(new CompanionWageBudget(2, false), run.World.CompanyWageBudgetOf(Hero(run), trip.Guest).Selected);
        return run.Save();
    }

    private static byte[] Snapshot(Session run)
    {
        var writer = new SimWriter();
        run.World.Save(writer);
        return writer.ToArray();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLastPaidDayCanBeRestoredBeforeTheFirstShortfall(bool guarded)
    {
        var run = OnEve(guarded);
        Assert.Equal(-1, Snapshot(run).AsSpan().LastIndexOf("HWG1"u8));
        Assert.Equal(guarded ? GuardEve.Value : LevyEve.Value, run.Save());
        Assert.Equal(CharacterPost.Companion, Guest(run).Post);
        Assert.Equal(run.Hero, Guest(run).Follows);
    }

    private static HearthWage Decision(Session run) => Assert.IsType<HearthWage>(run.World.WageFor(run.Hero));

    private static IEnumerable<CampaignEvent> Departures(Session run)
    {
        int guest = Journey(run).Guest;
        return run.World.Events.Where(e => e.Kind == CampaignEventKind.CompanionLeft && e.CharacterA == guest);
    }

    [Theory]
    [InlineData(true, HearthReason.Guarded)]
    [InlineData(false, HearthReason.Neighbours)]
    public void PersonalArrearsRecallTheGateOrderEvenAfterTheMilitaryReportExpires(bool guarded, HearthReason reason)
    {
        var run = OnEve(guarded);
        var trip = Journey(run);
        var guest = Guest(run);
        Assert.Null(run.World.LastPassCommand(run.Hero));
        Assert.Null(run.World.WageFor(run.Hero));
        Assert.True(run.World.AwaitingHearthPay(trip));
        Assert.True(run.World.Factions[run.Column.Faction].Silver > 2);
        if (!guarded)
            Assert.Equal(CommonerJob.Worker, run.World.HearthResident(trip)!.Job);

        var replay = run.Reload();
        run.World.ThinkInParallel = false;
        replay.World.ThinkInParallel = true;
        run.StepCampaign();
        replay.StepCampaign();
        Assert.Equal(run.Hash(), replay.Hash());
        Assert.Equal(run.World.Events.ToArray(), replay.World.Events.ToArray());
        var wage = Decision(run);
        Assert.Equal(wage, Decision(replay));
        Assert.Equal((trip.Battle, run.Hero, guest.Id, trip.Home, 32400),
            (wage.Battle, wage.Hero, wage.Guest, wage.Home, wage.Tick));
        Assert.Equal((2, 1, 49, 0), (wage.Due, wage.Purse, wage.Savings, wage.Spent));
        Assert.Equal((reason, !guarded), (wage.Reason, wage.Left));
        Assert.Equal(trip, Journey(run));
        Assert.False(run.World.AwaitingHearthPay(trip));
        Assert.Equal(1, Hero(run).Silver);
        Assert.Equal(49, guest.Silver);
        Assert.Null(run.World.WageFor(guest.Id));
        if (guarded)
        {
            Assert.Empty(Departures(run));
            Assert.Equal((CharacterPost.Companion, run.Hero, 49, 18),
                (guest.Post, guest.Follows, guest.Loyalty, guest.RelationWith(run.Hero)));
        }
        else
        {
            var departure = Assert.Single(Departures(run));
            Assert.Equal((run.Hero, trip.Home, (int)CompanionParting.Unpaid),
                (departure.CharacterB, departure.Region, departure.Value));
            Assert.Equal((-1, 0), (guest.Follows, run.World.CompanionCount(run.Hero)));
            Assert.Contains(guest.Deeds, d => d.Kind == DeedKind.PartedWays && d.Subject == run.Hero);
            Assert.Equal(3, run.World.HearthResident(trip)!.Practice);
        }
        WorldInvariants.Check(run.World, run.World.Day);
        Assert.Equal(wage, Decision(run.Reload()));
    }

    [Fact]
    public void ASecondMissedDayChargesTheOrdinaryPenaltyOnceAndPreservesTheFirstDecision()
    {
        var run = OnEve(guarded: true);
        run.StepCampaign();
        var first = Decision(run);
        var replay = run.Reload();
        AdvanceTo(run, 36000);
        AdvanceTo(replay, 36000);
        Assert.Equal(run.Hash(), replay.Hash());
        Assert.Equal(first, Decision(run));
        Assert.Empty(Departures(run));
        Assert.Equal((1, 49, 41, 16),
            (Hero(run).Silver, Guest(run).Silver, Guest(run).Loyalty, Guest(run).RelationWith(run.Hero)));
    }

    [Theory]
    [InlineData("mend_boats", 2, true)]
    [InlineData("tavern_chores", 3, false)]
    public void EarningOneMoreSilverKeepsTheCompanionPaidThroughTheWeek(string work, int earned, bool missed)
    {
        var run = PassCommandTests.Load(FirstHarvest.Value);
        int guest = Guest(run).Id;
        Assert.Equal((1, 49), (Hero(run).Silver, Guest(run).Silver));
        run.Step(new DoActivityCommand
        {
            Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 8,
            Activity = ContentId.Parse("core:activity/" + work),
        });
        Assert.Equal(1 + earned, Hero(run).Silver);
        AdvanceTo(run, 32400);
        Assert.Null(run.World.WageFor(run.Hero));
        Assert.Equal(2, run.World.HearthPaidAt(run.Hero, guest, run.World.Tick));
        Assert.Equal((earned - 1, 51), (Hero(run).Silver, Guest(run).Silver));
        var copy = run.Reload();
        Assert.Null(copy.World.HearthPaidAt(copy.Hero, guest, copy.World.Tick));
        AdvanceTo(run, 36000);
        AdvanceTo(copy, 36000);
        Assert.Equal(run.Hash(), copy.Hash());
        if (missed)
        {
            Assert.Equal((36000, HearthReason.Neighbours), (Decision(run).Tick, Decision(run).Reason));
            Assert.Equal((-1, 51), (Guest(run).Follows, Guest(run).Silver));
        }
        else
        {
            Assert.Null(run.World.WageFor(run.Hero));
            Assert.Equal((run.Hero, 53), (Guest(run).Follows, Guest(run).Silver));
            AdvanceTo(run, Journey(run).Changed + 7 * CampaignWorld.TicksPerDay);
            Assert.False(run.World.AwaitingHearthPay(Journey(run)));
        }
    }

    [Theory]
    [InlineData("paid")]
    [InlineData("spouse")]
    [InlineData("sworn")]
    public void PaymentOrASharedPurseDoesNotCreateArrears(string arrangement)
    {
        var run = OnEve();
        var hero = Hero(run);
        var guest = Guest(run);
        switch (arrangement)
        {
            case "paid": hero.Silver = 2; break;
            case "spouse": hero.Spouse = guest.Id; guest.Spouse = hero.Id; break;
            case "sworn": hero.Sworn.Add(guest.Id); guest.Sworn.Add(hero.Id); break;
        }
        int due = arrangement == "paid" ? 2 : 0;
        Assert.Equal(new CompanionWageBudget(due, true), run.World.CompanyWageBudgetOf(hero, guest.Id).Selected);
        int purse = hero.Silver;
        run.StepCampaign();
        Assert.Equal((purse - due, 49 + due, hero.Id), (hero.Silver, guest.Silver, guest.Follows));
        Assert.Empty(Departures(run));
        Assert.Null(run.World.WageFor(run.Hero));
        Assert.Equal(-1, Snapshot(run).AsSpan().LastIndexOf("HWG1"u8));
    }

    [Fact]
    public void DismissalOnPaydayStillBelongsToTheLeader()
    {
        var run = OnEve();
        var guest = Guest(run);
        run.Step(new DismissCompanionCommand
        {
            Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 8, CharacterId = guest.Id,
        });
        Assert.Equal((int)CompanionParting.Dismissed, Assert.Single(Departures(run)).Value);
        Assert.Null(run.World.WageFor(run.Hero));
        Assert.Null(run.Reload().World.WageFor(run.Hero));
    }

    [Fact]
    public void AColumnAlreadyUnderwayCannotDropSomeoneAtHomeEvenOnTheNearHalfOfTheRoad()
    {
        var run = OnEve();
        var trip = Journey(run);
        run.Step(new ArmyMoveCommand
        {
            Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 8,
            ArmyId = run.Column.Id, Target = run.World.RegionData(trip.From).Id,
        });
        Assert.Equal((ArmyState.Marching, -1, trip.Home),
            (run.Column.State, run.Column.Node, run.World.LocationOf(Guest(run))));
        Assert.Equal((HearthReason.Road, false), (Decision(run).Reason, Decision(run).Left));
        Assert.Equal(run.Hero, Guest(run).Follows);
        Assert.Empty(Departures(run));
    }

    [Fact]
    public void LoyaltyRunningOutOverridesGratitudeWithoutASecondParting()
    {
        var run = OnEve(guarded: true);
        Guest(run).Loyalty = CampaignWorld.UnpaidCompanionLoyalty;
        run.StepCampaign();
        Assert.Equal((HearthReason.Empty, true), (Decision(run).Reason, Decision(run).Left));
        Assert.Equal((int)CompanionParting.Unpaid, Assert.Single(Departures(run)).Value);
        Assert.Equal(-1, Guest(run).Follows);
        Assert.Equal(Decision(run), Decision(run.Reload()));
    }

    [Fact]
    public void SavingsBelowThreeDaysOfWagesCanOutweighTheDebtOfProtection()
    {
        var run = OnEve(guarded: true);
        Guest(run).Silver = 5;
        run.StepCampaign();
        Assert.Equal((HearthReason.Livelihood, true, 5), (Decision(run).Reason, Decision(run).Left, Decision(run).Savings));
        Assert.Single(Departures(run));
    }

    [Fact]
    public void LoadingTheEarlierSnapshotClearsALaterDecisionFromTheSameWorld()
    {
        var run = OnEve();
        var before = Snapshot(run);
        ulong hash = run.Hash();
        run.StepCampaign();
        Assert.True(Decision(run).Left);
        run.World.Load(new SimReader(before));
        Assert.Null(run.World.WageFor(run.Hero));
        Assert.Equal(hash, run.Hash());
        Assert.Equal(before, Snapshot(run));
    }

    [Theory]
    [InlineData(0, int.MaxValue)] // No such battle.
    [InlineData(1, 32401)] // Future.
    [InlineData(2, 0)] // No wage due.
    [InlineData(3, 2)] // The full wage was in the purse.
    [InlineData(4, -1)] // Negative savings.
    [InlineData(5, int.MaxValue)] // Unknown reason.
    [InlineData(5, (int)HearthReason.Guarded)] // These homes were sacked.
    public void AContradictoryWageRecordCannotBeReadAsTheOlderFormat(int field, int value)
    {
        var run = OnEve();
        run.StepCampaign();
        var bytes = Snapshot(run);
        int tag = bytes.AsSpan().LastIndexOf("HWG1"u8);
        Assert.True(tag > 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(tag + (2 + field) * sizeof(int)), value);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(bytes)));
    }

    [Theory]
    [InlineData("loyal")]
    [InlineData("neighbour-left")]
    public void RealPeopleAndTiesCanChangeTheOutcomeOfTheSameSack(string change)
    {
        var run = OnEve();
        var trip = Journey(run);
        if (change == "loyal")
            Guest(run).TraitA = CharacterTrait.Loyal;
        else
            Assert.True(run.World.ManorAt(trip.Home)!.People.Remove(run.World.HearthResident(trip)!));
        run.StepCampaign();
        Assert.Equal((HearthReason.Trust, false), (Decision(run).Reason, Decision(run).Left));
        Assert.Equal(run.Hero, Guest(run).Follows);
        Assert.Empty(Departures(run));
    }

    [Theory]
    [InlineData(false, HearthReason.Family)]
    [InlineData(true, HearthReason.Guarded)]
    public void ARelativeMustBeFreeAndPresentToWelcomeTheCompanion(bool detained, HearthReason reason)
    {
        var run = OnEve(guarded: true);
        var guest = Guest(run);
        var kin = run.World.People.First(c => c.IsAlive && c.Region == Journey(run).Home
            && c.Post == (detained ? CharacterPost.Prisoner : CharacterPost.Courtier));
        guest.Spouse = kin.Id;
        kin.Spouse = guest.Id;
        run.StepCampaign();
        Assert.Equal(reason, Decision(run).Reason);
        Assert.Equal(detained ? run.Hero : -1, guest.Follows);
    }

    [Fact]
    public void AFirstMissAfterAWeekUsesOrdinaryCompanyRules()
    {
        var run = OnEve();
        var guest = Guest(run);
        Hero(run).Silver = 4;
        Assert.True(run.World.AwaitingHearthPay(Journey(run)));
        AdvanceTo(run, Journey(run).Changed + 7 * CampaignWorld.TicksPerDay);
        Assert.False(run.World.AwaitingHearthPay(Journey(run)));
        Assert.Equal(0, Hero(run).Silver);
        int loyalty = guest.Loyalty;
        AdvanceTo(run, 39600);
        Assert.Null(run.World.WageFor(run.Hero));
        Assert.Equal(loyalty - CampaignWorld.UnpaidCompanionLoyalty, guest.Loyalty);
        Assert.Equal(run.Hero, guest.Follows);
    }

    [Fact]
    public void RemovingOnlyTheWageBlockProducesAReadableLegacySnapshotWithADifferentHash()
    {
        var run = OnEve(guarded: true);
        run.StepCampaign();
        var copy = run.Reload();
        var bytes = Snapshot(run);
        int tag = bytes.AsSpan().LastIndexOf("HWG1"u8);
        Assert.True(tag > 0);
        copy.World.Load(new SimReader(bytes.AsMemory(0, tag)));
        Assert.Null(copy.World.WageFor(copy.Hero));
        Assert.Equal(Journey(run), Journey(copy));
        Assert.NotEqual(run.Hash(), copy.Hash());
        Assert.Equal(bytes[..tag], Snapshot(copy));
    }

    [Fact]
    public void RepeatingAValidWageRecordWithinTheSameBlockIsRejected()
    {
        var run = OnEve();
        run.StepCampaign();
        var bytes = Snapshot(run);
        int tag = bytes.AsSpan().LastIndexOf("HWG1"u8);
        Assert.True(tag > 0);
        int length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(tag + sizeof(int)));
        var duplicate = new byte[bytes.Length + length];
        bytes.CopyTo(duplicate, 0);
        bytes.AsSpan(tag + 2 * sizeof(int), length).CopyTo(duplicate.AsSpan(bytes.Length));
        BinaryPrimitives.WriteInt32LittleEndian(duplicate.AsSpan(tag + sizeof(int)), length * 2);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(duplicate)));
    }
}
