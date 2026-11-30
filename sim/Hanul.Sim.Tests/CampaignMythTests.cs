using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The myths: the creation is told by several faiths, each account names its source and points at the event it tells,
/// and a court starts out knowing only its own faith's account, so the others are found by travel and conquest.
/// </summary>
public sealed class CampaignMythTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Parting = ContentId.Parse("core:lore/myth_parting");

    [Fact]
    public void EveryAccountNamesItsSourceAndTellsAnEntryThatIsNotItselfAnAccount()
    {
        ContentDatabase content = Content.Value;
        LoreDef[] accounts = content.Lore.Where(l => l.AccountOf is not null).ToArray();
        Assert.True(accounts.Length >= 10, "the creation and the breaking are each told several ways");
        foreach (LoreDef account in accounts)
        {
            Assert.True(content.TryGetLore(account.AccountOf!.Value, out LoreDef? told), $"{account.Id} tells unknown lore");
            Assert.Null(told!.AccountOf);
            Assert.NotNull(account.Source);
        }

        Assert.True(content.Lore.Count(l => l.AccountOf == Parting) >= 6, "every faith family tells the parting its own way");
        Assert.True(content.Lore.Count(l => l.Category == LoreCategory.Myth) >= 20);
    }

    [Fact]
    public void ACourtKnowsItsOwnFaithsAccountOfTheCreationButNotTheOthers()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        int hanmoe = Court(world, Hanmoe);
        int parting = world.LoreIndex(Parting);
        int sky = world.LoreIndex(ContentId.Parse("core:lore/myth_parting_sky"));
        int fire = world.LoreIndex(ContentId.Parse("core:lore/myth_parting_fire"));
        int unlit = world.LoreIndex(ContentId.Parse("core:lore/myth_parting_unlit"));

        Assert.True(world.KnowsLore(parting, hanmoe), "what every faith agrees on is common lore");
        Assert.True(world.KnowsLore(sky, hanmoe), "Hanmoe keeps a faith of the Sky-Vein");
        Assert.False(world.KnowsLore(fire, hanmoe));
        Assert.False(world.KnowsLore(unlit, hanmoe));
    }

    [Fact]
    public void EachFaithFamilysCreationMythIsToldByThatFamily()
    {
        ContentDatabase content = Content.Value;
        foreach (FaithFamilyDef family in content.FaithFamilies)
        {
            Assert.NotNull(family.Myth);
            Assert.True(content.TryGetLore(family.Myth!.Value, out LoreDef? myth));
            Assert.Contains(family.Id, myth!.FaithFamilies);
        }
    }

    [Fact]
    public void ACourtHearsTheCreationAsToldByTheFaithsOfTheLandsItRules()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7));
        int checkedOnes = 0;
        for (int r = 0; r < world.Regions.Count; r++)
        {
            int court = world.Regions[r].Owner;
            int faith = world.FaithOfRegion(r);
            if (court < 0 || faith < 0)
            {
                continue;
            }

            ContentId family = world.FaithList[faith].Family;
            for (int l = 0; l < world.LoreDefs.Count; l++)
            {
                LoreDef lore = world.LoreDefs[l];
                if (lore.AccountOf == Parting && lore.FaithFamilies.Contains(family))
                {
                    Assert.True(world.KnowsLore(l, court), $"{lore.Id} is told in a land court {court} rules");
                    checkedOnes++;
                }
            }
        }

        Assert.True(checkedOnes > 0);
    }

    private static int Court(CampaignWorld world, ContentId culture)
    {
        for (int f = 0; f < world.Factions.Count; f++)
        {
            if (world.Factions[f].Culture == culture)
            {
                return f;
            }
        }

        throw new InvalidOperationException($"no court of {culture}");
    }
}
