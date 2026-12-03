
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignBaeksuWitnessTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Oath = ContentId.Parse("core:book/oath_by_the_threshold");
    private static readonly ContentId Ledger = ContentId.Parse("core:book/night_sluice_roll");
    private static readonly ContentId Testimony = ContentId.Parse("core:lore/black_moon_returned_worker");
    private static readonly ContentId Hearing = ContentId.Parse("core:saga/zz_baeksu_witness_01_register");
    private static readonly ContentId Named = ContentId.Parse("core:saga/zz_baeksu_witness_02_named");
    private static readonly ContentId Held = ContentId.Parse("core:saga/zz_baeksu_witness_02_held");

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void BothAccountsOpenTheHearingAndItsAnswerSurvivesIntoTheAftermath(int option, bool ledgerFirst)
    {
        var setup = CampaignSetup.BorderWar(Content.Value, 711, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.Region >= 0 && person.IsAdultAt(world.Day, world.DaysPerYear));
        int heroId = hero.Id;
        int player = CampaignWorld.HeroPlayerId(heroId);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = heroId } });
        int pass = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        int neighbour = world.RegionIndexOf(ContentId.Parse("core:region/dolgol"));
        hero.Region = pass;
        int testimony = world.LoreIndex(Testimony);
        world.GainBook(hero, world.BookIndex(ledgerFirst ? Ledger : Oath), BookWay.Read, pass);

        AdvanceToDay(world, 15);
        Assert.Equal(-1, Entry(world, heroId, Hearing));
        Assert.False(world.KnowsLore(testimony, -1, heroId));

        hero.Region = neighbour;
        world.GainBook(hero, world.BookIndex(ledgerFirst ? Oath : Ledger), BookWay.Read, neighbour);
        AdvanceToDay(world, 16);
        Assert.Equal(-1, Entry(world, heroId, Hearing));
        Assert.Null(world.TravelObstacle(hero, pass));
        world.Advance(new SimCommand[] { new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Region = pass } });
        int travelDeadline = world.Day + 9;
        while (Entry(world, heroId, Hearing) < 0 && world.Day < travelDeadline)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        int hearing = Entry(world, heroId, Hearing);
        Assert.True(hearing >= 0);
        Assert.Equal(pass, world.SagaLog[hearing].Region);
        Assert.True(world.KnowsLore(testimony, -1, heroId));
        int day = world.SagaLog[hearing].Day;
        world = Reload(world, setup);
        Assert.True(world.SagaWaits(hearing));
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Entry = hearing, Option = option } });
        Assert.Equal(option, world.SagaChosen(hearing));
        world = Reload(world, setup);
        Assert.Equal(option, world.SagaChosen(hearing));

        const string scenario = "core:scenario/border_war";
        var names = new PlainLegacyNames(Content.Value);
        AgeRecord beforeReunion = WorldLegacy.Record(world, "before-baeksu", scenario, heroId, AgeEnding.LaidDown, names);
        Assert.Null(Assert.Single(beforeReunion.Decisions, decision => decision.Beat == Hearing).Echo);
        byte[] oldBytes = new WorldLegacy(new[] { beforeReunion }).ToBytes();
        Assert.Equal(3, BitConverter.ToInt32(oldBytes, sizeof(uint)));
        Assert.Equal(oldBytes, WorldLegacy.FromBytes(oldBytes).ToBytes());

        AdvanceToDay(world, day + 29);
        Assert.Equal(-1, Entry(world, heroId, Named));
        Assert.Equal(-1, Entry(world, heroId, Held));
        AdvanceToDay(world, day + 32);
        Assert.True(Entry(world, heroId, option == 0 ? Named : Held) >= 0);
        Assert.Equal(-1, Entry(world, heroId, option == 0 ? Held : Named));

        AgeRecord age = WorldLegacy.Record(world, "baeksu", scenario, heroId, AgeEnding.LaidDown, names);
        AgeDecision recorded = Assert.Single(age.Decisions, decision => decision.Beat == Hearing);
        Assert.Equal(world.SagaBeats[world.BeatIndex(Hearing)].Options[option].Names, recorded.Choice);
        int aftermath = world.BeatIndex(option == 0 ? Named : Held);
        Assert.Equal(world.SagaBeats[aftermath].AnnalsEcho!.Text, recorded.Echo);

        WorldLegacy history = WorldLegacy.FromBytes(oldBytes);
        history.Add(age);
        byte[] revisedBytes = history.ToBytes();
        Assert.Equal(4, BitConverter.ToInt32(revisedBytes, sizeof(uint)));
        WorldLegacy carried = WorldLegacy.FromBytes(revisedBytes);
        Assert.Null(Assert.Single(carried.Ages[0].Decisions, decision => decision.Beat == Hearing).Echo);
        Assert.Equal(recorded, Assert.Single(carried.Ages[1].Decisions, decision => decision.Beat == Hearing));
        Assert.Equal(revisedBytes, carried.ToBytes());

        CampaignWorld next = CampaignWorld.Create(setup.WithLegacy(carried));
        AgeSite marker = Assert.Single(next.AgeSites, site => site.Kind == AgeSiteKind.Inscription && next.Sites[site.Site].Region == pass);
        AgeRecord inscribed = next.AgeOf(marker.Age)!;
        Assert.Equal(recorded.Region, inscribed.Decisions[marker.Entry].Region);
        Assert.Contains(recorded, inscribed.Decisions);
        Site stone = next.Sites[marker.Site];
        Assert.Equal(CampaignWorld.AgeInscriptionKind, next.KindOf(stone).Id);
        Assert.Equal(0, next.RoomsOf(stone));

        Character traveller = next.People.First(person => person.Id == heroId);
        traveller.Region = neighbour;
        next.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = next.Tick, PlayerId = player, Sequence = 0, CharacterId = heroId } });
        Explorer explorer = next.ExplorerOf(heroId)!;
        Assert.Equal(SiteKnowledge.Unknown, explorer.Sites[stone.Id]);
        next.Advance(new SimCommand[] { new TravelCommand { Tick = next.Tick, PlayerId = player, Sequence = 1, Region = pass } });
        while (traveller.TravelTo >= 0 && next.Day < 9)
        {
            next.Advance(Array.Empty<SimCommand>());
        }

        Assert.Equal(SiteKnowledge.Found, explorer.Sites[stone.Id]);
        next.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = next.Tick, PlayerId = player, Sequence = 2, Site = stone.Id, Press = true } });
        Assert.Equal(SiteKnowledge.Visited, explorer.Sites[stone.Id]);
        Assert.Equal(-1, explorer.DelveSite);
        Assert.Empty(next.BooksOf(heroId));

        CampaignWorld resumed = Reload(next, setup);
        Assert.Equal(next.AgeSites, resumed.AgeSites);
        Assert.Equal(SiteKnowledge.Visited, resumed.ExplorerOf(heroId)!.Sites[stone.Id]);
        Assert.Contains(recorded, resumed.AgeOf(marker.Age)!.Decisions);
        CampaignWorld oldWorld = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(oldBytes)));
        AgeSite oldMarker = Assert.Single(oldWorld.AgeSites, site => site.Kind == AgeSiteKind.Inscription && oldWorld.Sites[site.Site].Region == pass);
        Assert.Equal(CampaignWorld.AgeRuinKind, oldWorld.KindOf(oldWorld.Sites[oldMarker.Site]).Id);
    }

    private static int Entry(CampaignWorld world, int hero, ContentId id)
    {
        int beat = world.BeatIndex(id);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Beat == beat && world.SagaLog[index].Hero == hero, -1);
    }

    private static void AdvanceToDay(CampaignWorld world, int day)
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
        restored.Load(new SimReader(writer.WrittenMemory));
        return restored;
    }
}
