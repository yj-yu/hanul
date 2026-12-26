using System.Buffers.Binary;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;

namespace Hanul.Sim.Tests;

public sealed class HearthLetterTests
{
    // Recreate both playable saves through campaign commands. Each test gets its own world.
    private static readonly Lazy<byte[]> AtHome = new(() => ReachCourt(false));
    private static readonly Lazy<byte[]> Abroad = new(() => ReachCourt(true));
    private static Session AtCourt(bool foreign = true) => PassCommandTests.Load(foreign ? Abroad.Value : AtHome.Value);
    private static FruitJourney Fruit(Session run) => Assert.IsType<FruitJourney>(run.World.FruitFor(run.Hero));
    private static Character Guest(Session run) => run.World.CharacterById(Fruit(run).Guest)!;
    private static Character Carer(Session run) => run.World.CharacterById(Fruit(run).Carer)!;
    private static Character Hero(Session run) => run.World.CharacterById(run.Hero)!;

    private static byte[] ReachCourt(bool foreign)
    {
        var run = HearthWageTests.OnEve();
        run.StepCampaign();
        var world = run.World;
        if (foreign)
            run.Step(new CarryHearthFruitCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 8,
                Offer = Assert.IsType<FruitOffer>(world.FruitOfferFor(run.Hero)),
            });
        while (world.Tick < (foreign ? 69301 : 36901))
            Advance(run);
        Assert.Equal(FruitStage.Delivered, Fruit(run).Stage);
        Assert.Equal(CharacterPost.Courtier, Guest(run).Post);
        Assert.Equal(foreign, Hero(run).Faction != Guest(run).Faction);
        Assert.Equal(!foreign, world.AtWar(0, 1));
        return run.Save();
    }

    private static void Advance(Session run)
    {
        // Match the default hero campaign's reduced simulation for distant battles.
        var world = run.World;
        if (world.PendingBattles.FirstOrDefault() is not { } clash)
        {
            run.Step();
            return;
        }
        int service = world.ServiceOf(Hero(run));
        bool Ours(int id) => world.ArmyById(id) is { } army
            && (army.General == run.Hero || (service >= 0 && army.Faction == service));
        int scale = Ours(clash.ArmyA) || Ours(clash.ArmyB) ? 1 : 4;
        run.Step(CampaignBattles.FightScaledHeadless(world, clash, scale, 12000, -1, clash.Id));
    }

    private static LetterOffer Offer(Session run) => Assert.IsType<LetterOffer>(run.World.LetterOfferFor(run.Hero));
    private static HearthLetter Letter(Session run) => Assert.IsType<HearthLetter>(run.World.LetterFor(run.Hero));

    private static SendHearthLetterCommand Send(Session run, LetterKind kind = LetterKind.Private) => new()
    {
        Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 9, Offer = Offer(run), Kind = kind,
    };

    private static byte[] Snapshot(Session run)
    {
        var writer = new SimWriter();
        run.World.Save(writer);
        return writer.ToArray();
    }

    private static void FinishLeg(Session run)
    {
        var current = Letter(run);
        Assert.True(current.Due > run.World.Tick);
        while (run.World.Tick < current.Due && current == Letter(run))
            Advance(run);
        Assert.NotEqual(current, Letter(run));
    }

    private static void FinishTrip(Session run)
    {
        int limit = run.World.Tick + 20 * CampaignWorld.TicksPerDay;
        while (run.World.Tick < limit && Letter(run).Stage is not (LetterStage.Delivered or LetterStage.Lost))
            Advance(run);
        Assert.True(Letter(run).Stage is LetterStage.Delivered or LetterStage.Lost);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOlderDeliveryHasAnAddressButNoLetter(bool foreign)
    {
        var run = AtCourt(foreign);
        var world = run.World;
        var old = Snapshot(run);
        Assert.Equal(-1, old.AsSpan().LastIndexOf("HLT1"u8));
        var f = Fruit(run);
        Assert.Equal(new LetterOffer(f.Battle, run.Hero, f.Carer, f.Guest,
            Carer(run).Region, Guest(run).Region, Guest(run).Faction, world.Tick), Offer(run));
        Assert.Null(world.LetterOfferFor(f.Guest));
        Assert.Null(world.LetterOfferFor(f.Carer));
        Assert.Null(world.LetterFor(run.Hero));
        Assert.Equal(old, Snapshot(run.Reload()));
        Advance(run);
        Assert.Null(world.LetterFor(run.Hero));
    }

    [Fact]
    public void AParcelDoesNotMakeItsSenderACourtier()
    {
        var run = HearthWageTests.OnEve();
        run.StepCampaign();
        while (run.World.Tick < 34251)
            Advance(run);
        Assert.Equal(FruitStage.Delivered, Fruit(run).Stage);
        Assert.Equal(CharacterPost.Drifter, Guest(run).Post);
        Assert.Null(run.World.LetterOfferFor(run.Hero));
    }

    [Theory]
    [InlineData("faction")]
    [InlineData("battle")]
    [InlineData("hero")]
    [InlineData("guest")]
    [InlineData("carer")]
    [InlineData("from")]
    [InlineData("to")]
    [InlineData("court")]
    [InlineData("stale")]
    [InlineData("kind")]
    public void NoOneCanRewriteASignedAddress(string fault)
    {
        var run = AtCourt();
        var command = Send(run);
        var q = command.Offer;
        var untouched = run.Reload();
        run.Step(fault switch
        {
            "faction" => command with { PlayerId = run.Column.Faction },
            "battle" => command with { Offer = q with { Battle = q.Battle + 1 } },
            "hero" => command with { Offer = q with { Hero = q.Carer } },
            "guest" => command with { Offer = q with { Guest = q.Hero } },
            "carer" => command with { Offer = q with { Carer = q.Guest } },
            "from" => command with { Offer = q with { From = q.To } },
            "to" => command with { Offer = q with { To = q.From } },
            "court" => command with { Offer = q with { Faction = run.Column.Faction } },
            "stale" => command with { Offer = q with { Tick = q.Tick - 1 } },
            _ => command with { Kind = (LetterKind)int.MaxValue },
        });
        untouched.Step();
        Assert.Null(run.World.LetterFor(run.Hero));
        Assert.Equal(untouched.Hash(), run.Hash());
        Assert.Equal(untouched.World.Events.ToArray(), run.World.Events.ToArray());
    }

    [Theory]
    [InlineData("forget")]
    [InlineData("carer")]
    [InlineData("hero")]
    [InlineData("traveller")]
    [InlineData("guest")]
    [InlineData("post")]
    public void TheRequestMustStillBePossibleAtDispatch(string change)
    {
        var run = AtCourt();
        var command = Send(run);
        var guest = Guest(run);
        var carer = Carer(run);
        switch (change)
        {
            case "forget":
                Assert.True(run.World.SoulOf(carer.Id)!.Memories.RemoveAll(
                    m => m.Kind == MemoryKind.KitchenWatchKept && m.Other == run.Hero) > 0);
                break;
            case "carer": carer.HeldBy = guest.Faction; break;
            case "hero": Hero(run).HeldBy = guest.Faction; break;
            case "traveller":
                guest.TravelTo = run.World.LinksOf(guest.Region).First();
                guest.ArriveTick = run.World.Tick + CampaignWorld.TicksPerDay;
                break;
            case "guest": guest.HeldBy = Hero(run).Faction; break;
            case "post": guest.Post = CharacterPost.Drifter; break;
        }
        Assert.Null(run.World.LetterOfferFor(run.Hero));
        run.Step(command);
        Assert.Null(run.World.LetterFor(run.Hero));
    }

    [Theory]
    [InlineData(LetterKind.Private, LetterKind.Petition)]
    [InlineData(LetterKind.Petition, LetterKind.Private)]
    public void OnlyTheFirstOfTwoCompetingSealsCanLeaveTown(LetterKind first, LetterKind second)
    {
        var run = AtCourt();
        var baseline = run.Reload();
        var command = Send(run, first);
        var sim = new Simulation<CampaignWorld>(run.World);
        sim.Submit(command with { Sequence = command.Sequence + 1, Kind = second });
        sim.Submit(command);
        sim.Advance();
        baseline.World.Advance([command]);
        Assert.Equal(first, Letter(run).Kind);
        Assert.Equal(run.Hash(), baseline.Hash());
        Assert.Null(run.World.LetterOfferFor(run.Hero));
    }

    [Theory]
    [InlineData(false, LetterKind.Private)]
    [InlineData(true, LetterKind.Private)]
    [InlineData(false, LetterKind.Petition)]
    [InlineData(true, LetterKind.Petition)]
    public void EachRelayAndTheFinalAnswerSurviveAnIndependentRestart(bool foreign, LetterKind kind)
    {
        var run = AtCourt(foreign);
        var command = Send(run, kind);
        var q = command.Offer;
        run.Step(command);
        var outgoing = Letter(run);
        Assert.Equal((q.Battle, q.Hero, q.Carer, q.Guest, q.From, q.To, q.Faction),
            (outgoing.Battle, outgoing.Hero, outgoing.Carer, outgoing.Guest, outgoing.From, outgoing.To, outgoing.Faction));
        Assert.Equal((kind, LetterStage.Outbound, LetterReply.Pending, 0),
            (outgoing.Kind, outgoing.Stage, outgoing.Reply, outgoing.Amount));
        Assert.Equal(q.Tick + 1, outgoing.Sent);
        Assert.True(outgoing.Due >= q.Tick + CampaignWorld.TicksPerHour);
        Assert.Null(run.World.LetterOfferFor(run.Hero));
        Assert.Null(run.World.LetterFor(q.Guest));
        var stages = new List<LetterStage>();
        int deadline = run.World.Tick + 20 * CampaignWorld.TicksPerDay;
        while (run.World.Tick < deadline && Letter(run).Stage is not (LetterStage.Delivered or LetterStage.Lost))
        {
            var leg = Letter(run);
            stages.Add(leg.Stage);
            Assert.Equal(0, leg.Amount);
            Assert.True(leg.Due > run.World.Tick);
            var replay = run.Reload();
            run.World.ThinkInParallel = false;
            replay.World.ThinkInParallel = true;
            while (run.World.Tick < leg.Due && leg == Letter(run))
            {
                Advance(run);
                Advance(replay);
                Assert.Equal(Letter(run), Letter(replay));
                // Off-screen battles can carry distinct list instances in otherwise identical events.
                Assert.Equal(run.World.Events.Count, replay.World.Events.Count);
                for (int i = 0; i < run.World.Events.Count; i++)
                {
                    var a = run.World.Events[i];
                    var b = replay.World.Events[i];
                    if (a.LandBattle is { } left && b.LandBattle is { } right)
                    {
                        Assert.Equal(left.TechniqueUses, right.TechniqueUses);
                        b = b with { LandBattle = right with { TechniqueUses = left.TechniqueUses } };
                    }
                    Assert.Equal(a, b);
                }
            }
            Assert.NotEqual(leg, Letter(run));
            Assert.Equal(run.Hash(), replay.Hash());
            Assert.Equal(run.Save(), replay.Save());
        }
        Assert.Contains(LetterStage.Returning, stages);
        Assert.Equal(kind == LetterKind.Petition, stages.Contains(LetterStage.Court));
        var delivered = Letter(run);
        Assert.Equal(LetterStage.Delivered, delivered.Stage);
        Assert.True(kind == LetterKind.Petition ? delivered.Reply is LetterReply.Grant or LetterReply.Denied
            : delivered.Reply is LetterReply.Help or LetterReply.Refuse);
        Assert.Null(run.World.LetterOfferFor(run.Hero));
        WorldInvariants.Check(run.World, run.World.Day);
        var restored = run.Reload();
        int now = run.World.Tick;
        run.Step(command with { Tick = now, Offer = q with { Tick = now } });
        restored.Step();
        Assert.Equal(delivered, Letter(run));
        Assert.Equal(restored.Hash(), run.Hash());
    }

    [Fact]
    public void ReloadingAnOlderWorldForgetsTheLetterButKeepsTheFruitReceipt()
    {
        var run = AtCourt();
        var gift = Fruit(run);
        var old = Snapshot(run);
        ulong before = run.Hash();
        run.Step(Send(run));
        Assert.True(Snapshot(run).AsSpan().LastIndexOf("HLT1"u8) > 0);
        run.World.Load(new SimReader(old));
        Assert.Equal(gift, Fruit(run));
        Assert.Null(run.World.LetterFor(run.Hero));
        Assert.Equal(old, Snapshot(run));
        Assert.Equal(before, run.Hash());
    }

    [Fact]
    public void AWorldWithNoLetterBlockIsStillReadableAndHasADifferentHash()
    {
        var run = AtCourt();
        run.Step(Send(run));
        var bytes = Snapshot(run);
        int offset = bytes.AsSpan().LastIndexOf("HLT1"u8);
        Assert.True(offset > 0);
        var copy = run.Reload();
        copy.World.Load(new SimReader(bytes[..offset]));
        Assert.Null(copy.World.LetterFor(run.Hero));
        Assert.Equal(Fruit(run), Fruit(copy));
        Assert.NotEqual(run.Hash(), copy.Hash());
        Assert.Equal(bytes[..offset], Snapshot(copy));
    }

    [Fact]
    public void DuplicateLettersCannotResurrectASecondClaim()
    {
        var run = AtCourt();
        run.Step(Send(run));
        var bytes = Snapshot(run);
        int offset = bytes.AsSpan().LastIndexOf("HLT1"u8);
        Assert.True(offset > 0);
        int length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset + 4));
        var duplicate = new byte[bytes.Length + length];
        bytes.CopyTo(duplicate, 0);
        bytes.AsSpan(offset + 8, length).CopyTo(duplicate.AsSpan(bytes.Length));
        BinaryPrimitives.WriteInt32LittleEndian(duplicate.AsSpan(offset + 4), length * 2);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(duplicate)));
    }

    [Fact]
    public void EvenWhenCarerAndGuestAreNeighboursTheRequestMustActuallyReachThem()
    {
        var run = AtCourt(foreign: false);
        var home = Fruit(run).Home;
        var address = Offer(run);
        Assert.Equal(address.From, address.To);
        Assert.NotEqual(home, address.From);
        run.Step(Send(run));
        var request = Letter(run);
        Assert.Equal((home, address.From), (request.Node, request.Next));
        Assert.True(request.Due >= request.Sent + run.World.TravelTicks(home, address.From));
        Assert.Equal(LetterReply.Pending, request.Reply);
        var route = run.World.Ways[run.World.WayBetween(home, address.From)];
        route.Camp = 1;
        FinishLeg(run);
        Assert.Equal(LetterStage.Lost, Letter(run).Stage);
        Assert.Equal(0, Letter(run).Amount);
        Assert.Null(run.World.LetterMealFor(run.Hero));
        Assert.Equal(Letter(run), Letter(run.Reload()));
    }

    [Fact]
    public void AClosedBorderCannotBeBypassedButAQuietSideRoadCanReplaceACamp()
    {
        var run = AtCourt();
        var world = run.World;
        var q = Offer(run);
        var relay = Fruit(run).Home;
        Assert.Equal((relay, world.TravelTicks(q.From, relay)), world.LetterHop(q.From, q.To));
        Assert.Equal((q.To, world.TravelTicks(relay, q.To)), world.LetterHop(relay, q.To));
        int way = world.WayBetween(relay, q.To);
        world.Ways[way].Camp = 1;
        var alternate = world.LetterHop(relay, q.To);
        Assert.True(alternate.Next >= 0 && alternate.Next != q.To);
        Assert.True(world.LetterRoadOpen(relay, alternate.Next));
        Assert.Equal(world.TravelTicks(relay, alternate.Next), alternate.Duration);
        world.Ways[way].Camp = 0;
        world.SetStance(Hero(run).Faction, Guest(run).Faction, Stance.War);
        Assert.Equal((-1, 0), world.LetterHop(q.From, q.To));
        // A foreign army at the relay also becomes hostile in this snapshot.
        var domestic = AtCourt(foreign: false);
        Assert.True(domestic.World.LetterRoadOpen(Fruit(domestic).Home, Carer(domestic).Region));
    }

    [Fact]
    public void ALetterAlreadyOnTheRoadDoesNotFollowANewAppointment()
    {
        var run = AtCourt();
        run.Step(Send(run));
        FinishLeg(run);
        var address = Letter(run);
        Assert.Equal((LetterStage.Outbound, LetterReply.Pending), (address.Stage, address.Reply));
        Assert.Equal(address.To, address.Next);
        var guest = Guest(run);
        guest.Region = run.World.CapitalOf(guest.Faction);
        Assert.NotEqual(address.To, guest.Region);
        FinishLeg(run);
        Assert.Equal((LetterStage.Lost, LetterReply.Pending, 0),
            (Letter(run).Stage, Letter(run).Reply, Letter(run).Amount));
        Assert.Null(run.World.LetterOfferFor(run.Hero));
    }

    [Theory]
    [InlineData(LetterKind.Private)]
    [InlineData(LetterKind.Petition)]
    public void NewsOfABreachCanChangeTheAnswerOnlyWhenTheLetterIsRead(LetterKind kind)
    {
        var run = AtCourt();
        run.Step(Send(run, kind));
        FinishLeg(run);
        var leg = Letter(run);
        Assert.Equal(LetterReply.Pending, leg.Reply);
        Guest(run).Nemesis = Carer(run).Id;
        Advance(run);
        Assert.Equal(leg, Letter(run));
        FinishLeg(run);
        Assert.Equal((LetterStage.Returning, LetterReply.Refuse), (Letter(run).Stage, Letter(run).Reply));
        FinishTrip(run);
        Assert.Equal((LetterStage.Delivered, LetterReply.Refuse, 0),
            (Letter(run).Stage, Letter(run).Reply, Letter(run).Amount));
        Assert.Null(run.World.LetterMealFor(run.Hero));
    }

    [Fact]
    public void APrivateRemittanceIsPaidOnArrivalAndEntersTheOrdinaryReciprocityLedger()
    {
        var run = AtCourt();
        run.Step(Send(run));
        FinishLeg(run);
        FinishLeg(run);
        Assert.Equal((LetterStage.Returning, LetterReply.Help), (Letter(run).Stage, Letter(run).Reply));
        while (Letter(run).Next != Letter(run).From)
            FinishLeg(run);
        while (run.World.Tick + 1 < Letter(run).Due)
            Advance(run);
        Assert.Equal(0, Letter(run).Amount);
        var guest = Guest(run);
        var carer = Carer(run);
        int beforeGuest = guest.Silver, beforeCarer = carer.Silver;
        int beforeHero = Hero(run).Silver;
        Advance(run);
        var answer = Letter(run);
        Assert.Equal((LetterStage.Delivered, LetterReply.Help), (answer.Stage, answer.Reply));
        Assert.True(answer.Amount > 0);
        Assert.Equal((beforeGuest - answer.Amount, beforeCarer + answer.Amount, beforeHero),
            (guest.Silver, carer.Silver, Hero(run).Silver));
        Assert.Single(run.World.Events, e => e.Kind == CampaignEventKind.PersonalSupport
            && e.CharacterA == carer.Id && e.CharacterB == guest.Id && e.Amount == answer.Amount);
        Assert.Contains(run.World.SoulOf(carer.Id)!.Memories, m => m.Kind == MemoryKind.PersonalSupportReceived
            && m.Other == guest.Id && m.Value == answer.Amount);
        Assert.Contains(run.World.SoulOf(guest.Id)!.Memories, m => m.Kind == MemoryKind.PersonalSupportGiven
            && m.Other == carer.Id && m.Value == answer.Amount);
        var restored = run.Reload();
        Advance(restored);
        Assert.Equal(answer, Letter(restored));
        Assert.DoesNotContain(restored.World.Events, e => e.Kind == CampaignEventKind.PersonalSupport
            && e.CharacterA == carer.Id && e.CharacterB == guest.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReplyCannotSpendTheLastMealOrPayASubstitute(bool carerGone)
    {
        var run = AtCourt();
        run.Step(Send(run));
        while (Letter(run).InTransit && (Letter(run).Stage != LetterStage.Returning || Letter(run).Next != Letter(run).From))
            FinishLeg(run);
        var leg = Letter(run);
        Assert.Equal((LetterStage.Returning, LetterReply.Help), (leg.Stage, leg.Reply));
        while (run.World.Tick + 1 < leg.Due)
            Advance(run);
        if (carerGone)
            Carer(run).HeldBy = Guest(run).Faction;
        else
            Guest(run).Silver = 18;
        int sender = Guest(run).Silver, recipient = Carer(run).Silver;
        Advance(run);
        Assert.Equal((LetterStage.Lost, 0), (Letter(run).Stage, Letter(run).Amount));
        Assert.Equal((sender, recipient), (Guest(run).Silver, Carer(run).Silver));
        Assert.DoesNotContain(run.World.Events, e => e.Kind == CampaignEventKind.PersonalSupport
            && e.CharacterA == leg.Carer && e.CharacterB == leg.Guest);
    }

    private static readonly Lazy<byte[]> Warrant = new(() =>
    {
        var run = AtCourt();
        run.Step(Send(run, LetterKind.Petition));
        FinishTrip(run);
        Assert.True(Letter(run).AwaitingSeal);
        return run.Save();
    });

    private static Session WithWarrant() => PassCommandTests.Load(Warrant.Value);
    private static LetterMeal Meal(Session run) => Assert.IsType<LetterMeal>(run.World.LetterMealFor(run.Hero));
    private static DecideLetterCommand Decision(Session run, bool share = true) => new()
    {
        Tick = run.World.Tick, Sequence = 10, PlayerId = CampaignWorld.HeroPlayerId(run.Hero),
        Letter = Letter(run), Share = share, Meal = share ? Meal(run) : null,
    };

    [Fact]
    public void AKindRulerCanStillDenyAnUnaffordableRequest()
    {
        var run = AtCourt();
        run.Step(Send(run, LetterKind.Petition));
        while (Letter(run).InTransit && (Letter(run).Stage != LetterStage.Court || Letter(run).Next != Letter(run).Court))
            FinishLeg(run);
        var report = Letter(run);
        Assert.Equal((LetterStage.Court, LetterReply.Report), (report.Stage, report.Reply));
        Assert.Equal(run.World.CapitalOf(report.Faction), report.Court);
        while (run.World.Tick + 1 < report.Due)
            Advance(run);
        run.World.Factions[report.Faction].Silver = 0;
        Advance(run);
        Assert.Equal((LetterStage.Returning, LetterReply.Denied), (Letter(run).Stage, Letter(run).Reply));
        FinishTrip(run);
        Assert.Equal((LetterStage.Delivered, LetterReply.Denied), (Letter(run).Stage, Letter(run).Reply));
        Assert.Null(run.World.LetterMealFor(run.Hero));
    }

    [Fact]
    public void ASealAloneFeedsNoOneAndASingleMealDebitsBothPartiesExactlyOnce()
    {
        var run = WithWarrant();
        var command = Decision(run);
        var meal = Meal(run);
        var l = command.Letter;
        Assert.Equal(run.Column.Strength, meal.Portions);
        Assert.True(meal.Portions > 0 && meal.Silver > 0);
        Assert.Equal((0, 0), (l.Amount, l.Portions));
        var declined = run.Reload();
        run.Step(command);
        declined.Step(Decision(declined, share: false));
        var served = Letter(run);
        Assert.Equal((LetterStage.Served, meal.Silver, meal.Portions), (served.Stage, served.Amount, served.Portions));
        Assert.Equal((LetterStage.Returned, 0, 0), (Letter(declined).Stage, Letter(declined).Amount, Letter(declined).Portions));
        Assert.Equal(declined.Column.Food - Fix64.One, run.Column.Food);
        Assert.Equal(declined.World.Factions[l.Faction].Silver - meal.Silver, run.World.Factions[l.Faction].Silver);
        Assert.Equal(declined.World.Factions[l.Sponsor].Silver, run.World.Factions[l.Sponsor].Silver);
        var before = declined.World.CityAt(l.From)!;
        var after = run.World.CityAt(l.From)!;
        Assert.Equal(before.Coffer + 100L * meal.Silver, after.Coffer);
        Assert.Equal(before.Stock[meal.Commodity] + (long)meal.Portions * CampaignWorld.SoldierGrain, after.Stock[meal.Commodity]);
        Assert.Equal((Hero(declined).Silver, Guest(declined).Silver, Carer(declined).Silver),
            (Hero(run).Silver, Guest(run).Silver, Carer(run).Silver));
        foreach (var branch in new[] { run, declined })
        {
            Assert.Null(branch.World.LetterMealFor(branch.Hero));
            var control = branch.Reload();
            int tick = branch.World.Tick;
            branch.Step(command with { Tick = tick, Meal = meal with { Tick = tick } });
            control.Step();
            Assert.Equal(control.Hash(), branch.Hash());
            WorldInvariants.Check(branch.World, branch.World.Day);
        }
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("letter")]
    [InlineData("issuer")]
    [InlineData("commodity")]
    [InlineData("army")]
    [InlineData("portions")]
    [InlineData("silver")]
    [InlineData("stale")]
    [InlineData("missing")]
    [InlineData("ambiguous")]
    public void TheSealOnlyWorksForTheActualMealShownToThisHero(string fault)
    {
        var run = WithWarrant();
        var untouched = run.Reload();
        var command = Decision(run);
        var meal = Meal(run);
        run.Step(fault switch
        {
            "owner" => command with { PlayerId = run.Column.Faction },
            "letter" => command with { Letter = command.Letter with { Guest = run.Hero } },
            "issuer" => command with { Letter = command.Letter with { Issuer = run.Hero } },
            "commodity" => command with { Meal = meal with { Commodity = int.MaxValue } },
            "army" => command with { Meal = meal with { Army = run.Victor.Id } },
            "portions" => command with { Meal = meal with { Portions = 0 } },
            "silver" => command with { Meal = meal with { Silver = int.MaxValue } },
            "stale" => command with { Meal = meal with { Tick = meal.Tick - 1 } },
            "missing" => command with { Meal = null },
            _ => command with { Share = false },
        });
        untouched.Step();
        Assert.True(Letter(run).AwaitingSeal);
        Assert.Equal(untouched.Hash(), run.Hash());
    }

    [Theory]
    [InlineData("war")]
    [InlineData("defection")]
    [InlineData("arrest")]
    public void TheLastMomentCanInvalidateTheWarrantWithoutChargingEitherSide(string change)
    {
        var run = WithWarrant();
        var command = Decision(run);
        var l = command.Letter;
        switch (change)
        {
            case "war": run.World.SetStance(l.Sponsor, l.Faction, Stance.War); break;
            case "defection": Guest(run).Faction = l.Sponsor; break;
            case "arrest": run.World.CharacterById(l.Issuer)!.HeldBy = l.Sponsor; break;
        }
        Assert.Null(run.World.LetterMealFor(run.Hero));
        var food = run.Column.Food;
        int purse = run.World.Factions[l.Faction].Silver;
        run.Step(command);
        Assert.Equal(LetterStage.Expired, Letter(run).Stage);
        Assert.Equal((food, purse), (run.Column.Food, run.World.Factions[l.Faction].Silver));
    }

    [Fact]
    public void ADayOfArmyFoodAndAnUnspentTreasuryAreBothRequired()
    {
        var run = WithWarrant();
        var meal = Meal(run);
        var command = Decision(run);
        int court = Letter(run).Faction;
        int purse = run.World.Factions[court].Silver;
        run.World.Factions[court].Silver = meal.Silver - 1;
        Assert.Null(run.World.LetterMealFor(run.Hero));
        run.World.Factions[court].Silver = purse;
        run.Column.Food = Fix64.FromFraction(1, 2);
        Assert.Null(run.World.LetterMealFor(run.Hero));
        run.Step(command);
        Assert.True(Letter(run).AwaitingSeal);
        Assert.Equal(purse, run.World.Factions[court].Silver);
    }

    [Fact]
    public void TheThreeDayClockRunsFromTheReplyAndSurvivesSavingOnItsLastTick()
    {
        var run = WithWarrant();
        int until = Letter(run).Tick + CampaignWorld.LetterSealDays * CampaignWorld.TicksPerDay;
        while (run.World.Tick < until - 1)
            Advance(run);
        Assert.True(Letter(run).AwaitingSeal);
        var stalled = run.Reload();
        run.Step(Decision(run, share: false));
        Advance(stalled);
        Assert.Equal((LetterStage.Returned, until), (Letter(run).Stage, Letter(run).Tick));
        Assert.Equal((LetterStage.Expired, until), (Letter(stalled).Stage, Letter(stalled).Tick));
        Assert.Null(stalled.World.LetterMealFor(stalled.Hero));
        stalled.Reload();
    }

    [Fact]
    public void ASealedWarrantLostOnItsLastRoadCannotBeRestoredAsAnApproval()
    {
        var run = AtCourt();
        run.Step(Send(run, LetterKind.Petition));
        while (Letter(run).InTransit && (Letter(run).Stage != LetterStage.Returning || Letter(run).Next != Letter(run).From))
            FinishLeg(run);
        var leg = Letter(run);
        Assert.Equal((LetterStage.Returning, LetterReply.Grant), (leg.Stage, leg.Reply));
        Assert.True(leg.Issuer >= 0);
        while (run.World.Tick + 1 < leg.Due)
            Advance(run);
        var world = run.World;
        world.Ways[world.WayBetween(leg.Node, leg.Next)].Camp = 1;
        Advance(run);
        var lost = Letter(run);
        Assert.Equal((LetterStage.Lost, LetterReply.Pending, -1), (lost.Stage, lost.Reply, lost.Issuer));
        var restored = run.Reload();
        Assert.Null(restored.World.LetterMealFor(run.Hero));
        Assert.Null(restored.World.LetterOfferFor(run.Hero));
        Assert.Equal(lost, Letter(restored));
    }

    [Theory]
    [InlineData(0, int.MaxValue)] // No matching fruit receipt.
    [InlineData(1, -1)] // Missing destination.
    [InlineData(2, int.MaxValue)] // Unknown court.
    [InlineData(3, int.MaxValue)] // Unknown request.
    [InlineData(4, (int)LetterStage.Delivered)] // No answer has returned.
    [InlineData(5, (int)LetterReply.Help)] // No one has read it yet.
    [InlineData(7, int.MaxValue)] // Unknown next stop.
    [InlineData(8, 0)] // Already overdue.
    [InlineData(9, 32400)] // Predates the gift.
    [InlineData(10, int.MaxValue)] // The last transition is in the future.
    [InlineData(11, 1)] // Cash cannot travel with a request.
    [InlineData(12, 0)] // A private note never goes to court.
    [InlineData(13, 0)] // No one has granted a warrant.
    [InlineData(15, 100)] // No meals have been served.
    [InlineData(16, 1)] // The letter already started with the carer.
    public void AContradictoryRecordCannotGrantMoneyOrMoveTheMessenger(int field, int value)
    {
        var run = AtCourt();
        run.Step(Send(run));
        var bytes = Snapshot(run);
        int tag = bytes.AsSpan().LastIndexOf("HLT1"u8);
        Assert.True(tag > 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(tag + (field + 2) * sizeof(int)), value);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(bytes)));
    }

    [Fact]
    public void TheDomesticWarrantOnlyOpensTheKitchenAfterTheHeroMarchesToTheCarer()
    {
        var run = AtCourt(foreign: false);
        run.Step(Send(run, LetterKind.Petition));
        FinishLeg(run);
        var local = Letter(run);
        Assert.Equal((LetterStage.Outbound, false, local.From, local.From, CampaignWorld.TicksPerHour),
            (local.Stage, local.Collecting, local.Node, local.Next, local.Due - local.Tick));
        FinishTrip(run);
        var letter = Letter(run);
        Assert.True(letter.AwaitingSeal);
        Assert.NotEqual(letter.From, run.Column.Node);
        Assert.Null(run.World.LetterMealFor(run.Hero));
        run.Step(new ArmyMoveCommand
        {
            Tick = run.World.Tick, Sequence = 10, PlayerId = CampaignWorld.HeroPlayerId(run.Hero),
            ArmyId = run.Column.Id, Target = run.World.RegionData(letter.From).Id,
        });
        Assert.Null(run.World.LetterMealFor(run.Hero));
        int deadline = letter.Tick + CampaignWorld.LetterSealDays * CampaignWorld.TicksPerDay;
        while (run.World.Tick < deadline && run.World.LetterMealFor(run.Hero) == null)
            Advance(run);
        Assert.Equal(letter.From, run.Column.Node);
        Assert.True(Letter(run).AwaitingSeal);
        var meal = Meal(run);
        run.Step(Decision(run) with { Sequence = 11 });
        Assert.Equal((LetterStage.Served, meal.Portions), (Letter(run).Stage, Letter(run).Portions));
        Assert.Equal(Letter(run), Letter(run.Reload()));
    }

    [Fact]
    public void TheDomesticCollectorCannotBeSkippedByEditingOneBit()
    {
        var run = AtCourt(foreign: false);
        run.Step(Send(run));
        var leg = Letter(run);
        Assert.True(leg.Collecting);
        var bytes = Snapshot(run);
        int tag = bytes.AsSpan().LastIndexOf("HLT1"u8);
        Assert.True(tag > 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(tag + (16 + 2) * sizeof(int)), 0);
        Assert.Throws<InvalidDataException>(() => run.World.Load(new SimReader(bytes)));
    }
}
