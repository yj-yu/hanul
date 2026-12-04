using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignSecondBellObservanceTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Home = ContentId.Parse("core:region/baramjae");
    private static readonly ContentId EarlierChoice = ContentId.Parse("core:saga/zz_two_bells_14_the_second_rope");

    [Theory]
    [InlineData("public", "families", 0, 0)]
    [InlineData("public", "families", 0, 1)]
    [InlineData("families", "public", 1, 0)]
    [InlineData("families", "public", 1, 1)]
    public void OnlyTheWitnessedLocalCustomRecursAndADayAtTheBellOpensItsChoice(string route, string earlier, int precedent, int answer)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 711,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld plain = CampaignWorld.Create(setup);
        int local = FestivalIndex(plain, route);
        int alternate = FestivalIndex(plain, earlier);
        Assert.DoesNotContain(Enumerable.Range(0, plain.DaysPerYear).SelectMany(plain.FestivalsOn), index => index == local || index == alternate);

        AgeDecision chosen = Decision(route, precedent);
        // An older competing outcome stays readable, and a later unwitnessed choice does not supersede the custom.
        var legacy = new WorldLegacy(new[] { Age(1, Decision(earlier, 1 - precedent)), Age(2, chosen),
            Age(3, Decision(earlier, 1 - precedent) with { Echo = null, EchoBeat = null }) });
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(legacy));
        int region = world.RegionIndexOf(Home);
        int next = world.LinksOf(region).First(neighbor => !world.IsSea(neighbor));
        int date = Assert.Single(Enumerable.Range(0, world.DaysPerYear), day => world.FestivalsOn(day).Contains(local));
        Assert.DoesNotContain(Enumerable.Range(0, world.DaysPerYear).SelectMany(world.FestivalsOn), index => index == alternate);
        Assert.Contains(local, world.FestivalsOn(date + world.DaysPerYear));
        FestivalDef festival = world.FestivalDefs[local];
        Assert.True(world.KeepsFestivalHere(region, festival));
        Assert.False(world.KeepsFestivalHere(next, festival));
        Assert.Equal(festival, Assert.Single(world.LocalObservancesAt(region)).Festival);
        Assert.Empty(world.LocalObservancesAt(next));
        int owner = world.Regions[region].Owner;
        Assert.True(world.Keeps(owner, festival));
        Assert.Null(world.FestivalContestOf(owner, local, date));

        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int heroId = hero.Id;
        int player = CampaignWorld.HeroPlayerId(heroId);
        hero.Region = next;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = heroId } });
        hero.Silver = 300;
        RideTo(world, hero, region);
        string notice = route + "_01";
        string hearing = route + "_02";
        Assert.Equal(-1, Entry(world, heroId, notice));
        AgeSite marker = Assert.Single(world.AgeSites, age => age.Kind == AgeSiteKind.Inscription && world.Sites[age.Site].Region == region);
        Assert.Equal(SiteKnowledge.Found, world.ExplorerOf(heroId)!.Sites[marker.Site]);

        if (answer == 0)
        {
            CampaignWorld missed = Reload(world, setup);
            missed.Factions[owner].Silver = 1000;
            AdvanceTo(missed, (date + 1) * CampaignWorld.TicksPerDay);
            Assert.Contains(missed.Events, entry => entry.Kind == CampaignEventKind.FestivalKept && entry.Value == local);
            Assert.Equal(-1, Entry(missed, heroId, hearing));
        }

        world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Site = marker.Site, Press = true } });
        AdvanceTo(world, (world.Day + 2) * CampaignWorld.TicksPerDay);
        int noticeEntry = Entry(world, heroId, notice);
        Assert.True(noticeEntry >= 0);
        Assert.Contains(new SagaVisit(noticeEntry, region, date, local), world.PromisedSagaVisits(heroId));
        Assert.DoesNotContain(world.PromisedSagaVisits(heroId), visit => visit.Festival == alternate);
        Assert.Equal(-1, Entry(world, heroId, earlier + "_01"));
        Assert.Equal(-1, Entry(world, heroId, hearing));
        world = Reload(world, setup);

        AdvanceTo(world, (date + 1) * CampaignWorld.TicksPerDay - 1);
        Assert.Equal(-1, Entry(world, heroId, hearing));
        hero = world.CharacterById(heroId)!;
        hero.Stress = 50;
        world.RealmOf(region).Order = 50;
        world.Factions[owner].Silver = 1000;
        world.ClearEvents();
        world.Advance(Array.Empty<SimCommand>());
        CampaignEvent held = Assert.Single(world.Events, entry => entry.Kind == CampaignEventKind.FestivalKept && entry.Value == local);
        Assert.Equal(region, held.Region);
        Assert.Equal(owner, held.Faction);
        Assert.Equal(festival.Cost, held.Amount);
        Assert.DoesNotContain(world.Events, entry => entry.Kind == CampaignEventKind.FestivalKept && entry.Value == alternate);
        Assert.InRange(world.RealmOf(region).Order, 48 + festival.Observance!.Order, 52 + festival.Observance.Order);
        Assert.True(hero.Stress <= 50 - festival.Calm);
        int question = Entry(world, heroId, hearing);
        Assert.True(question >= 0);
        Assert.True(world.SagaWaits(question));
        Assert.DoesNotContain(world.PromisedSagaVisits(heroId), visit => visit.Festival == local);
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Entry = question, Option = answer } });
        Assert.Equal(answer, world.SagaChosen(question));
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        int destination = world.RegionIndexOf(ContentId.Parse(precedent == 0 ? "core:region/taegyeong" : "core:region/baeksugwan"));
        RideTo(world, hero, destination);
        string ending = $"{route}_03_{answer}";
        AdvanceTo(world, (date + 21) * CampaignWorld.TicksPerDay);
        Assert.True(Entry(world, heroId, ending) >= 0);
        Assert.Equal(-1, Entry(world, heroId, $"{route}_03_{1 - answer}"));
        AgeRecord record = WorldLegacy.Record(world, "second-bell", "core:scenario/border_war", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Id(ending), Assert.Single(record.Decisions, entry => entry.Beat == Id(hearing)).EchoBeat);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    public void TheWorkersRiteDatesTheVisitAndCarriesTheTestimony(int answer)
    {
        bool funded = answer >= 0;
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 711,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        var legacy = new WorldLegacy(new[] { Age(1, Decision("public", 0)), Age(2, Decision("work", 2)),
            Age(3, Decision("families", 1) with { Echo = null, EchoBeat = null }) });
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(legacy));
        int region = world.RegionIndexOf(Home);
        int local = FestivalIndex(world, "work");
        FestivalDef festival = world.FestivalDefs[local];
        Assert.Equal(festival.Id, Assert.Single(world.LocalObservancesAt(region)).Festival.Id);
        int date = Assert.Single(Enumerable.Range(0, world.DaysPerYear), day => world.FestivalsOn(day).Contains(local));
        Assert.Contains(local, world.FestivalsOn(date + world.DaysPerYear));

        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = region;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        AdvanceTo(world, 3 * CampaignWorld.TicksPerDay);
        Assert.Equal(-1, Entry(world, id, "work_01"));
        Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.Festival == local);

        AgeSite marker = Assert.Single(world.AgeSites, age => age.Kind == AgeSiteKind.Inscription && world.Sites[age.Site].Region == region);
        world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Site = marker.Site, Press = true } });
        AdvanceTo(world, (world.Day + 2) * CampaignWorld.TicksPerDay);
        int notice = Entry(world, id, "work_01");
        Assert.True(notice >= 0);
        Assert.Equal(new SagaVisit(notice, region, date, local), Assert.Single(world.PromisedSagaVisits(id), visit => visit.Festival == local));
        world = Reload(world, setup);

        AdvanceTo(world, (date + 1) * CampaignWorld.TicksPerDay - 1);
        Assert.Equal(date, Assert.Single(world.PromisedSagaVisits(id), visit => visit.Festival == local).EarliestDay);
        Assert.Equal(-1, Entry(world, id, "work_02"));
        Assert.Equal(-1, Entry(world, id, "work_unfunded"));
        int owner = world.Regions[region].Owner;
        if (funded)
        {
            world.Factions[owner].Silver = 1000;
        }
        else
        {
            world.Regions[region].Owner = -1;
        }
        world.ClearEvents();
        world.Advance(Array.Empty<SimCommand>());
        CampaignEvent record = Assert.Single(world.Events, item => item.Value == local
            && item.Kind is CampaignEventKind.FestivalKept or CampaignEventKind.LocalObservanceMissed);
        Assert.Equal(funded ? CampaignEventKind.FestivalKept : CampaignEventKind.LocalObservanceMissed, record.Kind);
        Assert.Equal(region, record.Region);
        if (funded)
        {
            Assert.Equal(festival.Cost, record.Amount);
        }
        Assert.Equal(funded, Entry(world, id, "work_02") >= 0);
        Assert.Equal(!funded, Entry(world, id, "work_unfunded") >= 0);
        if (!funded)
        {
            Assert.Equal(date + world.DaysPerYear, Assert.Single(world.PromisedSagaVisits(id), visit => visit.Festival == local).EarliestDay);
            Assert.Equal(-1, Entry(world, id, "work_03_petition"));
            return;
        }

        Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.Festival == local);
        AdvanceTo(world, (world.Day + 1) * CampaignWorld.TicksPerDay);
        int petition = Entry(world, id, "work_03_petition");
        Assert.True(petition >= 0);
        Assert.True(world.SagaWaits(petition));
        world.Advance(new SimCommand[] { new ChooseSagaCommand
            { Tick = world.Tick, PlayerId = player, Sequence = 2, Entry = petition, Option = answer } });
        Assert.Equal(answer, world.SagaChosen(petition));

        int destination = world.RegionIndexOf(ContentId.Parse(answer == 0 ? "core:region/taegyeong" : "core:region/baeksugwan"));
        int hearingDay = world.SagaLog[petition].Day + (answer == 0 ? 18 : 21);
        var promised = new SagaVisit(petition, destination, hearingDay);
        world = Reload(world, setup);
        Assert.Contains(promised, world.PromisedSagaVisits(id));
        RideTo(world, world.CharacterById(id)!, destination);
        AdvanceTo(world, hearingDay * CampaignWorld.TicksPerDay);
        Assert.Equal(-1, Entry(world, id, $"work_04_{answer}"));

        AdvanceTo(world, (hearingDay + 1) * CampaignWorld.TicksPerDay);
        Assert.True(Entry(world, id, $"work_04_{answer}") >= 0);
        Assert.Equal(-1, Entry(world, id, $"work_04_{1 - answer}"));
        Assert.DoesNotContain(promised, world.PromisedSagaVisits(id));
        AgeRecord age = WorldLegacy.Record(world, "baramjae-testimony", "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Id($"work_04_{answer}"), Assert.Single(age.Decisions, decision => decision.Beat == Id("work_03_petition")).EchoBeat);
    }

    [Theory]
    [InlineData("public", 0, "families", 1)]
    [InlineData("families", 1, "public", 0)]
    [InlineData("work", 2, "public", 0)]
    public void ASecondBellCustomCanBeWitnessedAndKeptBeforeTheAgeEnds(string route, int choice, string inherited, int priorChoice)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 711,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        setup = setup.WithLegacy(new WorldLegacy(new[] { Age(1, Decision(inherited, priorChoice)) }));
        CampaignWorld world = CampaignWorld.Create(setup);
        int home = world.RegionIndexOf(Home);
        int resultPlace = route == "public" ? world.RegionIndexOf(ContentId.Parse("core:region/taegyeong")) : home;
        int visitor = FestivalIndex(world, route);
        int previous = FestivalIndex(world, inherited);
        var local = world.FestivalDefs[visitor];
        Assert.Equal(world.FestivalDefs[previous].Id, Assert.Single(world.LocalObservancesAt(home)).Festival.Id);
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        hero.Region = home;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        AdvanceTo(world, 2 * CampaignWorld.TicksPerDay);

        // Begin at the post-victory bell question; the earlier campaign and commission are exercised by the main story tests.
        void OpenBeat(ContentId beat) =>
            typeof(CampaignWorld).GetMethod("FireBeat", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(world, new object?[] { world.BeatIndex(beat), -1, hero, home });

        if (choice == 2)
        {
            OpenBeat(ContentId.Parse("core:saga/zz_two_bells_13_work_petition"));
        }
        int source = world.SagaLog.Count;
        OpenBeat(EarlierChoice);
        world.Advance(new SimCommand[] { new ChooseSagaCommand
            { Tick = world.Tick, PlayerId = player, Sequence = 1, Entry = source, Option = choice } });
        Assert.Equal(choice, world.SagaChosen(source));
        Assert.Equal(world.FestivalDefs[previous].Id, Assert.Single(world.LocalObservancesAt(home)).Festival.Id);
        Assert.Equal(-1, Entry(world, id, route + "_01"));

        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        if (resultPlace != home) RideTo(world, hero, resultPlace);
        int limit = world.SagaLog[source].Day + 25;
        int outcome = world.BeatIndex(ContentId.Parse("core:saga/zz_two_bells_15_rope_" + route));
        while (!world.BeatHappened(outcome, -1, id) && world.Day < limit)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.True(world.BeatHappened(outcome, -1, id));
        Assert.Equal(local.Id, Assert.Single(world.LocalObservancesAt(home)).Festival.Id);
        if (resultPlace != home)
        {
            Assert.False(world.KeepsFestivalHere(resultPlace, local));
            RideTo(world, hero, home);
        }

        AdvanceTo(world, (world.Day + 2) * CampaignWorld.TicksPerDay);
        int notice = Entry(world, id, route + "_01");
        Assert.True(notice >= 0);
        SagaVisit visit = Assert.Single(world.PromisedSagaVisits(id), item => item.Festival == visitor);
        Assert.Equal(notice, visit.SourceEntry);
        Assert.Equal(home, visit.Region);
        Assert.True(visit.EarliestDay >= world.Day);
        Assert.DoesNotContain(Enumerable.Range(world.Day, world.DaysPerYear).SelectMany(world.FestivalsOn), index => index == previous);
        Assert.Contains(visitor, world.FestivalsOn(visit.EarliestDay + world.DaysPerYear));

        world = Reload(world, setup);
        Assert.Equal(local.Id, Assert.Single(world.LocalObservancesAt(home)).Festival.Id);
        Assert.Contains(visit, world.PromisedSagaVisits(id));
        int host = world.Regions[home].Owner;
        AdvanceTo(world, (visit.EarliestDay + 1) * CampaignWorld.TicksPerDay - 1);
        Assert.Equal(-1, Entry(world, id, route + "_02"));
        world.Factions[host].Silver = 1000;
        world.ClearEvents();
        world.Advance(Array.Empty<SimCommand>());
        CampaignEvent ritual = Assert.Single(world.Events, item => item.Kind == CampaignEventKind.FestivalKept && item.Value == visitor);
        Assert.Equal(home, ritual.Region);
        Assert.Equal(local.Cost, ritual.Amount);
        Assert.True(Entry(world, id, route + "_02") >= 0);
        Assert.DoesNotContain(world.PromisedSagaVisits(id), item => item.Festival == visitor);
    }

    private static AgeDecision Decision(string route, int option)
    {
        ContentId ending = ContentId.Parse("core:saga/zz_two_bells_15_rope_" + route);
        Assert.True(Content.Value.TryGetSagaBeat(EarlierChoice, out SagaBeatDef? source));
        Assert.True(Content.Value.TryGetSagaBeat(ending, out SagaBeatDef? epilogue));
        return new AgeDecision(EarlierChoice, Home, source!.Names, source.Options[option].Names, epilogue!.AnnalsEcho!.Text, ending);
    }

    private static AgeRecord Age(int number, AgeDecision decision) => new(number, $"bell-{number}", "core:scenario/border_war", 100,
        AgeEnding.Heavenspire, new LocalizedText { Ko = "", En = "" }, Array.Empty<AgeRealm>(), Array.Empty<AgePerson>(),
        Array.Empty<AgeRelic>(), Array.Empty<AgeField>()) { Decisions = new[] { decision } };

    private static int FestivalIndex(CampaignWorld world, string route)
    {
        ContentId id = ContentId.Parse("core:festival/zz_second_bell_" + route);
        return Enumerable.Range(0, world.FestivalDefs.Count).Single(i => world.FestivalDefs[i].Id == id);
    }

    private static ContentId Id(string suffix) => ContentId.Parse("core:saga/zz_two_bells_inherited_" + suffix);

    private static int Entry(CampaignWorld world, int hero, string suffix)
    {
        int beat = world.BeatIndex(Id(suffix));
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i =>
            world.SagaLog[i].Beat == beat && world.SagaLog[i].Hero == hero, -1);
    }

    private static void AdvanceTo(CampaignWorld world, int tick)
    {
        while (world.Tick < tick)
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
