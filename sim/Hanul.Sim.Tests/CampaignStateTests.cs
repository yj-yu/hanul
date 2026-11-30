using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignStateTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Treasurer = ContentId.Parse("core:seat/treasurer");
    private static readonly ContentId Watch = ContentId.Parse("core:seat/watch");
    private static readonly ContentId Harsh = ContentId.Parse("core:law/harsh");
    private static readonly ContentId Lenient = ContentId.Parse("core:law/lenient");
    private static readonly ContentId Collective = ContentId.Parse("core:law/collective");
    private static readonly ContentId CodifiedLaw = ContentId.Parse("core:doctrine/codified_law");

    private static Simulation<CampaignWorld> Border(ulong seed = 7) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void Days(Simulation<CampaignWorld> simulation, int days)
    {
        for (int t = 0; t < days * CampaignWorld.TicksPerDay; t++)
        {
            simulation.Step();
        }
    }

    private static int _sequence;

    private static void Submit(Simulation<CampaignWorld> simulation, int player, SimCommand command) =>
        simulation.Submit(command with { Tick = simulation.World.Tick, PlayerId = player, Sequence = _sequence++ });

    [Fact]
    public void EveryCourtStartsWithOneLawOfEachGroupAndItsCultureShowsInThem()
    {
        CampaignWorld world = Border().World;
        Assert.True(world.SeatList.Count >= 6, "the council has its six seats");
        Assert.True(world.LawGroupList.Count >= 7 && world.LawList.Count >= 25, "the laws should give real choices");
        Assert.True(world.BlocList.Count >= 5, "the realm has its estates");
        for (int f = 0; f < world.Factions.Count; f++)
        {
            for (int g = 0; g < world.LawGroupList.Count; g++)
            {
                Assert.Equal(g, world.GroupOfLaw(world.LawInForce(f, g)));
            }
        }

        int cheonwon = world.Factions.ToList().FindIndex(f => f.Culture == Cheonwon);
        Assert.Contains(world.LawIndexOf(ContentId.Parse("core:law/examinations")), world.StateOf(cheonwon).Laws);
        int hanmoe = world.Factions.ToList().FindIndex(f => f.Culture == Hanmoe);
        Assert.Contains(world.LawIndexOf(ContentId.Parse("core:law/soldier_farmers")), world.StateOf(hanmoe).Laws);
    }

    [Fact]
    public void ACouncilIsSeatedAtTheStartAndADutyWorksByTheMinistersSkill()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int s = world.SeatIndexOf(Treasurer);
        Character minister = Assert.IsType<Character>(world.MinisterOf(0, s));
        Assert.Equal(0, minister.Faction);
        Submit(simulation, 0, new SetDutyCommand { Seat = Treasurer, Duty = "revenue", Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();

        minister.Loyalty = 80;
        minister.Set(Ability.Governance, 50);
        int atFifty = world.RealmStatOf(0, RealmStat.Income);
        minister.Set(Ability.Governance, 100);
        int atHundred = world.RealmStatOf(0, RealmStat.Income);
        int seat = world.CapitalOf(0);
        Assert.True(atHundred > atFifty, "a better treasurer brings in more");
        Assert.Contains(world.DutyYield(0, s), m => m.Stat == RealmStat.Income && m.Value == 16);

        int income = world.RegionIncome(seat);
        minister.Loyalty = CampaignWorld.SulkingLoyalty - 1;
        Assert.True(world.RegionIncome(seat) <= income, "a sulking minister works at half strength");

        Submit(simulation, 0, new AppointMinisterCommand { Seat = Treasurer, CharacterId = -1, Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.Null(world.MinisterOf(0, s));
        Assert.Contains(world.AdviceFor(0), a => a.Kind == AdviceKind.FillSeat && a.Target == s);
    }

    [Fact]
    public void AReformCostsAuthorityTakesItsDaysThenTheLawStandsAndTheEstatesFeelIt()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        FactionState state = world.StateOf(0);
        world.ForceDoctrine(0, CodifiedLaw);
        state.Authority = CampaignWorld.MaxAuthority;
        int harsh = world.LawIndexOf(Harsh);
        int commoners = world.BlocIndexOf(ContentId.Parse("core:bloc/commoners"));
        int seat = world.CapitalOf(0);
        int orderBefore = world.OrderBreakdownOf(seat).Total;
        int cost = world.ReformCost(0, harsh);
        Assert.Null(world.ReformObstacle(0, harsh));
        Assert.Equal("far", world.ReformObstacle(0, world.LawIndexOf(Collective)));

        Submit(simulation, 0, new ReformCommand { Law = Harsh, Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.Equal(harsh, state.Reform);
        Assert.Equal(CampaignWorld.MaxAuthority - cost, state.Authority);
        Assert.Equal("reforming", world.ReformObstacle(0, world.LawIndexOf(Lenient)));
        Assert.Equal(orderBefore - CampaignWorld.ReformStrain, world.OrderBreakdownOf(seat).Total);

        int resentment = world.BlocBreakdownOf(0, commoners).Laws;
        Days(simulation, state.ReformDays + 1);
        Assert.Equal(-1, state.Reform);
        Assert.Equal(harsh, world.LawInForce(0, world.GroupOfLaw(harsh)));
        Assert.True(world.BlocBreakdownOf(0, commoners).Laws < resentment, "commoners resent harsh law");
        Assert.Contains(world.LawList[harsh].Effects, m => m.Stat == RealmStat.Order);
        Assert.True(world.OrderBreakdownOf(seat).Works > 0, "harsh law adds to order");
    }

    [Fact]
    public void AReformSkippingARungOrLackingItsDoctrineIsRefused()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        FactionState state = world.StateOf(0);
        state.Authority = CampaignWorld.MaxAuthority;
        Assert.Equal("doctrine", world.ReformObstacle(0, world.LawIndexOf(Harsh)));
        Submit(simulation, 0, new ReformCommand { Law = Collective, Tick = 0, PlayerId = 0, Sequence = 0 });
        Submit(simulation, 0, new ReformCommand { Law = Harsh, Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.Equal(-1, state.Reform);
        Assert.Equal(CampaignWorld.MaxAuthority, state.Authority);

        state.Authority = 0;
        Assert.Equal("authority", world.ReformObstacle(0, world.LawIndexOf(Lenient)));
    }

    [Fact]
    public void HeavyTaxesTurnTheCommonersAndAnAngryEstateCostsTheRealm()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        FactionState state = world.StateOf(0);
        int commoners = world.BlocIndexOf(ContentId.Parse("core:bloc/commoners"));
        int before = world.ApprovalTargetOf(0, commoners);
        Submit(simulation, 0, new TaxCommand { Level = TaxLevel.High, Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.True(world.ApprovalTargetOf(0, commoners) < before - 10, "heavy dues weigh on the commoners");

        int orderPleased = world.RealmStatOf(0, RealmStat.Order);
        state.Approval[commoners] = CampaignWorld.AngryApproval;
        Assert.True(world.RealmStatOf(0, RealmStat.Order) < orderPleased, "angry commoners cost order");
        state.Approval[commoners] = CampaignWorld.UnrestApproval - 5;
        Days(simulation, 1);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BlocUnrest && e.Faction == 0 && e.Value == commoners);
        Assert.Contains(world.AdviceFor(0), a => a.Kind == AdviceKind.BlocAngry && a.Subject == commoners);
    }

    [Fact]
    public void ABlocAffairAnswerMovesAuthorityAndApproval()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        AffairDef def = Assert.Single(world.AffairList, a => a.Id.Value == "core:affair/bloc_nobles_petition");
        AffairEffect refuse = def.Options[0].Effect;
        FactionState state = world.StateOf(0);
        int nobles = world.BlocIndexOf(ContentId.Parse("core:bloc/nobles"));
        int authority = state.Authority;
        int approval = state.Approval[nobles];
        world.ApplyAffairEffect(0, world.CapitalOf(0), refuse, world.AffairList.ToList().IndexOf(def));
        Assert.Equal(authority + refuse.Authority, state.Authority);
        Assert.Equal(approval + refuse.Blocs[0].Value, state.Approval[nobles]);

        state.Approval[nobles] = 50;
        Assert.False(world.AffairFits(0, def.Trigger));
        state.Approval[nobles] = 10;
        Assert.True(world.AffairFits(0, def.Trigger) || world.Day < def.Trigger.MinDay);
    }

    [Fact]
    public void TheWatchsForeignDutyCalmsConqueredLandAndLooseCrownsEaseSprawl()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int s = world.SeatIndexOf(Watch);
        int foreign = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 1 && !world.RegionData(r).IsSea && world.RegionData(r).Culture != Hanmoe);
        world.ForceCapture(foreign, 0);
        int before = world.OrderBreakdownOf(foreign).State;
        Submit(simulation, 0, new SetDutyCommand { Seat = Watch, Duty = "pacify", Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.NotNull(world.MinisterOf(0, s));
        Assert.True(world.OrderBreakdownOf(foreign).State > before, "the watch soothes towns of other customs");

        int free = world.SprawlFreeOf(0);
        world.StateOf(0).Laws[world.GroupOfLaw(world.LawIndexOf(ContentId.Parse("core:law/league_of_lords")))] = world.LawIndexOf(ContentId.Parse("core:law/league_of_lords"));
        Assert.True(world.SprawlFreeOf(0) > free, "a league of lords holds more land before sprawl bites");
    }

    [Theory]
    [InlineData(5UL)]
    [InlineData(42UL)]
    public void TheCourtsStateSurvivesASnapshotAndRunsTheSameAfterIt(ulong seed)
    {
        Simulation<CampaignWorld> simulation = Border(seed);
        CampaignWorld world = simulation.World;
        var commanders = new[] { new CampaignAi(0, 0), new CampaignAi(1, 1) };
        foreach (FactionState state in Enumerable.Range(0, world.Factions.Count).Select(world.StateOf))
        {
            state.Authority = 300;
        }

        Run(simulation, commanders, 60);
        var writer = new SimWriter();
        world.Save(writer);
        var copy = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));
        copy.World.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy.World));
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.Equal(world.StateOf(f).Laws, copy.World.StateOf(f).Laws);
            Assert.Equal(world.StateOf(f).Approval, copy.World.StateOf(f).Approval);
            Assert.Equal(world.StateOf(f).Ministers, copy.World.StateOf(f).Ministers);
        }
    }

    [Fact]
    public void AiCourtsSeatTheirCouncilsReformLawsAndKeepTheStateSound()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 9)));
        CampaignWorld world = simulation.World;
        var commanders = Enumerable.Range(0, world.Factions.Count).Select(f => new CampaignAi(f, f)).ToArray();
        for (int f = 0; f < world.Factions.Count; f++)
        {
            world.StateOf(f).Authority = 200;
        }

        int begun = 0;
        int enacted = 0;
        for (int day = 0; day < 90; day++)
        {
            Run(simulation, commanders, 1);
            begun += world.Events.Count(e => e.Kind == CampaignEventKind.ReformBegun);
            enacted += world.Events.Count(e => e.Kind == CampaignEventKind.LawEnacted);
            world.ClearEvents();
            if (day % 15 == 14)
            {
                WorldInvariants.Check(world, world.Day);
            }
        }

        Assert.True(begun >= 2, $"courts should begin reforms ({begun})");
        Assert.True(enacted >= 1, $"some reform should come to pass ({enacted})");
        int seated = 0;
        for (int f = 0; f < world.Factions.Count; f++)
        {
            for (int s = 0; s < world.SeatList.Count; s++)
            {
                seated += world.MinisterOf(f, s) is null ? 0 : 1;
            }
        }

        Assert.True(seated >= world.Factions.Count * 3, $"councils should stay seated ({seated})");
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
