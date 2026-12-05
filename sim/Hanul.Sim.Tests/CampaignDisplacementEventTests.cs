using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignDisplacementEventTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Opening = Event("opening");

    [Theory]
    [InlineData(false, 653UL, 0, "register", 7, 5)]
    [InlineData(false, 671UL, 1, "bench", 3, 2)]
    [InlineData(true, 654UL, 0, "register", 7, 5)]
    [InlineData(true, 674UL, 1, "bench", 3, 2)]
    public void RealResidencyAndPastDisplacementDriveAReunionAcrossWorlds(
        bool island, ulong seed, int answer, string ending, int firstChange, int secondChange)
    {
        CampaignSetup setup = Setup(island, seed);
        CampaignWorld world = CampaignWorld.Create(setup);
        var road = world.TradeRoutes.First(route => !route.BySea && world.RouteOpen(route));
        int home = road.A;
        int shelter = road.B;
        Character[] travelers = world.People.Where(person => world.MayTravel(person) && world.SoulOf(person.Id) is not null)
            .Take(3).ToArray();
        Assert.Equal(3, travelers.Length);
        Character hero = travelers[0];
        Character refugee = travelers[1];
        Character bystander = travelers[2];
        hero.Region = shelter;
        refugee.Region = home;
        refugee.TravelTo = -1;
        int heroId = hero.Id;
        int otherId = refugee.Id;
        int player = CampaignWorld.HeroPlayerId(heroId);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = heroId }]);
        world.SoulOf(otherId)!.RestUntil = 50;
        if (!island)
        {
            // Test a family case as well. The resident keeps their refuge instead of wandering away.
            hero.Spouse = otherId;
            refugee.Spouse = heroId;
        }
        bystander.Region = shelter;
        world.SoulOf(bystander.Id)!.RestUntil = 50;
        hero.ChangeRelation(bystander.Id, 90);

        string hardship = island ? "flood" : "war_refugees";
        int detail = Enumerable.Range(0, world.HardshipList.Count).Single(i => world.HardshipList[i].Id.Name == hardship);
        AdvanceTo(world, 1);
        Assert.Null(Pending(world, heroId, Opening));
        world.SoulOf(otherId)!.Remember(new Memory(world.Day, MemoryKind.DisplacedByHardship, -1, home, detail));

        // Set up the outbound leg, then let the real arrival and daily event queue run.
        refugee.TravelTo = shelter;
        refugee.ArriveTick = world.Tick + world.TravelTicks(home, shelter);
        int arrival = refugee.ArriveTick;
        while (world.Tick <= arrival)
        {
            world.Advance([]);
        }
        Assert.Equal(shelter, refugee.Region);
        for (int i = 0; i < 3 && Pending(world, heroId, Opening) is null; i++)
        {
            foreach (PendingCourtEvent unrelated in world.PendingCourtEvents.Where(item => item.Subject == heroId).ToArray())
            {
                Choose(world, player, unrelated.Id, 0);
            }

            AdvanceTo(world, world.Day + 1);
        }

        PendingCourtEvent? pending = Pending(world, heroId, Opening);
        Assert.True(pending is not null, $"Day {world.Day}, player at {world.LocationOf(hero)}, resident at {world.LocationOf(refugee)}, next {refugee.TravelTo}, memories: {string.Join(", ", world.SoulOf(otherId)!.Memories.Select(m => m.Kind))}");
        PendingCourtEvent opening = pending!;
        Assert.Equal(otherId, opening.Other);
        Memory discussed = Assert.Single(world.SoulOf(otherId)!.Memories, memory => memory.Kind == MemoryKind.DisplacementDiscussed);
        Assert.Equal(heroId, discussed.Other);
        Assert.Equal(home, discussed.Region);

        world = Reload(world, setup);
        PendingCourtEvent restoredOpening = Assert.IsType<PendingCourtEvent>(Pending(world, heroId, Opening));
        Assert.Equal(otherId, restoredOpening.Other);
        Assert.Equal(home, world.DisplacementOriginOf(restoredOpening));
        hero = world.CharacterById(heroId)!;
        refugee = world.CharacterById(otherId)!;
        Soul nature = world.SoulOf(heroId)!;
        Array.Clear(nature.Facets);
        nature.Facets[(int)Facet.Compassion] = 100;
        Assert.Equal(0, world.CourtEventAiChoice(restoredOpening));
        nature.Facets[(int)Facet.Compassion] = 0;
        nature.Facets[(int)Facet.Temperance] = 100;
        Assert.Equal(1, world.CourtEventAiChoice(restoredOpening));

        int before = refugee.RelationWith(heroId);
        Choose(world, player, opening.Id, answer);
        Assert.Equal(before + firstChange, refugee.RelationWith(heroId));
        ScheduledCourtEvent follow = Assert.Single(world.ScheduledCourtEvents, step => step.Subject == heroId);
        Assert.Equal(Event(ending), follow.EventId);
        Assert.Equal(otherId, follow.Other);

        CampaignTestTravel.RideTo(world, hero, home);
        AdvanceTo(world, follow.Day + 1);
        Assert.Null(Pending(world, heroId, follow.EventId));
        Assert.Contains(world.ScheduledCourtEvents, step => step == follow);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        refugee = world.CharacterById(otherId)!;
        CampaignTestTravel.RideTo(world, hero, shelter);
        // A generic road event may be pending when they meet. Answer it, then let the next dawn run.
        for (int i = 0; i < 4 && Pending(world, heroId, follow.EventId) is null; i++)
        {
            foreach (PendingCourtEvent unrelated in world.PendingCourtEvents.Where(item => item.Subject == heroId).ToArray())
            {
                Choose(world, player, unrelated.Id, 0);
            }

            AdvanceTo(world, world.Day + 1);
        }

        PendingCourtEvent? next = Pending(world, heroId, follow.EventId);
        Assert.True(next is not null, $"Day {world.Day}, player at {world.LocationOf(hero)}, resident at {world.LocationOf(refugee)}, next {refugee.TravelTo}");
        PendingCourtEvent reunion = next!;
        Assert.Equal(otherId, reunion.Other);
        int beforeReunion = refugee.RelationWith(heroId);
        Choose(world, player, reunion.Id, answer);
        Assert.Equal(beforeReunion + secondChange, refugee.RelationWith(heroId));
        AdvanceTo(world, world.Day + 4);
        Assert.Null(Pending(world, heroId, Opening));
        Assert.True(world.SoulOf(otherId)!.Memories.Count(memory => memory.Kind == MemoryKind.DisplacementDiscussed) <= 1);

    }

    private static CampaignSetup Setup(bool island, ulong seed)
    {
        ContentDatabase data = Content.Value;
        CampaignSetup board = island
            ? CampaignSetup.FromScenario(data, CampaignSetup.DefaultScenario, seed)
            : CampaignSetup.BorderWar(data, seed, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        if (!island)
        {
            return new CampaignSetup(data, seed, board.Factions, [], board.Regions, calendar: board.Calendar) { Wars = "none" };
        }

        ContentId dueok = ContentId.Parse("core:culture/dueok_fireisles");
        ContentId isle = ContentId.Parse("core:region/moltenisle");
        ContentId bay = ContentId.Parse("core:region/moltenbay");
        FactionSetup chief = board.Factions.First(faction => faction.Culture == dueok && !faction.Minor);
        return new CampaignSetup(data, seed, [chief with { Seat = isle, Holds = [isle, bay] }], [],
            board.Regions.Where(region => region.Id == isle || region.Id == bay).ToArray(),
            calendar: board.Calendar, drifters: 6) { Wars = "none" };
    }

    private static PendingCourtEvent? Pending(CampaignWorld world, int hero, ContentId id) =>
        world.PendingCourtEvents.SingleOrDefault(item => item.Subject == hero && item.EventId == id);

    private static ContentId Event(string suffix) => ContentId.Parse("core:event/zzz_displaced_account_" + suffix);

    private static void AdvanceTo(CampaignWorld world, int day)
    {
        while (world.Day < day)
        {
            world.Advance([]);
        }
    }

    private static void Choose(CampaignWorld world, int player, int eventId, int option) =>
        world.Advance([new ChooseCourtEventCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, EventId = eventId, Option = option,
        }]);

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        return restored;
    }
}
