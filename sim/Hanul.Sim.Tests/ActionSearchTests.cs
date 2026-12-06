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

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("?!...")]
    [InlineData("🎮✨")]
    [InlineData("--''")]
    [InlineData("！？")]
    [InlineData("I want to")]
    [InlineData("PLEASE!")]
    [InlineData("Can I please ...")]
    [InlineData("하고 싶어요")]
    [InlineData("그냥 좀")]
    [InlineData("제가 좀 --")]
    [InlineData("하고 싶어요?!")]
    [InlineData("Ｉ　ｗａｎｔ　ｔｏ")]
    public void InputWithoutMeaningfulWordsCannotSuggestActionsOrIntents(string query)
    {
        ContentDatabase content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 3,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")));
        ActionCatalog catalog = ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot));
        ActionEntry drink = catalog.Find("core:activity/drink")!;
        var options = new[] { new ActionOption { Entry = drink, Score = 100 } };

        // Mimic a transformer returning a strong vector even for empty, symbolic or filler-only input.
        var encoder = new CountingEncoder();
        var search = new ActionSearch(catalog, encoder);
        int calls = encoder.Calls;
        Assert.Empty(search.Search(query, options));
        float[] scores = search.IntentScores(query);
        Assert.Equal(catalog.Intents.Count, scores.Length);
        Assert.All(scores, score => Assert.Equal(0f, score));
        Assert.Equal(calls, encoder.Calls);

        var lettersOnly = new ActionSearch(catalog, null);
        Assert.Empty(lettersOnly.Search(query, options));
        Assert.All(lettersOnly.IntentScores(query), score => Assert.Equal(0f, score));

        // Punctuation alongside a genuine Korean or English label still works.
        Assert.Same(drink, Assert.Single(search.Search(drink.Names.Ko + "!", options)).Option.Entry);
        Assert.Same(drink, Assert.Single(search.Search(drink.Names.En + "?", options)).Option.Entry);
        Assert.Same(drink, Assert.Single(search.Search("I want to " + drink.Names.En, options)).Option.Entry);
        Assert.Same(drink, Assert.Single(search.Search(drink.Names.Ko + " 하고 싶어요", options)).Option.Entry);
    }

    [Theory]
    [InlineData(0, 6)]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(1, -1)]
    [InlineData(1, 1)]
    [InlineData(1, 6)]
    public void EmptyResultRequestsDoNotInvokeTheEncoder(int optionCount, int count)
    {
        ContentDatabase content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 3,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")));
        ActionCatalog catalog = ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot));
        ActionEntry drink = catalog.Find("core:activity/drink")!;
        ActionOption[] options = new[] { new ActionOption { Entry = drink, Obstacle = "silver" } }
            .Take(optionCount).ToArray();
        var encoder = new CountingEncoder();
        var search = new ActionSearch(catalog, encoder);
        int calls = encoder.Calls;

        List<ActionMatch> matches = search.Search(drink.Names.Ko, options, count);
        if (optionCount == 0 || count <= 0)
        {
            Assert.Empty(matches);
            Assert.Equal(calls, encoder.Calls);
        }
        else
        {
            Assert.Same(drink, Assert.Single(matches).Option.Entry);
            Assert.Equal(calls + 1, encoder.Calls);
        }

        // A later context can offer the same action with a new availability state.
        var reopened = new[] { new ActionOption { Entry = drink, Score = 100 } };
        ActionMatch match = Assert.Single(search.Search(drink.Names.En, reopened, 1));
        Assert.Same(reopened[0], match.Option);
        Assert.True(match.Option.Open);
    }

    private sealed class CountingEncoder : ISentenceEncoder
    {
        public string Name => "counting-test";
        public int Dimensions => 2;
        public float Baseline => 0f;
        public int Calls { get; private set; }

        public float[] Embed(string text)
        {
            Calls++;
            return new[] { 1f, 0f };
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
