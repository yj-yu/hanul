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

        string[] verbs = { "dine", "lodge", "pack", "buy_home", "sleep", "gamble", "hire_companion", "show_market_home_road", "discuss_house_tie", "request_house_aid", "swear_kinship", "name_successor", "drill", "retire", "retire_with_relief", "take_disciple", "teach", "propose", "search_region", "hire_guide", "browse_books", "sell_local_craft", "share_road_food", "tell_road_directions", "recall_road_meal", "share_house_peace_meal", "hear_pilgrim_account", "accept_homecoming_good_word", "take_homecoming_provisions", "hear_homecoming_road_warning", "keep_rumour_private", "ask_rumour_good_word", "offer_rumour_truce", "travel" };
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
        Assert.Contains(top, o => o.Reason >= 0 && advisor.Catalog.Intents[o.Reason].Id == "core:intent/earn");
        Assert.All(top, o => Assert.True(o.Open));

        Character other = world.People.First(p => p.Id != hero.Id && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear));
        List<ActionOption> dealings = advisor.Options(context with { Person = other });
        Assert.NotEmpty(dealings);
        Assert.All(dealings, o => Assert.Equal(ActionTarget.Person, o.Entry.Target));
        Assert.Contains(dealings, o => o.Entry.Key == "core:interaction/chat");
    }

    [Fact]
    public void AdviceRanksCurrentlyOfferedOptionsBeforeApplyingTheLimit()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        var daily = world.DailyOf(hero.Id)!;
        daily.Hunger = 90;
        daily.Fatigue = 90;
        daily.Rations = 0;
        daily.Home = -1;
        hero.Silver = world.HomePrice(world.LocationOf(hero)) + CampaignWorld.DinnerPrice + world.InnPrice(world.LocationOf(hero));
        hero.Stress = 0;
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero };

        List<ActionOption> options = advisor.Options(context);
        List<ActionOption> full = advisor.Recommended(context, 2);
        Assert.Equal(2, full.Count);
        Assert.Contains(full, o => o.Entry.Key == "core:action/dine");
        Assert.Contains(full, o => o.Entry.Key == "core:action/sleep");
        Assert.Equal(full.ToArray(), advisor.Recommended(context, options, 2).ToArray());

        List<ActionOption> offered = options.Where(o => o.Open && o.Entry.Key != full[0].Entry.Key).ToList();
        Assert.Equal(full[1], Assert.Single(advisor.Recommended(context, offered, 1)));
        Assert.Empty(advisor.Recommended(context, Array.Empty<ActionOption>(), 4));
        Assert.Empty(advisor.Recommended(context, offered, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultiIntentAdviceCoversBothNeedsWithoutChangingTheFirstAction(bool performanceFirst)
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        hero.Silver = 10;
        hero.Fame = 0;
        IntentDef earn = Actions.Value.Intents.Single(i => i.Id == "core:intent/earn");
        IntentDef fame = Actions.Value.Intents.Single(i => i.Id == "core:intent/fame");
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, new ActionContent(new[] { earn, fame }, Actions.Value.Actions)));
        var context = new ActionContext { World = world, Actor = hero, Venue = "market" };
        List<ActionOption> options = advisor.Options(context);
        ActionOption work = Assert.Single(options, o => o.Entry.Key == "core:activity/haul_sacks");
        ActionOption performance = Assert.Single(options, o => o.Entry.Key == "core:activity/busk");
        Assert.True(work.Open);
        Assert.True(performance.Open);
        int earnIndex = work.Reason;
        int fameIndex = Enumerable.Range(0, advisor.Catalog.Intents.Count)
            .Single(i => advisor.Catalog.Intents[i].Id == fame.Id);
        Assert.Equal(earn.Id, advisor.Catalog.Intents[earnIndex].Id);
        Assert.Equal(earnIndex, performance.Reason);
        Assert.DoesNotContain(fameIndex, work.Entry.Intents);
        Assert.Contains(fameIndex, performance.Entry.Intents);

        ActionOption[] offered = performanceFirst ? new[] { performance, work } : new[] { work, performance };
        Assert.Equal(offered[0], Assert.Single(advisor.Recommended(context, offered, 1)));

        List<ActionOption> picks = advisor.Recommended(context, offered, 2);
        Assert.Equal(offered.Select(o => o.Entry.Key).ToArray(), picks.Select(o => o.Entry.Key).ToArray());
        Assert.Equal(earnIndex, Assert.Single(picks, o => o.Entry == work.Entry).Reason);
        Assert.Equal(fameIndex, Assert.Single(picks, o => o.Entry == performance.Entry).Reason);
        Assert.Equal(earnIndex, performance.Reason); // The search/category offer is untouched.
        Assert.Equal(picks.ToArray(), advisor.Recommended(context, offered, 2).ToArray());

        Assert.Equal(work, Assert.Single(advisor.Recommended(context, new[] { performance with { Obstacle = "busy" }, work }, 2)));
        Assert.Equal(performance, Assert.Single(advisor.Recommended(context, new[] { performance, performance }, 2)));
        var search = new ActionSearch(advisor.Catalog, null);
        Assert.Equal(performance.Entry, Assert.Single(search.Search(performance.Entry.Names.Ko, new[] { performance })).Option.Entry);
        Assert.Equal(performance.Entry, Assert.Single(search.Search(performance.Entry.Names.En, new[] { performance })).Option.Entry);

        hero.Fame = 10;
        Assert.Equal(offered[0], Assert.Single(advisor.Recommended(context, offered, 2)));
    }

    [Fact]
    public void CategoryHighlightsDoNotLeakIntoExplicitListsAfterOfferChanges()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        hero.Silver = 10;
        hero.Fame = 0;
        IntentDef earn = Actions.Value.Intents.Single(i => i.Id == "core:intent/earn");
        IntentDef fame = Actions.Value.Intents.Single(i => i.Id == "core:intent/fame");
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, new ActionContent(new[] { earn, fame }, Actions.Value.Actions)));
        var context = new ActionContext { World = world, Actor = hero, Venue = "market" };
        List<ActionOption> options = advisor.Options(context);
        ActionOption work = Assert.Single(options, o => o.Entry.Key == "core:activity/haul_sacks");
        ActionOption performance = Assert.Single(options, o => o.Entry.Key == "core:activity/busk");
        Assert.True(work.Open);
        Assert.True(performance.Open);

        ActionOption[] offered = { work, performance };
        ActionOption[] refreshed = { work, performance with { Obstacle = "busy" } };

        // Category badges use the same global recommendations, including reassigned reasons.
        List<ActionOption> picks = advisor.Recommended(context, offered, 4);
        Assert.Equal(2, picks.Count);
        Assert.Equal(picks.ToArray(), advisor.CategoryHighlights(context, offered, work.Entry.Category).ToArray());
        Assert.Equal(work, Assert.Single(advisor.CategoryHighlights(context, refreshed, work.Entry.Category)));

        // A direct search or a verb-only list is not a category, even after a world tick
        // or a failed action changes availability. The explicit result is still searchable.
        var search = new ActionSearch(advisor.Catalog, null);
        foreach (string name in new[] { performance.Entry.Names.Ko, performance.Entry.Names.En })
        {
            Assert.Equal(performance, search.Search(name, offered)[0].Option);
            Assert.Equal(refreshed[1], search.Search(name, refreshed)[0].Option);
            Assert.Empty(advisor.CategoryHighlights(context, offered, null));
            Assert.Empty(advisor.CategoryHighlights(context, refreshed, null));
        }

        Character other = world.People.First(p => p.Id != hero.Id && p.IsAlive);
        Assert.Empty(advisor.CategoryHighlights(context with { Person = other }, offered, work.Entry.Category));
    }

    [Fact]
    public void RefreshedSearchKeepsTheExplicitOrderAndLiveOffersWithoutArmingAnAction()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        hero.Silver = 10;
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero, Venue = "market" };
        List<ActionOption> options = advisor.Options(context);
        ActionOption work = Assert.Single(options, o => o.Entry.Key == "core:activity/haul_sacks");
        ActionOption performance = Assert.Single(options, o => o.Entry.Key == "core:activity/busk");
        ActionOption unrelated = options.First(o => o.Entry != work.Entry && o.Entry != performance.Entry);
        ActionOption[] previous = { performance, work };
        ActionOption blocked = work with { Obstacle = "busy" };
        Assert.False(blocked.Open);

        // A successful action can change the next live offer or remove it entirely.
        List<ActionOption> refreshed = ActionSearch.RefreshResults(previous, new[] { blocked, unrelated, performance });
        Assert.Equal(new[] { performance, blocked }, refreshed.ToArray());
        refreshed = ActionSearch.RefreshResults(refreshed, new[] { unrelated, blocked });
        Assert.Equal(blocked, Assert.Single(refreshed));
        Assert.Empty(ActionSearch.RefreshResults(refreshed, new[] { unrelated }));
        Assert.Empty(ActionSearch.RefreshResults(Array.Empty<ActionOption>(), options));

        // Even if one result remains, Enter must wait for a fresh selection.
        ActionListPage page = ActionListPage.Create(refreshed.Count, 7, 0);
        int selected = page.DefaultSelection(selectFirst: false);
        Assert.Equal(-1, selected);
        Assert.Null(page.SelectedItem(refreshed, selected));
        Assert.Equal(blocked, page.SelectedItem(refreshed, page.MoveSelection(selected, 1)));
    }

    [Theory]
    [InlineData("core:action/retire", false)]
    [InlineData("core:action/teach", false)]
    [InlineData("core:action/recruit_band", false)]
    [InlineData("core:action/name_successor", true)]
    [InlineData("core:action/take_disciple", true)]
    [InlineData("core:action/swear_kinship", true)]
    public void CompanionNeedDoesNotRecommendRelatedButNonRecruitingActions(string key, bool personTarget)
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        IntentDef company = Actions.Value.Intents.Single(i => i.Id == "core:intent/company");
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, new ActionContent(new[] { company }, Actions.Value.Actions)));
        var context = new ActionContext
        {
            World = world, Actor = hero,
            Person = personTarget ? world.People.First(p => p.Id != hero.Id && p.IsAlive) : null,
        };
        Assert.Equal(0, world.CompanionCount(hero.Id));
        ActionOption original = Assert.Single(advisor.Options(context), o => o.Entry.Key == key);
        Assert.Equal(0, original.Reason);

        // Isolate recommendation policy from each command's independent availability gate.
        ActionOption available = original with { Obstacle = null };
        Assert.Empty(advisor.Recommended(context, new[] { available }, 1));
        var search = new ActionSearch(advisor.Catalog, null);
        Assert.Equal(key, Assert.Single(search.Search(available.Entry.Names.Ko, new[] { available })).Option.Entry.Key);
        Assert.Equal(key, Assert.Single(search.Search(available.Entry.Names.En, new[] { available })).Option.Entry.Key);

        if (personTarget)
        {
            ActionOption hire = Assert.Single(advisor.Options(context), o => o.Entry.Key == "core:action/hire_companion");
            Assert.Equal(0, hire.Reason);
            ActionOption openHire = hire with { Obstacle = null };
            Assert.Equal(openHire, Assert.Single(advisor.Recommended(context, new[] { available, openHire }, 1)));
            Assert.Empty(advisor.Recommended(context, new[] { available, hire with { Obstacle = "state" } }, 1));
        }
    }

    [Fact]
    public void TemperamentSuggestsOneOptionalPastimeWithoutInventingANeed()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        hero.Silver = 100;
        hero.Stress = 0;
        Soul soul = world.SoulOf(hero.Id)!;
        Array.Clear(soul.Facets);
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero, Venue = "temple" };

        Assert.Contains(advisor.Options(context), o => o.Open && o.Reason < 0 && o.Entry.Key == "core:activity/pray");
        List<ActionOption> neutral = advisor.Recommended(context, 100);
        Assert.All(neutral, o => Assert.True(o.Reason >= 0));
        // A fame/other need may already suggest a temple action tagged as faith. That incidental
        // search tag must not suppress a distinct optional activity for the pious hero.
        int faith = Enumerable.Range(0, advisor.Catalog.Intents.Count).Single(i => advisor.Catalog.Intents[i].Id == "core:intent/faith");
        Assert.Contains(neutral, o => o.Reason != faith && o.Entry.Intents.Contains(faith));

        soul.Facets[(int)Facet.Piety] = 100;
        List<ActionOption> pious = advisor.Recommended(context, 100);
        ActionOption pastime = Assert.Single(pious, o => o.Reason < 0);
        Assert.True(pastime.Open);
        Assert.Equal(ActionKind.Activity, pastime.Entry.Kind);
        Assert.False(world.ActivityList[pastime.Entry.Index].Crime);
        Assert.Contains(pastime.Entry.Intents, i => advisor.Catalog.Intents[i].Id == "core:intent/faith");
        Assert.Equal(neutral.ToArray(), pious.Take(neutral.Count).ToArray());

        // No extra recommendation for a ruler or a conversation with another person.
        Assert.All(advisor.Recommended(context with { HeroMode = false }, 100), o => Assert.True(o.Reason >= 0));
        Character other = world.People.First(p => p.Id != hero.Id && p.IsAlive);
        Assert.All(advisor.Recommended(context with { Person = other }, 100), o => Assert.True(o.Reason >= 0));
    }

    [Fact]
    public void CourageSuggestsMartialPracticeNotEveryAbilityGain()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        hero.Set(Ability.Valour, 40);
        hero.Silver = 100;
        hero.Stress = 0;
        Soul soul = world.SoulOf(hero.Id)!;
        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Courage] = 100;

        // Keep the real broad search links, but isolate this intent from other needs.
        IntentDef train = Actions.Value.Intents.Single(i => i.Id == "core:intent/train");
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, new ActionContent(new[] { train }, Actions.Value.Actions)));
        var context = new ActionContext { World = world, Actor = hero };
        List<ActionOption> options = advisor.Options(context);
        ActionOption study = Assert.Single(options, o => o.Entry.Key == "core:activity/study");
        ActionOption drill = Assert.Single(options, o => o.Entry.Key == "core:activity/drill_arms");
        Assert.True(study.Open);
        Assert.True(drill.Open);
        Assert.Contains(0, study.Entry.Intents);
        Assert.Contains(0, drill.Entry.Intents);
        Assert.Equal(-1, study.Reason);
        Assert.Equal(-1, drill.Reason);

        Assert.Empty(advisor.Recommended(context, new[] { study }, 3));
        Assert.Equal(drill, Assert.Single(advisor.Recommended(context, new[] { study, drill }, 3)));
        Assert.Equal(drill, Assert.Single(advisor.Recommended(context, new[] { drill, study }, 3)));

        // Do not remove the lesson from the searchable menu or fabricate a need.
        Assert.Contains(study, advisor.Options(context));
        Assert.Equal(-1, drill.Reason);
    }

    [Fact]
    public void CuriosityPrefersDeliberateDiscoveryOverIncidentalOutdoorWork()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        hero.Silver = 100;
        hero.Stress = 0;
        Soul soul = world.SoulOf(hero.Id)!;
        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Curiosity] = 100;

        // Use the shipped exploration links, but isolate the optional advice from other needs.
        IntentDef explore = Actions.Value.Intents.Single(i => i.Id == "core:intent/explore");
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, new ActionContent(new[] { explore }, Actions.Value.Actions)));
        var context = new ActionContext { World = world, Actor = hero, Venue = "wilds" };
        List<ActionOption> options = advisor.Options(context);
        ActionOption work = Assert.Single(options, o => o.Entry.Key == "core:activity/woodcut");
        ActionOption cache = Assert.Single(options, o => o.Entry.Key == "core:activity/dig_cache");
        Assert.Contains(0, work.Entry.Intents);
        Assert.Contains(0, cache.Entry.Intents);
        Assert.Equal(-1, work.Reason);
        Assert.Equal(-1, cache.Reason);

        // A cache may not exist at the fixture's location. Isolate ranking from that world gate.
        ActionOption openWork = work with { Obstacle = null };
        ActionOption openCache = cache with { Obstacle = null };
        Assert.Equal(openCache, Assert.Single(advisor.Recommended(context, new[] { openWork, openCache }, 1)));
        Assert.Equal(openCache, Assert.Single(advisor.Recommended(context, new[] { openCache, openWork }, 1)));
        Assert.Equal(openWork, Assert.Single(advisor.Recommended(context, new[] { openWork, openCache with { Obstacle = "cache" } }, 1)));
        Assert.Equal(openWork, Assert.Single(advisor.Recommended(context, new[] { openWork }, 1)));

        // Neither the search registry nor the normal optional-pastime threshold changes.
        soul.Facets[(int)Facet.Curiosity] = 0;
        Assert.Empty(advisor.Recommended(context, new[] { openWork, openCache }, 1));
        var search = new ActionSearch(advisor.Catalog, null);
        Assert.Equal(work.Entry.Key, Assert.Single(search.Search(work.Entry.Names.Ko, new[] { openWork })).Option.Entry.Key);
        Assert.Equal(work.Entry.Key, Assert.Single(search.Search(work.Entry.Names.En, new[] { openWork })).Option.Entry.Key);
    }

    [Fact]
    public void ImmediateNeedsKeepTheirPlaceAheadOfPastimesAndRespectTheLimit()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        hero.Silver = 8;
        world.DailyOf(hero.Id)!.Hunger = 80;
        Soul soul = world.SoulOf(hero.Id)!;
        Array.Clear(soul.Facets);
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero };
        ActionOption first = Assert.Single(advisor.Recommended(context, 1));
        Assert.True(first.Reason >= 0);

        soul.Facets[(int)Facet.Curiosity] = 100;
        soul.Facets[(int)Facet.Piety] = 100;
        Assert.Equal(first, Assert.Single(advisor.Recommended(context, 1)));
        Assert.Empty(advisor.Recommended(context, 0));
        Assert.Empty(advisor.Recommended(context, -1));
        List<ActionOption> picks = advisor.Recommended(context, 100);
        Assert.All(picks, o => Assert.True(o.Open));
        Assert.Equal(picks.Count, picks.Select(o => o.Entry.Key).Distinct().Count());
        Assert.InRange(picks.Count(o => o.Reason < 0), 0, 1);
    }

    [Theory]
    [InlineData(CampaignWorld.HungryHunger, 0)]
    [InlineData(0, CampaignWorld.WearyFatigue)]
    [InlineData(90, 90)]
    public void OptionalPastimesWaitUntilUrgentPhysicalNeedsAreSatisfied(int hunger, int fatigue)
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        hero.Silver = 100;
        hero.Stress = 0;
        var daily = world.DailyOf(hero.Id)!;
        daily.Hunger = 0;
        daily.Fatigue = 0;
        Soul soul = world.SoulOf(hero.Id)!;
        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Piety] = 100;
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero, Venue = "temple" };
        Assert.True(world.FeelsNeeds(hero));
        Assert.Single(advisor.Recommended(context, 100), o => o.Reason < 0);

        daily.Hunger = hunger;
        daily.Fatigue = fatigue;
        // The optional activity is still available through the action menu, just not pushed as advice.
        Assert.Contains(advisor.Options(context), o => o.Open && o.Entry.Key == "core:activity/pray");
        List<ActionOption> urgent = advisor.Recommended(context, 100);
        Assert.NotEmpty(urgent);
        Assert.All(urgent, o => Assert.True(o.Open && o.Reason >= 0));

        daily.Hunger = 0;
        daily.Fatigue = 0;
        Assert.Single(advisor.Recommended(context, 100), o => o.Reason < 0);
    }

    [Fact]
    public void PhysicalNeedAdviceOffersActualMealsAndSleepRatherThanPreparations()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        var daily = world.DailyOf(hero.Id)!;
        daily.Hunger = 90;
        daily.Fatigue = 90;
        daily.Rations = 0;
        daily.Home = -1;
        hero.Silver = world.HomePrice(world.LocationOf(hero)) + CampaignWorld.DinnerPrice + world.InnPrice(world.LocationOf(hero));
        hero.Stress = 0;
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero };
        int eat = Enumerable.Range(0, advisor.Catalog.Intents.Count).Single(i => advisor.Catalog.Intents[i].Id == "core:intent/eat");
        int sleep = Enumerable.Range(0, advisor.Catalog.Intents.Count).Single(i => advisor.Catalog.Intents[i].Id == "core:intent/sleep");

        List<ActionOption> options = advisor.Options(context);
        foreach (string key in new[] { "core:action/buy_home", "core:action/lodge", "core:action/pack" })
        {
            ActionOption preparation = Assert.Single(options, o => o.Entry.Key == key);
            Assert.True(preparation.Open);
            Assert.Contains(key == "core:action/pack" ? eat : sleep, preparation.Entry.Intents);
        }

        List<ActionOption> recommended = advisor.Recommended(context, 100);
        Assert.Equal("core:action/dine", Assert.Single(recommended, o => o.Reason == eat).Entry.Key);
        Assert.Equal("core:action/sleep", Assert.Single(recommended, o => o.Reason == sleep).Entry.Key);
    }

    [Fact]
    public void UnaffordableMealDoesNotTurnPackingRationsIntoEatingAdvice()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        var daily = world.DailyOf(hero.Id)!;
        daily.Hunger = 90;
        daily.Fatigue = 0;
        daily.Rations = 0;
        hero.Silver = CampaignWorld.MealPrice;
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero };
        int eat = Enumerable.Range(0, advisor.Catalog.Intents.Count).Single(i => advisor.Catalog.Intents[i].Id == "core:intent/eat");

        List<ActionOption> options = advisor.Options(context);
        Assert.False(Assert.Single(options, o => o.Entry.Key == "core:action/dine").Open);
        Assert.True(Assert.Single(options, o => o.Entry.Key == "core:action/pack").Open);
        Assert.DoesNotContain(advisor.Recommended(context, 100), o => o.Reason == eat);
    }

    [Theory]
    [InlineData(CampaignWorld.HungryHunger, 0, 1)]
    [InlineData(0, CampaignWorld.WearyFatigue, 1)]
    [InlineData(CampaignWorld.HungryHunger, CampaignWorld.WearyFatigue, 2)]
    public void LimitedAdviceSlotsPreferDirectUrgentRelief(int hunger, int fatigue, int count)
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        hero.Silver = 8; // The earn intent is stronger than either threshold-level physical need.
        var daily = world.DailyOf(hero.Id)!;
        daily.Hunger = hunger;
        daily.Fatigue = fatigue;
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero };

        List<ActionOption> picks = advisor.Recommended(context, count);
        Assert.Equal(count, picks.Count);
        Assert.All(picks, o => Assert.True(o.Open));
        if (hunger > 0)
        {
            Assert.Contains(picks, o => o.Entry.Key == "core:action/dine");
        }
        if (fatigue > 0)
        {
            Assert.Contains(picks, o => o.Entry.Key == "core:action/sleep");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MoneyNeedDoesNotRecommendCrimeButExplicitSearchStillFindsIt(bool personTarget)
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        hero.Silver = 0;
        string key = personTarget ? "core:interaction/pick_pocket" : "core:activity/pickpocket";
        Character? other = null;
        if (personTarget)
        {
            var theft = world.InteractionList.Single(def => def.Id.ToString() == key);
            other = world.People.First(p => world.InteractionObstacle(hero, p, theft) is null);
        }

        // Isolate the earn intent so an unrelated higher-ranked action cannot mask the regression.
        IntentDef earn = Actions.Value.Intents.Single(i => i.Id == "core:intent/earn") with
        {
            Links = personTarget
                ? new IntentLinks { Interactions = new[] { key } }
                : new IntentLinks { Activities = new[] { key } },
        };
        var catalog = ActionCatalog.Build(world, new ActionContent(new[] { earn }, Actions.Value.Actions));
        var advisor = new ActionAdvisor(catalog);
        var context = new ActionContext { World = world, Actor = hero, Person = other, Venue = personTarget ? null : "market" };
        List<ActionOption> options = advisor.Options(context);
        ActionOption crime = Assert.Single(options, o => o.Entry.Key == key);
        Assert.True(crime.Open);
        Assert.Equal(0, crime.Reason);
        Assert.Empty(advisor.Recommended(context, 100));

        var search = new ActionSearch(catalog, null);
        Assert.Equal(key, search.Search(crime.Entry.Names.Ko, options)[0].Option.Entry.Key);
        Assert.Equal(key, search.Search(crime.Entry.Names.En, options)[0].Option.Entry.Key);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(25)]
    public void MoneyNeedDoesNotRecommendWageringSilver(int silver)
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        hero.Silver = silver;
        const string key = "core:interaction/gamble_with";
        IntentDef earn = Actions.Value.Intents.Single(i => i.Id == "core:intent/earn");
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, new ActionContent(new[] { earn }, Actions.Value.Actions)));
        var context = new ActionContext
        {
            World = world, Actor = hero,
            Person = world.People.First(p => p.Id != hero.Id && p.IsAlive),
        };
        ActionOption original = Assert.Single(advisor.Options(context), o => o.Entry.Key == key);
        Assert.Equal(0, original.Reason);

        // Keep the actual earn links; isolate advice from the independent interaction obstacle.
        ActionOption available = original with { Obstacle = null };
        Assert.Empty(advisor.Recommended(context, new[] { available }, 1));
        var search = new ActionSearch(advisor.Catalog, null);
        Assert.Equal(key, Assert.Single(search.Search(available.Entry.Names.Ko, new[] { available })).Option.Entry.Key);
        Assert.Equal(key, Assert.Single(search.Search(available.Entry.Names.En, new[] { available })).Option.Entry.Key);
    }

    [Fact]
    public void BrokeMarketHeroStillGetsLawfulWorkAdvice()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        hero.Silver = 0;
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero, Venue = "market" };
        int earn = Enumerable.Range(0, advisor.Catalog.Intents.Count)
            .Single(i => advisor.Catalog.Intents[i].Id == "core:intent/earn");
        List<ActionOption> picks = advisor.Recommended(context, 100);
        ActionOption work = Assert.Single(picks, o => o.Reason == earn);
        Assert.Equal(ActionKind.Activity, work.Entry.Kind);
        Assert.False(world.ActivityList[work.Entry.Index].Crime);
        Assert.Contains(advisor.Options(context), o => o.Open && o.Entry.Key == "core:activity/pickpocket");
    }

    [Fact]
    public void RoadFoodAndHomeActionsReflectTheActualDailyObstacles()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        var daily = world.DailyOf(hero.Id)!;
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, Actions.Value));
        var context = new ActionContext { World = world, Actor = hero };
        const string pack = "core:action/pack";
        const string home = "core:action/buy_home";

        void Check(string key, string? obstacle)
        {
            ActionOption option = Assert.Single(advisor.Options(context), o => o.Entry.Key == key);
            Assert.Equal(obstacle, option.Obstacle);
            Assert.Equal(obstacle is null, option.Open);
            if (obstacle is not null)
            {
                Assert.DoesNotContain(advisor.Recommended(context, 100), o => o.Entry.Key == key);
            }
        }

        hero.Silver = world.HomePrice(world.LocationOf(hero)) + CampaignWorld.MealPrice;
        daily.Rations = CampaignWorld.MaxRations;
        daily.Home = world.LocationOf(hero);
        Check(pack, "full");
        Check(home, "home");

        daily.Rations--;
        daily.Home = -1;
        Check(pack, null);
        Check(home, null);

        hero.Silver = 0;
        Check(pack, "silver");
        Check(home, "silver");

        hero.Silver = world.HomePrice(world.LocationOf(hero)) + CampaignWorld.MealPrice;
        hero.TravelTo = world.LinksOf(hero.Region)[0];
        Check(pack, "travel");
        Check(home, "travel");
        hero.TravelTo = -1;
        Check(pack, null);
        Check(home, null);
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
    public void UnmatchedSearchShowsAdviceWithoutArmingAnUnrelatedAction()
    {
        CampaignWorld world = World(5);
        Character hero = world.CharacterById(world.CreatedHero)!;
        IntentDef train = Actions.Value.Intents.Single(i => i.Id == "core:intent/train");
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, new ActionContent(new[] { train }, Actions.Value.Actions)));
        var context = new ActionContext { World = world, Actor = hero };
        List<ActionOption> options = advisor.Options(context);
        ActionOption study = Assert.Single(options, o => o.Entry.Key == "core:activity/study");
        ActionOption unrelated = options.First(o => o.Open && !o.Entry.Intents.Contains(0));
        ActionOption[] shown = { unrelated };

        void Check(float[] intents, ActionOption[] offered, ActionMatch[] matches, int best, bool selectFirst)
        {
            var presentation = ActionSearch.PresentationFor(intents, offered, matches);
            Assert.Equal((best, selectFirst), presentation);
            ActionListPage page = ActionListPage.Create(shown.Length, 7, 0);
            int selection = page.DefaultSelection(presentation.SelectFirst);
            Assert.Equal(selectFirst ? unrelated : null, page.SelectedItem(shown, selection));
            Assert.Equal(unrelated, page.SelectedItem(shown, page.MoveSelection(selection, 1)));
        }

        Check(new[] { 0f }, shown, Array.Empty<ActionMatch>(), 0, false);
        Check(new[] { 0.9f }, shown, new[] { new ActionMatch(unrelated, 0.89f, -1) }, 0, false);
        Check(new[] { 0.9f }, shown, new[] { new ActionMatch(unrelated, 1.28f, -1) }, 0, true);
        Check(new[] { 0.9f }, new[] { study }, new[] { new ActionMatch(study, 0.85f, 0) }, 0, true);
        Check(new[] { 0.1f }, shown, new[] { new ActionMatch(unrelated, 0.5f, -1) }, 0, true);
        Check(Array.Empty<float>(), shown, Array.Empty<ActionMatch>(), -1, false);
        Check(Array.Empty<float>(), shown, new[] { new ActionMatch(unrelated, 1.28f, -1) }, -1, true);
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
