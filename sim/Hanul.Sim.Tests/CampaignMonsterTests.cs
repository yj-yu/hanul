using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Monster hunts: beasts settle on their own ground on a fixed rhythm and eat the granary, an army strong enough kills
/// them, a hero's hunt pays the bounty and the trophy or wounds the beast, unkilled beasts move on, and the beasts
/// survive save, load and hashing.
/// </summary>
public sealed class CampaignMonsterTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void BeastsSettleOnTheirGroundAndEatTheGranary()
    {
        var simulation = Border(141);
        CampaignWorld world = simulation.World;
        StepDays(simulation, CampaignWorld.FirstMonsterDay + 1 - world.Day);
        Monster monster = Assert.Single(world.Monsters);
        MonsterDef def = world.DefOf(monster);
        Region lair = world.RegionData(monster.Region);
        Assert.False(lair.IsSea);
        Assert.True(def.Terrains.Count == 0 || def.Terrains.Contains(lair.Terrain.ToString().ToLowerInvariant()));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MonsterAppeared && e.Amount == monster.Id && e.Region == monster.Region);

        world.Regions[monster.Region].Food = 100;
        bool armyThere = world.Armies.Any(a => a.IsAlive && a.Node == monster.Region);
        StepDays(simulation, 1);
        if (world.MonsterIn(monster.Region) is not null && !armyThere)
        {
            Assert.True(world.Regions[monster.Region].Food <= 100 - def.Ravage + 50, "the granary was not eaten");
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AStrongHeroKillsTheBeastForBountyAndTrophyAndAWeakOneWoundsIt()
    {
        var simulation = Border(142);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int kind = IndexOf(world, world.MonsterDefs.Where(d => d.Trophy is not null).MinBy(d => d.Might)!);
        MonsterDef def = world.MonsterDefs[kind];
        int region = world.LocationOf(hero);
        Monster beast = world.Settle(kind, region);
        Assert.Null(world.HuntObstacle(hero));

        hero.Set(Ability.Valour, 10);
        int fame = hero.Fame;
        Assert.False(world.Hunt(hero, beast) && world.HuntMightOf(hero) + CampaignWorld.HuntLuck < def.Might);
        if (world.MonsterIn(region) is { } wounded)
        {
            Assert.Equal(1, wounded.Wounds);
            Assert.Equal(def.Might - CampaignWorld.MonsterWoundMight, world.MightOf(wounded));
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MonsterHuntFailed && e.CharacterA == hero.Id);
        }

        hero.Set(Ability.Valour, Character.MaxAbility);
        Monster target = world.MonsterIn(region) ?? world.Settle(kind, region);
        int silver = hero.Silver;
        int items = world.Items.Count(i => i.Owner == hero.Id);
        Assert.True(world.Hunt(hero, target));
        Assert.Null(world.MonsterIn(region));
        Assert.True(hero.Fame >= fame + def.Fame);
        Assert.True(hero.Silver >= silver);
        Assert.Equal(items + 1, world.Items.Count(i => i.Owner == hero.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MonsterSlain && e.CharacterA == hero.Id && e.Amount == target.Id);
        Assert.Equal("none", world.HuntObstacle(hero));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHuntCommandOnlyWorksWhereTheBeastIs()
    {
        var simulation = Border(143);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Set(Ability.Valour, Character.MaxAbility);
        int here = world.LocationOf(hero);
        int elsewhere = Enumerable.Range(0, world.RegionCount).First(r => r != here && !world.RegionData(r).IsSea);
        world.Settle(0, elsewhere);
        simulation.Submit(new HuntMonsterCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 5 });
        simulation.Step();
        Assert.NotNull(world.MonsterIn(elsewhere));

        world.Settle(0, here);
        simulation.Submit(new HuntMonsterCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 6 });
        simulation.Step();
        Assert.Contains(world.Events, e => e.Kind is CampaignEventKind.MonsterSlain or CampaignEventKind.MonsterHuntFailed && e.CharacterA == hero.Id);
    }

    [Fact]
    public void BaitChangesTheOddsAndUsesOneRationOnlyAgainstTheExpectedBeast()
    {
        var simulation = Border(146);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int here = Enumerable.Range(0, world.RegionCount).First(world.HasTown);
        hero.Region = here;
        hero.Silver = 100;
        simulation.Submit(new PackCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 4, Meals = 1,
        });
        simulation.Step();
        Assert.Equal(1, world.DailyOf(hero.Id)?.Rations);

        int kind = IndexOf(world, world.MonsterDefs.MinBy(d => d.Might)!);
        Monster beast = world.Settle(kind, here);
        hero.Set(Ability.Valour, world.MightOf(beast) - 4);
        Assert.InRange(world.WinningHuntRolls(hero, beast), 1, CampaignWorld.HuntLuck);
        Assert.Equal(CampaignWorld.HuntLuck + 1, world.WinningHuntRolls(hero, beast, bait: true));

        var daily = world.DailyOf(hero.Id)!;
        daily.Rations = 1;
        HuntWithBait(beast.Id + 1, sequence: 5);
        Assert.Equal(1, daily.Rations);
        Assert.Contains(beast, world.Monsters);

        daily.Rations = 0;
        HuntWithBait(beast.Id, sequence: 6);
        Assert.Equal(0, daily.Rations);
        Assert.Contains(beast, world.Monsters);

        daily.Rations = 1;
        int silver = hero.Silver;
        int bounty = world.HuntBounty(beast);
        HuntWithBait(beast.Id, sequence: 7);
        Assert.Equal(0, daily.Rations);
        Assert.DoesNotContain(beast, world.Monsters);
        Assert.Equal(silver + bounty, hero.Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MonsterSlain && e.Amount == beast.Id);

        void HuntWithBait(int target, int sequence)
        {
            simulation.Submit(new HuntMonsterCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence,
                Target = target, Bait = true,
            });
            simulation.Step();
        }
    }

    [Fact]
    public void AnArmyWithEnoughMenKillsTheBeastAndUnkilledBeastsMoveOn()
    {
        var simulation = Border(144);
        CampaignWorld world = simulation.World;
        Army army = world.Armies.First(a => a.IsAlive && !a.Militia && a.Faction >= 0 && !a.AtSea);
        int kind = IndexOf(world, world.MonsterDefs.OrderBy(d => d.Might).First());
        Monster beast = world.Settle(kind, army.Node);
        Assert.True(army.Strength >= world.MightOf(beast), "the test army is too small for the weakest beast");
        StepDays(simulation, 1);
        Assert.DoesNotContain(world.Monsters, m => m.Id == beast.Id);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MonsterSlain && e.Amount == beast.Id && e.CharacterA == army.General);

        int empty = Enumerable.Range(0, world.RegionCount).First(r => !world.RegionData(r).IsSea && world.MonsterIn(r) is null && !world.Armies.Any(a => a.IsAlive && a.Node == r));
        int big = IndexOf(world, world.MonsterDefs.OrderByDescending(d => d.Might).First());
        Monster lingering = world.Settle(big, empty);
        StepDays(simulation, world.MonsterDefs[big].Days + 1);
        Assert.True(world.Monsters.All(m => m.Id != lingering.Id), "the beast never moved on or was killed");
        Assert.Contains(world.Events, e => e.Kind is CampaignEventKind.MonsterLeft or CampaignEventKind.MonsterSlain && e.Amount == lingering.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void BeastsSurviveSaveLoadAndHashing()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 145, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        StepDays(one, CampaignWorld.FirstMonsterDay + 2);
        StepDays(two, CampaignWorld.FirstMonsterDay + 2);
        Assert.NotEmpty(one.World.Monsters);
        one.World.Monsters[0].Wounds = 2;
        two.World.Monsters[0].Wounds = 2;
        Assert.Equal(Hash(one.World), Hash(two.World));

        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.Monsters.Count, restored.Monsters.Count);
        Assert.Equal(2, restored.Monsters[0].Wounds);
        one.World.Monsters[0].Wounds = 3;
        Assert.NotEqual(Hash(one.World), Hash(restored));
    }

    private static int IndexOf(CampaignWorld world, MonsterDef def)
    {
        for (int i = 0; i < world.MonsterDefs.Count; i++)
        {
            if (world.MonsterDefs[i].Id == def.Id)
            {
                return i;
            }
        }

        throw new InvalidOperationException(def.Id.ToString());
    }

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
