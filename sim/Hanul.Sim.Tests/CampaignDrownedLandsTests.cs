using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The Drowned Lands: the isles of sunken Yunhae in the middle of the Spice Sea, behind the mist of the Veiled Sea.</summary>
public sealed class CampaignDrownedLandsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId FiveContinents = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Drowned = ContentId.Parse("core:continent/jamgin");
    private static readonly ContentId Veiled = ContentId.Parse("core:continent/veil_sea");

    private static CampaignWorld World(ulong seed) => CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, seed));

    private static List<int> RegionsOn(CampaignWorld world, ContentId continent) =>
        Enumerable.Range(0, world.RegionCount).Where(r => world.RegionData(r).Continent == continent).ToList();

    [Fact]
    public void TheDrownedLandsStartUnclaimedAndUnseenBeyondTheirCauseways()
    {
        CampaignWorld world = World(1);
        List<int> isles = RegionsOn(world, Drowned);
        Assert.InRange(isles.Count, 10, 24);
        foreach (int r in isles)
        {
            Assert.Equal(-1, world.Regions[r].Owner);
            // only the far end of a tide causeway can be seen from the shore across the shallows
            bool causewayEnd = world.LinksOf(r).Any(n => world.TideOf(r, n) is not null);
            for (int f = 0; f < world.Factions.Count; f++)
            {
                Assert.True(causewayEnd || !world.Knows(f, r));
            }
        }
    }

    [Fact]
    public void EveryHarbourOfTheDrownedLandsOpensOnTheVeiledSeaWhichOpensOnTheTwentiethDay()
    {
        CampaignWorld world = World(1);
        List<int> isles = RegionsOn(world, Drowned);
        List<int> veil = RegionsOn(world, Veiled);
        Assert.InRange(veil.Count, 3, 6);
        int harbours = 0;
        foreach (int r in isles)
        {
            Region data = world.RegionData(r);
            foreach (RegionLink link in data.Neighbours)
            {
                Region other = Content.Value.GetRegion(link.Region);
                if (other.IsSea)
                {
                    Assert.Equal(Veiled, other.Continent);
                    harbours++;
                }
            }
        }

        Assert.True(harbours >= 4);
        foreach (int s in veil)
        {
            Assert.True(world.IsSea(s));
            Assert.Equal(20, world.RegionData(s).OpensDay);
            Assert.False(world.SeaOpen(s));
            // the ring joins the older seas, so ships can reach it from every side
            Assert.Contains(world.RegionData(s).Neighbours, l =>
            {
                Region other = Content.Value.GetRegion(l.Region);
                return other.IsSea && other.Continent != Veiled;
            });
        }
    }

    [Fact]
    public void TheRuinsOfYunhaeLieOnlyInTheDrownedLands()
    {
        CampaignWorld world = World(2);
        var drownedKinds = new HashSet<string> { "drowned_palace", "ebb_causeway", "coral_shrine", "dark_lighthouse", "tide_tomb", "pearl_bed", "tide_serpent_hole" };
        int found = 0;
        foreach (Site site in world.Sites)
        {
            string kind = world.KindOf(site).Id.Name;
            bool drowned = world.RegionData(site.Region).Continent == Drowned;
            if (drownedKinds.Contains(kind))
            {
                Assert.True(drowned);
                found++;
            }
        }

        Assert.True(found >= 5);
        Assert.Contains(world.Sites, s => world.LandmarkOf(s)?.Id == ContentId.Parse("core:landmark/throne_of_yunhae"));
    }

    [Fact]
    public void TheCausewaysLieDryOnlyInTheGreatEbbOfTheirSeason()
    {
        CampaignWorld world = World(1);
        Assert.True(world.HasTides);
        var causeways = new List<(int From, int To, string Season)>();
        for (int r = 0; r < world.RegionCount; r++)
        {
            foreach (int n in world.LinksOf(r))
            {
                if (world.TideOf(r, n) is { } season && r < n)
                {
                    causeways.Add((r, n, season));
                }
            }
        }

        Assert.Equal(2, causeways.Count);
        Assert.All(causeways, c => Assert.True(world.RegionData(c.From).Continent == Drowned || world.RegionData(c.To).Continent == Drowned));
        Army army = world.Armies.First(a => a.IsAlive && a.Faction >= 0);
        foreach ((int from, int to, string season) in causeways)
        {
            // a year of the Hanul calendar is ninety-six days; the ebb bares the stones on six of them, all in its season
            int[] dry = Enumerable.Range(0, 96).Where(d => world.EbbOnDay(season, d)).ToArray();
            Assert.Equal(CampaignWorld.EbbDays, dry.Length);
            Assert.All(dry, d => Assert.Equal(season, world.SeasonOf(d).Season!.Id));
            Assert.Equal(dry[0], world.DaysToEbb(from, to));
            Assert.False(world.TideOpen(from, to));
            Assert.False(world.CanEnter(army, from, to));
            Assert.False(world.CanEnter(army, to, from));
        }
    }
}
