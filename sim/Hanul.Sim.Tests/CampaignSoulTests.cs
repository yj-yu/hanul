using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Souls: people who are not played take up aims of their own and ride after them, offer themselves at lords' seats,
/// meet and talk, swear kinship, wed and duel; talk of what they do spreads a region at a time; new wanderers keep
/// coming; and all of it hashes, saves, loads and thinks the same on one core or many.
/// </summary>
public sealed class CampaignSoulTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId WorldWar = ContentId.Parse("core:scenario/world_war");

    [Fact]
    public void ContentGivesAimsRumourLinesAndTalksOfEveryTone()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 1, Hanmoe, Cheonwon));
        Assert.True(world.AimList.Count >= 10);
        foreach (RumourKind kind in Enum.GetValues<RumourKind>())
        {
            Assert.Contains(world.RumourLines, r => r.Kind == kind);
        }

        foreach (TalkTone tone in Enum.GetValues<TalkTone>())
        {
            Assert.Contains(world.TalkList, t => t.Tone == tone);
        }

        foreach (AimDef aim in world.AimList.Where(a => a.Kind is not (AimKind.Duty or AimKind.Rank)))
        {
            Assert.Contains(world.TalkList, t => t.Tone == TalkTone.Aim && t.Aim == aim.Kind);
        }
    }

    [Fact]
    public void PeopleOfTheRoadTakeUpAimsRideAfterThemAndSeeThemThrough()
    {
        Simulation<CampaignWorld> simulation = Border(201);
        CampaignWorld world = simulation.World;
        var events = new List<CampaignEvent>();
        StepDays(simulation, 40, events);

        Assert.Contains(events, e => e.Kind == CampaignEventKind.AimTaken);
        Assert.Contains(events, e => e.Kind == CampaignEventKind.AimFulfilled);
        Assert.True(world.People.Sum(p => world.SoulOf(p.Id)?.Steps ?? 0) > 0, "nobody rode anywhere of their own will");
        Assert.True(world.People.Sum(p => world.SoulOf(p.Id)?.Fulfilled ?? 0) > 0);
        Assert.Contains(world.People, p => p.Deeds.Any(d => d.Kind == DeedKind.FulfilledAim));
        Check(world);
    }

    [Fact]
    public void ADrifterWhoRidesToALordsSeatIsTakenIntoTheCourt()
    {
        Simulation<CampaignWorld> simulation = Border(202);
        CampaignWorld world = simulation.World;
        Character drifter = Drifter(world);
        int seat = world.CapitalOf(0);
        Character ruler = world.RulerOf(0)!;
        drifter.Region = seat;
        drifter.Fame = 200;
        drifter.ChangeRelation(ruler.Id, 100);
        Soul soul = world.SoulOf(drifter.Id)!;
        soul.Aim = AimIndex(world, AimKind.Service);
        soul.Target = seat;
        soul.TargetFaction = 0;
        soul.TargetPerson = ruler.Id;
        soul.Since = world.Day;

        var events = new List<CampaignEvent>();
        StepDays(simulation, 1, events);
        Assert.Equal(0, drifter.Faction);
        Assert.Equal(CharacterPost.Courtier, drifter.Post);
        Assert.Contains(events, e => e.Kind == CampaignEventKind.SoughtService && e.CharacterA == drifter.Id && e.Value == 1);
        Assert.Contains(soul.Memories, m => m.Kind == MemoryKind.TakenIn && m.Other == ruler.Id);
        Assert.False(soul.HasAim);
        Check(world);
    }

    [Fact]
    public void ARiderWithAnAimTakesTheShortestRoadOneRegionAtATime()
    {
        Simulation<CampaignWorld> simulation = Border(203);
        CampaignWorld world = simulation.World;
        Character drifter = Drifter(world);
        int from = drifter.Region;
        int target = Enumerable.Range(0, world.RegionCount).Where(r => !world.IsSea(r)).OrderByDescending(r => world.Hops(from, r)).First();
        int far = world.Hops(from, target);
        Assert.True(far >= 2);
        Soul soul = world.SoulOf(drifter.Id)!;
        soul.Aim = AimIndex(world, AimKind.Wander);
        soul.Target = target;
        soul.Since = world.Day;
        int last = far;
        for (int day = 0; day < far * 3 && world.LocationOf(drifter) != target && soul.Target == target; day++)
        {
            StepDays(simulation, 1, null);
            int now = world.Hops(world.LocationOf(drifter), target);
            Assert.True(now <= last, "the rider turned away from where they were going");
            last = now;
        }

        Assert.True(world.LocationOf(drifter) == target || last < far, "the rider never got nearer");
    }

    [Fact]
    public void TalkSpreadsARegionEveryCoupleOfDaysAndDiesDown()
    {
        Simulation<CampaignWorld> simulation = Border(204);
        CampaignWorld world = simulation.World;
        world.StartRumour(RumourKind.Glory, -1, -1, 0, -1, 2);
        Rumour rumour = world.Rumours[^1];
        Assert.Equal(0, rumour.Reach);
        Assert.True(world.RumourKnownAt(rumour, 0));
        int neighbour = Enumerable.Range(0, world.RegionCount).First(r => world.Hops(0, r) == 1);
        Assert.False(world.RumourKnownAt(rumour, neighbour));
        StepDays(simulation, CampaignWorld.RumourSpreadDays + 1, null);
        Assert.True(world.RumourKnownAt(rumour, neighbour));
        StepDays(simulation, CampaignWorld.RumourSpreadDays * 4, null);
        Assert.Equal(rumour.MaxReach, rumour.Reach);
        Assert.Contains(rumour, world.RumoursHeardAt(neighbour, 100));
        StepDays(simulation, CampaignWorld.RumourDays, null);
        Assert.DoesNotContain(rumour, world.Rumours);
    }

    [Fact]
    public void TwoWhoHateEachOtherEndUpSettlingItWithADuel()
    {
        CampaignWorld world = Border(205).World;
        (Character a, Character b) = TwoDrifters(world, sameSex: true);
        a.TraitA = CharacterTrait.Brave;
        a.ChangeRelation(b.Id, -100);
        b.ChangeRelation(a.Id, -100);
        for (int i = 0; i < 40 && !world.Events.Any(e => e.Kind == CampaignEventKind.Duelled); i++)
        {
            world.Meet(a, b, a.Region, forced: false);
        }

        CampaignEvent duel = world.Events.First(e => e.Kind == CampaignEventKind.Duelled);
        Character winner = world.CharacterById(duel.CharacterA)!;
        Character loser = world.CharacterById(duel.CharacterB)!;
        Assert.Contains(winner.Deeds, d => d.Kind == DeedKind.WonDuel && d.Subject == loser.Id);
        Assert.Contains(loser.Deeds, d => d.Kind == DeedKind.LostDuel && d.Subject == winner.Id);
        Assert.Contains(world.Rumours, r => r.Kind == RumourKind.Duel && r.Subject == winner.Id);
        Assert.Contains(world.Talks, t => world.TalkList[t.Talk].Tone == TalkTone.Challenge);
        Check(world);
    }

    [Fact]
    public void TwoWhoGrowFondOnTheRoadWedOrSwearKinship()
    {
        CampaignWorld world = Border(206).World;
        (Character a, Character b) = TwoDrifters(world, sameSex: false);
        world.SoulOf(a.Id)!.Aim = AimIndex(world, AimKind.Love);
        foreach (Character person in new[] { a, b })
        {
            // Plain temperaments, so only the regard set here decides it.
            Array.Clear(world.SoulOf(person.Id)!.Facets);
            world.SoulOf(person.Id)!.Quirks.Clear();
        }

        a.ChangeRelation(b.Id, 50);
        b.ChangeRelation(a.Id, 50);
        world.Meet(a, b, a.Region, forced: true);
        Assert.Equal(b.Id, a.Spouse);
        Assert.Equal(a.Id, b.Spouse);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Marriage && e.CharacterA == a.Id);
        Assert.Contains(world.Talks, t => world.TalkList[t.Talk].Tone == TalkTone.Romance);
        Assert.False(world.SoulOf(a.Id)!.HasAim);

        (Character c, Character d) = TwoDrifters(world, sameSex: true, skip: new[] { a.Id, b.Id });
        c.ChangeRelation(d.Id, 100);
        d.ChangeRelation(c.Id, 100);
        for (int i = 0; i < 30 && !c.IsSwornTo(d.Id); i++)
        {
            world.Meet(c, d, c.Region, forced: true);
        }

        Assert.True(c.IsSwornTo(d.Id));
        Assert.True(d.IsSwornTo(c.Id));
        Check(world);
    }

    [Fact]
    public void EmptyRoadsFillWithNewcomers()
    {
        Simulation<CampaignWorld> simulation = Border(207);
        CampaignWorld world = simulation.World;
        foreach (Character drifter in world.People.Where(p => p.IsAlive && p.Post == CharacterPost.Drifter).ToList())
        {
            world.Die(drifter, world.Day, CampaignEventKind.CharacterDied, -1);
        }

        int before = world.People.Count;
        var events = new List<CampaignEvent>();
        StepDays(simulation, 10, events);
        Assert.True(world.People.Count > before);
        CampaignEvent arrival = events.First(e => e.Kind == CampaignEventKind.WandererAppeared);
        Character stranger = world.CharacterById(arrival.CharacterA)!;
        Assert.True(stranger.IsAlive);
        Assert.NotNull(world.SoulOf(stranger.Id));
        Check(world);
    }

    [Fact]
    public void APlayedHeroIsGreetedByPeopleWithAimsAndNeverGivenOne()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 208, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id });
        simulation.Step();
        Character other = world.People.First(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.IsAdultAt(world.Day, world.DaysPerYear));
        var events = new List<CampaignEvent>();
        for (int day = 0; day < 20 && !events.Any(e => e.Kind == CampaignEventKind.SoulsMet && e.CharacterB == hero.Id); day++)
        {
            other.Region = hero.Region;
            other.TravelTo = -1;
            Soul soul = world.SoulOf(other.Id)!;
            soul.Aim = AimIndex(world, AimKind.Wander);
            soul.Target = hero.Region;
            soul.Since = world.Day;
            StepDays(simulation, 1, events);
            Assert.False(world.SoulOf(hero.Id)?.HasAim ?? false, "a played hero was given an aim");
        }

        CampaignEvent greeting = events.First(e => e.Kind == CampaignEventKind.SoulsMet && e.CharacterB == hero.Id);
        Assert.Equal(TalkTone.Aim, world.TalkList[greeting.Value].Tone);
    }

    [Fact]
    public void SoulsSurviveSaveLoadAndHashTheSame()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 209, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        StepDays(simulation, 15, null);
        CampaignWorld world = simulation.World;
        Assert.Contains(world.People, p => world.SoulOf(p.Id) is { HasAim: true });

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        var twin = new Simulation<CampaignWorld>(copy);
        for (int i = 0; i < CampaignWorld.TicksPerDay * 6; i++)
        {
            simulation.Step();
            twin.Step();
        }

        Assert.Equal(Hash(world), Hash(copy));
        copy.SoulOf(0)!.Steps++;
        Assert.NotEqual(Hash(world), Hash(copy));
    }

    [Fact]
    public void ThinkingOnManyCoresComesOutTheSameAsThinkingInTurn()
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, WorldWar, 210);
        CampaignWorld serial = CampaignWorld.Create(setup);
        CampaignWorld parallel = CampaignWorld.Create(setup);
        serial.ThinkInParallel = false;
        parallel.ThinkInParallel = true;
        var a = new Simulation<CampaignWorld>(serial);
        var b = new Simulation<CampaignWorld>(parallel);
        for (int i = 0; i < CampaignWorld.TicksPerDay * 12; i++)
        {
            a.Step();
            b.Step();
            serial.ClearEvents();
            parallel.ClearEvents();
        }

        Assert.Equal(Hash(serial), Hash(parallel));
    }

    [Fact]
    public void ASixtyDayWorldKeepsItsSoulsConsistent()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, WorldWar, 211));
        var simulation = new Simulation<CampaignWorld>(world);
        var commanders = Enumerable.Range(0, world.Factions.Count).Select(f => new CampaignAi(f, f)).ToList();
        var bands = new BandsAi();
        int sequence = 0;
        int met = 0;
        for (int ran = 0; ran < 60 * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 3000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            foreach (SimCommand command in bands.Think(world))
            {
                simulation.Submit(command);
            }

            simulation.Step();
            met += world.Events.Count(e => e.Kind == CampaignEventKind.SoulsMet);
            world.ClearEvents();
            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                WorldInvariants.Check(world, world.Day);
                Check(world);
            }
        }

        Assert.True(met > 0, "nobody ever sat down together");
        Assert.NotEmpty(world.Rumours);
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>What must always hold of souls, rumours and talks.</summary>
    private static void Check(CampaignWorld world)
    {
        for (int i = 0; i < world.People.Count; i++)
        {
            Soul? soul = world.SoulOf(i);
            if (soul is null)
            {
                continue;
            }

            Assert.Equal(i, soul.Person);
            Assert.True(soul.Aim < world.AimList.Count, "an aim past the list");
            Assert.True(soul.Memories.Count <= Soul.MaxMemories);
            for (int m = 1; m < soul.Memories.Count; m++)
            {
                Assert.True(soul.Memories[m - 1].Day <= soul.Memories[m].Day, $"{world.People[i].Name}'s memories are out of order");
            }

            if (soul.HasAim && soul.Target >= 0 && world.AimList[soul.Aim].Kind is not AimKind.Rank)
            {
                Assert.True(soul.Target < world.RegionCount);
            }
        }

        for (int r = 1; r < world.Rumours.Count; r++)
        {
            Assert.True(world.Rumours[r - 1].Id < world.Rumours[r].Id, "rumours out of order");
        }

        foreach (Rumour rumour in world.Rumours)
        {
            Assert.InRange(rumour.Reach, 0, rumour.MaxReach + 1); // travellers carry fresh talk one region past its usual reach
            Assert.True(rumour.Line < 0 || world.RumourLines[rumour.Line].Kind == rumour.Kind, "a rumour told in another kind's words");
        }

        foreach (Conversation talk in world.Talks)
        {
            Assert.InRange(talk.Talk, 0, world.TalkList.Count - 1);
            Assert.NotEqual(talk.A, talk.B);
        }
    }

    private static int AimIndex(CampaignWorld world, AimKind kind)
    {
        for (int i = 0; i < world.AimList.Count; i++)
        {
            if (world.AimList[i].Kind == kind && !world.AimList[i].Abroad && !world.AimList[i].Friend)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"no aim of kind {kind}");
    }

    private static Character Drifter(CampaignWorld world) =>
        world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && !world.IsSea(p.Region) && p.IsAdultAt(world.Day, world.DaysPerYear));

    private static (Character A, Character B) TwoDrifters(CampaignWorld world, bool sameSex, int[]? skip = null)
    {
        List<Character> road = world.People
            .Where(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Spouse < 0 && p.Region >= 0 && (skip is null || !skip.Contains(p.Id)))
            .ToList();
        foreach (Character a in road)
        {
            foreach (Character b in road)
            {
                int ageA = world.AgeOf(a);
                int ageB = world.AgeOf(b);
                bool fits = a.Id != b.Id && (a.Sex == b.Sex) == sameSex && ageA is >= 18 and <= 45 && ageB is >= 18 and <= 45 && Math.Abs(ageA - ageB) <= 15
                    && (a.Father < 0 || a.Father != b.Father) && a.Id != b.Father && b.Id != a.Father && a.Id != b.Mother && b.Id != a.Mother;
                if (fits)
                {
                    b.Region = a.Region;
                    a.TravelTo = -1;
                    b.TravelTo = -1;
                    return (a, b);
                }
            }
        }

        throw new InvalidOperationException("no two drifters fit");
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days, List<CampaignEvent>? events)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
            events?.AddRange(simulation.World.Events);
            simulation.World.ClearEvents();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
