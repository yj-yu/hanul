using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;

namespace Hanul.Sim.Tests;

public sealed class SpouseVisitTests
{
    // The two households form through courtship after a pre-marriage compatibility checkpoint.
    private static readonly Lazy<byte[]> Spring = new(ReachSpring);
    internal static Session Start() => PassCommandTests.Load(Spring.Value);

    private static HearthLetter Letter(Session run) => Assert.IsType<HearthLetter>(run.World.LetterFor(run.Hero));
    private static Character Person(Session run, int id) => run.World.CharacterById(id)!;

    internal static void AdvanceTo(Session run, int tick)
    {
        var world = run.World;
        while (world.Tick < tick)
        {
            if (world.PendingBattles.FirstOrDefault() is not { } clash)
            {
                run.Step();
                continue;
            }
            // Use the hero campaign's default distant battle resolution.
            int service = world.ServiceOf(Person(run, run.Hero));
            bool Ours(int id) => world.ArmyById(id) is { } army &&
                (army.General == run.Hero || (service >= 0 && army.Faction == service));
            int scale = Ours(clash.ArmyA) || Ours(clash.ArmyB) ? 1 : 4;
            run.Step(CampaignBattles.FightScaledHeadless(world, clash, scale, 12000, -1, clash.Id));
        }
        Assert.Equal(tick, world.Tick);
    }

    private static ArmyMoveCommand March(Session run, int target) => new()
    {
        Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 10,
        ArmyId = run.Column.Id, Target = run.World.RegionData(target).Id,
    };

    [Fact]
    public void ReturningTheSealDoesNotLetRegularsAnnexBaramjaeDuringPeace()
    {
        var run = HearthWageTests.OnEve();
        var world = run.World;
        int player = CampaignWorld.HeroPlayerId(run.Hero);
        run.StepCampaign();
        // The old companion now serves alongside the carer. Send the petition from home.
        AdvanceTo(run, 36901);
        run.Step(new SendHearthLetterCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 9, Kind = LetterKind.Petition,
            Offer = Assert.IsType<LetterOffer>(world.LetterOfferFor(run.Hero)),
        });
        AdvanceTo(run, 40667); // March when the reply reaches the general.
        Assert.True(Letter(run).AwaitingSeal);
        run.Step(March(run, Letter(run).From));
        AdvanceTo(run, 42707); // Hand back the seal immediately on arrival.
        Assert.Equal(Letter(run).From, run.Column.Node);
        run.Step(new DecideLetterCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 11, Letter = Letter(run), Share = false,
        });
        Assert.Equal(LetterStage.Returned, Letter(run).Stage);
        int town = Letter(run).Origin;
        int visitors = Letter(run).Faction;
        AdvanceTo(run, 58501);
        int owner = world.Regions[town].Owner;
        Assert.True(owner >= 0);
        Assert.NotEqual(visitors, owner);
        Assert.False(world.AtWar(owner, visitors));
        Assert.Contains(world.Armies, a => a.IsAlive && a.Node == town && a.Faction == visitors &&
            a.State == ArmyState.Idle && a.Strength >= CampaignWorld.MinCaptureStrength);
        Assert.Equal(0, world.Regions[town].CaptureTicks);
        AdvanceTo(run, 60900);
        Assert.False(world.AtWar(owner, visitors));
        var region = world.Regions[town];
        Assert.Equal((owner, -1, 0), (region.Owner, region.CapturingFaction, region.CaptureTicks));
    }

    private static byte[] ReachSpring()
    {
        // Round 7 followed the petition and return above, then annexed Baramjae at tick 60899
        // during peace. Preserve that history for returning players without allowing new seizures.
        string path = Path.Combine(RepoPaths.RepoRoot, "sim", "Hanul.Sim.Tests", "Fixtures", "Maenaru-60900.hsav.gz");
        using var compressed = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var buffer = new MemoryStream();
        compressed.CopyTo(buffer);
        byte[] bytes = buffer.ToArray();
        Assert.Equal("535354F79C5C80A1D8E883A7D4F9F8EC8A4DFB0B3B89A513ED76458A12048485",
            Convert.ToHexString(SHA256.HashData(bytes)));
        var run = PassCommandTests.Load(bytes);
        var letter = Letter(run);
        Assert.Equal(60900, run.World.Tick);
        Assert.Equal(LetterStage.Returned, letter.Stage);
        Assert.Equal(letter.Faction, run.World.Regions[letter.Origin].Owner);
        Assert.False(Person(run, letter.Carer).IsSwornTo(letter.Guest));
        Assert.Equal(-1, Person(run, letter.Carer).Spouse);
        Assert.Equal(-1, Person(run, letter.Guest).Spouse);
        AdvanceTo(run, 237772); // The second marriage has just happened. It is still before dawn.
        var carer = Person(run, Letter(run).Carer);
        var guest = Person(run, Letter(run).Guest);
        Assert.True(carer.IsSwornTo(guest.Id) && guest.IsSwornTo(carer.Id));
        Assert.Equal(carer.Id, Person(run, carer.Spouse).Spouse);
        Assert.Equal(guest.Id, Person(run, guest.Spouse).Spouse);
        return run.Save();
    }

    private static VisitOffer Offer(Session run) => Assert.IsType<VisitOffer>(run.World.VisitOfferFor(run.Hero));
    private static SpouseVisit Visit(Session run) => Assert.IsType<SpouseVisit>(run.World.SpouseVisitFor(run.Hero));

    private static StandWatchCommand Watch(Session run, int host) => new()
    {
        Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 12,
        Offer = Offer(run), Host = host,
    };

    private static byte[] Snapshot(Session run)
    {
        var writer = new SimWriter();
        run.World.Save(writer);
        return writer.ToArray();
    }

    private static SpouseVisit Next(Session run)
    {
        var current = Visit(run);
        Assert.InRange(current.Due - run.World.Tick, 1, 2 * CampaignWorld.TicksPerDay);
        AdvanceTo(run, current.Due);
        var next = Visit(run);
        Assert.NotEqual(current, next);
        return next;
    }

    [Fact]
    public void LoadingTheNightBeforeTheCrossingClearsTheJourneyButKeepsBothMarriages()
    {
        var run = Start();
        var before = Snapshot(run);
        var offer = Offer(run);
        var original = run.Hash();
        Assert.Equal(-1, before.AsSpan().LastIndexOf("HSV1"u8));
        Assert.Equal((Letter(run).Carer, Letter(run).Guest), (offer.Carer, offer.Guest));
        Assert.Equal((Person(run, offer.Carer).Spouse, Person(run, offer.Guest).Spouse),
            (offer.CarerSpouse, offer.GuestSpouse));
        Assert.Null(run.World.SpouseVisitFor(run.Hero));
        run.Step(Watch(run, offer.Carer));
        Assert.Equal(VisitStage.Outbound, Visit(run).Stage);
        run.World.Load(new SimReader(before));
        Assert.Equal(offer, Offer(run));
        Assert.Null(run.World.SpouseVisitFor(run.Hero));
        Assert.Equal(original, run.Hash());
        Assert.Equal(before, Snapshot(run));
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("other player")]
    [InlineData("not the host")]
    [InlineData("different battle")]
    [InlineData("substitute")]
    [InlineData("other shore")]
    [InlineData("changed priority")]
    public void AnInvalidSignatureHasNoEffect(string change)
    {
        var run = Start();
        var offer = Offer(run);
        var command = Watch(run, offer.Carer);
        command = change switch
        {
            "stale" => command with { Offer = offer with { Tick = offer.Tick - 1 } },
            "other player" => command with { PlayerId = CampaignWorld.HeroPlayerId(offer.Guest) },
            "not the host" => command with { Host = offer.CarerSpouse },
            "different battle" => command with { Offer = offer with { Battle = offer.Battle + 1 } },
            "substitute" => command with { Offer = offer with { CarerSpouse = offer.GuestSpouse } },
            "other shore" => command with { Offer = offer with { To = offer.From } },
            _ => command with { Offer = offer with { Preferred = -1 } },
        };
        var control = run.Reload();
        run.Step(command);
        control.Step();
        Assert.Null(run.World.SpouseVisitFor(run.Hero));
        Assert.Equal(Offer(control), Offer(run));
        Assert.Equal(control.Hash(), run.Hash());
    }

    [Fact]
    public void TwoOrdersInOneTickDoNotPutTwoVisitorsOnTheRoad()
    {
        var run = Start();
        var offer = Offer(run);
        var first = Watch(run, offer.Guest);
        var second = first with { Host = offer.Carer, Sequence = 13 };
        var control = run.Reload();
        run.World.Advance([first, second]);
        control.World.Advance([first]);
        Assert.Equal(offer.GuestSpouse, Visit(run).Visitor);
        Assert.Equal(-1, Person(run, offer.CarerSpouse).TravelTo);
        Assert.Equal(control.Hash(), run.Hash());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheHostMustStillBeMarriedAndTheCoverStillSworn(bool marriage)
    {
        var run = Start();
        var offer = Offer(run);
        var command = Watch(run, offer.Carer);
        if (marriage)
            Person(run, offer.CarerSpouse).Spouse = -1;
        else
            Person(run, offer.Guest).Sworn.Remove(offer.Carer);
        Assert.Null(run.World.VisitOfferFor(run.Hero));
        run.Step(command);
        Assert.Null(run.World.SpouseVisitFor(run.Hero));
        Assert.Equal(-1, Person(run, offer.CarerSpouse).TravelTo);
    }

    [Fact]
    public void WithoutOrdersTheSwornPairChooseAtDawnAndOnlyOneHouseVisits()
    {
        var run = Start();
        int dawn = run.World.Day * CampaignWorld.TicksPerDay + 6 * CampaignWorld.TicksPerHour;
        AdvanceTo(run, dawn - 1);
        Assert.Null(run.World.SpouseVisitFor(run.Hero));
        var offer = Offer(run);
        run = run.Reload();
        run.Step();
        var voyage = Visit(run);
        Assert.Equal((dawn, VisitStage.Outbound, 1, offer.Preferred), (voyage.Tick, voyage.Stage, voyage.Round, voyage.Host));
        Assert.Equal(voyage.Friend, voyage.Cover);
        Assert.Equal(VisitStage.Together, Next(run).Stage);
        Assert.Equal(VisitStage.Returning, Next(run).Stage);
        var home = Next(run);
        Assert.Equal((1, VisitStage.Home), (home.Round, home.Stage));
        Assert.Equal(offer.From, Person(run, voyage.Visitor).Region);
        AdvanceTo(run, dawn + 2 * CampaignWorld.TicksPerDay);
        Assert.Equal(home, Visit(run));
        Assert.Null(run.World.VisitOfferFor(run.Hero));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BothJourneysUseRealRidersAndAllSixLegBoundariesSurviveRestarts(bool carerFirst)
    {
        var run = Start();
        var offer = Offer(run);
        int first = carerFirst ? offer.Carer : offer.Guest;
        int second = carerFirst ? offer.Guest : offer.Carer;
        run.Step(Watch(run, first));
        Assert.Null(run.World.VisitOfferFor(run.Hero));
        Assert.Equal(run.Hero, Visit(run).Cover);
        var copy = run.Reload();
        for (int round = 1; round <= 2; ++round)
        {
            int host = round == 1 ? first : second;
            int friend = round == 1 ? second : first;
            int spouse = Person(run, host).Spouse;
            var visitor = Person(run, spouse);
            Assert.Equal((round, host, spouse, friend), (Visit(run).Round, Visit(run).Host, Visit(run).Visitor, Visit(run).Friend));
            Assert.Equal(Person(run, friend).Spouse, Visit(run).OtherVisitor);
            foreach (var stage in new[] { VisitStage.Outbound, VisitStage.Together, VisitStage.Returning })
            {
                var visit = Visit(run);
                Assert.Equal(stage, visit.Stage);
                Assert.Equal(visit.Tick, run.World.Tick);
                Assert.Equal(offer.To, Person(run, host).Region);
                Assert.Equal(CharacterPost.Courtier, visitor.Post);
                Assert.Equal(offer.From, Person(run, visit.OtherVisitor).Region);
                var expected = stage switch
                {
                    VisitStage.Outbound => (offer.From, offer.To),
                    VisitStage.Returning => (offer.To, offer.From),
                    _ => (offer.To, -1),
                };
                Assert.Equal(expected, (visitor.Region, visitor.TravelTo));
                Assert.Equal(stage != VisitStage.Together, run.World.MayTravel(visitor));
                if (stage == VisitStage.Together)
                {
                    Assert.Equal(CampaignWorld.FamilyTableHours * CampaignWorld.TicksPerHour, visit.Due - visit.Tick);
                    Assert.True(visit.Met);
                    Assert.Contains(run.World.Events, e => e.Kind == CampaignEventKind.SoulsMet && e.Region == offer.To
                        && (e.CharacterA == host && e.CharacterB == spouse || e.CharacterA == spouse && e.CharacterB == host));
                    Assert.Equal(run.World.Day, run.World.SoulOf(host)!.LastWith(spouse, MemoryKind.Met));
                    Assert.Equal(run.World.Day, run.World.SoulOf(spouse)!.LastWith(host, MemoryKind.Met));
                }
                WorldInvariants.Check(run.World, run.World.Day);
                copy = CrossBoundary(run, copy, visit);
            }
            Assert.Equal((offer.From, -1), (visitor.Region, visitor.TravelTo));
            Assert.False(run.World.MayTravel(visitor));
        }
        Assert.Equal((2, VisitStage.Home), (Visit(run).Round, Visit(run).Stage));
        Assert.Equal(run.Save(), copy.Save());
        Assert.Null(run.World.VisitOfferFor(run.Hero));
    }

    // Keep one campaign continuous. Restart the other on both sides of each transition.
    private static Session CrossBoundary(Session run, Session copy, SpouseVisit visit)
    {
        AdvanceTo(run, visit.Due - 1);
        AdvanceTo(copy, visit.Due - 1);
        Assert.Equal(visit, Visit(run));
        Assert.Equal(run.Hash(), copy.Hash());
        copy = copy.Reload();
        run.Step();
        copy.Step();
        Assert.Equal(run.World.Events, copy.World.Events);
        Assert.Equal(Visit(run), Visit(copy));
        Assert.Equal(run.Hash(), copy.Hash());
        return copy.Reload();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LeavingBeforeTheFirstGoodbyeGivesTheDeskToTheFriendAndCostsTheSecondVisit(bool lastMoment)
    {
        var run = Start();
        var offer = Offer(run);
        run.Step(Watch(run, offer.Carer));
        if (lastMoment)
        {
            var meeting = Next(run);
            AdvanceTo(run, meeting.Due - 1);
        }
        run.Step(March(run, offer.From));
        Assert.Equal(ArmyState.Marching, run.Column.State);
        Assert.Equal(offer.Guest, Visit(run).Cover);
        Assert.True(Visit(run).Broken);
        run = run.Reload();
        if (!lastMoment)
        {
            Assert.Equal(VisitStage.Together, Next(run).Stage);
            Assert.Equal(VisitStage.Returning, Next(run).Stage);
        }
        var home = Next(run);
        Assert.Equal((1, VisitStage.Home), (home.Round, home.Stage));
        Assert.Equal(offer.From, Person(run, offer.CarerSpouse).Region);
        Assert.Equal(-1, Person(run, offer.GuestSpouse).TravelTo);
    }

    [Fact]
    public void LeavingAfterTheFirstGoodbyeKeepsThePromisedTurn()
    {
        var run = Start();
        var offer = Offer(run);
        run.Step(Watch(run, offer.Carer));
        Next(run);
        Assert.Equal(VisitStage.Returning, Next(run).Stage);
        run.Step(March(run, offer.From));
        Assert.Equal(ArmyState.Marching, run.Column.State);
        var second = Next(run);
        Assert.Equal((2, VisitStage.Outbound, offer.GuestSpouse), (second.Round, second.Stage, second.Visitor));
    }

    [Fact]
    public void MeetingAtTheFerryCannotTurnTheSpouseIntoAnotherSwornSibling()
    {
        // On this seed the carer's reunion used to win the ordinary oath roll.
        var run = Start();
        var offer = Offer(run);
        var carer = Person(run, offer.Carer);
        var spouse = Person(run, offer.CarerSpouse);
        Assert.False(carer.IsSwornTo(spouse.Id));
        run.Step(Watch(run, carer.Id));
        Assert.Equal(VisitStage.Together, Next(run).Stage);
        Assert.Contains(run.World.Events, e => e.Kind == CampaignEventKind.SoulsMet &&
            e.CharacterA == carer.Id && e.CharacterB == spouse.Id);
        Assert.DoesNotContain(run.World.Events, e => e.Kind == CampaignEventKind.SwornKinship &&
            (e.CharacterA == carer.Id && e.CharacterB == spouse.Id || e.CharacterA == spouse.Id && e.CharacterB == carer.Id));
        Assert.Equal((spouse.Id, carer.Id), (carer.Spouse, spouse.Spouse));
        Assert.False(carer.IsSwornTo(spouse.Id));
        Assert.False(spouse.IsSwornTo(carer.Id));
        Assert.True(carer.IsSwornTo(offer.Guest));
    }

    [Fact]
    public void ARecentMeetingCanMoveTheOtherHouseholdToTheFront()
    {
        var run = Start();
        var first = Offer(run);
        var person = Person(run, first.Preferred);
        int other = first.Preferred == first.Carer ? first.Guest : first.Carer;
        run.World.SoulOf(person.Id)!.Remember(new Memory(run.World.Day, MemoryKind.Met, person.Spouse, first.To, 1));
        Assert.Equal(other, Offer(run).Preferred);
        run.Step(Watch(run, -1));
        Assert.Equal((other, first.Preferred, false), (Visit(run).Host, Visit(run).Cover, Visit(run).Promised));
    }

    [Fact]
    public void ThePlayerCannotVolunteerAnExhaustedDeputy()
    {
        var run = Start();
        var offer = Offer(run);
        Person(run, offer.Carer).Stress = 90;
        Assert.Equal(offer.Carer, Offer(run).Preferred);
        Person(run, offer.Guest).Stress = 90;
        Assert.Null(run.World.VisitOfferFor(run.Hero));
        AdvanceTo(run, run.World.Day * CampaignWorld.TicksPerDay + 6 * CampaignWorld.TicksPerHour);
        Assert.Null(run.World.SpouseVisitFor(run.Hero));
    }

    [Theory]
    [InlineData("allegiance")]
    [InlineData("camp")]
    [InlineData("captured")]
    public void LosingTheVisitorOnTheLastTickCannotCauseAMeeting(string loss)
    {
        var run = Start();
        var offer = Offer(run);
        run.Step(Watch(run, offer.Carer));
        AdvanceTo(run, Visit(run).Due - 1);
        var visitor = Person(run, offer.CarerSpouse);
        if (loss == "allegiance")
            visitor.Faction = 1 - visitor.Faction;
        else if (loss == "camp")
            run.World.Ways[run.World.WayBetween(offer.From, offer.To)].Camp = 1;
        else
            visitor.HeldBy = 1 - visitor.Faction;
        run.Step();
        Assert.Equal((VisitStage.Missed, false), (Visit(run).Stage, Visit(run).Met));
        Assert.Equal((offer.From, -1, -1), (visitor.Region, visitor.TravelTo, visitor.ArriveTick));
        Assert.Equal(Visit(run), Visit(run.Reload()));
    }

    [Fact]
    public void TheVisitorWaitsOnTheFarShoreWhenTheReturnRoadCloses()
    {
        var run = Start();
        var offer = Offer(run);
        run.Step(Watch(run, -1));
        var table = Next(run);
        AdvanceTo(run, table.Due - 1);
        int way = run.World.WayBetween(offer.From, offer.To);
        run.World.Ways[way].Camp = 1;
        run.Step();
        Assert.Equal(VisitStage.Stranded, Visit(run).Stage);
        Assert.Equal(offer.To, Person(run, table.Visitor).Region);
        run = run.Reload();
        run.World.Ways[way].Camp = 0;
        Assert.Equal(VisitStage.Returning, Next(run).Stage);
        Assert.Equal(VisitStage.Home, Next(run).Stage);
        Assert.Equal(offer.From, Person(run, table.Visitor).Region);
    }

    [Fact]
    public void AChangeOfAllegianceDuringTheVisitCannotStartASecondTrip()
    {
        var run = Start();
        var offer = Offer(run);
        run.Step(Watch(run, offer.Guest));
        Next(run);
        var returning = Next(run);
        AdvanceTo(run, returning.Due - 1);
        var next = Person(run, returning.OtherVisitor);
        next.Faction = 1 - next.Faction;
        run.Step();
        Assert.Equal((VisitStage.Home, 1), (Visit(run).Stage, Visit(run).Round));
        Assert.Equal((offer.From, -1), (next.Region, next.TravelTo));
    }

    [Theory]
    [InlineData(0, -1)] // Missing parent letter
    [InlineData(1, -1)] // Unknown host
    [InlineData(2, -1)] // Unknown rider
    [InlineData(3, -1)] // Unknown next rider
    [InlineData(4, -1)] // Missing origin
    [InlineData(5, -1)] // No cover
    [InlineData(6, 0)]  // Invalid round
    [InlineData(7, 99)] // Unknown stage
    [InlineData(8, int.MaxValue)] // From the future
    [InlineData(9, int.MaxValue)] // Does not match the arrival tick
    [InlineData(10, 3)] // An outbound visitor cannot have met yet
    public void AContradictoryJourneyCannotGiveACourtierPermissionToRide(int field, int invalid)
    {
        var run = Start();
        run.Step(Watch(run, Offer(run).Carer));
        var snapshot = Snapshot(run);
        int tag = snapshot.AsSpan().LastIndexOf("HSV1"u8);
        Assert.True(tag > 0);
        BinaryPrimitives.WriteInt32LittleEndian(snapshot.AsSpan(tag + (field + 2) * sizeof(int)), invalid);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(snapshot)));
    }

    [Fact]
    public void AWeekOfClosuresCannotMoveTheRiderThroughTheBlockade()
    {
        var run = Start();
        var offer = Offer(run);
        run.Step(Watch(run, -1));
        var table = Next(run);
        AdvanceTo(run, table.Due - 1);
        int way = run.World.WayBetween(offer.From, offer.To);
        int deadline = table.Due + 7 * CampaignWorld.TicksPerDay;
        while (run.World.Tick < deadline - 1)
        {
            run.World.Ways[way].Camp = 1;
            run.World.Advance([]);
        }
        Assert.Equal(VisitStage.Stranded, Visit(run).Stage);
        run = run.Reload();
        run.World.Advance([]);
        Assert.Equal(VisitStage.Missed, Visit(run).Stage);
        Assert.Equal((offer.To, -1), (Person(run, table.Visitor).Region, Person(run, table.Visitor).TravelTo));
        Assert.Null(run.World.VisitOfferFor(run.Hero));
    }

    [Fact]
    public void TheSwornPairCanArrangeTheirVisitWhileTheGeneralIsAway()
    {
        var run = Start();
        var offer = Offer(run);
        run.Step(March(run, offer.From));
        Assert.Equal(ArmyState.Marching, run.Column.State);
        Assert.Null(run.World.VisitOfferFor(run.Hero));
        AdvanceTo(run, run.World.Day * CampaignWorld.TicksPerDay + 6 * CampaignWorld.TicksPerHour);
        var visit = Visit(run);
        Assert.Equal((VisitStage.Outbound, visit.Friend, false), (visit.Stage, visit.Cover, visit.Promised));
    }

    [Fact]
    public void ABlockadeOnTheReturnLegNeverCreatesAnExtraVisit()
    {
        var run = Start();
        var offer = Offer(run);
        run.Step(Watch(run, -1));
        var table = Next(run);
        Next(run);
        int way = run.World.WayBetween(offer.From, offer.To);
        run.World.Ways[way].Camp = 1;
        run.Step();
        Assert.Equal((VisitStage.Stranded, true), (Visit(run).Stage, Visit(run).Met));
        Assert.Equal((offer.To, -1), (Person(run, table.Visitor).Region, Person(run, table.Visitor).TravelTo));
        run = run.Reload();
        run.World.Ways[way].Camp = 0;
        Assert.Equal(VisitStage.Returning, Next(run).Stage);
        Assert.Equal(VisitStage.Home, Next(run).Stage);
        Assert.Equal(offer.From, Person(run, table.Visitor).Region);
        Assert.Equal(1, Visit(run).Round);
    }

    [Fact]
    public void AReceiptCannotBeDuplicatedToClaimASecondRider()
    {
        var run = Start();
        run.Step(Watch(run, -1));
        var snapshot = Snapshot(run);
        int tag = snapshot.AsSpan().LastIndexOf("HSV1"u8);
        Assert.True(tag > 0);
        int length = BinaryPrimitives.ReadInt32LittleEndian(snapshot.AsSpan(tag + 4));
        var duplicate = new byte[snapshot.Length + length];
        snapshot.CopyTo(duplicate, 0);
        snapshot.AsSpan(tag + 8, length).CopyTo(duplicate.AsSpan(snapshot.Length));
        BinaryPrimitives.WriteInt32LittleEndian(duplicate.AsSpan(tag + 4), length * 2);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(duplicate)));
    }

    [Fact]
    public void AChangedHouseholdCannotReceiveAnAlreadyDepartedVisitor()
    {
        var run = Start();
        var offer = Offer(run);
        run.Step(Watch(run, offer.Guest));
        var pending = Visit(run);
        AdvanceTo(run, pending.Due - 1);
        var host = Person(run, pending.Host);
        var visitor = Person(run, pending.Visitor);
        host.Spouse = visitor.Spouse = -1;
        run.Step();
        Assert.Equal((VisitStage.Returning, false), (Visit(run).Stage, Visit(run).Met));
        Assert.Equal((offer.To, offer.From), (visitor.Region, visitor.TravelTo));
        Assert.DoesNotContain(run.World.Events, e => e.Kind == CampaignEventKind.SoulsMet &&
            (e.CharacterA == host.Id && e.CharacterB == visitor.Id || e.CharacterA == visitor.Id && e.CharacterB == host.Id));
        run = run.Reload();
        Assert.Equal(VisitStage.Missed, Next(run).Stage);
        Assert.Equal((offer.From, -1), (Person(run, pending.Visitor).Region, Person(run, pending.Visitor).TravelTo));
    }
}
