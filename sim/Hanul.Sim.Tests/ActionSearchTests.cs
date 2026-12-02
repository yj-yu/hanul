using Hanul.Shared.Actions;
using Hanul.Shared.Sense;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class ActionSearchTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ExactActionNameWinsEvenWhenBlocked(bool english, bool withModel)
    {
        ContentDatabase content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 3,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")));
        ActionCatalog catalog = ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot));
        ActionEntry drink = catalog.Find("core:activity/drink")!;
        string name = english ? drink.Names.En : drink.Names.Ko;
        var options = catalog.Entries.Select(e => e == drink
            ? new ActionOption { Entry = e, Obstacle = "silver" }
            : new ActionOption { Entry = e, Score = 100 }).ToList();

        // The deliberately misleading encoder gives unrelated actions the best semantic match.
        // Exact typed labels should still work, including punctuation, whitespace and case.
        var search = new ActionSearch(catalog, withModel ? new MisleadingEncoder(drink) : null);
        ActionMatch top = Assert.Single(search.Search("  " + name.ToUpperInvariant() + "!  ", options, 1));
        Assert.Same(drink, top.Option.Entry);
        Assert.False(top.Option.Open);
        Assert.Equal(-1, top.Intent);
        Assert.True(top.Score >= 1.25f);

        // Never introduce an action outside the current context.
        Assert.DoesNotContain(search.Search(name, options.Where(o => o.Entry != drink).ToList()),
            m => m.Option.Entry == drink);
    }

    [Theory]
    [InlineData(0.34f, true, 0, false)]
    [InlineData(0.34f, false, 100, false)]
    [InlineData(0.34f, true, 100, false)]
    [InlineData(0.36f, true, 0, true)]
    [InlineData(0.36f, false, 0, true)]
    public void ContextBonusesOnlyRankAlreadyRelevantMatches(float cosine, bool open, int need, bool expected)
    {
        ContentDatabase content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 3,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")));
        ActionCatalog catalog = ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot));
        ActionEntry drink = catalog.Find("core:activity/drink")!;
        // A query without shared letters isolates semantic similarity and the context bonus.
        const string query = "жжжж";
        var search = new ActionSearch(catalog, new FixedSimilarityEncoder(query, cosine));
        var options = new[] { new ActionOption { Entry = drink, Obstacle = open ? null : "silver", Score = need } };

        List<ActionMatch> matches = search.Search(query, options);
        if (expected)
        {
            Assert.Same(drink, Assert.Single(matches).Option.Entry);
        }
        else
        {
            Assert.Empty(matches);
        }
    }

    private sealed class FixedSimilarityEncoder(string query, float cosine) : ISentenceEncoder
    {
        public string Name => "fixed-similarity-test";
        public int Dimensions => 2;
        public float Baseline => 0f;

        public float[] Embed(string text) => text == query
            ? new[] { cosine, MathF.Sqrt(1f - cosine * cosine) }
            : new[] { 1f, 0f };
    }

    private sealed class MisleadingEncoder(ActionEntry target) : ISentenceEncoder
    {
        private readonly HashSet<string> _targetTexts = target.SearchText(false).Concat(target.SearchText(true)).ToHashSet();

        public string Name => "test";
        public int Dimensions => 2;
        public float Baseline => 0f;

        public float[] Embed(string text) => _targetTexts.Contains(text) ? new[] { 0f, 1f } : new[] { 1f, 0f };
    }
}
