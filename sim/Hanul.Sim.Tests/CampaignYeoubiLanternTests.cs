using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignYeoubiLanternTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Foxmarket = ContentId.Parse("core:region/foxmarket");
    private static readonly ContentId Silklane = ContentId.Parse("core:region/silklane");
    private static readonly ContentId Performance = ContentId.Parse("core:activity/zzz_yeoubi_hang_the_screen");

    [Theory]
    [InlineData(0, "03_the_song", "04_a_new_song")]
    [InlineData(1, "03_the_chair", "04_the_apprentice")]
    public void TheLanternRehearsalAndItsChoiceLeaveAPlaceThatCanBeVisitedInTheNextAge(
        int answer, string ending, string laterScene)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 277);
        ContentId yeoubi = ContentId.Parse("core:culture/yeoubi_markets");
        FactionSetup market = board.Factions.First(faction => faction.Culture == yeoubi && !faction.Minor);
        var setup = new CampaignSetup(content, board.Seed,
            [market with { Seat = Foxmarket, Holds = [Foxmarket, Silklane] }], [],
            board.Regions.Where(region => region.Id == Foxmarket || region.Id == Silklane).ToArray(),
            calendar: board.Calendar, drifters: 4) { Wars = "none" };
        CampaignWorld world = CampaignWorld.Create(setup);
        int home = world.RegionIndexOf(Foxmarket);
        int stage = world.RegionIndexOf(Silklane);
        Character hero = Claim(world, home);
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        ActivityDef rehearsal = world.ActivityList.Single(activity => activity.Id == Performance);
        ContentId decision = Beat("02_the_screen");
        Assert.Equal("storyActivity", world.ActivityObstacle(hero, rehearsal));
        Through(world, 11);
        int invitation = Entry(world, id, Beat("01_the_invitation"));
        Assert.True(invitation >= 0);
        SagaVisit rehearsalVisit = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == invitation);
        Assert.Equal(stage, rehearsalVisit.Region);
        Assert.Equal(Performance, rehearsalVisit.Activity);
        Assert.False(world.CanPerformSagaActivity(id, rehearsalVisit));

        CampaignTestTravel.RideTo(world, hero, stage);
        Through(world, world.Day);
        Assert.True(world.CanPerformSagaActivity(id, rehearsalVisit));
        Assert.Equal(-1, Entry(world, id, decision));
        hero.Raise(Ability.Charm, 100);
        world.Advance([new DoActivityCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Activity = Performance }]);
        Through(world, world.Day + 1);
        int question = Entry(world, id, decision);
        Assert.True(question >= 0);
        Assert.Equal("storyActivity", world.ActivityObstacle(hero, rehearsal));

        hero.Silver = 17;
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = 0 }]);
        Assert.True(world.SagaWaits(question));
        hero.Silver = 30;
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = answer }]);
        Assert.Equal(answer, world.SagaChosen(question));
        Assert.Equal(answer == 0 ? 12 : 30, hero.Silver);

        var writer = new SimWriter();
        world.Save(writer);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(writer.WrittenMemory));
        hero = world.CharacterById(id)!;
        SagaVisit followup = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == question);
        int destination = answer == 0 ? home : stage;
        Assert.Equal(destination, followup.Region);
        ContentId outcome = Beat(ending);
        Assert.Equal(18, followup.EarliestDay - world.SagaLog[question].Day);
        Through(world, followup.EarliestDay - 1);
        Assert.Equal(-1, Entry(world, id, outcome));
        if (answer == 0)
        {
            Assert.Equal(stage, followup.FromRegion);
            CampaignTestTravel.RideTo(world, hero, home);
        }

        Through(world, world.Day);
        Assert.True(Entry(world, id, outcome) >= 0);
        Assert.Equal(-1, Entry(world, id, Beat(answer == 0 ? "03_the_chair" : "03_the_song")));
        AgeRecord age = WorldLegacy.Record(world, "empty-chair", CampaignSetup.DefaultScenario.Value, id,
            AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(outcome, Assert.Single(age.Decisions, item => item.Beat == decision).EchoBeat);
        var annals = new WorldLegacy(new[] { age });
        CampaignWorld successor = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes())));
        AgeSite memorial = Assert.Single(successor.AgeSites, item => item.Kind == AgeSiteKind.Memorial && item.Outcome == outcome);
        Assert.Equal(destination, successor.Sites[memorial.Site].Region);

        Character reader = Claim(successor, destination);
        Through(successor, successor.Day + 1);
        Assert.Equal(-1, Entry(successor, reader.Id, Beat(laterScene)));
        successor.Advance([new ExploreSiteCommand
        {
            Tick = successor.Tick, PlayerId = CampaignWorld.HeroPlayerId(reader.Id), Sequence = 0,
            Site = memorial.Site, Press = true,
        }]);
        Through(successor, successor.Day + 2);
        Assert.True(Entry(successor, reader.Id, Beat(laterScene)) >= 0);
    }

    private static Character Claim(CampaignWorld world, int region)
    {
        Character hero = world.People.First(person => person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = region;
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
        }]);
        return hero;
    }

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zzz_zzz_zzz_yeoubi_chair_" + suffix);

    private static int Entry(CampaignWorld world, int hero, ContentId id)
    {
        int beat = world.BeatIndex(id);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Hero == hero && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Through(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
