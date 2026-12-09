using System.Reflection;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

public sealed class CampaignHouseConnectionTests(ITestOutputHelper output)
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData(51UL, true)]
    [InlineData(79UL, false)]
    public void CourtChoicesReachTheNextGenerationAtInheritanceAndInFaith(ulong seed, bool favor)
    {
        CampaignSetup setup = Border(seed);
        CampaignWorld world = CampaignWorld.Create(setup);
        Character lord = world.RulerOf(0)!;
        Character ancestor = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Post == CharacterPost.Courtier
            && p.Sex == Sex.Female && p.House != lord.House);
        Character father = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Post == CharacterPost.Courtier
            && p.Sex == Sex.Male && p.House != lord.House && p.House != ancestor.House);
        RememberThroughChoice(world, ancestor, lord, favor);
        var direct = Assert.IsType<HouseConnection>(world.HouseConnectionOf(ancestor, lord));
        Assert.Equal(favor ? 10 : -10, direct.Regard);

        int seat = world.CapitalOf(0);
        var child = (Character)Call(world, "NewChild", father, ancestor, -18 * world.DaysPerYear, 0, seat)!;
        Assert.NotEqual(ancestor.House, child.House);
        Assert.Equal(favor ? 7 : -7, world.HouseConnectionOf(child, lord)!.Value.Regard);
        Assert.Null(world.HouseConnectionOf(father, lord));
        HouseTieRecord inheritedTie = Assert.Single(world.HouseTiesOf(child));
        Assert.Equal(HouseTieBranch.Mother, inheritedTie.Branch);
        Assert.Equal(lord.House, inheritedTie.OtherHouse);
        Assert.Equal(direct with { Regard = favor ? 7 : -7 }, inheritedTie.Connection);
        Assert.Empty(world.HouseTiesOf(father));

        int land = Enumerable.Range(0, world.RegionCount).First(i => i != seat && world.Regions[i].Owner == 0);
        ancestor.Fief = land;
        world.HouseOf(ancestor)!.Heir = child.Id;
        world.Die(ancestor, world.Day, CampaignEventKind.CharacterDied, ancestor.Faction);
        Assert.Equal(land, child.Fief);
        CampaignEvent inheritance = Assert.Single(world.Events, e => e.HouseEcho is { Kind: HouseEcho.Inheritance }
            && e.CharacterA == lord.Id && e.CharacterB == child.Id);
        Assert.True(inheritance.HouseEcho!.Value.ReachedAChild);
        Assert.Equal(favor ? 3 : -3, lord.RelationWith(child.Id));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        lord = restored.CharacterById(lord.Id)!;
        child = restored.CharacterById(child.Id)!;
        Assert.Equal(favor ? 7 : -7, restored.HouseConnectionOf(child, lord)!.Value.Regard);
        Assert.Equal(inheritedTie, Assert.Single(restored.HouseTiesOf(child)));

        restored.ForceFaith(lord, restored.FaithIndexOf(ContentId.Parse("core:faith/first_light")));
        restored.ForceFaith(child, restored.FaithIndexOf(ContentId.Parse("core:faith/mandate")));
        Call(restored, "EnsureSouls");
        Soul soul = restored.SoulOf(child.Id)!;
        soul.Tempered = true;
        soul.Facets[(int)Facet.Piety] = 70;
        soul.Facets[(int)Facet.Compassion] = 20;
        int loyalty = child.Loyalty;
        Call(restored, "FaithTickStep");
        Assert.Equal(loyalty + (favor ? 3 : -6), child.Loyalty);
        Assert.Contains(restored.Events, e => e.CharacterA == child.Id && e.CharacterB == lord.Id
            && e.HouseEcho is { Kind: HouseEcho.Faith, ReachedAChild: true });
        child = ReloadWithRecentEcho(restored, setup, child, out restored);
        Call(restored, "FaithTickStep");
        Assert.DoesNotContain(restored.Events, e => e.CharacterA == child.Id && e.HouseEcho?.Kind == HouseEcho.Faith);
    }

    [Theory]
    [InlineData(61UL, false)]
    [InlineData(79UL, true)]
    public void AChildCarriesTheRitesChoiceThroughTheOtherParentsHouse(ulong seed, bool ownArmyOnly)
    {
        CampaignSetup setup = Border(seed);
        CampaignWorld world = CampaignWorld.Create(setup);
        Army army = world.Armies.First(item => item.Faction == 0 && item.Node >= 0
            && world.CharacterById(item.General) is { House: >= 0 });
        Character patron = world.CharacterById(army.General)!;
        int region = army.Node;
        int abroad = world.CapitalOf(1);
        Character mourner = world.People.First(person => person.IsAlive && person.Faction == 1
            && person.Post == CharacterPost.Courtier && person.Sex == Sex.Female && person.House >= 0
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        Character father = world.People.First(person => person.IsAlive && person.Faction == 1
            && person.Post == CharacterPost.Courtier && person.Sex == Sex.Male && person.House >= 0 && person.House != mourner.House);
        mourner.Region = region;
        mourner.TravelTo = -1;
        father.Region = abroad;
        int birth = -18 * world.DaysPerYear;
        var fallen = (Character)Call(world, "NewChild", father, mourner, birth, 1, region)!;
        var heir = (Character)Call(world, "NewChild", father, mourner, birth, 1, abroad)!;
        Assert.NotEqual(mourner.House, heir.House);
        Call(world, "EnsureSouls");
        world.Die(fallen, world.Day, CampaignEventKind.CharacterFell, fallen.Faction);
        Assert.Contains(new MemorialWitness(mourner.Id, fallen.Id, !ownArmyOnly, Family: true),
            world.MemorialWitnesses(patron, ownArmyOnly));
        Army foe = world.Armies.First(item => item.Faction == 1 && item.IsAlive);
        Haunt();
        int rite = world.RitesAt(region)[0];
        patron.Silver = 500;
        world.Advance([new MournFieldCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(patron.Id), Sequence = 1,
            ExpectedRegion = region, Rite = rite, OwnArmyOnly = ownArmyOnly,
        }]);

        Assert.Null(world.RememberedMemorial(heir.Id, patron.Id));
        var memorial = new HouseMemorial(mourner.Id, fallen.Id, region, !ownArmyOnly);
        Assert.Equal(memorial, world.InheritedMemorialFor(heir, patron));
        HouseTieRecord inherited = Assert.Single(world.HouseTiesOf(heir));
        Assert.Equal(HouseTieBranch.Mother, inherited.Branch);
        Assert.Equal(ownArmyOnly ? -7 : 6, inherited.Connection.Regard);
        Assert.Equal(memorial, inherited.Connection.Memorial);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(inherited, Assert.Single(restored.HouseTiesOf(restored.CharacterById(heir.Id)!)));
        Assert.Equal(memorial, restored.InheritedMemorialFor(restored.CharacterById(heir.Id)!, restored.CharacterById(patron.Id)!));

        if (ownArmyOnly)
        {
            Haunt();
            world.LayDeadToRest(patron, rite);
            Assert.Equal(6, world.HouseConnectionOf(heir, patron)?.Regard);
            Assert.Equal(memorial with { Included = true }, world.InheritedMemorialFor(heir, patron));
        }

        void Haunt()
        {
            while (!world.IsHaunted(region))
                world.HauntAfterBattle(foe, region);
        }
    }

    [Theory]
    [InlineData(61UL, false)]
    [InlineData(79UL, false)]
    [InlineData(127UL, true)]
    public void AFamilyThatMissedTheRiteCanPassItsNewsDownTheMaternalLine(ulong seed, bool priorOmission)
    {
        CampaignSetup setup = Border(seed);
        CampaignWorld world = CampaignWorld.Create(setup);
        Army army = world.Armies.First(item => item.Faction == 0 && item.Node >= 0
            && world.CharacterById(item.General) is { House: >= 0 });
        Character patron = world.CharacterById(army.General)!;
        int field = army.Node;
        int nearby = world.LinksOf(field).First(town => world.HasTown(town) && world.IsRoad(field, town));
        int otherTown = world.LandRegions.First(town => town != field && town != nearby && world.HasTown(town));
        Character mother = world.People.First(person => person.IsAlive && person.Faction == 1
            && person.Post == CharacterPost.Courtier && person.Sex == Sex.Female && person.House >= 0);
        Character father = world.People.First(person => person.IsAlive && person.Faction == 1
            && person.Post == CharacterPost.Courtier && person.Sex == Sex.Male && person.House >= 0 && person.House != mother.House);
        mother.Region = nearby;
        father.Region = otherTown;
        int birth = -18 * world.DaysPerYear;
        var fallen = (Character)Call(world, "NewChild", father, mother, birth, 1, field)!;
        var heir = (Character)Call(world, "NewChild", father, mother, birth, 1, otherTown)!;
        Call(world, "EnsureSouls");
        world.Die(fallen, world.Day, CampaignEventKind.CharacterFell, fallen.Faction);
        Army foe = world.Armies.First(item => item.Faction == 1 && item.IsAlive);
        patron.Silver = 500;
        var record = new HouseMemorial(mother.Id, fallen.Id, field, Included: true);
        if (priorOmission)
        {
            Call(world, "RememberHouseDeed", patron, mother, 13);
            mother.Region = field;
            MakeFieldRestless();
            world.LayDeadToRest(patron, world.RitesAt(field)[0], ownArmyOnly: true);
            Assert.Equal(MemoryKind.PassedOverMyFallen, world.RememberedMemorial(mother.Id, patron.Id)?.Kind);
            mother.Region = nearby;
        }

        Assert.DoesNotContain(world.MemorialWitnesses(patron, ownArmyOnly: false), witness => witness.Person == mother.Id);
        MakeFieldRestless();
        world.LayDeadToRest(patron, world.RitesAt(field)[0]);
        Assert.Equal(priorOmission ? (HouseMemorial?)(record with { Included = false }) : null,
            world.InheritedMemorialFor(heir, patron));
        Assert.Equal(priorOmission ? MemoryKind.PassedOverMyFallen : (MemoryKind?)null,
            world.RememberedMemorial(mother.Id, patron.Id)?.Kind);
        Rumour news = Assert.Single(world.RumoursHeardAt(field), item => item.Kind == RumourKind.SharedMemorial);
        Call(world, "TellRumour", news, nearby);
        Assert.Equal(MemoryKind.HeardMyFallenHonored, world.RememberedMemorial(mother.Id, patron.Id)?.Kind);
        Assert.Null(world.RememberedMemorial(heir.Id, patron.Id));
        Assert.Equal(record, world.InheritedMemorialFor(heir, patron));
        Assert.Equal(priorOmission ? 15 : 6, world.HouseConnectionOf(heir, patron)?.Regard);

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(record, restored.InheritedMemorialFor(restored.CharacterById(heir.Id)!, restored.CharacterById(patron.Id)!));
        Rumour reloadedNews = Assert.Single(restored.RumoursHeardAt(field), item => item.Kind == RumourKind.SharedMemorial);
        Call(restored, "TellRumour", reloadedNews, nearby);
        Assert.Equal(Hash(world), Hash(restored));

        void MakeFieldRestless()
        {
            while (!world.IsHaunted(field))
                world.HauntAfterBattle(foe, field);
        }
    }

    [Fact]
    public void AChildCanKeepTheirMothersBeliefWhenTheRulerConverts()
    {
        CampaignWorld world = CampaignWorld.Create(Border(51));
        Character lord = world.RulerOf(0)!;
        Character mother = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Post == CharacterPost.Courtier
            && p.Sex == Sex.Female && p.House != lord.House);
        // The favor was between the mother and the ruler. The child shares the ruler's house and the mother's rites.
        RememberThroughChoice(world, mother, lord, favor: true);
        int seat = world.CapitalOf(0);
        var child = (Character)Call(world, "NewChild", lord, mother, -18 * world.DaysPerYear, 0, seat)!;
        var sibling = (Character)Call(world, "NewChild", lord, mother, -17 * world.DaysPerYear, 0, seat)!;
        Assert.Equal(lord.House, child.House);
        Assert.Null(world.HouseConnectionOf(child, sibling));
        Assert.Equal(7, world.HouseConnectionOf(child, lord)!.Value.Regard);
        Call(world, "EnsureSouls");
        var original = ContentId.Parse("core:faith/mandate");
        var adoption = ContentId.Parse("core:faith/first_light");
        int originalFaith = world.FaithIndexOf(original);
        world.ForceFaith(lord, originalFaith);
        world.ForceFaith(child, originalFaith);
        world.ForceFaith(sibling, originalFaith);
        world.AddPiety(lord, 1000);

        world.Advance([new AdoptFaithCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Faith = adoption }]);

        Assert.Equal(world.FaithIndexOf(adoption), world.FaithOf(lord));
        Assert.Equal(originalFaith, world.FaithOf(child));
        Assert.Contains(world.Events, e => e.CharacterA == child.Id && e.CharacterB == lord.Id
            && e.HouseEcho is { Kind: HouseEcho.Faith, ReachedAChild: true });
    }

    [Theory]
    [InlineData(61UL, true)]
    [InlineData(104UL, false)]
    public void ChildrenOfTwoHousesCanMarryOrReopenAFeud(ulong seed, bool favor)
    {
        CampaignWorld world = CampaignWorld.Create(Border(seed));
        Character ancestor = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Courtier && p.Sex == Sex.Male && p.Faction == 0);
        Character peer = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Courtier && p.Sex == Sex.Male && p.Faction == 1);
        Character mother = world.People.First(p => p.IsAlive && p.Sex == Sex.Female && p.Faction == 0);
        Character otherMother = world.People.First(p => p.IsAlive && p.Sex == Sex.Female && p.Faction == 1);
        int seat = world.CapitalOf(0);
        Character a = (Character)Call(world, "NewChild", ancestor, mother, -18 * world.DaysPerYear, 0, seat)!;
        Character b;
        do
        {
            b = (Character)Call(world, "NewChild", peer, otherMother, -18 * world.DaysPerYear, 0, seat)!;
            if (a.Sex == b.Sex) b.Faction = 1;
        } while (a.Sex == b.Sex);
        Call(world, "EnsureSouls");
        RememberThroughChoice(world, ancestor, peer, favor);
        foreach (Character p in world.People.Where(p => p.Faction == 0 && p.Id != a.Id && p.Id != b.Id && p.Post != CharacterPost.Ruler))
        {
            p.Faction = 1;
        }

        for (int i = 0; i < 5000 && a.Spouse < 0 && !world.Events.Any(e => e.HouseEcho?.Kind == HouseEcho.MarriageRefused); i++)
        {
            Call(world, "Courtship", a, world.Day);
        }

        if (favor)
        {
            Assert.Equal(b.Id, a.Spouse);
        }
        else
        {
            Assert.Equal(-1, a.Spouse);
            Assert.Contains(world.Events, e => e.CharacterA == a.Id && e.CharacterB == b.Id
                && e.HouseEcho is { Kind: HouseEcho.MarriageRefused, ReachedAChild: true });
            a.ChangeRelation(b.Id, 35);
            b.ChangeRelation(a.Id, 35);
            for (int i = 0; i < 5000 && a.Spouse < 0; i++)
            {
                Call(world, "Courtship", a, world.Day);
            }

            Assert.Equal(b.Id, a.Spouse);
            Assert.Equal(-6, world.HouseConnectionOf(a, b)!.Value.Regard);
        }

        Assert.Contains(world.Events, e => e.CharacterA == a.Id && e.CharacterB == b.Id
            && e.HouseEcho is { Kind: HouseEcho.Marriage, ReachedAChild: true });
    }

    [Theory]
    [InlineData(719UL, false)]
    [InlineData(853UL, true)]
    public void TwentyYearsOfCourtLifeCarryAutonomousConnections(ulong seed, bool islands)
    {
        CampaignSetup setup = islands
            ? CampaignSetup.FromScenario(Content.Value, CampaignSetup.DefaultScenario, seed)
            : Border(seed);
        CampaignWorld world = CampaignWorld.Create(setup);
        var outcomes = new Dictionary<HouseEcho, int>();
        int inherited = 0;
        int years = 20;
        for (int day = 1; day <= years * world.DaysPerYear; day++)
        {
            typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, day * CampaignWorld.TicksPerDay);
            // This fixture skips the ordinary ticks between days; settle due journeys first.
            Call(world, "TravellersStep");
            world.PeopleDaily(day);
            Call(world, "CourtEventsDaily");
            Call(world, "ChainsDaily");
            Call(world, "EnsureSouls");
            Call(world, "Meetings");
            Call(world, "FaithDaily");

            // Clear travel for anyone whose daily decisions changed their eligibility to ride.
            Call(world, "TravellersStep");
            foreach (CampaignEvent item in world.Events)
            {
                if (item.HouseEcho is { } echo)
                {
                    outcomes[echo.Kind] = outcomes.GetValueOrDefault(echo.Kind) + 1;
                    inherited += echo.ReachedAChild ? 1 : 0;
                }
            }

            world.ClearEvents();
            if (day % (4 * world.DaysPerYear) == 0)
            {
                WorldInvariants.Check(world, day);
                var writer = new SimWriter();
                world.Save(writer);
                CampaignWorld resumed = CampaignWorld.Create(setup);
                resumed.Load(new SimReader(writer.WrittenMemory));
                Assert.Equal(Hash(world), Hash(resumed));
                world = resumed;
            }
        }

        output.WriteLine($"Seed {seed}, {world.Day} days, {world.People.Count} people. {string.Join(", ", outcomes.Select(x => $"{x.Key}: {x.Value}"))}. Reached a child: {inherited}.");
        Assert.True(outcomes.GetValueOrDefault(HouseEcho.Inheritance) > 0);
        if (islands)
        {
            Assert.True(outcomes.GetValueOrDefault(HouseEcho.Marriage) > 0);
            Assert.True(inherited > 0);
        }
    }

    private static Character ReloadWithRecentEcho(CampaignWorld world, CampaignSetup setup, Character child, out CampaignWorld restored)
    {
        // A busy conversation log cannot make the same religious dispute happen twice in one season.
        Soul soul = world.SoulOf(child.Id)!;
        for (int i = 0; i < Soul.MaxMemories; i++)
        {
            soul.Remember(new Memory(world.Day, MemoryKind.Met, -1, child.Region, 0));
        }

        var writer = new SimWriter();
        world.Save(writer);
        restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        return restored.CharacterById(child.Id)!;
    }

    private static CampaignSetup Border(ulong seed) => CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon);

    private static void RememberThroughChoice(CampaignWorld world, Character subject, Character other, bool favor)
    {
        subject.TraitA = favor ? CharacterTrait.Scholarly : CharacterTrait.Cruel;
        subject.TraitB = favor ? CharacterTrait.Charming : CharacterTrait.Stubborn;
        ContentId id = ContentId.Parse(favor ? "core:event/old_friend" : "core:event/slander");
        world.FireChainStep(Content.Value.GetCourtEvent(id), subject,
            new ScheduledCourtEvent(id, subject.Id, other.Id, subject.Faction, world.Day));
    }

    private static object? Call(CampaignWorld world, string method, params object[] args) =>
        typeof(CampaignWorld).GetMethod(method, Private)!.Invoke(world, args);

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        hash.Add(world.Tick);
        world.WriteHash(hash);
        return hash.Finish();
    }
}
