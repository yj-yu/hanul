using System.Linq;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The hero's line: a played hero's death hands the story to the eldest grown child (else spouse, sibling, sworn kin)
/// with the purse, home and bag, and ends it when nobody can follow; the hand-over hashes alike in two worlds.
/// </summary>
public sealed class CampaignHeroLineTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AHeroWithGrownKinIsSucceededByTheEldestChildWhoInheritsPurseAndHome()
    {
        ulong hash1 = Run(out _);
        ulong hash2 = Run(out _);
        Assert.Equal(hash1, hash2);
    }

    [Fact]
    public void AHeroWithNobodyToFollowEndsTheLine()
    {
        var setup = new HeroSetup
        {
            GivenName = "서리", FamilyName = "달내", Culture = Cheonwon, Sex = Sex.Female, Age = 19,
            Abilities = new[] { 70, 45, 55, 30, 50 }, TraitA = CharacterTrait.Brave, TraitB = CharacterTrait.Wanderer,
        };
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 51, Hanmoe, Cheonwon).WithHero(setup)));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        Assert.Equal(-1, world.HeirOf(hero));

        world.Die(hero, world.Day, CampaignEventKind.CharacterDied, hero.Faction);
        Assert.False(world.IsHero(hero.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HeroLineEnded && e.CharacterA == hero.Id);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.HeirSucceeded);
        simulation.Step();
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ANamedSuccessorTakesTheStoryAheadOfTheCustom()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 52, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;

        // A grown person with a grown child; the test weds them to a grown stranger, who the custom would rank below the child.
        Character? parent = null;
        foreach (Character person in world.People)
        {
            if (person.IsAlive && person.Post is not (CharacterPost.Child or CharacterPost.Prisoner or CharacterPost.Ruler) && person.IsAdultAt(world.Day, world.DaysPerYear)
                && world.People.Any(c => c.IsAlive && (c.Father == person.Id || c.Mother == person.Id) && c.IsAdultAt(world.Day, world.DaysPerYear) && c.Post != CharacterPost.Child))
            {
                parent = person;
                break;
            }
        }

        Assert.NotNull(parent);
        Character? other = parent!.Spouse >= 0 ? world.CharacterById(parent.Spouse) : null;
        if (other is null || world.SuccessorObstacle(parent, other) is not null)
        {
            other = world.People.First(c => c.IsAlive && c.Id != parent.Id && c.Spouse < 0 && c.Father != parent.Id && c.Mother != parent.Id
                && c.IsAdultAt(world.Day, world.DaysPerYear) && c.Post == CharacterPost.General && c.Faction != parent.Faction);
            Assert.Equal("post", world.SuccessorObstacle(parent, other));
            parent.Spouse = other.Id;
            other.Spouse = parent.Id;
        }
        int player = CampaignWorld.HeroPlayerId(parent.Id);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = parent.Id, Needs = true });
        simulation.Step();
        int eldest = world.HeirOf(parent);
        Assert.Equal(new HeroSuccession(eldest, SuccessionSource.Child), world.SuccessionOf(parent));
        Character younger = other;
        Character stranger = world.People.First(c => c.IsAlive && c.Id != parent.Id && c.Id != other.Id && c.Father != parent.Id && c.Mother != parent.Id && c.Spouse != parent.Id && c.IsAdultAt(world.Day, world.DaysPerYear) && c.Post == CharacterPost.General && c.Faction != parent.Faction);
        Assert.Equal("post", world.SuccessorObstacle(parent, stranger));
        Assert.Null(world.SuccessorObstacle(parent, younger));
        Assert.NotEqual(younger.Id, eldest);

        simulation.Submit(new NameSuccessorCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, CharacterId = stranger.Id });
        simulation.Submit(new NameSuccessorCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, CharacterId = younger.Id });
        simulation.Step();
        Assert.Equal(younger.Id, world.NamedSuccessorOf(parent.Id));
        Assert.Equal(younger.Id, world.HeirOf(parent));
        Assert.Equal(new HeroSuccession(younger.Id, SuccessionSource.Named), world.SuccessionOf(parent));
        Assert.Equal("successor", world.SuccessorObstacle(parent, younger));
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.SuccessorNamed && e.CharacterA == parent.Id && e.CharacterB == younger.Id);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 52, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(younger.Id, copy.NamedSuccessorOf(parent.Id));
        Character copiedParent = copy.CharacterById(parent.Id)!;
        Character copiedSuccessor = copy.CharacterById(younger.Id)!;
        copy.Die(copiedSuccessor, copy.Day, CampaignEventKind.CharacterDied, copiedSuccessor.Faction);
        Assert.Equal(new HeroSuccession(eldest, SuccessionSource.Child), copy.SuccessionOf(copiedParent));

        world.Die(parent, world.Day, CampaignEventKind.CharacterDied, parent.Faction);
        Assert.True(world.IsHero(younger.Id));
        Assert.False(world.IsHero(eldest));
        simulation.Step();
        WorldInvariants.Check(world, world.Day);
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    [Fact]
    public void ACompanionNamedSuccessorStopsRidingBehindAnyoneWhenTheHeroStepsBack()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 53, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(person => person.IsAlive && person.Post is CharacterPost.General or CharacterPost.Courtier && person.IsAdultAt(world.Day, world.DaysPerYear) && person.Army < 0);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();

        Character fellow = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != hero.Id && p.IsAdultAt(world.Day, world.DaysPerYear));
        fellow.Post = CharacterPost.Companion;
        fellow.Follows = hero.Id;
        fellow.Loyalty = 50;
        Character other = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != hero.Id && p.Id != fellow.Id && p.IsAdultAt(world.Day, world.DaysPerYear));
        other.Post = CharacterPost.Companion;
        other.Follows = hero.Id;
        other.Loyalty = 50;

        Assert.Null(world.SuccessorObstacle(hero, fellow));
        simulation.Submit(new NameSuccessorCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, CharacterId = fellow.Id });
        simulation.Step();
        Assert.Equal(fellow.Id, world.HeirOf(hero));
        simulation.Submit(new RetireCommand { Tick = world.Tick, PlayerId = player, Sequence = 2 });
        simulation.Step();

        Assert.True(world.IsHero(fellow.Id));
        Assert.False(world.IsHero(hero.Id));
        Assert.Equal(CharacterPost.Drifter, fellow.Post);
        Assert.Equal(-1, fellow.Follows);
        Assert.Equal(fellow.Id, other.Follows);
        Assert.Equal(CharacterPost.Companion, other.Post);
        Assert.Equal(2, world.GenerationOf(fellow.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroWhoNamedASuccessorMayStepBackAndTheHeirTakesUpWhatTheyWere()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 52, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Character parent = world.People.First(person => person.IsAlive && person.Post is not (CharacterPost.Child or CharacterPost.Prisoner or CharacterPost.Ruler) && person.IsAdultAt(world.Day, world.DaysPerYear)
            && world.People.Any(c => c.IsAlive && (c.Father == person.Id || c.Mother == person.Id) && c.IsAdultAt(world.Day, world.DaysPerYear) && c.Post != CharacterPost.Child));
        int player = CampaignWorld.HeroPlayerId(parent.Id);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = parent.Id, Needs = true });
        simulation.Step();
        Assert.Equal(1, world.GenerationOf(parent.Id));
        Assert.Single(world.LineOf(parent.Id));

        int heirId = world.HeirOf(parent);
        Character heir = world.CharacterById(heirId)!;
        bool young = parent.AgeAt(world.Day, world.DaysPerYear) < CampaignWorld.RetireAge;
        Assert.Equal(young ? "age" : null, world.RetireObstacle(parent));
        simulation.Submit(new NameSuccessorCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, CharacterId = heirId });
        simulation.Step();
        Assert.Null(world.RetireObstacle(parent));

        // What the elder was: a grudge, a name, a best ability, a marked temper.
        Character foe = world.People.First(p => p.IsAlive && p.Id != parent.Id && p.Id != heirId && p.Post == CharacterPost.General);
        parent.Nemesis = foe.Id;
        heir.Nemesis = -1;
        parent.Fame = 80;
        parent.Silver = 100;
        world.DailyOf(parent.Id)!.Rations = 4;
        int best = Enumerable.Range(0, Character.AbilityCount).OrderByDescending(a => parent.Get((Ability)a)).ThenBy(a => a).First();
        heir.Aptitudes[best] = 5;
        int heirFame = heir.Fame;
        int heirSilver = heir.Silver;

        RetirementQuote quote = Assert.IsType<RetirementQuote>(world.QuoteRetirement(parent));
        Assert.Equal(heirId, quote.Successor);
        Assert.Equal(50, quote.Silver);
        Assert.Equal(2, quote.Rations);
        parent.Silver += 10;
        simulation.Submit(new RetireCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Expected = quote });
        simulation.Step();
        Assert.True(world.IsHero(parent.Id));
        Assert.False(world.IsHero(heirId));
        Assert.Equal(110, parent.Silver);
        parent.Silver = 100;

        simulation.Submit(new RetireCommand { Tick = world.Tick, PlayerId = player, Sequence = 3, Expected = quote });
        simulation.Step();
        Assert.True(parent.IsAlive);
        Assert.False(world.IsHero(parent.Id));
        Assert.True(world.IsHero(heirId));
        Assert.Equal(50, parent.Silver);
        Assert.Equal(heirSilver + 50, heir.Silver);
        Assert.Equal(2, world.DailyOf(heirId)!.Rations);
        Assert.Equal(foe.Id, heir.Nemesis);
        Assert.Equal(CampaignWorld.InheritedGrudge, heir.RelationWith(foe.Id));
        Assert.Equal(6, heir.Aptitudes[best]);
        Assert.InRange(heir.Fame, heirFame + 20, heirFame + 25);
        Assert.Equal(2, world.GenerationOf(heirId));
        List<LineageEntry> line = world.LineOf(heirId);
        Assert.Equal(2, line.Count);
        Assert.Equal(parent.Id, line[0].Hero);
        Assert.Equal(world.Day, line[0].ToDay);
        Assert.Equal(LineagePassing.Retired, line[1].How);
        Assert.Contains(heir.Deeds, d => d.Kind == DeedKind.TookUpStory && d.Subject == parent.Id);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HeroRetired && e.CharacterA == heirId && e.CharacterB == parent.Id);
        CampaignEvent inherited = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.StoryInherited && e.CharacterA == heirId);
        Assert.Equal(2, inherited.Value);
        Assert.Equal(CampaignWorld.InheritedNemesis | CampaignWorld.InheritedTalent | CampaignWorld.InheritedFame
            | CampaignWorld.InheritedTravelNotes, inherited.Amount & ~CampaignWorld.InheritedTemper);

        // Nobody plays the elder now, so they cannot retire again; the save keeps the line.
        Assert.Equal("heir", world.RetireObstacle(heir));
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 52, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(2, copy.GenerationOf(heirId));
        Assert.Equal(line, copy.LineOf(heirId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TravelNotesSurviveSuccessionWhileTheTeaHouseStillNeedsAnIntroduction(bool retire)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 52, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        Character parent = world.People.First(person => person.IsAlive
            && person.Post is not (CharacterPost.Child or CharacterPost.Prisoner or CharacterPost.Ruler)
            && person.IsAdultAt(world.Day, world.DaysPerYear)
            && world.People.Any(child => child.IsAlive && (child.Father == person.Id || child.Mother == person.Id)
                && child.IsAdultAt(world.Day, world.DaysPerYear) && child.Post != CharacterPost.Child));
        int player = CampaignWorld.HeroPlayerId(parent.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = parent.Id, Needs = true }]);
        int heirId = world.HeirOf(parent);
        Character heir = world.CharacterById(heirId)!;
        heir.Faction = heir.Army = heir.TravelTo = -1;
        heir.Post = CharacterPost.Drifter;
        heir.Region = parent.Region;

        int origin = parent.Region;
        int wellRegion = world.TravelLinksOf(origin).First(region => world.IsRoad(origin, region) && world.HasTown(region));
        int teaRegion = world.LandRegions.First(region => region != origin && region != wellRegion && world.HasTown(region));
        var well = new RoadRestStop(wellRegion, RoadRestStopKind.PublicWell);
        var tea = new RoadRestStop(teaRegion, RoadRestStopKind.TeaHouse);
        Explorer map = world.ExplorerOf(parent.Id)!;
        map.Regions[wellRegion] = map.Regions[teaRegion] = RegionKnowledge.Visited;
        map.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopArranged, wellRegion, -1, (int)RoadRestArrangement.WellSupplies));
        map.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopArranged, teaRegion, -1, (int)RoadRestArrangement.TeaWelcome));
        map.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopUsed, wellRegion, 1, (int)well.Kind));
        map.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadDirectionsDiscussed, wellRegion, -1, 0));

        if (retire)
        {
            world.Advance([new NameSuccessorCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, CharacterId = heirId }]);
            RetirementQuote quote = Assert.IsType<RetirementQuote>(world.QuoteRetirement(parent));
            world.Advance([new RetireCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Expected = quote }]);
        }
        else
        {
            world.Die(parent, world.Day, CampaignEventKind.CharacterDied, parent.Faction);
        }
        Assert.True(world.IsHero(heirId));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.StoryInherited
            && (e.Amount & CampaignWorld.InheritedTravelNotes) != 0);
        Assert.Equal(RegionKnowledge.Visited, map.Regions[wellRegion]);
        Explorer inherited = world.ExplorerOf(heirId)!;
        Assert.Equal(RegionKnowledge.Known, inherited.Regions[wellRegion]);
        Assert.Equal(RegionKnowledge.Known, inherited.Regions[teaRegion]);
        Assert.DoesNotContain(inherited.Journal, e => e.Kind == JournalKind.RoadDirectionsDiscussed);
        Assert.NotEmpty(world.RoadItineraries(heir, wellRegion));
        Assert.Contains(well, world.KnownRoadRestStops(heir));
        Assert.Contains(tea, world.KnownRoadRestStops(heir));
        Assert.Equal(RoadRestArrangement.WellSupplies, world.RoadRestArrangementAt(heir, well));
        Assert.Equal(RoadRestArrangement.None, world.RoadRestArrangementAt(heir, tea));
        Assert.Equal(parent.Id, world.InheritedTeaWelcomeFrom(heir, tea));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        world = restored;
        heir = world.CharacterById(heirId)!;
        int successorPlayer = CampaignWorld.HeroPlayerId(heirId);
        DailyRecord daily = world.DailyOf(heirId)!;
        daily.Fatigue = 60;
        PlaceAt(well);
        JournalEntry visit = map.Journal.Single(note => note.Kind == JournalKind.RoadRestStopUsed && note.Region == wellRegion);
        Assert.Equal(visit.Day + world.RoadRestBenefitsAt(heir, well).ReuseDays, world.RoadRestStopAvailableDay(heir, well));
        Assert.False(world.CanRestAtRoadStop(heir, well));
        RenewWelcome();
        Assert.Equal(RoadRestArrangement.None, world.RoadRestArrangementAt(heir, tea));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.RoadRestWelcomeRenewed);

        PlaceAt(tea);
        Assert.True(world.CanRenewTeaWelcome(heir, tea));
        int start = world.Tick;
        RenewWelcome();
        Assert.Equal(RoadRestArrangement.TeaWelcome, world.RoadRestArrangementAt(heir, tea));
        Assert.False(world.CanRenewTeaWelcome(heir, tea));
        Assert.False(world.CanRestAtRoadStop(heir, tea));
        Assert.Equal(start + CampaignWorld.TicksPerHour, world.LifeOf(heirId)!.BusyUntil);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RoadRestWelcomeRenewed && e.CharacterB == parent.Id);
        while (world.Tick < start + CampaignWorld.TicksPerHour)
            world.Advance([]);
        heir.Stress = 20;
        world.Advance([new RestAtRoadStopCommand
        {
            Tick = world.Tick, PlayerId = successorPlayer, Sequence = world.Tick, Stop = tea,
        }]);
        Assert.Equal(16, heir.Stress);
        WorldInvariants.Check(world, world.Day);

        int nextWellDay = visit.Day + world.RoadRestBenefitsAt(heir, well).ReuseDays;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, nextWellDay * CampaignWorld.TicksPerDay);
        PlaceAt(well);
        daily.Fatigue = 60;
        daily.Rations = 0;
        Assert.Null(world.RoadRestStopAvailableDay(heir, well));
        Assert.True(world.CanRestAtRoadStop(heir, well));
        world.Advance([new RestAtRoadStopCommand
        {
            Tick = world.Tick, PlayerId = successorPlayer, Sequence = world.Tick, Stop = well,
        }]);
        Assert.Equal(1, daily.Rations);

        void PlaceAt(RoadRestStop stop) => heir.Region = stop.Region;
        void RenewWelcome() => world.Advance([new RenewTeaWelcomeCommand
        {
            Tick = world.Tick, PlayerId = successorPlayer, Sequence = world.Tick, Stop = tea,
        }]);
    }

    private static ulong Run(out int heirId)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 52, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;

        // A grown person with a grown child, the eldest of whom is the heir.
        Character? parent = null;
        foreach (Character person in world.People)
        {
            if (person.IsAlive && person.Post is not (CharacterPost.Child or CharacterPost.Prisoner or CharacterPost.Ruler) && person.IsAdultAt(world.Day, world.DaysPerYear)
                && world.People.Any(c => c.IsAlive && (c.Father == person.Id || c.Mother == person.Id) && c.IsAdultAt(world.Day, world.DaysPerYear) && c.Post != CharacterPost.Child))
            {
                parent = person;
                break;
            }
        }

        Assert.NotNull(parent);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(parent!.Id), Sequence = 0, CharacterId = parent.Id, Needs = true });
        simulation.Step();
        parent.Silver = 77;
        world.DailyOf(parent.Id)!.Rations = 3;
        heirId = world.HeirOf(parent);
        Assert.True(heirId >= 0, "no heir found");
        Character heir = world.CharacterById(heirId)!;
        Assert.True(heir.Father == parent.Id || heir.Mother == parent.Id, "the heir is not a child of the hero");
        foreach (Character child in world.People)
        {
            if (child.IsAlive && (child.Father == parent.Id || child.Mother == parent.Id) && child.IsAdultAt(world.Day, world.DaysPerYear) && child.Post != CharacterPost.Child)
            {
                Assert.True(child.BirthDay >= heir.BirthDay, "a younger child was chosen over an elder");
            }
        }

        // A companion of the hero's goes over to the heir with the story.
        Character companion = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != parent.Id && p.Id != heir.Id && p.IsAdultAt(world.Day, world.DaysPerYear));
        companion.Post = CharacterPost.Companion;
        companion.Follows = parent.Id;
        companion.Loyalty = 50;

        int heirSilver = heir.Silver;
        int home = world.DailyOf(parent.Id)!.Home;
        world.Die(parent, world.Day, CampaignEventKind.CharacterDied, parent.Faction);
        Assert.False(world.IsHero(parent.Id));
        Assert.True(world.IsHero(heir.Id));
        Assert.Equal(heirSilver + 77, heir.Silver);
        Assert.Equal(0, parent.Silver);
        DailyRecord days = world.DailyOf(heir.Id)!;
        Assert.Equal(home, days.Home);
        Assert.Equal(3, days.Rations);
        Assert.Equal(heir.Id, companion.Follows);
        Assert.Equal(CharacterPost.Companion, companion.Post);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HeirSucceeded && e.CharacterA == heir.Id && e.CharacterB == parent.Id && e.Amount == 1);

        // The heir lives the daily life from here and the world keeps its shape.
        for (int i = 0; i < CampaignWorld.TicksPerDay * 3; i++)
        {
            simulation.Step();
        }

        Assert.True(days.Meals + days.Nights > 0, "the heir neither ate nor slept");
        WorldInvariants.Check(world, world.Day);
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
