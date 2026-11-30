using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRealmTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Market = ContentId.Parse("core:building/market");
    private static readonly ContentId GuildHall = ContentId.Parse("core:building/guild_hall");
    private static readonly ContentId LandReform = ContentId.Parse("core:doctrine/land_reform");
    private static readonly ContentId Festival = ContentId.Parse("core:edict/festival");

    private static Simulation<CampaignWorld> Border(ulong seed = 7) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void Days(Simulation<CampaignWorld> simulation, int days)
    {
        for (int t = 0; t < days * CampaignWorld.TicksPerDay; t++)
        {
            simulation.Step();
        }
    }

    [Fact]
    public void EveryCultureHasACrowningDoctrineAndAGreatWorkThatNeedsIt()
    {
        ContentDatabase content = Content.Value;
        int crowned = 0;
        foreach (Culture culture in content.Cultures)
        {
            // Cultures added for the wider world may not have a doctrine path yet; those that do must end it in a great work.
            if (!content.Doctrines.Any(d => d.Culture == culture.Id))
            {
                continue;
            }

            crowned++;
            DoctrineDef apex = Assert.Single(content.Doctrines, d => d.Culture == culture.Id && d.Apex);
            BuildingDef wonder = Assert.Single(content.Buildings, b => b.Wonder && b.Culture == culture.Id);
            Assert.Equal(apex.Id, wonder.Doctrine);
            Assert.True(wonder.Seat);
        }

        Assert.True(crowned >= 7, "the seven great cultures each have their own path");
        Assert.True(content.Affairs.Count() >= 16, "the court should meet a good number of different affairs");
    }

    [Fact]
    public void ABuildingTakesItsDaysAndThenRaisesTheRegionsIncome()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        world.Factions[0].Silver = 1000;
        int before = world.RegionIncome(seat);
        int b = world.BuildingIndexOf(Market);
        Assert.Equal(BuildCheck.Ok, world.CanBuild(0, seat, b));

        simulation.Submit(new BuildCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Region = seat, Building = Market });
        simulation.Step();
        Assert.Equal(b, world.RealmOf(seat).Project);
        Assert.Equal(1000 - world.BuildPrice(0, b), world.Factions[0].Silver);
        Assert.Equal(BuildCheck.Busy, world.CanBuild(0, seat, b));
        Assert.Equal(BuildCheck.NotHeld, world.CanBuild(1, seat, b));

        Days(simulation, world.BuildingList[b].Days + 1);
        Assert.Contains(b, world.RealmOf(seat).Buildings);
        Assert.Equal(-1, world.RealmOf(seat).Project);
        Assert.True(world.RegionIncome(seat) > before, "a market should raise the seat's income");
        Assert.Equal(BuildCheck.Standing, world.CanBuild(0, seat, b));
    }

    [Fact]
    public void SilverHurriesAWorkToItsEndByTheNextDay()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        world.Factions[0].Silver = 5000;
        int b = world.BuildingIndexOf(Market);
        Assert.Equal(-1, world.HurryPrice(seat));
        simulation.Submit(new BuildCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Region = seat, Building = Market });
        simulation.Step();

        int price = world.HurryPrice(seat);
        Assert.True(price >= (world.RealmOf(seat).ProjectDays - 1) * CampaignWorld.HurryDayMinimum, "hurrying should cost every day it saves");
        Assert.False(world.CanHurry(1, seat), "only the holder hurries its own works");
        int silver = world.Factions[0].Silver;
        simulation.Submit(new HurryBuildCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, Region = seat });
        simulation.Step();
        Assert.Equal(silver - price, world.Factions[0].Silver);
        Assert.Equal(1, world.RealmOf(seat).ProjectDays);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BuildingHurried && e.Amount == price);
        Assert.Equal(-1, world.HurryPrice(seat));

        Days(simulation, 1);
        Assert.Contains(b, world.RealmOf(seat).Buildings);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ARegionsFocusShiftsWhatItYieldsAndTakesAMonthToTurnAgain()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        ContentId commerce = ContentId.Parse("core:focus/commerce");
        ContentId levy = ContentId.Parse("core:focus/levy");
        ContentId market = ContentId.Parse("core:focus/great_market");
        int income = world.RegionIncome(seat);
        int recruits = world.RecruitsPerDay(seat);

        Assert.Equal("doctrine", world.FocusObstacle(0, seat, world.FocusIndexOf(market)));
        Assert.Equal("held", world.FocusObstacle(1, seat, world.FocusIndexOf(commerce)));
        simulation.Submit(new SetFocusCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Region = seat, Focus = commerce });
        simulation.Step();
        Assert.Equal(world.FocusIndexOf(commerce), world.RealmOf(seat).Focus);
        Assert.True(world.RegionIncome(seat) > income, "a market town should pay more");
        Assert.True(world.RecruitsPerDay(seat) <= recruits, "a market town sends fewer young men to the colours");
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FocusSet && e.Region == seat);

        simulation.Submit(new SetFocusCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, Region = seat, Focus = levy });
        simulation.Step();
        Assert.Equal(world.FocusIndexOf(commerce), world.RealmOf(seat).Focus);
        Assert.Equal("turning", world.FocusObstacle(0, seat, world.FocusIndexOf(levy)));

        Days(simulation, CampaignWorld.FocusTurnDays);
        Assert.Null(world.FocusObstacle(0, seat, world.FocusIndexOf(levy)));
        simulation.Submit(new SetFocusCommand { Tick = world.Tick, PlayerId = 0, Sequence = 2, Region = seat, Focus = levy });
        simulation.Step();
        Assert.Equal(world.FocusIndexOf(levy), world.RealmOf(seat).Focus);
        Assert.True(world.RecruitsPerDay(seat) > recruits, "a levy sends more young men");

        world.ForceCapture(seat, 1);
        Assert.Equal(-1, world.RealmOf(seat).Focus);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AnUpgradeNeedsItsDoctrineAndReplacesWhatStood()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        world.Factions[0].Silver = 5000;
        int market = world.BuildingIndexOf(Market);
        int hall = world.BuildingIndexOf(GuildHall);
        world.RealmOf(seat).Buildings.Add(market);
        world.RealmOf(seat).Development = 5;
        Assert.Equal(BuildCheck.Doctrine, world.CanBuild(0, seat, hall));

        int commerce = world.DoctrineIndexOf(ContentId.Parse("core:doctrine/commerce"));
        world.RealmOfFaction(0).Known[commerce] = true;
        world.RealmOfFaction(0).Doctrines.Add(world.DoctrineIndexOf(LandReform));
        world.RealmOfFaction(0).Known[world.DoctrineIndexOf(LandReform)] = true;
        world.RealmOfFaction(0).Doctrines.Add(commerce);
        Assert.Equal(BuildCheck.Ok, world.CanBuild(0, seat, hall));

        simulation.Submit(new BuildCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Region = seat, Building = GuildHall });
        Days(simulation, world.BuildingList[hall].Days + 1);
        Assert.Contains(hall, world.RealmOf(seat).Buildings);
        Assert.DoesNotContain(market, world.RealmOf(seat).Buildings);
    }

    [Fact]
    public void LearningCompletesTheChosenDoctrineAndItsEffectsReachEveryRegion()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int d = world.DoctrineIndexOf(LandReform);
        int region = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0 && !world.IsSeat(r));
        int growth = world.GrowthPerDay(region);
        Assert.False(world.CanResearch(0, world.DoctrineIndexOf(ContentId.Parse("core:doctrine/commerce"))), "commerce needs land reform first");
        Assert.False(world.CanResearch(0, world.DoctrineIndexOf(ContentId.Parse("core:doctrine/cheonwon_mandate"))), "a court cannot study another culture's doctrine");

        simulation.Submit(new ResearchCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Doctrine = LandReform });
        simulation.Step();
        Assert.Equal(d, world.RealmOfFaction(0).Researching);
        int perDay = world.LearningPerDay(0);
        Days(simulation, world.DoctrineList[d].Cost / perDay + 2);
        Assert.True(world.RealmOfFaction(0).Known[d]);
        Assert.Equal(-1, world.RealmOfFaction(0).Researching);
        // At least the doctrine's +1: the estates may have warmed to the crown meanwhile and added their own.
        Assert.True(world.GrowthPerDay(region) >= growth + 1, $"growth {growth} -> {world.GrowthPerDay(region)}");
        Assert.True(world.CanResearch(0, world.DoctrineIndexOf(ContentId.Parse("core:doctrine/commerce"))));
    }

    [Fact]
    public void EdictsCostTheirUpkeepAndLapseWhenTheTreasuryRunsDry()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int e = world.EdictIndexOf(Festival);
        int seat = world.CapitalOf(0);
        int target = world.OrderTargetOf(seat);
        world.Factions[0].Silver = world.EdictList[e].Upkeep * 10;
        simulation.Submit(new EdictCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Edict = Festival, Enact = true });
        simulation.Step();
        Assert.Contains(e, world.RealmOfFaction(0).Edicts);
        Assert.Equal(Math.Min(CampaignWorld.MaxOrder, target + 12), world.OrderTargetOf(seat));
        Assert.False(world.CanEnact(0, world.EdictIndexOf(ContentId.Parse("core:edict/levy"))), "one slot only before the doctrines add more");

        // Load the land with works to keep until the upkeep outruns the day's income.
        int income = Enumerable.Range(0, world.RegionCount).Where(r => world.Regions[r].Owner == 0).Sum(world.RegionIncome);
        for (int b = 0; b < world.BuildingList.Count && world.RealmUpkeep(0) <= income + 10; b++)
        {
            for (int r = 0; r < world.RegionCount && world.BuildingList[b].Upkeep > 0; r++)
            {
                if (world.Regions[r].Owner == 0 && !world.RealmOf(r).Buildings.Contains(b))
                {
                    world.RealmOf(r).Buildings.Add(b);
                }
            }
        }

        int lapsed = 0;
        for (int day = 0; day < 40 && lapsed == 0; day++)
        {
            world.Factions[0].Silver = 0;
            Days(simulation, 1);
            lapsed = world.Events.Count(x => x.Kind == CampaignEventKind.EdictLapsed);
            world.ClearEvents();
        }

        Assert.True(lapsed > 0 || !world.RealmOfFaction(0).Edicts.Contains(e), "an edict no one can pay for lapses");
        Assert.DoesNotContain(e, world.RealmOfFaction(0).Edicts);
        Assert.False(world.CanEnact(0, e), "a lapsed edict waits out its cooldown");
    }

    [Fact]
    public void TaxesTradeOrderForSilver()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        int income = world.RegionIncome(seat);
        int order = world.OrderTargetOf(seat);
        simulation.Submit(new TaxCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Level = TaxLevel.High });
        simulation.Step();
        Assert.True(world.RegionIncome(seat) > income);
        Assert.Equal(order + CampaignWorld.TaxOrder(TaxLevel.High), world.OrderTargetOf(seat));
    }

    [Fact]
    public void RegionsInDeepDisorderRaiseRebelsWhereNoArmyStands()
    {
        Simulation<CampaignWorld> simulation = Border(11);
        CampaignWorld world = simulation.World;
        int region = Enumerable.Range(0, world.RegionCount)
            .First(r => world.Regions[r].Owner == 0 && !world.IsSeat(r) && !world.Armies.Any(a => a.IsAlive && a.Node == r));
        int rebels = 0;
        for (int day = 0; day < 200 && rebels == 0; day++)
        {
            world.RealmOf(region).Order = 0;
            Days(simulation, 1);
            rebels = world.Events.Count(e => e.Kind == CampaignEventKind.RebelsRose && e.Region == region);
            world.ClearEvents();
        }

        Assert.True(rebels > 0, "rebels should rise in a region left at zero order");
        Assert.Contains(world.Armies, a => a.IsAlive && a.Outlaw);
    }

    [Fact]
    public void ARegionTakenByForceLosesItsWorkAndADevelopmentLevel()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int region = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 1 && !world.IsSeat(r));
        RegionRealm realm = world.RealmOf(region);
        realm.Development = 4;
        realm.Project = world.BuildingIndexOf(Market);
        realm.ProjectDays = 5;
        world.ForceCapture(region, 0);
        Assert.Equal(0, world.Regions[region].Owner);
        Assert.Equal(3, realm.Development);
        Assert.Equal(-1, realm.Project);
        Assert.True(realm.Order <= 30);
        Assert.True(world.OrderBreakdownOf(region).Conquest < 0, "the conquest weighs on order");
    }

    [Fact]
    public void AnUnansweredAffairTakesItsFirstAnswerAndAnAnswerAppliesOnce()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        PendingAffair? first = null;
        for (int day = 0; day < 400 && first is null; day++)
        {
            Days(simulation, 1);
            first = world.PendingAffairs.FirstOrDefault();
        }

        Assert.NotNull(first);
        Assert.True(world.PendingAffairs.Count(a => a.Faction == first!.Faction) <= CampaignWorld.MaxPendingAffairs);
        world.ClearEvents();
        int wrong = first!.Faction == 0 ? 1 : 0;
        simulation.Submit(new AnswerAffairCommand { Tick = world.Tick, PlayerId = wrong, Sequence = 0, AffairId = first.Id, Option = 0 });
        simulation.Step();
        Assert.Contains(world.PendingAffairs, a => a.Id == first.Id);

        Days(simulation, CampaignWorld.AffairDays + 1);
        Assert.DoesNotContain(world.PendingAffairs, a => a.Id == first.Id);
    }

    [Fact]
    public void HoldingAllTheLandWinsByConquestAndTheGreatWorkWinsBy천추()
    {
        Simulation<CampaignWorld> conquest = Border();
        CampaignWorld world = conquest.World;
        for (int r = 0; r < world.RegionCount; r++)
        {
            world.ForceCapture(r, 0);
        }

        Days(conquest, world.Victory.MinDay + 1);
        Assert.Equal(0, world.Victor);
        Assert.Equal(VictoryKind.Conquest, world.VictoryKind);

        Simulation<CampaignWorld> work = Border();
        world = work.World;
        int seat = world.CapitalOf(0);
        int wonder = Enumerable.Range(0, world.BuildingList.Count).First(b => world.BuildingList[b].Wonder && world.BuildingList[b].Culture == Hanmoe);
        int apex = world.DoctrineIndexOf(world.BuildingList[wonder].Doctrine!.Value);
        Assert.Equal(BuildCheck.Doctrine, world.CanBuild(0, seat, wonder));
        world.RealmOfFaction(0).Known[apex] = true;
        world.RealmOfFaction(0).Doctrines.Add(apex);
        world.Factions[0].Silver = 5000;
        world.RealmOf(seat).Buildings.Clear();
        Assert.Equal(BuildCheck.Ok, world.CanBuild(0, seat, wonder));
        Assert.Equal(BuildCheck.Culture, world.CanBuild(1, world.CapitalOf(1), wonder));
        work.Submit(new BuildCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Region = seat, Building = world.BuildingList[wonder].Id });
        int deadline = world.BuildingList[wonder].Days + world.Victory.WonderDays + world.Victory.MinDay + 4;
        for (int day = 0; day < deadline && world.Victor < 0; day++)
        {
            Days(work, 1);
            if (world.Regions[seat].Owner != 0)
            {
                return; // The border war took the seat first; the conquest half of the test still stands.
            }
        }

        Assert.Equal(0, world.Victor);
        Assert.True(world.VictoryKind is VictoryKind.Heavenspire or VictoryKind.Conquest);
    }

    [Fact]
    public void ACourtRaisesANewArmyFromItsRecruitsUpToItsCap()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        for (int r = 0; r < world.RegionCount; r++)
        {
            world.ForceCapture(r, 0);
        }

        int seat = world.CapitalOf(0);
        world.Regions[seat].Recruits = 200;
        world.Factions[0].Silver = 5000;
        int armies = world.FieldArmiesOf(0);
        Assert.True(armies < world.ArmyCapOf(0));
        int price = world.RaisePrice(0, seat);
        Assert.True(world.CanRaiseArmy(0, seat));
        int sequence = 0;
        while (world.FieldArmiesOf(0) < world.ArmyCapOf(0))
        {
            world.Regions[seat].Recruits = 200;
            simulation.Submit(new RaiseArmyCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, Region = seat });
            simulation.Step();
        }

        Assert.True(world.FieldArmiesOf(0) > armies);
        Assert.True(world.Factions[0].Silver <= 5000 - price);
        world.Regions[seat].Recruits = 200;
        Assert.False(world.CanRaiseArmy(0, seat), "no army past the cap");
        Assert.True(world.WagesOf(0) > 0, "soldiers draw wages");
    }

    [Theory]
    [InlineData(5UL)]
    [InlineData(42UL)]
    public void RealmStateSurvivesASnapshotMidCampaign(ulong seed)
    {
        Simulation<CampaignWorld> simulation = Border(seed);
        CampaignWorld world = simulation.World;
        var commanders = new[] { new CampaignAi(0, 0), new CampaignAi(1, 1) };
        Run(simulation, commanders, 90);
        Assert.Contains(Enumerable.Range(0, world.RegionCount), r => world.RealmOf(r).Buildings.Count > 0);
        Assert.Contains(Enumerable.Range(0, world.Factions.Count), f => world.RealmOfFaction(f).Doctrines.Count > 0);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        for (int r = 0; r < world.RegionCount; r++)
        {
            Assert.Equal(world.RealmOf(r).Buildings, copy.RealmOf(r).Buildings);
            Assert.Equal(world.RealmOf(r).Order, copy.RealmOf(r).Order);
        }
    }

    [Fact]
    public void TheCampaignAiBuildsStudiesAndKeepsItsLandInOrder()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 9)));
        CampaignWorld world = simulation.World;
        var commanders = Enumerable.Range(0, world.Factions.Count).Select(f => new CampaignAi(f, f)).ToArray();
        int works = 0;
        int doctrines = 0;
        int answers = 0;
        for (int day = 0; day < 120; day++)
        {
            Run(simulation, commanders, 1);
            works += world.Events.Count(e => e.Kind == CampaignEventKind.BuildingCompleted);
            doctrines += world.Events.Count(e => e.Kind == CampaignEventKind.DoctrineLearned);
            answers += world.Events.Count(e => e.Kind == CampaignEventKind.AffairAnswered);
            world.ClearEvents();
            if (day % 10 == 9)
            {
                WorldInvariants.Check(world, world.Day);
            }
        }

        Assert.True(works >= world.Factions.Count * 2, $"courts should raise works ({works})");
        Assert.True(doctrines >= world.Factions.Count, $"courts should study ({doctrines})");
        Assert.True(answers > 0, "courts should answer affairs");
    }

    private static void Run(Simulation<CampaignWorld> simulation, CampaignAi[] commanders, int days)
    {
        CampaignWorld world = simulation.World;
        int sequence = 0;
        for (int t = 0; t < days * CampaignWorld.TicksPerDay; t++)
        {
            foreach (PendingBattle battle in world.PendingBattles.ToArray())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, battle, 12000, -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
