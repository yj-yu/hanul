using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRoadMemoryTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void ARealHaltIsIncludedAfterAnInTransitSave()
    {
        (CampaignWorld world, Character rider, int to) = Setup();
        int from = rider.Region;
        int departure = world.Tick;
        int player = CampaignWorld.HeroPlayerId(rider.Id);
        int expected = world.RideTicks(rider, from, to);
        Travel(world, rider, to);
        for (int i = 0; i < 100; i++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        int progress = Assert.IsType<int>(world.RecordedRoadProgress(rider));
        Assert.InRange(progress, 1, 999);
        world.Advance(new SimCommand[] { new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Halt = true } });
        Assert.True(world.IsHalted(rider));
        for (int i = 0; i < CampaignWorld.TicksPerHour; i++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.Empty(world.RecentRoadLegs(rider.Id));
        Assert.Equal(progress, world.RecordedRoadProgress(rider));
        Assert.Equal(progress, world.RoadGreetingProgress(rider));
        byte[] snapshot = Save(world);
        CampaignWorld resumed = NewWorld();
        resumed.Load(new SimReader(snapshot));
        Assert.Equal(snapshot, Save(resumed));
        Assert.Equal(progress, resumed.RecordedRoadProgress(resumed.CharacterById(rider.Id)!));
        Assert.Equal(progress, resumed.RoadGreetingProgress(resumed.CharacterById(rider.Id)!));
        var go = new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Halt = false };
        world.Advance(new SimCommand[] { go });
        resumed.Advance(new SimCommand[] { go });
        Finish(world, rider);
        Finish(resumed, resumed.CharacterById(rider.Id)!);
        Assert.Null(world.RecordedRoadProgress(rider));
        RoadLeg note = Assert.Single(world.RecentRoadLegs(rider.Id));
        Assert.Equal((from, to, departure, expected, world.Tick - 1), (note.From, note.To, note.Departure, note.ExpectedTicks, note.Arrival));
        Assert.Equal(CampaignWorld.TicksPerHour + 1, note.HaltedTicks);
        Assert.True(note.ElapsedTicks >= expected + note.HaltedTicks);
        Assert.Equal(note, Assert.Single(resumed.RecentRoadLegs(rider.Id)));
        Assert.Equal(Hash(world), Hash(resumed));
        CampaignWorld readAgain = NewWorld();
        readAgain.Load(new SimReader(Save(world)));
        Assert.Equal(note, Assert.Single(readAgain.RecentRoadLegs(rider.Id)));
    }

    [Fact]
    public void OnlyCompletedLegsReplaceARecordInTheSameDirection()
    {
        (CampaignWorld world, Character rider, int to) = Setup();
        int from = rider.Region;
        byte[] beforeTravel = Save(world);
        CampaignWorld loaded = NewWorld();
        loaded.Load(new SimReader(beforeTravel));
        Assert.Empty(loaded.RecentRoadLegs(rider.Id));
        Assert.Equal(beforeTravel, Save(loaded));

        Travel(world, rider, to);
        Finish(world, rider);
        RoadLeg outward = Assert.Single(world.RecentRoadLegs(rider.Id));
        Travel(world, rider, from);
        Travel(world, rider, to);
        Assert.Equal(to, rider.Region);
        Assert.Equal(-1, rider.TravelTo);
        Assert.Equal(outward, Assert.Single(world.RecentRoadLegs(rider.Id)));

        Travel(world, rider, from);
        Finish(world, rider);
        Assert.Equal(new[] { (to, from), (from, to) }, world.RecentRoadLegs(rider.Id).Select(l => (l.From, l.To)));
        Travel(world, rider, to);
        Finish(world, rider);
        IReadOnlyList<RoadLeg> memory = world.RecentRoadLegs(rider.Id);
        Assert.Equal(new[] { (from, to), (to, from) }, memory.Select(l => (l.From, l.To)));
        Assert.True(memory[0].Arrival > outward.Arrival);
    }

    private static CampaignWorld NewWorld() => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")));

    private static (CampaignWorld, Character, int) Setup()
    {
        CampaignWorld world = NewWorld();
        Character hero = world.People.First(p => world.MayTravel(p) && !world.IsSea(p.Region) && world.CityAt(p.Region) is not null);
        hero.Silver = 300;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id } });
        Way way = world.Ways.Where(w => w.A == hero.Region || w.B == hero.Region)
            .MinBy(w => world.RideTicks(hero, hero.Region, w.Other(hero.Region)))!;
        return (world, hero, way.Other(hero.Region));
    }

    private static void Travel(CampaignWorld world, Character hero, int destination) =>
        world.Advance(new SimCommand[] { new TravelCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, Region = destination,
        } });

    private static void Finish(CampaignWorld world, Character hero)
    {
        int goal = hero.TravelTo;
        int limit = hero.ArriveTick + CampaignWorld.TicksPerDay;
        while (hero.TravelTo >= 0 && world.Tick < limit)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.Equal(goal, hero.Region);
        Assert.Equal(-1, hero.TravelTo);
    }

    private static byte[] Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer.ToArray();
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        world.WriteHash(hash);
        return hash.Finish();
    }
}
