using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class KitchenVisitTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<byte[]> Opening = new(() => AtTheFerry(unhurt: false));
    private static readonly Lazy<byte[]> Victory = new(() => AtTheFerry(unhurt: false, BattlePledge.Victory));

    [Fact]
    public void AnImmediateReturnLetsTheGovernorOpenTheHallAndKeepWatch()
    {
        var (world, offer, courts) = VictoryMeal();
        int hero = offer.Commander;
        var visit = AtStage(world, hero, KitchenVisitStage.Word);
        ulong before = Hash(world);
        Assert.True(world.OffersKitchenShelter(visit));
        Assert.Equal(before, Hash(world));

        courts.Step(ReturnToFerry(world, offer));
        Army column = world.ArmyById(offer.Army)!;
        Assert.Equal((ArmyState.Marching, offer.Region), (column.State, column.EdgeTo));
        var atHall = AtStage(world, hero, KitchenVisitStage.Waiting);
        Assert.Equal((offer.Witness, offer.Region, offer.Region), (atHall.Visitor, atHall.From, atHall.To));
        Assert.False(world.OffersKitchenShelter(visit));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.KitchenWatchStarted);

        // The turn takes a tick on the road. Reload there, and again at the bedside.
        var resumed = Reload(world, hero);
        var resumedCourts = new Courts(resumed, hero);
        courts.Step();
        resumedCourts.Step();
        Assert.Equal(Hash(world), Hash(resumed));
        Assert.Equal((ArmyState.Idle, offer.Region), (column.State, column.Node));
        var watch = AtStage(world, hero, KitchenVisitStage.Nursing);
        Assert.Equal(offer.Witness, watch.Visitor);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.KitchenWatchStarted);
        int end = world.Tick + CampaignWorld.TicksPerHour;
        while (world.Tick < end - 1)
            courts.Step();
        AtStage(world, hero, KitchenVisitStage.Nursing);
        resumed = Reload(world, hero);
        courts.Step();
        new Courts(resumed, hero).Step();
        Assert.Equal(Hash(world), Hash(resumed));
        Assert.Null(resumed.KitchenVisitFor(hero));
        Assert.Single(resumed.Events, e => e.Kind == CampaignEventKind.KitchenWatchFinished
            && e.CharacterA == hero && e.CharacterB == offer.Witness && e.Region == offer.Region);
        Assert.Contains(new Memory(world.Day, MemoryKind.KitchenWatchKept, hero, offer.Region, offer.Region),
            resumed.SoulOf(offer.Witness)!.Memories);
        Assert.Contains(new Memory(world.Day, MemoryKind.KitchenWatchReceived, offer.Witness, offer.Region, offer.Region),
            resumed.SoulOf(hero)!.Memories);
        Assert.Equal(CharacterPost.Governor, resumed.CharacterById(offer.Witness)!.Post);
    }

    [Fact]
    public void ContinuingToThePassDoesNotSummonTheGovernorAwayFromTheFerry()
    {
        var (world, offer, courts) = VictoryMeal();
        var visit = AtStage(world, offer.Commander, KitchenVisitStage.Word);
        Assert.True(world.OffersKitchenShelter(visit));
        while (world.Tick < CampaignWorld.TicksPerDay && world.PendingBattles.Count == 0)
            courts.Step();
        PendingBattle encounter = Assert.Single(world.PendingBattles);
        Assert.Equal(visit.To, encounter.Region);
        Assert.True(encounter.ArmyA == offer.Army || encounter.ArmyB == offer.Army);
        Assert.Equal(offer.Region, world.CharacterById(offer.Witness)!.Region);
        Assert.Equal(visit, world.KitchenVisitFor(offer.Commander));
        Assert.False(world.OffersKitchenShelter(visit));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.KitchenWatchStarted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADirectSecondBattleCanBeSavedBeforeTheNextTick(bool wipedOut)
    {
        var (world, offer, courts) = VictoryMeal();
        while (world.Tick < CampaignWorld.TicksPerDay && world.PendingBattles.Count == 0)
            courts.Step();
        var battle = Assert.Single(world.PendingBattles);
        int[] Survivors(int id) => world.ArmyById(id)!.Squads.Select(s => id == offer.Army && wipedOut ? 0 : s.Count).ToArray();
        world.ResolveBattle(battle.Id, new BattleOutcome(offer.Army == battle.ArmyA ? 1 : 0,
            Survivors(battle.ArmyA), Survivors(battle.ArmyB)));
        var restored = Reload(world, offer.Commander);
        if (wipedOut)
            Assert.Null(restored.KitchenVisitFor(offer.Commander));
        else
        {
            var back = AtStage(restored, offer.Commander, KitchenVisitStage.Waiting);
            Assert.Equal((offer.Region, offer.Witness), (back.To, back.Visitor));
        }
    }

    [Theory]
    [InlineData("occupied")]
    [InlineData("absent")]
    [InlineData("refused")]
    public void AClosedHallCannotStartAWatchEvenWithAnEarlierInvitation(string obstacle)
    {
        var (world, offer, courts) = VictoryMeal();
        var visit = AtStage(world, offer.Commander, KitchenVisitStage.Word);
        Assert.True(world.OffersKitchenShelter(visit));
        var governor = world.CharacterById(offer.Witness)!;
        switch (obstacle)
        {
            case "occupied": world.Regions[offer.Region].Owner = 1; break;
            case "absent": governor.Region = visit.To; break;
            case "refused": governor.ChangeRelation(offer.Commander, -100); break;
        }
        Assert.False(world.OffersKitchenShelter(visit));
        courts.Step(ReturnToFerry(world, offer));
        courts.Step();
        Assert.Null(world.KitchenVisitFor(offer.Commander));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.KitchenWatchStarted);
    }

    [Theory]
    [InlineData(FieldKitchenChoice.Keep, false)]
    [InlineData(FieldKitchenChoice.Share, true)]
    public void SimplyReturningToTheFerryDoesNotGrantAWatch(FieldKitchenChoice meal, bool unhurt)
    {
        var (world, offer, courts) = VictoryMeal(meal, unhurt);
        Assert.Null(world.KitchenVisitFor(offer.Commander));
        courts.Step(ReturnToFerry(world, offer));
        courts.Step();
        Assert.Equal(offer.Region, world.ArmyById(offer.Army)!.Node);
        Assert.Null(world.KitchenVisitFor(offer.Commander));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.KitchenWatchStarted);
    }

    private static ArmyMoveCommand ReturnToFerry(CampaignWorld world, FieldKitchenOffer offer) => new()
    {
        Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(offer.Commander), Sequence = 2,
        ArmyId = offer.Army, Target = world.RegionData(offer.Region).Id,
    };

    private static (CampaignWorld World, FieldKitchenOffer Offer, Courts Courts) VictoryMeal(
        FieldKitchenChoice choice = FieldKitchenChoice.Share, bool unhurt = false)
    {
        var restored = CampaignSaveFile.Restore(Content.Value, unhurt ? AtTheFerry(true, BattlePledge.Victory) : Victory.Value);
        var world = restored.World;
        int hero = restored.Header.HeroId;
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(hero));
        Assert.Equal(!unhurt, offer.CanTend);
        var courts = new Courts(world, hero);
        courts.Step(new FieldKitchenCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero), Sequence = 1, Offer = offer, Choice = choice,
        });
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.FieldKitchenSettled);
        return (world, offer, courts);
    }

    // Match CampaignRun's court and independent band orders on every tick, including battle resolution.
    private sealed class Courts(CampaignWorld world, int hero)
    {
        private readonly Simulation<CampaignWorld> _simulation = new(world);
        private readonly CampaignAi[] _courts = Enumerable.Range(0, world.Factions.Count).Select(i => new CampaignAi(i, i)).ToArray();
        private readonly BandsAi _bands = new(hero);

        public void Step(SimCommand? player = null)
        {
            if (player is not null)
                _simulation.Submit(player);
            foreach (var court in _courts)
                foreach (var command in court.Think(_simulation.World))
                    _simulation.Submit(command);
            foreach (var command in _bands.Think(_simulation.World))
                _simulation.Submit(command);
            _simulation.Advance();
        }
    }

    [Fact]
    public void NewsNeedsTheWitnessAndNursingNeedsTheColumnToStop()
    {
        var (world, offer) = AfterBattle();
        int hero = offer.Commander;
        Army army = world.ArmyById(offer.Army)!;
        int destination = army.EdgeTo;
        Assert.Equal(-1, world.KitchenAdvice(offer).Relative);
        Serve(world, offer);
        var news = AtStage(world, hero, KitchenVisitStage.Word);
        Assert.Equal((-1, offer.Witness, offer.Region, destination), (news.Visitor, news.Witness, news.From, news.To));
        Assert.Equal(offer.Region, world.CharacterById(offer.Witness)!.Region);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.KitchenVisitWaiting);

        // Start with the actual campaign. Nobody gets a second move order or a fabricated arrival.
        var informed = Reload(world, hero);
        var waiting = AdvanceTo(informed, hero, KitchenVisitStage.Waiting);
        Assert.Equal(destination, informed.CharacterById(waiting.Witness)!.Region);
        Character volunteer = informed.CharacterById(waiting.Visitor)!;
        Assert.True(informed.MayTravel(volunteer));
        Assert.Equal((destination, -1), (volunteer.Region, volunteer.TravelTo));
        Assert.NotEqual(ArmyState.Idle, informed.ArmyById(offer.Army)!.State);
        Assert.Single(informed.Events, e => e.Kind == CampaignEventKind.KitchenVisitWaiting);

        var waitingSave = Reload(informed, hero);
        var watch = AdvanceTo(waitingSave, hero, KitchenVisitStage.Nursing);
        Assert.Equal(waiting.Visitor, watch.Visitor);
        Army column = waitingSave.ArmyById(offer.Army)!;
        Assert.Equal((ArmyState.Idle, destination), (column.State, column.Node));
        Assert.Single(waitingSave.Events, e => e.Kind == CampaignEventKind.KitchenWatchStarted);
        int completion = waitingSave.Tick + CampaignWorld.TicksPerHour;
        while (waitingSave.Tick < completion - 1)
            waitingSave.Advance([]);
        AtStage(waitingSave, hero, KitchenVisitStage.Nursing);

        // Compare the last tick with an independently reloaded branch and a rider who leaves early.
        var resumed = Reload(waitingSave, hero);
        var departed = Reload(waitingSave, hero);
        departed.Advance([new ArmyMoveCommand
        {
            Tick = departed.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero), ArmyId = offer.Army,
            Sequence = 2, Target = departed.RegionData(offer.Region).Id,
        }]);
        Assert.Null(departed.KitchenVisitFor(hero));
        Assert.Single(departed.Events, e => e.Kind == CampaignEventKind.KitchenVisitMissed);
        Assert.DoesNotContain(departed.SoulOf(hero)!.Memories, m => m.Kind == MemoryKind.KitchenWatchReceived);

        var previous = (column.Strength, column.Morale, column.Food, column.Fatigue);
        waitingSave.Advance([]);
        resumed.Advance([]);
        Assert.Equal(Hash(waitingSave), Hash(resumed));
        Assert.Equal((previous.Strength, previous.Morale, previous.Food), (column.Strength, column.Morale, column.Food));
        Assert.Equal(previous.Fatigue - Fix64.FromInt(Math.Min(2, offer.Fatigue)), column.Fatigue);
        Assert.Single(resumed.Events, e => e.Kind == CampaignEventKind.KitchenWatchFinished);
        Assert.Null(resumed.KitchenVisitFor(hero));
        Assert.Contains(new Memory(resumed.Day, MemoryKind.KitchenWatchReceived, watch.Visitor, watch.From, watch.To),
            resumed.SoulOf(hero)!.Memories);
        Assert.Contains(new Memory(resumed.Day, MemoryKind.KitchenWatchKept, hero, watch.From, watch.To),
            resumed.SoulOf(watch.Visitor)!.Memories);
        var finished = Reload(resumed, hero);
        finished.Advance([]);
        Assert.Null(finished.KitchenVisitFor(hero));
        Assert.DoesNotContain(finished.Events, e => e.Kind == CampaignEventKind.KitchenWatchFinished);
    }

    [Fact]
    public void ARecipientRidesTheActualRoadAndTheSavedJourneyHasTheSameArrival()
    {
        var (world, offer) = AfterBattle();
        int hero = offer.Commander;
        var recipient = PlaceSpouse(world, offer);
        int destination = world.ArmyById(offer.Army)!.EdgeTo;
        int eta = world.Tick + world.TravelTicks(offer.Region, destination);
        Serve(world, offer);
        var riding = AtStage(world, hero, KitchenVisitStage.Riding);
        Assert.Equal((offer.Region, destination, eta), (recipient.Region, recipient.TravelTo, recipient.ArriveTick));
        Assert.Equal(recipient.Id, riding.Visitor);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.KitchenVisitSetOut);
        Assert.Contains(new Memory(world.Day, MemoryKind.KitchenRecipient, hero, offer.Region, offer.Witness),
            world.SoulOf(recipient.Id)!.Memories);
        var restored = Reload(world, hero);
        Assert.Equal(riding, restored.KitchenVisitFor(hero));
        while (world.Tick < eta)
        {
            world.Advance([]);
            restored.Advance([]);
        }
        Assert.Equal(offer.Region, recipient.Region);
        AtStage(restored, hero, KitchenVisitStage.Riding);
        world.Advance([]);
        restored.Advance([]);
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal((destination, -1), (recipient.Region, recipient.TravelTo));
        Assert.Single(restored.Events, e => e.Kind == CampaignEventKind.Arrived && e.CharacterA == recipient.Id);
        Assert.Equal(recipient.Id, AtStage(restored, hero, KitchenVisitStage.Waiting).Visitor);
    }

    [Theory]
    [InlineData("stress")]
    [InlineData("unwilling")]
    [InlineData("bandits")]
    [InlineData("hunger")]
    [InlineData("captive")]
    public void AHouseholdCanStayBehindEvenAfterTheCommanderSharedFood(string obstacle)
    {
        var (world, offer) = AfterBattle();
        Character recipient = PlaceSpouse(world, offer);
        int destination = world.ArmyById(offer.Army)!.EdgeTo;
        switch (obstacle)
        {
            case "stress": recipient.Stress = 95; break;
            case "unwilling":
                world.SoulOf(recipient.Id)!.Facets[(int)Facet.Compassion] = -90;
                world.SoulOf(recipient.Id)!.Facets[(int)Facet.Honor] = -90;
                break;
            case "bandits":
                world.Ways[world.WayBetween(offer.Region, destination)].Camp = 2;
                break;
            case "hunger":
                var town = world.CityAt(offer.Region)!;
                Array.Clear(town.Stock);
                town.Desired[offer.Commodity] = (long)offer.Portions * CampaignWorld.SoldierGrain * 10;
                offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(offer.Commander));
                break;
            case "captive": recipient.HeldBy = 1; break;
        }

        Serve(world, offer);
        Assert.Equal((offer.Region, -1), (recipient.Region, recipient.TravelTo));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.KitchenVisitSetOut);
        Assert.NotEqual(recipient.Id, world.KitchenVisitFor(offer.Commander)?.Visitor);
        Assert.Equal(obstacle != "captive", world.SoulOf(recipient.Id)!.Memories.Any(m => m.Kind == MemoryKind.KitchenRecipient));
    }

    [Theory]
    [InlineData(FieldKitchenChoice.Keep, false)]
    [InlineData(FieldKitchenChoice.Tend, false)]
    [InlineData(FieldKitchenChoice.Share, true)]
    public void WithoutBothAnUntreatedBurdenAndAMealNobodyRides(FieldKitchenChoice choice, bool unhurt)
    {
        var (world, offer) = AfterBattle(unhurt);
        var recipient = PlaceSpouse(world, offer);
        Serve(world, offer, choice);
        Assert.Null(world.KitchenVisitFor(offer.Commander));
        Assert.Equal(-1, recipient.TravelTo);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.KitchenVisitSetOut);
    }

    [Theory]
    [InlineData("caught")]
    [InlineData("bandits")]
    [InlineData("witness")]
    public void NewsOrAWatchCanBeCutShortBeforeTheColumnArrives(string cause)
    {
        var (world, offer) = AfterBattle();
        int hero = offer.Commander;
        bool rider = cause != "witness";
        Character person = rider ? PlaceSpouse(world, offer) : world.CharacterById(offer.Witness)!;
        Serve(world, offer);
        var visit = AtStage(world, hero, rider ? KitchenVisitStage.Riding : KitchenVisitStage.Word);
        if (cause == "bandits")
            world.Ways[world.WayBetween(visit.From, visit.To)].Camp = 2;
        else
            person.HeldBy = 1;
        world.Advance([]);
        Assert.Null(world.KitchenVisitFor(hero));
        if (rider)
            Assert.Single(world.Events, e => e.Kind == CampaignEventKind.KitchenVisitMissed);
        Assert.DoesNotContain(world.SoulOf(hero)!.Memories, m => m.Kind == MemoryKind.KitchenWatchReceived);
        Assert.Null(Reload(world, hero).KitchenVisitFor(hero));
    }

    [Theory]
    [InlineData("rider")]
    [InlineData("column")]
    [InlineData("already there")]
    public void AContradictoryVisitDoesNotSurviveLoading(string conflict)
    {
        var (world, offer) = AfterBattle();
        Character rider = PlaceSpouse(world, offer);
        Serve(world, offer);
        var visit = AtStage(world, offer.Commander, KitchenVisitStage.Riding);
        switch (conflict)
        {
            case "rider":
                rider.TravelTo = rider.ArriveTick = -1;
                break;
            case "column":
                Army army = world.ArmyById(offer.Army)!;
                army.Node = visit.From;
                army.State = ArmyState.Idle;
                army.Path.Clear();
                break;
            case "already there":
                rider.Region = visit.To;
                rider.TravelTo = rider.ArriveTick = -1;
                break;
        }
        var saved = new SimWriter();
        world.Save(saved);
        var setup = CampaignSaveFile.SetupFor(Content.Value, Header(offer.Commander, world.Tick));
        Assert.Throws<InvalidDataException>(() => CampaignWorld.Create(setup).Load(new SimReader(saved.WrittenMemory)));
    }

    private static Character PlaceSpouse(CampaignWorld world, FieldKitchenOffer offer)
    {
        var guest = world.People.First(p => p.Id != offer.Witness && p.Id != offer.Commander && p.Spouse < 0
            && p.TravelTo < 0 && world.MayTravel(p) && !world.IsOfficer(p) && world.SoulOf(p.Id) is not null);
        guest.Region = offer.Region;
        guest.Stress = 10;
        guest.Spouse = offer.Witness;
        world.CharacterById(offer.Witness)!.Spouse = guest.Id;
        world.SoulOf(guest.Id)!.Facets[(int)Facet.Compassion] = 80;
        world.SoulOf(guest.Id)!.Facets[(int)Facet.Honor] = 80;
        Assert.Equal(guest.Id, world.KitchenAdvice(offer).Relative);
        return guest;
    }

    private static KitchenVisit AtStage(CampaignWorld world, int hero, KitchenVisitStage stage)
    {
        var visit = Assert.IsType<KitchenVisit>(world.KitchenVisitFor(hero));
        Assert.Equal(stage, visit.Stage);
        return visit;
    }

    private static KitchenVisit AdvanceTo(CampaignWorld world, int hero, KitchenVisitStage stage)
    {
        int limit = world.Tick + CampaignWorld.TicksPerDay;
        while (world.Tick < limit && world.KitchenVisitFor(hero) is { } visit && visit.Stage != stage)
        {
            if (world.PendingBattles.FirstOrDefault() is { } battle)
                world.Advance([CampaignBattles.FightHeadless(world, battle, 12000, -1, 0)]);
            else
                world.Advance([]);
        }
        return AtStage(world, hero, stage);
    }

    private static void Serve(CampaignWorld world, FieldKitchenOffer offer, FieldKitchenChoice choice = FieldKitchenChoice.Share)
    {
        world.Advance([new FieldKitchenCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(offer.Commander), Sequence = 1,
            Offer = offer, Choice = choice,
        }]);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.FieldKitchenSettled);
    }

    private static (CampaignWorld World, FieldKitchenOffer Offer) AfterBattle(bool unhurt = false)
    {
        var restored = CampaignSaveFile.Restore(Content.Value, unhurt ? AtTheFerry(true) : Opening.Value);
        var world = restored.World;
        var offer = Assert.IsType<FieldKitchenOffer>(world.FieldKitchenFor(restored.Header.HeroId));
        Assert.Equal(!unhurt, offer.CanTend);
        Assert.Equal(ArmyState.Marching, world.ArmyById(offer.Army)!.State);
        return (world, offer);
    }

    private static byte[] AtTheFerry(bool unhurt, BattlePledge kind = BattlePledge.Homecoming)
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header(-1, 0)).AtMaenaru());
        int ferry = world.RegionIndexOf(ContentId.Parse("core:region/maenaru"));
        Army army = world.Armies.Single(a => a.Faction == 0 && a.Node == ferry);
        int hero = army.General;
        var courts = new Courts(world, hero);
        courts.Step(new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero), Sequence = 0, CharacterId = hero, Needs = true,
        });
        PendingBattle battle = Assert.Single(world.PendingBattles);
        var pledge = new PledgeChoice(army.Id, kind);
        int[] Survivors(int id) => world.ArmyById(id)!.Squads.Select(s => s.Count).ToArray();
        // Keep the outward march of the automatic draw in the uninjured control.
        var result = unhurt ? new BattleResultCommand
        {
            Tick = world.Tick, PlayerId = -1, Sequence = 0, BattleId = battle.Id, Winner = BattleOutcome.Draw,
            SurvivorsA = Survivors(battle.ArmyA), SurvivorsB = Survivors(battle.ArmyB), Pledge = pledge,
        } : CampaignBattles.FightHeadless(world, battle, 12000, -1, 0, pledge: pledge);
        if (kind == BattlePledge.Victory)
        {
            Assert.Equal(BattleOutcome.Draw, result.Winner);
            courts.Step(result);
        }
        else
            world.Advance([result]);
        return CampaignSaveFile.Write(Header(hero, world.Tick), new CampaignSaveExtras([], []), world);
    }

    private static CampaignSaveHeader Header(int hero, int tick) => new(CampaignSetup.BorderWarScenario.Value,
        "core:culture/hanmoe", "core:culture/cheonwon", 7, -1, hero, Content.Value.Version, "Maenaru", "", "", tick);

    private static CampaignWorld Reload(CampaignWorld world, int hero)
    {
        var bytes = CampaignSaveFile.Write(Header(hero, world.Tick), new CampaignSaveExtras([], []), world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(Hash(world), Hash(restored.World));
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        return restored.World;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
