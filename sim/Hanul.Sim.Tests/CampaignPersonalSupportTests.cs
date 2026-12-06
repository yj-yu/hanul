using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignPersonalSupportTests
{
    private static readonly CampaignSetup Setup = CampaignSetup.FromScenario(
        ContentDatabase.LoadDirectory(RepoPaths.ContentRoot), ContentId.Parse("core:scenario/five_continents"), 59);

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AResidentRemembersHowThePlayerAnsweredWhenTheyMeetAgain(bool help, bool needsSilver)
    {
        var (world, region, resident, hero, _) = Town();
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        resident.Silver = needsSilver ? 12 : 50;
        resident.Stress = 50;
        hero.Silver = 20;
        Assert.Equal(needsSilver ? 6 : 0, world.PersonalSupportAskedOf(hero, resident)?.Silver);

        ContentId id = ContentId.Parse(help ? "core:interaction/zzz_personal_support"
            : "core:interaction/zzz_personal_support_decline");
        var interaction = world.InteractionList.Single(entry => entry.Id == id);
        Assert.Null(world.InteractionObstacle(hero, resident, interaction));
        if (needsSilver && help)
        {
            hero.Silver = 0;
            Assert.Equal("silver", world.InteractionObstacle(hero, resident, interaction));
            hero.Silver = 20;
        }

        world.Advance([new InteractCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Target = resident.Id, Interaction = id }]);
        Assert.Equal(help && needsSilver ? 14 : 20, hero.Silver);
        Assert.Equal(needsSilver ? help ? 18 : 12 : 50, resident.Silver);
        Assert.Equal(help ? needsSilver ? 47 : 42 : 50, resident.Stress);
        Assert.Null(world.PersonalSupportAskedOf(hero, resident));

        var save = new SimWriter();
        world.Save(save);
        var reloaded = CampaignWorld.Create(Setup);
        reloaded.Load(new SimReader(save.WrittenMemory));
        hero = reloaded.CharacterById(hero.Id)!;
        resident = reloaded.CharacterById(resident.Id)!;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(reloaded, 10 * CampaignWorld.TicksPerDay);
        var memory = Assert.IsType<Memory>(Replies.PickWithMemory(reloaded, "past", true, resident, hero, 0, strict: true)?.Memory);
        Assert.Equal(help ? MemoryKind.PersonalSupportReceived : MemoryKind.PersonalSupportTurnedDown, memory.Kind);
        Assert.Equal(region, memory.Region);
        Assert.Null(Replies.PickWithMemory(reloaded, "past", true, resident, reloaded.People.First(person =>
            person.Id != resident.Id && person.Id != hero.Id), 0, strict: true)?.Memory);
    }

    [Theory]
    [InlineData(59, true)]
    [InlineData(63, true)]
    [InlineData(71, false)]
    public void FormerRecipientOffersOnlyWhatTheyCanSpareAndReturnsEachFavorOnce(int seed, bool helped)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(
            ContentDatabase.LoadDirectory(RepoPaths.ContentRoot), ContentId.Parse("core:scenario/five_continents"), (ulong)seed);
        var (world, _, resident, hero, stranger) = Town(setup);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true }]);
        hero.Silver = 20;
        resident.Silver = 12;
        ContentId first = ContentId.Parse(helped ? "core:interaction/zzz_personal_support"
            : "core:interaction/zzz_personal_support_decline");
        ContentId repay = ContentId.Parse("core:interaction/zzz_personal_support_provisions");
        world.Advance([new InteractCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Target = resident.Id, Interaction = first }]);
        var clock = typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!;
        clock.SetValue(world, 10 * CampaignWorld.TicksPerDay);
        var daily = world.DailyOf(hero.Id)!;
        daily.Rations = 0;
        resident.Silver = 19;
        Assert.Equal(0, world.FavorProvisionsFrom(hero, resident));
        hero.Silver = 2;
        Assert.Equal(0, world.FavorProvisionsFrom(hero, stranger));
        Assert.Equal(helped ? 1 : 0, world.FavorProvisionsFrom(hero, resident));
        resident.Silver = 45;
        daily.Rations = 1;
        Assert.Equal(0, world.FavorProvisionsFrom(hero, resident));
        daily.Rations = 0;
        Assert.Equal(helped ? 2 : 0, world.FavorProvisionsFrom(hero, resident));

        world.Advance([new InteractCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Target = resident.Id, Interaction = repay }]);
        Assert.Equal(helped ? 2 : 0, daily.Rations);
        Assert.Equal(helped ? 43 : 45, resident.Silver);
        Assert.Equal(2, hero.Silver);

        var save = new SimWriter();
        world.Save(save);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(save.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        restored.DailyOf(hero.Id)!.Rations = 0;
        Assert.Equal(0, restored.FavorProvisionsFrom(restored.CharacterById(hero.Id)!, restored.CharacterById(resident.Id)!));
        Assert.Equal(helped, restored.SoulOf(resident.Id)!.Memories.Any(m => m.Kind == MemoryKind.ReturnedPersonalSupport
            && m.Other == hero.Id && m.Value == 2));
    }

    [Theory]
    [InlineData(90, 50, true)]
    [InlineData(-100, 50, false)]
    [InlineData(90, 18, false)]
    public void AResidentsTrustChoosesWhomToAskButTheOtherPersonDecides(int opinion, int funds, bool accepted)
    {
        var (world, region, requester, contact, alternative) = Town();
        requester.Silver = 12;
        contact.Silver = funds;
        contact.ChangeRelation(requester.Id, opinion);
        alternative.Silver = 60;
        alternative.ChangeRelation(requester.Id, 90);

        world.TryPersonalSupport(region, [requester.Id, contact.Id, alternative.Id]);

        Assert.Equal(accepted ? 18 : 12, requester.Silver);
        Assert.Equal(accepted ? funds - 6 : funds, contact.Silver);
        Assert.Equal(60, alternative.Silver);
        Assert.Equal(accepted ? 85 : 80, requester.RelationWith(contact.Id));
        Assert.Contains(world.SoulOf(requester.Id)!.Memories, m => m.Other == contact.Id && m.Value == 6
            && m.Kind == (accepted ? MemoryKind.PersonalSupportReceived : MemoryKind.PersonalSupportTurnedDown));
        Assert.Contains(world.SoulOf(contact.Id)!.Memories, m => m.Other == requester.Id && m.Value == 6
            && m.Kind == (accepted ? MemoryKind.PersonalSupportGiven : MemoryKind.PersonalSupportDeclined));
        Assert.Equal(accepted, world.Events.Any(e => e.Kind == CampaignEventKind.PersonalSupport
            && e.CharacterA == requester.Id && e.CharacterB == contact.Id && e.Amount == 6));
    }

    [Fact]
    public void ListeningRelievesStressAndTheCooldownSurvivesSavingAndForgetting()
    {
        var (world, region, requester, contact, alternative) = Town();
        requester.Silver = 50;
        requester.Stress = 55;
        contact.Silver = 5;
        contact.ChangeRelation(requester.Id, 80);
        int[] people = [requester.Id, contact.Id, alternative.Id];

        world.TryPersonalSupport(region, people);

        Assert.Equal(47, requester.Stress);
        Assert.Equal(50, requester.Silver);
        Assert.Equal(5, contact.Silver);
        Assert.Contains(world.SoulOf(contact.Id)!.Memories, m => m.Other == requester.Id
            && m.Kind == MemoryKind.PersonalSupportGiven && m.Value == 0);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(Setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));

        restored.SoulOf(requester.Id)!.Memories.Clear();
        restored.SoulOf(contact.Id)!.Memories.Clear();
        ulong before = Hash(restored);
        restored.TryPersonalSupport(region, people);
        Assert.Equal(before, Hash(restored));
        Assert.Equal(47, restored.CharacterById(requester.Id)!.Stress);
    }

    [Fact]
    public void ARecentLossCanLeadToAConversationEvenWhenTheRequesterAlsoNeedsMoney()
    {
        var (world, region, requester, contact, alternative) = Town();
        requester.Silver = 12;
        requester.Stress = 10;
        contact.Silver = 60;
        contact.ChangeRelation(requester.Id, 90);
        world.SoulOf(requester.Id)!.Remember(new Memory(0, MemoryKind.Mourned, alternative.Id, region, (int)BondKind.Friend));

        world.TryPersonalSupport(region, [requester.Id, contact.Id, alternative.Id]);

        Assert.Equal(12, requester.Silver);
        Assert.Equal(60, contact.Silver);
        Assert.Equal(2, requester.Stress);
        Assert.Contains(world.SoulOf(requester.Id)!.Memories,
            m => m is { Kind: MemoryKind.PersonalSupportReceived, Value: 0 } && m.Other == contact.Id);
    }

    [Fact]
    public void AfterARefusalTheRequesterCanAskAnotherPerson()
    {
        var (world, region, requester, contact, alternative) = Town();
        requester.Silver = 12;
        contact.Silver = 60;
        contact.ChangeRelation(requester.Id, -100);
        alternative.Silver = 60;
        alternative.ChangeRelation(requester.Id, 90);
        int[] people = [requester.Id, contact.Id, alternative.Id];

        world.TryPersonalSupport(region, people);
        Assert.Contains(world.SoulOf(requester.Id)!.Memories,
            m => m.Kind == MemoryKind.PersonalSupportTurnedDown && m.Other == contact.Id);

        // Advance the cooldown clock while keeping the town fixture fixed.
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, 8 * CampaignWorld.TicksPerDay);
        contact.ChangeRelation(requester.Id, 200);
        world.TryPersonalSupport(region, people);

        Assert.Equal(60, contact.Silver);
        Assert.Equal(54, alternative.Silver);
        Assert.Contains(world.SoulOf(requester.Id)!.Memories,
            m => m.Kind == MemoryKind.PersonalSupportReceived && m.Other == alternative.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RememberedHelpCanMakeTheOtherPersonReturnTheFavor(bool remembers)
    {
        var (world, region, requester, contact, alternative) = Town();
        requester.Silver = 12;
        contact.Silver = 60;
        alternative.Silver = 60;
        Soul soul = world.SoulOf(contact.Id)!;
        soul.Tempered = false;
        contact.ChangeRelation(requester.Id, -world.OpinionOf(contact, requester));
        Assert.Equal(0, world.OpinionOf(contact, requester));
        if (remembers)
        {
            soul.Remember(new Memory(0, MemoryKind.PersonalSupportReceived, requester.Id, region, 4));
        }

        world.TryPersonalSupport(region, [requester.Id, contact.Id, alternative.Id]);

        Assert.Equal(remembers ? 18 : 12, requester.Silver);
        Assert.Equal(remembers ? 54 : 60, contact.Silver);
    }

    [Fact]
    public void TheDailyPlannerReachesAResidentBeyondTheFirstEightInTown()
    {
        CampaignWorld world = CampaignWorld.Create(Setup);
        int region = Enumerable.Range(0, world.RegionCount)
            .First(r => r % 12 == 8 && world.CityAt(r) is not null && world.Regions[r].Owner >= 0);
        int elsewhere = world.Regions[region].Owner == world.Regions[0].Owner ? 1 : 0;
        foreach (Character resident in world.People.Where(p => p.Region == region))
        {
            resident.Region = elsewhere;
        }
        var people = world.People.Where(p => p.Post == CharacterPost.Drifter && world.MayTravel(p)).Take(12).ToArray();
        foreach (Character person in people)
        {
            person.Region = region;
            person.Post = CharacterPost.Courtier;
            person.Faction = world.Regions[region].Owner;
            person.Loyalty = 100;
            person.Silver = 80;
            person.Relations.Clear();
            world.SoulOf(person.Id)!.RestUntil = 5;
        }

        Character requester = people[9];
        Character contact = people[10];
        requester.Silver = 13;
        requester.ChangeRelation(contact.Id, 90);
        contact.ChangeRelation(requester.Id, 90);
        for (int i = 0; i < CampaignWorld.TicksPerDay; i++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.Contains(world.SoulOf(requester.Id)!.Memories, m => m.Other == contact.Id
            && m.Kind == MemoryKind.PersonalSupportReceived);
    }

    private static (CampaignWorld World, int Region, Character Requester, Character Contact, Character Alternative) Town(CampaignSetup? setup = null)
    {
        CampaignWorld world = CampaignWorld.Create(setup ?? Setup);
        int region = Enumerable.Range(0, world.RegionCount).First(r => r % 4 == 0 && world.CityAt(r) is not null);
        Character[] people = world.People.Where(p => p.Post == CharacterPost.Drifter && world.MayTravel(p)).Take(3).ToArray();
        foreach (Character person in people)
        {
            person.Region = region;
            person.Relations.Clear();
        }
        people[0].ChangeRelation(people[1].Id, 80);
        people[0].ChangeRelation(people[2].Id, 45);
        return (world, region, people[0], people[1], people[2]);
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
