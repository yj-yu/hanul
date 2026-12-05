using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignImperialRegencyTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Taegyeong = ContentId.Parse("core:region/taegyeong");
    private static readonly ContentId Bukgwan = ContentId.Parse("core:region/bukgwan");
    private static readonly ContentId Hearing = ContentId.Parse("core:saga/rg1_first_command");

    [Fact]
    public void TheMainScenarioOpensWithTheNamedEmperorAndRegentOnlyInTheirYear()
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, CampaignSetup.DefaultScenario, 23);
        CampaignWorld world = CampaignWorld.Create(setup);
        int imperialCourt = Enumerable.Range(0, world.Factions.Count).Single(index =>
            !world.Factions[index].Minor && world.Factions[index].Culture == Cheonwon);
        Regency regency = Assert.IsType<Regency>(world.RegencyOf(imperialCourt));
        Assert.Equal(RegencyRule.Council, regency.Rule);
        Character heir = Assert.IsType<Character>(world.CharacterById(regency.Heir));
        Character regent = Assert.IsType<Character>(world.RulerOf(imperialCourt));
        Assert.Equal(("기", "윤", 9), (heir.FamilyName, heir.GivenName, heir.AgeAt(world.Day, world.DaysPerYear)));
        Assert.Equal(("단", "모", 52), (regent.FamilyName, regent.GivenName, regent.AgeAt(world.Day, world.DaysPerYear)));
        Assert.Equal(regency.Regent, regent.Id);
        Assert.True(world.IsRulingHouse(world.HouseOf(heir)!));
        Assert.False(world.IsRulingHouse(world.HouseOf(regent)!));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(regency, restored.RegencyOf(imperialCourt));
        Assert.Equal(regent.Name, restored.RulerOf(imperialCourt)!.Name);

        CampaignSetup laterSetup = setup.WithSaga(ContentId.Parse("core:era/strife_40"), [], []);
        CampaignWorld later = CampaignWorld.Create(laterSetup);
        Assert.Null(later.RegencyOf(imperialCourt));
        writer = new SimWriter();
        later.Save(writer);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Null(restored.RegencyOf(imperialCourt));
        Assert.Equal(later.RulerOf(imperialCourt)!.Name, restored.RulerOf(imperialCourt)!.Name);
    }

    [Theory]
    [InlineData(0, "rg2_secret_edict", 1, "03_worn_receipt")]
    [InlineData(1, "zzz_zzz_zzz_cheonwon_01_two_trip_slips", 0, "03_paid_door")]
    [InlineData(1, "zzz_zzz_zzz_cheonwon_01_two_trip_slips", 2, "03_second_reading")]
    public void TheEmperorRemembersTheSameTollAfterComingOfAge(int answer, string ending, int adultAnswer, string adultEnding)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 33);
        FactionSetup court = board.Factions.Single(faction => faction.Culture == Cheonwon && !faction.Minor);
        var setup = new CampaignSetup(content, board.Seed, [court], [],
            board.Regions.Where(region => region.Id == Taegyeong || region.Id == Bukgwan).ToArray(), calendar: board.Calendar, drifters: 0)
            { Wars = "none", OpeningRegency = board.OpeningRegency };
        CampaignWorld world = CampaignWorld.Create(setup);
        int region = world.RegionIndexOf(Bukgwan);
        int toll = world.TaxIndexOf(ContentId.Parse("core:tax/toll"));
        Assert.Equal(2, world.CityAt(region)!.TaxLevels[toll]);
        Through(world, 40);
        int entry = Entry(world, Hearing);
        Assert.True(entry >= 0);
        SagaOption remission = world.SagaBeats[world.SagaLog[entry].Beat].Options[0];

        world.Factions[0].Silver = 79;
        Assert.Equal("silver", world.SagaChoiceObstacle(world.SagaLog[entry], remission));
        Choose(world, entry, 0);
        Assert.Equal(-1, world.SagaChosen(entry));
        Assert.Equal(2, world.CityAt(region)!.TaxLevels[toll]);
        Assert.Equal(79, world.Factions[0].Silver);

        world.Factions[0].Silver = 100;
        world.Regions[region].Owner = -1;
        Assert.Equal("held", world.SagaChoiceObstacle(world.SagaLog[entry], remission));
        Choose(world, entry, 0);
        Assert.Equal(-1, world.SagaChosen(entry));
        Assert.Equal(100, world.Factions[0].Silver);
        world.Regions[region].Owner = 0;

        Choose(world, entry, answer);
        Assert.Equal(answer, world.SagaChosen(entry));
        Assert.Equal(answer == 0 ? 0 : 2, world.CityAt(region)!.TaxLevels[toll]);
        Assert.Equal(answer == 0 ? 20 : 100, world.Factions[0].Silver);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        loaded.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(world.CityAt(region)!.TaxLevels[toll], loaded.CityAt(region)!.TaxLevels[toll]);
        Assert.Equal(world.RegencyOf(0), loaded.RegencyOf(0));
        ContentId consequence = ContentId.Parse("core:saga/" + ending);
        int due = loaded.SagaLog[entry].Day + 18;
        Through(loaded, due - 1);
        Assert.Equal(-1, Entry(loaded, consequence));
        Through(loaded, due);
        Assert.True(Entry(loaded, consequence) >= 0);
        AgeRecord age = WorldLegacy.Record(loaded, "northgate-toll", CampaignSetup.DefaultScenario.Value, -1,
            AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(consequence, Assert.Single(age.Decisions, decision => decision.Beat == Hearing).EchoBeat);

        Regency regency = Assert.IsType<Regency>(loaded.RegencyOf(0));
        Character heir = loaded.CharacterById(regency.Heir)!;
        int birthday = heir.BirthDay + Character.AdultAge * loaded.DaysPerYear;
        ContentId adultOrder = ContentId.Parse("core:saga/zzz_zzz_zzz_cheonwon_02_adult_order");
        Through(loaded, birthday - 1);
        Assert.Equal(-1, Entry(loaded, adultOrder));
        Assert.Equal(heir.Id, loaded.RegencyOf(0)?.Heir);
        Through(loaded, birthday);
        Assert.Equal(heir.Id, loaded.Factions[0].Ruler);
        Assert.Null(loaded.RegencyOf(0));

        writer = new SimWriter();
        loaded.Save(writer);
        CampaignWorld adult = CampaignWorld.Create(setup);
        adult.Load(new SimReader(writer.WrittenMemory));
        Through(adult, birthday + 5);
        Assert.Equal(-1, Entry(adult, adultOrder));
        Through(adult, birthday + 6);
        int adultEntry = Entry(adult, adultOrder);
        Assert.True(adultEntry >= 0);
        Assert.Contains(answer == 0 ? "어머니의 첫 영수증" : "도장을 두 번 찍은", adult.SagaNarration(adultEntry).Ko);

        adult.Factions[0].Silver = 140;
        int priorToll = adult.CityAt(region)!.TaxLevels[toll];
        Choose(adult, adultEntry, adultAnswer);
        Assert.Equal(adultAnswer, adult.SagaChosen(adultEntry));
        Assert.Equal(adultAnswer == 2 ? priorToll : adultAnswer, adult.CityAt(region)!.TaxLevels[toll]);
        Assert.Equal(adultAnswer == 0 ? 40 : 140, adult.Factions[0].Silver);
        var witnessed = ContentId.Parse("core:saga/zzz_zzz_zzz_cheonwon_" + adultEnding);
        int later = adult.SagaLog[adultEntry].Day + 18;
        Through(adult, later - 1);
        Assert.Equal(-1, Entry(adult, witnessed));
        Through(adult, later);
        Assert.True(Entry(adult, witnessed) >= 0);
        AgeRecord grown = WorldLegacy.Record(adult, "northgate-renewed", CampaignSetup.DefaultScenario.Value, -1,
            AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(witnessed, Assert.Single(grown.Decisions, decision => decision.Beat == adultOrder).EchoBeat);
    }

    private static int Entry(CampaignWorld world, ContentId id)
    {
        int beat = world.BeatIndex(id);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Court == 0 && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Choose(CampaignWorld world, int entry, int option) =>
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Entry = entry, Option = option }]);

    private static void Through(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
