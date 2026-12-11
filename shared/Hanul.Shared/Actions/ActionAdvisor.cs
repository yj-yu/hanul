using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Shared.Actions;

/// <summary>What the menu is opened on: the hero, and the person or town place they clicked, if any.</summary>
public sealed record ActionContext
{
    public required CampaignWorld World { get; init; }

    /// <summary>The played hero, or the ruler on the ruler's map.</summary>
    public required Character Actor { get; init; }

    /// <summary>Whether the run plays one hero (the hero's-rise mode).</summary>
    public bool HeroMode { get; init; } = true;

    /// <summary>The person clicked, or null for the hero alone.</summary>
    public Character? Person { get; init; }

    /// <summary>The town place clicked (tavern, market …), or null for the whole town.</summary>
    public string? Venue { get; init; }
}

/// <summary>One entry of the catalog as it stands right now: open or not (and why), and how much the hero needs it.</summary>
public sealed record ActionOption
{
    public required ActionEntry Entry { get; init; }

    public int Actor { get; init; } = -1;

    public string? Venue { get; init; }

    /// <summary>The person it is done to, or -1.</summary>
    public int Person { get; init; } = -1;

    public (int MissionId, int SuccessorId)? ReliefHandoff { get; init; }

    /// <summary>The exact item and terms currently offered for a local crafted gear sale.</summary>
    public LocalCraftSaleQuote? CraftSale { get; init; }

    public RoadFoodGift? RoadFood { get; init; }

    public RoadFoodReunion? FoodReunion { get; init; }

    public HousePeaceMeal? PeaceMeal { get; init; }

    public RoadDirectionsReunion? RoadDirections { get; init; }

    public PilgrimAccountOffer? PilgrimAccount { get; init; }

    public MarketHomeRoad? HomeRoad { get; init; }

    public MarketWelcome? Welcome { get; init; }

    public RumourAftermath? RumourAftermath { get; init; }

    /// <summary>The sim's reason it cannot be done now ("silver", "busy" …), or null when it can.</summary>
    public string? Obstacle { get; init; }

    /// <summary>How strongly it is recommended (needs of the hero it answers, plus the place and the person in view).</summary>
    public int Score { get; init; }

    /// <summary>The strongest need in Options, or the assigned need in Recommended; -1 for no need.</summary>
    public int Reason { get; init; } = -1;

    public bool Open => Obstacle is null;
}

/// <summary>
/// Reads the hero's state into needs (hungry, broke, stressed, wanted …) and turns the catalog into the options open in a
/// context, each scored so the menu can lead with what the hero needs now. Read-only: running an option is the client's.
/// </summary>
public sealed class ActionAdvisor
{
    /// <summary>The stake a gamble from the menu puts down when the hero can afford it.</summary>
    public const int MenuStake = 10;

    private readonly ActionCatalog _catalog;

    public ActionAdvisor(ActionCatalog catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public ActionCatalog Catalog => _catalog;

    /// <summary>How pressing each intent of the catalog is for the actor (sum of the weights of its needs that hold).</summary>
    public int[] Needs(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var needs = new int[_catalog.Intents.Count];
        for (int i = 0; i < needs.Length; i++)
        {
            foreach (IntentNeed need in _catalog.Intents[i].Needs)
            {
                if (Stat(context, need.Stat) is int value && (need.Below is null || value < need.Below) && (need.Above is null || value > need.Above))
                {
                    needs[i] += need.Weight;
                }
            }
        }

        return needs;
    }

    /// <summary>The value of a need's stat for the actor, or null when it does not apply here (relation with no person).</summary>
    public static int? Stat(ActionContext context, string stat)
    {
        ArgumentNullException.ThrowIfNull(context);
        Character actor = context.Actor;
        CampaignWorld world = context.World;
        bool feels = context.HeroMode && world.FeelsNeeds(actor);
        return stat switch
        {
            "silver" => actor.Silver,
            "stress" => actor.Stress,
            "fame" => actor.Fame,
            "heat" => world.HeatOf(actor.Id),
            "hunger" => feels ? world.DailyOf(actor.Id)?.Hunger ?? 0 : null,
            "fatigue" => feels ? world.DailyOf(actor.Id)?.Fatigue ?? 0 : null,
            "companions" => context.HeroMode ? world.CompanionsOf(actor.Id, new List<Character>()) : null,
            "friends" => actor.Relations.Count(r => r.Value >= 40 && world.CharacterById(r.Other) is { IsAlive: true }),
            "unmarried" => actor.Spouse < 0 && actor.IsAdultAt(world.Day, world.DaysPerYear) ? 1 : 0,
            "masterless" => context.HeroMode && actor.Faction < 0 ? 1 : 0,
            "relation" => context.Person is { } other ? actor.RelationWith(other.Id) : null,
            _ => null,
        };
    }

    /// <summary>The stats a need may name (the content checker keeps intents to these).</summary>
    public static IReadOnlyList<string> Stats { get; } = new[]
    {
        "silver", "stress", "fame", "heat", "hunger", "fatigue", "companions", "friends", "unmarried", "masterless", "relation",
    };

    /// <summary>Every option of the context, best first: open ones before closed, then by score, then catalog order.</summary>
    public List<ActionOption> Options(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        int[] needs = Needs(context);
        var options = new List<ActionOption>();
        foreach (ActionEntry entry in _catalog.Entries)
        {
            if (!Offered(context, entry))
            {
                continue;
            }

            var handoff = entry.Builtin?.Verb == "retire_with_relief" ? context.World.ReliefHandoffOf(context.Actor) : null;
            if (entry.Builtin?.Verb == "retire_with_relief" && handoff is null)
            {
                continue;
            }

            LocalCraftSaleQuote? sale = null;
            if (entry.Builtin?.Verb == "sell_local_craft")
            {
                if (context.Person is not { } buyer || context.World.OfferLocalCraft(context.Actor, buyer) is not { } quote)
                {
                    continue;
                }

                sale = quote;
            }

            MarketHomeRoad? homeRoad = null;
            if (entry.Builtin?.Verb == "show_market_home_road")
            {
                if (context.Person is not { } resident || context.World.QuoteMarketHomeRoad(context.Actor, resident) is not { } road)
                {
                    continue;
                }
                homeRoad = road;
            }

            RoadFoodGift? food = null;
            if (entry.Builtin?.Verb == "share_road_food")
            {
                if (context.Person is not { } traveller || context.World.QuoteRoadFoodGift(context.Actor, traveller) is not { } gift)
                {
                    continue;
                }
                food = gift;
            }

            MarketWelcome? welcome = entry.Builtin?.Verb is { } verb && WelcomeChoice(verb) is { } gesture
                && context.Person is { } host ? context.World.QuoteMarketWelcome(context.Actor, host, gesture) : null;
            RumourAftermath? aftermath = RumourChoice(entry.Builtin?.Verb) is { } choice && context.Person is { } participant
                ? context.World.QuoteRumourAftermath(context.Actor, participant, choice) : null;
            RoadDirectionsReunion? directions = entry.Builtin?.Verb == "tell_road_directions" && context.Person is { } guide
                ? context.World.RoadDirectionsReunions(context.Actor, guide.Id).First() : null;
            RoadFoodReunion? foodReunion = entry.Builtin?.Verb == "recall_road_meal" && context.Person is { } recipient
                ? context.World.RoadFoodReunionWith(context.Actor, recipient) : null;
            HousePeaceMeal? peaceMeal = entry.Builtin?.Verb == "share_house_peace_meal" && context.Person is { } guest
                ? context.World.QuoteHousePeaceMeal(context.Actor, guest) : null;
            PilgrimAccountOffer? account = entry.Builtin?.Verb == "hear_pilgrim_account" && context.Person is { } pilgrim
                ? context.World.PilgrimAccountOf(context.Actor, pilgrim.Id) : null;
            string? obstacle = handoff is not null || sale.HasValue || food.HasValue || homeRoad.HasValue || welcome.HasValue
                || aftermath.HasValue || directions.HasValue || foodReunion.HasValue || peaceMeal.HasValue || account.HasValue
                ? null : Obstacle(context, entry);
            int score = 0;
            int reason = -1;
            foreach (int intent in entry.Intents)
            {
                if (needs[intent] > score)
                {
                    score = needs[intent];
                    reason = intent;
                }
            }

            if (context.Venue is not null && entry.Venue == context.Venue)
            {
                score += 15;
            }

            if (context.Person is not null && entry.Target == ActionTarget.Person)
            {
                score += 10;
            }

            if (aftermath.HasValue)
                score += 20;

            options.Add(new ActionOption
            {
                Entry = entry, Actor = context.Actor.Id, Venue = context.Venue, Person = context.Person?.Id ?? -1,
                ReliefHandoff = handoff, CraftSale = sale, RoadFood = food, HomeRoad = homeRoad, Welcome = welcome, RumourAftermath = aftermath,
                FoodReunion = foodReunion, PeaceMeal = peaceMeal, RoadDirections = directions, PilgrimAccount = account, Obstacle = obstacle, Score = score, Reason = reason,
            });
        }

        return options
            .Select((o, i) => (o, i))
            .OrderBy(x => x.o.Open ? 0 : 1)
            .ThenByDescending(x => x.o.Score)
            .ThenBy(x => x.i)
            .Select(x => x.o)
            .ToList();
    }

    /// <summary>Global recommendation badges for a category list. Explicit search and single-verb
    /// lists have no category and should not acquire these badges when their offers refresh.</summary>
    public List<ActionOption> CategoryHighlights(ActionContext context, IReadOnlyList<ActionOption> options,
        ActionCategory? category) =>
        category.HasValue && context.Person is null ? Recommended(context, options, 4) : new List<ActionOption>();

    /// <summary>One open option per current need, then at most one optional pastime suited to the hero's temperament.</summary>
    public List<ActionOption> Recommended(ActionContext context, int count = 3)
    {
        ArgumentNullException.ThrowIfNull(context);
        return count <= 0 ? new List<ActionOption>() : Recommended(context, Options(context), count);
    }

    /// <summary>Rank a current, already-filtered subset of Options in its original order.</summary>
    public List<ActionOption> Recommended(ActionContext context, IReadOnlyList<ActionOption> options, int count = 3)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);
        var picked = new List<ActionOption>();
        if (count <= 0)
        {
            return picked;
        }

        int[] needs = Needs(context);
        var owners = new Dictionary<int, int>();
        var selected = new HashSet<ActionEntry>();
        bool hungry = Stat(context, "hunger") is >= CampaignWorld.HungryHunger;
        bool weary = Stat(context, "fatigue") is >= CampaignWorld.WearyFatigue;
        // When the recommendation slots are scarce, direct relief of an urgent physical
        // need comes before contextual bonuses and other needs. Preserve score order within each tier.
        IEnumerable<ActionOption> ranked = hungry || weary
            ? options.OrderByDescending(option => option.Entry.Builtin?.Verb switch
            {
                "dine" => hungry,
                "sleep" => weary,
                _ => false,
            })
            : options;
        bool UrgentRelief(ActionOption option) => option.Entry.Builtin?.Verb switch
        {
            "dine" => hungry,
            "sleep" => weary,
            _ => false,
        };

        // Preserve the ranked action order. If its strongest need is already covered, try
        // another positive, direct need first. Only then move an earlier pick to another
        // reason, without dropping that action or moving urgent food/sleep advice.
        bool TryAssign(ActionOption option, HashSet<int> visited, out int reason)
        {
            int[] candidates = option.Entry.Intents
                .Where(i => needs[i] > 0 && !IsIndirectNeedMatch(option, i))
                .OrderByDescending(i => needs[i])
                .ThenByDescending(i => i == option.Reason)
                .ToArray();

            foreach (int intent in candidates)
            {
                if (!owners.ContainsKey(intent) && !visited.Contains(intent))
                {
                    reason = intent;
                    return true;
                }
            }

            foreach (int intent in candidates)
            {
                if (!visited.Add(intent) || !owners.TryGetValue(intent, out int index)
                    || UrgentRelief(picked[index]))
                {
                    continue;
                }

                if (TryAssign(picked[index], visited, out int alternative))
                {
                    picked[index] = picked[index] with { Reason = alternative };
                    owners[alternative] = index;
                    reason = intent;
                    return true;
                }
            }

            reason = -1;
            return false;
        }

        foreach (ActionOption option in ranked)
        {
            if (!option.Open || option.Reason < 0 || IsCrime(context, option)
                || IsIndirectNeedMatch(option, option.Reason) || selected.Contains(option.Entry))
            {
                continue;
            }

            if (TryAssign(option, new HashSet<int>(), out int reason))
            {
                owners[reason] = picked.Count;
                selected.Add(option.Entry);
                picked.Add(option with { Reason = reason });
                if (picked.Count == count)
                {
                    return picked;
                }
            }
        }

        // An optional pastime must not compete with food or sleep when the hero is already suffering.
        // Use the same thresholds as the urgent daily-life HUD, and respect needs-disabled games.
        if (hungry || weary)
        {
            return picked;
        }

        // Temperament is a suggestion, never a fabricated need. In particular, do not recommend
        // entering a screen, crime, or a diplomatic/war action merely because of a personality facet.
        // Leave Reason unset so the client shows the action's normal bilingual description.
        if (context.HeroMode && context.Person is null && context.World.SoulOf(context.Actor.Id) is { } soul)
        {
            ActionOption? pastime = null;
            int best = CampaignWorld.MarkedFacet - 1;
            bool bestIsIncidentalExploration = false;
            foreach (ActionOption option in options)
            {
                if (!option.Open || option.Reason >= 0 || option.Entry.Kind != ActionKind.Activity
                    || IsCrime(context, option))
                {
                    continue;
                }

                foreach (int intent in option.Entry.Intents)
                {
                    // An action may serve many broad search intents (e.g. every temple activity
                    // serves faith). Only suppress a need that was actually recommended for that
                    // intent, not a different action with an incidental matching tag.
                    if (owners.ContainsKey(intent))
                    {
                        continue;
                    }

                    string intentId = _catalog.Intents[intent].Id;
                    bool exploration = intentId == "core:intent/explore";
                    bool deliberateExploration = exploration && IsDeliberateExploration(context.World.ActivityList[option.Entry.Index]);
                    int affinity = intentId switch
                    {
                        "core:intent/faith" => soul.FacetOf(Facet.Piety),
                        "core:intent/study" or "core:intent/explore" => soul.FacetOf(Facet.Curiosity),
                        // Search also tags generic ability gains as training (e.g. studying letters).
                        // Courage should only suggest a martial pastime, not an unrelated lesson.
                        "core:intent/train" when IsMartialPractice(context.World.ActivityList[option.Entry.Index]) => soul.FacetOf(Facet.Courage),
                        _ => 0,
                    };
                    // An incidental wilds tag is useful for search, but a curious hero should
                    // prefer a concrete discovery over routine outdoor work at equal affinity.
                    // Preserve the original order for other facets and equally specific activities.
                    if (affinity > best || (affinity == best && bestIsIncidentalExploration && deliberateExploration))
                    {
                        best = affinity;
                        pastime = option;
                        bestIsIncidentalExploration = exploration && !deliberateExploration;
                    }
                }
            }

            if (pastime is not null)
            {
                picked.Add(pastime);
            }
        }

        return picked;
    }

    /// <summary>Prioritize available personal encounters over generic conversation, without arming unrelated actions.</summary>
    public static List<ActionOption> ConversationStarters(ActionContext context, IReadOnlyList<ActionOption> options, int count = 4)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);
        if (context.Person is null || count <= 0)
        {
            return new List<ActionOption>();
        }

        return options.Where(o => o.Open && (IsPersonalSupport(context.World, o.Entry) || o.RoadDirections.HasValue
                || o.FoodReunion.HasValue || o.PilgrimAccount.HasValue || o.RumourAftermath.HasValue || o.Welcome.HasValue || o.HomeRoad.HasValue
                || o.RoadFood.HasValue || o.Entry.Key is "core:interaction/chat" or "core:interaction/ask_rumors"
                or "core:interaction/ask_advice" or "core:action/discuss_house_tie" or "core:action/request_house_aid"))
            .OrderByDescending(o => IsPersonalSupport(context.World, o.Entry))
            .ThenByDescending(o => o.FoodReunion.HasValue || o.RoadDirections.HasValue || o.PilgrimAccount.HasValue)
            .ThenByDescending(o => o.RumourAftermath.HasValue || o.Welcome.HasValue || o.HomeRoad.HasValue || o.RoadFood.HasValue)
            .ThenByDescending(o => o.Entry.Key == "core:interaction/chat")
            .ThenByDescending(o => o.Entry.Key is "core:action/discuss_house_tie" or "core:action/request_house_aid")
            .Take(count).ToList();
    }

    public static bool IsPersonalSupport(CampaignWorld world, ActionEntry entry) =>
        entry.Kind == ActionKind.Interaction && world.InteractionList[entry.Index].Special
            is InteractionSpecial.PersonalSupport or InteractionSpecial.DeclinePersonalSupport or InteractionSpecial.AcceptFavorProvisions;

    private static bool IsDeliberateExploration(ActivityDef activity) => activity.Requires.Cache
        || activity.Success.Any(effect => effect.Kind is LifeEffectKind.Cache or LifeEffectKind.Chart
            or LifeEffectKind.Reveal or LifeEffectKind.Lore or LifeEffectKind.Encounter);

    private static bool IsMartialPractice(ActivityDef activity) => activity.Venue == "yard"
        || activity.Success.Any(effect => effect.Amount > 0 &&
            (effect.Kind == LifeEffectKind.Ability && effect.Ability is ("valour" or "command")
                || effect.Kind == LifeEffectKind.Skill && effect.Skill == ContentId.Parse("core:skill/arms")));

    // The player may choose shady work explicitly, but a generic need such as earning
    // silver is not consent to a crime. Keep these entries in Options and typed search.
    private static bool IsCrime(ActionContext context, ActionOption option) => option.Entry.Kind switch
    {
        ActionKind.Activity => context.World.ActivityList[option.Entry.Index].Crime,
        ActionKind.Interaction => context.World.InteractionList[option.Entry.Index].Crime,
        _ => false,
    };

    // Search intentionally links related actions to broad intents. Advice must address the
    // actual need: buying supplies is not eating, and handing over the story is not finding a companion.
    private bool IsIndirectNeedMatch(ActionOption option, int intent) => _catalog.Intents[intent].Id switch
    {
        // A successful wager pays silver, but losing can make a light purse even lighter.
        "core:intent/earn" => option.Entry.Key == "core:interaction/gamble_with",
        "core:intent/eat" => option.Entry.Builtin?.Verb == "pack",
        "core:intent/sleep" => option.Entry.Builtin?.Verb is "buy_home" or "lodge"
            || option.Entry.Key == "core:activity/camp_out",
        "core:intent/company" => option.Entry.Builtin?.Verb is "retire" or "teach" or "name_successor" or "take_disciple" or "swear_kinship"
            || option.Entry.Builtin?.Hotkey == "hero.recruit",
        _ => false,
    };

    private static MarketWelcomeChoice? WelcomeChoice(string? verb) => verb switch
    {
        "take_homecoming_provisions" => MarketWelcomeChoice.Provisions,
        "accept_homecoming_good_word" => MarketWelcomeChoice.GoodWord,
        "hear_homecoming_road_warning" => MarketWelcomeChoice.RoadWarning,
        _ => null,
    };

    private static RumourAftermathChoice? RumourChoice(string? verb) => verb switch
    {
        "keep_rumour_private" => RumourAftermathChoice.KeepPrivate,
        "ask_rumour_good_word" => RumourAftermathChoice.AskForGoodWord,
        "offer_rumour_truce" => RumourAftermathChoice.OfferTruce,
        _ => null,
    };

    /// <summary>Whether the entry belongs in this context at all (the right target, mode and place).</summary>
    public static bool Offered(ActionContext context, ActionEntry entry)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(entry);
        if ((entry.Target == ActionTarget.Person) != (context.Person is not null))
        {
            return false;
        }

        if ((entry.Mode == ActionMode.Hero && !context.HeroMode) || (entry.Mode == ActionMode.Ruler && context.HeroMode))
        {
            return false;
        }

        if (!context.HeroMode && entry.Kind != ActionKind.Builtin)
        {
            return false;
        }

        if (RumourChoice(entry.Builtin?.Verb) is { } choice)
            return context.Person is { } participant && context.World.QuoteRumourAftermath(context.Actor, participant, choice).HasValue;
        if (WelcomeChoice(entry.Builtin?.Verb) is { } gesture)
            return context.Person is { } host && context.World.QuoteMarketWelcome(context.Actor, host, gesture).HasValue;
        if (entry.Builtin?.Verb == "share_house_peace_meal")
            return context.Person is { } guest && context.World.QuoteHousePeaceMeal(context.Actor, guest).HasValue;
        if (entry.Builtin?.Verb == "recall_road_meal")
            return context.Person is { } recipient && context.World.RoadFoodReunionWith(context.Actor, recipient).HasValue;
        if (entry.Builtin?.Verb == "tell_road_directions")
            return context.Person is { } guide && context.World.RoadDirectionsReunions(context.Actor, guide.Id).Any();
        if (entry.Builtin?.Verb == "hear_pilgrim_account")
            return context.Person is { } pilgrim && context.World.PilgrimAccountOf(context.Actor, pilgrim.Id).HasValue;
        if (entry.Builtin?.Verb == "discuss_house_tie")
            return context.Person is { } other && context.World.HouseMeetingWith(context.Actor, other).HasValue;
        if (entry.Builtin?.Verb == "request_house_aid")
            return context.Person is { } donor && context.World.CanRequestHouseAid(context.Actor, donor);

        if (entry.Kind == ActionKind.Interaction && context.World.InteractionList[entry.Index].Special
            is InteractionSpecial.PersonalSupport or InteractionSpecial.DeclinePersonalSupport)
            return context.Person is { } requester && context.World.PersonalSupportAskedOf(context.Actor, requester).HasValue;

        if (entry.Kind == ActionKind.Interaction && context.World.InteractionList[entry.Index].Special == InteractionSpecial.AcceptFavorProvisions)
            return context.Person is { } benefactor && context.World.FavorProvisionsFrom(context.Actor, benefactor) > 0;

        return context.Venue is null || entry.Venue is null || entry.Venue == context.Venue;
    }

    /// <summary>The sim's reason the entry cannot be done now, or null.</summary>
    public static string? Obstacle(ActionContext context, ActionEntry entry)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(entry);
        CampaignWorld world = context.World;
        Character actor = context.Actor;
        Character? other = context.Person;
        switch (entry.Kind)
        {
            case ActionKind.Activity:
                return world.ActivityObstacle(actor, world.ActivityList[entry.Index]);
            case ActionKind.Interaction:
                return other is null ? "target" : world.InteractionObstacle(actor, other, world.InteractionList[entry.Index]);
            case ActionKind.Venture:
                return world.FoundObstacle(actor, world.VentureList[entry.Index]);
            default:
                break;
        }

        BuiltinActionDef def = entry.Builtin!;
        if (def.Hotkey == "hero.food_market")
        {
            return world.DailyObstacle(actor);
        }

        if (def.Hotkey == "hero.relief_wagon")
        {
            return world.DailyObstacle(actor) ?? (world.LinksOf(world.LocationOf(actor))
                .Any(to => world.QuoteFrontierReliefWagon(actor, to) is not null) ? null : "target");
        }

        return def.Verb switch
        {
            "pack" => world.PackObstacle(actor),
            "buy_home" => world.HomeObstacle(actor),
            "dine" => world.DineObstacle(actor),
            "lodge" => world.LodgeObstacle(actor, 1),
            "sleep" => world.DailyObstacle(actor),
            "gamble" => world.GambleObstacle(actor, Math.Max(1, Math.Min(MenuStake, actor.Silver))),
            "hire_companion" => other is null ? "target" : world.CompanionObstacle(actor, other),
            "show_market_home_road" => other is not null && world.QuoteMarketHomeRoad(actor, other).HasValue ? null : "target",
            "take_homecoming_provisions" or "accept_homecoming_good_word" or "hear_homecoming_road_warning" => Offered(context, entry) ? null : "target",
            "sell_local_craft" => other is not null && world.OfferLocalCraft(actor, other).HasValue ? null : "target",
            "share_road_food" => other is not null && world.QuoteRoadFoodGift(actor, other).HasValue ? null : "target",
            "hear_pilgrim_account" => Offered(context, entry) ? null : "target",
            "swear_kinship" => other is null ? "target" : world.SwearObstacle(actor, other),
            "name_successor" => other is null ? "target" : world.SuccessorObstacle(actor, other),
            "drill" => world.DrillObstacle(actor),
            "retire" => world.RetireObstacle(actor),
            "retire_with_relief" => world.ReliefHandoffOf(actor) is null ? "state" : null,
            "take_disciple" => other is null ? "target" : world.DiscipleObstacle(actor, other),
            "teach" => world.TeachObstacle(actor),
            "propose" => other is null ? "target" : world.ProposeObstacle(actor, other, 0),
            "search_region" => world.SearchObstacle(actor),
            "hire_guide" => world.GuideObstacle(actor),
            "browse_books" => def.Arg is { } place ? world.BrowseObstacle(actor, ContentId.Parse(place)) : "none",
            _ => null,
        };
    }

    /// <summary>The game a "gamble" built-in plays.</summary>
    public static GambleGame GameOf(BuiltinActionDef def) => def?.Arg switch
    {
        "high_low" => GambleGame.HighLow,
        "cards" => GambleGame.Cards,
        _ => GambleGame.OddEven,
    };
}
