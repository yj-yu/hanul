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
    public void TheDrownedLandsStartUnclaimedAndKnownToNoCourt()
    {
        CampaignWorld world = World(1);
        List<int> isles = RegionsOn(world, Drowned);
        Assert.InRange(isles.Count, 10, 24);
        foreach (int r in isles)
        {
            Assert.Equal(-1, world.Regions[r].Owner);
            for (int f = 0; f < world.Factions.Count; f++)
            {
                Assert.False(world.Knows(f, r));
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
}
