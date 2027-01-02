using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class BattlePledgeTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static CampaignSetup Border() => CampaignSetup.BorderWar(Content.Value, 7,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));

    private static (CampaignWorld World, PendingBattle Battle, Army A, Army B) Encounter()
    {
        CampaignWorld world = CampaignWorld.Create(Border());
        Army a = world.Armies.First(army => army.Faction == 0 && army.General >= 0);
        Army b = world.Armies.First(army => army.Faction == 1 && army.General >= 0);
        int region = Enumerable.Range(0, world.Regions.Count).First(r => world.Regions[r].Owner == 0
            && !world.IsSea(r) && world.WallsOf(r) < CampaignBattles.TownSiegeWalls);
        a.Node = b.Node = region;
        a.State = b.State = ArmyState.InBattle;
        var battle = new PendingBattle(90, a.Id, b.Id, region, world.Tick);
        ((List<PendingBattle>)world.PendingBattles).Add(battle);
        return (world, battle, a, b);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ObservingTheBattleDoesNotChangeTheOutcome(bool swap)
    {
        var (world, battle, a, _) = Encounter();
        var pledge = new PledgeChoice(a.Id, BattlePledge.Homecoming);
        ulong seed = CampaignBattles.SeedFor(world.Seed, battle);
        BattleSetup MakeSetup() => CampaignBattles.Setup(world, battle, seed, swap, pledge: pledge);

        ulong before = Hash(world);
        BattleOutcome expected = CampaignBattles.Fight(MakeSetup(), seed, 500, swap);
        var ticks = new List<int>();
        BattleOutcome? last = null;
        BattleSetup observed = MakeSetup();
        BattleOutcome actual = CampaignBattles.Fight(observed, seed, 500, swap, (tick, field) =>
        {
            ticks.Add(tick);
            last = CampaignBattles.Outcome(field, observed.Armies[0].Squads.Count, swap);
        });

        Assert.NotEmpty(ticks);
        Assert.True(ticks.SequenceEqual(ticks.Distinct().OrderBy(tick => tick)));
        Assert.NotNull(last);
        Assert.Equal(actual.SurvivorsA, last.SurvivorsA);
        Assert.Equal(actual.SurvivorsB, last.SurvivorsB);
        Assert.Equal(expected.Winner, actual.Winner);
        Assert.Equal(expected.SurvivorsA, actual.SurvivorsA);
        Assert.Equal(expected.SurvivorsB, actual.SurvivorsB);
        Assert.Equal(before, Hash(world));
    }

    private static int[] All(Army army) => army.Squads.Select(s => s.Count).ToArray();

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    [Theory]
    [InlineData(12, 9, 1, true)]  // Exactly three quarters, despite losing.
    [InlineData(13, 9, 0, false)] // A victory cannot make up the missing soldier.
    [InlineData(13, 10, BattleOutcome.Draw, true)]
    [InlineData(13, 0, 1, false)] // The army is destroyed and the commander unseated.
    public void HomecomingCountsTheMenDeployedBeforeLosses(int deployed, int survivors, int winner, bool kept)
    {
        var (world, battle, a, b) = Encounter();
        var choice = new PledgeChoice(a.Id, BattlePledge.Homecoming);
        // An understrength squad: neither the paper roster nor the survivors set the threshold.
        a.Squads.RemoveRange(1, a.Squads.Count - 1);
        a.Squads[0] = new ArmySquad(a.Squads[0].Unit, deployed, Full: 30);
        PledgeOffer offer = Assert.IsType<PledgeOffer>(world.PledgeFor(battle, choice));
        Assert.Equal(deployed, offer.Deployed);
        Assert.Equal((3 * deployed + 3) / 4, offer.Required);
        Character witness = Assert.IsType<Character>(world.CharacterById(offer.Witness));
        Assert.NotEqual(offer.Commander, witness.Id);
        int before = witness.RelationWith(offer.Commander);

        world.ResolveBattle(battle.Id, new BattleOutcome(winner, [survivors], All(b)) { Pledge = choice });

        CampaignEvent verdict = Assert.Single(world.Events, e => e.Kind is CampaignEventKind.BattlePledgeKept
            or CampaignEventKind.BattlePledgeBroken);
        Assert.Equal(kept ? CampaignEventKind.BattlePledgeKept : CampaignEventKind.BattlePledgeBroken, verdict.Kind);
        Assert.Equal((a.Id, offer.Commander, witness.Id, (int)BattlePledge.Homecoming),
            (verdict.ArmyA, verdict.CharacterA, verdict.CharacterB, verdict.Value));
        Assert.Equal(kept ? 4 : 0, world.GratitudeOf(offer.Commander, battle.Region));
        Assert.Equal(Math.Clamp(before + (kept ? 4 : -8), -100, 100), witness.RelationWith(offer.Commander));
        Assert.Contains(world.SoulOf(witness.Id)!.Memories, m => m.Other == offer.Commander
            && m.Kind == (kept ? MemoryKind.WitnessedBattlePledgeKept : MemoryKind.WitnessedBattlePledgeBroken));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void VictoryIsCreditedToTheSigningArmyEvenIfItsLossesExceededAQuarter(int winningSide)
    {
        var (world, battle, a, b) = Encounter();
        Army winner = winningSide == 0 ? a : b;
        Character general = world.CharacterById(winner.General)!;
        general.House = world.Houses[0].Id;
        var choice = new PledgeChoice(winner.Id, BattlePledge.Victory);
        int[] half = winner.Squads.Select(s => s.Count / 2).ToArray();
        var outcome = new BattleOutcome(winningSide, winningSide == 0 ? half : All(a), winningSide == 1 ? half : All(b));
        world.ResolveBattle(battle.Id, outcome with { Pledge = choice });
        CampaignEvent verdict = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.BattlePledgeKept);
        Assert.Equal((winner.Id, general.Id, 3), (verdict.ArmyA, verdict.CharacterA, verdict.Amount));
        Assert.Equal(0, world.GratitudeOf(general.Id, battle.Region));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADrawBreaksTheVictoryPledgeOfArmyBAndCarriesTheCostThroughASave(bool hasHouse)
    {
        var (world, battle, a, b) = Encounter();
        Character general = world.CharacterById(b.General)!;
        general.Fame = 20;
        general.House = hasHouse ? world.Houses[0].Id : -1;
        House? house = world.HouseOf(general);
        if (house is not null)
        {
            house.Prestige = 20;
        }
        var choice = new PledgeChoice(b.Id, BattlePledge.Victory);
        int witness = world.PledgeFor(battle, choice)!.Value.Witness;
        world.ResolveBattle(battle.Id, new BattleOutcome(BattleOutcome.Draw, All(a), All(b)) { Pledge = choice });

        CampaignEvent verdict = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.BattlePledgeBroken);
        Assert.Equal((b.Id, general.Id, -5), (verdict.ArmyA, verdict.CharacterA, verdict.Amount));
        Assert.Equal(hasHouse ? 16 : 15, general.Fame);
        if (house is not null)
        {
            Assert.Equal(15, house.Prestige);
        }

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(Border());
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Contains(restored.SoulOf(general.Id)!.Memories, m => m.Kind == MemoryKind.BattlePledgeBroken
            && m.Other == witness && m.Value == (int)BattlePledge.Victory);
        PledgeOffer next = Assert.IsType<PledgeOffer>(restored.PledgeFor(battle with { Id = 91 }, choice with { Kind = BattlePledge.Homecoming }));
        Assert.InRange(next.Trust, -5, -3);
        Assert.InRange(next.Spirit, 0, 1);
    }

    [Fact]
    public void OnlyTheLatestPersonalPromiseCountsAndAnOfficerCanVouchForTheCommander()
    {
        var (world, battle, a, _) = Encounter();
        var choice = new PledgeChoice(a.Id, BattlePledge.Homecoming);
        Character officer = world.People.First(p => p.Faction == a.Faction && p.Post == CharacterPost.Courtier
            && p.Army < 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        world.SoulOf(officer.Id)!.Officer = a.Id;
        officer.ChangeRelation(a.General, 25 - officer.RelationWith(a.General));
        Soul commander = world.SoulOf(a.General)!;
        commander.Remember(new Memory(world.Day - 60, MemoryKind.BattlePledgeBroken, officer.Id, battle.Region, 1));
        PledgeOffer original = Assert.IsType<PledgeOffer>(world.PledgeFor(battle, choice));
        Assert.Equal((officer.Id, 1, 3), (original.Witness, original.Trust, original.Spirit));
        commander.Remember(new Memory(world.Day, MemoryKind.BattlePledgeBroken, officer.Id, battle.Region, 1));
        Assert.Equal(0, world.PledgeFor(battle, choice)!.Value.Spirit);
        commander.Remember(new Memory(world.Day, MemoryKind.BattlePledgeKept, officer.Id, battle.Region, 1));
        commander.Remember(new Memory(world.Day, MemoryKind.WitnessedBattlePledgeBroken, officer.Id, battle.Region, 2));
        Assert.Equal(5, world.PledgeFor(battle, choice)!.Value.Spirit);
    }

    [Fact]
    public void WitnessRejectsAnotherBoastUntilTheCommanderBringsTheTroopsHome()
    {
        var (world, battle, a, _) = Encounter();
        var victory = new PledgeChoice(a.Id, BattlePledge.Victory);
        var home = new PledgeChoice(a.Id, BattlePledge.Homecoming);
        PledgeOffer offer = world.PledgeFor(battle, victory)!.Value;
        Assert.True(offer.Witness >= 0);
        world.SettlePledge(victory, offer, battle.Region, offer.Deployed, false);
        Assert.Null(world.PledgeFor(battle, victory));
        Assert.Equal(MemoryKind.WitnessedBattlePledgeBroken, world.RememberedPledge(offer.Witness, a.General)?.Kind);
        Soul soul = world.SoulOf(a.General)!;
        for (int i = 0; i < Soul.MaxMemories + 1; i++)
            soul.Remember(new Memory(world.Day, MemoryKind.FoughtBeside, offer.Witness, battle.Region, 0));
        Assert.Null(world.PledgeFor(battle, victory));
        PledgeOffer repair = world.PledgeFor(battle, home)!.Value;
        world.SettlePledge(home, repair, battle.Region, repair.Required, false);
        Assert.NotNull(world.PledgeFor(battle, victory));
        Assert.Equal(MemoryKind.WitnessedBattlePledgeKept, world.RememberedPledge(offer.Witness, a.General)?.Kind);
    }

    [Fact]
    public void RepeatedHomecomingsStillRepairTrustButCannotFarmRegardReliefOrGratitude()
    {
        var (world, battle, a, b) = Encounter();
        var home = new PledgeChoice(a.Id, BattlePledge.Homecoming);
        var victory = new PledgeChoice(a.Id, BattlePledge.Victory);
        PledgeOffer terms = world.PledgeFor(battle, home)!.Value;
        Character commander = world.CharacterById(terms.Commander)!;
        Character witness = world.CharacterById(terms.Witness)!;
        commander.Stress = witness.Stress = 20;
        witness.ChangeRelation(commander.Id, -witness.RelationWith(commander.Id));
        Assert.False(world.HasRecentHomecoming(commander.Id, battle.Region));
        world.SettlePledge(home, terms, battle.Region, terms.Deployed, false);
        Assert.Equal((18, 19, 4), (commander.Stress, witness.Stress, witness.RelationWith(commander.Id)));
        Assert.Equal(4, world.GratitudeOf(commander.Id, battle.Region));
        Assert.True(world.HasRecentHomecoming(commander.Id, battle.Region));
        Assert.False(world.HasRecentHomecoming(b.General, battle.Region));
        Assert.False(world.HasRecentHomecoming(commander.Id, battle.Region + 1));

        for (int i = 0; i < Soul.MaxMemories + 1; i++)
            world.SettlePledge(home, terms, battle.Region, terms.Required, false);
        Assert.Equal((18, 19, 4), (commander.Stress, witness.Stress, witness.RelationWith(commander.Id)));
        Assert.Equal(4, world.GratitudeOf(commander.Id, battle.Region));
        Assert.Equal((0, 0), (world.Events[^1].Amount, world.Events[^1].WitnessRegard));

        world.SettlePledge(home, terms, battle.Region, terms.Required - 1, true);
        Assert.Null(world.PledgeFor(battle, victory));
        Assert.Equal(0, world.GratitudeOf(commander.Id, battle.Region));
        Assert.Equal(-4, witness.RelationWith(commander.Id));
        world.SettlePledge(home, terms, battle.Region, terms.Required, false);
        Assert.Equal(CampaignEventKind.BattlePledgeKept, world.Events[^1].Kind);
        Assert.Equal(0, world.GratitudeOf(commander.Id, battle.Region));
        Assert.Equal((18, 19, -4), (commander.Stress, witness.Stress, witness.RelationWith(commander.Id)));
        Assert.Equal(2, world.PledgeFor(battle, victory)!.Value.Trust);
        Assert.Same(witness, world.PledgeSurveyor(commander.Id, battle.Region));

        world.SettlePledge(victory, terms, battle.Region, terms.Required, true);
        Assert.Equal((16, 18, 0), (commander.Stress, witness.Stress, witness.RelationWith(commander.Id)));
        Assert.True(world.HasRecentHomecoming(commander.Id, battle.Region));
    }

    [Theory]
    [InlineData(6, true)]
    [InlineData(7, false)]
    public void HomecomingRewardsFollowTheCommanderAndVillageThroughASaveAndWitnessChange(int days, bool recent)
    {
        var (world, battle, a, _) = Encounter();
        var home = new PledgeChoice(a.Id, BattlePledge.Homecoming);
        PledgeOffer terms = world.PledgeFor(battle, home)!.Value;
        world.SoulOf(a.General)!.Remember(new Memory(world.Day - days, MemoryKind.BattlePledgeKept,
            -1, battle.Region, (int)BattlePledge.Homecoming));
        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(Border());
        restored.Load(new SimReader(saved.WrittenMemory));
        ulong before = Hash(world);
        Assert.Equal(recent, restored.HasRecentHomecoming(a.General, battle.Region));
        Assert.Equal(before, Hash(restored));

        foreach (CampaignWorld run in new[] { world, restored })
        {
            run.SettlePledge(home, terms, battle.Region, terms.Deployed, false);
            Assert.Equal(recent ? 0 : 4, run.GratitudeOf(a.General, battle.Region));
            Assert.Equal(recent ? 0 : 4, run.Events[^1].WitnessRegard);
            Assert.Equal(terms.Witness, run.PledgeSurveyor(a.General, battle.Region)?.Id);
        }
        Assert.Equal(Hash(world), Hash(restored));
    }

    [Fact]
    public void TheVillageRemembersThroughAnotherPledgeMemoryTurnoverAndReloadUntilDaySeven()
    {
        var (world, battle, a, _) = Encounter();
        var home = new PledgeChoice(a.Id, BattlePledge.Homecoming);
        var victory = new PledgeChoice(a.Id, BattlePledge.Victory);
        PledgeOffer terms = world.PledgeFor(battle, home)!.Value;
        int commander = terms.Commander;
        world.SettlePledge(home, terms, battle.Region, terms.Deployed, false);
        world.SettlePledge(victory, world.PledgeFor(battle, victory)!.Value, battle.Region, terms.Deployed, true);
        Soul soul = world.SoulOf(commander)!;
        for (int i = 0; i <= Soul.MaxMemories; i++)
            soul.Remember(new Memory(world.Day, MemoryKind.FoughtBeside, terms.Witness, battle.Region, 1));
        Assert.DoesNotContain(soul.Memories, m => m.Kind == MemoryKind.BattlePledgeKept && m.Value == (int)home.Kind);
        Assert.True(world.HasRecentHomecoming(commander, battle.Region));

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(Border());
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.True(restored.HasRecentHomecoming(commander, battle.Region));
        restored.SettlePledge(home, terms, battle.Region, terms.Deployed, false);
        Assert.Equal((0, 0), (restored.Events[^1].Amount, restored.Events[^1].WitnessRegard));
        Assert.Equal(4, restored.GratitudeOf(commander, battle.Region));

        int expiry = CampaignWorld.HomecomingRewardDays * CampaignWorld.TicksPerDay;
        while (world.Tick < expiry - 1)
        {
            world.Advance([]);
            world.ClearEvents();
        }
        Assert.True(world.HasRecentHomecoming(commander, battle.Region));
        world.Advance([]);
        Assert.False(world.HasRecentHomecoming(commander, battle.Region));
        saved.Reset();
        world.Save(saved);
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.False(restored.HasRecentHomecoming(commander, battle.Region));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public void ACorruptHomecomingCannotExtendOrDuplicateTheRewardLock(int day, bool duplicate)
    {
        var (world, battle, a, _) = Encounter();
        var saved = new SimWriter();
        world.Save(saved);
        var block = new SimWriter();
        for (int i = 0; i < (duplicate ? 2 : 1); i++)
        {
            block.WriteInt32(a.General);
            block.WriteInt32(battle.Region);
            block.WriteInt32(day);
        }
        saved.WriteUInt32(0x31434D48); // HMC1
        saved.WriteBytes(block.WrittenMemory.Span);
        Assert.Throws<InvalidDataException>(() => CampaignWorld.Create(Border()).Load(new SimReader(saved.WrittenMemory)));
    }

    [Fact]
    public void ReturningTroopsCanReportTerrainOnlyThroughTheWitnessWhileThePromiseStands()
    {
        var (world, battle, a, _) = Encounter();
        var choice = new PledgeChoice(a.Id, BattlePledge.Homecoming);
        PledgeOffer terms = world.PledgeFor(battle, choice)!.Value;
        Character witness = world.CharacterById(terms.Witness)!;
        Assert.Null(CampaignBattles.LocalSurveyOf(world, battle, a.General));
        world.SettlePledge(choice, terms, battle.Region, terms.Required, false);
        Assert.Equal(4, world.GratitudeOf(a.General, battle.Region));
        Assert.Equal(witness, world.PledgeSurveyor(a.General, battle.Region));
        Assert.Null(world.PledgeSurveyor(a.General, battle.Region + 1));
        ulong seed = CampaignBattles.SeedFor(world.Seed, battle);
        Assert.Equal(CampaignBattles.Setup(world, battle, seed).Field.Checksum,
            CampaignBattles.LocalSurveyOf(world, battle, a.General)?.Checksum);
        witness.HeldBy = 1;
        Assert.Null(CampaignBattles.LocalSurveyOf(world, battle, a.General));
        witness.HeldBy = -1;
        Assert.Equal(witness, world.PledgeSurveyor(a.General, battle.Region));
        world.SettlePledge(choice, terms, battle.Region, terms.Required - 1, true);
        Assert.Null(CampaignBattles.LocalSurveyOf(world, battle, a.General));
    }

    [Fact]
    public void TheSavedWitnessCanBeJailedOrChangeAllegianceWithoutErasingThePromise()
    {
        var (world, battle, a, b) = Encounter();
        var choice = new PledgeChoice(a.Id, BattlePledge.Homecoming);
        PledgeOffer terms = world.PledgeFor(battle, choice)!.Value;
        world.SettlePledge(choice, terms, battle.Region, terms.Deployed, false);
        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(Border());
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Character witness = restored.CharacterById(terms.Witness)!;
        Assert.Same(witness, restored.PledgeSurveyor(a.General, battle.Region));
        restored.LifeOrNew(witness).JailedUntil = restored.Tick + 1;
        Assert.Null(CampaignBattles.LocalSurveyOf(restored, battle, a.General));
        restored.LifeOrNew(witness).JailedUntil = restored.Tick;
        Assert.NotNull(CampaignBattles.LocalSurveyOf(restored, battle, a.General));
        witness.Faction = b.Faction;
        Assert.Null(CampaignBattles.LocalSurveyOf(restored, battle, a.General));
        Assert.Equal(MemoryKind.WitnessedBattlePledgeKept, restored.RememberedPledge(witness.Id, a.General)?.Kind);
        witness.Faction = a.Faction;
        Assert.Same(witness, restored.PledgeSurveyor(a.General, battle.Region));
    }

    [Theory]
    [InlineData(59, true)]
    [InlineData(60, false)]
    public void AFieldSurveyAndTheGreetingExpireTogether(int age, bool remembered)
    {
        var (world, battle, a, _) = Encounter();
        var choice = new PledgeChoice(a.Id, BattlePledge.Homecoming);
        int witness = world.PledgeFor(battle, choice)!.Value.Witness;
        world.SoulOf(a.General)!.Remember(new Memory(world.Day - age, MemoryKind.BattlePledgeKept,
            witness, battle.Region, (int)choice.Kind));
        world.SoulOf(witness)!.Remember(new Memory(world.Day - age, MemoryKind.WitnessedBattlePledgeKept,
            a.General, battle.Region, (int)choice.Kind));
        Assert.Equal(remembered, world.RememberedPledge(witness, a.General) is not null);
        Assert.Equal(remembered, CampaignBattles.LocalSurveyOf(world, battle, a.General) is not null);
    }

    [Fact]
    public void NeitherAnInvalidCommanderNorAnUnrelatedOrScaledBattleCanUseThePledge()
    {
        var (world, battle, a, _) = Encounter();
        var choice = new PledgeChoice(a.Id, BattlePledge.Victory);
        Assert.Throws<ArgumentException>(() => HeadlessBatch.Prepare(world, [battle], 60, _ => 2, pledge: choice));
        Assert.Throws<ArgumentException>(() => HeadlessBatch.Prepare(world, [battle, battle with { Id = 91 }], 60, pledge: choice));
        Assert.Throws<ArgumentException>(() => CampaignBattles.FightHeadless(world, battle, 60, -1, 0,
            pledge: choice with { Army = -1 }));
        a.Militia = true;
        Assert.Null(world.PledgeFor(battle, choice));
        a.Militia = false;
        a.Outlaw = true;
        Assert.Null(world.PledgeFor(battle, choice));
        a.Outlaw = false;
        world.CharacterById(a.General)!.DeathDay = world.Day;
        Assert.Null(world.PledgeFor(battle, choice));
        a.General = -1;
        Assert.Null(world.PledgeFor(battle, choice));
    }

    [Fact]
    public void InvalidAndAbsentChoicesCannotAlterTheOutcome()
    {
        var (control, original, left, right) = Encounter();
        control.ResolveBattle(original.Id, new BattleOutcome(BattleOutcome.Draw, All(left), All(right)));
        foreach (PledgeChoice choice in new[] { new PledgeChoice(-1, BattlePledge.Victory),
            new PledgeChoice(left.Id, BattlePledge.None), new PledgeChoice(left.Id, (BattlePledge)255) })
        {
            var (world, battle, a, b) = Encounter();
            Assert.Null(world.PledgeFor(battle, choice));
            world.ResolveBattle(battle.Id, new BattleOutcome(BattleOutcome.Draw, All(a), All(b)) { Pledge = choice });
            Assert.Equal(Hash(control), Hash(world));
            Assert.DoesNotContain(world.Events, e => e.Kind is CampaignEventKind.BattlePledgeBroken or CampaignEventKind.BattlePledgeKept);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePledgeFollowsTheArmyAcrossBothLiveStartingSidesAndHeadlessCommands(bool pledgeForB)
    {
        var (world, battle, a, b) = Encounter();
        Army signer = pledgeForB ? b : a;
        Army opponent = pledgeForB ? a : b;
        signer.Morale = Fix64.FromInt(60);
        var choice = new PledgeChoice(signer.Id, BattlePledge.Victory);
        ulong before = Hash(world);
        ulong seed = CampaignBattles.SeedFor(world.Seed, battle);
        int plain = CampaignBattles.SpiritIn(world, battle, signer).Total;
        int promised = CampaignBattles.SpiritIn(world, battle, signer, choice).Total;
        Assert.Equal(plain + world.PledgeFor(battle, choice)!.Value.Spirit, promised);
        foreach (bool swapped in new[] { false, true })
        {
            BattleSetup setup = CampaignBattles.Setup(world, battle, seed, swapped, pledge: choice);
            int side = pledgeForB == swapped ? 0 : 1;
            Assert.Equal(promised, setup.Armies[side].MoraleShift);
            Assert.Equal(CampaignBattles.SpiritIn(world, battle, opponent).Total, setup.Armies[1 - side].MoraleShift);
            BattleWorld live = BattleWorld.Create(setup);
            BattleOutcome returned = CampaignBattles.Outcome(live, setup.Armies[0].Squads.Count, swapped);
            Assert.Equal(All(a), returned.SurvivorsA);
            Assert.Equal(All(b), returned.SurvivorsB);
        }

        BattleResultCommand direct = CampaignBattles.FightHeadless(world, battle, 60, -1, 0, pledge: choice);
        HeadlessBatch batch = HeadlessBatch.Prepare(world, [battle], 60, pledge: choice);
        batch.Fight();
        BattleResultCommand command = Assert.Single(batch.Commands(world, -1, 0));
        Assert.Equal(choice, direct.Pledge);
        Assert.Equal(choice, command.Pledge);
        Assert.Equal(direct.Winner, command.Winner);
        Assert.Equal(direct.SurvivorsA, command.SurvivorsA);
        Assert.Equal(direct.SurvivorsB, command.SurvivorsB);
        Assert.Equal(before, Hash(world));
        world.Advance([command]);
        CampaignEvent verdict = Assert.Single(world.Events, e => e.Kind is CampaignEventKind.BattlePledgeKept or CampaignEventKind.BattlePledgeBroken);
        Assert.Equal(signer.Id, verdict.ArmyA);
        Assert.Equal(command.Winner == (pledgeForB ? 1 : 0), verdict.Kind == CampaignEventKind.BattlePledgeKept);
    }
}
