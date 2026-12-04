using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignInheritedCoastalRollTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Capital = ContentId.Parse("core:region/taegyeong");
    private static readonly ContentId Decision = Beat("04_roll");

    [Theory]
    [InlineData("central_3", "shared_4", "bluepoint", "baramjae", "03_inland", 0, "baramjae", false)]
    [InlineData("central_4", "shared_3", "corallagoon", "baramjae", "03_inland", 1, "corallagoon", true)]
    [InlineData("shared_3", "central_3", "baramjae", "corallagoon", "03_coast", 2, "taegyeong", false)]
    [InlineData("shared_4", "central_4", "baramjae", "corallagoon", "03_coast", 0, "baramjae", false)]
    public void TheNewestWitnessedWaterRecordSetsTheJourneyAndLocalTreasuryDecision(string inherited, string earlier,
        string first, string second, string crosscheck, int choice, string final, bool textOnly)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, Scenario, 932);
        AgeDecision newest = Inscription(inherited);
        AgeDecision older = Inscription(earlier);
        AgeDecision unwitnessed = older with { Echo = null, EchoBeat = null };
        if (textOnly)
        {
            newest = newest with { EchoBeat = null };
            older = older with { EchoBeat = null };
        }

        var legacy = new WorldLegacy(new[] { Age(1, older), Age(2, newest), Age(3, unwitnessed) });
        byte[] history = legacy.ToBytes();
        Assert.Equal(textOnly ? 4 : 5, BitConverter.ToInt32(history, sizeof(uint)));
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(history)));
        int capital = world.RegionIndexOf(Capital);
        int host = world.Regions[capital].Owner;
        int visitor = Enumerable.Range(0, world.Factions.Count).First(faction => faction != host);
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        hero.Region = world.LinksOf(capital).First(region => !world.IsSea(region));
        hero.Silver = 500;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        hero.Faction = visitor;
        hero.Post = CharacterPost.Courtier;
        RideTo(world, hero, capital);
        AgeSite site = Assert.Single(world.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription && world.Sites[mark.Site].Region == capital);
        Assert.Equal(new[] { unwitnessed, newest, older }, world.InscribedDecisions(site).Select(record => record.Decision));
        ContentId beginning = Beat("01_" + inherited);
        WaitDay(world);
        Assert.Equal(-1, Entry(world, id, beginning));
        world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Site = site.Site, Press = true } });
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        WaitDay(world);
        Assert.True(Entry(world, id, beginning) >= 0);
        Assert.Equal(-1, Entry(world, id, Beat("01_" + earlier)));
        Assert.Equal(-1, Entry(world, id, Decision));

        RideTo(world, hero, Region(world, first));
        WaitDay(world);
        Assert.True(Entry(world, id, Beat("02_" + inherited)) >= 0);
        Assert.Equal(-1, Entry(world, id, Beat(crosscheck)));
        if (choice == 1)
        {
            CampaignWorld skipping = Reload(world, setup);
            RideTo(skipping, skipping.CharacterById(id)!, capital);
            WaitDay(skipping);
            Assert.Equal(-1, Entry(skipping, id, Decision));
        }

        RideTo(world, hero, Region(world, second));
        WaitDay(world);
        Assert.True(Entry(world, id, Beat(crosscheck)) >= 0);
        RideTo(world, hero, capital);
        WaitDay(world);
        int hearing = Entry(world, id, Decision);
        Assert.True(hearing >= 0);
        SagaEntry entry = world.SagaLog[hearing];
        Assert.Equal(host, entry.Court);
        Assert.Equal(visitor, world.ServiceOf(hero));
        world = Reload(world, setup);
        world.Factions[host].Silver = 100;
        world.Factions[visitor].Silver = 200;
        world.RealmOf(capital).Order = 50;
        SagaOption funded = world.SagaBeats[entry.Beat].Options[0];
        if (choice == 1)
        {
            CampaignWorld changed = Reload(world, setup);
            changed.ForceCapture(capital, visitor);
            Assert.Equal("held", changed.SagaChoiceObstacle(entry, funded));
            changed.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = changed.Tick, PlayerId = player, Sequence = 0, Entry = hearing, Option = 0 } });
            Assert.True(changed.SagaWaits(hearing));
            Assert.Equal(100, changed.Factions[host].Silver);
            changed.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = changed.Tick, PlayerId = player, Sequence = 0, Entry = hearing, Option = 2 } });
            Assert.Equal(2, changed.SagaChosen(hearing));
        }

        int personal = world.CharacterById(id)!.Silver;
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = hearing, Option = choice } });
        Assert.Equal(choice, world.SagaChosen(hearing));
        Assert.Equal(100 - (choice == 0 ? 54 : choice == 1 ? 21 : 0), world.Factions[host].Silver);
        Assert.Equal(200, world.Factions[visitor].Silver);
        Assert.Equal(personal, world.CharacterById(id)!.Silver);
        Assert.Equal(50 + (choice == 0 ? 9 : choice == 1 ? 4 : 0), world.RealmOf(capital).Order);

        RideTo(world, world.CharacterById(id)!, Region(world, final));
        int day = entry.Day;
        AdvanceTo(world, day + 19);
        ContentId aftermath = Beat("05_" + choice);
        Assert.Equal(-1, Entry(world, id, aftermath));
        world = Reload(world, setup);
        AdvanceTo(world, day + 22);
        Assert.True(Entry(world, id, aftermath) >= 0);
        for (int option = 0; option < 3; option++)
        {
            if (option != choice)
            {
                Assert.Equal(-1, Entry(world, id, Beat("05_" + option)));
            }
        }

        AgeRecord next = WorldLegacy.Record(world, "coastal-roll", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(aftermath, Assert.Single(next.Decisions, item => item.Beat == Decision).EchoBeat);
    }

    private static AgeDecision Inscription(string route)
    {
        string design = route.Split('_')[0];
        int option = route.EndsWith("_3", StringComparison.Ordinal) ? 3 : 4;
        ContentId id = ContentId.Parse("core:saga/zz_two_bells_11_" + design + "_commission");
        ContentId ending = ContentId.Parse("core:saga/zz_two_bells_12_" + route);
        Assert.True(Content.Value.TryGetSagaBeat(id, out SagaBeatDef? source));
        Assert.True(Content.Value.TryGetSagaBeat(ending, out SagaBeatDef? result));
        return new AgeDecision(id, Capital, source!.Names, source.Options[option].Names, result!.AnnalsEcho!.Text, ending);
    }

    private static AgeRecord Age(int number, AgeDecision decision) => new(number, $"water-roll-{number}", Scenario.Value, 80,
        AgeEnding.LaidDown, new LocalizedText { Ko = "", En = "" }, Array.Empty<AgeRealm>(), Array.Empty<AgePerson>(),
        Array.Empty<AgeRelic>(), Array.Empty<AgeField>()) { Decisions = new[] { decision } };

    private static int Entry(CampaignWorld world, int hero, ContentId id)
        => Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i => world.SagaLog[i].Hero == hero
            && world.SagaLog[i].Beat == world.BeatIndex(id), -1);
    private static ContentId Beat(string id) => ContentId.Parse("core:saga/zz_haein_inherited_" + id);
    private static int Region(CampaignWorld world, string id) => world.RegionIndexOf(ContentId.Parse("core:region/" + id));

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
