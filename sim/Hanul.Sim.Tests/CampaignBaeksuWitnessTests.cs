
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

        AdvanceToDay(world, day + 29);
        Assert.Equal(-1, Entry(world, heroId, Named));
        Assert.Equal(-1, Entry(world, heroId, Held));
        AdvanceToDay(world, day + 32);
        Assert.True(Entry(world, heroId, option == 0 ? Named : Held) >= 0);
        Assert.Equal(-1, Entry(world, heroId, option == 0 ? Held : Named));

        AgeRecord age = WorldLegacy.Record(world, "baeksu", "core:scenario/border_war", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision recorded = Assert.Single(age.Decisions, decision => decision.Beat == Hearing);
        Assert.Equal(world.SagaBeats[world.BeatIndex(Hearing)].Options[option].Names, recorded.Choice);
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
