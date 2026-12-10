using System;
using System.Collections.Generic;
using Godot;
using Hanul.Shared.Actions;
using Hanul.Shared.Mind;
using Hanul.Shared.Sense;
using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The action registry of a run: the catalog of everything the player can do, the advisor that scores it by the hero's
/// needs, the typed search over it, and the one place that turns a chosen option into a command, a panel or a key.
/// </summary>
public sealed partial class CampaignRun
{
    private const string SensePath = "res://assets/sense/sense.bin";

    private static ActionContent? _actionContent;
    private static SenseModel? _sense;
    private static bool _senseTried;

    internal Func<string, bool>? CommandAvailable { get; set; }
    internal Func<bool>? InFields { get; set; }
    private readonly List<SavedConversationTurn> _conversationHistory = new();

    internal IEnumerable<SavedConversationTurn> ConversationsWith(int actor, int person)
    {
        for (int i = _conversationHistory.Count - 1; i >= 0; i--)
        {
            SavedConversationTurn turn = _conversationHistory[i];
            if (turn.Actor == actor && turn.Person == person)
            {
                yield return turn;
            }
        }
    }

    internal void RememberConversation(int actor, int person, string name, string question, string answer)
    {
        _conversationHistory.Add(new SavedConversationTurn(World.Tick, actor, person,
            ShortConversationText(name, SavedConversationTurn.MaxNameLength),
            ShortConversationText(question, SavedConversationTurn.MaxQuestionLength),
            ShortConversationText(answer, SavedConversationTurn.MaxAnswerLength)));

        int count = 0;
        for (int i = _conversationHistory.Count - 1; i >= 0; i--)
        {
            SavedConversationTurn turn = _conversationHistory[i];
            if (turn.Actor == actor && turn.Person == person && ++count > SavedConversationTurn.MaxTurnsPerPair)
            {
                _conversationHistory.RemoveAt(i);
                break;
            }
        }
        if (_conversationHistory.Count > SavedConversationTurn.MaxTurns)
        {
            _conversationHistory.RemoveAt(0);
        }
    }

    internal static string ShortConversationText(string text, int limit)
    {
        string value = text.Trim();
        if (value.Length <= limit)
        {
            return value;
        }

        int end = limit - 1;
        if (char.IsHighSurrogate(value[end - 1]))
        {
            end--;
        }
        return value[..end] + "…";
    }

    internal bool CanOffer(ActionEntry entry)
    {
        if (entry.Builtin?.Hotkey is { } key && CommandAvailable?.Invoke(key) == false)
        {
            return false;
        }
        if (InFields?.Invoke() != true && (!HeroMode || Hero is { } hero && StationaryTownOf(hero) >= 0))
        {
            return true;
        }
        return entry.Kind != ActionKind.Venture && (entry.Venue is null or "wilds")
            && !(entry.Kind == ActionKind.Interaction && World.InteractionList[entry.Index].Special
                is InteractionSpecial.PersonalSupport or InteractionSpecial.DeclinePersonalSupport or InteractionSpecial.AcceptFavorProvisions)
            && entry.Builtin?.Verb is not ("dine" or "lodge" or "sleep" or "buy_home" or "pack" or "gamble" or "browse_books"
                or "discuss_house_tie" or "request_house_aid" or "share_house_peace_meal"
                or "take_homecoming_provisions" or "accept_homecoming_good_word" or "hear_homecoming_road_warning"
                or "keep_rumour_private" or "ask_rumour_good_word" or "offer_rumour_truce" or "tell_road_directions" or "recall_road_meal" or "hear_pilgrim_account");
    }

    private ActionAdvisor? _advisor;
    private ActionSearch? _search;
    private FreeTalk? _freeTalk;

    /// <summary>The run's advisor, built on first use.</summary>
    public ActionAdvisor Advisor => _advisor ??= new ActionAdvisor(ActionCatalog.Build(World, LoadActionContent()));

    private static IWorldMind? _mind;

    /// <summary>
    /// The game's mind: rule-based unless the player has switched on a model of their own in user://mind.json
    /// ({"enabled": true, "endpoint": "http://127.0.0.1:11434/v1", "model": "..."}). Only this machine is ever asked.
    /// </summary>
    public static IWorldMind Mind => _mind ??= LocalModelMind.From(LocalMindSettings.Load(ProjectSettings.GlobalizePath("user://mind.json")));

    /// <summary>The names of the generals of the player's armies and of the places they might march to, for the mind to restate orders with.</summary>
    public (List<string> Generals, List<string> Places) OrderWords()
    {
        var generals = new List<string>();
        var places = new List<string>();
        int faction = OrderFaction;
        foreach (Army army in World.Armies)
        {
            if (army.IsAlive && army.Faction == faction && army.General >= 0)
            {
                generals.Add(PersonName(army.General));
            }
        }

        for (int r = 0; r < World.RegionCount; r++)
        {
            if (!World.RegionData(r).IsSea)
            {
                places.Add(RegionName(r));
            }
        }

        return (generals, places);
    }

    /// <summary>The run's typed search; uses the embedding model when it shipped, letters alone otherwise.</summary>
    /// <remarks>Once the sentence transformer has warmed up in the background (<see cref="WarmSense"/>), its search is used.</remarks>
    public ActionSearch Search => DeepSense is { } deep ? deep.Search : _search ??= new ActionSearch(Advisor.Catalog, LoadSense());

    /// <summary>Free talk: what the hero types to a person, matched to a topic by the sentence transformer once it is warm, by the table before.</summary>
    public FreeTalk Talk => DeepSense is { } deep ? deep.Talk : _freeTalk ??= FreeTalk.For(FreeTalk.LoadTopics(ContentPaths.Resolve()), LoadSense());

    /// <summary>The person who acts from the menu: the hero, or the ruler of the player's realm.</summary>
    public Character? Actor => HeroMode
        ? Hero
        : PlayerFaction >= 0 && PlayerFaction < World.Factions.Count ? World.CharacterById(World.Factions[PlayerFaction].Ruler) : null;

    /// <summary>The context of a menu opened on a person, a town place, or the actor alone; null when nobody can act.</summary>
    public ActionContext? ActionContextFor(int person = -1, string? venue = null)
    {
        if (Actor is not { IsAlive: true } actor)
        {
            return null;
        }

        Character? other = person >= 0 && person != actor.Id ? World.CharacterById(person) : null;
        return new ActionContext { World = World, Actor = actor, HeroMode = HeroMode, Person = other, Venue = venue };
    }

    internal readonly record struct ActionExecution(string Message, string? Hotkey = null, bool Blocked = false,
        bool AlreadyNoted = false, RetirementQuote? Retirement = null, bool CloseMenu = false);

    /// <summary>Checks the selected offer against the current campaign before submitting a command or opening a screen.</summary>
    internal ActionExecution RunAction(ActionOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        ActionEntry entry = option.Entry;
        string name = entry.Names.Local();
        if (ActionContextFor(option.Person, option.Venue) is not { } context
            || (option.Actor >= 0 && option.Actor != context.Actor.Id))
        {
            return new(LifeText.Obstacle("state"), Blocked: true);
        }

        if (!CanOffer(entry) || !ActionAdvisor.Offered(context, entry))
        {
            return new(LifeText.Obstacle(option.Person >= 0 && context.Person is null ? "target" : "state"), Blocked: true);
        }

        // Keep the terms of an offer the player actually saw. A newer quote is another choice.
        if (entry.Builtin?.Verb == "sell_local_craft" && option.Open)
        {
            return RunLocalCraftSale(option.CraftSale);
        }
        if (entry.Builtin?.Verb == "share_road_food" && option.Open)
        {
            return RunRoadFoodGift(option.RoadFood);
        }
        if (entry.Builtin?.Verb == "retire_with_relief" && option.Open
            && (option.ReliefHandoff is not { } handoff || World.ReliefHandoffOf(context.Actor) != handoff))
        {
            return new(Loc.T("지금은 구호 임무를 넘길 수 없다."), Blocked: true);
        }

        if (entry.Builtin?.Verb == "show_market_home_road" && option.Open)
        {
            return RunMarketHomeRoad(option.HomeRoad);
        }

        if (entry.Builtin?.Verb == "share_house_peace_meal")
        {
            if (option.PeaceMeal is not { } meal || context.Person is not { } guest
                || World.QuoteHousePeaceMeal(context.Actor, guest) != meal)
                return new(LifeText.Obstacle("state"), Blocked: true);

            _simulation.Submit(new ShareHousePeaceMealCommand
            {
                Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Meal = meal,
            });
            if (!Time.Running)
                StepOnce(wait: false);
            return new(name, AlreadyNoted: true, CloseMenu: true);
        }

        if (entry.Builtin?.Verb == "recall_road_meal")
            return option.FoodReunion is { } meeting && meeting.Recipient == option.Person && TryTellRoadFoodReunion(meeting)
                ? new(name, AlreadyNoted: true, CloseMenu: true)
                : new(LifeText.Obstacle("state"), Blocked: true);

        if (entry.Builtin?.Verb == "tell_road_directions")
            return option.RoadDirections is { } reunion && reunion.Guide == option.Person && TryTellRoadDirectionsReunion(reunion)
                ? new(name, AlreadyNoted: true, CloseMenu: true)
                : new(LifeText.Obstacle("state"), Blocked: true);

        if (entry.Builtin?.Verb == "hear_pilgrim_account")
            return option.PilgrimAccount is { } account && account.Witness == option.Person && TryHearPilgrimAccount(account)
                ? new(name, AlreadyNoted: true, CloseMenu: true)
                : new(LifeText.Obstacle("state"), Blocked: true);

        if (option.RumourAftermath is { } aftermath)
            return RunRumourAftermath(context.Actor, aftermath);

        if (option.Welcome is { } welcome)
        {
            return RunMarketWelcome(welcome);
        }

        string? obstacle = ActionAdvisor.Obstacle(context, entry) ?? option.Obstacle;
        if (obstacle is not null)
        {
            return new(LifeText.Obstacle(obstacle), Blocked: true);
        }

        if (entry.Builtin?.Verb is "retire" or "retire_with_relief")
        {
            return World.QuoteRetirement(context.Actor, entry.Builtin.Verb == "retire_with_relief") is { } quote
                ? new(name, Retirement: quote) : new(Loc.T("지금은 할 수 없다"), Blocked: true);
        }

        if (entry.Builtin is { Hotkey: { } key })
        {
            return new(name, key);
        }

        if (entry.Builtin?.Verb == "discuss_house_tie")
        {
            _simulation.Submit(new DiscussHouseTieCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Other = option.Person });
            if (!Time.Running)
                StepOnce(wait: false);
            return new(name, AlreadyNoted: true, CloseMenu: true);
        }

        if (entry.Builtin?.Verb == "request_house_aid")
            return RunHouseAidRequest(context.Actor, option.Person);

        if (entry.Kind == ActionKind.Interaction && World.InteractionList[entry.Index] is { } personalSupport
            && personalSupport.Special is InteractionSpecial.PersonalSupport or InteractionSpecial.DeclinePersonalSupport or InteractionSpecial.AcceptFavorProvisions)
            return RunPersonalSupport(context.Actor.Id, option.Person, entry.Index, personalSupport);

        int silver = context.Actor.Silver;
        switch (entry.Kind)
        {
            case ActionKind.Activity:
                DoActivity(World.ActivityList[entry.Index].Id);
                break;
            case ActionKind.Interaction:
                Interact(option.Person, World.InteractionList[entry.Index].Id);
                break;
            case ActionKind.Venture:
                FoundVenture(World.VentureList[entry.Index].Id);
                break;
            default:
                switch (entry.Builtin!.Verb)
                {
                    case "dine":
                        Dine();
                        break;
                    case "lodge":
                        Lodge(1);
                        break;
                    case "pack":
                        Pack(CampaignWorld.MaxRations);
                        break;
                    case "buy_home":
                        BuyHome();
                        break;
                    case "sleep":
                        Sleep(8);
                        break;
                    case "gamble":
                        Gamble(ActionAdvisor.GameOf(entry.Builtin), Math.Max(1, Math.Min(ActionAdvisor.MenuStake, silver)), 1, false);
                        break;
                    case "hire_companion":
                        HireCompanion(option.Person);
                        break;
                    case "swear_kinship":
                        SwearKinship(option.Person);
                        break;
                    case "name_successor":
                        NameSuccessor(option.Person);
                        break;
                    case "drill":
                        Drill();
                        break;
                    case "take_disciple":
                        TakeDisciple(option.Person);
                        break;
                    case "teach":
                        Teach();
                        break;
                    case "propose":
                        ProposeAsHero(option.Person, 0);
                        break;
                    case "search_region":
                        SearchRegion();
                        break;
                    case "hire_guide":
                        HireGuide();
                        break;
                    case "browse_books":
                        BrowseBooks(ContentId.Parse(entry.Builtin.Arg!));
                        break;
                    case "travel":
                        return new(Loc.T("지도에서 갈 고을을 오른쪽 클릭하세요"));
                    default:
                        return new(name);
                }

                break;
        }

        if (Time.Running || !StepOnce(wait: false))
        {
            string queued = Loc.F("{0} 요청을 보냈다.", name);
            Note(queued);
            return new(queued, AlreadyNoted: true);
        }

        Note(Loc.F("행동: {0}", name));
        return new(Loc.F("{0} 한다.", name), AlreadyNoted: true);
    }

    private ActionExecution RunPersonalSupport(int actor, int requester, int index, InteractionDef def)
    {
        int tick = World.Tick;
        Interact(requester, def.Id);
        if (Time.Running || !StepOnce(wait: false))
            return new(def.Text is { } text
                ? text.Local().Replace("{other}", World.CharacterById(requester)?.Shown() ?? Loc.T("상대"), StringComparison.Ordinal)
                : def.Names.Local());

        IReadOnlyList<LifeNote> notes = World.LifeNotes;
        for (int i = notes.Count - 1; i >= 0 && notes[i].Tick >= tick; i--)
        {
            LifeNote note = notes[i];
            if (note is { Kind: LifeNoteKind.Interaction, Success: true } && note.Person == actor
                && note.Other == requester && note.Def == index)
            {
                string reply = LifeText.Reply(this, def, note);
                return new(reply.Length > 0 ? $"“{reply}”" : def.Names.Local(), AlreadyNoted: true);
            }
        }

        return new(Loc.T("지금은 할 수 없다"), Blocked: true);
    }

    private ActionExecution RunHouseAidRequest(Character asker, int donor)
    {
        int first = _fresh.Count;
        _simulation.Submit(new RequestHouseAidCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Donor = donor });
        if (Time.Running || !StepOnce(wait: false))
            return new(Loc.T("도움을 청했다. 답은 연대기에서 확인할 수 있다."));

        CampaignEvent? reply = _fresh.Skip(first).FirstOrDefault(e => e.CharacterA == donor && e.CharacterB == asker.Id
            && e.HouseEcho is { Kind: HouseEcho.Aid or HouseEcho.AidRefused or HouseEcho.AidDeferred });
        string? words = reply?.HouseEcho switch
        {
            { Kind: HouseEcho.Aid } aid => Loc.F("“은 {0}푼을 마련했습니다. 우선 급한 데 쓰세요.”", aid.Silver),
            { Kind: HouseEcho.AidDeferred } => Loc.T("“약속은 기억합니다. 하지만 지금 내어 드릴 은이 없습니다.”"),
            { Kind: HouseEcho.AidRefused } => Loc.T("“그 약속을 잊지는 않았습니다. 그래도 지금은 제 식구들부터 챙기겠습니다.”"),
            _ => null,
        };
        if (words is null)
            return new(Loc.T("지금은 도움을 청할 수 없다."), Blocked: true);

        RememberConversation(asker.Id, donor, PersonName(donor), Loc.T("가문 서약을 들어 도움을 청했다."), words);
        return new(words, AlreadyNoted: true);
    }

    private static ActionContent LoadActionContent() =>
        _actionContent ??= ActionContent.LoadDirectory(ContentPaths.Resolve());

    private static SenseModel? LoadSense()
    {
        if (_senseTried)
        {
            return _sense;
        }

        _senseTried = true;
        try
        {
            if (Godot.FileAccess.FileExists(SensePath))
            {
                _sense = SenseModel.Load(Godot.FileAccess.GetFileAsBytes(SensePath));
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            GD.PushWarning($"sense model not loaded, keyword search only: {e.Message}");
            _sense = null;
        }

        return _sense;
    }
}
