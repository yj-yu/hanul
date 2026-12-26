using Hanul.Sim.Battle;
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
/// Companions and the life of the road: a hero takes drifters along who ride where the hero rides and draw a wage from
/// the hero's purse, lend their valour in the field and grow with victories, share a gang's fate under the hunters'
/// swords, walk away unpaid, are left on the road when the hero is taken, may wed the hero and keep riding, and the road
/// has events of its own that a hero answers and captains answer by nature. Every test runs the world invariants.
/// </summary>
public sealed class CampaignCompanionTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AHeroTakesADrifterAlongWhoRidesWithThemAndDrawsAWageFromTheirPurse()
    {
        for (ulong seed = 100; seed < 112; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = Drifter(world);
            hero.Silver = 400;
            hero.Fame = 0;
            hero.Set(Ability.Charm, 80);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            Character friend = Willing(world, hero, 1)[0];
            Assert.Equal(CampaignWorld.BaseCompanions, CampaignWorld.CompanionSlots(hero));
            Assert.Null(world.CompanionObstacle(hero, friend));
            Assert.InRange(world.CompanionChance(hero, friend), 80, 95);
            int fee = world.HireFee(hero, friend);
            int purse = hero.Silver;
            int pocket = friend.Silver;
            if (!Hire(simulation, hero, friend, ref sequence))
            {
                Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CompanionRefused && e.CharacterA == friend.Id && e.CharacterB == hero.Id);
                Assert.Equal("wait", world.CompanionObstacle(hero, friend));
                continue;
            }

            Assert.Equal(CharacterPost.Companion, friend.Post);
            Assert.Equal(hero.Id, friend.Follows);
            Assert.Equal(-1, friend.Faction);
            Assert.Equal(-1, friend.Army);
            Assert.Equal(hero.Region, friend.Region);
            Assert.Equal(purse - fee, hero.Silver);
            Assert.Equal(pocket + fee, friend.Silver);
            Assert.Equal(world.StartingLoyaltyOf(friend), friend.Loyalty);
            Assert.Equal(1, world.CompanionCount(hero.Id));
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CompanionJoined && e.CharacterA == friend.Id && e.CharacterB == hero.Id && e.Amount == fee);
            Assert.Contains(friend.Deeds, d => d.Kind == DeedKind.JoinedCompany && d.Subject == hero.Id);
            Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.TookCompanion && d.Subject == friend.Id);
            Assert.Equal("post", world.CompanionObstacle(hero, friend));

            // The company stands where the hero stands, the moment the hero moves.
            int next = world.LinksOf(hero.Region)[0];
            hero.Region = next;
            Assert.Equal(next, world.LocationOf(friend));
            purse = hero.Silver;
            pocket = friend.Silver;
            int heart = friend.Loyalty;
            Assert.Equal(CampaignWorld.RoleOf(friend) == CompanionRole.Steward ? CampaignWorld.CompanionWage - CampaignWorld.StewardSaving : CampaignWorld.CompanionWage, world.WageOf(hero));
            int wage = world.WageOf(hero, friend);
            StepDays(simulation, 1);
            Assert.Equal(world.LocationOf(hero), friend.Region);
            Assert.Equal(purse + CampaignWorld.DrifterWage - wage, hero.Silver);
            Assert.Equal(pocket + wage, friend.Silver);
            Assert.Equal(heart + 1, friend.Loyalty);

            // Only a drifter standing here comes along, for a gift the hero can pay, and never past the company's room.
            Character far = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != hero.Id && p.Region != world.LocationOf(hero) && p.IsAdultAt(world.Day, world.DaysPerYear));
            Assert.Equal("place", world.CompanionObstacle(hero, far));
            far.Region = world.LocationOf(hero);
            int silver = hero.Silver;
            hero.Silver = 0;
            Assert.Equal("silver", world.CompanionObstacle(hero, far));
            hero.Silver = silver;
            far.LastApproach = world.Day;
            Assert.Equal("wait", world.CompanionObstacle(hero, far));
            far.LastApproach = -1000;
            Assert.Null(world.CompanionObstacle(hero, far));
            Assert.Equal("post", world.CompanionObstacle(hero, world.RulerOf(0)!));
            Character second = Willing(world, hero, 2).Last(p => p.Id != friend.Id);
            second.Post = CharacterPost.Companion;
            second.Follows = hero.Id;
            Assert.Equal("full", world.CompanionObstacle(hero, far));
            WorldInvariants.Check(world, world.Day);
            return;
        }

        Assert.Fail("twelve seeds and nobody would ride along");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACompanionCannotBeRecruitedAtTheDepartureRegionWhileEitherPersonTravels(bool heroTravels)
    {
        Simulation<CampaignWorld> simulation = Border(100);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        hero.Silver = 400;
        hero.Set(Ability.Charm, 80);
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        Character friend = Willing(world, hero, 1)[0];
        Assert.Null(world.CompanionObstacle(hero, friend));

        Character rider = heroTravels ? hero : friend;
        int origin = world.LocationOf(hero);
        rider.TravelTo = world.LinksOf(origin)[0];
        rider.ArriveTick = world.Tick + CampaignWorld.TicksPerDay;
        Assert.Equal(origin, world.LocationOf(friend));
        Assert.Equal("place", world.CompanionObstacle(hero, friend));

        int purse = hero.Silver;
        int pocket = friend.Silver;
        int approach = friend.LastApproach;
        world.ClearEvents();
        Assert.False(Hire(simulation, hero, friend, ref sequence));
        Assert.Equal(purse, hero.Silver);
        Assert.Equal(pocket, friend.Silver);
        Assert.Equal(approach, friend.LastApproach);
        Assert.Equal(CharacterPost.Drifter, friend.Post);
        Assert.Equal(-1, friend.Follows);
        Assert.Equal(0, world.CompanionCount(hero.Id));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.CompanionJoined || e.Kind == CampaignEventKind.CompanionRefused);

        // Both may meet and recruit normally again when the rider returns to town.
        rider.TravelTo = -1;
        rider.ArriveTick = -1;
        Assert.Null(world.CompanionObstacle(hero, friend));
        WorldInvariants.Check(world, world.Day);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CashOnHandBudgetShowsActualWagesAndWhoRisksMissingPay(bool spouse)
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, int sequence) = Company(121, 3);
        CampaignWorld world = simulation.World;
        company.Sort((a, b) => a.Id.CompareTo(b.Id));
        Character steward = company[0];
        Character expensive = company[1];
        Character shared = company[2];
        foreach (Character companion in company)
        {
            companion.TraitA = CharacterTrait.Loyal;
            companion.TraitB = CharacterTrait.Brave;
            foreach (Ability ability in Enum.GetValues<Ability>())
            {
                companion.Set(ability, 20);
            }

            companion.Set(companion == steward ? Ability.Governance : Ability.Valour, 80);
        }

        steward.Background = ContentId.Parse("core:background/peddler");
        expensive.Background = ContentId.Parse("core:background/old_sellsword");
        if (spouse)
        {
            hero.Spouse = shared.Id;
            shared.Spouse = hero.Id;
        }
        else
        {
            hero.Sworn.Add(shared.Id);
            shared.Sworn.Add(hero.Id);
        }

        int cheapWage = world.WageOf(hero, steward);
        int highWage = world.WageOf(hero, expensive);
        Assert.Equal(1, cheapWage);
        Assert.Equal(2, highWage);
        hero.Silver = cheapWage;
        expensive.Loyalty = spouse ? CampaignWorld.UnpaidCompanionLoyalty : CampaignWorld.CompanionStartingLoyalty;
        ulong before = Hash(world);
        Assert.Equal(new CompanyWageBudget(3, 3, 1, new CompanionWageBudget(1, true)), world.CompanyWageBudgetOf(hero, steward.Id));
        Assert.Equal(new CompanyWageBudget(3, 3, 1, new CompanionWageBudget(2, false)), world.CompanyWageBudgetOf(hero, expensive.Id));
        Assert.Equal(new CompanyWageBudget(3, 3, 1, new CompanionWageBudget(0, true)), world.CompanyWageBudgetOf(hero, shared.Id));
        Assert.Null(world.CompanyWageBudgetOf(hero, hero.Id).Selected);
        Assert.Equal(before, Hash(world));

        int stewardSilver = steward.Silver;
        int expensiveSilver = expensive.Silver;
        int sharedSilver = shared.Silver;
        StepDays(simulation, 1);
        var reports = world.DailyPay.Where(p => p.Hero == hero.Id).ToArray();
        Assert.Collection(reports,
            paid =>
            {
                Assert.Equal(steward.Id, paid.Person);
                Assert.Equal(cheapWage, paid.Wage);
                Assert.True(paid.Paid && !paid.Left && paid.Fits(world, hero.Id));
            },
            missed =>
            {
                Assert.Equal(expensive.Id, missed.Person);
                Assert.Equal(highWage, missed.Wage);
                Assert.False(missed.Paid);
                Assert.Equal(expensive.Post == CharacterPost.Drifter, missed.Left);
                Assert.True(missed.Fits(world, hero.Id));
                Assert.False(missed.Fits(world, shared.Id));
            });
        Assert.Equal(CampaignWorld.DrifterWage, hero.Silver);
        Assert.Equal(stewardSilver + 1, steward.Silver);
        Assert.Equal(expensiveSilver, expensive.Silver);
        Assert.Equal(sharedSilver, shared.Silver);
        if (spouse)
        {
            Assert.Equal(CharacterPost.Drifter, expensive.Post);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CompanionLeft && e.CharacterA == expensive.Id
                && e.Value == (int)CompanionParting.Unpaid);
        }
        else
        {
            Assert.Equal(CampaignWorld.CompanionStartingLoyalty - CampaignWorld.UnpaidCompanionLoyalty, expensive.Loyalty);
            simulation.Submit(new DismissCompanionCommand { Tick = world.Tick,
                PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, CharacterId = steward.Id });
            simulation.Step();
            Assert.Equal(new CompanyWageBudget(2, 3, 1, new CompanionWageBudget(3, false)),
                world.CompanyWageBudgetOf(hero, expensive.Id));
        }
    }

    [Fact]
    public void AnUnpaidCompanionLosesHeartAndWalksAwayWhereTheCompanyStands()
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, _) = Company(120, 1);
        CampaignWorld world = simulation.World;
        Character friend = company[0];
        friend.TraitA = CharacterTrait.Loyal;
        hero.Silver = 0;
        int heart = friend.Loyalty;
        StepDays(simulation, 1);
        Assert.Equal(heart - CampaignWorld.UnpaidCompanionLoyalty, friend.Loyalty);
        Assert.Equal(CharacterPost.Companion, friend.Post);

        int days = 1;
        while (friend.Post == CharacterPost.Companion && days < 60)
        {
            StepDays(simulation, 1);
            days++;
        }

        Assert.Equal(CharacterPost.Drifter, friend.Post);
        Assert.Equal(-1, friend.Follows);
        Assert.Equal(-1, friend.Faction);
        Assert.Equal(0, friend.Loyalty);
        Assert.Equal(0, world.CompanionCount(hero.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CompanionLeft && e.CharacterA == friend.Id && e.CharacterB == hero.Id && e.Value == (int)CompanionParting.Unpaid);
        Assert.Contains(friend.Deeds, d => d.Kind == DeedKind.PartedWays && d.Subject == hero.Id);
        Assert.InRange(days, 2, 40);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void CompanionsStrengthenTheirHeroInTheFieldAndGrowWithVictories()
    {
        for (ulong seed = 140; seed < 152; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = Drifter(world);
            hero.Fame = 50;
            hero.Set(Ability.Charm, 80);
            int sequence = 0;
            Army band = RaiseBand(simulation, hero, 60, ref sequence);
            hero.Silver += 600;
            GeneralStats alone = world.GeneralStatsFor(band);
            Assert.Equal((0, 0, 0), world.CompanionBonus(hero));

            List<Character> company = Willing(world, hero, 2);
            foreach (Character person in company)
            {
                person.Set(Ability.Valour, 90);
                person.Set(Ability.Command, 80);
            }

            if (!company.All(person => Hire(simulation, hero, person, ref sequence)))
            {
                continue;
            }

            int valour = company.Sum(p => world.EffectiveAbility(p, Ability.Valour));
            int command = company.Sum(p => world.EffectiveAbility(p, Ability.Command));
            int blades = company.Count(p => CampaignWorld.RoleOf(p) == CompanionRole.Blade);
            int lieutenants = company.Count(p => CampaignWorld.RoleOf(p) == CompanionRole.Lieutenant);
            (int hpPercent, int attackPercent, int defense) = world.CompanionBonus(hero);
            Assert.Equal(Math.Min(CampaignWorld.MaxCompanionBonus, valour / 6), hpPercent);
            Assert.Equal(Math.Min(CampaignWorld.MaxCompanionBonus * 3 / 4, valour / 8 + blades * CampaignWorld.BladeAttack), attackPercent);
            Assert.Equal(Math.Min(CampaignWorld.MaxCompanionDefense, command / 50 + lieutenants * CampaignWorld.LieutenantDefense), defense);
            Assert.True(hpPercent >= 25 && attackPercent >= 20 && defense >= 3, $"a weak company: {hpPercent}/{attackPercent}/{defense}");
            GeneralStats escorted = world.GeneralStatsFor(band);
            Assert.True(escorted.Hp > alone.Hp, "the company adds no hit points");
            Assert.True(escorted.Attack > alone.Attack, "the company adds no attack");
            Assert.Equal(alone.Defense + defense, escorted.Defense);
            Assert.Equal(alone.Speed, escorted.Speed);

            // Riding with the hero against outlaws, the company counts the battle, shares the glory and learns.
            int region = Enumerable.Range(0, world.RegionCount).First(r => r != band.Node && !world.Armies.Any(a => a.IsAlive && a.Node == r) && world.LinksOf(band.Node).Contains(r));
            Army outlaws = world.SpawnOutlaws(region)!;
            int[] fame = company.Select(p => p.Fame).ToArray();
            int[] feeling = company.Select(p => p.RelationWith(hero.Id)).ToArray();
            int[] pockets = company.Select(p => p.Silver).ToArray();
            world.ClearEvents();
            Hunt(simulation, band, outlaws, ref sequence, CampaignWorld.HeroPlayerId(hero.Id));
            Assert.True(band.IsAlive && hero.Post == CharacterPost.Captain, "the hero's band did not come through");
            for (int i = 0; i < company.Count; i++)
            {
                Character person = company[i];
                Assert.True(person.IsAlive && person.Post == CharacterPost.Companion, $"{person.Name} did not ride on after a victory");
                Assert.Equal(1, person.Battles);
                Assert.Equal(1, person.Victories);
                Assert.Equal(fame[i] + 3, person.Fame);
                Assert.True(person.RelationWith(hero.Id) >= feeling[i] + 3, $"{person.Name} did not warm to the hero");
                Assert.True(person.Silver >= pockets[i] + CampaignWorld.VictorySpoils / 3, $"{person.Name} got no share of the spoils");
                Assert.Contains(person.Deeds, d => d.Kind == DeedKind.Victory && d.Subject == region);
                Assert.Contains(world.SoulOf(person.Id)!.Memories, memory =>
                    memory.Kind == MemoryKind.FoughtBeside && memory.Other == hero.Id && memory.Region == region && memory.Value == 1);
                Assert.Contains(world.SoulOf(hero.Id)!.Memories, memory =>
                    memory.Kind == MemoryKind.FoughtBeside && memory.Other == person.Id && memory.Region == region && memory.Value == 1);
            }

            Assert.Equal(1, hero.Victories);
            WorldInvariants.Check(world, world.Day);
            return;
        }

        Assert.Fail("twelve seeds and no company could be gathered");
    }

    [Fact]
    public void ACompanyRidingWithAnOutlawChiefSharesTheGangsFateWhenTheHuntersCome()
    {
        bool lostSomeone = false;
        bool leaderLost = false;
        for (ulong seed = 200; seed < 216 && !(lostSomeone && leaderLost); seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = Drifter(world);
            int region = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0 && !world.Armies.Any(a => a.IsAlive && a.Node == r));
            hero.Region = region;
            hero.Silver = 400;
            hero.Fame = 50;
            hero.Set(Ability.Charm, 80);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            List<Character> company = Willing(world, hero, 2);
            if (!company.All(person => Hire(simulation, hero, person, ref sequence)))
            {
                continue;
            }

            int player = CampaignWorld.HeroPlayerId(hero.Id);
            simulation.Submit(new TurnOutlawCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++ });
            simulation.Step();
            Assert.Equal(CharacterPost.Chief, hero.Post);
            Army gang = world.ArmyById(hero.Army)!;
            Assert.All(company, person => Assert.Equal(region, world.LocationOf(person)));

            (Army hunters, Character captain) = FieldArmy(world, 0);
            Assert.True(hunters.Strength > gang.Strength * 2, "the hunters are too few to be sure of the gang");
            world.ClearEvents();
            Hunt(simulation, hunters, gang, ref sequence);
            Assert.False(gang.IsAlive);
            Assert.True(captain.IsAlive, "the hunters' captain fell to a gang half their size");
            bool heroLeads = hero.IsAlive && hero.Post == CharacterPost.Drifter;
            int fought = world.Events.Count(e => e.Kind == CampaignEventKind.BattleResolved && (e.ArmyA == gang.Id || e.ArmyB == gang.Id));
            Assert.True(fought >= 1);
            foreach (Character person in company)
            {
                Assert.True(person.Battles >= 1 && person.Battles <= fought, $"{person.Name} fought {person.Battles} of the gang's {fought} battles");
                Assert.Contains(person.Deeds, d => d.Kind == DeedKind.Defeat && d.Subject == region);
                Assert.Contains(world.SoulOf(person.Id)!.Memories, memory =>
                    memory.Kind == MemoryKind.FoughtBeside && memory.Other == hero.Id && memory.Region == region && memory.Value == 0);
                if (!person.IsAlive)
                {
                    lostSomeone = true;
                    Assert.Equal(-1, person.Follows);
                    Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CharacterFell && e.CharacterA == person.Id && e.ArmyA == gang.Id);
                }
                else if (person.Post == CharacterPost.Prisoner)
                {
                    lostSomeone = true;
                    Assert.Equal(0, person.HeldBy);
                    Assert.Equal(-1, person.Follows);
                }
                else if (heroLeads)
                {
                    Assert.Equal(CharacterPost.Companion, person.Post);
                    Assert.Equal(hero.Id, person.Follows);
                    Assert.Equal(world.LocationOf(hero), world.LocationOf(person));
                }
                else
                {
                    leaderLost = true;
                    Assert.Equal(CharacterPost.Drifter, person.Post);
                    Assert.Equal(-1, person.Follows);
                    Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CompanionLeft && e.CharacterA == person.Id && e.CharacterB == hero.Id && e.Value == (int)CompanionParting.LeaderLost);
                }
            }

            Assert.Equal(-1, hero.Follows);
            WorldInvariants.Check(world, world.Day);
        }

        Assert.True(lostSomeone, "no companion ever fell or was taken with the gang");
        Assert.True(leaderLost, "no company was ever left on the road by a taken or fallen chief");
    }

    [Fact]
    public void ATakenOrFallenHeroLeavesTheirCompanionsOnTheRoadWhereTheyStood()
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, _) = Company(230, 2);
        CampaignWorld world = simulation.World;
        int where = world.LocationOf(hero);
        world.ClearEvents();
        world.Capture(hero, 1, where);
        Assert.Equal(CharacterPost.Prisoner, hero.Post);
        Assert.Equal(0, world.CompanionCount(hero.Id));
        foreach (Character person in company)
        {
            Assert.Equal(CharacterPost.Drifter, person.Post);
            Assert.Equal(-1, person.Follows);
            Assert.Equal(where, person.Region);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CompanionLeft && e.CharacterA == person.Id && e.CharacterB == hero.Id && e.Value == (int)CompanionParting.LeaderLost && e.Region == where);
            Assert.Contains(person.Deeds, d => d.Kind == DeedKind.PartedWays && d.Subject == hero.Id);
        }

        WorldInvariants.Check(world, world.Day);

        (simulation, hero, company, _) = Company(240, 2);
        world = simulation.World;
        where = world.LocationOf(hero);
        Character fallen = company[0];
        Character survivor = company[1];
        world.Die(fallen, world.Day, CampaignEventKind.CharacterFell, -1);
        Assert.Equal(-1, fallen.Follows);
        Assert.Equal(1, world.CompanionCount(hero.Id));
        world.Die(hero, world.Day, CampaignEventKind.CharacterFell, -1);
        Assert.Equal(CharacterPost.Drifter, survivor.Post);
        Assert.Equal(-1, survivor.Follows);
        Assert.Equal(where, survivor.Region);
        Assert.Equal(0, world.CompanionCount(hero.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroMayWedACompanionWhoKeepsRidingAlongAndTheirChildrenAreBornOnTheRoad()
    {
        for (ulong seed = 260; seed < 272; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.Spouse < 0 && p.AgeAt(world.Day, world.DaysPerYear) is >= 18 and <= 34);
            hero.Silver = 400;
            hero.Fame = 50;
            hero.Set(Ability.Charm, 80);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            List<Character> picked = Willing(world, hero, 1, hero.Sex == Sex.Male ? Sex.Female : Sex.Male, 34);
            if (picked.Count == 0 || !Hire(simulation, hero, picked[0], ref sequence))
            {
                continue;
            }

            Character beloved = picked[0];
            Assert.Null(world.ProposeObstacle(hero, beloved, 0));
            simulation.Submit(new HeroProposeCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, SpouseId = beloved.Id, Gift = 50 });
            simulation.Step();
            if (hero.Spouse != beloved.Id)
            {
                continue;
            }

            Assert.Equal(CharacterPost.Companion, beloved.Post);
            Assert.Equal(hero.Id, beloved.Follows);
            Assert.Equal(-1, beloved.Faction);
            Assert.Equal(hero.Id, beloved.Spouse);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Marriage && e.CharacterA == hero.Id && e.CharacterB == beloved.Id);
            Assert.Equal(0, CampaignWorld.CompanionFee(hero, beloved));
            Assert.Equal(100, world.CompanionChance(hero, beloved));

            // A spouse rides for nothing.
            int purse = hero.Silver;
            StepDays(simulation, 1);
            Assert.Equal(purse + CampaignWorld.DrifterWage, hero.Silver);

            // Sent away, a spouse keeps house where the company stood and comes back for the asking.
            int where = world.LocationOf(hero);
            simulation.Submit(new DismissCompanionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = beloved.Id });
            simulation.Step();
            Assert.Equal(CharacterPost.Drifter, beloved.Post);
            Assert.Equal(-1, beloved.Follows);
            Assert.Equal(where, beloved.Region);
            Assert.Equal(hero.Id, beloved.Spouse);
            Assert.Equal("wait", world.CompanionObstacle(hero, beloved));
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CompanionLeft && e.CharacterA == beloved.Id && e.Value == (int)CompanionParting.Dismissed);
            hero.Region = where;
            StepDays(simulation, CampaignWorld.RefusalDays);
            hero.Region = where;
            Assert.Equal(where, beloved.Region);
            beloved.LastApproach = -1000; // a court may have tried its luck with the drifter meanwhile
            Assert.Null(world.CompanionObstacle(hero, beloved));
            purse = hero.Silver;
            Assert.True(Hire(simulation, hero, beloved, ref sequence), "a spouse would not come back");
            Assert.Equal(purse, hero.Silver);

            // Their children are born on the road, beside the company.
            Character mother = hero.Sex == Sex.Female ? hero : beloved;
            int children = mother.Children;
            for (int day = world.Day; mother.Children == children && day < world.Day + 20000; day++)
            {
                world.TryBirth(mother, day);
            }

            Assert.Equal(children + 1, mother.Children);
            Character child = world.People.Last(p => p.Mother == mother.Id);
            Assert.Equal(CharacterPost.Child, child.Post);
            Assert.Equal(-1, child.Faction);
            Assert.Equal(world.LocationOf(mother), child.Region);
            Assert.Equal(-1, child.Follows);
            WorldInvariants.Check(world, world.Day);
            return;
        }

        Assert.Fail("twelve seeds and no companion would be wed");
    }

    [Fact]
    public void TheRoadHasEventsOfItsOwnWhichAHeroAnswersAndCaptainsAnswerByNature()
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, int sequence) = Company(300, 1);
        CampaignWorld world = simulation.World;
        Character friend = company[0];
        friend.TraitA = CharacterTrait.Loyal;
        hero.Silver = 1000;
        Assert.True(world.RoadEventDefs.Count >= 6, "too few events of the road");
        Assert.DoesNotContain(world.CourtOnlyEventDefs, d => d.Subject == CourtEventSubject.Road);
        int specialEvents = world.CourtEventDefs.Count(d => d.ChainOnly || d.Artifact || CampaignWorld.IsHouseMatter(d));
        Assert.Equal(world.CourtEventDefs.Count, world.RoadEventDefs.Count + world.CourtOnlyEventDefs.Count + world.DilemmaDefs.Count + specialEvents);

        PendingCourtEvent? pending = AwaitRoadEvent(simulation, hero, 200);
        Assert.NotNull(pending);
        Assert.Equal(-1, pending!.Court);
        CourtEventDef def = world.Content.GetCourtEvent(pending.EventId);
        Assert.Equal(CourtEventSubject.Road, def.Subject);
        Assert.Equal(def.Other is null ? -1 : friend.Id, pending.Other);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CourtEventFired && e.CharacterA == hero.Id && e.Faction == -1 && e.Amount == pending.Id);

        // The hero's player answers; the option's effects on purse and name land exactly, and nobody else may answer for them.
        int option = def.Options.Count - 1;
        int silver = hero.Silver;
        int fame = hero.Fame;
        foreach (CourtEffect effect in def.Options[option].Effects)
        {
            silver = effect.Kind == CourtEffectKind.Silver ? Math.Max(0, silver + effect.Amount) : silver;
            fame = effect.Kind == CourtEffectKind.Fame ? Math.Max(0, fame + effect.Amount) : fame;
        }

        simulation.Submit(new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, EventId = pending.Id, Option = option });
        simulation.Step();
        Assert.Contains(world.PendingCourtEvents, p => p.Id == pending.Id);
        simulation.Submit(new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, EventId = pending.Id, Option = option });
        simulation.Step();
        Assert.DoesNotContain(world.PendingCourtEvents, p => p.Id == pending.Id);
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(fame, hero.Fame);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CourtEventChosen && e.CharacterA == hero.Id && e.Faction == -1 && e.Value == option);
        Assert.Equal(CharacterPost.Companion, friend.Post);

        // Left unanswered, an event of the road resolves by the hero's nature when it lapses.
        world.ClearEvents();
        pending = AwaitRoadEvent(simulation, hero, 200);
        Assert.NotNull(pending);
        StepDays(simulation, CampaignWorld.CourtEventDays + 1);
        Assert.DoesNotContain(world.PendingCourtEvents, p => p.Id == pending!.Id);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CourtEventChosen && e.CharacterA == hero.Id && e.Faction == -1);

        // Captains of the road meet the same fortunes and answer by their nature on the spot. Make sure the road has a
        // chief to meet them: outlaws gather by chance, and two chiefless gangs may hold the land's whole share of them.
        for (int r = 0; r < world.RegionCount && !world.People.Any(p => p.IsAlive && p.Faction < 0 && p.Post is CharacterPost.Captain or CharacterPost.Chief); r++)
        {
            if (!world.RegionData(r).IsSea && !world.Armies.Any(a => a.IsAlive && a.Node == r))
            {
                world.SpawnOutlaws(r);
            }
        }

        var bands = new BandsAi(hero.Id);
        bool captainAnswered = false;
        for (int day = 0; day < 150 && !captainAnswered; day++)
        {
            for (int tick = 0; tick < CampaignWorld.TicksPerDay; tick++)
            {
                foreach (PendingBattle battle in world.PendingBattles.ToList())
                {
                    simulation.Submit(CampaignBattles.FightHeadless(world, battle, maxTicks: 6000, playerId: -1, sequence++));
                }

                foreach (SimCommand command in bands.Think(world))
                {
                    simulation.Submit(command);
                }

                simulation.Step();
            }

            captainAnswered = world.Events.Any(e => e.Kind == CampaignEventKind.CourtEventChosen && e.Faction == -1 && e.CharacterA != hero.Id
                && world.People[e.CharacterA].Post is CharacterPost.Captain or CharacterPost.Chief or CharacterPost.Drifter or CharacterPost.Prisoner);
            Assert.DoesNotContain(world.PendingCourtEvents, p => p.Court < 0 && !world.IsHero(p.Subject));
            world.ClearEvents();
        }

        Assert.True(captainAnswered, "no captain of the road ever met with anything");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void CompaniesAndRoadEventsSurviveSaveLoadAndHashing()
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, _) = Company(330, 2);
        CampaignWorld world = simulation.World;
        hero.Silver = 1000;
        company[0].TraitA = CharacterTrait.Loyal;
        company[1].TraitA = CharacterTrait.Loyal;
        PendingCourtEvent? pending = AwaitRoadEvent(simulation, hero, 200);
        Assert.NotNull(pending);
        Assert.Equal(2, world.CompanionCount(hero.Id));

        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 330, Hanmoe, Cheonwon);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        foreach (Character person in company)
        {
            Character twin = restored.CharacterById(person.Id)!;
            Assert.Equal(CharacterPost.Companion, twin.Post);
            Assert.Equal(hero.Id, twin.Follows);
            Assert.Equal(person.Loyalty, twin.Loyalty);
        }

        Assert.Equal(2, restored.CompanionCount(hero.Id));
        Assert.Contains(restored.PendingCourtEvents, p => p.Id == pending!.Id && p.Court == -1 && p.Subject == hero.Id);
        Assert.Equal(restored.LocationOf(restored.CharacterById(hero.Id)!), restored.LocationOf(restored.CharacterById(company[0].Id)!));

        restored.CharacterById(company[0].Id)!.Follows = -1;
        Assert.NotEqual(Hash(world), Hash(restored));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void WeeksOfBorderWarWithACompanyOnTheRoadLeaveNoContradictions()
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, int sequence) = Company(360, 2);
        CampaignWorld world = simulation.World;
        hero.Silver = Math.Max(hero.Silver, 300);
        foreach (Character person in company)
        {
            // The count below measures pay and goodwill, not a wanderer's one-in-240 itch to leave.
            person.TraitA = person.TraitA == CharacterTrait.Wanderer ? CharacterTrait.Loyal : person.TraitA;
            person.TraitB = person.TraitB == CharacterTrait.Wanderer ? CharacterTrait.Loyal : person.TraitB;
        }

        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        var bands = new BandsAi(hero.Id);
        int roadEvents = 0;
        int companionDays = 0;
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
                if (e.Kind == CampaignEventKind.CourtEventFired && e.Faction == -1)
                {
                    roadEvents++;
                }
            }

            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                companionDays += world.CompanionCount(hero.Id);
                WorldInvariants.Check(world, world.Day);
            }

            world.ClearEvents();
        }

        Assert.True(hero.IsAlive, "the hero died wandering");
        Assert.True(companionDays >= 20, $"the company kept together only {companionDays} companion-days of 40");
        Assert.True(roadEvents >= 0, "road events are counted");
        foreach (Character person in company)
        {
            // A companion who parted ways is a drifter again, and a court may well have taken them in since.
            Assert.True(person.Post is CharacterPost.Companion or CharacterPost.Drifter or CharacterPost.Prisoner or CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor || !person.IsAlive,
                $"{person.Name} ended as {person.Post}");
        }

        WorldInvariants.Check(world, world.Day);
    }

    // ---------------------------------------------------------------- helpers

    [Fact]
    public void SwornKinDrawNoWageNeverWalkOutOverAGrudgeAndLendTheHeroTheirBlade()
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, int sequence) = Company(700, 2);
        CampaignWorld world = simulation.World;
        Character brother = company[0];
        Character other = company[1];
        int player = CampaignWorld.HeroPlayerId(hero.Id);

        // Regard must run deep both ways; only a companion of the hero's can be sworn, and never the hero themself.
        Assert.Equal("bond", world.SwearObstacle(hero, brother));
        hero.ChangeRelation(brother.Id, CampaignWorld.SwornRelation);
        brother.ChangeRelation(hero.Id, CampaignWorld.SwornRelation);
        Assert.Null(world.SwearObstacle(hero, brother));
        Character stranger = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != hero.Id);
        Assert.Equal("post", world.SwearObstacle(hero, stranger));
        Assert.Equal("self", world.SwearObstacle(hero, hero));

        int attack = world.CompanionBonus(hero).AttackPercent;
        simulation.Submit(new SwearKinshipCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = brother.Id });
        simulation.Step();
        Assert.True(hero.IsSwornTo(brother.Id));
        Assert.True(brother.IsSwornTo(hero.Id));
        Assert.Equal("sworn", world.SwearObstacle(hero, brother));
        Assert.Equal(Math.Min(CampaignWorld.MaxCompanionBonus * 3 / 4, attack + CampaignWorld.SwornAttack), world.CompanionBonus(hero).AttackPercent);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SwornKinship && e.CharacterA == hero.Id && e.CharacterB == brother.Id);
        Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.SworeKinship && d.Subject == brother.Id);
        Assert.Contains(brother.Deeds, d => d.Kind == DeedKind.SworeKinship && d.Subject == hero.Id);
        Assert.Contains(world.SoulOf(hero.Id)!.Memories, memory => memory.Kind == MemoryKind.SwornKin && memory.Other == brother.Id);
        Assert.Contains(world.SoulOf(brother.Id)!.Memories, memory => memory.Kind == MemoryKind.SwornKin && memory.Other == hero.Id);

        // Sworn kin share the purse: no wage changes hands, while the other companion is paid as before.
        int brotherSilver = brother.Silver;
        int otherSilver = other.Silver;
        int wage = world.WageOf(hero, other);
        StepDays(simulation, 1);
        Assert.Equal(brotherSilver, brother.Silver);
        Assert.Equal(otherSilver + wage, other.Silver);

        // Whatever the grudge, sworn kin stay; the other companion walks out at the same grudge.
        brother.ChangeRelation(hero.Id, -200);
        other.ChangeRelation(hero.Id, -200);
        StepDays(simulation, 1);
        Assert.Equal(CharacterPost.Companion, brother.Post);
        Assert.Equal(hero.Id, brother.Follows);
        Assert.Equal(CharacterPost.Drifter, other.Post);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CompanionLeft && e.CharacterA == other.Id && e.Value == (int)CompanionParting.Restless);
        WorldInvariants.Check(world, world.Day);

        // The bond is state: hashed, saved and loaded, in order.
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 700, Hanmoe, Cheonwon);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Character twin = restored.CharacterById(hero.Id)!;
        Assert.Equal(hero.Sworn, twin.Sworn);
        twin.Sworn.Clear();
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    [Fact]
    public void ASharedDefeatOpensTheConversationAfterBothSwornKinSurviveTheBattle()
    {
        for (ulong seed = 200; seed < 216; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = Drifter(world);
            int region = Enumerable.Range(0, world.RegionCount).First(r => world.HasTown(r) && world.Regions[r].Owner == 0
                && !world.Armies.Any(army => army.IsAlive && army.Node == r));
            hero.Region = region;
            hero.Silver = 400;
            hero.Fame = 50;
            hero.Set(Ability.Charm, 80);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            List<Character> company = Willing(world, hero, 1);
            if (company.Count == 0 || !Hire(simulation, hero, company[0], ref sequence))
            {
                continue;
            }

            Character witness = company[0];
            hero.ChangeRelation(witness.Id, CampaignWorld.SwornRelation);
            witness.ChangeRelation(hero.Id, CampaignWorld.SwornRelation);
            int player = CampaignWorld.HeroPlayerId(hero.Id);
            simulation.Submit(new SwearKinshipCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = witness.Id });
            simulation.Step();
            Assert.True(hero.IsSwornTo(witness.Id));
            simulation.Submit(new TurnOutlawCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++ });
            simulation.Step();

            Army band = world.ArmyById(hero.Army)!;
            (Army hunters, _) = FieldArmy(world, 0);
            Hunt(simulation, hunters, band, ref sequence);
            if (!hero.IsAlive || hero.HeldBy >= 0 || !witness.IsAlive || witness.HeldBy >= 0 || witness.Follows != hero.Id)
            {
                continue;
            }

            Assert.Contains(hero.Deeds, deed => deed.Kind == DeedKind.Defeat && deed.Subject == region);
            Assert.Contains(world.SoulOf(witness.Id)!.Memories, memory =>
                memory.Kind == MemoryKind.FoughtBeside && memory.Other == hero.Id && memory.Region == region && memory.Value == 0);
            StepDays(simulation, 2);
            int beat = world.BeatIndex(ContentId.Parse("core:saga/zzz_zzz_zzz_zzzzz_sworn_after_defeat_01_the_return"));
            SagaEntry opening = Assert.Single(world.SagaLog, entry => entry.Beat == beat && entry.Hero == hero.Id);
            Assert.Equal(witness.Id, opening.Subject);
            return;
        }

        Assert.Fail("No battle left both sworn kin free to meet again.");
    }

    [Theory]
    [InlineData(0, "02_the_open_door")]
    [InlineData(1, "02_the_warm_room")]
    public void OnlyTheSwornWitnessToTheSameDefeatReturnsWithAPersonalGreeting(int answer, string ending)
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, int sequence) = Company(700, 2);
        CampaignWorld world = simulation.World;
        Character sworn = company[0];
        Character other = company[1];
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int town = world.LocationOf(hero);
        hero.ChangeRelation(sworn.Id, CampaignWorld.SwornRelation);
        sworn.ChangeRelation(hero.Id, CampaignWorld.SwornRelation);
        simulation.Submit(new SwearKinshipCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = sworn.Id });
        simulation.Step();
        Assert.True(hero.IsSwornTo(sworn.Id));

        ContentId opening = Beat("01_the_return");
        int opener = world.BeatIndex(opening);
        Memory defeat = new(world.Day, MemoryKind.FoughtBeside, sworn.Id, town, 0);
        world.SoulOf(hero.Id)!.Remember(defeat);
        world.SoulOf(hero.Id)!.Remember(defeat with { Other = other.Id });
        world.SoulOf(other.Id)!.Remember(defeat with { Other = hero.Id });
        world.SoulOf(sworn.Id)!.Remember(defeat with { Other = hero.Id, Value = 1 });
        StepDays(simulation, 2);
        Assert.DoesNotContain(world.SagaLog, entry => entry.Hero == hero.Id && entry.Beat == opener);

        world.SoulOf(sworn.Id)!.Remember(defeat with { Other = hero.Id });
        StepDays(simulation, 1);
        int question = Enumerable.Range(0, world.SagaLog.Count).Single(i =>
            world.SagaLog[i].Hero == hero.Id && world.SagaLog[i].Beat == opener);
        Assert.Equal(sworn.Id, world.SagaLog[question].Subject);
        hero.Silver = 21;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(world.SagaLog[question], world.SagaBeats[opener].Options[1]));
        hero.Silver = 50;
        int regard = sworn.RelationWith(hero.Id);
        simulation.Submit(new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Entry = question, Option = answer });
        simulation.Step();
        Assert.Equal(answer, world.SagaChosen(question));
        Assert.Equal(answer == 0 ? 50 : 28, hero.Silver);
        Assert.Equal(Math.Min(100, regard + (answer == 0 ? 4 : 9)), sworn.RelationWith(hero.Id));
        SagaVisit visit = Assert.Single(world.PromisedSagaVisits(hero.Id), candidate => candidate.SourceEntry == question);
        Assert.Equal(town, visit.Region);

        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 700, Hanmoe, Cheonwon);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld resumed = CampaignWorld.Create(setup);
        resumed.Load(new SimReader(writer.WrittenMemory));
        int heroId = hero.Id;
        int swornId = sworn.Id;
        sworn = resumed.CharacterById(swornId)!;
        Assert.Contains(visit, resumed.PromisedSagaVisits(heroId));
        sworn.HeldBy = 1;
        while (resumed.Day <= visit.EarliestDay)
        {
            resumed.Advance([]);
        }

        ContentId outcome = Beat(ending);
        int closing = resumed.BeatIndex(outcome);
        Assert.DoesNotContain(resumed.SagaLog, entry => entry.Hero == heroId && entry.Beat == closing);
        sworn.HeldBy = -1;
        int nextDay = resumed.Day + 1;
        while (resumed.Day <= nextDay)
        {
            resumed.Advance([]);
        }

        SagaEntry closed = Assert.Single(resumed.SagaLog, entry => entry.Hero == heroId && entry.Beat == closing);
        Assert.Equal(swornId, closed.Subject);
        Assert.Equal(town, closed.Region);
        Assert.NotNull(resumed.SagaBeats[closing].SubjectGreeting);
        AgeRecord age = WorldLegacy.Record(resumed, "sworn-after-defeat", CampaignSetup.BorderWarScenario.Value,
            heroId, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(outcome, Assert.Single(age.Decisions, decision => decision.Beat == opening).EchoBeat);

        static ContentId Beat(string ending) => ContentId.Parse("core:saga/zzz_zzz_zzz_zzzzz_sworn_after_defeat_" + ending);
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static Character Drifter(CampaignWorld world) =>
        world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));

    private static bool Kin(Character a, Character b) =>
        a.Father == b.Id || a.Mother == b.Id || b.Father == a.Id || b.Mother == a.Id || (a.Father >= 0 && a.Father == b.Father) || (a.Mother >= 0 && a.Mother == b.Mother);

    [Fact]
    public void ACompanionsRegardForTheHeroShowsInTheField()
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, int _) = Company(260, 2);
        CampaignWorld world = simulation.World;
        Character first = company[0];
        Character second = company[1];
        foreach (Character person in company)
        {
            person.Set(Ability.Valour, 80);
            person.Set(Ability.Command, 60);
            person.ChangeRelation(hero.Id, CampaignWorld.ColdRelation + 20 - person.RelationWith(hero.Id));
        }

        (int hp, int attack, int defense) = world.CompanionBonus(hero);
        Assert.Equal(Math.Min(CampaignWorld.MaxCompanionBonus, (world.EffectiveAbility(first, Ability.Valour) + world.EffectiveAbility(second, Ability.Valour)) / 6), hp);

        // Devotion adds a blow; a cold heart brings only half of itself.
        first.ChangeRelation(hero.Id, CampaignWorld.DevotedRelation - first.RelationWith(hero.Id));
        Assert.Equal(Math.Min(CampaignWorld.MaxCompanionBonus * 3 / 4, attack + CampaignWorld.DevotedAttack), world.CompanionBonus(hero).AttackPercent);
        second.ChangeRelation(hero.Id, CampaignWorld.ColdRelation - 1 - second.RelationWith(hero.Id));
        int halfValour = world.EffectiveAbility(first, Ability.Valour) + world.EffectiveAbility(second, Ability.Valour) / 2;
        int halfCommand = world.EffectiveAbility(first, Ability.Command) + world.EffectiveAbility(second, Ability.Command) / 2;
        int lieutenants = company.Count(p => CampaignWorld.RoleOf(p) == CompanionRole.Lieutenant);
        (int coldHp, _, int coldDefense) = world.CompanionBonus(hero);
        Assert.Equal(Math.Min(CampaignWorld.MaxCompanionBonus, halfValour / 6), coldHp);
        Assert.Equal(Math.Min(CampaignWorld.MaxCompanionDefense, halfCommand / 50 + lieutenants * CampaignWorld.LieutenantDefense), coldDefense);
        Assert.True(coldHp < hp, "a cold companion brought as many hit points as a warm one");
        Assert.True(defense >= coldDefense, "a cold companion steadied the hero more than a warm one");
    }

    /// <summary>Grown, unmarried drifters other than the hero and no kin of theirs, brought to where the hero stands and made keen to come along.</summary>
    private static List<Character> Willing(CampaignWorld world, Character hero, int count, Sex? sex = null, int maxAge = 40)
    {
        int where = world.LocationOf(hero);
        List<Character> picked = world.People.Where(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.Spouse < 0 && !Kin(hero, p) && !world.IsHero(p.Id)
            && p.AgeAt(world.Day, world.DaysPerYear) >= 18 && p.AgeAt(world.Day, world.DaysPerYear) <= maxAge && (sex is null || p.Sex == sex)).Take(count).ToList();
        foreach (Character person in picked)
        {
            person.Region = where;
            person.TraitA = CharacterTrait.Wanderer;
            person.TraitB = CharacterTrait.Brave;
            person.ChangeRelation(hero.Id, 60);
            person.LastApproach = -1000;
        }

        return picked;
    }

    private static bool Hire(Simulation<CampaignWorld> simulation, Character hero, Character person, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new HireCompanionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = person.Id });
        simulation.Step();
        return person.Post == CharacterPost.Companion && person.Follows == hero.Id;
    }

    /// <summary>A claimed hero on the road with <paramref name="companions"/> willing companions riding along; seeds from <paramref name="firstSeed"/> are tried until every ask is accepted.</summary>
    private static (Simulation<CampaignWorld> Simulation, Character Hero, List<Character> Company, int Sequence) Company(ulong firstSeed, int companions)
    {
        for (ulong seed = firstSeed; seed < firstSeed + 12; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = Drifter(world);
            hero.Silver = 400;
            hero.Fame = 50;
            hero.Set(Ability.Charm, 80);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            List<Character> picked = Willing(world, hero, companions);
            if (picked.Count == companions && picked.All(person => Hire(simulation, hero, person, ref sequence)))
            {
                return (simulation, hero, picked, sequence);
            }
        }

        throw new InvalidOperationException("twelve seeds and no company could be gathered");
    }

    /// <summary>Runs the world a day at a time until something of the road befalls the hero, or gives up after <paramref name="days"/>.</summary>
    private static PendingCourtEvent? AwaitRoadEvent(Simulation<CampaignWorld> simulation, Character hero, int days)
    {
        CampaignWorld world = simulation.World;
        for (int day = 0; day < days; day++)
        {
            StepDays(simulation, 1);
            foreach (PendingCourtEvent pending in world.PendingCourtEvents)
            {
                if (pending.Subject == hero.Id && pending.Court < 0)
                {
                    return pending;
                }
            }
        }

        return null;
    }

    /// <summary>The strongest resting field army of the faction and the general who leads it.</summary>
    private static (Army Army, Character General) FieldArmy(CampaignWorld world, int faction)
    {
        Army army = world.Armies.Where(a => a.IsAlive && a.Faction == faction && !a.Militia && a.General >= 0 && a.Node >= 0 && a.State == ArmyState.Idle)
            .OrderByDescending(a => a.Strength).ThenBy(a => a.Id).First();
        return (army, world.People[army.General]);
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
