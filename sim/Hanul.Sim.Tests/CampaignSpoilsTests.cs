using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Hanul.Sim.Battle;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Spoils of victory: a won battle fills the general's pool of spoils (capped), the played hero shares it by a custom
/// that trades kept silver against the army's heart (bounded at 0..100), unshared spoils go stale, and the pools survive
/// save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignSpoilsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AWonBattleBringsSpoilsAndAnEvenShareLiftsTheArmy()
    {
        Simulation<CampaignWorld> simulation = Border(191);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        Army foe = Foe(world, army);
        army.Morale = Fix64.FromInt(50);
        world.SpoilsAfterBattle(army, foe, army.Node);
        SpoilsPool pool = world.SpoilsOf(army.Id)!;
        Assert.Equal(CampaignWorld.SpoilsBase + (CampaignWorld.SpoilsPerSquad * Math.Min(10, foe.Squads.Count)), pool.Silver);
        int even = Custom(world, army, 10);
        int silver = general.Silver;
        Assert.Null(world.ShareSpoilsObstacle(general, even));
        world.ShareSpoils(general, even);
        Assert.Equal(silver + (pool.Silver * 10 / 100), general.Silver);
        Assert.Equal(Fix64.FromInt(50 + world.RevelDefs[even].Morale), army.Morale);
        Assert.Null(world.SpoilsOf(army.Id));
        Assert.Equal("spoils", world.ShareSpoilsObstacle(general, even));
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.SpoilsShared && e.CharacterA == general.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AGreedyShareFillsThePurseButTheArmyGrumbles()
    {
        Simulation<CampaignWorld> simulation = Border(192);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        world.SpoilsAfterBattle(army, Foe(world, army), army.Node);
        int pool = world.SpoilsOf(army.Id)!.Silver;
        army.Morale = Fix64.FromInt(3);
        int greedy = Custom(world, army, 90);
        Assert.True(world.RevelDefs[greedy].Morale < 0);
        int silver = general.Silver;
        world.ShareSpoils(general, greedy);
        Assert.Equal(silver + (pool * 90 / 100), general.Silver);
        Assert.Equal(Fix64.Zero, army.Morale);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void SpoilsAreCappedAndGoStale()
    {
        Simulation<CampaignWorld> simulation = Border(193);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        Army foe = Foe(world, army);
        for (int i = 0; i < 10; i++)
        {
            world.SpoilsAfterBattle(army, foe, army.Node);
        }

        Assert.Equal(CampaignWorld.SpoilsCap, world.SpoilsOf(army.Id)!.Silver);
        StepDays(simulation, CampaignWorld.SpoilsDays + 1);
        if (world.ArmyLedBy(general.Id) is { } still && still.State != ArmyState.InBattle)
        {
            Assert.Equal("spoils", world.ShareSpoilsObstacle(general, world.RevelsFor(still)[0]));
        }

        Assert.Null(world.SpoilsOf(army.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void SpoilsAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 194, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character general = ClaimGeneral(simulation);
            Army army = simulation.World.ArmyLedBy(general.Id)!;
            Army foe = Foe(simulation.World, army);
            simulation.World.SpoilsAfterBattle(army, foe, army.Node);
            simulation.World.SpoilsAfterBattle(foe, army, foe.Node);
            simulation.Submit(new ShareSpoilsCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = 1, Revel = Custom(simulation.World, army, 50) });
            simulation.Step();
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Single(one.World.Spoils);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.Spoils, restored.Spoils);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    [Fact]
    public void ConfirmedShareMatchesThePreviewAndRejectsAChangedPool()
    {
        Simulation<CampaignWorld> simulation = Border(197);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        Army foe = Foe(world, army);
        army.Morale = Fix64.FromInt(CampaignWorld.MaxMorale - 1);
        army.Fatigue = Fix64.One;
        world.SpoilsAfterBattle(army, foe, army.Node);
        int custom = Custom(world, army, 0);
        int before = general.Silver;

        SpoilsShareQuote prior = Assert.IsType<SpoilsShareQuote>(world.QuoteSpoilsShare(general, custom));
        world.SpoilsAfterBattle(army, foe, army.Node);
        Share(prior, 1);
        Assert.Equal(before, general.Silver);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.SpoilsShared && e.ArmyA == army.Id);

        SpoilsShareQuote current = Assert.IsType<SpoilsShareQuote>(world.QuoteSpoilsShare(general, custom));
        Assert.True(current.Pool.Silver > prior.Pool.Silver);
        Assert.Equal(current.Pool.Silver, current.Kept + current.SoldiersShare);
        Assert.Equal(Fix64.FromInt(CampaignWorld.MaxMorale), current.MoraleAfter);
        Assert.Equal(Fix64.Zero, current.FatigueAfter);
        Share(current, 2);
        Assert.Equal(before + current.Kept, general.Silver);
        Assert.Equal(current.MoraleAfter, army.Morale);
        Assert.Equal(current.FatigueAfter, army.Fatigue);
        Assert.Null(world.SpoilsOf(army.Id));
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.SpoilsShared && e.ArmyA == army.Id);

        void Share(SpoilsShareQuote quote, int sequence)
        {
            simulation.Submit(new ShareSpoilsCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = sequence,
                Revel = quote.Revel, Expected = quote,
            });
            simulation.Step();
        }
    }

    [Theory]
    [InlineData(198UL, 0, MemoryKind.SpoilsCaredForTroops, MemoryKind.SpoilsSpentTooFreely)]
    [InlineData(199UL, 90, MemoryKind.SpoilsKeptTooMuch, MemoryKind.SpoilsKeptAuthority)]
    public void OnlyComradesWhoFoughtJudgeTheShareAndRememberItAfterLoading(
        ulong seed, int keep, MemoryKind compassionateReaction, MemoryKind ambitiousReaction)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        Character[] others = world.People.Where(person => person.IsAlive && person.Id != general.Id
            && person.Faction == general.Faction && person.Post == CharacterPost.Courtier && person.Army < 0).Take(4).ToArray();
        Assert.Equal(4, others.Length);
        Character compassionate = others[0];
        Character ambitious = others[1];
        SetNature(compassionate, 100, fought: true);
        SetNature(ambitious, -100, fought: true);
        world.SoulOf(ambitious.Id)!.Officer = -1;
        ambitious.Post = CharacterPost.Companion;
        ambitious.Follows = general.Id;
        SetNature(others[2], 100, fought: false);
        SetNature(others[3], 100, fought: true);
        world.SoulOf(others[3].Id)!.Officer = -1;

        world.SpoilsAfterBattle(army, Foe(world, army), army.Node);
        int custom = Custom(world, army, keep);
        SpoilsShareQuote quote = Assert.IsType<SpoilsShareQuote>(world.QuoteSpoilsShare(general, custom));
        Dictionary<int, SpoilsReaction> previews = world.SpoilsReactions(quote).ToDictionary(reaction => reaction.Witness);
        Assert.Equal(2, previews.Count);
        Assert.Equal(compassionateReaction, previews[compassionate.Id].Kind);
        Assert.Equal(ambitiousReaction, previews[ambitious.Id].Kind);
        Assert.DoesNotContain(world.OpinionParts(compassionate, general), part => part.Reason == OpinionReason.Spoils);

        world.ShareSpoils(general, custom);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        foreach (Character witness in others)
        {
            Memory? memory = restored.RememberedSpoils(witness.Id, general.Id);
            if (!previews.TryGetValue(witness.Id, out SpoilsReaction expected))
            {
                Assert.Null(memory);
                continue;
            }

            Assert.Equal(new Memory(world.Day, expected.Kind, general.Id, army.Node, expected.Regard), memory);
            Character savedWitness = restored.CharacterById(witness.Id)!;
            Character savedGeneral = restored.CharacterById(general.Id)!;
            Assert.Contains(new OpinionPart(OpinionReason.Spoils, expected.Regard), restored.OpinionParts(savedWitness, savedGeneral));
            Assert.DoesNotContain(restored.OpinionParts(savedGeneral, savedWitness), part => part.Reason == OpinionReason.Spoils);
        }

        void SetNature(Character person, sbyte care, bool fought)
        {
            Soul soul = world.SoulOf(person.Id)!;
            soul.Officer = army.Id;
            soul.Tempered = true;
            soul.Facets[(int)Facet.Compassion] = care;
            soul.Facets[(int)Facet.Honor] = care;
            soul.Facets[(int)Facet.Ambition] = (sbyte)-care;
            if (fought)
                soul.Remember(new Memory(world.Day, MemoryKind.FoughtBeside, general.Id, army.Node, 1));
        }
    }

    [Theory]
    [InlineData(195UL, false)]
    [InlineData(196UL, true)]
    public void RationsUseTheSpoilsAndOnlyTheMarketsSurplus(ulong seed, bool besideMarket)
    {
        Simulation<CampaignWorld> simulation = Border(seed);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        if (besideMarket)
        {
            army.Node = world.LandRegions.First(region => world.LinksOf(region).Any(neighbor =>
                world.Regions[neighbor].Owner == army.Faction && world.CityAt(neighbor) is { Peril: < 2 }));
            if (world.CityAt(army.Node) is { } campMarket)
                campMarket.Peril = 2;
        }
        else
        {
            army.Node = world.LandRegions.First(region => world.Regions[region].Owner == army.Faction
                && world.CityAt(region) is { Peril: < 2 });
        }
        int camp = army.Node;
        City market = (besideMarket ? world.SupplyDepotOf(army) : world.CityAt(camp))!;
        army.State = ArmyState.Idle;
        army.Food = Fix64.Zero;
        int staple = Enumerable.Range(0, world.CommodityList.Count)
            .First(index => world.CommodityList[index].Kind == CommodityKind.Staple);
        foreach (int index in Enumerable.Range(0, world.CommodityList.Count)
            .Where(index => world.CommodityList[index].Kind is CommodityKind.Staple or CommodityKind.Food))
        {
            market.Stock[index] = market.Desired[index];
        }
        world.SpoilsAfterBattle(army, Foe(world, army), camp);
        int held = world.SpoilsOf(army.Id)!.Silver;
        Assert.Null(world.SpoilsRationsOf(general, army));

        const int surplus = 2000;
        market.Stock[staple] += surplus;
        SpoilsRationOffer offer = Assert.IsType<SpoilsRationOffer>(world.SpoilsRationsOf(general, army));
        Assert.Equal(market.Region, offer.Market);
        Assert.True(offer.Grain <= surplus && offer.Rations > Fix64.Zero && offer.Rations <= Fix64.Two);
        Assert.InRange(offer.Silver, 1, held - 1);

        int purse = general.Silver;
        long coffer = market.Coffer;
        long stock = market.Stock[staple];
        int player = CampaignWorld.HeroPlayerId(general.Id);
        for (int order = 1; order <= 2; order++)
            simulation.Submit(new BuySpoilsRationsCommand { Tick = world.Tick, PlayerId = player, Sequence = order, Offer = offer });
        simulation.Step();

        Assert.Equal(offer.Rations, army.Food);
        Assert.Equal(held - offer.Silver, world.SpoilsOf(army.Id)!.Silver);
        Assert.Equal(purse, general.Silver);
        Assert.Equal(coffer + offer.Silver * 100L, market.Coffer);
        Assert.Equal(stock - offer.Grain, market.Stock[staple]);
        Assert.True(market.Stock[staple] >= market.Desired[staple]);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.ArmyRationsBoughtWithSpoils && e.Amount == offer.Silver);

        int custom = Custom(world, army, 90);
        world.ShareSpoils(general, custom);
        Assert.Equal(purse + world.SpoilsKept(held - offer.Silver, custom), general.Silver);
        WorldInvariants.Check(world, world.Day);
    }

    [Theory]
    [InlineData(197UL, 1)]
    [InlineData(198UL, 2)]
    [InlineData(199UL, 1)]
    public void AShortPurchaseLeavesMoreSpoilsForTheSoldiers(ulong seed, int targetDays)
    {
        Simulation<CampaignWorld> simulation = Border(seed);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        army.Node = world.LandRegions.First(region => world.Regions[region].Owner == army.Faction
            && world.CityAt(region) is { Peril: < 2 });
        army.State = ArmyState.Idle;
        army.Food = Fix64.FromFraction(1, 2);
        City market = world.CityAt(army.Node)!;
        int staple = Enumerable.Range(0, world.CommodityList.Count)
            .First(index => world.CommodityList[index].Kind == CommodityKind.Staple);
        long dailyGrain = (long)army.Strength * CampaignWorld.SoldierGrain;
        market.Stock[staple] = market.Desired[staple] + 4 * dailyGrain;

        Army foe = Foe(world, army);
        for (int battle = 0; battle < 5; battle++)
            world.SpoilsAfterBattle(army, foe, army.Node);

        SpoilsRationOffer shortOrder = Assert.IsType<SpoilsRationOffer>(world.SpoilsRationsOf(general, army, 1));
        SpoilsRationOffer full = Assert.IsType<SpoilsRationOffer>(world.SpoilsRationsOf(general, army));
        Assert.Equal(Fix64.One, army.Food + shortOrder.Rations);
        Assert.Equal(Fix64.Two, army.Food + full.Rations);
        Assert.True(full.Silver > shortOrder.Silver);
        Assert.Null(world.SpoilsRationsOf(general, army, 3));
        SpoilsRationOffer order = targetDays == 1 ? shortOrder : full;
        long stock = market.Stock[order.Commodity];

        int player = CampaignWorld.HeroPlayerId(general.Id);
        simulation.Submit(new BuySpoilsRationsCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = order, TargetDays = 3,
        });
        simulation.Submit(new BuySpoilsRationsCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 2, Offer = order, TargetDays = 3 - targetDays,
        });
        for (int sequence = 3; sequence <= 4; sequence++)
        {
            simulation.Submit(new BuySpoilsRationsCommand
            {
                Tick = world.Tick, PlayerId = player, Sequence = sequence, Offer = order, TargetDays = targetDays,
            });
        }
        simulation.Step();

        Assert.Equal(Fix64.FromInt(targetDays), army.Food);
        Assert.Null(world.SpoilsRationsOf(general, army, 1));
        Assert.Equal(stock - order.Grain, market.Stock[order.Commodity]);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.ArmyRationsBoughtWithSpoils && e.ArmyA == army.Id);
        int custom = Custom(world, army, 10);
        SpoilsShareQuote split = Assert.IsType<SpoilsShareQuote>(world.QuoteSpoilsShare(general, custom));
        Assert.Equal(order.SpoilsBefore - order.Silver, split.Pool.Silver);
        int fullShare = full.SpoilsBefore - full.Silver - world.SpoilsKept(full.SpoilsBefore - full.Silver, custom);
        Assert.Equal(targetDays == 1, split.SoldiersShare > fullShare);
        WorldInvariants.Check(world, world.Day);
    }

    [Theory]
    [InlineData(200UL, 100, 99, 0, 90)]
    [InlineData(201UL, -100, 99, 0, 0)]
    [InlineData(202UL, 100, 24, 70, 0)]
    public void NpcCourtChoosesByTemperamentAndTheArmiesCondition(
        ulong seed, int ambition, int morale, int fatigue, int expectedKeep)
    {
        Simulation<CampaignWorld> simulation = Border(seed);
        CampaignWorld world = simulation.World;
        Army army = NpcCamp(world);
        Character general = world.CharacterById(army.General)!;
        Soul soul = world.SoulOf(general.Id)!;
        soul.Tempered = true;
        soul.Facets[(int)Facet.Ambition] = (sbyte)ambition;
        soul.Facets[(int)Facet.Compassion] = (sbyte)-ambition;
        soul.Facets[(int)Facet.Honor] = (sbyte)-ambition;
        soul.Facets[(int)Facet.Temperance] = (sbyte)-ambition;
        army.Food = Fix64.FromInt(3);
        army.Morale = Fix64.FromInt(morale);
        army.Fatigue = Fix64.FromInt(fatigue);
        world.SpoilsAfterBattle(army, Foe(world, army), army.Node);

        var court = new CampaignAi(army.Faction, army.Faction);
        Assert.DoesNotContain(CampaignAi.ForDelegated(army.Faction, army.Faction).Think(world),
            e => e is SettleNpcSpoilsCommand order && order.ArmyId == army.Id);
        RunNpcOrder(simulation, court, army);
        CampaignEvent sharing = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.SpoilsShared && e.ArmyA == army.Id);
        Assert.Equal(expectedKeep, world.RevelDefs[sharing.Value].Keep);
        Assert.Null(world.SpoilsOf(army.Id));
    }

    [Fact]
    public void HungryNpcKeepsItsLootUntilItCanBuyRationsThenSharesTheRemainder()
    {
        Simulation<CampaignWorld> simulation = Border(203);
        CampaignWorld world = simulation.World;
        Army army = NpcCamp(world);
        City market = world.CityAt(army.Node)!;
        var court = new CampaignAi(army.Faction, army.Faction);
        army.Food = Fix64.FromFraction(1, 10);
        world.SpoilsAfterBattle(army, Foe(world, army), army.Node);
        int spoils = world.SpoilsOf(army.Id)!.Silver;
        int staple = Enumerable.Range(0, world.CommodityList.Count)
            .First(index => world.CommodityList[index].Kind == CommodityKind.Staple);
        for (int i = 0; i < world.CommodityList.Count; i++)
        {
            if (world.CommodityList[i].Kind is CommodityKind.Staple or CommodityKind.Food)
                market.Stock[i] = market.Desired[i];
        }

        Assert.DoesNotContain(court.Think(world), e => e is SettleNpcSpoilsCommand order && order.ArmyId == army.Id);
        market.Stock[staple] += (long)army.Strength * CampaignWorld.SoldierGrain * 3;
        RunNpcOrder(simulation, court, army);

        CampaignEvent purchase = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.ArmyRationsBoughtWithSpoils);
        Assert.Equal(market.Region, purchase.Region);
        Assert.Equal(Fix64.Two, army.Food);
        Assert.Equal(spoils - purchase.Amount, world.SpoilsOf(army.Id)!.Silver);
        Assert.True(market.Stock[staple] >= market.Desired[staple]);

        RunNpcOrder(simulation, CampaignAi.ForDelegated(army.Faction, army.Faction), army, delegated: true);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.SpoilsShared && e.ArmyA == army.Id);
        Assert.Null(world.SpoilsOf(army.Id));
    }

    [Fact]
    public void ClaimedGeneralsKeepControlOfTheirOwnSpoils()
    {
        Simulation<CampaignWorld> simulation = Border(204);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        army.Food = Fix64.FromInt(3);
        army.State = ArmyState.Idle;
        world.SpoilsAfterBattle(army, Foe(world, army), army.Node);
        var court = new CampaignAi(army.Faction, army.Faction);
        Assert.DoesNotContain(court.Think(world), e => e is SettleNpcSpoilsCommand order && order.ArmyId == army.Id);

        simulation.Submit(new SettleNpcSpoilsCommand
        {
            Tick = world.Tick, PlayerId = army.Faction, Sequence = 1, ArmyId = army.Id,
        });
        simulation.Step();
        Assert.NotNull(world.SpoilsOf(army.Id));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.SpoilsShared && e.ArmyA == army.Id);
    }

    [Fact]
    public void IndependentNpcCaptainsAlsoSettleTheirSpoils()
    {
        Simulation<CampaignWorld> simulation = Border(205);
        CampaignWorld world = simulation.World;
        Army band = NpcCamp(world);
        Character captain = world.CharacterById(band.General)!;
        band.Faction = -1;
        band.Food = Fix64.FromInt(3);
        captain.Post = CharacterPost.Captain;
        captain.Faction = -1;
        captain.Army = band.Id;
        world.SpoilsAfterBattle(band, Foe(world, band), band.Node);

        int dawn = BandsAi.Hour * CampaignWorld.TicksPerHour;
        while (world.Tick < dawn)
            simulation.Step();

        Assert.DoesNotContain(new BandsAi(captain.Id).Think(world),
            e => e is SettleNpcSpoilsCommand order && order.ArmyId == band.Id);
        SettleNpcSpoilsCommand settle = Assert.Single(new BandsAi().Think(world).OfType<SettleNpcSpoilsCommand>(),
            order => order.ArmyId == band.Id);
        simulation.Submit(settle);
        simulation.Step();
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.SpoilsShared && e.ArmyA == band.Id);
        Assert.Null(world.SpoilsOf(band.Id));
    }

    private static Army NpcCamp(CampaignWorld world)
    {
        Army army = world.Armies.First(item => item.IsAlive && item.Faction >= 0 && item.General >= 0 && !item.Militia
            && world.CityAt(item.Node) is { Peril: < 2 } && world.Regions[item.Node].Owner == item.Faction);
        army.State = ArmyState.Idle;
        return army;
    }

    private static void RunNpcOrder(Simulation<CampaignWorld> simulation, CampaignAi court, Army army, bool delegated = false)
    {
        army.Delegated = delegated;
        SettleNpcSpoilsCommand order = Assert.Single(court.Think(simulation.World).OfType<SettleNpcSpoilsCommand>(),
            command => command.ArmyId == army.Id);
        simulation.Submit(order);
        simulation.Step();
    }

    private static Army Foe(CampaignWorld world, Army army) =>
        world.Armies.First(a => a.IsAlive && a.Id != army.Id && a.General >= 0 && a.Squads.Count > 0);

    private static int Custom(CampaignWorld world, Army army, int keep) =>
        world.RevelsFor(army).First(r => world.RevelDefs[r].Keep == keep && world.RevelDefs[r].Cultures.Count == 0);

    /// <summary>Claims a court general who leads an army, with the court at war.</summary>
    private static Character ClaimGeneral(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character general = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General && p.Faction >= 0
            && world.ArmyLedBy(p.Id) is { State: not ArmyState.InBattle });
        if (!world.AtWarWithAnyone(general.Faction))
        {
            world.SetStance(general.Faction, general.Faction == 0 ? 1 : 0, Stance.War);
        }

        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = 0, CharacterId = general.Id });
        simulation.Step();
        Assert.True(world.AtWarWithAnyone(general.Faction));
        return general;
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
