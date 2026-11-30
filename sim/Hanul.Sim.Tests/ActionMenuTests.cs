using Hanul.Client.KeyMap;
using Hanul.Shared.Actions;
using Hanul.Shared.Sense;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The one action registry behind the interaction menu: every activity, dealing, venture and built-in verb is in it under
/// one of the big groups, every intent is served by something, the recommendations follow the hero's needs, and the typed
/// search finds what a player means with the shipped embedding model and, more bluntly, without it.
/// </summary>
public sealed class ActionMenuTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<ActionContent> Actions = new(() => ActionContent.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<SenseModel> Model = new(() =>
        SenseModel.Load(File.ReadAllBytes(Path.Combine(RepoPaths.RepoRoot, "client", "assets", "sense", "sense.bin"))));

    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryActivityDealingVentureAndBuiltinIsInTheCatalogOnce()
    {
        CampaignWorld world = World(3);
        ActionCatalog catalog = ActionCatalog.Build(world, Actions.Value);
        int expected = world.ActivityList.Count + world.InteractionList.Count + world.VentureList.Count + Actions.Value.Actions.Count;
        Assert.Equal(expected, catalog.Entries.Count);
        Assert.Equal(catalog.Entries.Count, catalog.Entries.Select(e => e.Key).Distinct().Count());
        foreach (ActionCategory category in Enum.GetValues<ActionCategory>())
        {
            Assert.Contains(catalog.Entries, e => e.Category == category);
        }
    }

    [Fact]
    public void EveryIntentIsServedAndEveryBuiltinNamesARealVerbOrKey()
    {
        CampaignWorld world = World(3);
        ActionCatalog catalog = ActionCatalog.Build(world, Actions.Value);
        for (int i = 0; i < catalog.Intents.Count; i++)
        {
            Assert.True(catalog.Entries.Any(e => e.Intents.Contains(i)), $"{catalog.Intents[i].Id} is served by nothing");
            foreach (IntentNeed need in catalog.Intents[i].Needs)
            {
                Assert.Contains(need.Stat, ActionAdvisor.Stats);
            }
        }

        string[] verbs = { "dine", "lodge", "pack", "buy_home", "sleep", "gamble", "hire_companion", "swear_kinship", "name_successor", "drill", "retire", "take_disciple", "teach", "propose", "search_region", "hire_guide", "browse_books", "travel" };
        foreach (BuiltinActionDef def in Actions.Value.Actions)
        {
            Assert.True((def.Verb is null) != (def.Hotkey is null), $"{def.Id} needs exactly one of verb and hotkey");
            if (def.Verb is not null)
            {
                Assert.Contains(def.Verb, verbs);
            }
            else
            {
                Assert.NotNull(HotkeyTable.Find(def.Hotkey!));
            }
        }
    }

    [Fact]
    public void AHungryBrokeHeroIsToldToEatAndEarnAndAPersonBringsDealings()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        hero.Silver = 8;
        world.DailyOf(hero.Id)!.Hunger = 80;

        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero };
        List<ActionOption> options = advisor.Options(context);
        Assert.DoesNotContain(options, o => o.Entry.Target == ActionTarget.Person);
        Assert.Equal(options.Count, options.Select(o => o.Entry.Key).Distinct().Count());

        List<ActionOption> top = advisor.Recommended(context, 6);
        Assert.Contains(top, o => o.Entry.Key == "core:action/dine");
        Assert.Contains(top, o => advisor.Catalog.Intents[o.Reason].Id == "core:intent/earn");
        Assert.All(top, o => Assert.True(o.Open));

        Character other = world.People.First(p => p.Id != hero.Id && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear));
        List<ActionOption> dealings = advisor.Options(context with { Person = other });
        Assert.NotEmpty(dealings);
        Assert.All(dealings, o => Assert.Equal(ActionTarget.Person, o.Entry.Target));
        Assert.Contains(dealings, o => o.Entry.Key == "core:interaction/chat");
    }

    [Theory]
    [InlineData("돈을 벌고 싶어", "core:intent/earn")]
    [InlineData("빈털터리야", "core:intent/earn")]
    [InlineData("술 한잔 하고 싶다", "core:intent/drink")]
    [InlineData("너무 피곤해서 쉬고 싶다", "core:intent/rest")]
    [InlineData("배고파 죽겠어", "core:intent/eat")]
    [InlineData("결혼하고 싶다", "core:intent/romance")]
    [InlineData("강해지고 싶어", "core:intent/train")]
    [InlineData("I want to earn money", "core:intent/earn")]
    [InlineData("go pray at the temple", "core:intent/faith")]
    public void TheModelFindsWhatThePlayerMeans(string query, string intent)
    {
        ActionCatalog catalog = ActionCatalog.Build(World(3), Actions.Value);
        var search = new ActionSearch(catalog, Model.Value);
        float[] scores = search.IntentScores(query);
        int[] top = scores.Select((s, i) => (s, i)).OrderByDescending(x => x.s).Take(3).Select(x => x.i).ToArray();
        Assert.Contains(top, i => catalog.Intents[i].Id == intent);
    }

    [Fact]
    public void SearchingWithAndWithoutTheModelReturnsOpenActionsThatServeTheWish()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        List<ActionOption> options = advisor.Options(new ActionContext { World = world, Actor = hero });

        foreach (SenseModel? model in new[] { Model.Value, null })
        {
            var search = new ActionSearch(advisor.Catalog, model);
            Assert.Equal(model is not null, search.HasModel);
            List<ActionMatch> drink = search.Search("술 한잔", options);
            Assert.NotEmpty(drink);
            Assert.Equal("core:activity/drink", drink[0].Option.Entry.Key);
            Assert.Empty(search.Search("   ", options));
        }

        var smart = new ActionSearch(advisor.Catalog, Model.Value);
        List<ActionMatch> money = smart.Search("주머니가 텅 비었어 돈이 필요해", options);
        Assert.NotEmpty(money);
        Assert.Contains(money.Take(3), m => m.Option.Entry.Intents.Any(i => advisor.Catalog.Intents[i].Id == "core:intent/earn"));
    }

    [Fact]
    public void TheTokenizerSplitsKoreanIntoKnownPiecesAndSkipsWhatItCannotRead()
    {
        SenseModel model = Model.Value;
        Assert.Equal(256, model.Dimensions);
        Assert.NotEmpty(model.Tokenize("돈을 벌고 싶어"));
        Assert.Empty(model.Tokenize("!!! ???"));
        Assert.All(model.Embed("ⓧ✿"), x => Assert.Equal(0f, x));
        float[] a = model.Embed("배가 고프다");
        Assert.InRange(SenseModel.Similarity(a, a), 0.99f, 1.01f);
        Assert.True(SenseModel.Similarity(a, model.Embed("밥 먹고 싶어")) > SenseModel.Similarity(a, model.Embed("부대를 합친다")));
    }

    private static CampaignWorld World(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon).WithHero(new HeroSetup
    {
        GivenName = "서리",
        FamilyName = "달내",
        Culture = Cheonwon,
        Sex = Sex.Female,
        Age = 19,
        Abilities = new[] { 70, 45, 55, 30, 50 },
        TraitA = CharacterTrait.Brave,
        TraitB = CharacterTrait.Wanderer,
    }));
}
