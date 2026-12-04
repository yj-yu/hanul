using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignDueokWagerTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Isle = ContentId.Parse("core:region/moltenisle");
    private static readonly ContentId Bay = ContentId.Parse("core:region/moltenbay");
    private static readonly ContentId Invitation = ContentId.Parse("core:saga/du1_wager");

    [Theory]
    [InlineData("01_won", 0)]
    [InlineData("01_lost", 1)]
    [InlineData("01_drinking_table", 0)]
    public void TheMarketBoutAndTheDrinkLeadToDifferentWitnessesButTheSameCrossing(string firstScene, int lamp)
    {
        ContentDatabase content = Content.Value;
        var board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 170);
        ContentId dueok = ContentId.Parse("core:culture/dueok_fireisles");
        FactionSetup islanders = board.Factions.First(faction => faction.Culture == dueok && !faction.Minor);
        var setup = new CampaignSetup(content, board.Seed, [islanders with { Holds = [Isle, Bay] }], [],
            board.Regions.Where(region => region.Id == Isle || region.Id == Bay).ToArray(),
            calendar: board.Calendar, drifters: 4) { Wars = "none" };
        CampaignWorld world = CampaignWorld.Create(setup);
        int isle = world.RegionIndexOf(Isle);
        int bay = world.RegionIndexOf(Bay);
        int tide = world.FaithIndexOf(ContentId.Parse("core:faith/tide_hymns"));
        Character hero = world.People.First(person => person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        hero.Region = isle;
        world.ForceFaith(hero, tide);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id }]);
        Through(world, 10);
        int invitation = Entry(world, id, Invitation);
        Assert.True(invitation >= 0);
        bool drink = firstScene == "01_drinking_table";
        hero.Silver = 30;
        Choose(world, player, invitation, drink ? 1 : 0);
        Assert.Equal(drink ? 25 : 30, hero.Silver);

        if (drink)
        {
            Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.Wrestling);
            Through(world, world.SagaLog[invitation].Day + 2);
            Assert.Null(world.WrestlingOf(id));
        }
        else
        {
            bool win = firstScene == "01_won";
            SagaVisit ring = Assert.Single(world.PromisedSagaVisits(id), visit => visit.Wrestling);
            Assert.Equal(isle, ring.Region);
            Assert.True(world.IsCockpitDay(isle, ring.EarliestDay));
            Assert.Equal(-1, Entry(world, id, Beat(firstScene)));
            Through(world, ring.EarliestDay - 1);
            Assert.True(world.CanWrestleSagaVisit(id, ring));
            Wrestle(world, hero, player, win);
            Assert.Equal(ring.EarliestDay, world.WrestlingOf(id)!.LastDay);
            Assert.Equal(win ? 1 : 0, world.WrestlingOf(id)!.Wins);
            Assert.Contains(world.Events, e => e.CharacterA == id
                && e.Kind == (win ? CampaignEventKind.WrestlingWon : CampaignEventKind.WrestlingLost));

            world = Reload(world, setup);
            hero = world.CharacterById(id)!;
            Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.Wrestling);
            int rematch = world.Day + 1;
            while (!world.IsCockpitDay(isle, rematch))
            {
                rematch++;
            }
            Through(world, rematch - 1);
            Wrestle(world, hero, player, !win);
            Assert.Equal(rematch, world.WrestlingOf(id)!.LastDay);
        }

        Assert.Single(new[] { "01_won", "01_lost", "01_drinking_table" }, branch => Entry(world, id, Beat(branch)) >= 0);
        Assert.True(Entry(world, id, Beat(firstScene)) >= 0);
        Through(world, world.Day);
        Assert.True(Entry(world, id, Beat("02_to_the_bay")) >= 0);
        SagaVisit crossing = Assert.Single(world.PromisedSagaVisits(id), visit => visit.Region == bay && visit.FromRegion == isle);
        Through(world, crossing.EarliestDay - 1);
        CampaignTestTravel.RideTo(world, hero, bay);
        Through(world, world.Day);
        int choice = Entry(world, id, Beat("03_two_lamps"));
        Assert.True(choice >= 0);
        hero.Silver = 17;
        SagaEntry entry = world.SagaLog[choice];
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(entry, world.SagaBeats[entry.Beat].Options[0]));
        Assert.Null(world.SagaChoiceObstacle(entry, world.SagaBeats[entry.Beat].Options[1]));
        hero.Silver = 30;
        Choose(world, player, choice, lamp);
        Assert.Equal(lamp == 0 ? 12 : 30, hero.Silver);

        int due = entry.Day + (lamp == 0 ? 8 : 6);
        ContentId ending = Beat(lamp == 0 ? "04_open_shrine" : "04_landing_lamp");
        Through(world, due - 1);
        Assert.Equal(-1, Entry(world, id, ending));
        Assert.DoesNotContain(bay, world.PilgrimageSitesOf(tide));
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Through(world, due);
        Assert.True(Entry(world, id, ending) >= 0);
        Assert.Equal(lamp == 0, world.PilgrimageSitesOf(tide).Contains(bay));
        hero.Silver = 100;
        world.Advance([new PilgrimageCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Site = Bay }]);
        Assert.Equal(lamp == 0, Entry(world, id, Beat("05_guest_hymn")) >= 0);

        AgeRecord record = WorldLegacy.Record(world, "dueok-wager", CampaignSetup.DefaultScenario.Value, id,
            AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(ending, Assert.Single(record.Decisions, item => item.Beat == Beat("03_two_lamps")).EchoBeat);
    }

    private static void Wrestle(CampaignWorld world, Character hero, int player, bool win)
    {
        Assert.Null(world.WrestleObstacle(hero));
        hero.Set(Ability.Valour, win ? 100 : 1);
        world.Advance([new WrestleCommand { Tick = world.Tick, PlayerId = player, Sequence = 0 }]);
    }

    private static CampaignWorld Reload(CampaignWorld original, CampaignSetup setup)
    {
        var writer = new SimWriter();
        original.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        return restored;
    }

    private static void Choose(CampaignWorld world, int player, int entry, int answer)
    {
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = answer }]);
        Assert.Equal(answer, world.SagaChosen(entry));
    }

    private static int Entry(CampaignWorld world, int hero, ContentId id)
    {
        int beat = world.BeatIndex(id);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Hero == hero && world.SagaLog[index].Beat == beat, -1);
    }

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zzz_zzz_zzz_zzzzzzz_dueok_first_bout_" + suffix);

    private static void Through(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
