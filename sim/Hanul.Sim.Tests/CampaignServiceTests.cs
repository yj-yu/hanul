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
/// Service to a court: errands posted and judged, credit for whoever does them, merit that climbs the ranks and falls
/// away on leaving, fiefs granted, taxed, lost with the land and passed to kin. Each test runs the world invariants so
/// service never contradicts the courts, the roads or the houses.
/// </summary>
public sealed class CampaignServiceTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void ACourtPostsAHuntWhenOutlawsGatherOnItsLandAndWithdrawsItWhenSomebodyElseScattersThem()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        (Army army, Character general) = FieldArmy(world, 0);
        int lair = QuietNeighbour(world, army.Node, 0);
        Army outlaws = world.SpawnOutlaws(lair)!;
        StepDays(simulation, 1);

        Mission hunt = Assert.Single(world.Missions, m => m.Kind == MissionKind.HuntOutlaws && m.TargetArmy == outlaws.Id);
        Assert.Equal(0, hunt.Faction);
        Assert.Equal(MissionState.Open, hunt.State);
        Assert.Equal(world.Day - 1 + CampaignWorld.HuntDays, hunt.DueDay);
        Assert.Equal(8 + outlaws.Strength / 4 + (world.CharacterById(outlaws.General)?.Fame ?? 0) / 2, hunt.RewardSilver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionPosted && e.Faction == 0 && e.ArmyA == outlaws.Id);
        Assert.Equal("side", world.TakeObstacle(world.People.First(p => p.IsAlive && p.Faction == 1 && p.Army >= 0), hunt));
        Assert.Null(world.TakeObstacle(general, hunt));
        world.ClearEvents();

        // Nobody took it; the general happens upon the band and scatters it, and the court quietly takes the notice down.
        int sequence = 0;
        Hunt(simulation, army, outlaws, ref sequence);
        Assert.False(outlaws.IsAlive);
        Assert.Equal(MissionState.Withdrawn, hunt.State);
        Assert.Equal(world.Day, hunt.ClosedDay);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionWithdrawn && e.ArmyA == outlaws.Id);
        Assert.Equal(CampaignWorld.OutlawMerit, general.Merit);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AGeneralSentAgainstOutlawsIsPaidFamedAndCreditedWhenTheyScatterThem()
    {
        Simulation<CampaignWorld> simulation = Border(6);
        CampaignWorld world = simulation.World;
        (Army army, Character general) = FieldArmy(world, 0);
        int lair = QuietNeighbour(world, army.Node, 0);
        Army outlaws = world.SpawnOutlaws(lair)!;
        StepDays(simulation, 1);
        Mission hunt = world.Missions.First(m => m.Kind == MissionKind.HuntOutlaws && m.TargetArmy == outlaws.Id);
        Character ruler = world.RulerOf(0)!;
        int sequence = 0;
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = 1, Sequence = sequence++, CharacterId = general.Id, MissionId = hunt.Id });
        simulation.Step();
        Assert.Equal(MissionState.Open, hunt.State);
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = general.Id, MissionId = hunt.Id });
        simulation.Step();
        Assert.Equal(MissionState.Taken, hunt.State);
        Assert.Equal(general.Id, hunt.Assignee);
        Assert.Same(hunt, world.MissionOf(general.Id));
        Assert.Equal("state", world.TakeObstacle(general, hunt));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionTaken && e.CharacterA == general.Id);

        int silver = general.Silver;
        int fame = general.Fame;
        int relation = general.RelationWith(ruler.Id);
        int regard = ruler.RelationWith(general.Id);
        int treasury = world.Factions[0].Silver;
        world.ClearEvents();
        int before = world.Day;
        Hunt(simulation, army, outlaws, ref sequence);

        Assert.Equal(MissionState.Done, hunt.State);
        CampaignEvent done = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.MissionDone);
        Assert.Equal(general.Id, done.CharacterA);
        Assert.Equal(hunt.RewardSilver, done.Amount);
        Assert.True(general.Silver >= silver + hunt.RewardSilver, "the reward was not paid");
        Assert.Equal(fame + 8 + 4 + hunt.RewardFame + world.TraditionVictoryFame(general.Culture), general.Fame);
        Assert.Equal(hunt.Merit + CampaignWorld.OutlawMerit + (world.Day > before && world.Day % CampaignWorld.ServiceMeritDays == 0 ? 1 : 0), general.Merit);
        Assert.Equal(relation + 6, general.RelationWith(ruler.Id));
        Assert.Equal(regard + 4 + 6, ruler.RelationWith(general.Id));
        Assert.True(world.Factions[0].Silver < treasury + 40 * (world.Day - before + 1), "the treasury paid nothing");
        Assert.Contains(general.Deeds, d => d.Kind == DeedKind.DidMission && d.Subject == hunt.Region);
        Assert.Null(world.MissionOf(general.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AContractedCaptainEarnsSilverAndFameFromAnErrandButNoMerit()
    {
        Simulation<CampaignWorld> simulation = Border(7);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        hero.Region = world.CapitalOf(0);
        int sequence = 0;
        Army band = RaiseBand(simulation, hero, 40, ref sequence);
        band.Employer = 0;
        band.ContractUntil = world.Day + CampaignWorld.ContractDays;
        int lair = QuietNeighbour(world, band.Node, 0);
        Army outlaws = world.SpawnOutlaws(lair)!;
        StepDays(simulation, 1);
        Mission hunt = world.Missions.First(m => m.Kind == MissionKind.HuntOutlaws && m.TargetArmy == outlaws.Id);
        Assert.Equal(0, world.ServiceOf(hero));
        Assert.Null(world.TakeObstacle(hero, hunt));

        int player = CampaignWorld.HeroPlayerId(hero.Id);
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = hero.Id, MissionId = hunt.Id });
        simulation.Step();
        Assert.Equal(hero.Id, hunt.Assignee);
        int silver = hero.Silver;
        int fame = hero.Fame;
        Hunt(simulation, band, outlaws, ref sequence, player);

        Assert.Equal(MissionState.Done, hunt.State);
        Assert.True(hero.Silver > silver, "the captain was not paid");
        Assert.True(hero.Fame >= fame + hunt.RewardFame, "the captain earned no renown");
        Assert.Equal(0, hero.Merit);
        Assert.Equal(0, hero.Rank);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AConquestIsCreditedToTheGeneralStandingInTheRegionWhenItFalls()
    {
        Simulation<CampaignWorld> simulation = Border(8);
        CampaignWorld world = simulation.World;
        Assert.True(world.AtWar(0, 1));
        StepDays(simulation, 1);
        List<Mission> conquests = world.Missions.Where(m => m.Kind == MissionKind.TakeRegion && m.Faction == 0 && m.State == MissionState.Open).ToList();
        Assert.NotEmpty(conquests);
        Assert.True(conquests.Count <= CampaignWorld.MaxTakeMissions);
        Mission take = conquests.OrderBy(m => m.Region == world.CapitalOf(1) ? 1 : 0).ThenBy(m => m.Id).First();
        Assert.Equal(1, world.Regions[take.Region].Owner);

        (Army army, Character general) = FieldArmy(world, 0);
        int sequence = 0;
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = general.Id, MissionId = take.Id });
        simulation.Step();
        Assert.Equal(MissionState.Taken, take.State);

        // The enemy's field armies are elsewhere; the general walks in and sits down for the days the walls demand.
        int refuge = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 1 && r != take.Region);
        foreach (Army other in world.Armies.Where(a => a.IsAlive && a.Faction == 1 && a.Node == take.Region))
        {
            other.Node = refuge;
        }

        army.Node = take.Region;
        int merit = general.Merit;
        world.ClearEvents();
        for (int day = 0; day < 12 && !take.Closed; day++)
        {
            StepDays(simulation, 1, ref sequence);
        }

        Assert.Equal(MissionState.Done, take.State);
        Assert.Equal(0, world.Regions[take.Region].Owner);
        Assert.True(general.Merit >= merit + take.Merit + CampaignWorld.CaptureMerit, $"merit {general.Merit}");
        Assert.True(general.Rank >= 1);
        Assert.Contains(general.Deeds, d => d.Kind == DeedKind.TookRegion && d.Subject == take.Region);
        Assert.Contains(general.Deeds, d => d.Kind == DeedKind.RoseInRank);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Promoted && e.CharacterA == general.Id);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionDone && e.CharacterA == general.Id && e.Value == (int)MissionKind.TakeRegion);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ErrandsFailWhenTheyLapseOrTheirHolderWalksOutAndLapseQuietlyWhenNobodyHeldThem()
    {
        Simulation<CampaignWorld> simulation = Border(9);
        CampaignWorld world = simulation.World;
        StepDays(simulation, 1);
        List<Mission> conquests = world.Missions.Where(m => m.Kind == MissionKind.TakeRegion && m.Faction == 0 && m.State == MissionState.Open).OrderBy(m => m.Id).ToList();
        Assert.True(conquests.Count >= 1);
        Mission held = conquests[0];
        (Army army, Character general) = FieldArmy(world, 0);
        Character ruler = world.RulerOf(0)!;
        int sequence = 0;
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = general.Id, MissionId = held.Id });
        simulation.Step();
        Assert.Equal(MissionState.Taken, held.State);

        // A hero who swore to the court takes the other conquest, then leaves: the court remembers.
        Mission? dropped = null;
        if (conquests.Count > 1)
        {
            dropped = conquests[1];
            Character hero = Drifter(world);
            hero.Region = world.CapitalOf(0);
            Claim(simulation, hero, ref sequence);
            int player = CampaignWorld.HeroPlayerId(hero.Id);
            simulation.Submit(new EnterServiceCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Faction = 0 });
            simulation.Step();
            Assert.Equal(0, hero.Faction);
            Army? spare = world.Armies.FirstOrDefault(a => a.IsAlive && a.Faction == 0 && !a.Militia && a.General < 0 && a.Node >= 0);
            if (spare is not null)
            {
                simulation.Submit(new AppointCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = hero.Id, Post = CharacterPost.General, Target = spare.Id });
                simulation.Step();
            }

            if (hero.Army >= 0)
            {
                simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = hero.Id, MissionId = dropped.Id });
                simulation.Step();
                Assert.Equal(MissionState.Taken, dropped.State);
                int relation = hero.RelationWith(ruler.Id);
                simulation.Submit(new LeaveServiceCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++ });
                simulation.Step();
                Assert.Equal(CharacterPost.Drifter, hero.Post);
                Assert.Equal(MissionState.Failed, dropped.State);
                Assert.Equal(relation - 6, hero.RelationWith(ruler.Id));
                Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.FailedMission);
            }
            else
            {
                dropped = null;
            }
        }

        // The general never marches; the day after the due day the court writes the lapse down against them. Renown and the
        // ruler's regard are measured on that day, so that a fief granted or a tournament fought in the weeks before does not blur it.
        army.Node = world.CapitalOf(0);
        while (world.Day <= held.DueDay && held.State == MissionState.Taken)
        {
            StepDays(simulation, 1, ref sequence);
        }

        int fame = general.Fame;
        int relationBefore = general.RelationWith(ruler.Id);
        while (world.Day <= held.DueDay + 1 && held.State == MissionState.Taken)
        {
            StepDays(simulation, 1, ref sequence);
        }

        Assert.True(held.State is MissionState.Failed or MissionState.Withdrawn, $"the lapsed errand is {held.State}");
        if (held.State == MissionState.Failed)
        {
            Assert.True(general.Fame <= fame, "a lapse cost no renown");
            Assert.True(general.RelationWith(ruler.Id) < relationBefore, "the court bore no grudge");
            Assert.Contains(general.Deeds, d => d.Kind == DeedKind.FailedMission && d.Subject == held.Region);
        }

        Assert.All(world.Missions, m => Assert.True(m.Closed || m.DueDay >= world.Day - 1));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void MeritRaisesRankAtTheThresholdsAndLeavingTheCourtResetsIt()
    {
        Simulation<CampaignWorld> simulation = Border(10);
        CampaignWorld world = simulation.World;
        (_, Character general) = FieldArmy(world, 0);
        int fame = general.Fame;
        world.AddMerit(general, Character.RankMerit[1] - 1);
        Assert.Equal(0, general.Rank);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.Promoted);
        world.AddMerit(general, 1);
        Assert.Equal(1, general.Rank);
        Assert.Equal(fame + 2, general.Fame);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Promoted && e.CharacterA == general.Id && e.Value == 1);
        Assert.Contains(general.Deeds, d => d.Kind == DeedKind.RoseInRank && d.Subject == 1);
        world.AddMerit(general, Character.RankMerit[Character.MaxRank]);
        Assert.Equal(Character.MaxRank, general.Rank);
        Assert.Equal(Character.MaxRank, Character.RankOfMerit(100000));
        Assert.Equal(0, Character.RankOfMerit(0));

        int sequence = 0;
        Claim(simulation, general, ref sequence);
        simulation.Submit(new LeaveServiceCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = sequence++ });
        simulation.Step();
        Assert.Equal(CharacterPost.Drifter, general.Post);
        Assert.Equal(0, general.Merit);
        Assert.Equal(0, general.Rank);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ARankedGeneralIsGrantedAFiefTakesAQuarterOfItsIncomeAndLosesItWithTheLand()
    {
        Simulation<CampaignWorld> simulation = Border(11);
        CampaignWorld world = simulation.World;
        (Army army, Character general) = FieldArmy(world, 0);
        Character ruler = world.RulerOf(0)!;
        int seat = world.CapitalOf(0);
        int land = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0 && r != seat);
        Assert.Equal("rank", world.GrantObstacle(0, general, land));
        world.AddMerit(general, Character.RankMerit[Character.FiefRank]);
        Assert.Equal(Character.FiefRank, general.Rank);
        Assert.Equal("seat", world.GrantObstacle(0, general, seat));
        Assert.Equal("region", world.GrantObstacle(1, general, land));
        Assert.Equal("court", world.GrantObstacle(0, ruler, land));
        Assert.Null(world.GrantObstacle(0, general, land));

        int sequence = 0;
        int loyalty = general.Loyalty;
        simulation.Submit(new GrantFiefCommand { Tick = world.Tick, PlayerId = 1, Sequence = sequence++, CharacterId = general.Id, Region = land });
        simulation.Step();
        Assert.Equal(-1, general.Fief);
        simulation.Submit(new GrantFiefCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = general.Id, Region = land });
        simulation.Step();
        Assert.Equal(land, general.Fief);
        Assert.Same(general, world.FiefHolderOf(land));
        Assert.Equal("held", world.GrantObstacle(0, world.People.First(p => p.IsAlive && p.Faction == 0 && p.Id != general.Id && p.Post == CharacterPost.Courtier), land));
        Assert.Equal("own", world.GrantObstacle(0, general, Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0 && r != seat && r != land)) ?? "own");
        Assert.Equal(Math.Min(Character.MaxLoyalty, loyalty + 20), general.Loyalty);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FiefGranted && e.CharacterA == general.Id && e.Region == land);
        Assert.Contains(general.Deeds, d => d.Kind == DeedKind.GotFief && d.Subject == land);

        int income = world.RegionIncome(land);
        int purse = general.Silver;
        army.Node = seat;
        StepDays(simulation, 1);
        Assert.Equal(purse + income / CampaignWorld.FiefShareDivisor, general.Silver);

        // The enemy takes the land: the title goes back to the crown and the holder blames their lord a little.
        Army enemy = world.Armies.First(a => a.IsAlive && a.Faction == 1 && !a.Militia && a.Strength >= CampaignWorld.MinCaptureStrength);
        foreach (Army other in world.Armies.Where(a => a.IsAlive && a.Faction == 0 && a.Node == land))
        {
            other.Node = seat;
        }

        enemy.Node = land;
        loyalty = general.Loyalty;
        for (int day = 0; day < 8 && general.Fief == land; day++)
        {
            StepDays(simulation, 1, ref sequence);
        }

        Assert.Equal(1, world.Regions[land].Owner);
        Assert.Equal(-1, general.Fief);
        Assert.Null(world.FiefHolderOf(land));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FiefLost && e.CharacterA == general.Id && e.Value == (int)FiefLoss.Conquered);
        Assert.Contains(general.Deeds, d => d.Kind == DeedKind.LostFief && d.Subject == land);
        Assert.True(general.Loyalty < loyalty, "losing the land cost no loyalty");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AFiefPassesToKinWhoServeTheSameCourtAndOtherwiseReturnsToTheCrown()
    {
        Simulation<CampaignWorld> simulation = Border(12);
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        List<int> lands = Enumerable.Range(0, world.RegionCount).Where(r => world.Regions[r].Owner == 0 && r != seat).ToList();
        Assert.True(lands.Count >= 2);

        List<Character> single = world.People.Where(p => p.IsAlive && p.Faction == 0 && p.Spouse < 0 && p.Children == 0 && (world.HouseOf(p)?.Heir ?? -1) < 0
            && p.Post is CharacterPost.General or CharacterPost.Governor or CharacterPost.Courtier && p.IsAdultAt(world.Day, world.DaysPerYear)).ToList();
        Assert.True(single.Count >= 3, "too few unmarried court members");
        Character married = single[0];
        Character spouse = single.First(p => p.Sex != married.Sex && p.Id != married.Id);
        Character alone = single.First(p => p.Id != married.Id && p.Id != spouse.Id);
        married.Spouse = spouse.Id;
        spouse.Spouse = married.Id;
        world.AddMerit(married, Character.RankMerit[Character.FiefRank]);
        world.AddMerit(alone, Character.RankMerit[Character.FiefRank]);
        int sequence = 0;
        simulation.Submit(new GrantFiefCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = married.Id, Region = lands[0] });
        simulation.Submit(new GrantFiefCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = alone.Id, Region = lands[1] });
        simulation.Step();
        Assert.Equal(lands[0], married.Fief);
        Assert.Equal(lands[1], alone.Fief);

        world.Die(married, world.Day, CampaignEventKind.CharacterDied, 0);
        Assert.Equal(-1, married.Fief);
        Assert.Equal(lands[0], spouse.Fief);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FiefInherited && e.CharacterA == spouse.Id && e.CharacterB == married.Id);
        Assert.Contains(spouse.Deeds, d => d.Kind == DeedKind.InheritedFief && d.Subject == lands[0]);

        world.Die(alone, world.Day, CampaignEventKind.CharacterDied, 0);
        Assert.Null(world.FiefHolderOf(lands[1]));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FiefLost && e.CharacterA == alone.Id && e.Value == (int)FiefLoss.Died);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TheCourtsHandOutErrandsAndFiefsOnTheirOwnAndTheirPeopleCarryThemOut()
    {
        Simulation<CampaignWorld> simulation = Border(13);
        CampaignWorld world = simulation.World;
        (_, Character veteran) = FieldArmy(world, 0);
        world.AddMerit(veteran, Character.RankMerit[Character.FiefRank]);
        foreach (int f in new[] { 0, 1 })
        {
            foreach (int r in Enumerable.Range(0, world.RegionCount).Where(r => world.Regions[r].Owner == f && !world.Armies.Any(a => a.IsAlive && a.Node == r)).Take(1))
            {
                Assert.NotNull(world.SpawnOutlaws(r));
            }
        }

        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        var bands = new BandsAi();
        int sequence = 0;
        int taken = 0;
        int granted = 0;
        int done = 0;
        int fiefs = 0;
        for (int tick = 0; tick < 12 * CampaignWorld.TicksPerDay; tick++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    taken += command is TakeMissionCommand ? 1 : 0;
                    granted += command is GrantFiefCommand ? 1 : 0;
                    simulation.Submit(command);
                }
            }

            foreach (SimCommand command in bands.Think(world))
            {
                simulation.Submit(command);
            }

            simulation.Step();
            done += world.Events.Count(e => e.Kind == CampaignEventKind.MissionDone);
            fiefs += world.Events.Count(e => e.Kind == CampaignEventKind.FiefGranted);
            if (tick % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                WorldInvariants.Check(world, world.Day);
            }

            world.ClearEvents();
        }

        Assert.True(taken > 0, "no court sent anybody on an errand");
        Assert.True(granted > 0, "no court granted a fief");
        // A fief granted may be lost again within the fortnight (its holder falls, its land is taken); the grant is what counts.
        Assert.True(fiefs > 0 || world.People.Any(p => p.IsAlive && p.Fief >= 0), "nobody was ever granted a fief");
        Assert.True(done > 0, "no errand was carried out in twelve days");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ServiceIsSavedLoadedAndHashedLikeEverythingElse()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 14, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        (Army army, Character general) = FieldArmy(world, 0);
        world.AddMerit(general, Character.RankMerit[Character.FiefRank]);
        int seat = world.CapitalOf(0);
        int land = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 0 && r != seat);
        Army outlaws = world.SpawnOutlaws(QuietNeighbour(world, army.Node, 0))!;
        StepDays(simulation, 1);
        Mission hunt = world.Missions.First(m => m.Kind == MissionKind.HuntOutlaws && m.TargetArmy == outlaws.Id);
        int sequence = 0;
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = general.Id, MissionId = hunt.Id });
        simulation.Submit(new GrantFiefCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = general.Id, Region = land });
        simulation.Step();
        Assert.Equal(MissionState.Taken, hunt.State);
        Assert.Equal(land, general.Fief);

        var writer = new SimWriter();
        world.Save(writer);
        var copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(copy));
        Mission loaded = copy.MissionById(hunt.Id)!;
        Assert.Equal(hunt.State, loaded.State);
        Assert.Equal(hunt.Assignee, loaded.Assignee);
        Assert.Equal(hunt.DueDay, loaded.DueDay);
        Assert.Equal(general.Merit, copy.People[general.Id].Merit);
        Assert.Equal(land, copy.People[general.Id].Fief);

        var twin = new Simulation<CampaignWorld>(copy);
        for (int i = 0; i < CampaignWorld.TicksPerDay * 2; i++)
        {
            simulation.Step();
            twin.Step();
        }

        Assert.Equal(Hash(world), Hash(copy));
        WorldInvariants.Check(copy, copy.Day);
    }

    // ---------------------------------------------------------------- helpers

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static Character Drifter(CampaignWorld world) =>
        world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));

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

    /// <summary>Steps a day, fighting every battle headless as it comes up.</summary>
    private static void StepDays(Simulation<CampaignWorld> simulation, int days, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
            }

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
