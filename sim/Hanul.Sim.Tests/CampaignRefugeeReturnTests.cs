using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRefugeeReturnTests
{
    [Theory]
    [InlineData("true relief", true)]
    [InlineData("two legs", true)]
    [InlineData("reopened road", true)]
    [InlineData("safe detour", true)]
    [InlineData("spouse waits", true)]
    [InlineData("child waits", false)]
    [InlineData("remote news", false)]
    [InlineData("fabricated news", false)]
    [InlineData("legacy news", false)]
    [InlineData("different relief", false)]
    [InlineData("crisis continues", false)]
    public void ARefugeeActsOnGenuineLocalReliefNews(string news, bool returns)
    {
        ContentDatabase content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        CampaignSetup setup = CampaignSetup.BorderWar(content, 644, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        int hardship = Enumerable.Range(0, world.HardshipList.Count)
            .Single(index => world.HardshipList[index].Id.Name == "flood");
        int distance = news == "two legs" ? 2 : 1;
        var route = (from shelter in Enumerable.Range(0, world.RegionCount)
                     where !world.IsSea(shelter)
                     from approach in world.LinksOf(shelter)
                     where !world.IsSea(approach) && world.TradeWarClosureBetween(shelter, approach) == WartimeTradeClosure.None
                     from home in (distance == 1 ? new[] { approach } : world.LinksOf(approach).ToArray())
                     where !world.IsSea(home) && world.Regions[home].Owner == 0 && world.Hops(shelter, home) == distance
                         && world.TradeWarClosureBetween(approach, home) == WartimeTradeClosure.None
                     from ordinary in world.LinksOf(shelter)
                     where !world.IsSea(ordinary) && world.Hops(ordinary, home) >= distance
                     where news != "reopened road" || world.LinksOf(shelter)
                         .All(next => world.IsSea(next) || world.WayBetween(shelter, next) >= 0)
                     where news != "safe detour" || (world.WayBetween(shelter, home) >= 0
                         && world.Hops(ordinary, home) == 1
                         && world.Regions[shelter].Owner == world.Regions[home].Owner
                         && world.Regions[ordinary].Owner == world.Regions[home].Owner
                         && world.TradeWarClosureBetween(shelter, ordinary) == WartimeTradeClosure.None
                         && world.TradeWarClosureBetween(ordinary, home) == WartimeTradeClosure.None
                         && !world.Armies.Any(army => army.IsAlive && army.Node == ordinary))
                     select (Shelter: shelter, Home: home, Ordinary: ordinary)).First();
        Character courier = world.RulerOf(0)!;
        Character refugee = world.People.First(world.MayTravel);
        refugee.Region = route.Shelter;
        refugee.Spouse = -1;
        refugee.Children = 0;
        Character? family = null;
        if (news is "spouse waits" or "child waits")
        {
            family = world.People.First(person => person.Id != refugee.Id && world.MayTravel(person));
            family.Region = route.Shelter;
            world.SoulOf(family.Id)!.RestUntil = 12;
            if (news == "spouse waits")
            {
                refugee.Spouse = family.Id;
                family.Spouse = refugee.Id;
            }
            else
            {
                family = world.BearChild(refugee, family, -5 * world.DaysPerYear);
            }
        }

        Soul soul = world.SoulOf(refugee.Id)!;
        soul.RestUntil = 2;
        soul.Remember(new Memory(0, MemoryKind.DisplacedByHardship, -1, route.Home, hardship));
        if (news == "crisis continues")
        {
            world.BreakOut(route.Home, hardship);
        }
        StepUntil(world, CampaignWorld.TicksPerDay);
        if (news == "spouse waits")
        {
            family!.Region = route.Shelter;
            family.TravelTo = -1;
            family.ArriveTick = -1;
            world.LifeOrNew(family).BusyUntil = world.Tick + 3 * CampaignWorld.TicksPerDay;
        }

        Rumour rumour = world.StartRumour(RumourKind.ReliefDelivered, courier.Id, -1, route.Home, courier.Faction, 3,
            planter: news == "fabricated news" ? courier.Id : -1)!;
        if (news != "legacy news")
        {
            rumour.NoteReliefCargo(news == "different relief" ? (hardship + 1) % world.HardshipList.Count : hardship);
        }
        if (news != "remote news")
        {
            rumour.Tell(route.Shelter);
        }
        int aim = Enumerable.Range(0, world.AimList.Count).First(i => world.AimList[i].Kind == AimKind.Wander);
        soul.Aim = aim;
        soul.Target = route.Ordinary;
        soul.Since = world.Day;
        soul.RestUntil = 0;
        int end = world.Tick + 3 * CampaignWorld.TicksPerDay;
        if (news == "safe detour")
        {
            world.Ways[world.WayBetween(route.Shelter, route.Home)].Camp = 7;
        }
        if (news == "reopened road")
        {
            int homeRoad = world.WayBetween(route.Shelter, route.Home);
            Assert.True(homeRoad >= 0);
            foreach (int next in world.LinksOf(route.Shelter).Where(next => !world.IsSea(next)))
            {
                world.Ways[world.WayBetween(route.Shelter, next)].Camp = 7;
            }
            while (!soul.Memories.Any(item => item.Kind == MemoryKind.ReturningAfterRelief) && world.Tick < end)
            {
                world.Advance(Array.Empty<SimCommand>());
            }

            Assert.Contains(soul.Memories, item => item.Kind == MemoryKind.ReturningAfterRelief);
            Assert.Equal(route.Shelter, refugee.Region);
            Assert.Equal(-1, refugee.TravelTo);
            Assert.Equal(-1, world.RefugeeReturnDestination(refugee));
            Assert.Equal(route.Home, world.RefugeeWaitingForHomeRoad(refugee));
            world.Ways[homeRoad].Camp = 0;
            Assert.Equal(-1, world.RefugeeWaitingForHomeRoad(refugee));
            end = world.Tick + 3 * CampaignWorld.TicksPerDay;
        }
        if (family is not null)
        {
            while (!soul.Memories.Any(item => item.Kind == MemoryKind.StayedWithFamilyAfterRelief) && world.Tick < end)
            {
                world.Advance(Array.Empty<SimCommand>());
            }

            Memory stayed = Assert.Single(soul.Memories, item => item.Kind == MemoryKind.StayedWithFamilyAfterRelief);
            Assert.InRange(stayed.Day, 1, world.Day);
            Assert.Equal(new Memory(stayed.Day, MemoryKind.StayedWithFamilyAfterRelief, courier.Id, route.Home, route.Shelter), stayed);
            Assert.Equal(-1, refugee.TravelTo);
            Assert.Equal(route.Ordinary, soul.Target);
            StepUntil(world, world.Tick + CampaignWorld.TicksPerDay);
            Assert.Equal(-1, refugee.TravelTo);
            Assert.Single(soul.Memories, item => item.Kind == MemoryKind.StayedWithFamilyAfterRelief);
            var held = new SimWriter();
            world.Save(held);
            CampaignWorld reloaded = CampaignWorld.Create(setup);
            reloaded.Load(new SimReader(held.WrittenMemory));
            Assert.Equal(Hash(world), Hash(reloaded));
            Assert.Contains(stayed, reloaded.SoulOf(refugee.Id)!.Memories);

            ReplyDef personal = content.Replies.Single(item => item.Id.Name == "t_past_zz_refuge_family_courier");
            Assert.True(Replies.Fits(reloaded, personal, "past", true, reloaded.CharacterById(refugee.Id)!,
                reloaded.CharacterById(courier.Id)!, strict: true));
            Assert.False(Replies.Fits(world, personal, "past", true, refugee, world.RulerOf(1)!, strict: true));
            Assert.Equal(-1, world.RefugeeReturnDestination(refugee));
            if (news == "child waits")
            {
                StepUntil(world, (stayed.Day + 4) * CampaignWorld.TicksPerDay);
                int resumesBy = world.Tick + 2 * CampaignWorld.TicksPerDay;
                while (refugee.TravelTo < 0 && world.Tick < resumesBy)
                {
                    world.Advance(Array.Empty<SimCommand>());
                }

                Assert.Equal(route.Ordinary, refugee.TravelTo);
                Assert.Equal(-1, world.RefugeeReturnDestination(refugee));
                return;
            }

            family.Region = route.Home;
            end = world.Tick + 3 * CampaignWorld.TicksPerDay;
        }

        while (refugee.TravelTo < 0 && world.Tick < end)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.Equal(route.Shelter, refugee.Region);
        if (returns)
        {
            int nextDistance = news == "safe detour" ? distance : distance - 1;
            Assert.Equal(nextDistance, world.Hops(refugee.TravelTo, route.Home));
            Assert.Equal(route.Home, world.RefugeeReturnDestination(refugee));
        }
        else
        {
            Assert.Equal(route.Ordinary, refugee.TravelTo);
            Assert.Equal(-1, world.RefugeeReturnDestination(refugee));
        }
        Assert.Equal(route.Ordinary, soul.Target);
        if (!returns)
        {
            Assert.DoesNotContain(soul.Memories, memory => memory.Kind == MemoryKind.ReturningAfterRelief);
            return;
        }

        Assert.Contains(soul.Memories, memory => memory.Kind == MemoryKind.ReturningAfterRelief && memory.Other == courier.Id);
        var save = new SimWriter();
        world.Save(save);
        CampaignWorld replay = CampaignWorld.Create(setup);
        replay.Load(new SimReader(save.WrittenMemory));
        int arrivesBy = world.Tick + 8 * CampaignWorld.TicksPerDay;
        while ((refugee.Region != route.Home || refugee.TravelTo >= 0) && world.Tick < arrivesBy)
        {
            StepUntil(world, world.Tick + 1);
            StepUntil(replay, replay.Tick + 1);
        }
        Assert.Equal(route.Home, refugee.Region);
        Assert.Equal(Hash(world), Hash(replay));
        Memory returned = Assert.Single(soul.Memories, memory => memory.Kind == MemoryKind.ReturnedAfterRelief);
        Assert.Equal(route.Home, returned.Region);
        Assert.Equal(courier.Id, returned.Other);
        Assert.DoesNotContain(soul.Memories, memory => memory.Kind == MemoryKind.ReturningAfterRelief);
        ReplyDef reply = content.Replies.Single(item => item.Id.Name == "t_past_11");
        Assert.True(Replies.Fits(world, reply, "past", true, refugee, courier, strict: true));
        Assert.False(Replies.Fits(world, reply, "past", true, refugee, world.RulerOf(1)!, strict: true));
    }

    private static void StepUntil(CampaignWorld world, int tick)
    {
        while (world.Tick < tick)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
