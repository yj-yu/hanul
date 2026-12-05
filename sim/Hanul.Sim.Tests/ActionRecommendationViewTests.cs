using Hanul.Shared.Actions;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class ActionRecommendationViewTests
{
    private static readonly Lazy<ActionCatalog> Catalog = new(() =>
    {
        var content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        var world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 5,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")));
        return ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot));
    });

    private static ActionOption Option(string key, int score = 0) =>
        new() { Entry = Catalog.Value.Find(key)!, Actor = 1, Score = score };

    [Fact]
    public void EmptyAdviceDoesNotTurnPositiveScoresIntoRecommendations()
    {
        ActionOption preparation = Option("core:action/pack", 15);
        ActionOption crime = Option("core:activity/pickpocket", 80);
        Assert.Empty(ActionRecommendationView.Visible(Array.Empty<ActionOption>(), new[] { preparation, crime }, 4));
    }

    [Fact]
    public void SpareSlotsAreNotFilledWithUnrecommendedActions()
    {
        ActionOption meal = Option("core:action/dine", 60);
        ActionOption preparation = Option("core:action/pack", 100);
        Assert.Equal(meal, Assert.Single(ActionRecommendationView.Visible(new[] { meal }, new[] { preparation, meal }, 4)));
    }

    [Fact]
    public void FilteredAdviceDoesNotFallBackToAnUnrelatedAction()
    {
        ActionOption meal = Option("core:action/dine", 60);
        ActionOption preparation = Option("core:action/pack", 100);
        Assert.Empty(ActionRecommendationView.Visible(new[] { meal }, new[] { preparation }, 4));
    }

    [Fact]
    public void VisibleAdviceKeepsAdvisorOrderRatherThanRawScores()
    {
        ActionOption meal = Option("core:action/dine", 10);
        ActionOption sleep = Option("core:action/sleep", 60);
        Assert.Equal(new[] { meal, sleep }, ActionRecommendationView.Visible(
            new[] { meal, sleep }, new[] { sleep, meal }, 4).ToArray());
        Assert.Equal(meal, Assert.Single(ActionRecommendationView.Visible(new[] { meal, sleep }, new[] { sleep, meal }, 1)));
    }

    [Fact]
    public void ChangedActorDoesNotReuseStaleAdvice()
    {
        ActionOption meal = Option("core:action/dine");
        Assert.Empty(ActionRecommendationView.Visible(new[] { meal }, new[] { meal with { Actor = 2 } }, 4));
    }
}
