using System.Text;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

public sealed class CampaignManorTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private readonly ITestOutputHelper _output;

    public CampaignManorTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static Simulation<CampaignWorld> Border(ulong seed = 7) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void Days(Simulation<CampaignWorld> simulation, int days)
    {
        for (int t = 0; t < days * CampaignWorld.TicksPerDay; t++)
        {
            simulation.Step();
        }
    }

    private static int Seq;

    private static T Cmd<T>(CampaignWorld world, int player, T command)
        where T : SimCommand => command with { Tick = world.Tick, PlayerId = player, Sequence = Seq++ };

    private static ContentId Estate(string name) => ContentId.Parse("core:estate/" + name);

    private static ContentId Ware(string name) => ContentId.Parse("core:ware/" + name);

    private static Manor SeatManor(CampaignWorld world, int faction) => world.ManorAt(world.CapitalOf(faction)) ?? throw new InvalidOperationException("no seat manor");

    private string Dump(CampaignWorld world, Manor manor)
    {
        var text = new StringBuilder();
        int[] cells = world.ManorCells(manor);
        for (int y = 0; y < Manor.GridHeight; y++)
        {
            for (int x = 0; x < Manor.GridWidth; x++)
            {
                int id = cells[y * Manor.GridWidth + x];
                if (x >= world.UsableWidth(manor))
                {
                    text.Append(' ');
                }
                else if (id < 0)
                {
                    text.Append('.');
                }
                else
                {
                    EstateDef def = world.EstateList[manor.BuildingById(id)!.Estate];
                    text.Append(def.Defense switch
                    {
                        EstateDefense.Wall => '#',
                        EstateDefense.Gate => 'G',
                        EstateDefense.Tower => 'T',
                        _ => def.Id.Name[0],
                    });
                }
            }

            text.Append('\n');
        }

        ManorDefense d = world.DefenseOf(manor);
        text.Append($"people {manor.People.Count} mood {manor.Happiness}/{manor.HappinessTarget} food {world.FoodStoredOf(manor)} eat {manor.LastEaten}/{manor.LastNeed} soldiers {d.Soldiers} enclosed {d.Enclosed} walls {d.Walls} purse {world.PurseOf(manor)}\n");
        for (int w = 0; w < world.WareList.Count; w++)
        {
            text.Append($"{world.WareList[w].Id.Name}={manor.Stores[w]} ");
        }

        return text.ToString();
    }

    [Fact]
    public void EveryCourtStartsWithAWorkingManorAtItsSeat()
    {
        CampaignWorld world = Border().World;
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Manor manor = SeatManor(world, f);
            Assert.Equal(ManorKind.Seat, manor.Kind);
            Assert.Equal(world.RulerOf(f)!.Id, manor.Lord);
            Assert.Equal(12, manor.People.Count);
            Assert.True(world.HousingOf(manor) >= 12, "everyone has a roof");
            Assert.All(manor.People, c => Assert.True(c.Home >= 0));
            Assert.Contains(manor.People, c => c.Job == CommonerJob.Worker);
            Assert.True(world.FoodStoredOf(manor) > 0);
        }
    }

    [Fact]
    public void StewardedManorsGrowOverASeason()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Days(simulation, 120);
        Manor manor = SeatManor(world, 0);
        _output.WriteLine(Dump(world, manor));
        Assert.True(manor.People.Count > 12, "a stewarded seat draws people in");
        Assert.True(manor.Buildings.Count > 8, "the steward builds");
    }

    private static void Do(Simulation<CampaignWorld> simulation, int player, SimCommand command)
    {
        simulation.Submit(Cmd(simulation.World, player, command));
        simulation.Step();
    }

    /// <summary>Takes the seat out of the steward's hands so a test sees only what it does itself.</summary>
    private static Manor OwnSeat(Simulation<CampaignWorld> simulation, int faction = 0)
    {
        Manor manor = SeatManor(simulation.World, faction);
        Do(simulation, faction, new ManorPolicyCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Steward = false });
        Assert.False(manor.Steward);
        return manor;
    }

    private static (int X, int Y) FreeSpot(CampaignWorld world, Manor manor, ContentId estate)
    {
        int e = world.EstateIndexOf(estate);
        for (int y = 0; y < Manor.GridHeight; y++)
        {
            for (int x = 0; x < world.UsableWidth(manor); x++)
            {
                if (world.FitObstacle(manor, e, x, y) is null)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException($"no room for {estate}");
    }

    private static ManorBuilding PlaceAndRaise(Simulation<CampaignWorld> simulation, Manor manor, ContentId estate, int player = 0)
    {
        CampaignWorld world = simulation.World;
        (int x, int y) = FreeSpot(world, manor, estate);
        Do(simulation, player, new PlaceEstateCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Estate = estate, X = x, Y = y });
        ManorBuilding built = Assert.Single(manor.Buildings, b => b.X == x && b.Y == y);
        Days(simulation, world.EstateList[built.Estate].Days + 1);
        Assert.True(built.Standing);
        return built;
    }

    private static void Stock(CampaignWorld world, Manor manor, string ware, int amount) => manor.Stores[world.WareIndexOf(Ware(ware))] = amount;

    private static int Stored(CampaignWorld world, Manor manor, string ware) => manor.Stores[world.WareIndexOf(Ware(ware))];

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    [Fact]
    public void PlacingABuildingPaysItsCostAndItStandsAfterItsDays()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Manor manor = OwnSeat(simulation);
        int silver = world.Factions[0].Silver;
        int wood = Stored(world, manor, "wood");
        EstateDef mill = Content.Value.GetEstate(Estate("mill"));
        (int x, int y) = FreeSpot(world, manor, mill.Id);
        Do(simulation, 0, new PlaceEstateCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Estate = mill.Id, X = x, Y = y });
        ManorBuilding site = Assert.Single(manor.Buildings, b => b.X == x && b.Y == y);
        Assert.False(site.Standing);
        Assert.Equal(wood - 10, Stored(world, manor, "wood"));
        Assert.True(world.Factions[0].Silver <= silver - mill.Silver + 5, "the treasury pays for a seat's works");

        // The same tiles cannot take a second building, and the other court cannot build here at all.
        Assert.Equal(ManorObstacle.Taken, world.FitObstacle(manor, world.EstateIndexOf(mill.Id), x, y));
        int count = manor.Buildings.Count;
        (int fx, int fy) = FreeSpot(world, manor, mill.Id);
        Do(simulation, 1, new PlaceEstateCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Estate = mill.Id, X = fx, Y = fy });
        Assert.Equal(count, manor.Buildings.Count);

        Days(simulation, mill.Days + 1);
        Assert.True(site.Standing);
    }

    [Fact]
    public void AStaffedChainTurnsGrainIntoCakes()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Manor manor = OwnSeat(simulation);
        Stock(world, manor, "wood", 60);
        ManorBuilding mill = PlaceAndRaise(simulation, manor, Estate("mill"));
        ManorBuilding bakery = PlaceAndRaise(simulation, manor, Estate("bakery"));
        Commoner miller = manor.People.First(c => c.Job == CommonerJob.Idle || c.Job == CommonerJob.Worker);
        Commoner baker = manor.People.First(c => c != miller);
        Do(simulation, 0, new AssignCommonerCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Commoner = miller.Id, Job = CommonerJob.Worker, Building = mill.Id });
        Do(simulation, 0, new AssignCommonerCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Commoner = baker.Id, Job = CommonerJob.Worker, Building = bakery.Id });
        Assert.Equal(mill.Id, miller.Work);
        Assert.Equal(bakery.Id, baker.Work);
        Stock(world, manor, "grain", 40);
        Stock(world, manor, "flour", 0);
        int cakes = Stored(world, manor, "bread");
        Days(simulation, 4);
        Assert.True(Stored(world, manor, "grain") < 40, "the mill grinds grain");
        Assert.True(Stored(world, manor, "bread") + manor.LastEaten * 4 > cakes, "the bakery steams the flour into cakes");

        // With no grain left, the mill stands idle and says so.
        Stock(world, manor, "grain", 0);
        Days(simulation, 2);
        Assert.False(mill.Supplied);
    }

    [Fact]
    public void HungerSoursTheMoodAndDrivesPeopleAway()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Manor manor = OwnSeat(simulation);
        int people = manor.People.Count;
        foreach (Commoner c in manor.People.ToArray())
        {
            Do(simulation, 0, new AssignCommonerCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Commoner = c.Id, Job = CommonerJob.Idle });
        }

        for (int day = 0; day < 6; day++)
        {
            for (int w = 0; w < world.WareList.Count; w++)
            {
                if (world.WareList[w].Kind == WareKind.Food)
                {
                    manor.Stores[w] = 0;
                }
            }

            Days(simulation, 1);
        }

        Assert.True(manor.Hungry >= 2);
        Assert.True(manor.HappinessTarget < 30, $"the hungry are unhappy ({manor.HappinessTarget})");
        Assert.True(manor.People.Count < people, "the hungry leave");
    }

    [Fact]
    public void AClosedRingOfWallsHoldsTheRegionLongerAndAGapOpensIt()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Manor manor = OwnSeat(simulation);
        int region = manor.Region;
        int walls = world.WallsOf(region);
        int capture = world.CaptureTicksRequired(region);
        Stock(world, manor, "wood", 400);
        Stock(world, manor, "stone", 200);
        world.Factions[0].Silver += 2000;

        BuildRing(simulation, manor);
        ManorDefense closed = world.DefenseOf(manor);
        _output.WriteLine(Dump(world, manor));
        Assert.True(closed.Enclosed);
        Assert.Equal(4, closed.Towers);
        Assert.Equal(100, closed.GateStrength);
        Assert.Equal(2, closed.Walls);
        Assert.Equal(walls + 2, world.WallsOf(region));
        Assert.True(world.CaptureTicksRequired(region) > capture);

        // Pull one stretch down and the ring is open again.
        ManorBuilding stretch = manor.Buildings.First(b => world.EstateList[b.Estate].Id == Estate("palisade"));
        Do(simulation, 0, new DemolishEstateCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Building = stretch.Id });
        Assert.False(world.DefenseOf(manor).Enclosed);
        Assert.Equal(walls, world.WallsOf(region));
    }

    /// <summary>A palisade one tile in from the edge of the land, a gate on the south side and towers at the corners.</summary>
    private static void BuildRing(Simulation<CampaignWorld> simulation, Manor manor)
    {
        CampaignWorld world = simulation.World;
        int width = world.UsableWidth(manor);
        for (int x = 1; x <= width - 2; x++)
        {
            for (int y = 1; y <= Manor.GridHeight - 2; y++)
            {
                if (x != 1 && x != width - 2 && y != 1 && y != Manor.GridHeight - 2)
                {
                    continue;
                }

                bool corner = (x == 1 || x == width - 2) && (y == 1 || y == Manor.GridHeight - 2);
                string piece = corner ? "tower" : y == Manor.GridHeight - 2 && x == width / 2 ? "gate" : "palisade";
                Assert.Null(world.FitObstacle(manor, world.EstateIndexOf(Estate(piece)), x, y));
                simulation.Submit(Cmd(world, 0, new PlaceEstateCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Estate = Estate(piece), X = x, Y = y }));
            }
        }

        simulation.Step();
        Days(simulation, 3);
    }

    [Fact]
    public void AnAssaultOnAWalledManorIsFoughtAtItsWallsWithItsGarrison()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Manor manor = OwnSeat(simulation);
        Stock(world, manor, "wood", 400);
        Stock(world, manor, "stone", 200);
        world.Factions[0].Silver += 2000;
        BuildRing(simulation, manor);
        Stock(world, manor, "bows", 2);
        foreach (Commoner c in manor.People.Take(2).ToArray())
        {
            Do(simulation, 0, new AssignCommonerCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Commoner = c.Id, Job = CommonerJob.Soldier });
        }

        Army holder = world.Armies.First(a => a.IsAlive && a.Faction == 0 && !a.Militia);
        holder.Node = manor.Region;
        Army raider = world.Armies.First(a => a.IsAlive && a.Faction == 1 && !a.Militia);
        var battle = new PendingBattle(9999, raider.Id, holder.Id, manor.Region, world.Tick);
        ManorSiege siege = world.ManorSiegeOf(battle)!;
        Assert.Equal(holder.Id, siege.Defender);
        Assert.Equal(raider.Id, siege.Attacker);
        Assert.Equal(CampaignBattles.ManorWorks(siege.Defense, world.RegionData(manor.Region).Terrain),
            Assert.IsType<Assault>(CampaignBattles.AssaultOf(world, battle)).Works);
        Assert.False(CampaignBattles.AssaultFromB(world, battle), "the besiegers are army A and already come from the left");

        BattleSetup field = CampaignBattles.Setup(world, battle, 77);
        Assert.True(field.Field.HasWalls);
        Assert.Equal(holder.Squads.Count + 1, field.Armies[1].Squads.Count);
        Assert.Equal(2 * CampaignWorld.MenPerSoldier, field.Armies[1].Squads[^1].Soldiers);
        DeploymentForce defending = CampaignBattles.DeploymentForceOf(world, holder, CampaignBattles.AssaultOf(world, battle));
        Assert.Equal(field.Armies[1].Squads.Sum(squad => squad.Soldiers), defending.Total);
        Assert.Equal(2 * CampaignWorld.MenPerSoldier, defending.Garrison);
        Assert.Equal(field.Armies[1].Squads.Where(squad => world.Content.GetUnit(squad.UnitType).Stats.IsRanged)
            .Sum(squad => squad.Soldiers), defending.Ranged);


        // Swapped, the same assault still comes from the left.
        var swapped = new PendingBattle(9998, holder.Id, raider.Id, manor.Region, world.Tick);
        Assert.True(CampaignBattles.AssaultFromB(world, swapped));
        Assert.True(CampaignBattles.Setup(world, swapped, 77, armyBOnLeft: true).Field.HasWalls);
        Assert.False(CampaignBattles.Setup(world, swapped, 77).Field.HasWalls, "a defender who wants the left fights in the open");
    }

    [Fact]
    public void ArmedCommonersMusterIntoTheRegionsLevy()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Manor manor = OwnSeat(simulation);
        Stock(world, manor, "spears", 3);
        Stock(world, manor, "bows", 1);
        Commoner[] picked = manor.People.Take(4).ToArray();
        foreach (Commoner c in picked)
        {
            Do(simulation, 0, new AssignCommonerCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Commoner = c.Id, Job = CommonerJob.Soldier });
        }

        // The hall quarters five; the armoury hands out the best weapon first.
        Assert.All(picked, c => Assert.Equal(CommonerJob.Soldier, c.Job));
        Assert.Equal(world.WareIndexOf(Ware("bows")), picked[0].Arms);
        Assert.Equal(0, Stored(world, manor, "spears") + Stored(world, manor, "bows"));
        Assert.Equal(4, world.DefenseOf(manor).Soldiers);

        Commoner unarmed = manor.People.First(c => c.Job != CommonerJob.Soldier);
        Assert.Equal(ManorObstacle.Arms, world.AssignObstacle(manor, unarmed, CommonerJob.Soldier, -1, null));

        // Discharged soldiers hand their arms back.
        Do(simulation, 0, new AssignCommonerCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Commoner = picked[3].Id, Job = CommonerJob.Idle });
        Assert.Equal(1, Stored(world, manor, "spears"));

        int people = manor.People.Count;
        int recruits = world.Regions[manor.Region].Recruits;
        int target = world.MusterTarget(manor);
        Do(simulation, 0, new MusterCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id });
        Assert.Equal(people - 3, manor.People.Count);
        Assert.Equal(3, manor.Mustered);
        if (target < 0)
        {
            Assert.True(world.Regions[manor.Region].Recruits >= recruits + 3 * CampaignWorld.MenPerSoldier - world.RecruitsPerDay(manor.Region) * 2);
        }

        Assert.Equal(0, world.DefenseOf(manor).Soldiers);
    }

    [Fact]
    public void ATalentedCommonerIsRaisedIntoTheCourtAsAnOfficerOfANewHouse()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Manor manor = OwnSeat(simulation);
        Commoner talent = manor.People[0];
        Commoner plain = manor.People[1];
        talent.Brawn = 18;
        talent.Wits = 9;
        plain.Brawn = plain.Craft = plain.Wits = 5;
        Assert.Equal(ManorObstacle.Talent, world.PromoteObstacle(manor, plain));
        Assert.Null(world.PromoteObstacle(manor, talent));
        int people = world.People.Count;
        int houses = world.Houses.Count;
        string name = talent.GivenName;
        Do(simulation, 0, new PromoteCommonerCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Commoner = talent.Id });
        Assert.DoesNotContain(talent, manor.People);
        Assert.Equal(people + 1, world.People.Count);
        Character officer = world.People[^1];
        Assert.Equal(name, officer.GivenName);
        Assert.Equal(0, officer.Faction);
        Assert.Equal(CharacterPost.Courtier, officer.Post);
        Assert.Equal(20 + 18 * 3, officer.Valour);
        Assert.Equal(houses + 1, world.Houses.Count);
        Assert.Contains(officer.Deeds, d => d.Kind == DeedKind.RoseFromCommons);
        Assert.Equal(1, manor.Promoted);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroBuysAHoldingWhereTheyStandAndRunsItThemselves()
    {
        Simulation<CampaignWorld> simulation = Border(11);
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear) && !world.IsSeat(p.Region) && world.ManorAt(p.Region) is null);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Do(simulation, player, new ClaimHeroCommand { Tick = 0, PlayerId = 0, Sequence = 0, CharacterId = hero.Id });
        hero.Silver = CampaignWorld.HoldingPrice - 1;
        int region = world.LocationOf(hero);
        Assert.Equal(ManorObstacle.Silver, world.FoundObstacle(player, region));
        hero.Silver = CampaignWorld.HoldingPrice + 50;
        Do(simulation, player, new FoundManorCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = region });
        Manor manor = world.ManorAt(region)!;
        Assert.Equal(ManorKind.Holding, manor.Kind);
        Assert.Equal(hero.Id, manor.Lord);
        Assert.InRange(hero.Silver, 50, 60);
        Assert.False(manor.Steward);
        Assert.True(world.MayManage(player, manor));
        Assert.False(world.MayManage(world.Regions[region].Owner, manor), "the court does not run a hero's own holding");
        Assert.Equal(4, manor.People.Count);

        // A promoted commoner of a hero without a court rides with them.
        Commoner gifted = manor.People[0];
        gifted.Wits = 16;
        hero.Silver = 100;
        Do(simulation, player, new PromoteCommonerCommand { Tick = 0, PlayerId = 0, Sequence = 0, Manor = manor.Id, Commoner = gifted.Id });
        Character companion = world.People[^1];
        Assert.Equal(CharacterPost.Companion, companion.Post);
        Assert.Equal(hero.Id, companion.Follows);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 2)]
    public void AManorSiegeIsFoughtAtTheManorsOwnWalls(int towers, int posterns)
    {
        ContentDatabase content = Content.Value;
        var blocks = new List<(ContentId, int)> { (content.UnitsOf(Hanmoe)[0].Id, 60) };
        var works = new SiegeWorks(Thickness: 3, Towers: towers, GatePercent: 180, GateHalfWidth: 3);
        BattleSetup setup = BattleSetup.ManorSiege(content, 5, Cheonwon, blocks, Hanmoe, blocks, works, Terrain.Plain);
        Assert.Equal(BattleWorld.GateMaxHp * 180 / 100, setup.GateHp);
        Battlefield field = setup.Field;
        Assert.True(field.HasWalls);
        Assert.Equal(Ground.Wall, field.At(BattleSetup.SiegeWallX + 2, 10));
        int bastions = 0;
        for (int y = 0; y < field.Size; y++)
        {
            if (field.At(BattleSetup.SiegeWallX - 1, y) == Ground.Wall)
            {
                bastions++;
            }
        }

        Assert.Equal(towers * 3, bastions);
        BattleWorld battle = BattleWorld.Create(setup);
        Assert.Equal(posterns, battle.PosternRows.Count);
        Assert.True(battle.IsSiege);
        Assert.Equal(setup.GateHp, battle.GateHp);
        Assert.True(battle.InsideWalls(FixVec2Of(BattleSetup.SiegeWallX + 4, 100)));
    }

    private static Hanul.Sim.Numerics.FixVec2 FixVec2Of(int x, int y) => Hanul.Sim.Numerics.FixVec2.FromInts(x, y);

    [Fact]
    public void ManorsSaveLoadAndHashTheSameAndRunTheSameTwice()
    {
        Simulation<CampaignWorld> first = Border(3);
        Simulation<CampaignWorld> second = Border(3);
        Days(first, 45);
        Days(second, 45);
        Assert.Equal(Hash(first.World), Hash(second.World));
        CampaignWorld world = first.World;
        Assert.True(world.Manors.Count >= 2);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 3, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        for (int m = 0; m < world.Manors.Count; m++)
        {
            Assert.Equal(world.Manors[m].People.Count, copy.Manors[m].People.Count);
            Assert.Equal(world.Manors[m].Stores, copy.Manors[m].Stores);
            Assert.Equal(world.DefenseOf(world.Manors[m]), copy.DefenseOf(copy.Manors[m]));
        }

        // The copy carries on exactly as the original does.
        var resumed = new Simulation<CampaignWorld>(copy);
        Days(first, 10);
        Days(resumed, 10);
        Assert.Equal(Hash(first.World), Hash(resumed.World));
    }

    [Fact]
    public void AGrantedFiefGetsAManorTheHolderIsLordOf()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int region = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0 && !world.IsSeat(r) && world.ManorAt(r) is null);
        Character member = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Post is CharacterPost.General or CharacterPost.Courtier && p.Fief < 0);
        member.Merit = 200;
        Do(simulation, 0, new GrantFiefCommand { Tick = 0, PlayerId = 0, Sequence = 0, CharacterId = member.Id, Region = region });
        Assert.Equal(region, member.Fief);
        Manor manor = world.ManorAt(region)!;
        Assert.Equal(ManorKind.Fief, manor.Kind);
        Assert.Equal(member.Id, manor.Lord);
        Assert.True(manor.Steward);
        int silver = member.Silver;
        Days(simulation, 3);
        Assert.True(member.Silver >= silver, "the levy goes to the holder's purse");
    }
}
