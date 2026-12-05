using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignGaramOathTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Dyke = ContentId.Parse("core:region/sarolevee");
    private static readonly ContentId StarWheel = ContentId.Parse("core:faith/star_wheel");

    [Theory]
    [InlineData(0, 9, "02_court_book")]
    [InlineData(1, 11, "02_ferry_book")]
    public void AChangedRoyalFaithRaisesTheOathWithoutChangingTheDykesReligion(int answer, int delay, string ending)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 63);
        ContentId garam = ContentId.Parse("core:culture/garam_thrones");
        FactionSetup court = board.Factions.First(faction => faction.Culture == garam && !faction.Minor);
        ContentId seat = board.Regions.Single(region => region.Culture == garam && region.Capital).Id;
        var setup = new CampaignSetup(content, board.Seed, [court with { Holds = [seat, Dyke] }], [],
            board.Regions.Where(region => region.Id == seat || region.Id == Dyke).ToArray(),
            calendar: board.Calendar) { Wars = "none" };
        CampaignWorld world = CampaignWorld.Create(setup);
        int dyke = world.RegionIndexOf(Dyke);
        int oldFaith = world.FaithIndexOf(ContentId.Parse("core:faith/river_wheel"));
        int newFaith = world.FaithIndexOf(StarWheel);
        int toll = world.TaxIndexOf(ContentId.Parse("core:tax/toll"));
        Character ruler = Assert.IsType<Character>(world.RulerOf(0));
        Assert.Equal(oldFaith, world.FaithOfFaction(0));
        Assert.Equal(oldFaith, world.FaithOfRegion(dyke));

        Through(world, 5);
        Assert.Equal(-1, Entry(world, "01_oath"));
        world.AddPiety(ruler, -world.PietyOf(ruler));
        AdoptStarWheel(world);
        Assert.Equal(oldFaith, world.FaithOfFaction(0));
        Through(world, 6);
        Assert.Equal(-1, Entry(world, "01_oath"));

        world.AddPiety(ruler, 200);
        int priorPiety = world.PietyOf(ruler);
        int cost = world.ConversionCostOf(ruler, newFaith);
        AdoptStarWheel(world);
        Assert.Equal(newFaith, world.FaithOfFaction(0));
        Assert.Equal(priorPiety - cost, world.PietyOf(ruler));
        Through(world, world.Day);
        int choice = Entry(world, "01_oath");
        Assert.True(choice >= 0);
        SagaEntry hearing = world.SagaLog[choice];
        Assert.Equal(dyke, hearing.Region);
        Assert.Equal(oldFaith, world.FaithOfRegion(dyke));

        world.CityAt(dyke)!.TaxLevels[toll] = 2;
        world.Factions[0].Silver = 33;
        Assert.Equal("silver", world.SagaChoiceObstacle(hearing, world.SagaBeats[hearing.Beat].Options[0]));
        Assert.Null(world.SagaChoiceObstacle(hearing, world.SagaBeats[hearing.Beat].Options[1]));
        world.Factions[0].Silver = 100;
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Entry = choice, Option = answer }]);
        Assert.Equal(answer, world.SagaChosen(choice));
        Assert.Equal(answer == 0 ? 66 : 100, world.Factions[0].Silver);
        Assert.Equal(answer == 0 ? 0 : 2, world.CityAt(dyke)!.TaxLevels[toll]);

        int due = hearing.Day + delay;
        Through(world, due - 1);
        Assert.Equal(-1, Entry(world, ending));
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        loaded.Load(new SimReader(writer.WrittenMemory));
        Through(loaded, due);
        Assert.True(Entry(loaded, ending) >= 0);
        Assert.Equal(-1, Entry(loaded, answer == 0 ? "02_ferry_book" : "02_court_book"));
        Assert.Equal(answer == 0 ? 0 : 2, loaded.CityAt(dyke)!.TaxLevels[toll]);
        Assert.Equal(oldFaith, loaded.FaithOfRegion(dyke));
        Assert.Equal(newFaith, loaded.FaithOfFaction(0));
    }

    private static void AdoptStarWheel(CampaignWorld world) =>
        world.Advance([new AdoptFaithCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Faith = StarWheel }]);

    private static int Entry(CampaignWorld world, string suffix)
    {
        int beat = world.BeatIndex(ContentId.Parse("core:saga/zzz_zzz_zzz_zzzzzzz_garam_oath_" + suffix));
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Court == 0 && world.SagaLog[index].Hero == -1 && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Through(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
