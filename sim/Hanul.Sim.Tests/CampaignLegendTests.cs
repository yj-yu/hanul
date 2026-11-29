using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Legendary quests: each culture's chain runs scout, clear, final stand and ends in that culture's legendary item;
/// only courts of the culture post it, never once the prize is in the world, and a prize already taken pays silver.
/// </summary>
public sealed class CampaignLegendTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryLegendaryChainRunsThreeStepsToAUniquePrizeOfItsCulture()
    {
        CampaignWorld world = Border(91);
        List<QuestDef> starts = Content.Value.Quests.Where(q => q.Culture is not null && !q.SequelOnly && world.ChainPrize(q) is not null).ToList();
        Assert.True(starts.Count >= 7, $"only {starts.Count} legendary chains");
        foreach (QuestDef start in starts)
        {
            int steps = 1;
            QuestDef step = start;
            while (step.RewardItem is null)
            {
                step = Content.Value.GetQuest(step.FollowUps[0].Quest);
                Assert.True(step.SequelOnly, $"{step.Id} could be posted on its own");
                steps++;
            }

            Assert.Equal(3, steps);
            ItemDef prize = Content.Value.GetItem(step.RewardItem!.Value);
            Assert.True(prize.Unique);
            Assert.Equal(start.Culture, prize.Culture);
        }
    }

    [Fact]
    public void OnlyACourtOfTheCultureMayPostTheChainAndNotOnceThePrizeIsTaken()
    {
        CampaignWorld world = Border(92);
        int f = 0;
        ContentId culture = world.Factions[f].Culture;
        QuestDef own = Content.Value.Quests.First(q => q.Culture == culture && !q.SequelOnly);
        QuestDef foreign = Content.Value.Quests.First(q => q.Culture is { } c && c != culture && !q.SequelOnly);
        Assert.True(world.CourtMayPost(f, own));
        Assert.False(world.CourtMayPost(f, foreign));

        ItemDef prize = Content.Value.GetItem(world.ChainPrize(own)!.Value);
        world.Forge(prize, world.RulerOf(f));
        Assert.False(world.CourtMayPost(f, own));
        Assert.True(world.CourtMayPost(f, Content.Value.Quests.First(q => q.Culture is null && !q.SequelOnly)));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TheFinalStandForgesThePrizeAndASecondPaysSilverInstead()
    {
        CampaignWorld world = Border(93);
        int f = 0;
        ContentId culture = world.Factions[f].Culture;
        QuestDef stand = Content.Value.Quests.First(q => q.Culture == culture && q.RewardItem is not null);
        Character taker = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General && p.Faction == f);
        world.Factions[f].Silver = 5000;

        Mission first = world.PostQuest(f, stand)!;
        Assert.NotNull(first);
        world.CompleteMission(first, taker);
        CampaignEvent won = world.Events.Last(e => e.Kind == CampaignEventKind.LegendWon);
        Assert.Equal(taker.Id, won.CharacterA);
        Item item = world.Items.Single(i => i.Def == stand.RewardItem);
        Assert.Equal(item.Id, won.Value);
        Assert.Equal(taker.Id, item.Owner);

        int silver = taker.Silver;
        Mission second = world.PostQuest(f, stand)!;
        world.CompleteMission(second, taker);
        Assert.Single(world.Items, i => i.Def == stand.RewardItem);
        CampaignEvent paid = world.Events.Last(e => e.Kind == CampaignEventKind.LegendWon);
        Assert.Equal(-1, paid.Value);
        Assert.True(paid.Amount > 0);
        Assert.True(taker.Silver >= silver + paid.Amount);
        WorldInvariants.Check(world, world.Day);
    }

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
}
