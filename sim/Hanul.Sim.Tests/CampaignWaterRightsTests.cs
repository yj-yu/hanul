
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignWaterRightsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Maenaru = ContentId.Parse("core:region/maenaru");
    private static readonly ContentId Drought = ContentId.Parse("core:hardship/zz_low_reservoir");
    private static readonly ContentId Unrest = ContentId.Parse("core:hardship/unrest");

    [Theory]
    [InlineData(0, 0, -10, 12, "levy")]
    [InlineData(1, 75, 5, 8, "compensated")]
    [InlineData(2, 0, 0, 0, "deferred")]
    public void TheDecisionChangesTheLiveDroughtAndReturnsAsTheRightAftermath(
        int option, int cost, int order, int days, string aftermath)
    {
        (CampaignWorld world, CampaignSetup setup, int region, int court, int entry) = Hearing();
        int drought = HardshipIndex(world, Drought);
        int unrest = HardshipIndex(world, Unrest);
        world.BreakOut(region, unrest);
        world.Factions[court].Silver = 120;
        world.RealmOf(region).Order = 50;
        int droughtEnd = EndOf(world, region, drought);
        int unrestEnd = EndOf(world, region, unrest);
        int day = world.SagaLog[entry].Day;

        Answer(world, court, entry, option);
        Assert.Equal(option, world.SagaChosen(entry));
        Assert.Equal(120 - cost, world.Factions[court].Silver);
        Assert.Equal(50 + order, world.RealmOf(region).Order);
        Assert.Equal(Math.Max(world.Day, droughtEnd - days), EndOf(world, region, drought));
        Assert.Equal(unrestEnd, EndOf(world, region, unrest));

        var writer = new SimWriter();
        world.Save(writer);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(option, world.SagaChosen(entry));
        Assert.Equal(Math.Max(world.Day, droughtEnd - days), EndOf(world, region, drought));

        AdvanceUntil(world, () => world.Day >= day + 42, day + 43);
        Assert.Equal(-1, Entry(world, court, "03_" + aftermath));
        AdvanceUntil(world, () => Entry(world, court, "03_" + aftermath) >= 0, day + 44);
        string[] followups = ["levy", "compensated", "deferred"];
        Assert.Single(followups, branch => Entry(world, court, "03_" + branch) >= 0);
        int followup = Entry(world, court, "03_" + aftermath);
        Assert.Equal(region, world.SagaLog[followup].Region);
        AgeRecord age = WorldLegacy.Record(world, "maenaru", "core:scenario/border_war", -1,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision remembered = Assert.Single(age.Decisions, decision => decision.Beat == Id("02_ruling"));
        Assert.Equal(world.SagaBeats[world.SagaLog[followup].Beat].AnnalsEcho!.Text, remembered.Echo);
    }

    [Theory]
    [InlineData(false, "silver")]
    [InlineData(true, "held")]
    public void AnUnavailableJudgmentCannotSpendMoneyAndTheDeadlineUsesAnAvailableAnswer(bool losesHolding, string reason)
    {
        (CampaignWorld world, _, int region, int court, int entry) = Hearing();
        if (losesHolding)
        {
            world.Regions[region].Owner = (court == 0 ? 1 : 0);
        }

        world.Factions[court].Silver = losesHolding ? 100 : 74;
        int treasury = world.Factions[court].Silver;
        int drought = HardshipIndex(world, Drought);
        int droughtEnd = EndOf(world, region, drought);
        SagaEntry hearing = world.SagaLog[entry];
        SagaBeatDef beat = world.SagaBeats[hearing.Beat];
        Assert.Equal(reason, world.RegionalJudgmentObstacle(hearing, beat.Options[1]));
        Answer(world, court, entry, 1);
        Assert.True(world.SagaWaits(entry));
        Assert.Equal(treasury, world.Factions[court].Silver);
        Assert.Equal(droughtEnd, EndOf(world, region, drought));

        var ruler = world.RulerOf(court)!;
        var soul = world.SoulOf(ruler.Id)!;
        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Compassion] = 100;
        soul.Facets[(int)Facet.Ambition] = (sbyte)(losesHolding ? 100 : 0);
        // Keep the compensation unaffordable through the automatic decision.
        while (world.SagaWaits(entry) && world.Day < hearing.Day + beat.Wait + 1)
        {
            if (!losesHolding)
            {
                world.Factions[court].Silver = 0;
            }
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.False(world.SagaWaits(entry));
        Assert.Equal(2, world.SagaChosen(entry));
        if (losesHolding)
        {
            int opening = world.BeatIndex(ContentId.Parse("core:saga/zz_maenaru_water_rights_01_dry_mark"));
            Assert.Single(world.SagaLog, seen => seen.Beat == opening && seen.Region == region);
            Assert.Equal(droughtEnd, EndOf(world, region, drought));
        }
    }

    [Fact]
    public void ReliefAlreadyDeliveredCannotBeBoughtAgainThroughTheHearing()
    {
        (CampaignWorld world, _, int region, int court, int entry) = Hearing();
        world.Factions[court].Silver = 100;
        Assert.True(world.Relieve(region, 30, court));
        SagaEntry hearing = world.SagaLog[entry];
        SagaOption compensation = world.SagaBeats[hearing.Beat].Options[1];
        Assert.Equal("spared", world.RegionalJudgmentObstacle(hearing, compensation));

        Answer(world, court, entry, 1);

        Assert.Equal(100, world.Factions[court].Silver);
        Assert.True(world.SagaWaits(entry));
    }

    private static (CampaignWorld World, CampaignSetup Setup, int Region, int Court, int Entry) Hearing()
    {
        var setup = CampaignSetup.BorderWar(Content.Value, 735, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        int region = world.RegionIndexOf(Maenaru);
        int court = world.Regions[region].Owner;
        int drought = HardshipIndex(world, Drought);
        Assert.True(court >= 0);
        Assert.False(world.Suffers(region, drought));
        AdvanceUntil(world, () => Entry(world, court, "01_dry_mark") >= 0, 47);
        Assert.True(world.Suffers(region, drought));
        Assert.Equal(-1, Entry(world, court, "02_ruling"));
        int opening = world.SagaLog[Entry(world, court, "01_dry_mark")].Day;
        AdvanceUntil(world, () => Entry(world, court, "02_ruling") >= 0, opening + 6);
        int entry = Entry(world, court, "02_ruling");
        Assert.Equal(opening + 4, world.SagaLog[entry].Day);
        Assert.Equal(region, world.SagaLog[entry].Region);
        return (world, setup, region, court, entry);
    }

    private static ContentId Id(string suffix) => ContentId.Parse("core:saga/zz_maenaru_water_rights_" + suffix);

    private static int HardshipIndex(CampaignWorld world, ContentId id) =>
        Enumerable.Range(0, world.HardshipList.Count).Single(index => world.HardshipList[index].Id == id);

    private static int EndOf(CampaignWorld world, int region, int hardship) =>
        world.HardshipsIn(region).Single(active => active.Def == hardship).Until;

    private static int Entry(CampaignWorld world, int court, string suffix)
    {
        int beat = world.BeatIndex(Id(suffix));
        return Enumerable.Range(0, world.SagaLog.Count)
            .FirstOrDefault(i => world.SagaLog[i].Beat == beat && world.SagaLog[i].Court == court, -1);
    }

    private static void Answer(CampaignWorld world, int court, int entry, int option) =>
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = court, Sequence = 0, Entry = entry, Option = option,
        } });

    private static void AdvanceUntil(CampaignWorld world, Func<bool> reached, int limit)
    {
        while (world.Day < limit && !reached())
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.True(reached(), $"deadline reached on day {world.Day}");
    }
}
