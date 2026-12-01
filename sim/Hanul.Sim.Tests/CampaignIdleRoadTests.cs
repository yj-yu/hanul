using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignIdleRoadTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IdlePeopleSetOffAndPhysicallyArrive(bool fair)
    {
        for (ulong seed = 630; seed < 646; seed++)
        {
            var setup = CampaignSetup.BorderWar(Content.Value, seed,
                ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
            CampaignWorld world = CampaignWorld.Create(setup);
            int market = world.CapitalOf(0);
            int origin = world.LinksOf(market).First(world.HasTown);
            Character[] neighbours = world.People.Where(world.MayTravel).ToArray();
            foreach (Character person in neighbours)
            {
                person.Region = origin;
                Soul soul = world.SoulOf(person.Id)!;
                soul.ClearAim();
                soul.RestUntil = world.Day + 7;
            }

            CampaignWorld control = Reload(setup, Save(world));
            if (fair)
            {
                int boon = Enumerable.Range(0, world.HardshipList.Count).Single(i => world.HardshipList[i].Id.Name == "great_fair");
                world.BreakOut(market, boon);
                Assert.True(world.Suffers(market, boon));
            }
            StepUntil(world, CampaignWorld.TicksPerDay);
            StepUntil(control, CampaignWorld.TicksPerDay);

            Character? traveller = neighbours.FirstOrDefault(person => person.Region == origin && person.TravelTo >= 0
                && (fair ? person.TravelTo == market && control.CharacterById(person.Id)!.TravelTo != market
                    : control.CharacterById(person.Id)!.TravelTo == person.TravelTo));
            if (traveller is null)
            {
                continue;
            }

            int to = traveller.TravelTo;
            Assert.Contains(to, world.LinksOf(origin));
            Assert.True(traveller.ArriveTick > world.Tick);
            Assert.Equal(origin, world.LocationOf(traveller));
            Assert.False(world.SoulOf(traveller.Id)!.HasAim);
            byte[] enRoute = Save(world);
            CampaignWorld restored = Reload(setup, enRoute);
            Assert.Equal(Hash(world), Hash(restored));
            Assert.Equal(enRoute, Save(restored));

            int arrival = traveller.ArriveTick;
            StepUntil(world, arrival);
            StepUntil(restored, arrival);
            Assert.Equal(origin, traveller.Region);
            Assert.Equal(to, traveller.TravelTo);
            world.Advance(Array.Empty<SimCommand>());
            restored.Advance(Array.Empty<SimCommand>());
            Assert.Equal(to, traveller.Region);
            Assert.Equal(-1, traveller.TravelTo);
            Assert.Contains(world.Events, ev => ev.Kind == CampaignEventKind.Arrived && ev.CharacterA == traveller.Id && ev.Region == to);
            Assert.Equal(Hash(world), Hash(restored));
            Assert.Equal(Save(world), Save(restored));
            return;
        }

        Assert.Fail(fair ? "No fair drew a traveller on these deterministic seeds." : "No idle journey started on these deterministic seeds.");
    }

    private static void StepUntil(CampaignWorld world, int tick)
    {
        while (world.Tick < tick)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static byte[] Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer.ToArray();
    }

    private static CampaignWorld Reload(CampaignSetup setup, byte[] bytes)
    {
        CampaignWorld world = CampaignWorld.Create(setup);
        var reader = new SimReader(bytes);
        world.Load(reader);
        Assert.True(reader.EndOfData);
        return world;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
