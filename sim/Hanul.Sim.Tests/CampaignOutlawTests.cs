using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Named outlaws and the hero's own heart: a drifter turns chief where a band gathers, a chief banks loot and grows a
/// price on their head, a beaten chief is taken, falls or slips away, a hero takes to the hills and buys a pardon, and a
/// hero asks for a hand themselves, with children born on the road. Every test runs the world invariants.
/// </summary>
public sealed class CampaignOutlawTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void ADrifterWithAGreedyStreakTurnsOutlawWhereABandGathersAndNobodiesRiseElsewhere()
    {
        Simulation<CampaignWorld> simulation = Border(21);
        CampaignWorld world = simulation.World;
        int region = QuietRegion(world);
        Character rogue = Rogue(world, region);
        int people = world.People.Count;

        Army band = world.SpawnOutlaws(region)!;
        Assert.True(band.Outlaw && band.IsAlive, "no outlaw band gathered");
        Assert.Equal(rogue.Id, band.General);
        Assert.Equal(CharacterPost.Chief, rogue.Post);
        Assert.Equal(band.Id, rogue.Army);
        Assert.Equal(-1, rogue.Faction);
        Assert.Equal(-1, rogue.Region);
        Assert.Equal(region, world.LocationOf(rogue));
        Assert.Equal(people, world.People.Count);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TurnedOutlaw && e.CharacterA == rogue.Id && e.ArmyA == band.Id && e.Amount == band.Strength);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OutlawsGathered && e.ArmyA == band.Id && e.CharacterA == rogue.Id);
        Assert.Contains(rogue.Deeds, d => d.Kind == DeedKind.TurnedOutlaw && d.Subject == region);

        // Where no such drifter stands, half the bands find a chief nobody had heard of; the rest stay nameless.
        foreach (Character drifter in world.People.Where(p => p.IsAlive && p.Post == CharacterPost.Drifter))
        {
            drifter.TraitA = CharacterTrait.Loyal;
            drifter.TraitB = CharacterTrait.Kind;
        }

        int named = 0;
        int nameless = 0;
        foreach (int r in Enumerable.Range(0, world.RegionCount).Where(r => !world.Armies.Any(a => a.IsAlive && a.Node == r)).ToList())
        {
            Army gang = world.SpawnOutlaws(r)!;
            if (gang.General < 0)
            {
                nameless++;
                continue;
            }

            named++;
            Character chief = world.People[gang.General];
            Assert.True(chief.Id >= people, $"{chief.Name} was somebody before they became a chief");
            Assert.Equal(CharacterPost.Chief, chief.Post);
            Assert.True(chief.IsAdultAt(world.Day, world.DaysPerYear), $"chief {chief.Name} is a child");
            Assert.True(chief.House >= 0, "a chief belongs to no house");
            Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.TurnedOutlaw && e.CharacterA == chief.Id);
        }

        Assert.True(named > 0, "no band found a chief of its own");
        Assert.True(nameless > 0, "every band found a chief");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AChiefKeepsHalfTheLootGrowsANameByRaidingAndIsWorthMoreToTheHunters()
    {
        Simulation<CampaignWorld> simulation = Border(22);
        CampaignWorld world = simulation.World;
        int region = QuietRegion(world);
        Character rogue = Rogue(world, region);
        Army band = world.SpawnOutlaws(region)!;
        Assert.Equal(rogue.Id, band.General);
        int owner = world.Regions[region].Owner;
        Assert.True(owner >= 0, "the border has unclaimed land");
        world.Factions[owner].Silver = 5000;
        world.Regions[region].Food = 5000;
        world.Regions[region].Recruits = 0;
        band.Loot = 10;
        band.Raiding = true;
        rogue.Fame = 40;
        int purse = rogue.Silver;
        Assert.Equal(CampaignWorld.OutlawBountyBase + band.Strength / 2 + 20, world.BountyOf(band));

        StepDays(simulation, 1);
        Assert.True(rogue.IsAlive && rogue.Post == CharacterPost.Chief, "the chief did not last a day");
        Assert.True(rogue.Silver - purse >= 5, $"the chief banked {rogue.Silver - purse} of the band's loot");
        Assert.True(band.Loot > 0, "the chief took every coin");
        Assert.Equal(41, rogue.Fame);
        Mission? hunt = world.Missions.FirstOrDefault(m => m.Kind == MissionKind.HuntOutlaws && m.TargetArmy == band.Id);
        if (hunt is not null)
        {
            Assert.Equal(8 + band.Strength / 4 + rogue.Fame / 2, hunt.RewardSilver);
            Assert.Equal(4, hunt.RewardFame);
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ABeatenChiefIsTakenFallsOrSlipsAwayAsADrifterAndTheirNameSwellsTheBounty()
    {
        int taken = 0;
        int fell = 0;
        int fled = 0;
        for (ulong seed = 30; seed < 42; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            (Army army, Character general) = FieldArmy(world, 0);
            int region = QuietNeighbour(world, army.Node, 0);
            Character rogue = Rogue(world, region);
            Army band = world.SpawnOutlaws(region)!;
            Assert.Equal(rogue.Id, band.General);
            rogue.Fame = 100;
            band.Loot = 0;
            int men = band.Strength;
            world.Factions[0].Silver = 10000;
            world.Factions[1].Silver = 10000;
            int sequence = 0;
            Hunt(simulation, army, band, ref sequence);

            Assert.False(band.IsAlive, $"seed {seed}: the band survived");
            CampaignEvent scattered = world.Events.First(e => e.Kind == CampaignEventKind.OutlawsScattered && e.ArmyA == band.Id);
            Assert.Equal(rogue.Id, scattered.CharacterB);
            Assert.True(scattered.Amount >= CampaignWorld.OutlawBountyBase + men / 2 + 97 / 2, $"seed {seed}: a bounty of {scattered.Amount} for a famous chief of {men} men");
            Assert.True(general.IsAlive, $"seed {seed}: the hunter fell to a dozen outlaws");
            if (!rogue.IsAlive)
            {
                fell++;
            }
            else if (rogue.Post == CharacterPost.Prisoner)
            {
                taken++;
                Assert.Equal(0, rogue.HeldBy);
                Assert.Equal(-1, rogue.Faction);
            }
            else
            {
                fled++;
                Assert.Equal(CharacterPost.Drifter, rogue.Post);
                Assert.True(rogue.Faction < 0 && rogue.Army < 0 && rogue.Region >= 0, $"seed {seed}: the chief got away as {rogue.Post} of {rogue.Faction}");
            }

            WorldInvariants.Check(world, world.Day);
        }

        Assert.True(taken + fled > 0, $"every chief died ({fell} of them)");
        Assert.True(taken + fell + fled == 12, "a chief's fate went unrecorded");
    }

    [Fact]
    public void AHeroTakesToTheHillsRaidsForLootAndBuysTheCourtsPardon()
    {
        Simulation<CampaignWorld> simulation = Border(23);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        int region = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0 && !world.Armies.Any(a => a.IsAlive && a.Node == r));
        hero.Region = region;
        world.Regions[region].Recruits = 0;
        world.Regions[region].Food = 20000;
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        int[] grudges = Enumerable.Range(0, world.Factions.Count).Select(f => world.RulerOf(f)!.RelationWith(hero.Id)).ToArray();
        Assert.Null(world.OutlawObstacle(hero));
        Assert.Equal("post", world.OutlawObstacle(world.RulerOf(0)!));
        int player = CampaignWorld.HeroPlayerId(hero.Id);

        simulation.Submit(new TurnOutlawCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++ });
        simulation.Step();
        Assert.Equal(CharacterPost.Chief, hero.Post);
        Army band = world.ArmyById(hero.Army)!;
        Assert.True(band.Outlaw && band.IsAlive && band.Free, "the hero leads no outlaw band");
        Assert.Equal(hero.Id, band.General);
        Assert.Equal(region, band.Node);
        Assert.Equal(-1, hero.Faction);
        Assert.Equal("post", world.OutlawObstacle(hero));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TurnedOutlaw && e.CharacterA == hero.Id && e.ArmyA == band.Id && e.Amount == band.Strength);
        Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.TurnedOutlaw && d.Subject == region);
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.Equal(grudges[f] - CampaignWorld.OutlawGrudge, world.RulerOf(f)!.RelationWith(hero.Id));
        }

        world.ClearEvents();

        // The band raids on its chief's word alone, stays where it is told even when the granary is bare, and the chief pockets half of the take.
        simulation.Submit(new ArmyRaidCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, ArmyId = band.Id });
        simulation.Step();
        Assert.True(band.Raiding, "the band would not raid");
        int purse = hero.Silver;
        world.Factions[0].Silver = Math.Max(world.Factions[0].Silver, 1000);
        StepDays(simulation, 2);
        Assert.True(band.IsAlive && band.Node == region && band.State == ArmyState.Idle, $"the hero's band moved on its own: alive {band.IsAlive}, node {band.Node} (home {region}), state {band.State}");
        Assert.True(hero.Silver > purse, "the chief banked no loot");
        Assert.Equal(CharacterPost.Chief, hero.Post);
        Assert.Empty(world.PendingBattles);

        // A pardon costs the base and the chief's name; the band marches under the court's flag and its loot goes to the treasury.
        int fee = CampaignWorld.PardonFee(hero);
        Assert.Equal(CampaignWorld.PardonFeeBase + hero.Fame, fee);
        hero.Silver = fee - 1;
        Assert.Equal("silver", world.ServiceObstacle(hero, 0));
        hero.Silver = fee;
        Assert.Null(world.ServiceObstacle(hero, 0));
        Assert.Equal("place", world.ServiceObstacle(hero, 1));
        int treasury = world.Factions[0].Silver;
        int loot = band.Loot;
        world.ClearEvents();
        simulation.Submit(new EnterServiceCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Faction = 0 });
        simulation.Step();
        Assert.Equal(CharacterPost.General, hero.Post);
        Assert.Equal(0, hero.Faction);
        Assert.Equal(band.Id, hero.Army);
        Assert.False(band.Outlaw);
        Assert.Equal(0, band.Faction);
        Assert.False(band.Raiding);
        Assert.Equal(0, band.Loot);
        Assert.Equal(0, hero.Silver);
        Assert.Equal(50, hero.Loyalty);
        Assert.Equal(treasury + fee + loot, world.Factions[0].Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Pardoned && e.CharacterA == hero.Id && e.Faction == 0 && e.ArmyA == band.Id && e.Amount == fee);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.EnteredService);
        Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.Pardoned && d.Subject == 0);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ACaptainUnderContractMayTurnTheBandOutlawAndEveryCourtHoldsItAgainstThem()
    {
        Simulation<CampaignWorld> simulation = Border(24);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        int sequence = 0;
        Army band = RaiseBand(simulation, hero, 12, ref sequence);
        band.Employer = 0;
        band.ContractUntil = world.Day + 30;
        Character guarded = world.People.First(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.IsAdultAt(world.Day, world.DaysPerYear));
        guarded.Region = FieldArmy(world, 1).Army.Node;
        Assert.Equal("guarded", world.OutlawObstacle(guarded));
        Assert.Null(world.OutlawObstacle(hero));
        int[] grudges = Enumerable.Range(0, world.Factions.Count).Select(f => world.RulerOf(f)!.RelationWith(hero.Id)).ToArray();

        simulation.Submit(new TurnOutlawCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++ });
        simulation.Step();
        Assert.Equal(CharacterPost.Chief, hero.Post);
        Assert.True(band.Outlaw && band.IsAlive, "the band is not outlaw");
        Assert.Equal(-1, band.Employer);
        Assert.Equal(hero.Id, band.General);
        Assert.Equal(12, band.Strength);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ContractEnded && e.ArmyA == band.Id && e.Value == (int)ContractEnd.Quit);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TurnedOutlaw && e.CharacterA == hero.Id && e.Amount == 12);
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.Equal(grudges[f] - CampaignWorld.OutlawGrudge, world.RulerOf(f)!.RelationWith(hero.Id));
        }

        // The court's errands are closed to a bandit, and nobody hires one.
        Assert.Equal(-1, world.ServiceOf(hero));
        Assert.NotNull(world.ContractObstacle(0, hero));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroOnTheRoadWedsAWillingDrifterWhoKeepsHouseWhereTheyWedAndTheirChildrenAreBornThere()
    {
        bool wed = false;
        for (ulong seed = 40; seed < 52 && !wed; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = YoungDrifter(world);
            Character? other = world.People.FirstOrDefault(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.Sex != hero.Sex && p.Spouse < 0
                && p.AgeAt(world.Day, world.DaysPerYear) is >= 18 and <= 38 && !Kin(hero, p));
            if (other is null)
            {
                continue;
            }

            int region = hero.Region;
            other.Region = region;
            hero.ChangeRelation(other.Id, 60);
            other.ChangeRelation(hero.Id, 60);
            hero.Silver = 200;
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            Assert.Null(world.ProposeObstacle(hero, other, 50));
            Assert.Equal("state", world.ProposeObstacle(hero, world.RulerOf(0)!, 0));
            Assert.Equal("silver", world.ProposeObstacle(hero, other, 201));
            other.Region = world.LinksOf(region)[0];
            Assert.Equal("place", world.ProposeObstacle(hero, other, 0));
            other.Region = region;
            Assert.True(world.ProposalChance(hero, other, 50) >= 70, $"seed {seed}: only {world.ProposalChance(hero, other, 50)}% with friends and a gift");
            int purse = hero.Silver;
            int dowry = other.Silver;
            int player = CampaignWorld.HeroPlayerId(hero.Id);
            simulation.Submit(new HeroProposeCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, SpouseId = other.Id, Gift = 50 });
            simulation.Step();
            if (hero.Spouse < 0)
            {
                Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MarriageRefused && e.CharacterA == hero.Id && e.CharacterB == other.Id);
                Assert.Equal("wait", world.ProposeObstacle(hero, other, 0));
                Assert.Equal(purse, hero.Silver);
                continue;
            }

            wed = true;
            Assert.Equal(other.Id, hero.Spouse);
            Assert.Equal(hero.Id, other.Spouse);
            Assert.Equal(purse - 50, hero.Silver);
            Assert.Equal(dowry + 50, other.Silver);
            Assert.Equal(CharacterPost.Drifter, other.Post);
            Assert.Equal(-1, other.Faction);
            Assert.Equal(region, other.Region);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Marriage && e.CharacterA == hero.Id && e.CharacterB == other.Id && e.Faction == -1 && e.Region == region);
            Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.Married && d.Subject == other.Id);
            Assert.Equal("wed", world.ProposeObstacle(hero, other, 0));

            // The spouse keeps house where they wed while the days pass.
            StepDays(simulation, 20);
            Assert.True(other.IsAlive && other.Post == CharacterPost.Drifter, "the spouse did not stay a drifter");
            Assert.Equal(region, other.Region);

            // Children come to the road as they come to court.
            Character mother = hero.Sex == Sex.Female ? hero : other;
            int people = world.People.Count;
            for (int tries = 0; tries < 20000 && world.People.Count == people; tries++)
            {
                world.TryBirth(mother, world.Day);
            }

            Assert.True(world.People.Count > people, "no child was born to the couple");
            Character child = world.People[^1];
            Assert.Equal(CharacterPost.Child, child.Post);
            Assert.Equal(-1, child.Faction);
            Assert.Equal(mother.Id, child.Mother);
            Assert.Equal(mother.Spouse, child.Father);
            Assert.Equal(world.LocationOf(mother), child.Region);
            Assert.True(mother.Children >= 1, "the mother does not count her child");
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Birth && e.CharacterA == child.Id && e.CharacterB == mother.Id);
            WorldInvariants.Check(world, world.Day);
        }

        Assert.True(wed, "no hero's suit was accepted in a dozen worlds");
    }

    [Fact]
    public void ACourtiersHandWonFromTheRoadLeavesTheirCourtAndAHeroInServiceBringsTheSpouseToCourt()
    {
        bool followed = false;
        for (ulong seed = 60; seed < 72 && !followed; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = YoungDrifter(world);
            Character? courtier = world.People.FirstOrDefault(p => p.IsAlive && p.Faction == 0 && p.Post == CharacterPost.Courtier && p.Sex != hero.Sex && p.Spouse < 0
                && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear) && !Kin(hero, p) && !p.HasTrait(CharacterTrait.Loyal));
            if (courtier is null)
            {
                continue;
            }

            int region = courtier.Region;
            hero.Region = region;
            hero.Fame = 120;
            courtier.Merit = 60;
            hero.ChangeRelation(courtier.Id, 80);
            courtier.ChangeRelation(hero.Id, 80);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            Assert.Null(world.ProposeObstacle(hero, courtier, 0));
            simulation.Submit(new HeroProposeCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, SpouseId = courtier.Id });
            simulation.Step();
            if (hero.Spouse < 0)
            {
                continue;
            }

            followed = true;
            Assert.Equal(CharacterPost.Drifter, courtier.Post);
            Assert.Equal(-1, courtier.Faction);
            Assert.Equal(0, courtier.Merit);
            Assert.Equal(0, courtier.Loyalty);
            Assert.Equal(region, courtier.Region);
            Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.TruceSigned);
            WorldInvariants.Check(world, world.Day);
        }

        Assert.True(followed, "no courtier left their court for a hero in a dozen worlds");

        bool joined = false;
        for (ulong seed = 80; seed < 92 && !joined; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = YoungDrifter(world);
            int capital = world.CapitalOf(0);
            hero.Region = capital;
            int sequence = 0;
            int player = CampaignWorld.HeroPlayerId(hero.Id);
            Claim(simulation, hero, ref sequence);
            simulation.Submit(new EnterServiceCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Faction = 0 });
            simulation.Step();
            Assert.Equal(CharacterPost.Courtier, hero.Post);
            Assert.Equal(0, hero.Faction);
            Character? other = world.People.FirstOrDefault(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.Sex != hero.Sex && p.Spouse < 0
                && p.IsAdultAt(world.Day, world.DaysPerYear) && !Kin(hero, p));
            if (other is null)
            {
                continue;
            }

            other.Region = capital;
            hero.ChangeRelation(other.Id, 80);
            other.ChangeRelation(hero.Id, 80);
            simulation.Submit(new HeroProposeCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, SpouseId = other.Id });
            simulation.Step();
            if (hero.Spouse < 0)
            {
                continue;
            }

            joined = true;
            Assert.Equal(CharacterPost.Courtier, other.Post);
            Assert.Equal(0, other.Faction);
            Assert.Equal(60, other.Loyalty);
            Assert.Equal(capital, other.Region);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Marriage && e.Faction == 0 && e.CharacterA == hero.Id && e.CharacterB == other.Id);
            WorldInvariants.Check(world, world.Day);
        }

        Assert.True(joined, "no drifter followed a hero into court in a dozen worlds");
    }

    [Fact]
    public void ChiefsPardonsAndRoadWeddingsSurviveSaveLoadAndHashing()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 25, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int region = QuietRegion(world);
        Character rogue = Rogue(world, region);
        Army band = world.SpawnOutlaws(region)!;
        Assert.Equal(rogue.Id, band.General);
        band.Loot = 9;
        Character hero = world.People.First(p => p.IsAlive && p.Id != rogue.Id && p.Post == CharacterPost.Drifter && p.IsAdultAt(world.Day, world.DaysPerYear));
        Character other = world.People.First(p => p.IsAlive && p.Id != rogue.Id && p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.Sex != hero.Sex && p.Spouse < 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Spouse = other.Id;
        other.Spouse = hero.Id;
        StepDays(simulation, 1);
        Assert.True(rogue.IsAlive && rogue.Post == CharacterPost.Chief, "the chief did not last a quiet day");

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Character twin = restored.CharacterById(rogue.Id)!;
        Assert.Equal(CharacterPost.Chief, twin.Post);
        Assert.Equal(band.Id, twin.Army);
        Assert.Equal(rogue.Silver, twin.Silver);
        Assert.Equal(rogue.Id, restored.ArmyById(band.Id)!.General);
        Assert.Equal(band.Loot, restored.ArmyById(band.Id)!.Loot);
        Assert.Equal(other.Id, restored.CharacterById(hero.Id)!.Spouse);

        twin.Post = CharacterPost.Drifter;
        Assert.NotEqual(Hash(world), Hash(restored));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void WeeksOfBorderWarWithChiefsAndAHeroAtCourtLeaveNoContradictions()
    {
        Simulation<CampaignWorld> simulation = Border(26);
        CampaignWorld world = simulation.World;
        Character hero = YoungDrifter(world);
        hero.Region = world.CapitalOf(0);
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        simulation.Submit(new EnterServiceCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Faction = 0 });
        simulation.Step();
        Assert.Equal(0, hero.Faction);

        int loosed = 0;
        foreach (int r in Enumerable.Range(0, world.RegionCount).Where(r => !world.Armies.Any(a => a.IsAlive && a.Node == r)).Take(3).ToList())
        {
            Rogue(world, r, hero.Id);
            Army gang = world.SpawnOutlaws(r)!;
            Assert.True(gang.General >= 0, "the rogue did not take the band");
            loosed++;
        }

        Assert.Equal(3, loosed);
        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        var bands = new BandsAi(hero.Id);
        int chiefsSeen = world.People.Count(p => p.IsAlive && p.Post == CharacterPost.Chief);
        int namedScattered = 0;
        int turned = 0;
        for (int ran = 0; ran < 20 * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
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
            foreach (CampaignEvent e in world.Events)
            {
                if (e.Kind == CampaignEventKind.OutlawsScattered && e.CharacterB >= 0)
                {
                    namedScattered++;
                }
                else if (e.Kind == CampaignEventKind.TurnedOutlaw)
                {
                    turned++;
                }
            }

            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                chiefsSeen = Math.Max(chiefsSeen, world.People.Count(p => p.IsAlive && p.Post == CharacterPost.Chief));
                WorldInvariants.Check(world, world.Day);
            }

            world.ClearEvents();
        }

        Assert.True(chiefsSeen >= 3, $"only {chiefsSeen} chiefs were ever about");
        Assert.True(namedScattered + world.Armies.Count(a => a.IsAlive && a.Outlaw && a.General >= 0) >= 3, $"the chiefs vanished without a fight ({namedScattered} scattered, {turned} turned outlaw)");
        Assert.True(hero.IsAlive && hero.Spouse < 0, "the court married its hero off without asking");
        WorldInvariants.Check(world, world.Day);
    }

    // ---------------------------------------------------------------- helpers

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static Character Drifter(CampaignWorld world) =>
        world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));

    /// <summary>A grown drifter young enough to raise a family.</summary>
    private static Character YoungDrifter(CampaignWorld world) =>
        world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.AgeAt(world.Day, world.DaysPerYear) is >= 18 and <= 36);

    private static bool Kin(Character a, Character b) =>
        a.Father == b.Id || a.Mother == b.Id || b.Father == a.Id || b.Mother == a.Id || (a.Father >= 0 && a.Father == b.Father) || (a.Mother >= 0 && a.Mother == b.Mother);

    /// <summary>A region where no army stands.</summary>
    private static int QuietRegion(CampaignWorld world) =>
        Enumerable.Range(0, world.RegionCount).First(r => !world.Armies.Any(a => a.IsAlive && a.Node == r));

    /// <summary>Puts a grown drifter with a greedy streak in the region, where the next band to gather will be theirs.</summary>
    private static Character Rogue(CampaignWorld world, int region, int except = -1)
    {
        Character rogue = world.People.First(p => p.IsAlive && p.Id != except && p.Post == CharacterPost.Drifter && p.Spouse < 0 && p.IsAdultAt(world.Day, world.DaysPerYear)
            && !world.IsHero(p.Id) && !world.People.Any(o => o.IsAlive && o.Post == CharacterPost.Drifter && o.Region == region && o.Id != p.Id
                && (o.HasTrait(CharacterTrait.Greedy) || o.HasTrait(CharacterTrait.Cruel) || o.HasTrait(CharacterTrait.Ambitious)) && o.Id < p.Id));
        rogue.TraitA = CharacterTrait.Greedy;
        rogue.TraitB = CharacterTrait.Brave;
        rogue.Region = region;
        foreach (Character other in world.People.Where(p => p.IsAlive && p.Id != rogue.Id && p.Post == CharacterPost.Drifter && p.Region == region && p.Id < rogue.Id))
        {
            // Nobody standing here outranks the rogue in the world's order.
            other.TraitA = CharacterTrait.Loyal;
            other.TraitB = CharacterTrait.Kind;
        }

        return rogue;
    }

    /// <summary>The strongest resting field army of the faction and the general who leads it.</summary>
    private static (Army Army, Character General) FieldArmy(CampaignWorld world, int faction)
    {
        Army army = world.Armies.Where(a => a.IsAlive && a.Faction == faction && !a.Militia && a.General >= 0 && a.Node >= 0 && a.State == ArmyState.Idle)
            .OrderByDescending(a => a.Strength).ThenBy(a => a.Id).First();
        return (army, world.People[army.General]);
    }

    /// <summary>A region of the faction next to <paramref name="region"/>, or any of its regions, where no army stands.</summary>
    private static int QuietNeighbour(CampaignWorld world, int region, int faction)
    {
        bool Quiet(int r) => world.Regions[r].Owner == faction && r != region && !world.Armies.Any(a => a.IsAlive && a.Node == r);
        foreach (int link in world.LinksOf(region))
        {
            if (Quiet(link))
            {
                return link;
            }
        }

        return Enumerable.Range(0, world.RegionCount).First(Quiet);
    }

    /// <summary>The army chases the outlaws and fights them headless until the band is gone, fighting any other battle on the way.</summary>
    private static void Hunt(Simulation<CampaignWorld> simulation, Army army, Army outlaws, ref int sequence, int playerId = 0)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new ArmyPursueCommand { Tick = world.Tick, PlayerId = playerId, Sequence = sequence++, ArmyId = army.Id, TargetArmyId = outlaws.Id });
        for (int tick = 0; tick < 6 * CampaignWorld.TicksPerDay && outlaws.IsAlive; tick++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
            }

            simulation.Step();
            if (army.State == ArmyState.Idle && army.Pursuing < 0 && outlaws.IsAlive && tick % CampaignWorld.TicksPerHour == 0)
            {
                simulation.Submit(new ArmyPursueCommand { Tick = world.Tick, PlayerId = playerId, Sequence = sequence++, ArmyId = army.Id, TargetArmyId = outlaws.Id });
            }
        }

        Assert.False(outlaws.IsAlive, "the outlaws were never caught");
    }

    private static void Claim(Simulation<CampaignWorld> simulation, Character hero, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id });
        simulation.Step();
        Assert.True(world.IsHero(hero.Id));
    }

    private static Army RaiseBand(Simulation<CampaignWorld> simulation, Character hero, int count, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        int region = hero.Region;
        UnitType unit = world.RecruitsOf(region).Where(u => u.Role is UnitRole.Infantry or UnitRole.Spear).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();
        hero.Silver = Math.Max(hero.Silver, CampaignWorld.RecruitPrice(unit) * count + 60);
        world.Regions[region].Recruits = Math.Max(world.Regions[region].Recruits, count);
        Claim(simulation, hero, ref sequence);
        simulation.Submit(new RaiseBandCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id, Unit = unit.Id, Count = count });
        simulation.Step();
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

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
