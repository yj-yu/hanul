using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

internal static class CampaignTestTravel
{
    // Story checks can complete during scheduled rest. Use the campaign clock to reach a legal departure.
    internal static void WaitForWake(CampaignWorld world, Character hero)
    {
        int wakeTick = world.DailyOf(hero.Id)?.SleepUntil ?? world.Tick;
        while (world.Tick < wakeTick)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    internal static void RideTo(CampaignWorld world, Character hero, int destination)
    {
        int[] previous = Enumerable.Repeat(-1, world.RegionCount).ToArray();
        var frontier = new Queue<int>();
        frontier.Enqueue(hero.Region);
        previous[hero.Region] = hero.Region;
        while (frontier.TryDequeue(out int region) && previous[destination] < 0)
        {
            foreach (int neighbour in world.LinksOf(region))
            {
                if (previous[neighbour] < 0)
                {
                    previous[neighbour] = region;
                    frontier.Enqueue(neighbour);
                }
            }
        }

        Assert.True(previous[destination] >= 0);
        var route = new Stack<int>();
        for (int region = destination; region != hero.Region; region = previous[region])
        {
            route.Push(region);
        }

        foreach (int next in route)
        {
            WaitForWake(world, hero);
            Assert.Null(world.TravelObstacle(hero, next));
            world.Advance(new SimCommand[] { new TravelCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, Region = next,
            }});
            int deadline = world.Day + 12;
            while ((hero.Region != next || hero.TravelTo >= 0) && world.Day < deadline)
            {
                world.Advance(Array.Empty<SimCommand>());
            }

            Assert.Equal(next, hero.Region);
            Assert.True(hero.TravelTo < 0, $"still traveling on day {world.Day}");
        }
    }
}
