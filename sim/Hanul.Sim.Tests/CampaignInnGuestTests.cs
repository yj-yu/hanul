using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignInnGuestTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Inn = ContentId.Parse("core:venture/inn");
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARealGuestReturnsThroughAnInnOnAnIndependentJourneyWithAnOptionalFellowTraveller(bool pair)
    {
        Fixture fixture = Prepare(pair);
        CampaignWorld first = fixture.World;
        CampaignWorld restored = Reload(first, fixture.Setup);
        Assert.Equal(Hash(first), Hash(restored));
        VerifyPayment(first, fixture, pair);
        VerifyPayment(restored, fixture, pair);
        Assert.Equal(Hash(first), Hash(restored));

        restored = Reload(restored, fixture.Setup);
        InnParty party = restored.InnLastParty(restored.Ventures.Single())!.Value;
        Assert.Equal(fixture.Guest, party.Regular);
        Assert.Equal(pair ? fixture.Fellow : -1, party.Fellow);
        Assert.True(party.Present);
        AdvanceUntil(restored, () => restored.Day > party.Day + 2, 4);
        Assert.Null(restored.InnExpectedGuest(restored.Ventures.Single()));
        Assert.DoesNotContain(restored.Events, IsLodging);
        Assert.False(restored.InnLastParty(restored.Ventures.Single())!.Value.Present);
    }

    [Fact]
    public void SomeoneWhoTurnsBackBeforeArrivingDoesNotPayForASharedRoom()
    {
        Fixture fixture = Prepare(pair: true);
        Character fellow = fixture.World.CharacterById(fixture.Fellow)!;
        fellow.TravelTo = -1;
        fellow.ArriveTick = -1;
        VerifyPayment(fixture.World, fixture, pair: false);
    }

    [Fact]
    public void SellingTheInnDuringTheJourneyCancelsTheBookingWithoutChargingAnyone()
    {
        Fixture fixture = Prepare(pair: true);
        CampaignWorld world = fixture.World;
        Character guest = world.CharacterById(fixture.Guest)!;
        Character fellow = world.CharacterById(fixture.Fellow)!;
        int a = guest.Silver;
        int b = fellow.Silver;
        Send(world, new SellVentureCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(fixture.Host), Sequence = 0,
            VentureId = world.Ventures.Single().Id,
        });
        Assert.Empty(world.Ventures);
        AdvanceUntil(world, () => guest.TravelTo < 0 && fellow.TravelTo < 0, 5);
        Assert.DoesNotContain(world.Events, IsLodging);
        Assert.Equal(a, guest.Silver);
        Assert.Equal(b, fellow.Silver);
    }

    private static Fixture Prepare(bool pair)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 643, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        Character[] people = world.People.Where(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.IsAdultAt(0, world.DaysPerYear)).Take(3).ToArray();
        Character host = people[0];
        Character guest = people[1];
        Character fellow = people[2];
        var route = (from place in Enumerable.Range(0, world.RegionCount)
                     where !world.IsSea(place) && world.RealmOf(place).Development >= 2
                     from origin in world.LinksOf(place)
                     where !world.IsSea(origin)
                     from target in world.LinksOf(place)
                     where !world.IsSea(target) && target != origin
                     orderby world.LinkLength(place, origin), place, origin, target
                     select (inn: place, origin, target)).First();
        host.Region = route.inn;
        guest.Region = route.inn;
        fellow.Region = route.origin;
        host.Silver = 500;
        guest.Silver = fellow.Silver = 50;

        int player = CampaignWorld.HeroPlayerId(host.Id);
        Send(world, new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = host.Id });
        Send(world, new FoundVentureCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Venture = Inn });
        Venture inn = Assert.Single(world.Ventures);
        AdvanceUntil(world, () => !world.IsBusy(host), 1);
        Assert.Equal(guest.Id, world.InnWelcomeCandidate(host, inn)?.Id);
        Send(world, new WelcomeInnGuestCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, VentureId = inn.Id, Guest = guest.Id });
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.InnGuestWelcomed);
        Assert.Equal(guest.Id, world.InnExpectedGuest(inn)?.Id);
        Assert.Null(world.InnLastParty(inn));

        guest.TravelTo = route.origin;
        guest.ArriveTick = world.Tick + world.TravelTicks(route.inn, route.origin);
        Soul secondary = world.SoulOf(fellow.Id)!;
        foreach (Character traveler in world.People.Where(p => p.Id != guest.Id && p.Region == route.origin))
        {
            world.SoulOf(traveler.Id)!.RestUntil = world.Day + 8;
        }
        AdvanceUntil(world, () => guest.Region == route.origin && guest.TravelTo < 0 && world.Day >= 1, 3);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Arrived && e.CharacterA == guest.Id && e.Region == route.origin);
        world.ClearEvents();

        Soul primary = world.SoulOf(guest.Id)!;
        AimAt(world, primary, route.target);
        if (pair)
        {
            AimAt(world, secondary, route.inn);
        }

        AdvanceUntil(world, () => guest.TravelTo == route.inn && (!pair || fellow.TravelTo == route.inn), 3);
        Assert.Equal(route.target, primary.Target);
        if (pair)
        {
            Assert.Equal(route.inn, secondary.Target);
            Assert.Equal(guest.ArriveTick, fellow.ArriveTick);
        }
        Assert.Equal(route.origin, guest.Region);
        Assert.Null(world.InnLastParty(inn));
        return new Fixture(setup, world, host.Id, guest.Id, fellow.Id, route.inn, route.target);
    }

    private static void AimAt(CampaignWorld world, Soul soul, int target)
    {
        soul.Aim = Enumerable.Range(0, world.AimList.Count).First(i => world.AimList[i].Kind == AimKind.Wander);
        soul.Target = target;
        soul.Since = world.Day;
    }

    private static void VerifyPayment(CampaignWorld world, Fixture fixture, bool pair)
    {
        Character host = world.CharacterById(fixture.Host)!;
        Character guest = world.CharacterById(fixture.Guest)!;
        Character fellow = world.CharacterById(fixture.Fellow)!;
        Venture inn = world.Ventures.Single();
        int due = guest.ArriveTick;
        AdvanceUntil(world, () => world.Tick >= due, 5);
        int hostSilver = host.Silver;
        int guestSilver = guest.Silver;
        int fellowSilver = fellow.Silver;
        int earned = inn.Earned;
        Assert.DoesNotContain(world.Events, IsLodging);
        world.Advance(Array.Empty<SimCommand>());
        CampaignEvent lodging = Assert.Single(world.Events, IsLodging);
        Assert.Equal(fixture.Place, lodging.Region);
        Assert.Equal(guest.Id, lodging.CharacterA);
        Assert.Equal(pair ? fellow.Id : -1, lodging.CharacterB);
        int cost = CampaignWorld.InnLodgingSilver;
        Assert.Equal(pair ? cost * 2 : cost, lodging.Amount);
        Assert.Equal(guestSilver - cost, guest.Silver);
        Assert.Equal(fellowSilver - (pair ? cost : 0), fellow.Silver);
        Assert.Equal(hostSilver + lodging.Amount, host.Silver);
        Assert.Equal(earned + lodging.Amount, inn.Earned);
        Assert.Equal(fixture.Target, world.SoulOf(guest.Id)!.Target);
        if (pair)
        {
            Assert.Equal(fixture.Place, world.SoulOf(fellow.Id)!.Target);
        }
    }

    private static bool IsLodging(CampaignEvent e) => e.Kind == CampaignEventKind.InnPartyLodged;

    private static void Send(CampaignWorld world, SimCommand command) => world.Advance(new[] { command });

    private static void AdvanceUntil(CampaignWorld world, Func<bool> done, int days)
    {
        int stop = world.Tick + days * CampaignWorld.TicksPerDay;
        while (!done() && world.Tick < stop)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.True(done(), $"No result by day {world.Day}, tick {world.Tick}.");
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        loaded.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(loaded));
        return loaded;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private sealed record Fixture(CampaignSetup Setup, CampaignWorld World, int Host, int Guest, int Fellow, int Place, int Target);
}
