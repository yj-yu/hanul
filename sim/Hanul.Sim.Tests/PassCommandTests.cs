using System.Buffers.Binary;
using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class PassCommandTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<(byte[] Save, int Winner, BattleResultCommand Withdrawal)> Pass = new(ReachPass);

    [Fact]
    public void TheSecondPledgeReturnsAllThirtyThreeWithoutLosingTheSixEarlierWounds()
    {
        var run = AtPass();
        var world = run.World;
        Assert.Equal(33, run.Column.Strength);
        Assert.Equal(45, run.Victor.Strength);
        var before = Assert.IsType<KitchenVisit>(world.KitchenVisitFor(run.Hero));
        Assert.Equal(KitchenVisitStage.Word, before.Stage);
        run.Withdraw();
        Assert.Empty(world.PendingBattles);
        Assert.Equal((33, before.From), (run.Column.Strength, run.Column.EdgeTo));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BattlePledgeKept && e.CharacterA == run.Hero);
        var after = Assert.IsType<KitchenVisit>(world.KitchenVisitFor(run.Hero));
        Assert.Equal((before.From, before.Witness, 6), (after.To, after.Visitor, after.Wounded));
        Assert.Equal(0, Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(run.Hero)).Wounded);
    }

    [Fact]
    public void AnUnsignedWithdrawalDoesNotGiveTheVictorAPassOrder()
    {
        var run = AtPass();
        run.Step(Pass.Value.Withdrawal with { Pledge = null });
        Assert.Empty(run.World.PendingBattles);
        Assert.Null(run.World.LastPassCommand(run.Hero));
        Assert.Null(run.World.FieldKitchenFor(run.Hero));
    }

    [Fact]
    public void ALegacySnapshotKeepsTheOpenKitchenWithoutInventingAnEnemyOrder()
    {
        var run = AtPass();
        run.Withdraw();
        var writer = new SimWriter();
        run.World.Save(writer);
        int extension = writer.WrittenMemory.Span.LastIndexOf("PSS1"u8);
        Assert.True(extension > 0);
        var old = writer.WrittenMemory[..extension];
        var legacy = AtPass();
        legacy.World.Load(new SimReader(old));
        Assert.Null(legacy.World.LastPassCommand(run.Hero));
        Assert.Equal(run.World.FieldKitchenFor(run.Hero), legacy.World.FieldKitchenFor(run.Hero));
        Assert.NotEqual(run.Hash(), legacy.Hash());
        var saved = new SimWriter();
        legacy.World.Save(saved);
        Assert.Equal(old.ToArray(), saved.ToArray());

        // A present but contradictory block must not be accepted as an older save.
        byte[] corrupt = writer.ToArray();
        int winnerOffset = extension + 3 * sizeof(int); // Tag, byte length, battle id.
        BinaryPrimitives.WriteInt32LittleEndian(corrupt.AsSpan(winnerOffset), run.Column.Id);
        Assert.Throws<InvalidDataException>(() => legacy.World.Load(new SimReader(corrupt)));
    }

    [Theory]
    [InlineData(FieldKitchenChoice.Keep, PassOrder.Pursue)]
    [InlineData(FieldKitchenChoice.Share, PassOrder.Hold)]
    public void TheVictorRespondsToTheSecondMealOnlyAfterTheOfferCloses(FieldKitchenChoice meal, PassOrder expected)
    {
        var run = AtPass();
        var pass = Assert.Single(run.World.PendingBattles);
        run.Withdraw();
        var order = run.Order;
        Assert.Equal(PassOrder.Deciding, order.Order);
        Assert.Equal((run.Victor.Id, run.Victor.General, run.Column.Id, run.Hero),
            (order.Winner, order.General, order.Loser, order.Commander));
        Assert.Equal((pass.Region, run.Column.EdgeTo, pass.Id), (order.Region, order.Refuge, order.Battle));
        var resumed = run.Reload();
        foreach (var side in new[] { run, resumed })
        {
            var food = side.Column.Food;
            side.Serve(meal);
            Assert.Empty(side.Decisions);
            Assert.Equal(PassOrder.Deciding, side.Order.Order);
            Assert.Equal(meal == FieldKitchenChoice.Share ? side.Column.Strength : 0, side.Order.Grain);
            Assert.Equal(meal == FieldKitchenChoice.Share ? food - Fix64.One : food, side.Column.Food);
            side.Step();
            var decision = Assert.Single(side.Decisions);
            Assert.Equal((side.Victor.Faction, side.Victor.Id, pass.Id), (decision.PlayerId, decision.ArmyId, decision.Battle));
            Assert.Equal(expected, side.Order.Order);
            Assert.Equal(expected == PassOrder.Hold ? PassReason.Grain : PassReason.Advantage, side.Order.Reason);
            Assert.Equal(side.Order, side.World.PassCommandAgainst(side.Hero));
            Assert.Equal(expected == PassOrder.Pursue ? order.Refuge : order.Region, side.Victor.EdgeTo);
            Assert.Equal(-1, side.Victor.Pursuing); // No tracking the hero beyond the declared refuge.
            if (expected == PassOrder.Hold)
                Assert.Empty(side.Victor.Path);
        }
        Assert.Equal(run.Hash(), resumed.Hash());
        var decided = run.Reload();
        run.Step();
        decided.Step();
        Assert.Empty(run.Decisions);
        Assert.Equal(run.Hash(), decided.Hash());
    }

    [Theory]
    [InlineData(FieldKitchenChoice.Keep, false)]
    [InlineData(FieldKitchenChoice.Share, true)]
    public void TheFirstOpponentAndOwnershipOfThePassDependOnTheOrder(FieldKitchenChoice choice, bool holds)
    {
        var run = AfterDecision(choice);
        var order = run.Order;
        var world = run.World;
        int originalOwner = world.Regions[order.Region].Owner;
        int limit = world.Tick + CampaignWorld.TicksPerDay;
        while (world.PendingBattles.Count == 0 && world.Tick < limit)
            run.Step();
        var encounter = Assert.Single(world.PendingBattles);
        Assert.Equal(holds ? order.Region : order.Refuge, encounter.Region);
        Assert.True(encounter.ArmyA == order.Winner || encounter.ArmyB == order.Winner);
        var opponent = world.ArmyById(encounter.ArmyA == order.Winner ? encounter.ArmyB : encounter.ArmyA)!;
        Assert.NotEqual(order.Loser, opponent.Id);
        Assert.Equal(holds, opponent.Militia);
        Assert.Equal(holds ? 22 : 190, opponent.Strength);
        var report = world.LastPassCommand(run.Hero) ?? throw new InvalidOperationException("Missing clash report.");
        Assert.Equal((PassFinish.Clash, opponent.Id, opponent.Strength), (report.Finish, report.Opponent, report.Opposed));
        Assert.Equal(holds, world.PassCommandFor(order.Winner).HasValue);
        run.Reload();

        int completed = 0;
        while (world.Tick < limit && world.Regions[order.Region].Owner == originalOwner)
        {
            run.StepCampaign();
            completed += world.Events.Count(e => e.Kind == CampaignEventKind.KitchenWatchFinished && e.CharacterA == run.Hero);
            if (holds && world.PassCommandFor(order.Winner).HasValue)
                Assert.Null(world.MissionOf(order.General));
            if (!holds && completed > 0)
                break;
        }
        Assert.Equal(1, completed);
        Assert.Equal(holds ? run.Victor.Faction : originalOwner, world.Regions[order.Region].Owner);
        var remembered = run.Reload().World.LastPassCommand(run.Hero) ?? throw new InvalidOperationException("Lost clash report.");
        Assert.Equal((report.Opponent, report.Opposed), (remembered.Opponent, remembered.Opposed));
        Assert.Equal(holds ? PassFinish.Secured : PassFinish.Lost, remembered.Finish);
        if (!holds)
            Assert.Equal((-1, -1), (remembered.Exile, remembered.Shelter));
        Assert.Null(world.PassCommandFor(order.Winner));
    }

    [Fact]
    public void TheMostSkilledHouseholderDisplacedByTheSackTravelsToTheFerry()
    {
        var run = AfterDecision(FieldKitchenChoice.Share);
        var world = run.World;
        var order = run.Order;
        while (world.Tick < 4575) // The militia's second stand, immediately before the sack.
            run.StepCampaign();
        Assert.Equal(order.Region, Assert.Single(world.PendingBattles).Region);
        Assert.Equal((-1, -1), (run.Order.Exile, run.Order.Shelter));
        var manor = Assert.IsType<Manor>(world.ManorAt(order.Region));
        var households = manor.People.ToArray();
        int previousPeople = world.People.Count;
        var replay = run.Reload();
        run.StepCampaign();
        replay.StepCampaign();
        Assert.Equal(run.Hash(), replay.Hash());

        var report = Assert.IsType<PassCommand>(world.LastPassCommand(run.Hero));
        Assert.Equal((PassFinish.Secured, order.Refuge), (report.Finish, report.Shelter));
        var displaced = households.Where(h => manor.CommonerById(h.Id) is null).ToArray();
        Assert.Equal(new[] { 9, 10, 11 }, displaced.Select(h => h.Id));
        var leader = displaced.MaxBy(h => h.Talents)!;
        Assert.Equal((9, "흰", "별새벽", 12, 12, 12),
            (leader.Id, leader.FamilyName, leader.GivenName, leader.Brawn, leader.Craft, leader.Wits));
        var traveller = Assert.IsType<Character>(world.CharacterById(report.Exile));
        Assert.Equal(traveller.Id, Assert.Single(world.People.Skip(previousPeople)).Id);
        Assert.Equal((leader.FamilyName, leader.GivenName, leader.BirthDay, leader.Sex),
            (traveller.FamilyName, traveller.GivenName, traveller.BirthDay, traveller.Sex));
        Assert.Equal((CharacterPost.Drifter, -1, order.Region, order.Refuge),
            (traveller.Post, traveller.Faction, traveller.Region, traveller.TravelTo));

        int arrival = traveller.ArriveTick;
        Assert.True(arrival > world.Tick);
        var onRoad = run.Reload();
        while (world.Tick <= arrival)
        {
            run.StepCampaign();
            onRoad.StepCampaign();
        }
        Assert.Equal(run.Hash(), onRoad.Hash());
        var arrived = onRoad.Reload().World;
        Assert.Equal(report, arrived.LastPassCommand(run.Hero));
        var resident = Assert.IsType<Character>(arrived.CharacterById(report.Exile));
        Assert.Equal((order.Refuge, -1, -1), (resident.Region, resident.TravelTo, resident.ArriveTick));
        Assert.Null(arrived.ManorAt(order.Region)!.CommonerById(leader.Id));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void TheSameEveningHasADifferentAnswerAfterTwoRealConversations(bool talk, bool joins)
    {
        var (run, invite) = InviteExile(talk);
        var world = run.World;
        var guest = world.CharacterById(invite.CharacterId)!;
        var hero = world.CharacterById(run.Hero)!;
        Assert.Equal(joins, guest.Follows == hero.Id);
        Assert.Equal(joins ? 15 : 57, hero.Silver);
        Assert.Equal(joins ? "post" : "wait", world.CompanionObstacle(hero, guest));
        var replay = run.Reload();
        run.Step(invite with { Tick = world.Tick, Sequence = 6 });
        replay.Step();
        Assert.Equal(replay.Hash(), run.Hash());
    }

    internal static (Session Run, HireCompanionCommand Invitation) InviteExile(bool talk)
    {
        var run = AfterDecision(FieldKitchenChoice.Share);
        while (run.World.Tick < 5527)
            run.StepCampaign();
        int id = Assert.IsType<PassCommand>(run.World.LastPassCommand(run.Hero)).Exile;
        int player = CampaignWorld.HeroPlayerId(run.Hero);
        Assert.Equal(57, run.World.CharacterById(run.Hero)!.Silver);
        foreach (string interaction in new[] { "chat", "share_drink" })
        {
            int until = run.World.Tick + CampaignWorld.InteractionHours * CampaignWorld.TicksPerHour;
            if (talk)
            {
                run.Step(new InteractCommand
                {
                    Tick = run.World.Tick, PlayerId = player, Sequence = 4,
                    Target = id, Interaction = ContentId.Parse("core:interaction/" + interaction),
                });
                Assert.Equal(until, run.World.LifeOf(run.Hero)!.BusyUntil);
                run = run.Reload();
            }
            while (run.World.Tick < until)
                run.StepCampaign();
        }
        var world = run.World;
        var guest = world.CharacterById(id)!;
        var hero = world.CharacterById(run.Hero)!;
        Assert.Equal(6127, world.Tick);
        Assert.Null(world.CompanionObstacle(hero, guest));
        Assert.Equal(talk ? 64 : 58, world.CompanionChance(hero, guest));
        Assert.Equal(38, world.HireFee(hero, guest));
        var invite = new HireCompanionCommand { Tick = world.Tick, PlayerId = player, Sequence = 5, CharacterId = id };
        run.Step(invite);
        return (run, invite);
    }

    [Fact]
    public void DoublingBackToCoverThePassCostsTheSixWoundedTheirNightOfCare()
    {
        var run = AfterDecision(FieldKitchenChoice.Share);
        var order = run.Order;
        Assert.Equal(PassOrder.Hold, order.Order);
        var visit = Assert.IsType<KitchenVisit>(run.World.KitchenVisitFor(run.Hero));
        Assert.Equal(6, visit.Wounded);
        int owner = run.World.Regions[order.Region].Owner;
        run.TurnBack();
        Assert.Null(run.World.KitchenVisitFor(run.Hero));
        Assert.Single(run.World.Events, e => e.Kind == CampaignEventKind.KitchenVisitMissed
            && e.CharacterA == run.Hero && e.CharacterB == visit.Visitor && e.Region == visit.To);

        // The same approach without the returning company calls up 22 militia.
        run = run.Reload();
        while (run.Victor.Node != order.Region && run.World.Tick < order.Until)
        {
            run.Step();
            Assert.Empty(run.World.PendingBattles);
        }
        Assert.Equal(order.Region, run.Column.Node);
        Assert.Equal(order.Region, run.Victor.Node);
        Assert.Equal(owner, run.World.Regions[order.Region].Owner);
        Assert.Equal(-1, run.Order.Opponent);
        Assert.Equal((-1, -1), (run.Order.Exile, run.Order.Shelter));
        Assert.Null(run.World.KitchenVisitFor(run.Hero));
    }

    [Fact]
    public void OneTickOfDelayDeterminesWhetherTheMilitiaMustStandAlone()
    {
        var early = AfterDecision(FieldKitchenChoice.Share);
        while (early.World.Tick < 1917)
            early.Step();
        var late = early.Reload();
        late.Step();
        early.TurnBack();
        late.TurnBack();
        foreach (var run in new[] { early, late })
        {
            while (run.World.Tick <= 2774)
                run.Step();
            Assert.Null(run.World.KitchenVisitFor(run.Hero));
        }
        Assert.Empty(early.World.PendingBattles);
        Assert.Equal(early.Order.Region, early.Column.Node);
        Assert.Equal(-1, early.Order.Opponent);
        Assert.Equal(-1, late.Column.Node);
        Assert.Equal(late.Order.Region, Assert.Single(late.World.PendingBattles).Region);
        Assert.True(late.World.ArmyById(late.Order.Opponent)!.Militia);
        Assert.Equal(22, late.Order.Opposed);
    }

    [Fact]
    public void APlayerCourtWithoutAnAdvisorLetsTheOfferLapse()
    {
        var run = AtPass();
        run.Withdraw();
        run.Serve(FieldKitchenChoice.Keep);
        var pending = run.Order;
        while (run.World.Tick < pending.Until)
            run.World.Advance([]);
        Assert.Null(run.World.PassCommandFor(pending.Winner));
        Assert.Null(run.Reload().World.LastPassCommand(run.Hero));
    }

    [Fact]
    public void IgnoringTheKitchenDoesNotFeedTheTownOrLeaveTheVictorWaitingForever()
    {
        var run = AtPass();
        run.Withdraw();
        int limit = run.World.Tick + CampaignWorld.TicksPerHour;
        while (run.World.FieldKitchenFor(run.Hero) is not null && run.World.Tick < limit)
        {
            run.Step();
            Assert.Empty(run.Decisions);
        }
        Assert.Null(run.World.FieldKitchenFor(run.Hero));
        run.Step();
        Assert.Single(run.Decisions);
        Assert.Equal(PassOrder.Pursue, run.Order.Order);
    }

    [Theory]
    [InlineData("general")]
    [InlineData("ruler")]
    [InlineData("hunger")]
    public void TheVictorCannotActOnBehalfOfAPlayerOrWithoutFood(string reason)
    {
        var run = AtPass();
        if (reason == "hunger")
            run.Victor.Food = Fix64.One;
        else
        {
            int person = reason == "general" ? run.Victor.General : run.World.RulerOf(run.Victor.Faction)!.Id;
            run.World.Advance([new ClaimHeroCommand
            {
                Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(person), Sequence = 0, CharacterId = person,
            }]);
            Assert.True(run.World.IsHero(person));
        }
        run.Step(Pass.Value.Withdrawal with { Tick = run.World.Tick });
        Assert.Null(run.World.PassCommandFor(run.Victor.Id));
        Assert.Null(run.World.PassCommandAgainst(run.Hero));
    }

    [Fact]
    public void AManualOrUndelegatedArmyDoesNotIssueAnAutomaticDecision()
    {
        var run = AtPass();
        run.Withdraw();
        run.Serve(FieldKitchenChoice.Keep);
        int faction = run.Victor.Faction;
        int army = run.Victor.Id;
        var court = new CampaignAi(faction, faction);
        var advisor = CampaignAi.ForDelegated(faction, faction);
        Assert.Empty(court.Think(run.World, new HashSet<int> { army }).OfType<PassDecisionCommand>());
        Assert.Empty(advisor.Think(run.World).OfType<PassDecisionCommand>());
        Assert.Single(court.Think(run.World).OfType<PassDecisionCommand>());
        run.Victor.Delegated = true;
        Assert.Single(advisor.Think(run.World).OfType<PassDecisionCommand>());
    }

    [Theory]
    [InlineData("premature")]
    [InlineData("enemy")]
    [InlineData("stale")]
    public void AnInvalidOrderIsEquivalentToNoOrder(string fault)
    {
        var run = AtPass();
        run.Withdraw();
        if (fault != "premature")
            run.Serve(FieldKitchenChoice.Keep);
        var untouched = run.Reload();
        var order = run.Order;
        run.World.Advance([new PassDecisionCommand
        {
            Tick = run.World.Tick, PlayerId = fault == "enemy" ? run.Column.Faction : run.Victor.Faction,
            Sequence = 9, ArmyId = run.Victor.Id, Battle = fault == "stale" ? order.Battle - 1 : order.Battle,
        }]);
        untouched.World.Advance([]);
        Assert.Equal(untouched.Hash(), run.Hash());
        Assert.Equal(PassOrder.Deciding, run.Order.Order);
    }

    [Fact]
    public void AManualHaltTakesPrecedenceOverTheCourtsPendingOrder()
    {
        var run = AtPass();
        run.Withdraw();
        run.Serve(FieldKitchenChoice.Keep);
        int army = run.Victor.Id;
        int faction = run.Victor.Faction;
        run.Victor.Delegated = true;
        var queued = Assert.Single(CampaignAi.ForDelegated(faction, faction)
            .Think(run.World).OfType<PassDecisionCommand>());
        var halt = new ArmyHaltCommand { Tick = run.World.Tick, PlayerId = faction, ArmyId = army, Sequence = 1 };
        Assert.True(halt.Sequence < queued.Sequence);
        run.World.Advance([halt, queued]);
        Assert.Null(run.World.PassCommandFor(army));
        Assert.Null(run.Reload().World.PassCommandAgainst(run.Hero));
        Assert.Equal(-1, run.Victor.Pursuing);
    }

    private static CampaignSaveHeader Header(int hero, int tick) => new(CampaignSetup.BorderWarScenario.Value,
        "core:culture/hanmoe", "core:culture/cheonwon", 7, -1, hero, Content.Value.Version, "Maenaru", "", "", tick);

    // Recreate the campaign behind the playable third slot without checking in a binary save.
    private static (byte[], int, BattleResultCommand) ReachPass()
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header(-1, 0)).AtMaenaru());
        int ferry = world.RegionIndexOf(ContentId.Parse("core:region/maenaru"));
        Army column = world.Armies.Single(a => a.Faction == 0 && a.Node == ferry);
        int hero = column.General;
        var run = new Session(world, hero);
        int player = CampaignWorld.HeroPlayerId(hero);
        run.Step(new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero, Needs = true });
        var first = Assert.Single(world.PendingBattles);
        var drawn = CampaignBattles.FightHeadless(world, first, 12000, -1, 0,
            pledge: new PledgeChoice(column.Id, BattlePledge.Victory));
        Assert.Equal(BattleOutcome.Draw, drawn.Winner);
        run.Step(drawn);
        Assert.Null(world.PassCommandFor(first.ArmyB));
        var meal = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(hero));
        run.Step(new FieldKitchenCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = meal, Choice = FieldKitchenChoice.Share,
        });
        while (world.Tick < CampaignWorld.TicksPerDay && world.PendingBattles.Count == 0)
            run.Step();
        var battle = Assert.Single(world.PendingBattles);
        Assert.Equal(world.RegionIndexOf(ContentId.Parse("core:region/baramjae")), battle.Region);
        Assert.Equal(column.Id, battle.ArmyA);
        var pledge = new PledgeChoice(column.Id, BattlePledge.Homecoming);
        Assert.Equal(25, Assert.IsType<PledgeOffer>(world.PledgeFor(battle, pledge)).Required);

        // Issue a real extraction order to every squad. Keep the opponent under its normal field AI.
        ulong seed = CampaignBattles.SeedFor(world.Seed, battle);
        var setup = CampaignBattles.Setup(world, battle, seed, pledge: pledge);
        var field = BattleWorld.Create(setup);
        var enemy = new BattleAi(1, 1, seed ^ 0xB2);
        var fight = new Simulation<BattleWorld>(field);
        foreach (var squad in field.Squads.Where(s => s.Side == 0))
            fight.Submit(new SquadOrderCommand
            {
                Tick = field.Tick, PlayerId = 0, Sequence = squad.Id, SquadId = squad.Id, Order = SquadOrderKind.Extract,
            });
        while (!field.IsOver && field.Tick < BattleWorld.StalemateTicks)
        {
            foreach (var order in enemy.Think(field))
                fight.Submit(order);
            fight.Advance();
        }
        Assert.True(field.IsOver);
        Assert.Equal(1, field.Winner);
        Assert.Equal(33, field.Squads.Where(s => s.Side == 0).Sum(s => s.Fled));
        var outcome = CampaignBattles.Outcome(field, setup.Armies[0].Squads.Count) with { Pledge = pledge };
        return (run.Save(), battle.ArmyB, CampaignBattles.ResultCommand(world, battle, outcome, -1, 1));
    }

    private static Session AtPass() => Load(Pass.Value.Save);

    private static Session AfterDecision(FieldKitchenChoice choice)
    {
        var run = AtPass();
        run.Withdraw();
        run.Serve(choice);
        run.Step();
        return run;
    }

    internal static Session Load(byte[] bytes)
    {
        var resumed = CampaignSaveFile.Restore(Content.Value, bytes);
        return new Session(resumed.World, resumed.Header.HeroId);
    }

    internal sealed class Session(CampaignWorld world, int hero)
    {
        private readonly Simulation<CampaignWorld> _simulation = new(world);
        private readonly CampaignAi[] _courts = Enumerable.Range(0, world.Factions.Count).Select(i => new CampaignAi(i, i)).ToArray();
        private readonly BandsAi _bands = new(hero);

        public CampaignWorld World => _simulation.World;
        public int Hero { get; } = hero;
        public Army Column => World.ArmyById(Pass.Value.Withdrawal.Pledge!.Value.Army)!;
        public Army Victor => World.ArmyById(Pass.Value.Winner)!;
        public PassCommand Order => Assert.IsType<PassCommand>(World.PassCommandFor(Victor.Id));
        public IEnumerable<PassDecisionCommand> Decisions => _simulation.LastCommands.OfType<PassDecisionCommand>();

        public void Withdraw() => Step(Pass.Value.Withdrawal);

        public void TurnBack() => Step(new ArmyMoveCommand
        {
            Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(Hero), Sequence = 3,
            ArmyId = Column.Id, Target = World.RegionData(Order.Region).Id,
        });

        public void StepCampaign() => Step(World.PendingBattles.FirstOrDefault() is { } battle
            ? CampaignBattles.FightHeadless(World, battle, 12000, -1, battle.Id) : null);

        public void Serve(FieldKitchenChoice choice) => Step(new FieldKitchenCommand
        {
            Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(Hero), Sequence = 2,
            Offer = Assert.IsType<FieldKitchenOffer>(World.FieldKitchenFor(Hero)), Choice = choice,
        });

        public Session Reload()
        {
            var bytes = Save();
            var copy = Load(bytes);
            Assert.Equal(bytes, copy.Save());
            Assert.Equal(Hash(), copy.Hash());
            return copy;
        }

        public void Step(SimCommand? command = null)
        {
            World.ClearEvents();
            if (command is not null)
                _simulation.Submit(command);
            foreach (var court in _courts)
                foreach (var order in court.Think(World))
                    _simulation.Submit(order);
            foreach (var order in _bands.Think(World))
                _simulation.Submit(order);
            _simulation.Advance();
        }

        public byte[] Save() => CampaignSaveFile.Write(Header(Hero, World.Tick), new CampaignSaveExtras([], []), World);

        public ulong Hash()
        {
            var hasher = new StateHasher();
            World.WriteHash(hasher);
            return hasher.Finish();
        }
    }
}
