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

/// <summary>
/// The hero's road: a drifter raises a band for silver, commands only what they lead, pays wages or watches men desert,
/// hires out to courts at war, scatters outlaws for bounty, sells beaten generals back on the field, and may swear to a
/// court or leave it. Each test also runs the world invariants so the road never contradicts the courts.
/// </summary>
public sealed class CampaignHeroTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void ADrifterRaisesABandForSilverAndLeadsItAsCaptain()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        int region = hero.Region;
        UnitType unit = Foot(world, region);
        int silver = hero.Silver = CampaignWorld.RecruitPrice(unit) * 12 + 30;
        int waiting = world.Regions[region].Recruits = 40;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        Raise(simulation, hero, unit, 12, ref sequence);

        Assert.Equal(CharacterPost.Captain, hero.Post);
        Assert.True(hero.Army >= 0, "the captain leads nothing");
        Army band = world.ArmyById(hero.Army)!;
        Assert.True(band.Free && !band.Outlaw && band.IsAlive, "the band is not a free band");
        Assert.Equal(hero.Id, band.General);
        Assert.Equal(12, band.Strength);
        Assert.Equal(region, band.Node);
        Assert.Equal(-1, hero.Region);
        Assert.Equal(silver - CampaignWorld.RecruitPrice(unit) * 12, hero.Silver);
        Assert.Equal(waiting - 12, world.Regions[region].Recruits);
        Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.RaisedBand && d.Subject == region);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BandRaised && e.CharacterA == hero.Id && e.Amount == 12);
        world.ClearEvents();

        Raise(simulation, hero, unit, 2, ref sequence);
        Assert.Equal(14, band.Strength);
        Assert.Single(band.Squads);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BandGrew && e.Amount == 2);

        int left = world.Regions[region].Recruits;
        Assert.Equal("silver", world.RaiseObstacle(hero, unit.Id, left));
        Assert.Equal("recruits", world.RaiseObstacle(hero, unit.Id, left + 1));
        Assert.Equal("unit", world.RaiseObstacle(hero, ContentId.Parse("core:unit/barga_giants"), 1));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroCommandsOnlyTheArmyTheyLeadAndNobodyElseCommandsIt()
    {
        Simulation<CampaignWorld> simulation = Border(4);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        int sequence = 0;
        Army band = RaiseBand(simulation, hero, 10, ref sequence);
        Army other = world.Armies.First(a => a.Faction == 0 && !a.Militia && a.IsAlive && a.Id != band.Id);
        int target = world.LinksOf(other.Node)[0];
        int player = CampaignWorld.HeroPlayerId(hero.Id);

        simulation.Submit(new ArmyMoveCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, ArmyId = other.Id, Target = world.RegionData(target).Id });
        simulation.Submit(new ArmyMoveCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, ArmyId = band.Id, Target = world.RegionData(world.LinksOf(band.Node)[0]).Id });
        simulation.Step();
        Assert.Empty(other.Path);
        Assert.Equal(ArmyState.Idle, other.State);
        Assert.Empty(band.Path);

        simulation.Submit(new ArmyMoveCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, ArmyId = band.Id, Target = world.RegionData(world.LinksOf(band.Node)[0]).Id });
        simulation.Step();
        Assert.True(band.State == ArmyState.Marching || band.Path.Count > 0, "the hero's band did not march");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AnUnpaidBandDesertsUntilItsCaptainIsBackOnTheRoad()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        int sequence = 0;
        Army band = RaiseBand(simulation, hero, 10, ref sequence);
        hero.Silver = 0;
        int before = band.Strength;
        StepDays(simulation, 1);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Deserted && e.ArmyA == band.Id && e.Amount == 1);
        Assert.Equal(before - 1, band.Strength);
        world.ClearEvents();

        for (int day = 0; day < 12 && band.IsAlive; day++)
        {
            hero.Silver = 0;
            StepDays(simulation, 1);
            world.ClearEvents();
        }

        Assert.False(band.IsAlive, "a band nobody pays should melt away");
        Assert.Equal(CharacterPost.Drifter, hero.Post);
        Assert.Equal(-1, hero.Army);
        Assert.True(hero.Region >= 0, "the captain is nowhere");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ABandBuysItsFoodAndPaysItsWagesFromTheCaptainsPurse()
    {
        Simulation<CampaignWorld> simulation = Border(6);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        int sequence = 0;
        Army band = RaiseBand(simulation, hero, 20, ref sequence);
        hero.Silver = 100;
        world.Regions[band.Node].Food = Math.Max(world.Regions[band.Node].Food, 20);
        int foodBefore = world.Regions[band.Node].Food;
        StepDays(simulation, 1);
        Assert.Equal(Fix64.FromInt(CampaignWorld.MaxFoodDays), band.Food);
        int bought = CampaignWorld.MaxFoodDays - 2;
        Assert.Equal(foodBefore - bought, world.Regions[band.Node].Food);
        Assert.Equal(100 - CampaignWorld.WagesOf(band) - bought * CampaignWorld.FoodPrice, hero.Silver);
        Assert.Equal(20, band.Strength);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void OutlawsGatherWhereNoArmyStandsAndRobTheLandAndItsLord()
    {
        Simulation<CampaignWorld> simulation = Border(7);
        CampaignWorld world = simulation.World;
        int region = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner >= 0 && !world.Armies.Any(a => a.IsAlive && a.Node == r));
        int owner = world.Regions[region].Owner;
        Army outlaws = world.SpawnOutlaws(region)!;
        Assert.True(outlaws.Outlaw && outlaws.Free, "not an outlaw band");
        Assert.InRange(outlaws.Strength, 12, 27);
        Assert.True(outlaws.General < 0 || world.People[outlaws.General].Post == CharacterPost.Chief, "the band is led by somebody who is not its chief");
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OutlawsGathered && e.ArmyA == outlaws.Id);

        Army court = world.Armies.First(a => a.Faction == owner && !a.Militia);
        Assert.True(world.Hostile(outlaws, court), "outlaws should fight the court's army");
        Assert.True(world.HostileTo(outlaws, owner));
        Army more = world.SpawnOutlaws(Enumerable.Range(0, world.RegionCount).Last(r => !world.Armies.Any(a => a.IsAlive && a.Node == r)))!;
        Assert.False(world.Hostile(outlaws, more), "outlaws do not fight outlaws");
        world.ClearEvents();

        int treasury = world.Factions[owner].Silver;
        int food = world.Regions[region].Food;
        Character? chief = world.CharacterById(outlaws.General);
        int hoard = chief?.Silver ?? 0;
        int net = StepDaysCounting(simulation, 2, owner);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RaidBegun && e.ArmyA == outlaws.Id);
        Assert.True(outlaws.Loot > 0, "outlaws took no silver");
        Assert.True(world.Regions[region].Food < food, "the granary was not touched");
        // What the lord lost is what the band carries plus what its chief, if it has one, has banked, less what
        // it took from the town's stalls rather than the lord's purse.
        Assert.Equal(treasury - outlaws.Loot - ((chief?.Silver ?? 0) - hoard) + outlaws.Plundered + net, world.Factions[owner].Silver);
        Assert.Equal(-1, world.Regions[region].CapturingFaction);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ScatteringOutlawsPaysTheGeneralBountyAndLoot()
    {
        Simulation<CampaignWorld> simulation = Border(8);
        CampaignWorld world = simulation.World;
        Army court = world.Armies.First(a => a.Faction == 0 && !a.Militia && a.General >= 0 && a.Node >= 0 && world.Regions[a.Node].Owner == 0);
        Character general = world.CharacterById(court.General)!;
        Army outlaws = world.SpawnOutlaws(court.Node)!;
        Character? chief = world.CharacterById(outlaws.General);
        outlaws.Loot = 50;
        int men = outlaws.Strength;
        int purse = general.Silver;
        int treasury = world.Factions[0].Silver;
        simulation.Step();
        PendingBattle battle = Assert.Single(world.PendingBattles);
        Assert.Contains(outlaws.Id, new[] { battle.ArmyA, battle.ArmyB });

        int sequence = 0;
        simulation.Submit(CampaignBattles.FightHeadless(world, battle, 6000, -1, sequence++));
        simulation.Step();
        Assert.False(outlaws.IsAlive, "a court's army should scatter a dozen outlaws");
        // A chief's name, as it stands after the defeat, is on the bounty too.
        int bounty = CampaignWorld.OutlawBountyBase + men / 2 + (chief?.Fame ?? 0) / 2;
        Assert.Equal(purse + bounty + 50 + CampaignWorld.VictorySpoils, general.Silver);
        Assert.Equal(treasury - bounty, world.Factions[0].Silver);
        Assert.Contains(general.Deeds, d => d.Kind == DeedKind.ScatteredOutlaws && d.Subject == court.Node);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OutlawsScattered && e.CharacterA == general.Id && e.Amount == bounty + 50);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ACourtAtWarHiresABandAndTheBandFightsItsEnemiesForPay()
    {
        Simulation<CampaignWorld> simulation = Border(9);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        hero.Region = world.CapitalOf(0);
        int sequence = 0;
        Army band = RaiseBand(simulation, hero, 20, ref sequence);
        Assert.Null(world.ContractObstacle(0, hero));
        Assert.Equal("place", world.ContractObstacle(1, hero));

        int player = CampaignWorld.HeroPlayerId(hero.Id);
        simulation.Submit(new ContractCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = hero.Id, Faction = 0 });
        simulation.Step();
        Assert.Equal(0, band.Employer);
        Assert.Equal(world.Day + CampaignWorld.ContractDays, band.ContractUntil);
        Assert.Equal(0, world.SideOf(band));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ContractSigned && e.CharacterA == hero.Id && e.Faction == 0);
        Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.TookContract && d.Subject == 0);
        Assert.Equal("bound", world.ContractObstacle(0, hero));

        Army enemy = world.Armies.First(a => a.Faction == 1 && !a.Militia);
        Army friend = world.Armies.First(a => a.Faction == 0 && !a.Militia);
        Assert.True(world.Hostile(band, enemy), "a hired band fights the employer's enemy");
        Assert.False(world.Hostile(band, friend), "a hired band keeps the peace with its employer");
        Assert.True(world.HostileTo(band, 1));
        Assert.False(world.HostileTo(band, 0));
        world.ClearEvents();

        hero.Silver = 50;
        foreach (Character governor in world.People.Where(p => p.Faction == 0 && p.HasTrait(CharacterTrait.Greedy)))
        {
            // No governor's hand in the till today: the sum below is the contract's alone.
            governor.TraitA = governor.TraitA == CharacterTrait.Greedy ? CharacterTrait.Loyal : governor.TraitA;
            governor.TraitB = governor.TraitB == CharacterTrait.Greedy ? CharacterTrait.Loyal : governor.TraitB;
        }

        int treasury = world.Factions[0].Silver;
        int pay = world.ContractPayFor(band, 0);
        int net = StepDaysCounting(simulation, 1, 0);
        Assert.Equal(treasury + net - pay, world.Factions[0].Silver);
        Assert.True(hero.Silver > 50 - CampaignWorld.WagesOf(band), "the captain was not paid");

        band.ContractUntil = world.Day - 1;
        StepDays(simulation, 1);
        Assert.Equal(-1, band.Employer);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ContractEnded && e.Value == (int)ContractEnd.Expired);
        Assert.False(world.Hostile(band, enemy), "the contract ran out but the band still fights");

        world.SetStance(0, 1, Stance.Peace);
        Assert.Equal("peace", world.ContractObstacle(0, hero));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroSwearsToACourtWithTheirBandAndLeavesItAlone()
    {
        Simulation<CampaignWorld> simulation = Border(10);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        hero.Region = world.CapitalOf(1);
        int sequence = 0;
        Army band = RaiseBand(simulation, hero, 15, ref sequence);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Character ruler = world.RulerOf(1)!;

        simulation.Submit(new EnterServiceCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Faction = 1 });
        simulation.Step();
        Assert.Equal(CharacterPost.General, hero.Post);
        Assert.Equal(1, hero.Faction);
        Assert.Equal(1, band.Faction);
        Assert.False(band.Free);
        Assert.Equal(hero.Id, band.General);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.EnteredService && e.CharacterA == hero.Id && e.CharacterB == ruler.Id && e.ArmyA == band.Id);
        Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.SworeService && d.Subject == 1);
        WorldInvariants.Check(world, world.Day);

        var court = new CampaignAi(1, 1);
        for (int tick = 0; tick < CampaignWorld.TicksPerDay; tick++)
        {
            foreach (SimCommand command in court.Think(world))
            {
                Assert.False(command is ArmyMoveCommand move && move.ArmyId == band.Id, "the court ordered the hero's army about");
                Assert.False(command is ArmyMergeCommand merge && merge.ArmyId == band.Id, "the court merged the hero's army away");
                simulation.Submit(command);
            }

            simulation.Step();
        }

        Assert.Equal(hero.Id, band.General);
        simulation.Submit(new LeaveServiceCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++ });
        simulation.Step();
        Assert.Equal(CharacterPost.Drifter, hero.Post);
        Assert.Equal(-1, hero.Faction);
        Assert.Equal(-1, hero.Army);
        Assert.Equal(-1, band.General);
        Assert.Equal(1, band.Faction);
        Assert.True(band.IsAlive, "the court lost the men the hero brought");
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CharacterLeft && e.CharacterA == hero.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void CourtsCanNeitherHireNorMarryOffAClaimedHero()
    {
        Simulation<CampaignWorld> simulation = Border(11);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        hero.Region = world.CapitalOf(0);
        hero.LastApproach = -1000;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        world.Factions[0].Silver = 5000;

        simulation.Submit(new RecruitCharacterCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = hero.Id });
        simulation.Step();
        Assert.Equal(CharacterPost.Drifter, hero.Post);
        Assert.Equal(-1, hero.Faction);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CharacterRefused && e.CharacterA == hero.Id);
        world.ClearEvents();

        Character courtier = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Spouse < 0 && p.Sex != hero.Sex && p.Post == CharacterPost.Courtier && p.IsAdultAt(world.Day, world.DaysPerYear));
        hero.LastApproach = -1000;
        simulation.Submit(new ProposeMarriageCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = courtier.Id, SpouseId = hero.Id });
        simulation.Step();
        Assert.Equal(-1, hero.Spouse);
        Assert.Equal(-1, courtier.Spouse);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MarriageRefused && e.CharacterB == hero.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ABandKeepsNoPrisonersButSellsBeatenGeneralsBackOnTheField()
    {
        int ransoms = 0;
        int routed = 0;
        for (ulong seed = 20; seed < 44; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Army victim = world.Armies.First(a => a.Faction == 1 && !a.Militia && a.General >= 0 && a.Node >= 0
                && world.Armies.Count(o => o.IsAlive && o.Node == a.Node) == 1);
            Character general = world.CharacterById(victim.General)!;
            victim.Squads.Clear();
            victim.Squads.Add(new ArmySquad(Foot(world, victim.Node).Id, 2));
            Character hero = Drifter(world);
            hero.Region = victim.Node;
            int sequence = 0;
            Army band = RaiseBand(simulation, hero, 60, ref sequence);
            band.Employer = 0;
            band.ContractUntil = world.Day + 30;
            world.Factions[1].Silver = 10000;
            simulation.Step();
            PendingBattle battle = Assert.Single(world.PendingBattles);
            simulation.Submit(CampaignBattles.FightHeadless(world, battle, 6000, -1, sequence++));
            simulation.Step();
            CampaignEvent resolved = world.Events.First(e => e.Kind == CampaignEventKind.BattleResolved);
            Assert.Equal(0, resolved.Faction);
            Assert.True(band.IsAlive, $"seed {seed}: two men beat sixty");
            Assert.NotEqual(CharacterPost.Prisoner, general.Post);
            Assert.True(general.HeldBy < 0, "a band is holding a prisoner");
            if (!victim.IsAlive)
            {
                // Wiped out to the last man: the general's fate was rolled, and a band never keeps them.
                routed++;
                Assert.True(!general.IsAlive || general.Post == CharacterPost.Courtier, $"seed {seed}: a beaten general is {general.Post} (their court had silver to buy them back)");
            }

            if (world.Events.Any(e => e.Kind == CampaignEventKind.FieldRansom && e.CharacterA == general.Id && e.CharacterB == hero.Id))
            {
                ransoms++;
                Assert.True(hero.Silver > 0, "the ransom never reached the captain");
                Assert.True(general.IsAlive && general.Post == CharacterPost.Courtier, "a ransomed general should be home at court");
            }

            WorldInvariants.Check(world, world.Day);
        }

        Assert.True(routed > 0, "no small army was ever wiped out");
        Assert.True(ransoms > 0, $"no beaten general was sold back in two dozen battles ({routed} wiped out)");
    }

    [Fact]
    public void TheRoadIsSavedLoadedAndHashedLikeEverythingElse()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 12, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        int sequence = 0;
        Army band = RaiseBand(simulation, hero, 12, ref sequence);
        world.SpawnOutlaws(Enumerable.Range(0, world.RegionCount).First(r => !world.Armies.Any(a => a.IsAlive && a.Node == r)))!.Loot = 7;
        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        var bands = new BandsAi(hero.Id);
        for (int ran = 0; ran < 2 * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, 6000, -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            foreach (SimCommand command in bands.Think(world))
            {
                simulation.Submit(command);
            }

            simulation.Step();
            world.ClearEvents();
        }

        Assert.True(band.IsAlive, "the hero's band did not last two quiet days");
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.Heroes, restored.Heroes);
        Army twin = restored.ArmyById(band.Id)!;
        Assert.Equal(band.Employer, twin.Employer);
        Assert.Equal(band.Outlaw, twin.Outlaw);
        Assert.Equal(hero.Silver, restored.CharacterById(hero.Id)!.Silver);
        Army outlaws = world.Armies.First(a => a.Outlaw);
        Assert.Equal(outlaws.Loot, restored.ArmyById(outlaws.Id)!.Loot);

        restored.CharacterById(hero.Id)!.Silver++;
        Assert.NotEqual(Hash(world), Hash(restored));
        WorldInvariants.Check(world, world.Day);
    }

    // ---------------------------------------------------------------- helpers

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static Character Drifter(CampaignWorld world) =>
        world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));

    /// <summary>The cheapest foot unit the region's people will join.</summary>
    private static UnitType Foot(CampaignWorld world, int region) =>
        world.RecruitsOf(region).Where(u => u.Role is UnitRole.Infantry or UnitRole.Spear).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();

    private static void Claim(Simulation<CampaignWorld> simulation, Character hero, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id });
        simulation.Step();
        Assert.True(world.IsHero(hero.Id));
    }

    private static void Raise(Simulation<CampaignWorld> simulation, Character hero, UnitType unit, int count, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new RaiseBandCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id, Unit = unit.Id, Count = count });
        simulation.Step();
    }

    /// <summary>Claims the drifter and raises a band of <paramref name="count"/> foot where they stand, giving them the silver and the region the men.</summary>
    private static Army RaiseBand(Simulation<CampaignWorld> simulation, Character hero, int count, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        int region = hero.Region;
        UnitType unit = Foot(world, region);
        hero.Silver = Math.Max(hero.Silver, CampaignWorld.RecruitPrice(unit) * count + 40);
        world.Regions[region].Recruits = Math.Max(world.Regions[region].Recruits, count);
        Claim(simulation, hero, ref sequence);
        Raise(simulation, hero, unit, count, ref sequence);
        Assert.Equal(CharacterPost.Captain, hero.Post);
        return world.ArmyById(hero.Army)!;
    }

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }
    }

    /// <summary>Steps whole days and adds up what the court's treasury gained from its own realm: taxes, less works' upkeep and soldiers' wages.</summary>
    private static int StepDaysCounting(Simulation<CampaignWorld> simulation, int days, int faction)
    {
        int net = 0;
        int seen = simulation.World.Events.Count;
        for (int d = 0; d < days; d++)
        {
            StepDays(simulation, 1);
            FactionRealm realm = simulation.World.RealmOfFaction(faction);
            net += realm.LastIncome - realm.LastUpkeep - realm.LastWages + simulation.World.ManorSilverOf(faction) + simulation.World.CitySilverOf(faction);
        }

        // A festival or feast the court held on one of these days cost it the festival, the contest's purse or the feast.
        net -= simulation.World.Events.Skip(seen)
            .Where(e => e.Faction == faction && e.Kind is CampaignEventKind.FestivalKept or CampaignEventKind.FestivalContestWon or CampaignEventKind.FeastHeld)
            .Sum(e => e.Amount);
        return net;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
