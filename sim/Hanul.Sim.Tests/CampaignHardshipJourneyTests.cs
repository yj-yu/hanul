using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignHardshipJourneyTests
{
    [Fact]
    public void ADisplacedPersonRidesAndCarriesTheReasonAcrossASave()
    {
        ContentDatabase content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        CampaignSetup setup = CampaignSetup.FromScenario(content, ContentId.Parse("core:scenario/five_continents"), 674);
        CampaignWorld world = CampaignWorld.Create(setup);
        var simulation = new Simulation<CampaignWorld>(world);
        int origin = Enumerable.Range(0, world.RegionCount).First(region => !world.IsSea(region) && world.LinksOf(region).Any(link => !world.IsSea(link)));
        int refuge = world.LinksOf(origin).First(link => !world.IsSea(link));
        int hardship = Enumerable.Range(0, world.HardshipList.Count)
            .Single(index => world.HardshipList[index].Id == ContentId.Parse("core:hardship/war_refugees"));
        Character[] candidates = world.People.Where(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.Faction < 0 && person.IsAdultAt(world.Day, world.DaysPerYear) && person.HeldBy < 0 && person.Follows < 0).Take(64).ToArray();
        Assert.True(candidates.Length >= 18);
        Character played = candidates[0];
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(played.Id), Sequence = 0, CharacterId = played.Id });
        while (world.Tick < CampaignWorld.TicksPerDay - 1)
        {
            simulation.Step();
        }
        foreach (Character person in candidates)
        {
            person.Region = origin;
            person.TravelTo = -1;
            person.ArriveTick = -1;
        }
        world.BreakOut(origin, hardship);
        simulation.Step();

        Character refugee = candidates.Skip(1).First(person => world.SoulOf(person.Id)!.Memories
            .Any(memory => memory.Kind == MemoryKind.DisplacedByHardship));
        Assert.Equal(-1, played.TravelTo);
        Assert.Equal(origin, refugee.Region);
        Assert.Equal(refuge, refugee.TravelTo);
        Assert.Equal(CampaignWorld.TicksPerDay - 1 + world.TravelTicks(origin, refuge), refugee.ArriveTick);
        Memory memory = Assert.Single(world.SoulOf(refugee.Id)!.Memories, entry => entry.Kind == MemoryKind.DisplacedByHardship);
        Assert.Equal(new Memory(0, MemoryKind.DisplacedByHardship, -1, origin, hardship), memory);

        var snapshot = new SimWriter();
        world.Save(snapshot);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        loaded.Load(new SimReader(snapshot.ToArray()));
        var replay = new Simulation<CampaignWorld>(loaded);
        Assert.Equal(Hash(world), Hash(loaded));

        int due = refugee.ArriveTick;
        while (world.Tick <= due)
        {
            simulation.Step();
            replay.Step();
        }

        Assert.Equal(refuge, refugee.Region);
        Assert.Equal(refuge, loaded.CharacterById(refugee.Id)!.Region);
        Assert.Equal(Hash(world), Hash(loaded));
        CampaignEvent arrival = Assert.Single(world.Events, entry => entry.Kind == CampaignEventKind.Arrived
            && entry.CharacterA == refugee.Id && entry.Region == refuge);
        Assert.Equal(origin, arrival.Value);
        Assert.Contains(loaded.Events, entry => entry == arrival);

        ReplyDef talk = content.Replies.Single(reply => reply.Id.Name == "t_past_10");
        Assert.True(Replies.Fits(world, talk, "past", true, refugee, played, strict: true));
        Assert.False(Replies.Fits(world, talk, "past", true, played, refugee, strict: true));
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
