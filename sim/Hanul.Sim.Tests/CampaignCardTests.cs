using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Tavern cards: tactics lay a hand in their own order and beat one another in a circle on even hands, the day's
/// player at a table fits the place, a hero plays once a day for the stake, and a played game survives save and load.
/// </summary>
public sealed class CampaignCardTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EachTacticLaysTheHandInItsOwnOrder()
    {
        int[] hand = { 3, 9, 1, 7, 5 };
        Assert.Equal(new[] { 9, 7, 5 }, CampaignWorld.LayOrder(hand, CardTactic.Bold));
        Assert.Equal(new[] { 7, 5, 9 }, CampaignWorld.LayOrder(hand, CardTactic.Steady));
        Assert.Equal(new[] { 1, 9, 7 }, CampaignWorld.LayOrder(hand, CardTactic.Sly));
    }

    [Fact]
    public void OnEvenHandsSlyBeatsBoldBoldBeatsSteadyAndSteadyBeatsSly()
    {
        int[] hand = { 1, 2, 3, 4, 5 };
        int[] Lay(CardTactic t) => CampaignWorld.LayOrder(hand, t);
        Assert.Equal((2, 1), CampaignWorld.Score(Lay(CardTactic.Sly), 0, Lay(CardTactic.Bold), 0));
        Assert.Equal((2, 1), CampaignWorld.Score(Lay(CardTactic.Bold), 0, Lay(CardTactic.Steady), 0));
        Assert.Equal((2, 1), CampaignWorld.Score(Lay(CardTactic.Steady), 0, Lay(CardTactic.Sly), 0));
        Assert.Equal((0, 0), CampaignWorld.Score(Lay(CardTactic.Bold), 0, Lay(CardTactic.Bold), 0));
        Assert.Equal((3, 0), CampaignWorld.Score(Lay(CardTactic.Bold), 5, Lay(CardTactic.Bold), 0));
    }

    [Fact]
    public void TheDaysPlayerFitsThePlaceAndNoneSitsAtSea()
    {
        CampaignWorld world = Border(161).World;
        Assert.True(world.CardRivalDefs.Count >= 10);
        int land = 0;
        for (int region = 0; region < world.RegionCount; region++)
        {
            int rival = world.RivalAt(region, 20);
            Assert.Equal(rival, world.RivalAt(region, 20));
            if (world.IsSea(region))
            {
                Assert.Equal(-1, rival);
                continue;
            }

            Assert.InRange(rival, 0, world.CardRivalDefs.Count - 1);
            CardRivalDef def = world.CardRivalDefs[rival];
            int owner = world.Regions[region].Owner;
            Assert.True(def.Cultures.Count == 0 || (owner >= 0 && def.Cultures.Contains(world.Factions[owner].Culture)));
            land++;
        }

        Assert.True(land > 0);
    }

    [Fact]
    public void AHeroPlaysOnceADayForTheStake()
    {
        var simulation = Border(162);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 1000;
        Assert.Null(world.CardObstacle(hero));
        int rival = world.RivalAt(world.LocationOf(hero), world.Day);
        int stake = world.CardRivalDefs[rival].Stake;
        world.ClearEvents();
        simulation.Submit(new PlayCardsCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 5, Tactic = CardTactic.Sly });
        simulation.Step();

        CampaignEvent played = Assert.Single(world.Events, e => e.Kind is CampaignEventKind.CardsWon or CampaignEventKind.CardsLost or CampaignEventKind.CardsDrawn);
        Assert.Equal(hero.Id, played.CharacterA);
        Assert.Equal(rival, played.Value);
        int expected = played.Kind switch
        {
            CampaignEventKind.CardsWon => 1000 + stake,
            CampaignEventKind.CardsLost => 1000 - stake,
            _ => 1000,
        };
        Assert.Equal(expected, hero.Silver);
        Assert.Equal("played", world.CardObstacle(hero));

        world.ClearEvents();
        simulation.Submit(new PlayCardsCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 6, Tactic = CardTactic.Bold });
        simulation.Step();
        Assert.DoesNotContain(world.Events, e => e.Kind is CampaignEventKind.CardsWon or CampaignEventKind.CardsLost or CampaignEventKind.CardsDrawn);

        hero.Silver = 0;
        Assert.Equal("played", world.CardObstacle(hero));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void APlayedGameIsDeterministicAndSurvivesSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 163, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            hero.Silver = 1000;
            simulation.Submit(new PlayCardsCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 5, Tactic = CardTactic.Bold });
            StepDays(simulation, 2);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        int heroId = one.World.People.First(p => one.World.IsHero(p.Id)).Id;
        Assert.Equal(one.World.LastCardDay(heroId), restored.LastCardDay(heroId));
        Assert.True(restored.LastCardDay(heroId) >= 0);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    private static Character Claim(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && !world.IsSea(p.Region) && p.IsAdultAt(world.Day, world.DaysPerYear));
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
