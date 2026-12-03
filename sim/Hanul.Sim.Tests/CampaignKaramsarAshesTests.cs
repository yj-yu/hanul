using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignKaramsarAshesTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<ContentDatabase> OldContent = new(() => ContentDatabase.Load(
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).StartsWith("zz_karamsar_ashes", StringComparison.Ordinal))
            .Where(path => !Path.GetFileName(path).StartsWith("zz_star_well_", StringComparison.Ordinal))
            .Select(CampaignStarWellWarningTests.BeforeLettersFile)));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Decision = Beat("03_well");

    [Theory]
    [InlineData(0, "seals", "beltasar", false)]
    [InlineData(1, "keeper", "safigan", false)]
    [InlineData(1, "keeper", "safigan", true)]
    [InlineData(2, "filed", "nurdos", false)]
    public void BothTestimoniesLeadToAWellDecisionAndTheWritMustActuallyArrive(int option, string route, string destination, bool missDeadline)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, Scenario, 932);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(OldContent.Value, Scenario, 932));
        int capital = Region(world, "mirzavan");
        int spring = Region(world, "nurdos");
        int seal = Region(world, "beltasar");
        int rope = Region(world, "safigan");
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        hero.Region = capital;
        hero.Silver = 300;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        RideTo(world, hero, spring);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        WaitDay(world);
        Assert.True(Entry(world, id, Beat("01_jar")) >= 0);
        RideTo(world, hero, seal);
        WaitDay(world);
        Assert.True(Entry(world, id, Beat("02_seal")) >= 0);
        RideTo(world, hero, capital);
        WaitDay(world);
        Assert.Equal(-1, Entry(world, id, Decision));
        RideTo(world, hero, rope);
        WaitDay(world);
        Assert.True(Entry(world, id, Beat("02_rope")) >= 0);
        RideTo(world, hero, capital);
        WaitDay(world);
        int entry = Entry(world, id, Decision);
        Assert.True(entry >= 0);
        int day = world.SagaLog[entry].Day;
        int sponsor = world.SagaLog[entry].Court;
        Assert.Equal(world.Regions[capital].Owner, sponsor);
        world.Factions[sponsor].Silver = 100;
        world.RealmOf(capital).Order = 50;

        Choose(world, player, entry, option);
        Assert.Equal(option, world.SagaChosen(entry));
        Assert.Equal(100 - (option == 0 ? 42 : option == 1 ? 68 : 0), world.Factions[sponsor].Silver);
        Assert.Equal(50 + (option == 0 ? 5 : option == 1 ? 9 : 0), world.RealmOf(capital).Order);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        string ending = "05_" + route;
        int to = Region(world, destination);

        if (option < 2)
        {
            WaitDay(world);
            ContentId quest = ContentId.Parse("core:quest/zz_karamsar_ashes_" + route);
            ContentId lore = ContentId.Parse("core:lore/zz_karamsar_ashes_" + route);
            Mission mission = Assert.Single(world.Missions, contract => contract.Quest == quest);
            Assert.Equal(to, mission.Region);
            Assert.Equal(id, mission.OfferedTo);
            world.Advance(new SimCommand[] { new TakeMissionCommand
            {
                Tick = world.Tick, PlayerId = player, Sequence = 0, MissionId = mission.Id, CharacterId = id
            } });
            Assert.Equal(MissionState.Taken, mission.State);
            world = Reload(world, setup);
            hero = world.CharacterById(id)!;
            mission = Assert.Single(world.Missions, contract => contract.Quest == quest);
            if (missDeadline)
            {
                int offerDay = world.SagaLog[Entry(world, id, Beat("04_" + route))].Day;
                AdvanceTo(world, mission.DueDay + 2);
                Assert.NotEqual(MissionState.Taken, mission.State);
                Assert.False(world.KnowsLore(world.LoreIndex(lore), -1, id));
                RideTo(world, hero, to);
                AdvanceTo(world, offerDay + 49);
                Assert.Equal(-1, Entry(world, id, Beat(ending)));
                ending = "05_late_" + route;
            }
            else
            {
                RideTo(world, hero, to);
                WaitDay(world);
                Assert.Equal(MissionState.Done, mission.State);
                Assert.True(world.KnowsLore(world.LoreIndex(lore), -1, id));
                Assert.Equal(-1, Entry(world, id, Beat(ending)));
                AdvanceTo(world, day + 20);
            }
        }
        else
        {
            RideTo(world, hero, to);
            AdvanceTo(world, day + 20);
        }

        int aftermath = Entry(world, id, Beat(ending));
        Assert.True(aftermath >= 0);
        Assert.Equal(to, world.SagaLog[aftermath].Region);
        AgeRecord age = WorldLegacy.Record(world, "karamsar-ashes", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Beat(ending), Assert.Single(age.Decisions, record => record.Beat == Decision).EchoBeat);
    }

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_karamsar_ashes_" + suffix);
    private static int Region(CampaignWorld world, string suffix) => world.RegionIndexOf(ContentId.Parse("core:region/" + suffix));
    private static int Entry(CampaignWorld world, int hero, ContentId beat)
        => Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(
            i => world.SagaLog[i].Hero == hero && world.SagaLog[i].Beat == world.BeatIndex(beat), -1);
    private static void Choose(CampaignWorld world, int player, int entry, int option)
        => world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = option } });
    private static void WaitDay(CampaignWorld world) => AdvanceTo(world, world.Day + 1);

    private static void AdvanceTo(CampaignWorld world, int day)
    {
        while (world.Day < day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.ToArray()));
        return restored;
    }
}
