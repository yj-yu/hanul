using System.Reflection;
using Hanul.Shared.Actions;
using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

public sealed class CampaignHouseMatterTests(ITestOutputHelper output)
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData(51UL, true, true)]
    [InlineData(79UL, false, true)]
    [InlineData(173UL, false, false)]
    public void ADescendantCanRaiseTheOldStoryInPersonAndReceiveTheActualAnswer(ulong seed, bool favor, bool consent)
    {
        var (setup, world, hero, other) = LocalStory(seed, favor);
        Assert.Null(world.HouseMeetingProspect(hero, other));
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        int heroId = hero.Id, otherId = other.Id;
        ActionEntry entry = ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot))
            .Entries.Single(option => option.Key == "core:action/discuss_house_tie");
        bool Offered() => ActionAdvisor.Offered(new ActionContext { World = world, HeroMode = true, Actor = hero, Person = other }, entry);
        void Ask() => world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Other = other.Id,
        }]);

        Assert.True(Offered());
        var prospect = world.HouseMeetingProspect(hero, other);
        Assert.Equal(favor ? "house_favor" : "house_feud", prospect?.Kind);
        int home = other.Region;
        other.Region = world.LinksOf(home).First();
        other.TravelTo = home;
        other.ArriveTick = world.Tick + 200;
        Assert.Equal(prospect, world.HouseMeetingProspect(hero, other));
        Assert.False(Offered());
        Ask();
        Assert.DoesNotContain(world.PendingCourtEvents, pending => pending.Subject == heroId);
        other.Region = home;
        other.TravelTo = other.ArriveTick = -1;

        Assert.True(Offered());
        Ask();
        PendingCourtEvent meeting = Assert.Single(world.PendingCourtEvents, pending => pending.Subject == heroId);
        Assert.Equal(otherId, meeting.Other);
        Assert.Equal(favor ? "house_favor" : "house_feud", world.Content.GetCourtEvent(meeting.EventId).Other);
        Assert.False(Offered());
        Ask();
        Assert.Equal(meeting, Assert.Single(world.PendingCourtEvents, pending => pending.Subject == heroId));

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        other = world.CharacterById(otherId)!;
        Assert.Equal(hero.Mother, world.HouseConnectionForMeeting(meeting.Id) is { } tie
            ? new[] { tie.WitnessA, tie.WitnessB }.Single(witness => witness != other.Id) : -1);
        other.ChangeRelation(hero.Id, consent ? 100 : -100);
        Answer(world, meeting, CircuitPlayer(hero), favor ? CourtEffectKind.HousePact : CourtEffectKind.HouseReconciliation);

        HouseEcho expected = favor ? HouseEcho.Pact : consent ? HouseEcho.Reconciliation : HouseEcho.ReconciliationRefused;
        Assert.Contains(world.Events, e => e.CharacterA == heroId && e.CharacterB == otherId
            && e.HouseEcho is { } result && result.Kind == expected && result.CourtEvent == meeting.Id && result.ReachedAChild);
        Assert.Equal(favor || !consent, world.HouseConnectionOf(hero, other).HasValue);
        Assert.Null(world.HouseMeetingProspect(hero, other));
        Assert.False(Offered());
    }

    [Theory]
    [InlineData(79UL, true, true)]
    [InlineData(173UL, false, false)]
    public void TheGrandparentsHouseCanStillArrangeAPactOrEndAFeud(ulong seed, bool favor, bool automatic)
    {
        var (setup, world, parent, other) = LocalStory(seed, favor);
        Character witness = world.CharacterById(parent.Mother)!;
        SetDay(world, world.DaysPerYear / 8 + 1);
        Call(world, "RememberHouseDeed", witness, other, favor ? 8 : -8);
        Character spouse = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Courtier
            && person.Sex != parent.Sex && person.Id != parent.Father && person.Id != witness.Id
            && person.House != parent.House && person.House != witness.House && person.House != other.House);
        Character heir = parent.Sex == Sex.Male ? Child(world, parent, spouse) : Child(world, spouse, parent);
        heir.Post = CharacterPost.Drifter;
        heir.Faction = -1;
        parent.Region = world.LinksOf(heir.Region).First();
        Assert.NotEqual(witness.House, heir.House);
        Assert.NotEqual(witness.House, parent.House);

        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(heir), Sequence = 0, CharacterId = heir.Id,
        }]);
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        HouseTieRecord legacy = Assert.Single(world.HouseTiesOf(heir));
        Assert.Equal(HouseTieBranch.Grandparent, legacy.Branch);
        Assert.Equal(witness.Id, new[] { legacy.Connection.WitnessA, legacy.Connection.WitnessB }.Single(id => id != other.Id));
        Assert.Equal(favor ? 9 : -9, legacy.Connection.Regard);
        Assert.Equal(legacy.Connection, world.HouseConnectionOf(heir, other));

        string topic = favor ? "house_favor" : "house_feud";
        Assert.Equal(topic, world.HouseMeetingWith(heir, other)?.Kind);
        world = Reload(world, setup);
        heir = world.CharacterById(heir.Id)!;
        other = world.CharacterById(other.Id)!;
        Assert.Equal(legacy, Assert.Single(world.HouseTiesOf(heir)));
        other.ChangeRelation(heir.Id, 100);
        Assert.Equal(topic, world.HouseMeetingWith(heir, other)?.Kind);
        PendingCourtEvent meeting;
        if (automatic)
        {
            // Only the two delegates are free to meet. Other relatives are on the road.
            int away = world.LinksOf(heir.Region).First();
            foreach (Character relative in world.People.Where(person => person.Id != heir.Id && person.Id != other.Id))
            {
                relative.TravelTo = away;
                relative.ArriveTick = world.Tick + 30 * CampaignWorld.TicksPerDay;
            }
            meeting = WaitFor(world, heir, topic);
        }
        else
        {
            world.Advance([new DiscussHouseTieCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(heir), Sequence = world.Tick, Other = other.Id,
            }]);
            meeting = Assert.Single(world.PendingCourtEvents, item => item.Subject == heir.Id);
        }
        Assert.Equal(topic, world.Content.GetCourtEvent(meeting.EventId).Other);
        Assert.Equal(other.Id, meeting.Other);
        Answer(world, meeting, CircuitPlayer(heir), favor ? CourtEffectKind.HousePact : CourtEffectKind.HouseReconciliation);
        Assert.Contains(world.Events, item => item.CharacterA == heir.Id && item.CharacterB == other.Id
            && item.HouseEcho is { ReachedAChild: true } echo && echo.Kind == (favor ? HouseEcho.Pact : HouseEcho.Reconciliation));
        if (favor)
            Assert.True(world.HousePactEndOf(heir, other) > world.Day);
        else
            Assert.Empty(world.HouseTiesOf(heir));
    }

    public enum PeaceMealGuest { None, Delegate, TrustedKin, AbsentKin, UntrustedKin, HostileKin }

    [Theory]
    [InlineData(51UL, PeaceMealGuest.None, false)]
    [InlineData(79UL, PeaceMealGuest.None, false)]
    [InlineData(173UL, PeaceMealGuest.None, false)]
    [InlineData(51UL, PeaceMealGuest.Delegate, true)]
    [InlineData(79UL, PeaceMealGuest.Delegate, true)]
    [InlineData(173UL, PeaceMealGuest.None, true)]
    [InlineData(51UL, PeaceMealGuest.TrustedKin, true)]
    [InlineData(79UL, PeaceMealGuest.TrustedKin, true)]
    [InlineData(51UL, PeaceMealGuest.AbsentKin, true)]
    [InlineData(79UL, PeaceMealGuest.UntrustedKin, true)]
    [InlineData(173UL, PeaceMealGuest.HostileKin, true)]
    public void DescendantsRememberAPeaceAfterReloadAndCanInvokeItWhenAnotherFeudBegins(
        ulong seed, PeaceMealGuest guestKind, bool resistant)
    {
        var (setup, world, hero, other) = LocalStory(seed, favor: false);
        Character founder = world.CharacterById(hero.Mother)!;
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        Assert.Empty(world.HousePeaceOf(hero));
        other.ChangeRelation(hero.Id, 100);
        Answer(world, Ask(world, hero, other), CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);

        HousePeace first = Assert.Single(world.HousePeaceOf(hero)).Peace;
        Assert.Contains(founder.Id, new[] { first.WitnessA, first.WitnessB });
        Assert.Equal((hero.Id, other.Id, hero.Region), (first.DelegateA, first.DelegateB, first.Region));
        Assert.Null(world.HouseConnectionOf(hero, other));

        Character parent = hero;
        Character spouse = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Courtier
            && person.Sex != parent.Sex && person.House != parent.House && person.House != founder.House && person.House != other.House);
        Character descendant = parent.Sex == Sex.Male ? Child(world, parent, spouse) : Child(world, spouse, parent);
        descendant.Post = CharacterPost.Drifter;
        descendant.Faction = -1;
        descendant.Region = first.Region;
        Assert.NotEqual(founder.House, descendant.House);
        HousePeaceRecord inherited = Assert.Single(world.HousePeaceOf(descendant));
        Assert.Equal(first, inherited.Peace);
        Assert.Equal(HouseTieBranch.Grandparent, inherited.Branch);
        Assert.Equal(first, Assert.Single(world.HousePeaceOf(other)).Peace);

        world = Reload(world, setup);
        hero = world.CharacterById(hero.Id)!;
        other = world.CharacterById(other.Id)!;
        founder = world.CharacterById(founder.Id)!;
        descendant = world.CharacterById(descendant.Id)!;
        Assert.Equal(first, Assert.Single(world.HousePeaceOf(descendant)).Peace);
        Assert.Equal(first, Assert.Single(world.HousePeaceOf(other)).Peace);
        Assert.Null(world.HouseConnectionOf(descendant, other));
        Assert.Equal((first, (int?)null), world.HousePeaceBetween(descendant, other));
        Assert.Equal(world.HousePeaceBetween(descendant, other), world.HousePeaceBetween(other, descendant));
        Assert.Null(world.HousePeaceBetween(descendant, hero));
        Assert.Null(world.HousePeaceBetween(descendant, descendant));

        SetDay(world, first.Day + 3 * world.DaysPerYear);
        hero.Region = world.LinksOf(first.Region).First();
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(descendant), Sequence = 0, CharacterId = descendant.Id,
        }]);
        int guestId = other.Id;
        if (guestKind is not (PeaceMealGuest.None or PeaceMealGuest.Delegate))
        {
            Character otherSpouse = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Courtier
                && person.Sex != other.Sex && person.House != descendant.House && person.House != founder.House
                && person.House != other.House);
            Character kin = other.Sex == Sex.Male ? Child(world, other, otherSpouse) : Child(world, otherSpouse, other);
            kin.Post = CharacterPost.Drifter;
            kin.Faction = -1;
            kin.Region = first.Region;
            guestId = kin.Id;
        }
        if (guestKind != PeaceMealGuest.None)
        {
            Character guest = world.CharacterById(guestId)!;
            descendant.Silver = 20;
            guest.ChangeRelation(descendant.Id, 20 - guest.RelationWith(descendant.Id));
            Call(world, "EnsureSouls");
            var meal = Assert.IsType<HousePeaceMeal>(world.QuoteHousePeaceMeal(descendant, guest));
            world.Advance([new ShareHousePeaceMealCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(descendant), Sequence = world.Tick, Meal = meal,
            }]);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SharedHousePeaceMeal && e.CharacterA == descendant.Id);
        }
        Call(world, "RememberHouseDeed", founder, other, -18);
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        world = Reload(world, setup);
        descendant = world.CharacterById(descendant.Id)!;
        other = world.CharacterById(other.Id)!;
        if (guestId != other.Id)
        {
            Character kin = world.CharacterById(guestId)!;
            int trust = guestKind == PeaceMealGuest.UntrustedKin ? 0 : 30;
            other.ChangeRelation(kin.Id, trust - other.RelationWith(kin.Id));
            if (guestKind == PeaceMealGuest.AbsentKin)
                kin.Region = world.LinksOf(first.Region).First();
            if (guestKind == PeaceMealGuest.HostileKin)
                kin.ChangeRelation(descendant.Id, -25 - kin.RelationWith(descendant.Id));
        }
        Assert.True(Assert.Single(world.HousePeaceOf(descendant)).FeudReturned);
        Assert.Equal((first, (int?)world.HouseConnectionOf(descendant, other)!.Value.Day), world.HousePeaceBetween(descendant, other));
        HouseConnection feud = Assert.IsType<HouseConnection>(world.HouseConnectionOf(descendant, other));
        Assert.Equal(-9, feud.Regard);
        Soul listener = world.SoulOf(other.Id)!;
        int disposition = (listener.FacetOf(Facet.Compassion) + listener.FacetOf(Facet.Temperance)) / 4;
        int marginWithoutPrecedent = resistant ? -9 : -3;
        other.ChangeRelation(descendant.Id, marginWithoutPrecedent - disposition - feud.Regard - 27 - other.RelationWith(descendant.Id));
        PendingCourtEvent renewed = Ask(world, descendant, other);
        Assert.Equal(first, world.HousePeacePrecedent(renewed));
        bool mealHelps = guestKind is PeaceMealGuest.Delegate or PeaceMealGuest.TrustedKin;
        Assert.Equal(mealHelps, world.HouseMealPrecedent(renewed).HasValue);
        if (guestKind == PeaceMealGuest.TrustedKin)
            Assert.Equal(guestId, world.HouseMealPrecedent(renewed)!.Value.Kin);
        Answer(world, renewed, CircuitPlayer(descendant), CourtEffectKind.HouseReconciliation);
        if (resistant && !mealHelps)
        {
            Assert.True(Assert.Single(world.HousePeaceOf(descendant)).FeudReturned);
            Assert.Equal(feud, world.HouseConnectionOf(descendant, other));
            return;
        }
        Assert.Null(world.HouseConnectionOf(descendant, other));
        HousePeaceRecord latest = Assert.Single(world.HousePeaceOf(descendant));
        Assert.False(latest.FeudReturned);
        Assert.Equal(descendant.Id, latest.Peace.DelegateA);
        Assert.True(latest.Peace.Day > first.Day);
        Assert.Equal((latest.Peace, (int?)null), world.HousePeaceBetween(descendant, other));

        static PendingCourtEvent Ask(CampaignWorld world, Character actor, Character other)
        {
            world.Advance([new DiscussHouseTieCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(actor), Sequence = world.Tick, Other = other.Id,
            }]);
            return Assert.Single(world.PendingCourtEvents, pending => pending.Subject == actor.Id && pending.Other == other.Id);
        }
    }

    [Theory]
    [InlineData(51UL, false, false, false, true)]
    [InlineData(79UL, true, false, false, false)]
    [InlineData(173UL, true, true, false, true)]
    [InlineData(112UL, false, true, true, false)]
    public void AnHonoredPeaceLetsAnHeirKeepAnOlderFaith(ulong seed, bool zealousRuler, bool shareMeal, bool renewFeud, bool protectedFaith)
    {
        var (setup, world, parent, lord) = LocalStory(seed, favor: false);
        Character founder = world.CharacterById(parent.Mother)!;
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        lord.ChangeRelation(parent.Id, 100);
        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(parent), Sequence = 0, Other = lord.Id,
        }]);
        Answer(world, Assert.Single(world.PendingCourtEvents, e => e.Subject == parent.Id),
            CircuitPlayer(parent), CourtEffectKind.HouseReconciliation);
        HousePeace peace = Assert.Single(world.HousePeaceOf(parent)).Peace;

        Character heir = Child(world, lord, founder);
        heir.Post = CharacterPost.Drifter;
        heir.Faction = -1;
        heir.Region = lord.Region = peace.Region;
        heir.Silver = 12;
        SetDay(world, peace.Day + 3 * world.DaysPerYear);
        world.Advance([]);
        Call(world, "EnsureSouls");
        // The heir shares the ruler's house and carries the reconciliation through their mother.
        Assert.Equal(lord.House, heir.House);
        Assert.Equal((peace, (int?)null), world.HousePeaceBetween(heir, lord));
        heir.ChangeRelation(lord.Id, 20 - heir.RelationWith(lord.Id));
        lord.ChangeRelation(heir.Id, 20 - lord.RelationWith(heir.Id));
        Soul heirSoul = world.SoulOf(heir.Id)!;
        heirSoul.Tempered = true;
        heirSoul.Facets[(int)Facet.Piety] = 0;
        heirSoul.Facets[(int)Facet.Compassion] = 100;
        Soul rulerSoul = world.SoulOf(lord.Id)!;
        rulerSoul.Tempered = true;
        rulerSoul.Facets[(int)Facet.Piety] = zealousRuler ? (sbyte)80 : (sbyte)0;

        if (shareMeal)
        {
            world.Meet(heir, lord, peace.Region, forced: false);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SharedHousePeaceMeal && e.CharacterA == heir.Id);
        }

        if (renewFeud)
            Call(world, "RememberHouseDeed", founder, lord, -18);

        heir.Post = CharacterPost.Courtier;
        heir.Faction = lord.Faction;
        var original = ContentId.Parse("core:faith/mandate");
        var adoption = ContentId.Parse("core:faith/first_light");
        int oldFaith = world.FaithIndexOf(original);
        int newFaith = world.FaithIndexOf(adoption);
        world.ForceFaith(lord, oldFaith);
        world.ForceFaith(heir, oldFaith);
        world.AddPiety(lord, 1000);
        Assert.Equal(protectedFaith ? 1 : 0, world.CountHousePeaceProtectionsAtConversion(lord, newFaith));

        world.Advance([new AdoptFaithCommand { Tick = world.Tick, PlayerId = lord.Faction, Sequence = 0, Faith = adoption }]);

        Assert.Equal(newFaith, world.FaithOf(lord));
        Assert.Equal(protectedFaith ? oldFaith : newFaith, world.FaithOf(heir));
        bool Protected(CampaignEvent e) => e.Kind == CampaignEventKind.HousePeaceHonoredInFaith && e.CharacterA == heir.Id;
        if (!protectedFaith)
        {
            Assert.DoesNotContain(world.Events, Protected);
            return;
        }

        var testimony = Assert.Single(world.Events, Protected);
        Assert.Equal((lord.Id, oldFaith, peace.Region), (testimony.CharacterB, testimony.Value, testimony.Amount));
        world = Reload(world, setup);
        heir = world.CharacterById(heir.Id)!;
        lord = world.CharacterById(lord.Id)!;
        heirSoul = world.SoulOf(heir.Id)!;
        Assert.Contains(heirSoul.Memories, m => m.Kind == MemoryKind.FaithKeptUnderHousePeace && m.Other == lord.Id);
        heirSoul.Facets[(int)Facet.Piety] = 80;
        int loyalty = heir.Loyalty;
        Call(world, "FaithTickStep");
        Assert.Equal(loyalty, heir.Loyalty);
        Assert.DoesNotContain(world.Events, Protected);
        lord.ChangeRelation(heir.Id, -1 - lord.RelationWith(heir.Id));
        Call(world, "FaithTickStep");
        Assert.Equal(loyalty - 1, heir.Loyalty);
    }

    [Theory]
    [InlineData(51UL, false, false)]
    [InlineData(79UL, true, false)]
    [InlineData(173UL, true, true)]
    public void InheritedPeaceEarnsSupportAtTheNextInheritance(ulong seed, bool shareMeal, bool renewFeud)
    {
        var (setup, world, parent, witness) = LocalStory(seed, favor: false);
        Character founder = world.CharacterById(parent.Mother)!;
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        witness.ChangeRelation(parent.Id, 100);
        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(parent), Sequence = 0, Other = witness.Id,
        }]);
        Answer(world, Assert.Single(world.PendingCourtEvents, item => item.Subject == parent.Id),
            CircuitPlayer(parent), CourtEffectKind.HouseReconciliation);
        HousePeace agreement = Assert.Single(world.HousePeaceOf(parent)).Peace;

        int faction = witness.Faction;
        Character late = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Courtier && p.Sex != parent.Sex
            && p.House != parent.House && p.House != founder.House && p.House != witness.House);
        Character heir = parent.Sex == Sex.Male ? Child(world, parent, late) : Child(world, late, parent);
        heir.Post = CharacterPost.Drifter;
        heir.Faction = -1;
        heir.Region = witness.Region = agreement.Region;
        heir.Silver = 12;
        SetDay(world, agreement.Day + 3 * world.DaysPerYear);
        world.Advance([]);
        witness.ChangeRelation(heir.Id, 20 - witness.RelationWith(heir.Id));
        heir.ChangeRelation(witness.Id, 20 - heir.RelationWith(witness.Id));
        Call(world, "EnsureSouls");
        Assert.Equal((agreement, (int?)null), world.HousePeaceBetween(heir, witness));

        if (shareMeal)
        {
            world.SoulOf(heir.Id)!.Facets[(int)Facet.Compassion] = 100;
            world.Meet(heir, witness, agreement.Region, forced: false);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SharedHousePeaceMeal && e.CharacterA == heir.Id);
        }

        if (renewFeud)
            Call(world, "RememberHouseDeed", founder, witness, -18);

        heir.Post = CharacterPost.Courtier;
        heir.Faction = late.Faction = faction;
        late.Fief = Enumerable.Range(0, world.RegionCount)
            .First(region => region != world.CapitalOf(faction) && world.Regions[region].Owner == faction);
        world.HouseOf(late)!.Heir = heir.Id;
        int fief = late.Fief;
        world = Reload(world, setup);
        heir = world.CharacterById(heir.Id)!;
        late = world.CharacterById(late.Id)!;
        witness = world.CharacterById(witness.Id)!;
        int relation = witness.RelationWith(heir.Id);

        world.Die(late, world.Day, CampaignEventKind.CharacterDied, faction);

        Assert.Equal(fief, heir.Fief);
        bool Backed(CampaignEvent e) => e.CharacterB == heir.Id && e.Kind == CampaignEventKind.HousePeaceHonoredAtInheritance;
        if (renewFeud)
        {
            Assert.DoesNotContain(world.Events, Backed);
            Assert.True(witness.RelationWith(heir.Id) < relation);
            return;
        }

        CampaignEvent support = Assert.Single(world.Events, Backed);
        int gain = shareMeal ? 5 : 3;
        Assert.Equal((witness.Id, fief, agreement.Region, gain), (support.CharacterA, support.Region, support.Value, support.Amount));
        Assert.Equal(relation + gain, witness.RelationWith(heir.Id));
        world = Reload(world, setup);
        Assert.Contains(world.SoulOf(witness.Id)!.Memories, memory => memory.Kind == MemoryKind.BackedHeirUnderHousePeace
            && memory.Other == heir.Id && memory.Region == fief && memory.Value == agreement.Day);
    }

    [Theory]
    [InlineData(51UL, false)]
    [InlineData(79UL, false)]
    [InlineData(173UL, true)]
    public void DescendantsCanShareAMealWhileThePeaceHolds(ulong seed, bool autonomous)
    {
        var (setup, world, hero, other) = LocalStory(seed, favor: false);
        Character founder = world.CharacterById(hero.Mother)!;
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        other.ChangeRelation(hero.Id, 100);
        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = 0, Other = other.Id,
        }]);
        Answer(world, Assert.Single(world.PendingCourtEvents, e => e.Subject == hero.Id),
            CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);
        HousePeace peace = Assert.Single(world.HousePeaceOf(hero)).Peace;
        Assert.Null(world.QuoteHousePeaceMeal(hero, other));

        Character spouse = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Courtier && p.Sex != hero.Sex
            && p.House != hero.House && p.House != founder.House && p.House != other.House);
        Character heir = hero.Sex == Sex.Male ? Child(world, hero, spouse) : Child(world, spouse, hero);
        heir.Post = CharacterPost.Drifter;
        heir.Faction = -1;
        heir.Region = other.Region = peace.Region;
        heir.Silver = 12;
        SetDay(world, peace.Day + 3 * world.DaysPerYear);
        if (!autonomous)
            world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = CircuitPlayer(heir), Sequence = 0, CharacterId = heir.Id }]);
        else
            world.Advance([]);
        heir.ChangeRelation(other.Id, 20 - heir.RelationWith(other.Id));
        other.ChangeRelation(heir.Id, 20 - other.RelationWith(heir.Id));
        Call(world, "EnsureSouls");
        Assert.Equal((peace, (int?)null), world.HousePeaceBetween(heir, other));
        Assert.True((bool)Call(world, "CanDiscussHouseMatter", heir)!);
        Assert.True((bool)Call(world, "CanDiscussHouseMatter", other)!);
        var quote = Assert.IsType<HousePeaceMeal>(world.QuoteHousePeaceMeal(heir, other));
        Assert.Equal((other.Id, peace.Region, peace), (quote.Guest, quote.Town, quote.Peace));

        if (autonomous)
        {
            world.SoulOf(heir.Id)!.Facets[(int)Facet.Compassion] = 100;
            world.Meet(heir, other, peace.Region, forced: false);
        }
        else
        {
            var advisor = new ActionAdvisor(ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot)));
            Assert.Equal(quote, Assert.Single(advisor.Options(new ActionContext
                { World = world, Actor = heir, Person = other }), action => action.PeaceMeal.HasValue).PeaceMeal);

            CampaignWorld stale = Reload(world, setup);
            Character staleHeir = stale.CharacterById(heir.Id)!;
            Character staleOther = stale.CharacterById(other.Id)!;
            Call(stale, "RememberHouseDeed", stale.CharacterById(founder.Id)!, staleOther, -18);
            Assert.Null(stale.QuoteHousePeaceMeal(staleHeir, staleOther));
            Dine(stale, staleHeir);
            Assert.Equal(12, staleHeir.Silver);
            Assert.DoesNotContain(stale.Events, e => e.Kind == CampaignEventKind.SharedHousePeaceMeal);

            other.Region = world.LinksOf(peace.Region).First();
            Dine(world, heir);
            Assert.Equal(12, heir.Silver);
            other.Region = peace.Region;
            Dine(world, heir);
            Assert.Equal(20 + CampaignWorld.HousePeaceMealRegard, heir.RelationWith(other.Id));
            Assert.Equal(20 + CampaignWorld.HousePeaceMealRegard, other.RelationWith(heir.Id));
        }

        Assert.Equal(12 - CampaignWorld.HousePeaceMealSilver, heir.Silver);
        Assert.True(world.IsBusy(heir));
        Assert.True(world.IsBusy(other));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SharedHousePeaceMeal
            && e.CharacterA == heir.Id && e.CharacterB == other.Id && e.Value == peace.Region);
        Assert.Contains(world.SoulOf(other.Id)!.Memories, m => m.Kind == MemoryKind.SharedHousePeaceMeal
            && m.Other == heir.Id && m.Value == peace.Day);
        world = Reload(world, setup);
        heir = world.CharacterById(heir.Id)!;
        other = world.CharacterById(other.Id)!;
        SetDay(world, world.Day + 1);
        Assert.Null(world.QuoteHousePeaceMeal(heir, other));
        Assert.Null(world.QuoteHousePeaceMeal(other, heir));

        void Dine(CampaignWorld run, Character host) => run.Advance([new ShareHousePeaceMealCommand
        {
            Tick = run.Tick, PlayerId = CircuitPlayer(host), Sequence = run.Tick, Meal = quote,
        }]);
    }

    [Fact]
    public void GreatGrandchildrenOfTheFoundingWitnessCanRepresentTheirOwnHouse()
    {
        var (_, world, child, other) = LocalStory(51, favor: false);
        Character founder = world.CharacterById(child.Mother)!;
        Character male = world.CharacterById(child.Father)!;
        Character female = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Courtier
            && person.Sex == Sex.Female && person.Id != founder.Id && person.House != other.House);
        Character DescendantOf(Character parent) => parent.Sex == Sex.Male
            ? Child(world, parent, female)
            : Child(world, male, parent);

        Character grandchild = DescendantOf(child);
        Character heir = DescendantOf(grandchild);
        heir.House = founder.House;
        heir.Post = CharacterPost.Drifter;
        heir.Faction = -1;
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(heir), Sequence = 0, CharacterId = heir.Id,
        }]);
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        Assert.Equal(HouseTieBranch.Own, Assert.Single(world.HouseTiesOf(heir)).Branch);
        Assert.Equal("house_feud", world.HouseMeetingWith(heir, other)?.Kind);
    }

    [Theory]
    [InlineData(51UL, true, 100, CourtEffectKind.HouseMemorial, HouseEcho.MemorialRestored, -7)]
    [InlineData(79UL, false, 100, CourtEffectKind.HouseMemorial, HouseEcho.MemorialRestored, 1)]
    [InlineData(173UL, true, -100, CourtEffectKind.HouseMemorial, HouseEcho.MemorialRefused, -15)]
    [InlineData(239UL, true, 100, CourtEffectKind.HouseTruce, HouseEcho.Truce, -15)]
    public void NamingTheOmittedDeadInTownRepairsThatLossWithoutErasingAnOlderFeud(ulong seed, bool olderFeud,
        int willingness, CourtEffectKind choice, HouseEcho outcome, int regard)
    {
        var (setup, world, hero, other) = LocalStory(seed, favor: false);
        Character ancestor = world.CharacterById(hero.Mother)!;
        Character fallen = world.People.First(person => person.IsAlive && person.Id != hero.Id && person.Id != hero.Father
            && person.Id != ancestor.Id && person.Id != other.Id && person.Post == CharacterPost.Courtier);
        world.Die(fallen, world.Day, CampaignEventKind.CharacterFell, fallen.Faction);
        if (!olderFeud)
            Call(world, "RememberHouseDeed", ancestor, other, 10);
        int battlefield = world.LinksOf(hero.Region).First();
        var omission = new HouseMemorial(ancestor.Id, fallen.Id, battlefield, false);
        Call(world, "ApplyHouseDeed", other, ancestor, -10, omission);
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        Assert.Equal(omission, world.InheritedMemorialFor(hero, other));
        Assert.Equal("house_memorial", world.HouseMeetingWith(hero, other)?.Kind);
        Assert.Equal("house_memorial", world.HouseMeetingProspect(hero, other)?.Kind);

        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Other = other.Id,
        }]);
        PendingCourtEvent meeting = Assert.Single(world.PendingCourtEvents, pending => pending.Subject == hero.Id);
        Assert.Equal("house_memorial", world.Content.GetCourtEvent(meeting.EventId).Other);
        world = Reload(world, setup);
        hero = world.CharacterById(hero.Id)!;
        other = world.CharacterById(other.Id)!;
        other.ChangeRelation(hero.Id, willingness);
        Assert.Equal(willingness > 0 ? HouseNegotiationMood.Receptive : HouseNegotiationMood.Opposed,
            world.HouseProposalMood(meeting, choice));

        Answer(world, meeting, CircuitPlayer(hero), choice);
        var result = Assert.Single(world.Events, e => e.HouseEcho?.CourtEvent == meeting.Id).HouseEcho!.Value;
        Assert.Equal(outcome, result.Kind);
        Assert.True(result.ReachedAChild);
        Assert.Equal(outcome == HouseEcho.Truce, world.HouseTruceEndOf(hero, other) > world.Day);
        var memorial = outcome == HouseEcho.MemorialRestored ? omission with { Included = true, Region = hero.Region } : omission;
        Assert.Equal(memorial, result.Connection.Memorial);

        world = Reload(world, setup);
        hero = world.CharacterById(hero.Id)!;
        other = world.CharacterById(other.Id)!;
        Assert.Equal(memorial, world.InheritedMemorialFor(hero, other));
        Assert.Equal(regard, world.HouseConnectionOf(hero, other)?.Regard);
        if (outcome == HouseEcho.MemorialRestored)
        {
            SetDay(world, world.Day + world.DaysPerYear / 4);
            Assert.Equal(olderFeud ? "house_feud" : null, world.HouseMeetingWith(hero, other)?.Kind);
        }
    }

    [Theory]
    [InlineData(51UL, false, -4, true)]
    [InlineData(79UL, true, -5, true)]
    [InlineData(173UL, true, -6, false)]
    public void GrandchildrenCanCarryAnActualRepaymentIntoAPact(ulong seed, bool bothBranches, int margin, bool accepts)
    {
        var (setup, world, donor, recipient) = LocalStory(seed, favor: true);
        Character donorElder = world.CharacterById(donor.Mother)!;
        SetDay(world, world.Day + world.DaysPerYear / 8 + 1);
        Call(world, "RememberHouseDeed", donorElder, recipient, 24);
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        donor.Silver = 30;
        PendingCourtEvent repayment = DiscussPeace(world, donor, recipient);
        Answer(world, repayment, CircuitPlayer(donor), CourtEffectKind.HouseRepayment);
        HouseSupportMemory deed = Assert.IsType<HouseSupportMemory>(world.RememberedHouseSupport(recipient, donor));

        var spouses = world.People.Where(person => person.IsAlive && person.Sex == Sex.Female
            && person.House != donor.House && person.House != recipient.House
            && person.Id != donor.Mother && person.Id != recipient.Mother).Take(4).ToArray();
        Character child = Child(world, recipient, spouses[0]);
        Character recipientHeir = Child(world, child, spouses[1]);
        Character donorHeir = bothBranches ? Child(world, Child(world, donor, spouses[2]), spouses[3]) : donor;
        donorHeir.Post = CharacterPost.Drifter;
        donorHeir.Faction = -1;
        if (bothBranches)
        {
            donorHeir.House = donorElder.House;
            world.Advance([new ClaimHeroCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(donorHeir), Sequence = 0, CharacterId = donorHeir.Id,
            }]);
            Assert.True(world.IsHero(donorHeir.Id));
        }

        SetDay(world, deed.Day + 30 * world.DaysPerYear);
        Call(world, "HouseConnectionsYearly");
        Call(world, "HouseSettlementsYearly");
        world = Reload(world, setup);
        donorHeir = world.CharacterById(donorHeir.Id)!;
        recipientHeir = world.CharacterById(recipientHeir.Id)!;
        donor = world.CharacterById(donor.Id)!;
        recipient = world.CharacterById(recipient.Id)!;
        Assert.Null(world.RememberedHouseSupport(recipient, donor));
        Assert.Null(world.RememberedHouseSupport(world.CharacterById(child.Id)!, donor));
        Assert.Null(world.RememberedHouseSupport(donorHeir, recipientHeir));
        Assert.Equal(deed, world.RememberedHouseSupport(recipientHeir, donorHeir));

        var tie = Assert.IsType<HouseConnection>(world.HouseConnectionOf(donorHeir, recipientHeir));
        Call(world, "EnsureSouls");
        world.SoulOf(recipientHeir.Id)!.Facets[(int)Facet.Compassion] = 0;
        recipientHeir.ChangeRelation(donorHeir.Id, margin - tie.Regard * 2 - 5 - recipientHeir.RelationWith(donorHeir.Id));
        PendingCourtEvent pact = DiscussPeace(world, donorHeir, recipientHeir);
        Answer(world, pact, CircuitPlayer(donorHeir), CourtEffectKind.HousePact);
        HouseEchoDetails result = Assert.Single(world.Events, e => e.HouseEcho?.CourtEvent == pact.Id).HouseEcho!.Value;
        Assert.Equal(accepts ? HouseEcho.Pact : HouseEcho.PactRefused, result.Kind);
        Assert.Equal(accepts, result.SupportDecidedPact);

        SetDay(world, deed.Day + 48 * world.DaysPerYear);
        Call(world, "HouseSettlementsYearly");
        Assert.Null(world.RememberedHouseSupport(recipientHeir, donorHeir));
    }


    [Theory]
    [InlineData(51UL, 30, -9, true)]
    [InlineData(79UL, 0, -9, false)]
    [InlineData(173UL, 30, -13, false)]
    public void ReceivingHouseCanPassDownTheActualRepaymentAndRememberItAtAPact(ulong seed, int purse, int baseScore,
        bool consent)
    {
        var (setup, world, hero, recipient) = LocalStory(seed, favor: true);
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        PendingCourtEvent Ask(Character other)
        {
            Assert.NotNull(world.HouseMeetingWith(hero, other));
            world.Advance([new DiscussHouseTieCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Other = other.Id,
            }]);
            return Assert.Single(world.PendingCourtEvents, pending => pending.Subject == hero.Id);
        }

        hero.Silver = purse;
        PendingCourtEvent repayment = Ask(recipient);
        Answer(world, repayment, CircuitPlayer(hero), CourtEffectKind.HouseRepayment);
        Assert.Contains(world.Events, e => e.HouseEcho?.CourtEvent == repayment.Id
            && e.HouseEcho?.Kind == (purse > 0 ? HouseEcho.Repayment : HouseEcho.AidDeferred));
        Assert.Equal(purse > 0, world.RemembersHouseSupport(recipient, hero));
        Assert.False(world.RemembersHouseSupport(hero, recipient));

        Character spouse = world.People.First(person => person.IsAlive && person.Sex == Sex.Female
            && person.Id != hero.Mother && person.House != hero.House && person.House != recipient.House);
        Character heir = Child(world, recipient, spouse);
        Character unrelated = world.People.First(person => person.IsAlive && person.Sex == Sex.Male
            && person.Id != hero.Father && person.Id != recipient.Id && person.Id != heir.Id && person.Id != hero.Id
            && person.Father != recipient.Id && person.Mother != recipient.Id);
        unrelated.House = recipient.House;
        int heroId = hero.Id, recipientId = recipient.Id, heirId = heir.Id, unrelatedId = unrelated.Id;
        SetDay(world, world.Day + 2 * world.DaysPerYear);
        Call(world, "HouseSettlementsYearly");
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        heir = world.CharacterById(heirId)!;
        HouseSupportMemory? remembered = world.RememberedHouseSupport(heir, hero);
        Assert.Equal(purse > 0, remembered.HasValue);
        if (remembered is { } deed)
        {
            Assert.Equal(heroId, deed.Giver);
            Assert.Equal(recipientId, deed.Receiver);
        }
        Assert.Null(world.RememberedHouseSupport(world.CharacterById(unrelatedId)!, hero));

        var tie = world.HouseConnectionOf(hero, heir)!.Value;
        if (world.SoulOf(heir.Id) is { } soul)
            soul.Facets[(int)Facet.Compassion] = 0;
        heir.ChangeRelation(hero.Id, baseScore - tie.Regard * 2 - heir.RelationWith(hero.Id));
        PendingCourtEvent pact = Ask(heir);
        Answer(world, pact, CircuitPlayer(hero), CourtEffectKind.HousePact);
        HouseEchoDetails response = Assert.Single(world.Events, e => e.HouseEcho?.CourtEvent == pact.Id).HouseEcho!.Value;
        Assert.Equal(consent ? HouseEcho.Pact : HouseEcho.PactRefused, response.Kind);
        Assert.Equal(consent, response.SupportDecidedPact);
        Assert.Equal(consent, world.HousePactEndOf(hero, heir) > world.Day);

        SetDay(world, world.Day + 12 * world.DaysPerYear);
        Assert.False(world.RemembersHouseSupport(world.CharacterById(recipientId)!, hero));
        Call(world, "HouseSettlementsYearly");
        Reload(world, setup);
    }

    [Theory]
    [InlineData(51UL, 15, 100, HouseEcho.Aid, 7)]
    [InlineData(79UL, 8, 100, HouseEcho.AidDeferred, 0)]
    [InlineData(173UL, 100, -100, HouseEcho.AidRefused, 0)]
    [InlineData(239UL, 100, 100, HouseEcho.Aid, CampaignWorld.HouseAidRequestLimit)]
    public void ANewPactCanBeCalledInAndTheSharedCooldownSurvivesLoading(ulong seed, int purse, int willingness,
        HouseEcho expected, int silver)
    {
        var (setup, world, hero, _) = LocalStory(seed, favor: true);
        PendingCourtEvent meeting = WaitFor(world, hero, "house_favor");
        Character donor = world.CharacterById(meeting.Other)!;
        donor.ChangeRelation(hero.Id, 100);
        Answer(world, meeting, CircuitPlayer(hero), CourtEffectKind.HousePact);
        int heroId = hero.Id, donorId = donor.Id;
        int pactEnd = world.HousePactEndOf(hero, donor);
        Assert.True(pactEnd > world.Day);
        Assert.Contains(world.HouseTiesOf(hero), entry => entry.PactEnd == pactEnd && entry.Connection.Regard > 0);
        hero.Silver = 40;
        hero.Stress = 0;
        Assert.False(world.CanRequestHouseAid(hero, donor));
        hero.Silver = 4;
        hero.Stress = 55;
        donor.Silver = purse;
        donor.ChangeRelation(heroId, willingness > 0 ? 100 : -200);
        var donorSoul = world.SoulOf(donorId)!;
        donorSoul.Facets[(int)Facet.Honor] = donorSoul.Facets[(int)Facet.Compassion] = 0;
        int personal = hero.RelationWith(donorId);
        Character alternate = world.People.First(person => person.IsAlive && person.Id != donorId && person.Id != heroId
            && person.Id != hero.Mother && person.Id != hero.Father
            && person.IsAdultAt(world.Day, world.DaysPerYear) && person.Army < 0 && person.Follows < 0
            && person.House != hero.House && person.TravelTo < 0);
        alternate.House = donor.House;
        alternate.Faction = donor.Faction;
        alternate.Region = donor.Region;
        Assert.True(world.CanRequestHouseAid(hero, donor));
        Assert.True(world.CanRequestHouseAid(hero, alternate));
        int firstDay = world.Day;
        world.Advance([
            new RequestHouseAidCommand { Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = 0, Donor = donorId },
            new RequestHouseAidCommand { Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = 1, Donor = alternate.Id },
        ]);

        Assert.Equal(4 + silver, hero.Silver);
        Assert.Equal(purse - silver, donor.Silver);
        Assert.Equal(55 - Math.Min(10, silver), hero.Stress);
        Assert.Equal(expected == HouseEcho.AidRefused ? personal - 5 : expected == HouseEcho.Aid ? personal + 5 : personal,
            hero.RelationWith(donorId));
        CampaignEvent received = Assert.Single(world.Events, e => e.CharacterB == heroId
            && e.HouseEcho?.Kind is HouseEcho.Aid or HouseEcho.AidDeferred or HouseEcho.AidRefused);
        Assert.Equal(donorId, received.CharacterA);
        Assert.Equal(expected, received.HouseEcho!.Value.Kind);
        Assert.Equal(silver, received.HouseEcho.Value.Silver);
        Assert.Equal(pactEnd, world.HousePactEndOf(hero, donor));
        Assert.Equal(silver > 0, world.RemembersHouseSupport(hero, donor));
        Assert.False(world.RemembersHouseSupport(donor, hero));

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        donor = world.CharacterById(donorId)!;
        Assert.Equal(silver > 0, world.RemembersHouseSupport(hero, donor));
        hero.Stress = 60;
        int retry = firstDay + Math.Max(1, silver > 0 ? world.DaysPerYear / 2 : world.DaysPerYear / 12);
        SetDay(world, retry - 1);
        Assert.False(world.CanRequestHouseAid(hero, donor));
        SetDay(world, retry);
        Assert.True(world.CanRequestHouseAid(hero, donor));
        SetDay(world, pactEnd);
        Assert.False(world.CanRequestHouseAid(hero, donor));
    }

    [Theory]
    [InlineData(51UL)]
    [InlineData(79UL)]
    public void PledgedAidFromAnotherBranchDoesNotEraseTheEarlierFamilyStory(ulong seed)
    {
        var (setup, world, hero, _) = LocalStory(seed, favor: true);
        PendingCourtEvent meeting = WaitFor(world, hero, "house_favor");
        Character first = world.CharacterById(meeting.Other)!;
        first.ChangeRelation(hero.Id, 100);
        Answer(world, meeting, CircuitPlayer(hero), CourtEffectKind.HousePact);
        int heroId = hero.Id;
        int firstId = first.Id;
        int firstDay = world.Day;
        AskForAid(first);
        Assert.True(world.RemembersHouseSupport(hero, first));

        // The first deed is saved in the original RPAY format and continues into the extended history.
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        first = world.CharacterById(firstId)!;
        int secondDay = firstDay + world.DaysPerYear / 2;
        SetDay(world, secondDay);
        Character second = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Courtier
            && person.Id != firstId && person.Id != heroId && person.Id != hero.Mother && person.Id != hero.Father
            && person.Father != firstId && person.Mother != firstId && person.Army < 0 && person.Follows < 0
            && person.TravelTo < 0);
        second.House = first.House;
        second.Faction = first.Faction;
        second.Region = first.Region;
        int secondId = second.Id;
        AskForAid(second);

        Character parent = world.People.First(person => person.IsAlive && person.Sex == Sex.Female
            && person.Id != hero.Mother && person.Id != first.Mother && person.Id != second.Mother
            && person.House != first.House && person.House != hero.House);
        Character firstHeir = Child(world, first, parent);
        int heirId = firstHeir.Id;
        Call(world, "EnsureSouls");
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        first = world.CharacterById(firstId)!;
        second = world.CharacterById(secondId)!;
        firstHeir = world.CharacterById(heirId)!;
        var firstDeed = new HouseSupportMemory(firstId, heroId, firstDay, CampaignWorld.HouseAidRequestLimit);
        var secondDeed = new HouseSupportMemory(secondId, heroId, secondDay, CampaignWorld.HouseAidRequestLimit);
        Assert.Equal(firstDeed, world.RememberedHouseSupport(hero, first));
        Assert.Equal(secondDeed, world.RememberedHouseSupport(hero, second));
        Assert.Equal(firstDeed, world.RememberedHouseSupport(hero, firstHeir));
        Assert.Null(world.RememberedHouseSupport(first, hero));

        SetDay(world, firstDay + 12 * world.DaysPerYear);
        Call(world, "HouseSettlementsYearly");
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.False(world.RemembersHouseSupport(hero, world.CharacterById(firstId)!));
        Assert.True(world.RemembersHouseSupport(hero, world.CharacterById(secondId)!));

        void AskForAid(Character donor)
        {
            hero.Silver = 4;
            donor.Silver = 30;
            donor.ChangeRelation(heroId, 100);
            Assert.True(world.CanRequestHouseAid(hero, donor));
            world.Advance([new RequestHouseAidCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Donor = donor.Id,
            }]);
            Assert.Equal(20, hero.Silver);
        }
    }

    [Theory]
    [InlineData(51UL, true)]
    [InlineData(79UL, true)]
    [InlineData(173UL, false)]
    [InlineData(239UL, false)]
    public void ActualPactAidCanWinOverTheRecipientsHeirAtRenewal(ulong seed, bool givesAid)
    {
        var (setup, world, hero, other) = LocalStory(seed, favor: true);
        int heroId = hero.Id;
        PendingCourtEvent offer = WaitFor(world, hero, "house_favor");
        int otherId = offer.Other;
        int day = world.Day;
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        other = world.CharacterById(otherId)!;
        Answer(world, offer, CircuitPlayer(hero), CourtEffectKind.HousePact);
        Assert.Equal(day + 4 * world.DaysPerYear, world.HousePactEndOf(hero, other));
        Assert.Contains(world.Events, e => e.CharacterA == heroId && e.HouseEcho is { Kind: HouseEcho.Pact, ReachedAChild: true });

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        other = world.CharacterById(otherId)!;
        foreach (Character person in world.People.Where(p => p.IsAlive && p.Id != otherId))
        {
            person.Silver = 30;
            person.Stress = 0;
        }

        hero.Silver = 20;
        other.Silver = 3;
        PendingCourtEvent help = WaitFor(world, hero, "house_aid", within: world.DaysPerYear);
        Assert.Equal(otherId, help.Other);
        if (givesAid)
        {
            Answer(world, help, CircuitPlayer(hero), CourtEffectKind.HouseAid);
            Assert.Contains(world.Events, e => e.HouseEcho is { Kind: HouseEcho.Aid, Silver: 12 });
        }
        else
        {
            CourtEventDef def = world.Content.GetCourtEvent(help.EventId);
            int decline = Enumerable.Range(0, def.Options.Count).Single(index => def.Options[index].Effects.Count == 0);
            world.Advance([new ChooseCourtEventCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, EventId = help.Id, Option = decline,
            }]);
            Assert.DoesNotContain(world.Events, e => e.HouseEcho?.Kind == HouseEcho.Aid);
        }
        Assert.Equal(givesAid ? 8 : 20, hero.Silver);
        Assert.Equal(givesAid ? 15 : 3, other.Silver);
        Assert.Equal(givesAid, world.RemembersHouseSupport(other, hero));

        Character mother = world.People.First(p => p.IsAlive && p.Sex == Sex.Female && p.Id != hero.Mother
            && p.House != hero.House && p.House != other.House);
        int heirId = Child(world, other, mother).Id;
        int end = world.HousePactEndOf(hero, other);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Character heir = world.CharacterById(heirId)!;
        SetDay(world, end - world.DaysPerYear / 4);
        Call(world, "EnsureSouls");
        Assert.Equal(givesAid, world.RemembersHouseSupport(heir, hero));
        Assert.False(world.RemembersHouseSupport(hero, heir));

        HouseConnection tie = Assert.IsType<HouseConnection>(world.HouseConnectionOf(hero, heir));
        // Hold the heir just below consent before the remembered support is counted.
        int reluctantRelation = -5 - 2 * tie.Regard - 5 - 8;
        heir.ChangeRelation(hero.Id, reluctantRelation - heir.RelationWith(hero.Id));
        world.SoulOf(heirId)!.Facets[(int)Facet.Compassion] = 0;
        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Other = heirId,
        }]);
        PendingCourtEvent renewal = Assert.Single(world.PendingCourtEvents, pending => pending.Subject == heroId);
        Assert.Equal("house_pact_review", world.Content.GetCourtEvent(renewal.EventId).Other);
        Answer(world, renewal, CircuitPlayer(hero), CourtEffectKind.HousePact);
        HouseEchoDetails result = Assert.Single(world.Events, e => e.HouseEcho?.CourtEvent == renewal.Id).HouseEcho!.Value;
        Assert.Equal(givesAid ? HouseEcho.PactRenewed : HouseEcho.PactRenewalRefused, result.Kind);
        Assert.Equal(givesAid, result.SupportDecidedPact);
        Assert.Equal(givesAid ? end + 4 * world.DaysPerYear : end, world.HousePactEndOf(hero, heir));
    }

    [Theory]
    [InlineData(51UL, false)]
    [InlineData(79UL, true)]
    public void AFeudCanEndByConsentOrEscalateThroughAnActualDuel(ulong seed, bool revenge)
    {
        var (_, world, hero, other) = LocalStory(seed, favor: false);
        PendingCourtEvent meeting = WaitFor(world, hero, "house_feud");
        other = world.CharacterById(meeting.Other)!;
        other.TraitA = CharacterTrait.Brave;
        Answer(world, meeting, CircuitPlayer(hero), revenge ? CourtEffectKind.HouseRetaliation : CourtEffectKind.HouseReconciliation);
        if (revenge)
        {
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Duelled
                && Math.Min(e.CharacterA, e.CharacterB) == Math.Min(hero.Id, other.Id)
                && Math.Max(e.CharacterA, e.CharacterB) == Math.Max(hero.Id, other.Id));
            Assert.Contains(world.Events, e => e.HouseEcho?.Kind is HouseEcho.RetaliationWon or HouseEcho.RetaliationLost);
            Assert.True(world.HouseConnectionOf(hero, other)?.Regard <= -10);
        }
        else
        {
            Assert.Null(world.HouseConnectionOf(hero, other));
            Assert.Contains(world.Events, e => e.HouseEcho is { Kind: HouseEcho.Reconciliation, ReachedAChild: true });
            int until = world.Day + 2 * world.DaysPerYear - 1;
            Call(world, "RememberHouseDeed", world.CharacterById(hero.Mother)!, other, -8);
            Assert.Null(world.HouseConnectionOf(hero, other));
            while (world.Day < until)
            {
                SetDay(world, world.Day + 1);
                Call(world, "HouseMattersDaily");
            }

            Assert.DoesNotContain(world.PendingCourtEvents, e => e.Subject == hero.Id);
        }

        Assert.True(hero.IsAlive && other.IsAlive);
    }

    [Theory]
    [InlineData(51UL, false)]
    [InlineData(79UL, true)]
    public void ATrucePreservesTheFeudButSheltersCourtshipUntilItExpiresOrIsBroken(ulong seed, bool breach)
    {
        var (setup, world, hero, other) = LocalStory(seed, favor: false);
        SetDay(world, world.DaysPerYear / 8 + 1);
        Call(world, "RememberHouseDeed", world.CharacterById(hero.Mother)!, other, -9);
        PendingCourtEvent meeting = WaitFor(world, hero, "house_feud");
        HouseConnection feud = Assert.IsType<HouseConnection>(world.HouseConnectionOf(hero, other));
        Assert.True(feud.Regard <= -9);
        other.ChangeRelation(hero.Id, -24 - other.RelationWith(hero.Id));
        Call(world, "EnsureSouls");
        world.SoulOf(other.Id)!.Facets[(int)Facet.Compassion] = 0;
        world.SoulOf(other.Id)!.Facets[(int)Facet.Temperance] = 0;
        Assert.True(world.FeudBarsMarriage(hero, other, feud));
        Assert.True(other.RelationWith(hero.Id) + 27 + feud.Regard < 0);
        int ends = world.Day + world.DaysPerYear;
        Answer(world, meeting, CircuitPlayer(hero), CourtEffectKind.HouseTruce);
        Assert.Equal(ends, world.HouseTruceEndOf(hero, other));
        Assert.Equal(feud, world.HouseConnectionOf(hero, other));
        Assert.Null(world.HouseMeetingWith(hero, other));
        Assert.Contains(world.Events, item => item.HouseEcho is { Kind: HouseEcho.Truce, ReachedAChild: true });
        var visible = Assert.Single(world.HouseRelationsOf(feud.HouseA), item => item.OtherHouse == feud.HouseB);
        Assert.Equal(world.DaysPerYear, visible.TruceDays);
        var record = Assert.Single(world.HouseTiesOf(hero), entry => entry.Connection == feud);
        Assert.Equal(HouseTieBranch.Mother, record.Branch);
        Assert.Equal(ends, record.TruceEnd);

        world = Reload(world, setup);
        hero = world.CharacterById(hero.Id)!;
        other = world.CharacterById(other.Id)!;
        SetDay(world, ends - 1);
        Assert.Equal(ends, world.HouseTruceEndOf(hero, other));
        Assert.False(world.FeudBarsMarriage(hero, other, feud));
        Assert.Equal("house_truce_review", world.HouseMeetingWith(hero, other)?.Kind);

        if (breach)
        {
            var duel = typeof(CampaignWorld).GetMethod("Duel", Private, null,
                [typeof(Character), typeof(Character), typeof(int), typeof(bool)], null)!;
            duel.Invoke(world, [hero, other, hero.Region, true]);
            Assert.Contains(world.Events, item => item.HouseEcho is { Kind: HouseEcho.TruceBroken });
        }
        else
        {
            SetDay(world, ends);
            Assert.True(world.FeudBarsMarriage(hero, other, feud));
            Assert.Equal("house_feud", world.HouseMeetingWith(hero, other)?.Kind);
            Assert.Equal(0, Assert.Single(world.HouseRelationsOf(feud.HouseA), item => item.OtherHouse == feud.HouseB).TruceDays);
        }

        Assert.Equal(0, world.HouseTruceEndOf(hero, other));
        Assert.Equal(0, Assert.Single(world.HouseTiesOf(hero), entry =>
            entry.Connection.HouseA == feud.HouseA && entry.Connection.HouseB == feud.HouseB).TruceEnd);
    }

    [Theory]
    [InlineData(51UL, -6, true, true)]
    [InlineData(79UL, -7, true, false)]
    [InlineData(173UL, -1, false, false)]
    public void ACloseRefusalLeavesAnEarlierChanceToOfferATruce(ulong seed, int margin, bool attempt, bool early)
    {
        var (setup, world, hero, _) = LocalStory(seed, favor: false);
        PendingCourtEvent meeting = WaitFor(world, hero, "house_feud");
        Character other = world.CharacterById(meeting.Other)!;
        var tie = world.HouseConnectionOf(hero, other)!.Value;
        Call(world, "EnsureSouls");
        if (world.SoulOf(other.Id) is { } soul)
            soul.Facets[(int)Facet.Compassion] = soul.Facets[(int)Facet.Temperance] = 0;
        other.ChangeRelation(hero.Id, margin - 27 - tie.Regard - other.RelationWith(hero.Id));
        int ordinaryDay = meeting.Day + world.DaysPerYear;
        Assert.Equal(ordinaryDay, world.HouseDiscussionResume(tie));
        int expected = early ? world.Day + world.DaysPerYear / 4 : ordinaryDay;
        if (attempt)
        {
            Answer(world, meeting, CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);
            Assert.Contains(world.Events, item => item.HouseEcho?.Kind == HouseEcho.ReconciliationRefused);
        }
        else
        {
            var def = world.Content.GetCourtEvent(meeting.EventId);
            int option = Enumerable.Range(0, def.Options.Count).Single(i => def.Options[i].Effects.Count == 0);
            world.Advance([new ChooseCourtEventCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, EventId = meeting.Id, Option = option,
            }]);
        }
        Assert.Equal(expected, world.HouseDiscussionResume(tie));
        Assert.Equal(tie, world.HouseConnectionOf(hero, other));

        world = Reload(world, setup);
        hero = world.CharacterById(hero.Id)!;
        other = world.CharacterById(other.Id)!;
        Assert.Equal(expected, world.HouseDiscussionResume(tie));
        SetDay(world, expected - 1);
        Assert.Null(world.HouseMeetingWith(hero, other));
        SetDay(world, expected);
        Assert.Equal("house_feud", world.HouseMeetingWith(hero, other)?.Kind);
        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Other = other.Id,
        }]);
        PendingCourtEvent followUp = Assert.Single(world.PendingCourtEvents, pending => pending.Subject == hero.Id);
        Answer(world, followUp, CircuitPlayer(hero), CourtEffectKind.HouseTruce);
        Assert.Contains(world.Events, item => item.HouseEcho is { Kind: HouseEcho.Truce } echo && echo.CourtEvent == followUp.Id);
        Assert.Equal(0, world.HouseDiscussionResume(tie));
    }

    [Theory]
    [InlineData(51UL, -10, HouseNegotiationMood.Opposed, HouseNegotiationMood.Receptive)]
    [InlineData(79UL, -1, HouseNegotiationMood.Hesitant, HouseNegotiationMood.Receptive)]
    [InlineData(173UL, 0, HouseNegotiationMood.Hesitant, HouseNegotiationMood.Receptive)]
    [InlineData(239UL, -20, HouseNegotiationMood.Opposed, HouseNegotiationMood.Hesitant)]
    public void FeudTalkSignalsTheDifferenceBetweenAnAgreementAndATruce(ulong seed, int reconciliationMargin,
        HouseNegotiationMood reconciliationMood, HouseNegotiationMood truceMood)
    {
        var (setup, world, hero, _) = LocalStory(seed, favor: false);
        PendingCourtEvent meeting = WaitFor(world, hero, "house_feud");
        Character other = world.CharacterById(meeting.Other)!;
        Call(world, "EnsureSouls");
        if (world.SoulOf(other.Id) is { } soul)
            soul.Facets[(int)Facet.Compassion] = soul.Facets[(int)Facet.Temperance] = 0;
        HouseConnection tie = world.HouseConnectionOf(hero, other)!.Value;
        other.ChangeRelation(hero.Id, reconciliationMargin - 27 - tie.Regard - other.RelationWith(hero.Id));

        var reloaded = Reload(world, setup);
        Assert.Equal(reconciliationMood, world.HouseProposalMood(meeting, CourtEffectKind.HouseReconciliation));
        Assert.Equal(reconciliationMood, reloaded.HouseProposalMood(meeting, CourtEffectKind.HouseReconciliation));
        Assert.Equal(truceMood, world.HouseProposalMood(meeting, CourtEffectKind.HouseTruce));
        Assert.Null(world.HouseProposalMood(meeting, CourtEffectKind.HouseRetaliation));

        Answer(world, meeting, CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);
        HouseEcho reconciliation = reconciliationMargin < 0 ? HouseEcho.ReconciliationRefused : HouseEcho.Reconciliation;
        Assert.Contains(world.Events, item => item.HouseEcho is { } echo && echo.CourtEvent == meeting.Id && echo.Kind == reconciliation);
        Assert.Null(world.HouseProposalMood(meeting, CourtEffectKind.HouseReconciliation));

        Answer(reloaded, meeting, CircuitPlayer(hero), CourtEffectKind.HouseTruce);
        HouseEcho truce = reconciliationMargin + 18 < 0 ? HouseEcho.TruceRefused : HouseEcho.Truce;
        Assert.Contains(reloaded.Events, item => item.HouseEcho is { } echo && echo.CourtEvent == meeting.Id && echo.Kind == truce);
    }

    [Theory]
    [InlineData(51UL)]
    [InlineData(79UL)]
    [InlineData(173UL)]
    public void AnHeirCanHearTheOtherHouseWithAMutuallyTrustedWitnessThenReturnToReconcile(ulong seed)
    {
        var (setup, world, hero, _) = LocalStory(seed, favor: false);
        PendingCourtEvent meeting = WaitFor(world, hero, "house_feud");
        Character other = world.CharacterById(meeting.Other)!;
        Call(world, "EnsureSouls");
        Soul soul = world.SoulOf(other.Id)!;
        soul.Facets[(int)Facet.Compassion] = soul.Facets[(int)Facet.Temperance] = 0;
        HouseConnection inherited = world.HouseConnectionOf(hero, other)!.Value;
        int regard = -5 - 27 - inherited.Regard;
        other.ChangeRelation(hero.Id, regard - other.RelationWith(hero.Id));

        Character[] neighbours = world.People.Where(person => person.Id != hero.Id && person.Id != other.Id
            && person.IsAlive && person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear)
            && person.House != inherited.HouseA && person.House != inherited.HouseB).Take(2).ToArray();
        Character witness = neighbours[0], partial = neighbours[1];
        foreach (Character stranger in world.People.Where(person => person.Id != hero.Id && person.Id != other.Id
            && person.Id != witness.Id && person.Id != partial.Id))
            other.ChangeRelation(stranger.Id, -20 - other.RelationWith(stranger.Id));
        foreach (Character person in neighbours)
        {
            person.Region = hero.Region;
            person.TravelTo = person.ArriveTick = -1;
            person.ChangeRelation(hero.Id, 20 - person.RelationWith(hero.Id));
            person.ChangeRelation(other.Id, 20 - person.RelationWith(other.Id));
        }

        hero.ChangeRelation(witness.Id, 40 - hero.RelationWith(witness.Id));
        other.ChangeRelation(witness.Id, 35 - other.RelationWith(witness.Id));
        hero.ChangeRelation(partial.Id, 60 - hero.RelationWith(partial.Id));
        other.ChangeRelation(partial.Id, -other.RelationWith(partial.Id));
        partial.Set(Ability.Wisdom, 90);
        partial.TraitA = CharacterTrait.Scholarly;
        partial.TraitB = CharacterTrait.Cautious;
        Assert.Equal(new HouseMediatorOffer(witness, HouseMediatorStanding.MutualTrust), world.QuoteHouseMediator(meeting));

        int option = world.Content.GetCourtEvent(meeting.EventId).Options.ToList().FindIndex(item =>
            item.Effects.Any(effect => effect.Kind == CourtEffectKind.HouseMediation));
        Assert.True(option >= 0);
        hero.TraitA = CharacterTrait.Kind;
        hero.TraitB = CharacterTrait.Cautious;
        Soul heroSoul = world.SoulOf(hero.Id)!;
        heroSoul.Facets[(int)Facet.Compassion] = 90;
        heroSoul.Facets[(int)Facet.Temperance] = 80;
        Assert.Equal(option, world.CourtEventAiChoice(meeting));
        hero.TraitA = CharacterTrait.Brave;
        hero.TraitB = CharacterTrait.Cruel;
        heroSoul.Facets[(int)Facet.Compassion] = -90;
        heroSoul.Facets[(int)Facet.Temperance] = -80;
        heroSoul.Facets[(int)Facet.Courage] = 90;
        Assert.Contains(world.Content.GetCourtEvent(meeting.EventId).Options[world.CourtEventAiChoice(meeting)].Effects,
            effect => effect.Kind == CourtEffectKind.HouseRetaliation);
        var reloaded = Reload(world, setup);
        Assert.Equal(witness.Id, reloaded.HouseMediatorFor(meeting)?.Id);
        Choose(world, partial.Id);
        Assert.NotNull(world.PendingCourtEventById(meeting.Id));

        witness.TravelTo = world.LinksOf(witness.Region).First();
        witness.ArriveTick = world.Tick + 100;
        Assert.Equal(new HouseMediatorOffer(partial, HouseMediatorStanding.LocalWisdom), world.QuoteHouseMediator(meeting));
        partial.Set(Ability.Wisdom, 40);
        Assert.Null(world.QuoteHouseMediator(meeting));
        partial.Post = CharacterPost.Courtier;
        partial.Faction = world.Regions[partial.Region].Owner;
        ContentId seat = ContentId.Parse("core:seat/chaplain");
        world.Advance([new AppointMinisterCommand
        {
            Tick = world.Tick, PlayerId = partial.Faction, Sequence = world.Tick, Seat = seat, CharacterId = partial.Id,
        }]);
        Assert.Equal(partial.Id, world.MinisterOf(partial.Faction, world.SeatIndexOf(seat))?.Id);
        Assert.Equal(new HouseMediatorOffer(partial, HouseMediatorStanding.LocalOffice), world.QuoteHouseMediator(meeting));
        Choose(world, witness.Id);
        Assert.NotNull(world.PendingCourtEventById(meeting.Id));
        other.ChangeRelation(partial.Id, -25);
        Assert.Null(world.HouseMediatorFor(meeting));
        Assert.NotEqual(option, world.CourtEventAiChoice(meeting));
        witness.TravelTo = witness.ArriveTick = -1;

        Choose(world, witness.Id);
        Assert.Null(world.PendingCourtEventById(meeting.Id));
        Assert.Equal(regard + 5, other.RelationWith(hero.Id));
        HouseConnection eased = Assert.IsType<HouseConnection>(world.HouseConnectionOf(hero, other));
        Assert.InRange(eased.Regard, inherited.Regard + 1, -6);
        Assert.Equal((inherited.WitnessA, inherited.WitnessB), (eased.WitnessA, eased.WitnessB));
        Assert.Equal(0, world.HouseTruceEndOf(hero, other));
        Assert.Contains(world.SoulOf(other.Id)!.Memories, memory =>
            memory.Kind == MemoryKind.HouseAccountsHeard && memory.Other == hero.Id && memory.Value == witness.Id);
        Assert.Contains(world.Events, item => item.HouseEcho is { Kind: HouseEcho.Mediated, ReachedAChild: true } heard
            && heard.Mediator == witness.Id && heard.CourtEvent == meeting.Id);

        int reopen = world.HouseDiscussionResume(eased);
        Assert.Equal(world.Day + Math.Max(1, world.DaysPerYear / 4), reopen);
        Assert.Null(world.HouseMeetingWith(hero, other));
        world = Reload(world, setup);
        hero = world.CharacterById(hero.Id)!;
        other = world.CharacterById(other.Id)!;
        Assert.Equal(reopen, world.HouseDiscussionResume(eased));
        Assert.Contains(world.SoulOf(hero.Id)!.Memories, memory =>
            memory.Kind == MemoryKind.HouseAccountsHeard && memory.Other == other.Id && memory.Value == witness.Id);

        SetDay(world, reopen);
        PendingCourtEvent followup = WaitFor(world, hero, "house_feud");
        Assert.Null(world.HouseMediatorFor(followup));
        Character returningMediator = world.CharacterById(witness.Id)!;
        returningMediator.Region = hero.Region;
        returningMediator.TravelTo = returningMediator.ArriveTick = -1;
        int neutralOffer = -8 - 27 - world.HouseConnectionOf(hero, other)!.Value.Regard;
        other.ChangeRelation(hero.Id, neutralOffer - other.RelationWith(hero.Id));
        Assert.Equal(new HouseMediationTrust(witness.Id, Available: true), world.HouseReconciliationSupport(followup));

        CampaignWorld memoryOnly = Reload(world, setup);
        Character travellingMediator = memoryOnly.CharacterById(witness.Id)!;
        travellingMediator.TravelTo = memoryOnly.LinksOf(travellingMediator.Region).First();
        travellingMediator.ArriveTick = memoryOnly.Tick + 100;
        Assert.Equal(new HouseMediationTrust(witness.Id, Available: false), memoryOnly.HouseReconciliationSupport(followup));
        Answer(memoryOnly, followup, CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);
        Assert.Contains(memoryOnly.Events, item => item.HouseEcho is { Kind: HouseEcho.ReconciliationRefused } refusal
            && refusal.CourtEvent == followup.Id);

        Answer(world, followup, CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);
        Assert.Null(world.HouseConnectionOf(hero, other));

        void Choose(CampaignWorld current, int mediator) => current.Advance([new ChooseCourtEventCommand
        {
            Tick = current.Tick, PlayerId = CircuitPlayer(hero), Sequence = current.Tick,
            EventId = meeting.Id, Option = option, Mediator = mediator,
        }]);
    }

    [Theory]
    [InlineData(51UL, false)]
    [InlineData(79UL, true)]
    public void AfterARefusalAMediatorCanBringTheNextMeetingForward(ulong seed, bool allowFirstInvitationToExpire)
    {
        var (setup, world, hero, other) = LocalStory(seed, favor: false);
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        other.ChangeRelation(hero.Id, -100);
        PendingCourtEvent initial = Ask(world, hero, other, "house_feud");
        Answer(world, initial, CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);
        Assert.Contains(world.Events, item => item.HouseEcho is { Kind: HouseEcho.ReconciliationRefused } echo
            && echo.CourtEvent == initial.Id);
        HouseConnection tie = world.HouseConnectionOf(hero, other)!.Value;
        int originalReview = world.HouseDiscussionResume(tie);

        Character witness = world.People.First(person => person.Id != hero.Id && person.Id != other.Id && person.IsAlive
            && person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear)
            && person.House != tie.HouseA && person.House != tie.HouseB);
        foreach (Character person in world.People.Where(person => person.Id != hero.Id && person.Id != other.Id))
            other.ChangeRelation(person.Id, -40 - other.RelationWith(person.Id));
        Assert.Null(world.HouseMeetingWith(hero, other));
        witness.Region = hero.Region;
        witness.TravelTo = witness.ArriveTick = -1;
        witness.ChangeRelation(hero.Id, 35 - witness.RelationWith(hero.Id));
        witness.ChangeRelation(other.Id, 30 - witness.RelationWith(other.Id));
        hero.ChangeRelation(witness.Id, 30 - hero.RelationWith(witness.Id));
        other.ChangeRelation(witness.Id, 35 - other.RelationWith(witness.Id));

        Call(world, "EnsureSouls");
        PendingCourtEvent mediation = Ask(world, hero, other, "house_feud_mediation");
        Assert.Equal(originalReview, world.HouseDiscussionResume(tie));
        if (allowFirstInvitationToExpire)
        {
            CampaignWorld expired = Reload(world, setup);
            SetDay(expired, mediation.ExpiresDay);
            Call(expired, "CourtEventsDaily");
            Assert.Null(expired.PendingCourtEventById(mediation.Id));
            Assert.Equal(tie, expired.HouseConnectionOf(expired.CharacterById(hero.Id)!, expired.CharacterById(other.Id)!));
            Assert.Equal(originalReview, expired.HouseDiscussionResume(tie));
        }

        Assert.Equal(witness.Id, world.HouseMediatorFor(mediation)?.Id);
        Assert.Equal(witness.Id, Reload(world, setup).HouseMediatorFor(mediation)?.Id);
        witness.TravelTo = world.LinksOf(witness.Region).First();
        witness.ArriveTick = world.Tick + 100;
        Answer(world, mediation, CircuitPlayer(hero), CourtEffectKind.HouseMediation);
        Assert.NotNull(world.PendingCourtEventById(mediation.Id));
        witness.TravelTo = witness.ArriveTick = -1;
        Answer(world, mediation, CircuitPlayer(hero), CourtEffectKind.HouseMediation);

        HouseConnection remaining = world.HouseConnectionOf(hero, other)!.Value;
        Assert.True(remaining.Regard > tie.Regard);
        Assert.Equal((tie.WitnessA, tie.WitnessB), (remaining.WitnessA, remaining.WitnessB));
        int earlier = world.HouseDiscussionResume(remaining);
        Assert.InRange(earlier, world.Day + 1, originalReview - 1);
        Assert.Null(world.HouseMeetingWith(hero, other));
        Assert.Contains(world.Events, item => item.HouseEcho is { Kind: HouseEcho.Mediated } echo
            && echo.CourtEvent == mediation.Id && echo.Mediator == witness.Id);

        Memory remembered = Assert.IsType<Memory>(world.RecentHouseMediation(hero, remaining, other.Id));
        Assert.Equal((other.Id, witness.Id), (remembered.Other, remembered.Value));
        Assert.Equal((remaining, earlier), world.HouseMediationFollowUp(hero, other));
        int town = other.Region;
        other.Region = world.LinksOf(town).First();
        Assert.Equal((remaining, earlier), world.HouseMediationFollowUp(hero, other));
        Assert.Null(world.HouseMeetingWith(hero, other));

        CampaignWorld saved = Reload(world, setup);
        Assert.Equal((remaining, earlier), saved.HouseMediationFollowUp(saved.CharacterById(hero.Id)!, saved.CharacterById(other.Id)!));
        Character originalDelegate = saved.CharacterById(other.Id)!;
        Character mother = saved.People.First(person => person.IsAlive && person.Sex == Sex.Female
            && person.House != remaining.HouseA && person.House != remaining.HouseB && person.House != hero.House);
        Character successor = Child(saved, originalDelegate, mother);
        successor.Post = CharacterPost.Courtier;
        successor.Region = town;
        int successorId = successor.Id;
        if (allowFirstInvitationToExpire)
        {
            saved.HouseOf(originalDelegate)!.Heir = successorId;
            int court = originalDelegate.Faction;
            saved.Die(originalDelegate, saved.Day, CampaignEventKind.CharacterDied, court);
            Assert.Equal(successorId, saved.RulerOf(court)?.Id);
        }
        Character originalSpeaker = saved.CharacterById(hero.Id)!;
        Character formerMediator = saved.CharacterById(witness.Id)!;
        formerMediator.Region = saved.LandRegions.First(region => region != town);
        var successorTie = Assert.IsType<HouseConnection>(saved.HouseConnectionOf(originalSpeaker, successor));
        Assert.Null(saved.RecentHouseMediation(originalSpeaker, successorTie, successorId));
        var inherited = new HouseMediationTrust(witness.Id, Available: false) { Inherited = true };
        Assert.Equal(inherited, saved.EarlierHouseMediationBetween(originalSpeaker, successor, successorTie));
        Assert.Equal((successorTie, earlier), saved.HouseMediationFollowUp(originalSpeaker, successor));
        saved = Reload(saved, setup);
        originalSpeaker = saved.CharacterById(hero.Id)!;
        successor = saved.CharacterById(successorId)!;
        SetDay(saved, earlier);
        Call(saved, "EnsureSouls");
        var heirSoul = saved.SoulOf(successorId)!;
        int temperament = (heirSoul.FacetOf(Facet.Compassion) + heirSoul.FacetOf(Facet.Temperance)) / 4;
        int marginWithoutHistory = -2 - 27 - successorTie.Regard - temperament;
        successor.ChangeRelation(hero.Id, marginWithoutHistory - successor.RelationWith(hero.Id));
        PendingCourtEvent inheritedTalk = Ask(saved, originalSpeaker, successor, "house_feud");
        Assert.Equal(inherited, saved.HouseReconciliationSupport(inheritedTalk));

        CampaignWorld forgotten = Reload(saved, setup);
        forgotten.SoulOf(other.Id)!.Memories.RemoveAll(memory => memory.Kind == MemoryKind.HouseAccountsHeard);
        Assert.Null(forgotten.HouseReconciliationSupport(inheritedTalk));
        Answer(forgotten, inheritedTalk, CircuitPlayer(originalSpeaker), CourtEffectKind.HouseReconciliation);
        Assert.Contains(forgotten.Events, item => item.HouseEcho is { Kind: HouseEcho.ReconciliationRefused } refusal
            && refusal.CourtEvent == inheritedTalk.Id);
        Answer(saved, inheritedTalk, CircuitPlayer(originalSpeaker), CourtEffectKind.HouseReconciliation);
        Assert.Null(saved.HouseConnectionOf(originalSpeaker, successor));

        other.Region = town;
        SetDay(world, earlier);
        Assert.Null(world.HouseMediationFollowUp(hero, other));
        Assert.Equal("house_feud", world.HouseMeetingProspect(hero, other)?.Kind);
        other.ChangeRelation(hero.Id, 100 - other.RelationWith(hero.Id));
        PendingCourtEvent next = Ask(world, hero, other, "house_feud");
        Answer(world, next, CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);
        Assert.Null(world.HouseConnectionOf(hero, other));

        static PendingCourtEvent Ask(CampaignWorld world, Character hero, Character other, string topic)
        {
            Assert.Equal(topic, world.HouseMeetingWith(hero, other)?.Kind);
            world.Advance([new DiscussHouseTieCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Other = other.Id,
            }]);
            PendingCourtEvent pending = Assert.Single(world.PendingCourtEvents, item => item.Subject == hero.Id);
            Assert.Equal(topic, world.Content.GetCourtEvent(pending.EventId).Other);
            return pending;
        }
    }

    [Theory]
    [InlineData(51UL, CourtEffectKind.HouseReconciliation, -6, HouseEcho.Reconciliation)]
    [InlineData(79UL, CourtEffectKind.HouseReconciliation, -26, HouseEcho.TruceReconciliationRefused)]
    [InlineData(173UL, CourtEffectKind.HouseTruce, 12, HouseEcho.TruceRenewed)]
    [InlineData(239UL, CourtEffectKind.HouseTruce, -50, HouseEcho.TruceRenewalRefused)]
    [InlineData(271UL, null, 0, null)]
    public void AsTheTruceNearsItsEndHeirsCanChooseWhetherToReconcileOrRenew(
        ulong seed, CourtEffectKind? choice, int baseScore, HouseEcho? expected)
    {
        var (setup, world, hero, signer) = LocalStory(seed, favor: false);
        PendingCourtEvent original = WaitFor(world, hero, "house_feud");
        var originalOther = world.CharacterById(original.Other)!;
        originalOther.ChangeRelation(hero.Id, 100);
        Answer(world, original, CircuitPlayer(hero), CourtEffectKind.HouseTruce);
        int ends = world.HouseTruceEndOf(hero, signer);
        Assert.True(ends > world.Day);

        Character spouse = world.People.First(person => person.IsAlive && person.Sex == Sex.Female
            && person.Id != hero.Mother && person.House != hero.House && person.House != signer.House);
        Character heir = Child(world, signer, spouse);
        int heroId = hero.Id, heirId = heir.Id;
        SetDay(world, ends - world.DaysPerYear / 4 - 1);
        Assert.Null(world.HouseMeetingWith(hero, heir));
        Assert.False(world.HasHouseTruceReviewWindow(hero));
        Assert.Null(world.HouseTruceReviewWith(hero, heir));
        SetDay(world, ends - world.DaysPerYear / 4);
        Assert.True(world.HasHouseTruceReviewWindow(hero));
        int home = heir.Region;
        heir.Region = world.LandRegions.First(region => region != home);
        Assert.Equal(ends, world.HouseTruceReviewWith(hero, heir)?.Ends);
        Assert.Null(world.HouseMeetingWith(hero, heir));
        heir.Region = home;
        Assert.Equal("house_truce_review", world.HouseMeetingWith(hero, heir)?.Kind);
        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Other = heir.Id,
        }]);
        PendingCourtEvent meeting = Assert.Single(world.PendingCourtEvents, pending => pending.Subject == heroId);
        Assert.Equal(heirId, meeting.Other);
        Assert.Equal("house_truce_review", world.Content.GetCourtEvent(meeting.EventId).Other);

        // The appointment and the original truce date survive the annual sweep and a save.
        Call(world, "HouseSettlementsYearly");
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        heir = world.CharacterById(heirId)!;
        Assert.Equal(ends, world.HouseTruceEndOf(hero, heir));
        Assert.Null(world.HouseMeetingWith(hero, heir));
        Assert.False(world.HasHouseTruceReviewWindow(hero));
        Assert.Null(world.HouseTruceReviewWith(hero, heir));
        Call(world, "EnsureSouls");
        if (world.SoulOf(heir.Id) is { } soul)
            soul.Facets[(int)Facet.Compassion] = soul.Facets[(int)Facet.Temperance] = 0;
        var tie = world.HouseConnectionOf(hero, heir)!.Value;
        int baseModifier = choice == CourtEffectKind.HouseTruce ? 45 : 27;
        heir.ChangeRelation(heroId, baseScore - baseModifier - tie.Regard - heir.RelationWith(heroId));
        if (choice is { } effect)
        {
            HouseNegotiationMood mood = expected switch
            {
                HouseEcho.Reconciliation => HouseNegotiationMood.Hesitant,
                HouseEcho.TruceRenewed => HouseNegotiationMood.Receptive,
                _ => HouseNegotiationMood.Opposed,
            };
            Assert.Equal(mood, world.HouseProposalMood(meeting, effect));
            Answer(world, meeting, CircuitPlayer(hero), effect);
            var result = Assert.Single(world.Events, item => item.HouseEcho?.CourtEvent == meeting.Id).HouseEcho!.Value;
            Assert.Equal(expected, result.Kind);
            Assert.Equal(expected == HouseEcho.Reconciliation, result.TruceDecidedReconciliation);
        }
        else
        {
            CourtEventDef def = world.Content.GetCourtEvent(meeting.EventId);
            int option = Enumerable.Range(0, def.Options.Count).Single(i => def.Options[i].Effects.Count == 0);
            world.Advance([new ChooseCourtEventCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, EventId = meeting.Id, Option = option,
            }]);
            Assert.DoesNotContain(world.Events, item => item.HouseEcho?.CourtEvent == meeting.Id);
        }

        int after = expected switch
        {
            HouseEcho.TruceRenewed => ends + world.DaysPerYear,
            HouseEcho.Reconciliation => 0,
            _ => ends,
        };
        Assert.Equal(after, world.HouseTruceEndOf(hero, heir));
        Assert.Equal(expected != HouseEcho.Reconciliation, world.HouseConnectionOf(hero, heir).HasValue);
        Assert.Null(world.HouseMeetingWith(hero, heir));
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        heir = world.CharacterById(heirId)!;
        Assert.Equal(after, world.HouseTruceEndOf(hero, heir));
        SetDay(world, ends);
        Assert.Null(world.HouseTruceReviewWith(hero, heir));
        Assert.Equal(after == ends ? "house_feud" : null, world.HouseMeetingWith(hero, heir)?.Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStaleReviewCannotReconcileHousesAfterATruceEnds(bool broken)
    {
        var (_, world, hero, other) = LocalStory(51, favor: false);
        PendingCourtEvent original = WaitFor(world, hero, "house_feud");
        var signer = world.CharacterById(original.Other)!;
        signer.ChangeRelation(hero.Id, 100);
        Answer(world, original, CircuitPlayer(hero), CourtEffectKind.HouseTruce);
        int ends = world.HouseTruceEndOf(hero, other);
        SetDay(world, ends - 1);
        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Other = other.Id,
        }]);
        PendingCourtEvent review = Assert.Single(world.PendingCourtEvents, item => item.Subject == hero.Id);
        Assert.Equal("house_truce_review", world.Content.GetCourtEvent(review.EventId).Other);
        Assert.Equal(ends, review.ExpiresDay);
        if (broken)
            Call(world, "BreakHouseTruce", hero, other, hero.Region);
        else
            SetDay(world, ends);
        Answer(world, review, CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);

        Assert.Equal(0, world.HouseTruceEndOf(hero, other));
        Assert.True(world.HouseConnectionOf(hero, other) is { Regard: < 0 });
        Assert.DoesNotContain(world.Events, item => item.HouseEcho?.CourtEvent == review.Id);
    }

    [Theory]
    [InlineData(51UL, HouseEcho.PactRenewed)]
    [InlineData(79UL, HouseEcho.PactRenewalRefused)]
    [InlineData(173UL, null)]
    public void TheNextGenerationCanRenewThePactOrLetItEnd(ulong seed, HouseEcho? outcome)
    {
        var (setup, world, hero, signer) = LocalStory(seed, favor: true);
        PendingCourtEvent pledge = WaitFor(world, hero, "house_favor");
        world.CharacterById(pledge.Other)!.ChangeRelation(hero.Id, 100);
        Answer(world, pledge, CircuitPlayer(hero), CourtEffectKind.HousePact);
        int end = world.HousePactEndOf(hero, signer);
        Assert.True(end > world.Day);

        Character mother = world.People.First(p => p.IsAlive && p.Sex == Sex.Female && p.Id != hero.Mother
            && p.House != hero.House && p.House != signer.House);
        Character heir = Child(world, signer, mother);
        int heroId = hero.Id, heirId = heir.Id;
        SetDay(world, end - world.DaysPerYear / 4 - 1);
        Assert.NotEqual("house_pact_review", world.HouseMeetingWith(hero, heir)?.Kind);
        SetDay(world, end - world.DaysPerYear / 4);
        HouseConnection tie = world.HouseConnectionOf(hero, heir)!.Value;
        // Recent help refreshes the bond without taking away the chance to renew it.
        Call(world, "StrengthenHouseTie", hero, heir, tie, 5, 2);
        int town = heir.Region;
        heir.Region = world.LandRegions.First(region => region != town);
        Assert.Equal("house_pact_review", world.HouseMeetingProspect(hero, heir)?.Kind);
        Assert.Null(world.HouseMeetingWith(hero, heir));
        heir.Region = town;

        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Other = heir.Id,
        }]);
        PendingCourtEvent renewal = Assert.Single(world.PendingCourtEvents, item => item.Subject == heroId);
        Assert.Equal(heirId, renewal.Other);
        Assert.Equal("house_pact_review", world.Content.GetCourtEvent(renewal.EventId).Other);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        heir = world.CharacterById(heirId)!;
        Assert.Null(world.HouseMeetingWith(hero, heir));

        if (outcome.HasValue)
        {
            heir.ChangeRelation(heroId, outcome == HouseEcho.PactRenewed ? 100 : -100);
            Answer(world, renewal, CircuitPlayer(hero), CourtEffectKind.HousePact);
            var echo = Assert.Single(world.Events, item => item.HouseEcho?.CourtEvent == renewal.Id).HouseEcho;
            Assert.Equal(outcome, echo?.Kind);
        }
        else
        {
            CourtEventDef def = world.Content.GetCourtEvent(renewal.EventId);
            int option = Enumerable.Range(0, def.Options.Count).Single(i => def.Options[i].Effects.Count == 0);
            world.Advance([new ChooseCourtEventCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, EventId = renewal.Id, Option = option,
            }]);
        }

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        heir = world.CharacterById(heirId)!;
        Assert.Equal(outcome == HouseEcho.PactRenewed ? end + 4 * world.DaysPerYear : end, world.HousePactEndOf(hero, heir));
        Assert.Null(world.HouseMeetingWith(hero, heir));
        SetDay(world, end);
        Assert.Equal(outcome == HouseEcho.PactRenewed ? end + 4 * world.DaysPerYear : 0, world.HousePactEndOf(hero, heir));
        Assert.True(world.HouseConnectionOf(hero, heir)?.Regard > 0);
    }

    [Fact]
    public void ATruceStillNeedsConsent()
    {
        var (_, world, hero, other) = LocalStory(173, favor: false);
        PendingCourtEvent meeting = WaitFor(world, hero, "house_feud");
        other.ChangeRelation(hero.Id, -200);
        Answer(world, meeting, CircuitPlayer(hero), CourtEffectKind.HouseTruce);
        Assert.Contains(world.Events, item => item.HouseEcho is { Kind: HouseEcho.TruceRefused });
        Assert.Equal(0, world.HouseTruceEndOf(hero, other));
    }

    [Fact]
    public void SomeoneWhoLeavesTownCannotBeDrawnIntoAnOldFeudFromAfar()
    {
        var (_, world, hero, other) = LocalStory(51, favor: false);
        PendingCourtEvent meeting = WaitFor(world, hero, "house_feud");
        other = world.CharacterById(meeting.Other)!;
        other.TravelTo = world.LinksOf(other.Region).First();
        other.ArriveTick = world.Tick + 200;
        Answer(world, meeting, CircuitPlayer(hero), CourtEffectKind.HouseRetaliation);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.Duelled);
        Assert.Equal(-7, world.HouseConnectionOf(hero, other)!.Value.Regard);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(100, false)]
    [InlineData(100, true)]
    public void RulingHeirsRememberWhetherAlliancePartnersKeptTheirPact(int donorSilver, bool inherited)
    {
        CampaignSetup setup = Border(51, reverse: true);
        CampaignWorld world = CampaignWorld.Create(setup);
        Character old = world.RulerOf(0)!;
        Character other = world.RulerOf(1)!;
        Character mother = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Post == CharacterPost.Courtier
            && p.Sex == Sex.Female && p.House != other.House);
        world.Factions[0].Silver = 500;
        world.Advance([new DiplomacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0,
            Target = 1, Action = DiplomaticAction.SendGift, Silver = 100 }]);
        Assert.Equal(400, world.Factions[0].Silver);
        Assert.Equal(8, world.HouseConnectionOf(old, other)!.Value.Regard);
        Character heir = Child(world, old, mother);
        world.HouseOf(old)!.Heir = heir.Id;
        world.Die(old, world.Day, CampaignEventKind.CharacterDied, 0);
        Assert.Equal(heir.Id, world.RulerOf(0)!.Id);
        Call(world, "ChangeOpinion", 0, 1, 40 - world.OpinionOf(0, 1));
        Call(world, "ChangeOpinion", 1, 0, 40 - world.OpinionOf(1, 0));

        PendingCourtEvent opportunity = WaitFor(world, heir, "house_crown");
        Answer(world, opportunity, 0, CourtEffectKind.HousePact);
        DiplomaticOffer offer = Assert.Single(world.Offers, item => item.From == 0 && item.To == 1
            && item.Action == DiplomaticAction.ProposeAlliance);
        Assert.False(world.Allied(0, 1));
        Assert.True(world.WouldAccept(offer));
        Assert.Equal((15, (HouseSupportMemory?)null), world.AllianceHousePact(offer));

        int edgeOpinion = CampaignWorld.AllianceScore - 15 - 6 + 5 - world.CourtReferralBonus(0, 1);
        Call(world, "ChangeOpinion", 1, 0, edgeOpinion - world.OpinionOf(1, 0));
        Assert.False(world.WouldAccept(offer));

        heir.Region = world.LocationOf(other);
        heir.ChangeRelation(other.Id, 100);
        heir.Silver = donorSilver;
        other.Silver = 2;
        int aidDay = world.Day;
        Assert.True(world.CanRequestHouseAid(other, heir));
        world.Advance([new RequestHouseAidCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, Donor = heir.Id }]);
        Assert.Equal(edgeOpinion, world.OpinionOf(1, 0));
        HouseSupportMemory? expected = donorSilver == 0 ? null
            : new HouseSupportMemory(heir.Id, other.Id, aidDay, CampaignWorld.HouseAidRequestLimit);
        Assert.Equal((donorSilver == 0 ? 15 : 25, expected), world.AllianceHousePact(offer));
        Assert.Equal(donorSilver > 0, world.WouldAccept(offer));

        int finalTrust = donorSilver == 0 ? 15 : 25;
        if (inherited)
        {
            Character nextMother = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Post == CharacterPost.Courtier
                && p.Sex == Sex.Female && p.Id != mother.Id && p.House != other.House);
            Character nextHeir = Child(world, heir, nextMother);
            world.HouseOf(heir)!.Heir = nextHeir.Id;
            world.Die(heir, world.Day, CampaignEventKind.CharacterDied, 0);
            Assert.Equal(nextHeir.Id, world.RulerOf(0)!.Id);
            finalTrust = 21;
        }

        world = Reload(world, setup);
        offer = Assert.IsType<DiplomaticOffer>(world.OfferById(offer.Id));
        Assert.Equal((finalTrust, expected), world.AllianceHousePact(offer));
        Assert.Equal(donorSilver > 0, world.WouldAccept(offer));
        Assert.True(world.CanAcceptDiplomaticOffer(offer));
        world.Advance([new AnswerOfferCommand { Tick = world.Tick, PlayerId = 1, Sequence = world.Tick + 1, OfferId = offer.Id, Accept = true }]);
        Assert.Null(world.AllianceHousePact(offer));
        Assert.True(world.Allied(0, 1));
    }

    [Theory]
    [InlineData(719UL, false)]
    [InlineData(853UL, true)]
    public void TwentyFourYearsOfHouseLifeDoNotNeedNamedCharacters(ulong seed, bool continents)
    {
        CampaignSetup setup = continents ? CampaignSetup.FromScenario(Content.Value, CampaignSetup.DefaultScenario, seed) : Border(seed);
        CampaignWorld world = CampaignWorld.Create(setup);
        var outcomes = new Dictionary<HouseEcho, int>();
        int years = 24;
        int royalAlliances = 0;
        for (int day = 1; day <= years * world.DaysPerYear; day++)
        {
            SetDay(world, day);
            // This fixture skips the ordinary ticks between days; settle due journeys first.
            Call(world, "TravellersStep");
            world.PeopleDaily(day);
            Call(world, "DiplomacyDaily", day);
            Call(world, "CourtEventsDaily");
            Call(world, "ChainsDaily");
            Call(world, "HouseMattersDaily");
            Call(world, "EnsureSouls");
            Call(world, "Meetings");
            Call(world, "FaithDaily");
            foreach (DiplomaticOffer offer in world.Offers.ToArray())
            {
                Call(world, "AnswerOffer", new AnswerOfferCommand
                {
                    Tick = world.Tick, PlayerId = offer.To, Sequence = 0, OfferId = offer.Id, Accept = world.WouldAccept(offer),
                });
            }

            // Clear travel for anyone whose daily decisions changed their eligibility to ride.
            Call(world, "TravellersStep");
            royalAlliances += world.Events.Count(item => item.Kind == CampaignEventKind.AllianceFormed);
            foreach (CampaignEvent item in world.Events)
            {
                if (item.HouseEcho is { ReachedAChild: true } echo && echo.Kind >= HouseEcho.Pact)
                {
                    outcomes[echo.Kind] = outcomes.GetValueOrDefault(echo.Kind) + 1;
                }
            }

            world.ClearEvents();
            if (day % (4 * world.DaysPerYear) == 0)
            {
                WorldInvariants.Check(world, day);
                world = Reload(world, setup);
            }
        }

        output.WriteLine($"Seed {seed}, {world.Day} days, {world.People.Count} people, {royalAlliances} royal alliances: {string.Join(", ", outcomes.Select(x => $"{x.Key}: {x.Value}"))}");
        Assert.True(outcomes.GetValueOrDefault(HouseEcho.Pact) > 0);
        Assert.True(outcomes.GetValueOrDefault(HouseEcho.Mediated) > 0, "No descendants sought mediation during the simulated years.");
        if (continents)
        {
            Assert.True(outcomes.GetValueOrDefault(HouseEcho.Reconciliation) > 0);
            Assert.True(outcomes.GetValueOrDefault(HouseEcho.Truce) > 0);
            Assert.True(outcomes.GetValueOrDefault(HouseEcho.RetaliationWon) + outcomes.GetValueOrDefault(HouseEcho.RetaliationLost)
                + outcomes.GetValueOrDefault(HouseEcho.Reproach) > 0);
        }
    }

    [Theory]
    [InlineData(107UL)]
    [InlineData(149UL)]
    [InlineData(193UL)]
    public void DescendantsCanBuildACourtshipOnAPeaceTheyKeep(ulong seed)
    {
        var (setup, world, parent, lord) = LocalStory(seed, favor: false);
        Character ancestor = world.CharacterById(parent.Mother)!;
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        lord.ChangeRelation(parent.Id, 100);
        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(parent), Sequence = 0, Other = lord.Id,
        }]);
        Answer(world, Assert.Single(world.PendingCourtEvents, e => e.Subject == parent.Id),
            CircuitPlayer(parent), CourtEffectKind.HouseReconciliation);
        HousePeace peace = Assert.Single(world.HousePeaceOf(parent)).Peace;
        Assert.Null(world.HouseMarriagePeace(parent, lord));

        Character spouse = UnrelatedMate(parent);
        Character heir = ChildOf(parent, spouse);
        Character lordMate = UnrelatedMate(lord, spouse.House);
        Character partner = Enumerable.Range(0, 16).Select(_ => ChildOf(lord, lordMate)).First(child => child.Sex != heir.Sex);
        heir.Silver = 12;
        SetDay(world, peace.Day + 3 * world.DaysPerYear);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = CircuitPlayer(heir), Sequence = 0, CharacterId = heir.Id }]);
        heir.ChangeRelation(partner.Id, 5 - heir.RelationWith(partner.Id));
        partner.ChangeRelation(heir.Id, 5 - partner.RelationWith(heir.Id));
        Assert.Null(world.ProposeObstacle(heir, partner, 0));
        Assert.Equal((peace, false), world.HouseMarriagePeace(heir, partner));
        Assert.Equal(partner.Id, Call(world, "SweetheartHere", heir, peace.Region));
        int beforeMeal = world.ProposalChance(heir, partner, 0);

        Call(world, "EnsureSouls");
        var meal = Assert.IsType<HousePeaceMeal>(world.QuoteHousePeaceMeal(heir, partner));
        world.Advance([new ShareHousePeaceMealCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(heir), Sequence = world.Tick, Meal = meal,
        }]);
        // Isolate the shared memory from the meal's ordinary increase in mutual regard.
        heir.ChangeRelation(partner.Id, 5 - heir.RelationWith(partner.Id));
        partner.ChangeRelation(heir.Id, 5 - partner.RelationWith(heir.Id));
        Assert.Equal((peace, true), world.HouseMarriagePeace(heir, partner));
        Assert.Equal(beforeMeal + 4, world.ProposalChance(heir, partner, 0));

        CampaignWorld reopened = Reload(world, setup);
        Character savedHeir = reopened.CharacterById(heir.Id)!;
        Character savedPartner = reopened.CharacterById(partner.Id)!;
        Assert.Equal((peace, true), reopened.HouseMarriagePeace(savedHeir, savedPartner));
        Call(reopened, "RememberHouseDeed", reopened.CharacterById(ancestor.Id)!, reopened.CharacterById(lord.Id)!, -18);
        Assert.Null(reopened.HouseMarriagePeace(savedHeir, savedPartner));
        Assert.Equal(Math.Max(5, beforeMeal - 6 - 20), reopened.ProposalChance(savedHeir, savedPartner, 0));
        Assert.Equal(-1, Call(reopened, "SweetheartHere", savedHeir, peace.Region));

        for (int attempt = 0; attempt < 12 && heir.Spouse < 0; attempt++)
        {
            SetDay(world, world.Day + CampaignWorld.RefusalDays + 1);
            world.Advance([new HeroProposeCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(heir), Sequence = world.Tick, SpouseId = partner.Id, Gift = 0,
            }]);
        }
        Assert.Equal(partner.Id, heir.Spouse);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HousePeaceHonoredAtMarriage
            && e.CharacterA == heir.Id && e.CharacterB == partner.Id && e.Value == peace.Region);
        var wedding = Assert.IsType<HouseWeddingRecollection>(world.RememberedHouseWedding(partner, heir));
        Assert.Equal((peace.Region, peace.Day), (wedding.Wedding.Region, wedding.Wedding.Value));
        Assert.Null(wedding.FeudDay);
        Assert.Equal(heir.Id, wedding.Wedding.Other);
        Assert.Equal(partner.Id, world.RememberedHouseWedding(heir, partner)?.Wedding.Other);

        SetDay(world, world.Day + world.DaysPerYear);
        Soul partnerSoul = world.SoulOf(partner.Id)!;
        for (int i = 0; i < Soul.MaxMemories + 2; i++)
            partnerSoul.Remember(new Memory(world.Day, MemoryKind.Met, parent.Id, peace.Region, i));
        Assert.Equal(Soul.MaxMemories, partnerSoul.Memories.Count);
        Assert.Equal(wedding, world.RememberedHouseWedding(partner, heir));

        reopened = Reload(world, setup);
        savedHeir = reopened.CharacterById(heir.Id)!;
        savedPartner = reopened.CharacterById(partner.Id)!;
        Assert.Equal(wedding, reopened.RememberedHouseWedding(savedPartner, savedHeir));
        Assert.Null(reopened.RememberedHouseWedding(savedPartner, reopened.CharacterById(parent.Id)!));
        Assert.Equal("m_house_wedding_peace", FreeTalk.Answer(reopened, "house_wedding", savedPartner, savedHeir)?.Reply.Id.Name);
        Call(reopened, "RememberHouseDeed", reopened.CharacterById(ancestor.Id)!, reopened.CharacterById(lord.Id)!, -18);
        Assert.Equal(wedding with { FeudDay = reopened.Day }, reopened.RememberedHouseWedding(savedPartner, savedHeir));
        Assert.Equal("m_house_wedding_feud", FreeTalk.Answer(reopened, "house_wedding", savedPartner, savedHeir)?.Reply.Id.Name);
        savedPartner.ChangeRelation(savedHeir.Id, -200);
        Assert.True(reopened.OpinionOf(savedPartner, savedHeir) <= -20);
        Assert.Equal("m_house_wedding_feud_strained", FreeTalk.Answer(reopened, "house_wedding", savedPartner, savedHeir)?.Reply.Id.Name);

        Character UnrelatedMate(Character person, int exclude = -1) => world.People.First(candidate => candidate.IsAlive
            && candidate.IsAdultAt(world.Day, world.DaysPerYear) && candidate.Sex != person.Sex && candidate.House != parent.House
            && candidate.House != ancestor.House && candidate.House != lord.House && candidate.House != exclude);

        Character ChildOf(Character person, Character mate)
        {
            Character child = person.Sex == Sex.Male ? Child(world, person, mate) : Child(world, mate, person);
            child.Post = CharacterPost.Drifter;
            child.Faction = -1;
            child.Region = peace.Region;
            return child;
        }
    }

    [Theory]
    [InlineData(107UL)]
    [InlineData(149UL)]
    [InlineData(193UL)]
    public void AProposalHeldBackByAFeudCanBeRememberedAfterTheFamiliesMakePeace(ulong seed)
    {
        var (setup, world, parent, lord) = LocalStory(seed, favor: false);
        Character ancestor = world.CharacterById(parent.Mother)!;
        SetDay(world, world.Day + world.DaysPerYear / 8 + 1);
        Call(world, "RememberHouseDeed", ancestor, lord, -24);
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);

        Character mate = UnrelatedMate(parent);
        Character heir = Descendant(parent, mate);
        Character otherMate = UnrelatedMate(lord, mate.House);
        Character partner = Enumerable.Range(0, 16).Select(_ => Descendant(lord, otherMate))
            .First(child => child.Sex != heir.Sex);
        int player = CircuitPlayer(heir);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = heir.Id }]);
        heir.ChangeRelation(partner.Id, 10 - heir.RelationWith(partner.Id));
        partner.ChangeRelation(heir.Id, 10 - partner.RelationWith(heir.Id));
        heir.Silver = 50;
        Assert.Null(world.ProposeObstacle(heir, partner, 10));
        Assert.False(world.ReopenedHouseMatch(heir, partner));
        Assert.True(world.FeudBarsMarriage(heir, partner, Assert.IsType<HouseConnection>(world.HouseConnectionOf(heir, partner))));

        int chance = world.ProposalChance(heir, partner, 10);
        while (DeterministicRandom.FromState(world.Random.State).NextInt(100) is var roll && (roll < chance || roll >= chance + 20))
            world.Random.NextInt(100);
        world.Advance([new HeroProposeCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = world.Tick, SpouseId = partner.Id, Gift = 10,
        }]);
        Assert.Equal(-1, heir.Spouse);
        Assert.Equal(50, heir.Silver);
        Assert.Contains(world.Events, e => e.CharacterA == heir.Id && e.CharacterB == partner.Id
            && e.HouseEcho?.Kind == HouseEcho.MarriageRefused);

        parent = world.CharacterById(parent.Id)!;
        lord.ChangeRelation(parent.Id, 100);
        PendingCourtEvent hearing = DiscussPeace(world, parent, lord);
        Answer(world, hearing, CircuitPlayer(parent), CourtEffectKind.HouseReconciliation);

        world = Reload(world, setup);
        heir = world.CharacterById(heir.Id)!;
        partner = world.CharacterById(partner.Id)!;
        Assert.True(world.ReopenedHouseMatch(heir, partner));
        Assert.Equal("m_house_match_reopened", FreeTalk.Answer(world, "past", partner, heir)?.Reply.Id.Name);
        int withMemory = world.ProposalChance(heir, partner, 0);
        world.SoulOf(partner.Id)!.Memories.RemoveAll(memory => memory.Kind == MemoryKind.HouseMatchRemembered && memory.Other == heir.Id);
        Assert.False(world.ReopenedHouseMatch(heir, partner));
        Assert.Equal(withMemory - 4, world.ProposalChance(heir, partner, 0));
        Assert.NotEqual("m_house_match_reopened", FreeTalk.Answer(world, "past", partner, heir)?.Reply.Id.Name);

        Character UnrelatedMate(Character person, int exclude = -1) => world.People.First(candidate => candidate.IsAlive
            && candidate.IsAdultAt(world.Day, world.DaysPerYear) && candidate.Sex != person.Sex && candidate.House != parent.House
            && candidate.House != ancestor.House && candidate.House != lord.House && candidate.House != exclude);

        Character Descendant(Character person, Character spouse)
        {
            Character child = person.Sex == Sex.Male ? Child(world, person, spouse) : Child(world, spouse, person);
            child.Post = CharacterPost.Drifter;
            child.Faction = -1;
            return child;
        }
    }


    public enum WeddingWitness { Present, Away, Strained, Distrusted }

    [Theory]
    [InlineData(107UL, WeddingWitness.Present)]
    [InlineData(149UL, WeddingWitness.Present)]
    [InlineData(193UL, WeddingWitness.Away)]
    [InlineData(107UL, WeddingWitness.Strained)]
    [InlineData(149UL, WeddingWitness.Distrusted)]
    public void ATrustedMarriedCoupleCanVouchForItsHousesAfterTheFeudReturns(ulong seed, WeddingWitness witness)
    {
        var (setup, world, hero, other) = LocalStory(seed, favor: false);
        Character elder = world.CharacterById(hero.Mother)!;
        int town = hero.Region;
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        other.ChangeRelation(hero.Id, 100);
        Answer(world, Discuss(), CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);
        HousePeace earlier = Assert.Single(world.HousePeaceOf(hero)).Peace;

        Character first = ChildOf(hero);
        Character second = Enumerable.Range(0, 16).Select(_ => ChildOf(other, first)).First(child => child.Sex != first.Sex);
        SetDay(world, world.Day + world.DaysPerYear);
        Call(world, "EnsureSouls");
        Call(world, "Marry", first, second, int.MinValue);
        Assert.Equal(earlier.Day, world.RememberedHouseWedding(first, second)?.Wedding.Value);
        Assert.Equal(earlier.Day, world.RememberedHouseWedding(second, first)?.Wedding.Value);
        hero.ChangeRelation(first.Id, 30 - hero.RelationWith(first.Id));
        int relativeTrust = witness == WeddingWitness.Distrusted ? 0 : 30;
        other.ChangeRelation(second.Id, relativeTrust - other.RelationWith(second.Id));
        if (witness == WeddingWitness.Away)
            second.Region = world.LinksOf(town).First();
        if (witness == WeddingWitness.Strained)
            second.ChangeRelation(first.Id, -20 - second.RelationWith(first.Id));

        Call(world, "RememberHouseDeed", elder, other, -24);
        SetDay(world, earlier.Day + 3 * world.DaysPerYear);
        world = Reload(world, setup);
        hero = world.CharacterById(hero.Id)!;
        other = world.CharacterById(other.Id)!;
        HouseConnection feud = Assert.IsType<HouseConnection>(world.HouseConnectionOf(hero, other));
        Assert.True(feud.Regard < 0);
        Soul listener = world.SoulOf(other.Id)!;
        int disposition = (listener.FacetOf(Facet.Compassion) + listener.FacetOf(Facet.Temperance)) / 4;
        other.ChangeRelation(hero.Id, -9 - disposition - feud.Regard - 27 - other.RelationWith(hero.Id));
        PendingCourtEvent meeting = Discuss();
        Assert.Null(world.HouseMealPrecedent(meeting));
        bool supported = witness == WeddingWitness.Present;
        Assert.Equal(supported ? new HouseWeddingSupport(first.Id, second.Id) : (HouseWeddingSupport?)null,
            world.HouseWeddingPrecedent(meeting));
        Answer(world, meeting, CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);
        Assert.Equal(supported, world.HouseConnectionOf(hero, other) is null);
        Assert.Equal(!supported, Assert.Single(world.HousePeaceOf(hero)).FeudReturned);

        PendingCourtEvent Discuss()
        {
            world.Advance([new DiscussHouseTieCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = world.Tick, Other = other.Id,
            }]);
            return Assert.Single(world.PendingCourtEvents, pending => pending.Subject == hero.Id && pending.Other == other.Id);
        }

        Character ChildOf(Character parent, Character? otherChild = null)
        {
            Character mate = world.People.First(person => person.IsAlive && person.IsAdultAt(world.Day, world.DaysPerYear)
                && person.Sex != parent.Sex && person.House != elder.House && person.House != hero.House
                && person.House != other.House && person.Id != otherChild?.Father && person.Id != otherChild?.Mother);
            Character child = parent.Sex == Sex.Male ? Child(world, parent, mate) : Child(world, mate, parent);
            child.Post = CharacterPost.Drifter;
            child.Faction = -1;
            child.Region = town;
            return child;
        }
    }

    [Theory]
    [InlineData(107UL, ChildhoodResponse.HearThem, CourtEffectKind.HouseReconciliation, true, 0)]
    [InlineData(149UL, ChildhoodResponse.GiveResponsibility, CourtEffectKind.HouseTruce, true, 0)]
    [InlineData(193UL, ChildhoodResponse.HearThem, CourtEffectKind.HouseTruce, false, 0)]
    [InlineData(107UL, ChildhoodResponse.GiveResponsibility, CourtEffectKind.HouseReconciliation, false, 0)]
    [InlineData(149UL, ChildhoodResponse.Unresolved, CourtEffectKind.HouseReconciliation, false, 0)]
    [InlineData(149UL, ChildhoodResponse.GiveResponsibility, CourtEffectKind.HouseTruce, true, 12)]
    public void AnAdultHeirCanUseTheLessonTheirParentsTaughtWhenTheFeudReturns(
        ulong seed, ChildhoodResponse upbringing, CourtEffectKind proposal, bool supported, int offerHeadroom)
    {
        var (setup, world, heir, other, elder, teacher, _) = GrowHeirOfHousePeace(seed, upbringing);
        Call(world, "RememberHouseDeed", elder, other, -24);
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        world = Reload(world, setup);
        heir = world.CharacterById(heir.Id)!;
        other = world.CharacterById(other.Id)!;

        HouseConnection feud = Assert.IsType<HouseConnection>(world.HouseConnectionOf(heir, other));
        Assert.True(feud.Regard < 0);
        Soul listener = world.SoulOf(other.Id)!;
        int disposition = (listener.FacetOf(Facet.Compassion) + listener.FacetOf(Facet.Temperance)) / 4;
        int offer = proposal == CourtEffectKind.HouseTruce ? 45 : 27;
        other.ChangeRelation(heir.Id, offerHeadroom - 9 - disposition - feud.Regard - offer - other.RelationWith(heir.Id));
        PendingCourtEvent meeting = DiscussPeace(world, heir, other);
        Assert.Null(world.HouseMealPrecedent(meeting));
        Assert.Null(world.HouseWeddingPrecedent(meeting));
        ChildhoodEpisode? precedent = world.HouseLessonPrecedent(meeting, proposal);
        Assert.Equal(supported, precedent.HasValue);
        if (supported)
            Assert.Equal((heir.Id, teacher), (precedent!.Value.Child, precedent.Value.Teacher));
        Answer(world, meeting, CircuitPlayer(heir), proposal);
        Assert.Equal(supported || offerHeadroom > 0, proposal == CourtEffectKind.HouseTruce ? world.HouseTruceEndOf(heir, other) > world.Day
            : world.HouseConnectionOf(heir, other) is null);

        bool decisive = supported && offerHeadroom == 0;
        HouseEchoDetails receipt = Assert.Single(world.Events, e => e.HouseEcho?.CourtEvent == meeting.Id).HouseEcho!.Value;
        Assert.Equal(decisive ? heir.Id : -1, receipt.LessonSpeaker);
        CampaignWorld restored = Reload(world, setup);
        Character restoredHeir = restored.CharacterById(heir.Id)!;
        Character restoredOther = restored.CharacterById(other.Id)!;
        var memories = restored.SoulOf(other.Id)!.Memories.Where(m => m.Kind == MemoryKind.AcceptedAfterHouseLesson);
        if (decisive)
        {
            Memory remembered = Assert.Single(memories);
            Assert.Equal((heir.Id, world.LocationOf(other), (int)upbringing), (remembered.Other, remembered.Region, remembered.Value));
            string expected = proposal == CourtEffectKind.HouseTruce ? "m_house_lesson_truce" : "m_house_lesson_accord";
            Assert.Equal(expected, FreeTalk.Answer(restored, "past", restoredOther, restoredHeir)?.Reply.Id.Name);
        }
        else
        {
            Assert.Empty(memories);
        }
    }

    [Theory]
    [InlineData(107UL, ChildhoodResponse.GiveResponsibility, true, false, true)]
    [InlineData(149UL, ChildhoodResponse.GiveResponsibility, true, false, true)]
    [InlineData(193UL, ChildhoodResponse.HearThem, true, false, false)]
    [InlineData(107UL, ChildhoodResponse.Unresolved, true, false, false)]
    [InlineData(149UL, ChildhoodResponse.GiveResponsibility, false, false, false)]
    [InlineData(193UL, ChildhoodResponse.GiveResponsibility, true, true, false)]
    public void AnHeirCanReadTheAgreementFromChildhoodWhenTheCrownChangesFaith(
        ulong seed, ChildhoodResponse upbringing, bool trusted, bool renewFeud, bool expected)
    {
        var (setup, world, heir, ruler, elder, teacher, peace) = GrowHeirOfHousePeace(seed, upbringing);
        if (renewFeud)
            Call(world, "RememberHouseDeed", elder, ruler, -24);

        heir.Post = CharacterPost.Courtier;
        heir.Faction = ruler.Faction;
        heir.Loyalty = 70;
        heir.ChangeRelation(ruler.Id, 20 - heir.RelationWith(ruler.Id));
        ruler.ChangeRelation(heir.Id, (trusted ? 20 : 5) - ruler.RelationWith(heir.Id));
        Call(world, "EnsureSouls");
        foreach (Character person in new[] { heir, ruler })
        {
            Soul soul = world.SoulOf(person.Id)!;
            soul.Tempered = true;
            soul.Facets[(int)Facet.Piety] = 80;
        }

        var adoption = ContentId.Parse("core:faith/first_light");
        int oldFaith = world.FaithIndexOf(ContentId.Parse("core:faith/mandate"));
        int newFaith = world.FaithIndexOf(adoption);
        world.ForceFaith(ruler, oldFaith);
        world.ForceFaith(heir, oldFaith);
        world.AddPiety(ruler, 1000);
        world = Reload(world, setup);
        heir = world.CharacterById(heir.Id)!;
        ruler = world.CharacterById(ruler.Id)!;
        Assert.Equal(expected ? (1, 1) : (0, 0), world.PreviewHousePeaceProtectionsAtConversion(ruler, newFaith));
        world.Advance([new AdoptFaithCommand { Tick = world.Tick, PlayerId = ruler.Faction, Sequence = 0, Faith = adoption }]);

        bool Honored(CampaignEvent e) => e.Kind == CampaignEventKind.HousePeaceHonoredInFaith && e.CharacterA == heir.Id;
        Assert.Equal(newFaith, world.FaithOf(ruler));
        Assert.Equal(oldFaith, world.FaithOf(heir));
        Assert.Equal(expected ? 70 : renewFeud ? 50 : 55, heir.Loyalty);
        if (!expected)
        {
            Assert.DoesNotContain(world.Events, Honored);
            return;
        }

        CampaignEvent testimony = Assert.Single(world.Events, Honored);
        Assert.Equal((ruler.Id, teacher, oldFaith, peace.Region),
            (testimony.CharacterB, testimony.People, testimony.Value, testimony.Amount));
        world = Reload(world, setup);
        heir = world.CharacterById(heir.Id)!;
        ruler = world.CharacterById(ruler.Id)!;
        Assert.Contains(world.SoulOf(heir.Id)!.Memories, memory => memory.Kind == MemoryKind.FaithKeptByWrittenAccord
            && memory.Other == ruler.Id && memory.Value == oldFaith && memory.Region == peace.Region);
        Call(world, "FaithTickStep");
        Assert.Equal(70, heir.Loyalty);
        Assert.DoesNotContain(world.Events, Honored);
        Assert.Equal("m_faith_written_accord_heard", FreeTalk.Answer(world, "past", heir, ruler)?.Reply.Id.Name);
        ruler.ChangeRelation(heir.Id, 5 - ruler.RelationWith(heir.Id));
        heir.ChangeRelation(ruler.Id, -35 - heir.RelationWith(ruler.Id));
        Assert.True(world.OpinionOf(heir, ruler) < 12);
        Call(world, "FaithTickStep");
        Assert.Equal(69, heir.Loyalty);
        Assert.Equal("m_faith_written_accord_uneasy", FreeTalk.Answer(world, "past", heir, ruler)?.Reply.Id.Name);
    }

    [Theory]
    [InlineData(107UL, true, false, true)]
    [InlineData(149UL, true, false, true)]
    [InlineData(193UL, false, false, false)]
    [InlineData(107UL, true, true, false)]
    public void AWrittenFaithAccordCanBeHonoredByTheNextRuler(ulong seed, bool writtenBefore, bool feudReturns, bool honored)
    {
        var (setup, world, believer, ruler, elder, _, peace) = GrowHeirOfHousePeace(seed, ChildhoodResponse.GiveResponsibility);
        int faction = ruler.Faction, believerId = believer.Id, previousId = ruler.Id;
        believer.Post = CharacterPost.Courtier;
        believer.Faction = faction;
        believer.Loyalty = 70;
        believer.ChangeRelation(ruler.Id, 20 - believer.RelationWith(ruler.Id));
        ruler.ChangeRelation(believer.Id, (writtenBefore ? 20 : 5) - ruler.RelationWith(believer.Id));
        Call(world, "EnsureSouls");
        SetZealous(world, believer);
        SetZealous(world, ruler);

        ContentId adoption = ContentId.Parse("core:faith/first_light");
        int oldFaith = world.FaithIndexOf(ContentId.Parse("core:faith/mandate"));
        int newFaith = world.FaithIndexOf(adoption);
        world.ForceFaith(believer, oldFaith);
        world.ForceFaith(ruler, oldFaith);
        Convert(world, ruler);
        Assert.Equal(writtenBefore, world.SoulOf(believer.Id)!.Memories.Any(m => m.Kind == MemoryKind.FaithKeptByWrittenAccord && m.Other == previousId));

        Character mother = world.People.First(person => person.IsAlive && person.Sex == Sex.Female && person.House != elder.House
            && person.House != ruler.House && person.Id != believer.Id);
        Character successor = Child(world, ruler, mother);
        successor.Post = CharacterPost.Courtier;
        int successorId = successor.Id;
        SetDay(world, world.Day + world.DaysPerYear / 4);
        world.HouseOf(ruler)!.Heir = successor.Id;
        world.Die(ruler, world.Day, CampaignEventKind.CharacterDied, faction);
        Assert.Equal(successorId, world.RulerOf(faction)!.Id);
        if (feudReturns)
            Call(world, "RememberHouseDeed", elder, successor, -24);

        believer.Loyalty = 70;
        believer.ChangeRelation(successor.Id, 14 - believer.RelationWith(successor.Id));
        successor.ChangeRelation(believer.Id, 5 - successor.RelationWith(believer.Id));
        world.ForceFaith(successor, oldFaith);
        Call(world, "EnsureSouls");
        SetZealous(world, successor);
        if (honored && seed == 149)
            world.SoulOf(believerId)!.Remember(new Memory(world.Day - 1, MemoryKind.FaithKeptUnderHousePeace,
                successorId, peace.Region, oldFaith));

        world = Reload(world, setup);
        believer = world.CharacterById(believerId)!;
        successor = world.CharacterById(successorId)!;
        Assert.Equal(honored ? (1, 1) : (0, 0), world.PreviewHousePeaceProtectionsAtConversion(successor, newFaith));
        Convert(world, successor);
        bool Inherited(CampaignEvent item) => item.Kind == CampaignEventKind.InheritedFaithAccordHonored && item.CharacterA == believerId;
        Assert.Equal(newFaith, world.FaithOf(successor));
        Assert.Equal(oldFaith, world.FaithOf(believer));
        if (!honored)
        {
            Assert.True(believer.Loyalty < 70);
            Assert.DoesNotContain(world.Events, Inherited);
            return;
        }

        Assert.Equal(70, believer.Loyalty);
        CampaignEvent renewed = Assert.Single(world.Events, Inherited);
        Assert.Equal((successorId, oldFaith, peace.Region), (renewed.CharacterB, renewed.Value, renewed.Amount));
        world = Reload(world, setup);
        believer = world.CharacterById(believerId)!;
        successor = world.CharacterById(successorId)!;
        Assert.Equal("m_faith_inherited_accord", FreeTalk.Answer(world, "past", believer, successor)?.Reply.Id.Name);
        world.SoulOf(believerId)!.Memories.RemoveAll(memory => memory.Kind == MemoryKind.FaithKeptByWrittenAccord);
        Call(world, "FaithTickStep");
        Assert.Equal(70, believer.Loyalty);
        Assert.DoesNotContain(world.Events, Inherited);

        void Convert(CampaignWorld campaign, Character lord)
        {
            campaign.AddPiety(lord, 1000);
            campaign.Advance([new AdoptFaithCommand { Tick = campaign.Tick, PlayerId = faction, Sequence = campaign.Tick, Faith = adoption }]);
        }

        static void SetZealous(CampaignWorld campaign, Character person)
        {
            Soul soul = campaign.SoulOf(person.Id)!;
            soul.Tempered = true;
            soul.Facets[(int)Facet.Piety] = 80;
        }
    }


    [Theory]
    [InlineData(107UL, ChildhoodResponse.HearThem, true, false, 6)]
    [InlineData(149UL, ChildhoodResponse.GiveResponsibility, true, false, 3)]
    [InlineData(193UL, ChildhoodResponse.HearThem, false, false, 3)]
    [InlineData(107UL, ChildhoodResponse.HearThem, true, true, 0)]
    public void ATrustedHeirCanBringBothFamiliesStoriesToAnInheritance(
        ulong seed, ChildhoodResponse upbringing, bool trusted, bool renewedFeud, int expectedSupport)
    {
        var (setup, world, heir, witness, elder, teacher, peace) = GrowHeirOfHousePeace(seed, upbringing);
        witness.ChangeRelation(heir.Id, (trusted ? 24 : 5) - witness.RelationWith(heir.Id));
        heir.ChangeRelation(witness.Id, 20 - heir.RelationWith(witness.Id));
        if (renewedFeud)
            Call(world, "RememberHouseDeed", elder, witness, -24);

        Character late = world.CharacterById(heir.Father)!;
        int court = witness.Faction;
        late.Faction = heir.Faction = court;
        late.Post = heir.Post = CharacterPost.Courtier;
        int fief = world.LandRegions.First(region => region != world.CapitalOf(court) && world.Regions[region].Owner == court);
        late.Fief = fief;
        Call(world, "EnsureSouls");
        world = Reload(world, setup);
        heir = world.CharacterById(heir.Id)!;
        late = world.CharacterById(late.Id)!;
        witness = world.CharacterById(witness.Id)!;
        int before = witness.RelationWith(heir.Id);

        world.Die(late, world.Day, CampaignEventKind.CharacterDied, court);

        Assert.Equal(fief, heir.Fief);
        var support = world.Events.Where(e => e.Kind == CampaignEventKind.HousePeaceHonoredAtInheritance && e.CharacterB == heir.Id).ToArray();
        if (expectedSupport == 0)
        {
            Assert.Empty(support);
            Assert.True(witness.RelationWith(heir.Id) < before);
            return;
        }

        CampaignEvent receipt = Assert.Single(support);
        Assert.Equal((witness.Id, expectedSupport == 6 ? teacher : -1, fief, peace.Region, expectedSupport),
            (receipt.CharacterA, receipt.People, receipt.Region, receipt.Value, receipt.Amount));
        Assert.Equal(before + expectedSupport, witness.RelationWith(heir.Id));
        var memoryKind = expectedSupport == 6 ? MemoryKind.BackedHeirWhoHeardBothHouses : MemoryKind.BackedHeirUnderHousePeace;
        CampaignWorld restored = Reload(world, setup);
        Assert.Contains(restored.SoulOf(witness.Id)!.Memories, memory => memory.Kind == memoryKind
            && memory.Other == heir.Id && memory.Region == fief && memory.Value == peace.Day);
    }

    private static (CampaignSetup Setup, CampaignWorld World, Character Heir, Character Ruler,
        Character Elder, int Teacher, HousePeace Peace) GrowHeirOfHousePeace(ulong seed, ChildhoodResponse upbringing)
    {
        var (setup, world, hero, other) = LocalStory(seed, favor: false);
        Character elder = world.CharacterById(hero.Mother)!;
        hero.House = elder.House;
        int town = hero.Region;
        SetDay(world, world.Day + world.DaysPerYear / 12 + 1);
        other.ChangeRelation(hero.Id, 100);
        Answer(world, DiscussPeace(world, hero, other), CircuitPlayer(hero), CourtEffectKind.HouseReconciliation);
        HousePeace peace = Assert.Single(world.HousePeaceOf(hero)).Peace;

        Character first = DescendantOf(hero);
        Character second = Enumerable.Range(0, 16).Select(_ => DescendantOf(other, first)).First(child => child.Sex != first.Sex);
        SetDay(world, peace.Day + world.DaysPerYear);
        Call(world, "EnsureSouls");
        Call(world, "Marry", first, second, int.MinValue);
        Assert.Equal(peace.Day, world.RememberedHouseWedding(first, second)?.Wedding.Value);
        Claim(first);
        first.Silver = 40;

        Character father = first.Sex == Sex.Male ? first : second;
        Character mother = first.Sex == Sex.Female ? first : second;
        var heir = (Character)Call(world, "NewChild", father, mother, world.Day, -1, town)!;
        int lessonDay = (heir.BirthDay + 14 * world.DaysPerYear + 6) / 7 * 7;
        SetDay(world, lessonDay);
        Call(world, "ChildhoodDaily", lessonDay);
        ChildhoodEpisode lesson = Assert.Single(world.ChildhoodOf(heir.Id));
        Assert.Equal(ChildhoodExample.HousePeace, lesson.Example);
        if (upbringing != ChildhoodResponse.Unresolved)
        {
            world.Advance([new ChildhoodLessonCommand
            {
                Tick = world.Tick, PlayerId = CircuitPlayer(first), Sequence = world.Tick, Child = heir.Id,
                Stage = lesson.Stage, Response = upbringing, ExpectedExample = ChildhoodExample.HousePeace,
            }]);
            Assert.Equal(upbringing, Assert.Single(world.ChildhoodOf(heir.Id)).Response);
        }

        int adulthood = world.ChildhoodStageEndDay(heir, 1);
        SetDay(world, adulthood);
        world.PeopleDaily(adulthood);
        Assert.True(heir.IsAdultAt(world.Day, world.DaysPerYear));
        heir.Region = other.Region = town;
        first.Region = second.Region = world.LinksOf(town).First();
        Claim(heir);
        return (setup, world, heir, other, elder, first.Id, peace);

        void Claim(Character actor) => world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(actor), Sequence = world.Tick, CharacterId = actor.Id,
        }]);

        Character DescendantOf(Character parent, Character? otherChild = null)
        {
            Character mate = world.People.First(person => person.IsAlive && person.IsAdultAt(world.Day, world.DaysPerYear)
                && person.Sex != parent.Sex && person.House != elder.House && person.House != hero.House
                && person.House != other.House && person.Id != otherChild?.Father && person.Id != otherChild?.Mother);
            Character child = parent.Sex == Sex.Male ? Child(world, parent, mate) : Child(world, mate, parent);
            child.Post = CharacterPost.Drifter;
            child.Faction = -1;
            child.Region = town;
            return child;
        }
    }

    private static PendingCourtEvent DiscussPeace(CampaignWorld world, Character actor, Character other)
    {
        world.Advance([new DiscussHouseTieCommand
        {
            Tick = world.Tick, PlayerId = CircuitPlayer(actor), Sequence = world.Tick, Other = other.Id,
        }]);
        return Assert.Single(world.PendingCourtEvents, pending => pending.Subject == actor.Id && pending.Other == other.Id);
    }

    private static (CampaignSetup, CampaignWorld, Character, Character) LocalStory(ulong seed, bool favor)
    {
        CampaignSetup setup = Border(seed);
        CampaignWorld world = CampaignWorld.Create(setup);
        Character other = world.RulerOf(0)!;
        Character ancestor = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Post == CharacterPost.Courtier
            && p.Sex == Sex.Female && p.House != other.House);
        Character father = world.People.Where(p => p.IsAlive && p.Post == CharacterPost.Courtier
            && p.Sex == Sex.Male && p.House != other.House && p.House != ancestor.House)
            .OrderByDescending(p => p.Faction == 0).First();
        RememberChoice(world, ancestor, other, favor);
        Character hero = Child(world, father, ancestor);
        hero.Post = CharacterPost.Drifter;
        hero.Faction = -1;
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = CircuitPlayer(hero), Sequence = 0, CharacterId = hero.Id }]);
        Assert.True(world.IsHero(hero.Id));
        Assert.Equal(favor ? 7 : -7, world.HouseConnectionOf(hero, other)!.Value.Regard);
        return (setup, world, hero, other);
    }

    private static Character Child(CampaignWorld world, Character father, Character mother) =>
        (Character)Call(world, "NewChild", father, mother, -18 * world.DaysPerYear, 0, world.CapitalOf(0))!;

    private static void RememberChoice(CampaignWorld world, Character subject, Character other, bool favor)
    {
        subject.TraitA = favor ? CharacterTrait.Scholarly : CharacterTrait.Cruel;
        subject.TraitB = favor ? CharacterTrait.Charming : CharacterTrait.Stubborn;
        ContentId id = ContentId.Parse(favor ? "core:event/old_friend" : "core:event/slander");
        world.FireChainStep(Content.Value.GetCourtEvent(id), subject, new ScheduledCourtEvent(id, subject.Id, other.Id, subject.Faction, world.Day));
    }

    private static CampaignSetup Border(ulong seed, bool reverse = false)
    {
        CampaignSetup baseMap = CampaignSetup.BorderWar(Content.Value, seed, reverse ? Cheonwon : Hanmoe, reverse ? Hanmoe : Cheonwon);
        return new CampaignSetup(Content.Value, seed, baseMap.Factions, [], baseMap.Regions,
            calendar: baseMap.Calendar) { Wars = "none" };
    }

    private static PendingCourtEvent WaitFor(CampaignWorld world, Character subject, string kind, int within = 26)
    {
        int until = world.Day + within;
        while (world.Day <= until)
        {
            foreach (PendingCourtEvent pending in world.PendingCourtEvents)
            {
                if (pending.Subject == subject.Id && world.Content.GetCourtEvent(pending.EventId).Other == kind)
                {
                    return pending;
                }
            }

            SetDay(world, world.Day + 1);
            Call(world, "HouseMattersDaily");
        }

        throw new InvalidOperationException($"No {kind} event for {subject.Id} through day {world.Day}.");
    }

    private static void Answer(CampaignWorld world, PendingCourtEvent pending, int player, CourtEffectKind effect)
    {
        CourtEventDef def = world.Content.GetCourtEvent(pending.EventId);
        int option = Enumerable.Range(0, def.Options.Count).Single(i => def.Options[i].Effects.Any(e => e.Kind == effect));
        world.Advance([new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = player, Sequence = world.Tick, EventId = pending.Id, Option = option }]);
    }

    private static int CircuitPlayer(Character hero) => CampaignWorld.HeroPlayerId(hero.Id);

    private static void SetDay(CampaignWorld world, int day) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, day * CampaignWorld.TicksPerDay);

    private static object? Call(CampaignWorld world, string method, params object[] args) =>
        typeof(CampaignWorld).GetMethod(method, Private)!.Invoke(world, args);

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        var a = new StateHasher();
        var b = new StateHasher();
        world.WriteHash(a);
        restored.WriteHash(b);
        Assert.Equal(a.Finish(), b.Finish());
        return restored;
    }
}
