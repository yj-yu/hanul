using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Oaths: a hero swears one at a time, is lifted while it stands, is paid when it is kept, pays when its days run
/// out, is released when a nemesis dies first, and the vow survives save, load and hashing.
/// </summary>
public sealed class CampaignOathTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AHeroSwearsByCommandOneOathAtATimeAndIsLiftedWhileItStands()
    {
        Simulation<CampaignWorld> simulation = Border(101);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        OathDef renown = Oath(OathKind.Renown);
        int charm = world.EffectiveAbility(hero, Ability.Charm);

        simulation.Submit(new SwearOathCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 10, Oath = renown.Id });
        simulation.Step();
        SwornOath oath = world.OathOf(hero.Id)!;
        Assert.Equal(renown.Id, oath.Oath);
        Assert.Equal(world.Day + renown.Days, oath.Until);
        Assert.Equal(Math.Min(Character.MaxAbility, charm + renown.Abilities["charm"]), world.EffectiveAbility(hero, Ability.Charm));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OathSworn && e.CharacterA == hero.Id);
        Assert.Equal("sworn", world.OathObstacle(hero, Oath(OathKind.Victories)));
        Assert.Equal("nemesis", world.OathObstacle(Others(world, hero), Oath(OathKind.Vengeance)));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AKeptOathPaysAndABrokenOneCosts()
    {
        Simulation<CampaignWorld> simulation = Border(102);
        CampaignWorld world = simulation.World;
        Character keeper = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General);
        // Use a courtier with no army and a short deadline. A long campaign can independently kill the
        // oath holder, which releases the oath before this test reaches the expiry rule.
        Character breaker = world.People.Where(p => p.IsAlive && p.Post == CharacterPost.Courtier && p.Army < 0 && p.Id != keeper.Id
                && p.IsAdultAt(world.Day, world.DaysPerYear) && p.AgeAt(world.Day, world.DaysPerYear) < 40)
            .OrderByDescending(p => p.BirthDay).ThenBy(p => p.Id).First();
        OathDef deeds = Oath(OathKind.Victories);
        world.Swear(keeper, deeds);
        world.Swear(breaker, deeds with { Days = 2 });
        keeper.Victories += deeds.Goal;
        int fame = keeper.Fame;
        StepDays(simulation, 1);
        Assert.Null(world.OathOf(keeper.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OathKept && e.CharacterA == keeper.Id);
        Assert.True(keeper.Fame >= fame + deeds.RewardFame - 5, "keeping the oath paid no renown");

        breaker.Fame = 50;
        breaker.Stress = 0;
        // Daily oath checks run at the end of the current campaign day.
        StepDays(simulation, 2);
        Assert.NotNull(world.OathOf(breaker.Id));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.OathBroken && e.CharacterA == breaker.Id);

        StepDays(simulation, 1);
        Assert.True(breaker.IsAlive);
        Assert.Null(world.OathOf(breaker.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OathBroken && e.CharacterA == breaker.Id);
        Assert.True(breaker.Fame < 50 || breaker.Stress > 0);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void APilgrimageNamesAFarRegionAndIsKeptByStandingThere()
    {
        Simulation<CampaignWorld> simulation = Border(103);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        SwornOath oath = world.Swear(hero, Oath(OathKind.Pilgrimage));
        Assert.True(oath.Target >= 0);
        Assert.NotEqual(world.LocationOf(hero), oath.Target);
        hero.Region = oath.Target;
        hero.TravelTo = -1;
        StepDays(simulation, 1);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OathKept && e.CharacterA == hero.Id);
    }

    [Fact]
    public void AShortPilgrimageUsesReachableLandAndAnIsolatedHeroCannotSwear()
    {
        CampaignSetup original = CampaignSetup.BorderWar(Content.Value, 106, Hanmoe, Cheonwon);
        int[] land = Enumerable.Range(0, original.Regions.Count).Where(i => !original.Regions[i].IsSea).Take(3).ToArray();
        int start = land[0], destination = land[1], isolated = land[2];
        // Keep exactly one two-way connection; all other regions are unreachable from this pair.
        Region[] regions = original.Regions.Select((r, i) => r with
        {
            Neighbours = i == start ? new[] { new RegionLink { Region = original.Regions[destination].Id } }
                : i == destination ? new[] { new RegionLink { Region = original.Regions[start].Id } }
                : Array.Empty<RegionLink>(),
        }).ToArray();
        var setup = new CampaignSetup(Content.Value, original.Seed, original.Factions, original.Armies, regions);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        OathDef pilgrimage = Oath(OathKind.Pilgrimage);

        hero.Region = isolated;
        Assert.Equal("place", world.OathObstacle(hero, pilgrimage));
        simulation.Submit(new SwearOathCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 10, Oath = pilgrimage.Id });
        simulation.Step();
        Assert.Null(world.OathOf(hero.Id));

        hero.Region = start;
        Assert.Null(world.OathObstacle(hero, pilgrimage));
        simulation.Submit(new SwearOathCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 11, Oath = pilgrimage.Id });
        simulation.Step();
        Assert.Equal(destination, world.OathOf(hero.Id)!.Target);
    }

    [Fact]
    public void AVengeanceIsReleasedWhenTheNemesisDiesFirst()
    {
        Simulation<CampaignWorld> simulation = Border(104);
        CampaignWorld world = simulation.World;
        Character avenger = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General && p.Faction == 0);
        Character foe = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General && p.Faction == 1);
        avenger.Nemesis = foe.Id;
        Assert.Null(world.OathObstacle(avenger, Oath(OathKind.Vengeance)));
        world.Swear(avenger, Oath(OathKind.Vengeance));
        foe.DeathDay = world.Day;
        StepDays(simulation, 1);
        Assert.Null(world.OathOf(avenger.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OathReleased && e.CharacterA == avenger.Id && e.CharacterB == foe.Id);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.OathBroken && e.CharacterA == avenger.Id);
    }

    [Fact]
    public void AnOathSurvivesSaveLoadAndHashing()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 105, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character general = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General);
        world.Swear(general, Oath(OathKind.Renown));
        StepDays(simulation, 1);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.OathOf(general.Id), restored.OathOf(general.Id));
    }

    [Fact]
    public void AReliefVowPaysTheTownInsteadOfTheCourierAndGivesPiety()
    {
        var (simulation, hero, mission, def) = StartReliefVow();
        CampaignWorld world = simulation.World;
        SwornOath sworn = world.OathOf(hero.Id)!;
        Assert.Equal(mission.Id, sworn.Target);
        Assert.Equal(mission.DueDay, sworn.Until);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 520, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(sworn, restored.OathOf(hero.Id));

        int beforeSilver = hero.Silver;
        int courtSilver = world.Factions[0].Silver;
        int piety = world.PietyOf(hero);
        world.Regions[mission.Region].Food = 0;
        hero.TravelTo = mission.Region;
        hero.ArriveTick = world.Tick;
        simulation.Step();
        Assert.Equal(MissionState.Done, mission.State);
        Assert.Equal(beforeSilver, hero.Silver);
        Assert.Equal(courtSilver - 24 - mission.RewardSilver, world.Factions[0].Silver);
        Assert.Equal(20 + def.ReliefGiftFood, world.Regions[mission.Region].Food);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionDone && e.CharacterA == hero.Id && e.Amount == 0);

        StepDays(simulation, 1);
        Assert.Null(world.OathOf(hero.Id));
        Assert.Equal(piety + def.RewardPiety, world.PietyOf(hero));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OathKept && e.CharacterA == hero.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReliefVowDistinguishesAnOutdatedContractFromAbandonment(bool withdrawn)
    {
        var (simulation, hero, mission, _) = StartReliefVow();
        CampaignWorld world = simulation.World;
        if (withdrawn)
        {
            world.Relieve(mission.Region, 1, by: 0);
        }
        else
        {
            simulation.Submit(new AbandonMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
                Sequence = 3, CharacterId = hero.Id, MissionId = mission.Id });
        }

        StepDays(simulation, 1);
        Assert.Null(world.OathOf(hero.Id));
        Assert.Equal(withdrawn ? MissionState.Withdrawn : MissionState.Failed, mission.State);
        Assert.Contains(world.Events, e => e.CharacterA == hero.Id
            && e.Kind == (withdrawn ? CampaignEventKind.OathReleased : CampaignEventKind.OathBroken));
        Assert.DoesNotContain(world.Events, e => e.CharacterA == hero.Id && e.Kind == CampaignEventKind.OathKept);
    }

    private static (Simulation<CampaignWorld> Simulation, Character Hero, Mission Mission, OathDef Def) StartReliefVow()
    {
        Simulation<CampaignWorld> simulation = Border(520);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        OathDef def = Oath(OathKind.ReliefDelivery);
        Assert.Equal("relief", world.OathObstacle(hero, def));

        int destination = world.CapitalOf(0);
        hero.Region = world.LinksOf(destination)[0];
        world.Factions[0].Silver = 600;
        int famine = Array.FindIndex(world.HardshipList.ToArray(), h => h.Id.Value == "core:hardship/famine");
        world.BreakOut(destination, famine);
        StepDays(simulation, 1);
        Mission mission = Assert.Single(world.Missions, m => m.Faction == 0 && m.Kind == MissionKind.DeliverRelief);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, CharacterId = hero.Id, MissionId = mission.Id });
        simulation.Step();
        Assert.Null(world.OathObstacle(hero, def));
        simulation.Submit(new SwearOathCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Oath = def.Id });
        simulation.Step();
        Assert.NotNull(world.OathOf(hero.Id));
        return (simulation, hero, mission, def);
    }

    private static OathDef Oath(OathKind kind) => Content.Value.Oaths.First(o => o.Kind == kind);

    private static Character Others(CampaignWorld world, Character hero) =>
        world.People.First(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.General && world.CharacterById(p.Nemesis) is null);

    private static Character Claim(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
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
