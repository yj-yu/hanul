using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The eight peoples on the campaign map: villages, standing, and the bands a faction hires and loses.</summary>
public sealed class CampaignMercenaryTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Huinmoe = ContentId.Parse("core:region/huinmoe");
    private static readonly ContentId Taegyeong = ContentId.Parse("core:region/taegyeong");
    private static readonly ContentId Dolme = ContentId.Parse("core:people/dolme");
    private static readonly ContentId Yeoubi = ContentId.Parse("core:people/yeoubi");
    private static readonly ContentId Haein = ContentId.Parse("core:people/haein");

    [Fact]
    public void EveryPeopleHasAVillageBandsOfItsOwnKindAndAnOpinionOfSomeCulture()
    {
        ContentDatabase content = Content.Value;
        List<Folk> peoples = content.Peoples.ToList();
        Assert.Equal(8, peoples.Count);
        foreach (Folk folk in peoples)
        {
            Assert.NotEmpty(folk.Bands);
            foreach (MercenaryBand band in folk.Bands)
            {
                UnitType unit = content.GetUnit(band.Unit);
                Assert.Equal(folk.Id, unit.Culture);
                Assert.Contains(folk.Trait, unit.Tags);
                Assert.True(band.Size > 0);
            }

            Assert.Contains(content.Regions, region => region.Peoples.Contains(folk.Id));
            Assert.NotEmpty(folk.Standing);
            Assert.All(folk.Standing.Keys, culture => Assert.True(content.TryGetCulture(ContentId.Parse(culture), out _), $"{folk.Id} has a standing with unknown {culture}"));
        }
    }

    [Fact]
    public void AFactionHiresABandWhereThePeopleLiveAndPaysWhatTheirStandingAsks()
    {
        ContentDatabase content = Content.Value;
        var simulation = new Simulation<CampaignWorld>(ArmiesAt(content, 1, (0, Huinmoe), (1, Taegyeong)));
        CampaignWorld world = simulation.World;
        int dolme = world.PeopleIndex(Dolme);
        int yeoubi = world.PeopleIndex(Yeoubi);
        Assert.True(dolme >= 0 && yeoubi >= 0);
        Army hanmoe = world.Armies.First(a => a.Faction == 0);
        Army cheonwon = world.Armies.First(a => a.Faction == 1);
        Assert.Contains(dolme, world.RegionPeoples(hanmoe.Node));
        Assert.Contains(yeoubi, world.RegionPeoples(cheonwon.Node));

        // Seeds from the content: the Dolme like Hanmoe (friendly, half price), the Yeoubi distrust Cheonwon (cold, double).
        Folk dolmeFolk = world.FolkOf(dolme);
        Folk yeoubiFolk = world.FolkOf(yeoubi);
        Assert.Equal(StandingBand.Friendly, CampaignWorld.BandOf(world.Standing(0, dolme)));
        Assert.Equal(StandingBand.Cold, CampaignWorld.BandOf(world.Standing(1, yeoubi)));
        int dolmeBase = CampaignWorld.BaseBandPrice(content.GetUnit(dolmeFolk.Bands[0].Unit));
        int yeoubiBase = CampaignWorld.BaseBandPrice(content.GetUnit(yeoubiFolk.Bands[0].Unit));
        Assert.Equal(Math.Max(10, dolmeBase / 2), world.BandPrice(0, dolme, 0));
        Assert.Equal(yeoubiBase * 2, world.BandPrice(1, yeoubi, 0));

        world.Factions[0].Silver = 5000;
        int standing = world.Standing(0, dolme);
        int price = world.BandPrice(0, dolme, 0);
        int sequence = 0;
        simulation.Submit(new HireBandCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, ArmyId = hanmoe.Id, People = Dolme, Band = 0 });
        simulation.Step();

        ArmySquad band = Assert.Single(hanmoe.Squads, s => s.Mercenary);
        Assert.Equal(dolme, band.People);
        Assert.Equal(dolmeFolk.Bands[0].Unit, band.Unit);
        Assert.Equal(dolmeFolk.Bands[0].Size, band.Count);
        Assert.Equal(dolmeFolk.Bands[0].Size, band.Full);
        Assert.Equal(5000 - price, world.Factions[0].Silver);
        Assert.Equal(standing + CampaignWorld.HireStandingGain, world.Standing(0, dolme));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BandHired && e.People == dolme && e.ArmyA == hanmoe.Id && e.Faction == 0);

        // A second band fills the army; a third is refused and the obstacle says why.
        simulation.Submit(new HireBandCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, ArmyId = hanmoe.Id, People = Dolme, Band = 1 });
        simulation.Step();
        Assert.Equal(CampaignWorld.MaxBandsPerArmy, CampaignWorld.BandsIn(hanmoe));
        Assert.Equal("full", world.HireObstacle(0, hanmoe, dolme, 0));
        int silver = world.Factions[0].Silver;
        simulation.Submit(new HireBandCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, ArmyId = hanmoe.Id, People = Dolme, Band = 0 });
        simulation.Step();
        Assert.Equal(CampaignWorld.MaxBandsPerArmy, CampaignWorld.BandsIn(hanmoe));
        Assert.Equal(silver, world.Factions[0].Silver);

        // Nobody hires through another faction's army, and a people sells nothing where it does not live.
        Assert.Equal("army", world.HireObstacle(1, hanmoe, dolme, 0));
        Assert.Equal("village", world.HireObstacle(0, hanmoe, world.PeopleIndex(Haein), 0));
    }

    [Fact]
    public void HostilePeopleSellNothingAndDismissedBandsLeaveOffended()
    {
        ContentDatabase content = Content.Value;
        var simulation = new Simulation<CampaignWorld>(ArmiesAt(content, 2, (0, Huinmoe), (1, Taegyeong)));
        CampaignWorld world = simulation.World;
        int dolme = world.PeopleIndex(Dolme);
        Army hanmoe = world.Armies.First(a => a.Faction == 0);
        world.Factions[0].Silver = 5000;

        world.SetStanding(0, dolme, -60);
        Assert.Equal(-1, world.BandPrice(0, dolme, 0));
        Assert.Equal("hostile", world.HireObstacle(0, hanmoe, dolme, 0));
        simulation.Submit(new HireBandCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = hanmoe.Id, People = Dolme, Band = 0 });
        simulation.Step();
        Assert.Equal(0, CampaignWorld.BandsIn(hanmoe));

        world.SetStanding(0, dolme, 10);
        simulation.Submit(new HireBandCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, ArmyId = hanmoe.Id, People = Dolme, Band = 0 });
        simulation.Step();
        int index = hanmoe.Squads.FindIndex(s => s.Mercenary);
        Assert.True(index >= 0);
        int native = hanmoe.Squads.Count - 1;
        int standing = world.Standing(0, dolme);

        // Dismissing a native block does nothing; dismissing the band sends it home and costs standing.
        simulation.Submit(new DismissBandCommand { Tick = world.Tick, PlayerId = 0, Sequence = 2, ArmyId = hanmoe.Id, Squad = index == 0 ? 1 : 0 });
        simulation.Step();
        Assert.Equal(native + 1, hanmoe.Squads.Count);
        simulation.Submit(new DismissBandCommand { Tick = world.Tick, PlayerId = 0, Sequence = 3, ArmyId = hanmoe.Id, Squad = index });
        simulation.Step();
        Assert.Equal(native, hanmoe.Squads.Count);
        Assert.DoesNotContain(hanmoe.Squads, s => s.Mercenary);
        Assert.Equal(standing - CampaignWorld.DismissStandingLoss, world.Standing(0, dolme));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BandDismissed && e.People == dolme && e.ArmyA == hanmoe.Id);
    }

    [Fact]
    public void BandsAreNeverRefilledFromTheRegionsRecruitsAndRaidingAPeoplesHomeSoursThem()
    {
        ContentDatabase content = Content.Value;
        var simulation = new Simulation<CampaignWorld>(ArmiesAt(content, 3, (0, Huinmoe), (1, Taegyeong)));
        CampaignWorld world = simulation.World;
        int dolme = world.PeopleIndex(Dolme);
        Army hanmoe = world.Armies.First(a => a.Faction == 0);
        world.Factions[0].Silver = 5000;
        simulation.Submit(new HireBandCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = hanmoe.Id, People = Dolme, Band = 0 });
        simulation.Step();

        int band = hanmoe.Squads.FindIndex(s => s.Mercenary);
        int native = hanmoe.Squads.FindIndex(s => !s.Mercenary);
        hanmoe.Squads[band] = hanmoe.Squads[band] with { Count = 10 };
        hanmoe.Squads[native] = hanmoe.Squads[native] with { Count = 10 };
        int region = hanmoe.Node;
        world.Regions[region].Recruits = 100;
        for (int tick = 0; tick < 3 * CampaignWorld.TicksPerDay; tick++)
        {
            simulation.Step();
        }

        Assert.True(hanmoe.IsAlive && hanmoe.Node == region, "the army should have rested at home");
        Assert.Equal(10, hanmoe.Squads[band].Count);
        Assert.True(hanmoe.Squads[native].Count > 10, "the native block was never refilled");

        // The people who live where an army raids think less of its faction every day.
        int standing = world.Standing(0, dolme);
        hanmoe.Raiding = true;
        world.RaidStanding();
        world.RaidStanding();
        Assert.Equal(standing - 2 * CampaignWorld.RaidStandingLoss, world.Standing(0, dolme));
    }

    [Fact]
    public void TheAiHiresBandsItCanAffordAndStandingAndBandsSurviveSaveAndLoad()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = CampaignSetup.BorderWar(content, 9, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        world.Factions[0].Silver = 20000;
        world.Factions[1].Silver = 20000;
        var commanders = new[] { new CampaignAi(0, 0), new CampaignAi(1, 1) };
        int hired = 0;
        int sequence = 0;
        for (int ran = 0; ran < 4 * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 12000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
            hired += world.Events.Count(e => e.Kind == CampaignEventKind.BandHired);
            world.ClearEvents();
        }

        Assert.True(hired > 0, "no faction hired a band in four days with a full treasury");
        Assert.Contains(world.Armies, a => a.IsAlive && CampaignWorld.BandsIn(a) > 0);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(HashOf(world), HashOf(restored));
        for (int f = 0; f < world.Factions.Count; f++)
        {
            for (int p = 0; p < world.PeopleCount; p++)
            {
                Assert.Equal(world.Standing(f, p), restored.Standing(f, p));
            }
        }

        for (int i = 0; i < world.Armies.Count; i++)
        {
            Assert.Equal(world.Armies[i].Squads.Select(s => s.People), restored.Armies[i].Squads.Select(s => s.People));
        }
    }

    /// <summary>Border-war regions with one standard army per faction standing where the test says.</summary>
    private static CampaignWorld ArmiesAt(ContentDatabase content, ulong seed, params (int Faction, ContentId Region)[] placements)
    {
        Scenario border = content.GetScenario(CampaignSetup.BorderWarScenario);
        var regions = border.Regions!.Select(content.GetRegion).ToList();
        ContentId[] cultures = { Hanmoe, Cheonwon };
        var setup = new CampaignSetup(
            content,
            seed,
            cultures.Select(c => new FactionSetup(c, content.GetCulture(c).Names)).ToArray(),
            placements.Select(p => new ArmyPlacement(p.Faction, p.Region, CampaignSetup.StandardArmy(content, cultures[p.Faction], 1))).ToArray(),
            regions);
        return CampaignWorld.Create(setup);
    }

    private static ulong HashOf(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
