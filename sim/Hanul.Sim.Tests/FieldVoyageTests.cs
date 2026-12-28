using System.Numerics;
using Hanul.Client.Campaign;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FieldVoyageTests
{
    private const int Width = 960, Height = 600;
    private static readonly Vector2 Centre = new(Width / 2, Height / 2);
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, -1)]
    [InlineData(-3, 2)]
    [InlineData(0, 0)]
    public void SailingHomeRetracesTheChannelFacingTheOtherWay(int x, int y)
    {
        var bearing = new Vector2(x, y);
        var outbound = FieldVoyage.Plot(3, 8, false, true, 200, bearing, Width, Height);
        var home = FieldVoyage.Plot(8, 3, true, false, 200, -bearing, Width, Height);
        Assert.Equal((8, 8), (outbound.Sea, home.Sea));
        Assert.Equal(Centre, outbound.Position(1));
        Assert.Equal(Centre, home.Position(0));
        Assert.NotEqual(Centre, outbound.Position(0));
        for (int i = 0; i <= 32; i++)
        {
            float t = i / 32f;
            Vector2 point = outbound.Position(t);
            Assert.InRange(point.X, 0f, Width);
            Assert.InRange(point.Y, 0f, Height);
            Assert.True(Vector2.Distance(point, home.Position(1 - t)) < .001f);
            Vector2 heading = outbound.Heading(t);
            Assert.Equal(1f, heading.Length(), 5);
            Assert.True(Vector2.Distance(heading, -home.Heading(1 - t)) < .001f);
            Vector2 movement = outbound.Position(Math.Min(1, t + .01f)) - outbound.Position(Math.Max(0, t - .01f));
            Assert.True(Vector2.Dot(heading, Vector2.Normalize(movement)) > .999f);
        }
    }

    [Fact]
    public void BetweenSeasEachLegLeavesItsOwnAnchorageAlongTheMapBearing()
    {
        var bearing = new Vector2(4, -1);
        var outward = FieldVoyage.Plot(2, 6, true, true, 100, bearing, Width, Height);
        var back = FieldVoyage.Plot(6, 2, true, true, 100, -bearing, Width, Height);
        Assert.Equal((2, 6), (outward.Sea, back.Sea));
        Assert.Equal(Centre, outward.Position(0));
        Assert.Equal(Centre, back.Position(0));
        Assert.True(Vector2.Dot(outward.Position(1) - Centre, bearing) > 0);
        Assert.True(Vector2.Dot(back.Position(1) - Centre, bearing) < 0);
        Assert.True(Vector2.Dot(outward.Heading(.5f), back.Heading(.5f)) < -.999f);
    }

    [Fact]
    public void EverySeaKeepsItsMooringsReachableAndTheHomewardBearingExact()
    {
        var world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, ContentId.Parse("core:scenario/five_continents"), 4));
        Assert.True(world.HasSea);
        foreach (int sea in Enumerable.Range(0, world.RegionCount).Where(world.IsSea))
        {
            Region origin = world.RegionData(sea);
            var links = world.TravelLinksOf(sea);
            Vector2[] bearings = links.Select(next =>
            {
                MapPoint to = world.RegionData(next).Position;
                return new Vector2(to.X - origin.Position.X, to.Y - origin.Position.Y);
            }).ToArray();

            // Include a fresh anchorage with no incoming leg, then every possible return.
            for (int home = -1; home < bearings.Length; home++)
            {
                Vector2[] points = FieldVoyage.Moorings(bearings, home);
                Assert.Equal(bearings.Length, points.Length);
                Assert.Equal(points, FieldVoyage.Moorings(bearings, home));
                for (int i = 0; i < points.Length; i++)
                {
                    Vector2 p = points[i];
                    string context = $"{origin.Id}, home {home}, link {i} at {p}";
                    Assert.True(Math.Abs(p.X) <= 171f && Math.Abs(p.Y) <= 104f, context);
                    Assert.True(p.Length() >= 49f && (i != home || p.Length() <= 103f), context);
                    if (bearings[i] != Vector2.Zero)
                    {
                        Assert.True(i == home
                            ? Vector2.Distance(Vector2.Normalize(p), Vector2.Normalize(bearings[i])) < .0001f
                            : Vector2.Dot(p, bearings[i]) > 0f, context);
                    }
                    for (int j = 0; j < i; j++)
                    {
                        Assert.True(Vector2.Distance(p, points[j]) >= 35f, $"{context} overlaps link {j} at {points[j]}");
                    }
                }
            }
        }
    }

    [Fact]
    public void TheClockRefinesProgressOnlyWithinTheRecordedPermille()
    {
        var leg = FieldVoyage.Plot(1, 2, false, true, 2000, Vector2.UnitX, Width, Height);
        Assert.Equal(0f, leg.Progress(2100, null));
        Assert.Equal(.75f, leg.Progress(500, null));
        Assert.Equal(1f, leg.Progress(-1, null));
        Assert.Equal(.2505f, leg.Progress(1499, 250), 6);
        Assert.Equal(.250f, leg.Progress(1800, 250));
        Assert.Equal(.251f, leg.Progress(1000, 250));
        Assert.Equal(1f, leg.Progress(0, 1000));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyAnAcceptedCrossingStartsAVoyageAndReloadKeepsTheSameCourseUntilCancelled(bool homeward)
    {
        var header = new CampaignSaveHeader("core:scenario/five_continents", "core:culture/hanmoe",
            "core:culture/cheonwon", 4, -1, -1, Content.Value.Version, "Voyage", "", "", 0);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        bool OpenSea(int r) => world.IsSea(r) && world.SeaOpen(r);
        int port = world.LandRegions.First(r => world.RegionData(r).Port && world.LinksOf(r).Any(OpenSea));
        int sea = world.LinksOf(port).First(OpenSea);
        (int from, int to) = homeward ? (sea, port) : (port, sea);
        Character hero = ClaimAt(world, from);
        Travel(world, hero, to, cliff: true);
        Assert.Equal(-1, hero.TravelTo);
        Assert.False(FieldVoyage.OnLink(world, hero));
        Travel(world, hero, to);
        Assert.True(FieldVoyage.OnLink(world, hero));
        Assert.Equal(-1, world.WayOfTraveller(hero));
        var leg = FieldVoyage.Begin(world, hero, Width, Height);
        Assert.Equal((from, to, sea, world.TravelTicks(from, to)), (leg.From, leg.To, leg.Sea, leg.Duration));
        var a = world.RegionData(from).Position;
        var b = world.RegionData(to).Position;
        Assert.True(Vector2.Dot(leg.Heading(.5f), new Vector2(b.X - a.X, b.Y - a.Y)) > 0);
        float progress = leg.Progress(hero.ArriveTick - world.Tick, world.RecordedRoadProgress(hero));
        Assert.True(progress > 0f && progress < 1f);

        byte[] bytes = CampaignSaveFile.Write(header with { HeroId = hero.Id, Tick = world.Tick }, new CampaignSaveExtras([], []), world);
        var copy = CampaignSaveFile.Restore(Content.Value, bytes);
        Character rider = copy.World.CharacterById(hero.Id)!;
        Assert.True(FieldVoyage.OnLink(copy.World, rider));
        var resumed = FieldVoyage.Begin(copy.World, rider, Width, Height);
        float at = resumed.Progress(rider.ArriveTick - copy.World.Tick, copy.World.RecordedRoadProgress(rider));
        Assert.Equal(leg.Position(progress), resumed.Position(at));
        Assert.Equal(leg.Heading(progress), resumed.Heading(at));
        Assert.Equal(bytes, CampaignSaveFile.Write(copy.Header, copy.Extras, copy.World));
        Travel(copy.World, rider, from);
        Assert.False(FieldVoyage.OnLink(copy.World, rider));
        Assert.Equal((from, -1), (rider.Region, rider.TravelTo));
        Assert.Equal(homeward, copy.World.IsAfloat(rider));
        Assert.Null(copy.World.RecordedRoadProgress(rider));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothTheTidalCrossingAndCliffDetourStayOnTheCoastalWay(bool cliff)
    {
        var world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, ContentId.Parse("core:scenario/five_continents"), 4));
        Way way = world.Ways.First(w => world.WildOf(w).Tidal);
        Character hero = ClaimAt(world, way.A);
        Travel(world, hero, way.B, cliff);
        Assert.Equal(way.B, hero.TravelTo);
        Assert.Equal(cliff, world.IsFollowingCliffDetour(hero));
        Assert.Equal(!cliff, world.IsAfloat(hero));
        Assert.True(world.WayOfTraveller(hero) >= 0);
        Assert.False(FieldVoyage.OnLink(world, hero));
    }

    private static Character ClaimAt(CampaignWorld world, int region)
    {
        Character hero = world.People.First(world.MayTravel);
        hero.Region = region;
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
        }]);
        return hero;
    }

    private static void Travel(CampaignWorld world, Character hero, int to, bool cliff = false) =>
        world.Advance([new TravelCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick, Region = to, CliffPath = cliff,
        }]);
}
