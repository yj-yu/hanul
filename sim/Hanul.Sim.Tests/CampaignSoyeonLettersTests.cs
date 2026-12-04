using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignSoyeonLettersTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Archive = ContentId.Parse("core:region/taegyeong");
    private static readonly ContentId Border = ContentId.Parse("core:region/geonjeongju");
    private static readonly ContentId Cheongha = ContentId.Parse("core:region/cheonghahyeon");
    private static readonly ContentId Baeksu = ContentId.Parse("core:region/baeksugwan");
    private static readonly ContentId Dolgol = ContentId.Parse("core:region/dolgol");
    private static readonly ContentId Baramjae = ContentId.Parse("core:region/baramjae");
    private static readonly ContentId Letter = ContentId.Parse("core:quest/story_soyeon_letters");
    private static readonly ContentId Evidence = ContentId.Parse("core:lore/zzz_soyeon_second_key");
    private static readonly ContentId Funeral = ContentId.Parse("core:saga/zz_two_bells_01_funeral");
    private static readonly ContentId JointTest = ContentId.Parse("core:saga/zz_two_bells_03_joint_test");
    private static readonly ContentId Restoration = ContentId.Parse("core:saga/zz_two_bells_04_restoration");

    [Theory]
    [InlineData(0, "03_read_aloud")]
    [InlineData(1, "03_leave_room")]
    public void AForeignCouriersDeliveryAndTheWitnesssAccountUnlockTheJointRestorationTrial(int answer, string ending)
    {
        CampaignSetup setup = Board();
        CampaignWorld world = CampaignWorld.Create(setup);
        int origin = world.RegionIndexOf(Border);
        int archive = world.RegionIndexOf(Archive);
        int cheongha = world.RegionIndexOf(Cheongha);
        Character courier = Claim(world, origin);
        Character bystander = Claim(world, archive, courier.Id);
        int id = courier.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        Throughout(world, 200);
        Mission delivery = Assert.Single(world.Missions, mission => mission.Quest == Letter);
        Assert.NotEqual(world.Regions[archive].Owner, delivery.Faction);
        Assert.Equal(archive, delivery.Region);
        Assert.Equal(MissionState.Open, delivery.State);
        Assert.Equal("here", world.TakeObstacle(bystander, delivery));
        int proof = world.LoreIndex(Evidence);
        Assert.False(world.KnowsLore(proof, -1, id));
        Assert.Equal(-1, Entry(world, bystander.Id, Beat("01_delivery")));

        world.Advance([new TakeMissionCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id, MissionId = delivery.Id }]);
        Assert.Equal(MissionState.Taken, delivery.State);
        Throughout(world, world.Day);
        Assert.Equal(MissionState.Taken, delivery.State);
        Assert.Equal(-1, Entry(world, id, Beat("01_delivery")));
        world = Reload(world, setup);
        courier = world.CharacterById(id)!;
        CampaignTestTravel.RideTo(world, courier, archive);
        Throughout(world, world.Day);
        Assert.Equal(MissionState.Done, Assert.Single(world.Missions, mission => mission.Quest == Letter).State);
        int receipt = Entry(world, id, Beat("01_delivery"));
        Assert.True(receipt >= 0);
        Assert.Equal(-1, Entry(world, bystander.Id, Beat("01_delivery")));
        Assert.False(world.KnowsLore(proof, -1, id));

        SagaVisit visit = Assert.Single(world.PromisedSagaVisits(id), lead => lead.SourceEntry == receipt);
        Assert.Equal(archive, visit.FromRegion);
        Assert.Equal(cheongha, visit.Region);
        Throughout(world, visit.EarliestDay - 1);
        CampaignTestTravel.RideTo(world, courier, cheongha);
        Throughout(world, world.Day);
        ContentId hearing = Beat("02_lifters");
        int decision = Entry(world, id, hearing);
        Assert.True(decision >= 0);
        courier.Silver = 27;
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = decision, Option = 0 }]);
        Assert.True(world.SagaWaits(decision));
        courier.Silver = 40;
        Choose(world, player, decision, answer);
        Assert.Equal(answer == 0 ? 12 : 40, courier.Silver);

        SagaVisit returnTrip = Assert.Single(world.PromisedSagaVisits(id), lead => lead.SourceEntry == decision);
        Assert.Equal(archive, returnTrip.Region);
        Assert.Equal(cheongha, returnTrip.FromRegion);
        Throughout(world, returnTrip.EarliestDay - 1);
        Assert.False(world.KnowsLore(proof, -1, id));
        CampaignTestTravel.RideTo(world, courier, archive);
        Throughout(world, world.Day);
        ContentId outcome = Beat(ending);
        Assert.True(Entry(world, id, outcome) >= 0);
        Assert.True(world.KnowsLore(proof, -1, id));
        Assert.Equal(-1, Entry(world, id, JointTest));
        Assert.False(world.KnowsLore(proof, -1, bystander.Id));

        AgeRecord age = WorldLegacy.Record(world, "soyeon-letters", CampaignSetup.DefaultScenario.Value, id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(outcome, Assert.Single(age.Decisions, item => item.Beat == hearing).EchoBeat);
        var annals = new WorldLegacy(new[] { age });
        CampaignWorld successor = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes())));
        AgeSite memorial = Assert.Single(successor.AgeSites, marker => marker.Kind == AgeSiteKind.Memorial && marker.Outcome == outcome);
        Assert.Equal(archive, successor.Sites[memorial.Site].Region);

        courier.Silver = 300;
        CampaignTestTravel.RideTo(world, courier, world.RegionIndexOf(Baeksu));
        Throughout(world, world.Day + 1);
        int funeral = Entry(world, id, Funeral);
        Assert.True(funeral >= 0);
        Choose(world, player, funeral, answer);
        if (answer == 1)
        {
            CampaignTestTravel.RideTo(world, courier, world.RegionIndexOf(Dolgol));
            CampaignTestTravel.RideTo(world, courier, world.RegionIndexOf(Baramjae));
        }

        Throughout(world, world.SagaLog[funeral].Day + 36);
        if (answer == 1)
        {
            CampaignTestTravel.RideTo(world, courier, world.RegionIndexOf(Dolgol));
            CampaignTestTravel.RideTo(world, courier, world.RegionIndexOf(Baeksu));
        }

        CampaignTestTravel.RideTo(world, courier, archive);
        Throughout(world, world.Day);
        Assert.True(Entry(world, id, JointTest) >= 0);
        int plans = Entry(world, id, Restoration);
        Assert.True(plans >= 0);
        SagaEntry restoration = world.SagaLog[plans];
        SagaOption trial = world.SagaBeats[restoration.Beat].Options[2];
        Assert.Null(world.SagaChoiceObstacle(restoration, trial));
        Choose(world, player, plans, 2);
    }

    [Fact]
    public void OnAMapWithoutTheNamedArchiveTheCourierIsNotSentToTheWrongCourt()
    {
        CampaignWorld world = CampaignWorld.Create(Board(includeArchive: false));
        Throughout(world, 200);
        Assert.True(world.WorldBeatHappened(world.BeatIndex(ContentId.Parse("core:saga/w08_soyeon_record"))));
        Assert.DoesNotContain(world.Missions, mission => mission.Quest == Letter);
    }

    private static CampaignSetup Board(bool includeArchive = true)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 366);
        FactionSetup hanmoe = board.Factions.Single(faction => faction.Culture == ContentId.Parse("core:culture/hanmoe") && !faction.Minor);
        FactionSetup cheonwon = board.Factions.Single(faction => faction.Culture == ContentId.Parse("core:culture/cheonwon") && !faction.Minor);
        ContentId[] places = includeArchive ? [Border, Archive, Cheongha, Baeksu, Dolgol, Baramjae] : [Border, Cheongha];
        return new CampaignSetup(content, board.Seed, [hanmoe with { Seat = Border, Holds = [Border, Baeksu, Baramjae] },
                cheonwon with { Seat = includeArchive ? Archive : Cheongha, Holds = [Archive, Cheongha, Dolgol] }],
            [], board.Regions.Where(region => places.Contains(region.Id)).ToArray(), calendar: board.Calendar, drifters: 5) { Wars = "none" };
    }

    private static Character Claim(CampaignWorld world, int region, int except = -1)
    {
        Character hero = world.People.First(person => person.Id != except && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = region;
        hero.Silver = 300;
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id }]);
        return hero;
    }

    private static CampaignWorld Reload(CampaignWorld old, CampaignSetup setup)
    {
        var writer = new SimWriter();
        old.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(writer.WrittenMemory));
        return copy;
    }

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zzz_zzz_zzz_zzz_soyeon_letters_" + suffix);

    private static int Entry(CampaignWorld world, int hero, ContentId id)
    {
        int beat = world.BeatIndex(id);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Hero == hero && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Choose(CampaignWorld world, int player, int entry, int answer)
    {
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = answer }]);
        Assert.Equal(answer, world.SagaChosen(entry));
    }

    private static void Throughout(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
