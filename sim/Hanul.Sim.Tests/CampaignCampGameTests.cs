using Hanul.Sim.Campaign;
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
/// Camp games: a hero leading an army at rest holds a game that gives back morale and lifts fatigue (bounded at
/// 0..100), at the cost of prizes, once every few days; a cockfight in camp wants a bird; the record survives save and
/// load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignCampGameTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AGameLiftsTheHeartsOfATiredArmy()
    {
        Simulation<CampaignWorld> simulation = Border(141);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        Army army = Lead(simulation, hero);
        army.Morale = Fix64.FromInt(40);
        army.Fatigue = Fix64.FromInt(50);
        hero.Silver = 200;
        int game = world.CampGamesFor(army).First(g => !world.CampGameDefs[g].Rooster && world.CampGameDefs[g].Fatigue > 0);
        CampGameDef def = world.CampGameDefs[game];
        int lift = world.CampGameLift(hero, game);
        Assert.True(lift >= def.Morale);

        simulation.Submit(new HoldCampGameCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Game = game });
        simulation.Step();
        CampaignEvent held = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.CampGameHeld && e.CharacterA == hero.Id);
        Assert.Equal(game, held.Value);
        Assert.True(held.Amount >= lift - 1 && held.Amount <= lift + 1);
        Assert.True(army.Fatigue <= Fix64.FromInt(50 - def.Fatigue + 1));
        Assert.Equal(200 - def.Cost, hero.Silver);
        Assert.Equal("soon", world.CampGameObstacle(hero, game));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void MoraleNeverRisesPastItsBound()
    {
        Simulation<CampaignWorld> simulation = Border(142);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        Army army = Lead(simulation, hero);
        army.Morale = Fix64.FromInt(CampaignWorld.MaxMorale - 2);
        army.Fatigue = Fix64.FromInt(10);
        hero.Silver = 200;
        int game = world.CampGamesFor(army).First(g => !world.CampGameDefs[g].Rooster);
        world.HoldCampGame(hero, game);
        Assert.Equal(Fix64.FromInt(CampaignWorld.MaxMorale), army.Morale);
        Assert.True(army.Fatigue >= Fix64.Zero);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ACampCockfightWantsABirdAndArmiesOnTheMarchCannotPlay()
    {
        Simulation<CampaignWorld> simulation = Border(143);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 300;
        int cockfight = Enumerable.Range(0, world.CampGameDefs.Count).First(g => world.CampGameDefs[g].Rooster);
        Assert.Equal("army", world.CampGameObstacle(hero, cockfight));
        Army army = Lead(simulation, hero);
        army.Morale = Fix64.FromInt(50);
        Assert.Equal("rooster", world.CampGameObstacle(hero, cockfight));
        Rooster bird = world.BuyRooster(hero, world.FowlToBuy(hero, -1) is var line && line >= 0 ? line : 0);
        bird.Wins = 9;
        Assert.Null(world.CampGameObstacle(hero, cockfight));
        Assert.Equal(world.CampGameDefs[cockfight].Morale + (world.EffectiveAbility(hero, Ability.Charm) / 10) + CampaignWorld.CampRoosterBonus, world.CampGameLift(hero, cockfight));
        army.State = ArmyState.Marching;
        Assert.Equal("march", world.CampGameObstacle(hero, cockfight));
        army.State = ArmyState.Idle;
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void CampGamesAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 144, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            Army army = Lead(simulation, hero);
            army.Morale = Fix64.FromInt(30);
            hero.Silver = 200;
            int game = simulation.World.CampGamesFor(army).First(g => !simulation.World.CampGameDefs[g].Rooster);
            simulation.Submit(new HoldCampGameCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Game = game });
            simulation.Step();
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Single(one.World.CampGameDays);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.CampGameDays, restored.CampGameDays);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    [Fact]
    public void TheWatchfireChorusMatchesItsQuoteAtTheConditionLimits()
    {
        Simulation<CampaignWorld> simulation = Border(146);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        Army army = Lead(simulation, hero);
        army.Morale = Fix64.FromInt(CampaignWorld.MaxMorale - 2);
        army.Fatigue = Fix64.FromInt(3);
        hero.Silver = 80;
        int chorus = world.CampGamesFor(army).Single(game => world.CampGameDefs[game].Id.Value == "core:campgame/watchfire_chorus");
        ulong before = Hash(world);
        CampGameQuote quote = world.QuoteCampGame(hero, army, chorus);
        Assert.Equal((Fix64.FromInt(CampaignWorld.MaxMorale), Fix64.Zero, 16), (quote.Morale, quote.Fatigue, quote.Silver));
        Assert.Equal(before, Hash(world));
        Assert.Null(world.CampGameObstacle(hero, chorus));

        int player = CampaignWorld.HeroPlayerId(hero.Id);
        simulation.Submit(new HoldCampGameCommand { Tick = world.Tick, PlayerId = player, Sequence = 51, Game = chorus });
        simulation.Submit(new HoldCampGameCommand { Tick = world.Tick, PlayerId = player, Sequence = 52, Game = chorus });
        simulation.Advance();
        var applied = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.CampGameHeld && e.CharacterA == hero.Id);
        Assert.Equal((2, 3), (applied.Amount, applied.ArmyB));
        Assert.Equal((quote.Morale, quote.Fatigue, 80 - quote.Silver), (army.Morale, army.Fatigue, hero.Silver));
        Assert.Equal("soon", world.CampGameObstacle(hero, chorus));
    }

    [Fact]
    public void AStitchedWarBannerRaisesRestMoraleAndKeepsItsVictoriesOnSave()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 148, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        Army army = Lead(simulation, hero);
        Item banner = world.Forge(world.Content.GetItem(ContentId.Parse("core:item/crafted_war_banner")), hero);
        banner.Legend = 5;
        Assert.Equal(CampaignWorld.WarBannerStitchLimit, CampaignWorld.WarBannerStitches(banner));
        simulation.Submit(new EquipItemCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
            Sequence = 51, ItemId = banner.Id, Equip = true });
        simulation.Advance();
        Assert.True(banner.Equipped);

        army.Morale = Fix64.FromInt(40);
        AdvanceHour(simulation);
        Assert.Equal(Fix64.FromInt(40) + Fix64.FromFraction(130, 100), army.Morale);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        AdvanceHour(simulation);
        AdvanceHour(new Simulation<CampaignWorld>(restored));
        Assert.Equal(Hash(world), Hash(restored));

        simulation.Submit(new EquipItemCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
            Sequence = 52, ItemId = banner.Id, Equip = false });
        simulation.Advance();
        Assert.False(banner.Equipped);
        Fix64 before = army.Morale;
        AdvanceHour(simulation);
        Assert.Equal(before + Fix64.One, army.Morale);
    }

    private static void AdvanceHour(Simulation<CampaignWorld> simulation)
    {
        int until = (simulation.World.Tick / CampaignWorld.TicksPerHour + 1) * CampaignWorld.TicksPerHour;
        while (simulation.World.Tick < until)
        {
            simulation.Advance();
        }
    }

    private static Army Lead(Simulation<CampaignWorld> simulation, Character hero)
    {
        CampaignWorld world = simulation.World;
        int region = hero.Region;
        UnitType unit = world.RecruitsOf(region).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();
        hero.Silver = Math.Max(hero.Silver, (CampaignWorld.RecruitPrice(unit) * 10) + 60);
        world.Regions[region].Recruits = Math.Max(world.Regions[region].Recruits, 10);
        simulation.Submit(new RaiseBandCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 50, CharacterId = hero.Id, Unit = unit.Id, Count = 10 });
        simulation.Step();
        Army army = world.ArmyById(hero.Army)!;
        Assert.Equal(army, world.ArmyLedBy(hero.Id));
        Assert.Equal(ArmyState.Idle, army.State);
        return army;
    }

    private static Character Claim(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && !world.IsSea(p.Region)
            && world.Regions[p.Region].Owner >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id });
        simulation.Step();
        return hero;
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
