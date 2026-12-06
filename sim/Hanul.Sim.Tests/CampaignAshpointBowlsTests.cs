using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignAshpointBowlsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Ashpoint = ContentId.Parse("core:region/ashpoint");
    private static readonly ContentId Tidecove = ContentId.Parse("core:region/tidecove");
    private static readonly ContentId Hearing = Beat("13_bowls");
    private static readonly ContentId Festival = ContentId.Parse("core:festival/zz_zz_ashpoint_ladle");

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void TheOldWitnessChangesWhatPeopleBringAndOnlyPubliclyFundedBowlsBecomeCustom(int oldAnswer, int answer)
    {
        CampaignSetup setup = Setup();
        var legacy = new WorldLegacy(new[] { FirstWaterRecord(1, (oldAnswer + 1) % 3), FirstWaterRecord(2, oldAnswer) });
        WorldLegacy past = WorldLegacy.FromBytes(legacy.ToBytes());
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(past));
        int ashpoint = world.RegionIndexOf(Ashpoint);
        int tidecove = world.RegionIndexOf(Tidecove);
        Assert.Empty(world.LocalObservancesAt(ashpoint));
        Character hero = Claim(world, tidecove);
        int id = hero.Id;
        WaitUntil(world, world.Day + 2);
        Assert.Equal(-1, Entry(world, id, Beat("12_inherited_" + oldAnswer)));

        AgeSite marker = Assert.Single(world.AgeSites, age => age.Kind == AgeSiteKind.Inscription
            && world.Sites[age.Site].Region == tidecove);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Site = marker.Site, Press = true
        } });
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(id)!.Sites[marker.Site]);
        WaitUntil(world, world.Day + 2);
        Assert.Single(Enumerable.Range(0, 3), option => Entry(world, id, Beat("12_inherited_" + option)) >= 0);
        int inherited = Entry(world, id, Beat("12_inherited_" + oldAnswer));
        Assert.True(inherited >= 0);
        var source = world.SagaInscriptionSource(inherited);
        Assert.NotNull(source);
        Assert.Equal(2, source.Value.Age.Number);
        Assert.Equal(past.Ages[1].Decisions[0], source.Value.Decision);
        Assert.Equal(-1, Entry(world, id, Hearing));
        Assert.True(Entry(world, id, Beat("12_witness")) >= 0);

        world = Reload(world, setup, past);
        Assert.Equal(source.Value.Decision, world.SagaInscriptionSource(inherited)!.Value.Decision);
        hero = world.CharacterById(id)!;
        RideTo(world, hero, ashpoint);
        WaitUntil(world, world.Day + 2);
        int request = Entry(world, id, Hearing);
        Assert.True(request >= 0);
        Assert.Null(world.SagaInscriptionSource(request));
        SagaEntry entry = world.SagaLog[request];
        int owner = world.Regions[ashpoint].Owner;
        Assert.Equal(owner, entry.Court);
        Assert.Equal(-1, world.ServiceOf(hero));
        IReadOnlyList<SagaOption> choices = world.SagaBeats[entry.Beat].Options;
        hero.Silver = 31;
        world.Factions[owner].Silver = 55;
        Assert.Equal("silver", world.SagaChoiceObstacle(entry, choices[0]));
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(entry, choices[1]));
        Choose(world, id, request, 1);
        Assert.True(world.SagaWaits(request));
        Assert.Equal(31, hero.Silver);
        Assert.Equal(55, world.Factions[owner].Silver);

        world.Factions[owner].Silver = 56;
        world.RealmOf(ashpoint).Order = 50;
        hero.Silver = 32;
        Choose(world, id, request, answer);
        Assert.Equal(answer, world.SagaChosen(request));
        Assert.Equal(answer == 0 ? 0 : 56, world.Factions[owner].Silver);
        Assert.Equal(answer == 1 ? 0 : 32, hero.Silver);
        Assert.Equal(answer == 0 ? 56 : 50, world.RealmOf(ashpoint).Order);

        world = Reload(world, setup, past);
        WaitUntil(world, entry.Day + 23);
        Assert.Equal(-1, Entry(world, id, Beat("14_bowls_" + answer)));
        WaitUntil(world, entry.Day + 26);
        Assert.Single(Enumerable.Range(0, 3), option => Entry(world, id, Beat("14_bowls_" + option)) >= 0);
        AgeRecord outcome = WorldLegacy.Record(world, "ashpoint", "core:scenario/five_continents", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Beat("14_bowls_" + answer), Assert.Single(outcome.Decisions, value => value.Beat == Hearing).EchoBeat);
        Assert.Empty(world.LocalObservancesAt(ashpoint));

        var future = new WorldLegacy(new[] { past.Ages[0], past.Ages[1], outcome });
        CampaignWorld successor = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(future.ToBytes())));
        if (answer != 0)
        {
            Assert.Empty(successor.LocalObservancesAt(ashpoint));
            return;
        }

        FestivalDef observance = Assert.Single(successor.LocalObservancesAt(ashpoint)).Festival;
        Assert.Equal(Festival, observance.Id);
        Assert.Empty(successor.LocalObservancesAt(tidecove));
        int index = Enumerable.Range(0, successor.FestivalDefs.Count).Single(i => successor.FestivalDefs[i].Id == Festival);
        int date = Assert.Single(Enumerable.Range(0, successor.DaysPerYear), day => successor.FestivalsOn(day).Contains(index));
        Assert.Contains(index, successor.FestivalsOn(date + successor.DaysPerYear));
        Character traveler = Claim(successor, ashpoint, needs: true);
        int festivalTick = (date + 1) * CampaignWorld.TicksPerDay;
        AdvanceTo(successor, festivalTick - 1);
        Assert.Equal(-1, Entry(successor, traveler.Id, Beat("15_first_ladle")));
        successor.DailyOf(traveler.Id)!.Rations = 0;
        successor.Factions[owner].Silver = 1000;
        successor.ClearEvents();
        successor.Advance(Array.Empty<SimCommand>());
        CampaignEvent held = Assert.Single(successor.Events, value => value.Kind == CampaignEventKind.FestivalKept && value.Value == index);
        Assert.Equal(ashpoint, held.Region);
        Assert.Equal(18, held.Amount);
        Assert.Equal(2, successor.DailyOf(traveler.Id)!.Rations);
        Assert.True(Entry(successor, traveler.Id, Beat("15_first_ladle")) >= 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AFailedObservanceOffersOneReliefAcrossWitnessesAndPaysTheChosenCost(int answer)
    {
        CampaignSetup setup = Setup(withRival: true);
        var legacy = new WorldLegacy(new[] { RecordedChoice(1, 0, Hearing, Beat("14_bowls_0"), Ashpoint) });
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(legacy));
        int ashpoint = world.RegionIndexOf(Ashpoint);
        int tidecove = world.RegionIndexOf(Tidecove);
        int owner = world.Regions[ashpoint].Owner;
        int rival = world.Regions[tidecove].Owner;
        ContentId decision = Beat("16_cold_pot");
        int local = Enumerable.Range(0, world.FestivalDefs.Count).Single(i => world.FestivalDefs[i].Id == Festival);
        int date = Assert.Single(Enumerable.Range(0, world.DaysPerYear), day => world.FestivalsOn(day).Contains(local));
        int first = Claim(world, ashpoint, needs: true).Id;
        int second = Claim(world, ashpoint, needs: true).Id;
        AdvanceTo(world, (date + 1) * CampaignWorld.TicksPerDay - 1);
        Assert.Equal(-1, Entry(world, first, decision));
        world.Factions[owner].Silver = 0;
        world.RealmOfFaction(owner).Tax = TaxLevel.Low;
        world.RealmOf(ashpoint).Development = 1;
        world.RealmOf(ashpoint).Order = 40;
        world.ClearEvents();
        world.Advance(Array.Empty<SimCommand>());
        Assert.DoesNotContain(world.Events, item => item.Kind == CampaignEventKind.FestivalKept && item.Value == local);
        Assert.Single(world.Events, item => item.Kind == CampaignEventKind.LocalObservanceMissed && item.Value == local);
        Assert.Equal(-1, Entry(world, first, Beat("15_first_ladle")));
        int firstEntry = Entry(world, first, decision);
        int secondEntry = Entry(world, second, decision);
        Assert.True(firstEntry >= 0 && secondEntry >= 0);
        SagaEntry scene = world.SagaLog[firstEntry];
        Assert.Equal(owner, scene.Court);
        IReadOnlyList<SagaOption> choices = world.SagaBeats[scene.Beat].Options;
        world = Reload(world, setup, legacy);

        world.Regions[ashpoint].Food = 11;
        Assert.Equal("observanceGrain", world.SagaChoiceObstacle(scene, choices[0]));
        world.CharacterById(first)!.Silver = 23;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(scene, choices[1]));
        world.CharacterById(first)!.Silver = 24;
        world.Regions[ashpoint].Food = 30;
        CampaignWorld captured = Reload(world, setup, legacy);
        captured.ForceCapture(ashpoint, rival);
        Assert.True(captured.KeepsFestivalHere(ashpoint, captured.FestivalDefs[local]));
        Assert.Equal("held", captured.SagaChoiceObstacle(scene, choices[0]));
        Assert.Null(captured.SagaChoiceObstacle(scene, choices[1]));
        captured.CharacterById(first)!.Region = tidecove;
        Assert.Equal("observanceVisit", captured.SagaChoiceObstacle(scene, choices[1]));

        world.DailyOf(first)!.Rations = 0;
        world.DailyOf(second)!.Rations = 0;
        int order = world.RealmOf(ashpoint).Order;
        Choose(world, first, firstEntry, answer);
        Assert.Equal(answer, world.SagaChosen(firstEntry));
        Assert.Equal(answer == 0 ? 18 : 30, world.Regions[ashpoint].Food);
        Assert.Equal(answer == 1 ? 0 : 24, world.CharacterById(first)!.Silver);
        Assert.Equal(answer < 2 ? 2 : 0, world.DailyOf(first)!.Rations);
        Assert.Equal(answer < 2 ? 2 : 0, world.DailyOf(second)!.Rations);
        Assert.Equal(order, world.RealmOf(ashpoint).Order);

        world = Reload(world, setup, legacy);
        SagaEntry other = world.SagaLog[secondEntry];
        Assert.Equal(answer < 2 ? "observanceShared" : null, world.SagaChoiceObstacle(other, choices[0]));
        if (answer < 2)
        {
            Choose(world, second, secondEntry, 0);
            Assert.True(world.SagaWaits(secondEntry));
            Assert.Equal(answer == 0 ? 18 : 30, world.Regions[ashpoint].Food);
        }

        WaitUntil(world, scene.Day + 14);
        Assert.Equal(-1, Entry(world, first, Beat("17_cold_" + answer)));
        WaitUntil(world, scene.Day + 16);
        Assert.Single(Enumerable.Range(0, 3), choice => Entry(world, first, Beat("17_cold_" + choice)) >= 0);
        AgeRecord record = WorldLegacy.Record(world, "cold-pot", "core:scenario/five_continents", first,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Beat("17_cold_" + answer), Assert.Single(record.Decisions, item => item.Beat == decision).EchoBeat);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void LeavingTheShelterRemembersTheRouteAndWhatTheHeroPromised(int answer)
    {
        CampaignSetup setup = Setup();
        var past = new WorldLegacy(new[] { RecordedChoice(1, 0, Hearing, Beat("14_bowls_0"), Ashpoint) });
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(past));
        int home = world.RegionIndexOf(Ashpoint);
        int port = world.RegionIndexOf(Tidecove);
        int heroId = Claim(world, home, needs: true).Id;
        int festival = Enumerable.Range(0, world.FestivalDefs.Count).Single(i => world.FestivalDefs[i].Id == Festival);
        int date = Assert.Single(Enumerable.Range(0, world.DaysPerYear), day => world.FestivalsOn(day).Contains(festival));
        ContentId departure = ContentId.Parse("core:saga/zz_geumeum_road_01_departure");
        ContentId together = ContentId.Parse("core:saga/zz_geumeum_road_02_crossing");
        ContentId alone = ContentId.Parse("core:saga/zz_geumeum_road_02_own_road");
        AdvanceTo(world, (date + 1) * CampaignWorld.TicksPerDay - 1);
        Assert.Equal(-1, Entry(world, heroId, departure));
        world.Factions[world.Regions[home].Owner].Silver = 1000;
        world.Advance(Array.Empty<SimCommand>());
        Assert.True(Entry(world, heroId, Beat("15_first_ladle")) >= 0);
        int question = Entry(world, heroId, departure);
        if (question < 0)
        {
            WaitUntil(world, world.Day + 1);
            question = Entry(world, heroId, departure);
        }
        Assert.True(world.SagaWaits(question));
        SagaEntry offered = world.SagaLog[question];
        world.DailyOf(heroId)!.Rations = 1;
        Assert.Equal("packedRations", world.SagaChoiceObstacle(offered, world.SagaBeats[offered.Beat].Options[0]));
        Choose(world, heroId, question, 0);
        Assert.True(world.SagaWaits(question));

        world.DailyOf(heroId)!.Rations = 4;
        Choose(world, heroId, question, answer);
        Assert.Equal(answer, world.SagaChosen(question));
        Assert.Equal(answer == 0 ? 2 : 4, world.DailyOf(heroId)!.Rations);
        int day = offered.Day + (answer == 0 ? 2 : 6);
        var visit = new SagaVisit(question, port, day, FromRegion: answer == 0 ? home : -1);
        Assert.Contains(visit, world.PromisedSagaVisits(heroId));

        world = Reload(world, setup, past);
        Character hero = world.CharacterById(heroId)!;
        // The first journey can finish after the date and still have started early.
        RideTo(world, hero, port);
        WaitUntil(world, Math.Max(world.Day + 1, day));
        Assert.Equal(-1, Entry(world, heroId, together));
        Assert.Equal(-1, Entry(world, heroId, alone));

        if (answer == 0)
        {
            RideTo(world, hero, home);
            world.Advance(new SimCommand[] { new TravelCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(heroId), Sequence = 0, Region = port
            } });
            Assert.Equal(port, hero.TravelTo);
            world = Reload(world, setup, past);
            Assert.Contains(visit, world.PromisedSagaVisits(heroId));
        }

        WaitUntil(world, Math.Max(world.Day + 5, day + 1));
        ContentId outcome = answer == 0 ? together : alone;
        Assert.True(Entry(world, heroId, outcome) >= 0);
        Assert.Equal(-1, Entry(world, heroId, answer == 0 ? alone : together));
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(heroId));
        AgeRecord age = WorldLegacy.Record(world, "the-pass", "core:scenario/five_continents", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(outcome, Assert.Single(age.Decisions, item => item.Beat == departure).EchoBeat);
    }

    private static CampaignSetup Setup(bool withRival = false)
    {
        ContentDatabase db = Content.Value;
        ContentId culture = ContentId.Parse("core:culture/black_sails");
        CampaignSetup full = CampaignSetup.FromScenario(db, ContentId.Parse("core:scenario/five_continents"), 811);
        FactionSetup host = full.Factions.Single(faction => faction.Culture == culture);
        FactionSetup[] factions = withRival
            ? [host with { Seat = Ashpoint, Holds = new[] { Ashpoint } },
                full.Factions.First(faction => faction.Culture != culture) with { Seat = Tidecove, Holds = new[] { Tidecove } }]
            : [host with { Holds = new[] { Ashpoint, Tidecove } }];
        return new CampaignSetup(db, full.Seed, factions, Array.Empty<ArmyPlacement>(),
            full.Regions.Where(region => region.Id == Ashpoint || region.Id == Tidecove).ToArray(),
            calendar: full.Calendar, drifters: 2);
    }

    private static AgeRecord FirstWaterRecord(int number, int option) =>
        RecordedChoice(number, option, Beat("10_verify"), Beat("11_" + option), Tidecove);

    private static AgeRecord RecordedChoice(int number, int option, ContentId decision, ContentId result, ContentId region)
    {
        Assert.True(Content.Value.TryGetSagaBeat(decision, out SagaBeatDef? source));
        Assert.True(Content.Value.TryGetSagaBeat(result, out SagaBeatDef? scene));
        // The inscription belongs to the place of the original decision, regardless of where the echo was witnessed.
        var memory = new AgeDecision(decision, region, source!.Names, source.Options[option].Names, scene!.AnnalsEcho!.Text, result);
        return new AgeRecord(number, "water-" + number, "core:scenario/five_continents", 100, AgeEnding.LaidDown,
            new LocalizedText { Ko = "", En = "" }, Array.Empty<AgeRealm>(), Array.Empty<AgePerson>(),
            Array.Empty<AgeRelic>(), Array.Empty<AgeField>()) { Decisions = new[] { memory } };
    }

    private static Character Claim(CampaignWorld world, int region, bool needs = false)
    {
        Character hero = world.People.First(person => person.IsAlive && !world.IsHero(person.Id) && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = region;
        hero.Silver = 300;
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = needs
        } });
        return hero;
    }

    private static void Choose(CampaignWorld world, int id, int request, int option) =>
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Entry = request, Option = option
        } });

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup, WorldLegacy past)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup.WithLegacy(past));
        restored.Load(new SimReader(writer.WrittenMemory));
        return restored;
    }

    private static int Entry(CampaignWorld world, int hero, ContentId beat) =>
        Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i =>
            world.SagaLog[i].Hero == hero && world.SagaLog[i].Beat == world.BeatIndex(beat), -1);

    private static void WaitUntil(CampaignWorld world, int day) => AdvanceTo(world, day * CampaignWorld.TicksPerDay);

    private static void AdvanceTo(CampaignWorld world, int tick)
    {
        while (world.Tick < tick)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_star_well_" + suffix);
}
