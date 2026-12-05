using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignFirstFlameTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Mirzavan = ContentId.Parse("core:region/mirzavan");
    private static readonly ContentId Ridbruck = ContentId.Parse("core:region/ridbruck");
    private static readonly ContentId Loengard = ContentId.Parse("core:region/loengard");
    private static readonly ContentId Invitation = ContentId.Parse("core:saga/hf1_nurdal");

    [Theory]
    [InlineData(0, false, "01_bread")]
    [InlineData(1, false, "01_bridge")]
    [InlineData(2, false, "01_copies")]
    [InlineData(2, true, "01_copies")]
    public void TheCouncilPaysTheActualOpponentAndKeepsTheRightAccount(int answer, bool peaceBeforeAnswer, string ending)
    {
        CampaignSetup setup = Setup("neighbours");
        CampaignWorld world = CampaignWorld.Create(setup);
        int home = world.RegionIndexOf(Mirzavan);
        int bridge = world.RegionIndexOf(Ridbruck);
        Assert.True(world.AtWar(0, 1));
        Assert.Equal(WartimeTradeClosure.HostileCourts, world.TradeWarClosureBetween(home, bridge));

        Through(world, 40);
        int entry = Entry(world, Invitation);
        Assert.True(entry >= 0);
        IReadOnlyList<SagaOption> choices = world.SagaBeats[world.SagaLog[entry].Beat].Options;
        world.Factions[0].Silver = 39;
        Assert.Equal("silver", world.SagaChoiceObstacle(world.SagaLog[entry], choices[1]));
        Choose(world, entry, 1);
        Assert.Equal(-1, world.SagaChosen(entry));
        Assert.Equal(39, world.Factions[0].Silver);

        world.Factions[0].Silver = 140;
        world.Factions[1].Silver = 90;
        world.RealmOf(home).Order = 50;
        world.SetWeariness(0, 80);
        world.SetWeariness(1, 60);
        int today = world.Day;
        if (peaceBeforeAnswer)
        {
            world.SignTruce(0, 1, today + 10);
            Assert.Equal("peaceOffer", world.SagaChoiceObstacle(world.SagaLog[entry], choices[1]));
            Choose(world, entry, 1);
            Assert.Equal(-1, world.SagaChosen(entry));
        }

        Choose(world, entry, answer);
        Assert.Equal(answer, world.SagaChosen(entry));
        Assert.Equal(answer switch { 0 => 40, 1 => 100, _ => 140 }, world.Factions[0].Silver);
        Assert.Equal(answer == 1 ? 130 : 90, world.Factions[1].Silver);
        Assert.Equal(answer == 0 ? 46 : 50, world.RealmOf(home).Order);
        Assert.Equal(answer == 1 || peaceBeforeAnswer, !world.AtWar(0, 1));

        if (answer == 1)
        {
            Assert.Equal(today + world.DaysPerYear, world.TruceUntil(0, 1));
            Assert.Equal(40, world.WearinessOf(0));
            Assert.Equal(30, world.WearinessOf(1));
            Assert.NotEqual(WartimeTradeClosure.HostileCourts, world.TradeWarClosureBetween(home, bridge));
            Assert.Contains(world.Events, change => change.Kind == CampaignEventKind.PeaceMade && change.Faction == 0);
        }
        else
        {
            Assert.DoesNotContain(world.Events, change => change.Kind == CampaignEventKind.PeaceMade);
        }

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        loaded.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(world.TruceUntil(0, 1), loaded.TruceUntil(0, 1));
        Assert.Equal(answer, loaded.SagaChosen(entry));
        int due = loaded.SagaLog[entry].Day + 18;
        ContentId outcome = ContentId.Parse("core:saga/zzz_zzz_zz_first_flame_" + ending);
        Through(loaded, due - 1);
        Assert.Equal(-1, Entry(loaded, outcome));
        Through(loaded, due);
        Assert.True(Entry(loaded, outcome) >= 0);
        AgeRecord age = WorldLegacy.Record(loaded, "first-flame", CampaignSetup.DefaultScenario.Value, -1,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(outcome, Assert.Single(age.Decisions, decision => decision.Beat == Invitation).EchoBeat);
    }

    [Fact]
    public void ATruceOrAForeignOccupierCanKeepTheOriginalHearingFromOpening()
    {
        CampaignWorld quiet = CampaignWorld.Create(Setup("neighbours"));
        quiet.SignTruce(0, 1, 60);
        Through(quiet, 41);
        Assert.Equal(-1, Entry(quiet, Invitation));

        CampaignWorld occupied = CampaignWorld.Create(Setup("neighbours"));
        occupied.Regions[occupied.RegionIndexOf(Loengard)].Owner = 0;
        Assert.True(occupied.AtWar(0, 1));
        Through(occupied, 41);
        Assert.Equal(-1, Entry(occupied, Invitation));
    }

    [Theory]
    [InlineData(Facet.Ambition, 140, 0)]
    [InlineData(Facet.Compassion, 140, 1)]
    [InlineData(Facet.Compassion, 0, 2)]
    public void AQuietCouncilWeighsTheRulersCharacterButCannotSpendSilverItDoesNotHave(Facet facet, int silver, int answer)
    {
        CampaignWorld world = CampaignWorld.Create(Setup("neighbours"));
        Through(world, 49);
        int entry = Entry(world, Invitation);
        Assert.True(world.SagaWaits(entry));
        Soul soul = world.SoulOf(world.RulerOf(0)!.Id)!;
        Array.Clear(soul.Facets);
        soul.Facets[(int)facet] = 100;
        world.Factions[0].Silver = silver;
        Through(world, 50);
        Assert.Equal(answer, world.SagaChosen(entry));
        Assert.Equal(answer == 1, world.AtTruce(0, 1));
    }

    private static CampaignSetup Setup(string wars)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 157);
        ContentId karamsar = ContentId.Parse("core:culture/karamsar");
        ContentId eldmark = ContentId.Parse("core:culture/eldmark");
        FactionSetup shah = board.Factions.Single(f => f.Culture == karamsar && !f.Minor);
        FactionSetup west = board.Factions.Single(f => f.Culture == eldmark && !f.Minor);
        return new CampaignSetup(content, board.Seed,
            [shah, west],
            [], board.Regions.Where(region => region.Id == Mirzavan || region.Id == Ridbruck || region.Id == Loengard).ToArray(),
            calendar: board.Calendar, drifters: 0) { Wars = wars };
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
