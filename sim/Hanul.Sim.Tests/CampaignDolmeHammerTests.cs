using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignDolmeHammerTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Irondelve = ContentId.Parse("core:region/irondelve");
    private static readonly ContentId Dumhall = ContentId.Parse("core:region/dumhall");
    private static readonly ContentId Skabay = ContentId.Parse("core:region/skabay");
    private static readonly ContentId Forge = ContentId.Parse("core:landmark/deephold_forge");
    private const string Stamp = "dm1_stone";
    private const string Oath = "dm2_tenth_hammer";
    private const string Prefix = "zzz_zzz_oath_hammer_";

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    [InlineData(false, -1)]
    public void TheMarketPromiseLeadsToAWitnessedVerdictAndTheChosenMemorial(bool boughtTag, int verdict)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 642);
        ContentId[] places = [Irondelve, Dumhall, Skabay, ContentId.Parse("core:region/deeppeak")];
        ContentId dolme = ContentId.Parse("core:culture/dolme_deephold");
        ContentId frosthall = ContentId.Parse("core:culture/seorihol");
        FactionSetup holder = board.Factions.Single(f => f.Culture == dolme && !f.Minor);
        FactionSetup neighbor = board.Factions.Single(f => f.Culture == frosthall && !f.Minor);
        var setup = new CampaignSetup(content, board.Seed,
            [holder with { Seat = Dumhall, Holds = places.Where(place => place != Skabay).ToArray() },
                neighbor with { Seat = Skabay, Holds = [Skabay] }],
            [], board.Regions.Where(region => places.Contains(region.Id)).ToArray(), calendar: board.Calendar, drifters: 3)
            { Wars = "none" };
        CampaignWorld world = CampaignWorld.Create(setup);
        int start = world.RegionIndexOf(Irondelve);
        int market = world.RegionIndexOf(Skabay);
        int hall = world.RegionIndexOf(Dumhall);
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = start;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id }]);
        Through(world, 10);
        int stone = Entry(world, id, Stamp);
        Assert.True(stone >= 0);
        Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.Region == market);
        hero.Silver = 30;
        Answer(world, player, stone, boughtTag ? 1 : 0);
        Assert.Equal(boughtTag ? 20 : 30, hero.Silver);

        int invitation = stone;
        if (!boughtTag)
        {
            Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.Region == market);
            Through(world, 40);
            invitation = Entry(world, id, Oath);
            Assert.True(invitation >= 0);
            Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.Region == market);
            Answer(world, player, invitation, verdict < 0 ? 1 : 0);
        }

        if (verdict < 0)
        {
            Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.Region == market);
            CampaignTestTravel.RideTo(world, hero, market);
            Through(world, world.Day);
            Assert.Equal(-1, Entry(world, id, Prefix + "01_market"));
            return;
        }

        Assert.Contains(world.PromisedSagaVisits(id), visit => visit.SourceEntry == invitation && visit.Region == market);
        CampaignTestTravel.RideTo(world, hero, market);
        Through(world, world.Day);
        int witness = Entry(world, id, Prefix + "01_market");
        Assert.True(witness >= 0);
        Assert.Contains(world.PromisedSagaVisits(id), visit => visit.SourceEntry == witness && visit.Region == hall);

        CampaignTestTravel.RideTo(world, hero, hall);
        Through(world, world.Day);
        int guide = Entry(world, id, Prefix + "02_guide");
        Assert.True(guide >= 0);
        int site = Assert.Single(world.SitesIn(hall), key => world.LandmarkOf(world.Sites[key])?.Id == Forge);
        Assert.Equal(SiteKnowledge.Found, world.ExplorerOf(id)!.Sites[site]);
        Assert.Contains(world.PromisedSagaVisits(id), visit => visit.SourceEntry == guide && visit.Region == hall && visit.Site == site);
        Assert.Equal(-1, Entry(world, id, Prefix + "03_hearing"));

        int availableBy = world.Tick + 2 * CampaignWorld.TicksPerDay;
        while (world.Tick < availableBy && world.ExploreObstacle(hero, site) is not null)
        {
            if (world.EncounterOf(id) is { } encounter)
            {
                var replies = world.SceneOf(encounter).Options;
                int reply = Enumerable.Range(0, replies.Count).First(index => world.AnswerObstacle(hero, replies[index]) is null);
                world.Advance([new AnswerEncounterCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Option = reply }]);
                continue;
            }

            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.Null(world.ExploreObstacle(hero, site));
        world.Advance([new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Site = site, Press = true }]);
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(id)!.Sites[site]);
        Through(world, world.Day);
        int question = Entry(world, id, Prefix + "03_hearing");
        Assert.True(question >= 0);
        hero.Silver = 17;
        Answer(world, player, question, 0, expected: -1);
        Assert.Equal(17, hero.Silver);
        hero.Silver = 18;
        Answer(world, player, question, verdict);
        Assert.Equal(verdict == 0 ? 0 : 18, hero.Silver);

        var writer = new SimWriter();
        world.Save(writer);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(writer.WrittenMemory));
        hero = world.CharacterById(id)!;
        Assert.Equal(verdict, world.SagaChosen(question));
        int destination = verdict == 0 ? hall : market;
        string outcome = Prefix + (verdict == 0 ? "04_slate" : "04_hammer_home");
        SagaVisit reminder = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == question);
        Assert.Equal(destination, reminder.Region);
        Assert.Equal(world.SagaLog[question].Day + (verdict == 0 ? 12 : 8), reminder.EarliestDay);
        if (hero.Region != destination)
        {
            CampaignTestTravel.RideTo(world, hero, destination);
        }

        Through(world, reminder.EarliestDay - 1);
        Assert.Equal(-1, Entry(world, id, outcome));
        Through(world, reminder.EarliestDay);
        Assert.True(Entry(world, id, outcome) >= 0);
        Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.SourceEntry == question);

        var legacy = new WorldLegacy();
        Assert.Equal(AgeArchiveChange.Recorded, legacy.RecordConclusion(world, "dolme", CampaignSetup.DefaultScenario.Value,
            id, AgeEnding.LaidDown, new PlainLegacyNames(content)));
        Assert.Equal(Beat(outcome), Assert.Single(legacy.Ages[0].Decisions, record => record.Beat == Beat(Prefix + "03_hearing")).EchoBeat);
        CampaignWorld later = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes())));
        AgeSite memorial = Assert.Single(later.AgeSites, mark => mark.Kind == AgeSiteKind.Memorial && mark.Outcome == Beat(outcome));
        Assert.Equal(destination, later.Sites[memorial.Site].Region);
    }

    private static ContentId Beat(string name) => ContentId.Parse("core:saga/" + name);

    private static int Entry(CampaignWorld world, int hero, string name)
    {
        int beat = world.BeatIndex(Beat(name));
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Hero == hero && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Answer(CampaignWorld world, int player, int entry, int answer, int? expected = null)
    {
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = answer }]);
        Assert.Equal(expected ?? answer, world.SagaChosen(entry));
    }

    private static void Through(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
