
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using static Hanul.Sim.Tests.CampaignTestTravel;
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
        CheckFloodSuccessor(setup, age with { Number = 1 }, aftermath, option);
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

    private static void CheckFloodSuccessor(CampaignSetup setup, AgeRecord prior, string aftermath, int response)
    {
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(new WorldLegacy([prior]).ToBytes()));
        CampaignWorld world = CampaignWorld.Create(inherited);
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int region = world.RegionIndexOf(Maenaru);
        int other = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int issuer = world.Regions[region].Owner;
        hero.Region = other;
        hero.Silver = 100;
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, CharacterId = id,
        } });
        RideTo(world, hero, region);

        ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_maenaru_flood_" + suffix);
        int Marker(string suffix)
        {
            int beat = world.BeatIndex(Beat(suffix));
            return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i =>
                world.SagaLog[i].Beat == beat && world.SagaLog[i].Hero == id, -1);
        }
        void Resolve(int entry, int option) => world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Entry = entry, Option = option,
        } });

        Assert.Equal(-1, Marker("01_" + aftermath));
        AgeSite inscription = Assert.Single(world.AgeSites, mark =>
            mark.Kind == AgeSiteKind.Inscription && world.Sites[mark.Site].Region == region);
        AdvanceUntil(world, () => world.ExploreObstacle(hero, inscription.Site) is null, world.Day + 6);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Site = inscription.Site, Press = true,
        } });
        AdvanceUntil(world, () => Marker("02_watch") >= 0, world.Day + 3);
        Assert.InRange(Marker("01_" + aftermath), 0, Marker("02_watch") - 1);
        Assert.Single(new[] { "levy", "compensated", "deferred" }, branch => Marker("01_" + branch) >= 0);

        int watch = Marker("02_watch");
        world.Factions[issuer].Silver = 100;
        world.RealmOf(region).Order = 50;
        int preparation = response == 0 ? 0 : 1;
        Resolve(watch, preparation);
        Assert.Equal(preparation, world.SagaChosen(watch));
        Assert.Equal(preparation == 0 ? 80 : 100, world.Factions[issuer].Silver);
        Assert.Equal(preparation == 0 ? 52 : 50, world.RealmOf(region).Order);
        int later = world.Day + 2;
        AdvanceUntil(world, () => world.Day >= later, later + 1);
        Assert.Equal(-1, Marker("03_flood"));

        int flood = HardshipIndex(world, ContentId.Parse("core:hardship/flood"));
        int unrest = HardshipIndex(world, Unrest);
        world.BreakOut(region, flood);
        world.BreakOut(region, unrest);
        AdvanceUntil(world, () => Marker("03_flood") >= 0, world.Day + 3);
        int entry = Marker("03_flood");
        Assert.InRange(Marker(preparation == 0 ? "notice_shared" : "notice_separate"), 0, entry - 1);
        Assert.Equal(-1, Marker(preparation == 0 ? "notice_separate" : "notice_shared"));
        Assert.Equal(issuer, world.SagaLog[entry].Court);
        int opened = world.SagaLog[entry].Day;
        var save = new SimWriter();
        world.Save(save);
        world = CampaignWorld.Create(inherited);
        world.Load(new SimReader(save.WrittenMemory));
        hero = world.CharacterById(id)!;

        SagaOption expensive = world.SagaBeats[world.SagaLog[entry].Beat].Options[0];
        world.Factions[issuer].Silver = 0;
        Assert.Equal("silver", world.SagaChoiceObstacle(world.SagaLog[entry], expensive));
        world.Factions[issuer].Silver = 100;
        world.RealmOf(region).Order = 50;
        int floodEnd = EndOf(world, region, flood);
        int unrestEnd = EndOf(world, region, unrest);
        Resolve(entry, response);
        Assert.Equal(response, world.SagaChosen(entry));
        Assert.Equal(100 - new[] { 34, 16, 0 }[response], world.Factions[issuer].Silver);
        Assert.Equal(50 + new[] { 1, 4, 0 }[response], world.RealmOf(region).Order);
        Assert.Equal(floodEnd - new[] { 5, 2, 0 }[response], EndOf(world, region, flood));
        Assert.Equal(unrestEnd, EndOf(world, region, unrest));

        string outcome = "04_" + response;
        RideTo(world, hero, other);
        AdvanceUntil(world, () => world.Day > opened + 24, opened + 27);
        Assert.Equal(-1, Marker(outcome));
        RideTo(world, hero, region);
        AdvanceUntil(world, () => Marker(outcome) >= 0, world.Day + 2);
        Assert.Single(new[] { 0, 1, 2 }, option => Marker("04_" + option) >= 0);
        AgeRecord record = WorldLegacy.Record(world, "maenaru-flood", "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision decision = Assert.Single(record.Decisions, item => item.Beat == Beat("03_flood"));
        Assert.Equal(Beat(outcome), decision.EchoBeat);
        Assert.Equal(Maenaru, decision.Region);
        CheckReliefSuccessor(setup, record with { Number = 1, Decisions = [decision] }, response);
    }

    private static void CheckReliefSuccessor(CampaignSetup setup, AgeRecord prior, int answer)
    {
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(new WorldLegacy([prior]).ToBytes()));
        CampaignWorld world = CampaignWorld.Create(inherited);
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int port = world.RegionIndexOf(Maenaru);
        int other = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        hero.Region = other;
        hero.Silver = 100;
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, CharacterId = id,
        } });
        RideTo(world, hero, port);

        ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_maenaru_relief_" + suffix);
        int Event(CampaignWorld current, string suffix)
        {
            int beat = current.BeatIndex(Beat(suffix));
            return Enumerable.Range(0, current.SagaLog.Count).FirstOrDefault(i =>
                current.SagaLog[i].Beat == beat && current.SagaLog[i].Hero == id, -1);
        }
        CampaignWorld Copy()
        {
            var saved = new SimWriter();
            world.Save(saved);
            CampaignWorld copy = CampaignWorld.Create(inherited);
            copy.Load(new SimReader(saved.WrittenMemory));
            return copy;
        }
        void Choose(int decision, int option) => world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Entry = decision, Option = option,
        } });

        Assert.Equal(-1, Event(world, "01_" + answer));
        AgeSite stone = Assert.Single(world.AgeSites, mark =>
            mark.Kind == AgeSiteKind.Inscription && world.Sites[mark.Site].Region == port);
        AdvanceUntil(world, () => world.ExploreObstacle(hero, stone.Site) is null, world.Day + 6);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Site = stone.Site, Press = true,
        } });
        AdvanceUntil(world, () => Event(world, "02_grain") >= 0, world.Day + 3);
        Assert.Single(Enumerable.Range(0, 3), option => Event(world, "01_" + option) >= 0);
        Assert.True(Event(world, "01_" + answer) >= 0);

        int decision = Event(world, "02_grain");
        SagaEntry entry = world.SagaLog[decision];
        int court = world.Regions[port].Owner;
        Assert.Equal(court, entry.Court);
        SagaBeatDef hearing = world.SagaBeats[entry.Beat];
        world.Factions[court].Silver = 100;
        world.RealmOf(port).Order = 50;
        world.Regions[port].Food = 29;
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(entry, hearing.Options[0]));
        Choose(decision, 0);
        Assert.True(world.SagaWaits(decision));
        Assert.Equal(100, world.Factions[court].Silver);
        Assert.Equal(29, world.Regions[port].Food);

        world.Regions[port].Food = 34;
        world = Copy();
        hero = world.CharacterById(id)!;
        Assert.Null(world.SagaChoiceObstacle(entry, hearing.Options[1]));
        Choose(decision, answer);
        Assert.Equal(answer, world.SagaChosen(decision));
        Assert.Equal(answer == 0 ? 64 : 100, world.Factions[court].Silver);
        Assert.Equal(new[] { 22, 18, 34 }[answer], world.Regions[port].Food);
        Assert.Equal(new[] { 55, 52, 50 }[answer], world.RealmOf(port).Order);

        string aftermath = "03_" + answer;
        RideTo(world, hero, other);
        AdvanceUntil(world, () => world.Day > entry.Day + 34, entry.Day + 37);
        Assert.Equal(-1, Event(world, aftermath));
        RideTo(world, hero, port);
        AdvanceUntil(world, () => (world.Tick + 1) % CampaignWorld.TicksPerDay == 0, world.Day + 2);
        Assert.Equal(-1, Event(world, aftermath));
        world.Regions[port].Food = 0;
        CampaignWorld away = Copy();
        away.CharacterById(id)!.Region = other;
        away.Advance(Array.Empty<SimCommand>());
        world.Advance(Array.Empty<SimCommand>());
        Assert.True(Event(world, aftermath) >= 0);
        Assert.Equal(-1, Event(away, aftermath));
        Assert.Equal(away.Regions[port].Food + (answer == 1 ? 8 : 0), world.Regions[port].Food);
        Assert.Single(Enumerable.Range(0, 3), option => Event(world, "03_" + option) >= 0);

        AgeRecord next = WorldLegacy.Record(world, "maenaru-repayment", "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision result = Assert.Single(next.Decisions, item => item.Beat == Beat("02_grain"));
        Assert.Equal(Beat(aftermath), result.EchoBeat);
        Assert.Equal(Maenaru, result.Region);
        AgeRecord witness = next with { Number = 1, Decisions = [result] };
        CheckRefugeAcrossTheWater(CampaignSetup.WorldWar(Content.Value, setup.Seed), witness, answer);
        if (answer == 2)
        {
            CheckRefugeAcrossTheWater(setup, witness, answer, withCrossing: false);
        }
    }

    private static void CheckRefugeAcrossTheWater(CampaignSetup setup, AgeRecord prior, int answer, bool withCrossing = true)
    {
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(new WorldLegacy([prior]).ToBytes()));
        CampaignWorld world = CampaignWorld.Create(inherited);
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int port = world.RegionIndexOf(Maenaru);
        Assert.Equal(withCrossing, world.TryGetRegionIndex(ContentId.Parse("core:region/iwaminato"), out int refuge));
        hero.Region = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        hero.Silver = 100;
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, CharacterId = id,
        } });
        RideTo(world, hero, port);
        AgeSite stone = Assert.Single(world.AgeSites, mark =>
            mark.Kind == AgeSiteKind.Inscription && world.Sites[mark.Site].Region == port);
        ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_maenaru_refuge_" + suffix);
        int Event(CampaignWorld current, string suffix)
        {
            int beat = current.BeatIndex(Beat(suffix));
            return Enumerable.Range(0, current.SagaLog.Count).FirstOrDefault(i =>
                current.SagaLog[i].Beat == beat && current.SagaLog[i].Hero == id, -1);
        }
        CampaignWorld Copy()
        {
            var saved = new SimWriter();
            world.Save(saved);
            CampaignWorld copy = CampaignWorld.Create(inherited);
            copy.Load(new SimReader(saved.WrittenMemory));
            return copy;
        }

        Assert.Equal(-1, Event(world, "02_roll"));
        AdvanceUntil(world, () => world.ExploreObstacle(hero, stone.Site) is null, world.Day + 6);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Site = stone.Site, Press = true,
        } });
        if (!withCrossing)
        {
            int later = world.Day + 2;
            AdvanceUntil(world, () => world.Day >= later, later + 1);
            Assert.Equal(-1, Event(world, "01_" + answer));
            Assert.Equal(-1, Event(world, "02_roll"));
            return;
        }

        AdvanceUntil(world, () => Event(world, "02_roll") >= 0, world.Day + 3);
        Assert.True(Event(world, "01_" + answer) >= 0);
        Assert.Single(Enumerable.Range(0, 3), option => Event(world, "01_" + option) >= 0);
        ContentId quest = ContentId.Parse("core:quest/zz_maenaru_refuge_roll");
        Mission mission = Assert.Single(world.Missions, item => item.Quest == quest);
        Assert.Equal(id, mission.OfferedTo);
        Assert.Equal(refuge, mission.Region);
        Assert.Equal(world.Regions[port].Owner, mission.Faction);
        world.Advance(new SimCommand[] { new TakeMissionCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, CharacterId = id, MissionId = mission.Id,
        } });
        Assert.Equal(MissionState.Taken, mission.State);
        world = Copy();
        mission = Assert.Single(world.Missions, item => item.Quest == quest);
        hero = world.CharacterById(id)!;
        if (answer == 2)
        {
            int due = mission.DueDay;
            AdvanceUntil(world, () => mission.State == MissionState.Failed, due + 2);
        }

        RideTo(world, hero, refuge);
        AdvanceUntil(world, () => Event(world, "04_hearing") >= 0, world.Day + 4);
        Assert.Equal(answer == 2 ? MissionState.Failed : MissionState.Done, mission.State);
        Assert.True(Event(world, answer == 2 ? "03_late" : "03_receipt") >= 0);
        Assert.Equal(-1, Event(world, answer == 2 ? "03_receipt" : "03_late"));
        int hearing = Event(world, "04_hearing");
        SagaEntry entry = world.SagaLog[hearing];
        Assert.Equal(refuge, entry.Region);
        int court = world.Regions[refuge].Owner;
        Assert.Equal(court, entry.Court);
        SagaOption shipment = world.SagaBeats[entry.Beat].Options[1];
        Assert.Equal(answer != 2, world.SagaChoiceKnown(entry, shipment));
        world.Factions[court].Silver = 60;
        world.RealmOf(refuge).Order = 50;
        world.Regions[refuge].Food = 34;
        world.Regions[port].Food = 14;
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 1, Entry = hearing, Option = answer,
        } });
        Assert.Equal(answer, world.SagaChosen(hearing));
        Assert.Equal(new[] { 42, 38, 60 }[answer], world.Factions[court].Silver);
        Assert.Equal(new[] { 22, 20, 34 }[answer], world.Regions[refuge].Food);
        Assert.Equal(new[] { 54, 51, 50 }[answer], world.RealmOf(refuge).Order);
        Assert.Equal(14, world.Regions[port].Food);

        string outcome = "05_" + answer;
        int dueDay = entry.Day + (answer == 1 ? 7 : 19);
        int destination = answer == 1 ? port : refuge;
        int other = answer == 1 ? refuge : port;
        RideTo(world, hero, other);
        AdvanceUntil(world, () => world.Day > dueDay, dueDay + 4);
        Assert.Equal(-1, Event(world, outcome));
        RideTo(world, hero, destination);
        AdvanceUntil(world, () => (world.Tick + 1) % CampaignWorld.TicksPerDay == 0, world.Day + 2);
        world.Regions[port].Food = 0;
        CampaignWorld elsewhere = Copy();
        elsewhere.CharacterById(id)!.Region = other;
        elsewhere.Advance(Array.Empty<SimCommand>());
        world.Advance(Array.Empty<SimCommand>());
        Assert.True(Event(world, outcome) >= 0);
        Assert.Equal(destination, world.SagaLog[Event(world, outcome)].Region);
        Assert.Equal(-1, Event(elsewhere, outcome));
        Assert.Equal(elsewhere.Regions[port].Food + (answer == 1 ? 14 : 0), world.Regions[port].Food);

        AgeRecord record = WorldLegacy.Record(world, "maenaru-crossing", "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision choice = Assert.Single(record.Decisions, item => item.Beat == Beat("04_hearing"));
        Assert.Equal(Beat(outcome), choice.EchoBeat);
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
