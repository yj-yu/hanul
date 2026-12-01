using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignFormerCaptiveGuidanceTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFormerCaptiveTravelsToASecondRegionAndRevealsAMarchableRouteOnceAcrossSaveAndLoad(bool guideArrivesLast)
    {
        var test = Start();
        AssertMemory(test.World, test.Hero, MemoryKind.ReleasedCaptive, test.Captive, test.Prison);
        AssertMemory(test.World, test.Captive, MemoryKind.ReleasedBy, test.Hero, test.Prison);
        Assert.Equal(RegionKnowledge.Unknown, test.World.ExplorerOf(test.Hero)!.Regions[test.Target]);

        CampaignWorld restored = Reload(test.World, test.Setup);
        CampaignEvent before = ReachAndReadAdvice(test.World, test, guideArrivesLast);
        CampaignEvent after = ReachAndReadAdvice(restored, test, guideArrivesLast);
        Assert.Equal(before, after);
        Assert.Equal(Hash(test.World), Hash(restored));
        Assert.Equal(test.Hero, after.CharacterB);
        Assert.Equal(test.Captive, after.CharacterA);
        Assert.Equal(test.Meeting, after.Region);
        Assert.Equal(test.Target, after.Value);
        Assert.Equal(test.Via, after.Amount);
        Assert.Equal(RegionKnowledge.Known, restored.ExplorerOf(test.Hero)!.Regions[after.Value]);
        AssertMemory(restored, test.Hero, MemoryKind.CaptiveAdviceReceived, test.Captive, test.Meeting);
        AssertMemory(restored, test.Captive, MemoryKind.CaptiveAdviceGiven, test.Hero, test.Meeting);

        restored = Reload(restored, test.Setup);
        March(restored, test.Army, test.Via);
        AdvanceUntil(restored, () => WithArmyAt(restored, test.Army, test.Via), 10);
        March(restored, test.Army, test.Target);
        AdvanceUntil(restored, () => WithArmyAt(restored, test.Army, test.Target), 12);
        Assert.Equal(RegionKnowledge.Visited, restored.ExplorerOf(test.Hero)!.Regions[test.Target]);
        AssertMemory(restored, test.Hero, MemoryKind.CaptiveAdviceReceived, test.Captive, test.Meeting);
        Assert.DoesNotContain(restored.Events, IsAdvice);
    }

    [Theory]
    [InlineData("same place")]
    [InlineData("same day")]
    [InlineData("in transit")]
    [InlineData("grudge")]
    [InlineData("already charted")]
    [InlineData("recaptured")]
    [InlineData("dead")]
    public void AReunionDoesNotProduceUnwarrantedAdvice(string barrier)
    {
        var test = Start();
        CampaignWorld world = test.World;
        Character guide = world.CharacterById(test.Captive)!;
        Explorer explorer = world.ExplorerOf(test.Hero)!;
        int place = barrier == "same place" ? test.Prison : test.Meeting;
        Army army = world.ArmyById(test.Army)!;
        army.Node = place;
        guide.Region = place;

        switch (barrier)
        {
            case "same place":
                break;
            case "same day":
                Advance(world);
                Assert.Equal(0, world.Day);
                Assert.DoesNotContain(world.Events, IsAdvice);
                return;
            case "in transit":
                guide.TravelTo = test.Via;
                guide.ArriveTick = world.Tick + CampaignWorld.TicksPerDay * 7;
                break;
            case "grudge":
                guide.ChangeRelation(test.Hero, -150);
                break;
            case "already charted":
                Array.Fill(explorer.Regions, RegionKnowledge.Known);
                break;
            case "recaptured":
                world.Capture(guide, 1, place);
                Assert.DoesNotContain(world.SoulOf(test.Captive)!.Memories, memory => memory.Kind == MemoryKind.ReleasedBy);
                world.Advance(new SimCommand[]
                {
                    new PrisonerCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, CharacterId = guide.Id, Fate = PrisonerFate.Release },
                });
                Assert.Equal(CharacterPost.Drifter, guide.Post);
                break;
            case "dead":
                world.Die(guide, world.Day, CampaignEventKind.CharacterDied, -1);
                break;
        }

        AdvanceUntil(world, () => world.Day >= 3, 3);
        Assert.DoesNotContain(world.Events, IsAdvice);
        Assert.DoesNotContain(world.SoulOf(test.Hero)!.Memories, memory => memory.Kind == MemoryKind.CaptiveAdviceReceived);
    }

    private static CampaignEvent ReachAndReadAdvice(CampaignWorld world, Scenario test, bool guideArrivesLast)
    {
        Character guide = world.CharacterById(test.Captive)!;
        guide.TravelTo = test.Meeting;
        guide.ArriveTick = world.Tick + world.TravelTicks(test.Prison, test.Meeting)
            + (guideArrivesLast ? CampaignWorld.TicksPerDay * 2 : 0);
        March(world, test.Army, test.Meeting);
        AdvanceUntil(world, () => world.Events.Any(IsAdvice), 7);
        Assert.True(WithArmyAt(world, test.Army, test.Meeting));
        Assert.Equal(test.Meeting, guide.Region);
        Assert.Equal(-1, guide.TravelTo);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Arrived && e.CharacterA == test.Captive && e.Region == test.Meeting);
        return Assert.Single(world.Events, IsAdvice);
    }

    private static bool WithArmyAt(CampaignWorld world, int army, int region) =>
        world.ArmyById(army) is { State: ArmyState.Idle } host && host.Node == region;

    private static void March(CampaignWorld world, int army, int region) =>
        world.Advance(new SimCommand[]
        {
            new ArmyMoveCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = army, Target = world.RegionData(region).Id },
        });

    private static bool IsAdvice(CampaignEvent e) => e.Kind == CampaignEventKind.CaptiveRoadAdvice;

    private static void AssertMemory(CampaignWorld world, int person, MemoryKind kind, int other, int place) =>
        Assert.Single(world.SoulOf(person)!.Memories, memory => memory.Kind == kind && memory.Other == other && memory.Region == place);

    private static Scenario Start()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 611, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.RulerOf(0)!;
        Army army = world.Armies.First(a => a.IsAlive && a.Faction == 0);
        Character guide = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Army < 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        var route = (from start in Enumerable.Range(0, world.RegionCount)
                     where !world.IsSea(start)
                     from meeting in world.LinksOf(start)
                     where !world.IsSea(meeting)
                     from via in world.LinksOf(meeting)
                     where !world.IsSea(via) && via != start
                     from target in world.LinksOf(via)
                     where !world.IsSea(target) && target != start && !world.LinksOf(start).Contains(target)
                         && target != meeting && !world.LinksOf(meeting).Contains(target)
                     orderby world.LinkLength(start, meeting) + world.LinkLength(meeting, via) + world.LinkLength(via, target)
                     select (start, meeting, via, target)).First();

        int prison = route.start;
        foreach (int region in new[] { prison, route.meeting, route.via, route.target })
        {
            world.Regions[region].Owner = 0;
        }
        foreach (Army other in world.Armies.Where(a => a.Faction == 1))
        {
            other.Node = world.CapitalOf(1);
        }
        army.Node = prison;
        army.EdgeFrom = prison;
        if (world.CharacterById(army.General) is { } prior && prior.Id != hero.Id)
        {
            prior.Army = -1;
        }
        hero.Army = army.Id;
        army.General = hero.Id;
        world.Capture(guide, 0, prison);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id },
            new PrisonerCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, CharacterId = guide.Id, Fate = PrisonerFate.Release },
        });
        Assert.Equal(CharacterPost.Drifter, guide.Post);
        guide.ChangeRelation(hero.Id, 50);
        // Isolate the route from unrelated fog changes. All other regions on this fixture map are charted.
        Array.Fill(world.ExplorerOf(hero.Id)!.Regions, RegionKnowledge.Known);
        world.ExplorerOf(hero.Id)!.Regions[route.target] = RegionKnowledge.Unknown;
        return new Scenario(setup, world, hero.Id, guide.Id, army.Id, prison, route.meeting, route.via, route.target);
    }

    private static void Advance(CampaignWorld world) => world.Advance(Array.Empty<SimCommand>());

    private static void AdvanceUntil(CampaignWorld world, Func<bool> done, int days)
    {
        int stop = world.Tick + CampaignWorld.TicksPerDay * days;
        while (!done() && world.Tick < stop)
        {
            Advance(world);
        }
        Assert.True(done(), $"Condition not reached at tick {world.Tick} (day {world.Day}).");
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        var reader = new SimReader(writer.WrittenMemory);
        restored.Load(reader);
        Assert.True(reader.EndOfData);
        Assert.Equal(Hash(world), Hash(restored));
        return restored;
    }

    private sealed record Scenario(CampaignSetup Setup, CampaignWorld World, int Hero, int Captive, int Army, int Prison, int Meeting, int Via, int Target);
}
