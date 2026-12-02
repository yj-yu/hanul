using Hanul.Sim.Campaign;
using Hanul.Sim.Core;

namespace Hanul.Shared.Orders;

/// <summary>What a spoken order asks of an army.</summary>
public enum OrderVerb
{
    /// <summary>March on (or to) a region: to attack it, take it or stand in it.</summary>
    March,

    /// <summary>Stop where it is.</summary>
    Halt,

    /// <summary>Strip the land it stands in.</summary>
    Raid,

    /// <summary>Hand it to the court's AI to command (위임).</summary>
    Delegate,

    /// <summary>Take it back from the AI.</summary>
    Recall,
}

/// <summary>
/// One order for one army, the typed form every way of commanding comes down to: the map's buttons, a sentence the
/// player types, and later a language model's answer. It becomes ordinary commands through <see cref="OrderParser.Commands"/>.
/// </summary>
public sealed record Order(OrderVerb Verb, int ArmyId, int Region = -1);

/// <summary>
/// Reads orders from a plain sentence ("한빛군은 서라벌로 진군해", "all armies, halt", "나머지는 알아서 해") with words and
/// names only, so it is instant and works offline; a model may later produce the same <see cref="Order"/> records.
/// </summary>
public static class OrderParser
{
    private static readonly (OrderVerb Verb, string[] Words)[] Verbs =
    {
        (OrderVerb.Recall, new[] { "직접 지휘", "직접 맡", "돌려받", "거둬", "내가 지휘", "내가 맡", "take back", "take command", "i'll command", "i will command", "recall" }),
        (OrderVerb.Delegate, new[] { "위임", "맡겨", "맡긴", "알아서", "재량", "delegate", "on your own", "your discretion", "as you see fit", "handle it" }),
        (OrderVerb.Halt, new[] { "멈춰", "멈추", "정지", "멈춤", "제자리", "서라", "기다려", "halt", "stop", "hold position", "wait" }),
        (OrderVerb.Raid, new[] { "약탈", "노략", "털어", "불태", "raid", "pillage", "plunder", "loot" }),
        (OrderVerb.March, new[] { "진군", "공격", "쳐라", "쳐들어", "치러", "점령", "가라", "가서", "이동", "지켜", "향해", "향하", "march", "attack", "take", "capture", "move", "go to", "defend", "advance" }),
    };

    private static readonly string[] Everyone = { "모두", "전군", "모든 군", "다들", "all armies", "everyone", "every army", "all of you", "all troops" };

    // This parser cannot resolve the scope of negation or mixed clauses. Fail closed rather than turn
    // a prohibition into the very order the player wanted to prevent.
    private static readonly string[] Negation =
    {
        "not", "never", "don't", "don’t", "dont", "cannot", "can't", "can’t", "cant",
        "지 마", "지마", "지 말", "지말", "지 않", "지않", "마라", "말고", "하면 안",
    };

    /// <summary>
    /// The orders in a sentence for the armies a court may command. Names are matched longest first, in any of the
    /// spellings the caller gives (Korean and English). Returns an empty list when the sentence is not an order.
    /// </summary>
    public static List<Order> Parse(CampaignWorld world, int faction, string text, Func<int, IEnumerable<string>> regionNames, Func<int, IEnumerable<string>> personNames) =>
        Parse(world, faction, text, regionNames, personNames, out _);

    /// <summary>Reports when the sentence blocks an order. Restatements must name both an addressee and a verb.</summary>
    public static List<Order> Parse(CampaignWorld world, int faction, string text, Func<int, IEnumerable<string>> regionNames,
        Func<int, IEnumerable<string>> personNames, out bool prohibited, bool requireAddress = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        var orders = new List<Order>();
        prohibited = false;
        if (string.IsNullOrWhiteSpace(text) || faction < 0)
        {
            return orders;
        }

        string said = text.Trim().ToLowerInvariant();
        (int region, string regionWord) = FindRegion(world, said, regionNames);
        List<Army> mine = world.Armies.Where(a => a.IsAlive && a.Faction == faction && !a.Militia && !a.Free && a.General >= 0 && !world.IsHero(a.General)).ToList();
        var named = new List<Army>();
        string bare = regionWord.Length > 0 ? RemoveMatchedName(said, regionWord) : said;
        foreach (Army army in mine)
        {
            foreach (string name in personNames(army.General))
            {
                string lower = name.ToLowerInvariant();
                if (lower.Length >= 2 && ContainsOrderWord(said, lower))
                {
                    named.Add(army);
                    bare = RemoveMatchedName(bare, lower);
                    break;
                }
            }
        }

        prohibited = Negation.Any(w => ContainsOrderWord(bare, w));
        bool everyone = Everyone.Any(word => ContainsOrderWord(bare, word));
        if (prohibited || (requireAddress && named.Count == 0 && !everyone))
        {
            return orders;
        }

        // Verbs are read with the names taken out, so a place called 서라벌 is not an order to halt.
        OrderVerb? verb = null;
        foreach ((OrderVerb v, string[] words) in Verbs)
        {
            if (words.Any(w => ContainsOrderWord(bare, w)))
            {
                if (verb.HasValue)
                {
                    return orders;
                }

                verb = v;
                if (!requireAddress)
                {
                    break;
                }
            }
        }

        if (verb is null && region >= 0 && !requireAddress)
        {
            verb = OrderVerb.March;
        }

        if (verb is null || (verb == OrderVerb.March && region < 0))
        {
            return orders;
        }

        List<Army> chosen;
        if (named.Count > 0)
        {
            chosen = named;
        }
        else if (everyone || verb is OrderVerb.Delegate or OrderVerb.Recall)
        {
            chosen = mine;
        }
        else if (verb == OrderVerb.March && region >= 0)
        {
            // Nobody named: the strongest army that is free to go.
            Army? best = mine.Where(a => a.State != ArmyState.InBattle).OrderByDescending(a => a.Strength).ThenBy(a => a.Id).FirstOrDefault();
            chosen = best is null ? new List<Army>() : new List<Army> { best };
        }
        else
        {
            chosen = mine.Where(a => a.State != ArmyState.InBattle).ToList();
        }

        foreach (Army army in chosen.OrderBy(a => a.Id))
        {
            orders.Add(new Order(verb.Value, army.Id, verb == OrderVerb.March ? region : -1));
        }

        return orders;
    }

    // English command words must stand alone: "afraid" is not "raid", and "small armies" is not
    // "all armies". Korean stems deliberately remain substring matches to allow inflected endings.
    private static bool ContainsOrderWord(string text, string word) => FindOrderWord(text, word, 0) >= 0;

    private static int FindOrderWord(string text, string word, int start)
    {
        if (word[0] is not (>= 'a' and <= 'z'))
        {
            return text.IndexOf(word, start, StringComparison.Ordinal);
        }

        while (start < text.Length)
        {
            int at = text.IndexOf(word, start, StringComparison.Ordinal);
            if (at < 0)
            {
                return -1;
            }

            int end = at + word.Length;
            if ((at == 0 || !IsWordCharacter(text[at - 1])) &&
                (end == text.Length || !IsWordCharacter(text[end])))
            {
                return at;
            }

            start = at + 1;
        }

        return -1;
    }

    // Strip only actual name occurrences, not fragments of unrelated words.
    private static string RemoveMatchedName(string text, string name)
    {
        int at = 0;
        while ((at = FindOrderWord(text, name, at)) >= 0)
        {
            text = text.Remove(at, name.Length).Insert(at, " ");
            at++;
        }

        return text;
    }

    private static bool IsWordCharacter(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static (int Region, string Word) FindRegion(CampaignWorld world, string said, Func<int, IEnumerable<string>> regionNames)
    {
        int best = -1;
        string word = string.Empty;
        for (int r = 0; r < world.RegionCount; r++)
        {
            foreach (string name in regionNames(r))
            {
                string lower = name.ToLowerInvariant();
                if (lower.Length > Math.Max(1, word.Length) && ContainsOrderWord(said, lower))
                {
                    best = r;
                    word = lower;
                }
            }
        }

        return (best, word);
    }

    /// <summary>The commands an order comes to, numbered from <paramref name="sequence"/> on.</summary>
    public static List<SimCommand> Commands(CampaignWorld world, Order order, int playerId, ref int sequence)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(order);
        var commands = new List<SimCommand>();
        switch (order.Verb)
        {
            case OrderVerb.March when order.Region >= 0:
                commands.Add(new ArmyMoveCommand { Tick = world.Tick, PlayerId = playerId, Sequence = sequence++, ArmyId = order.ArmyId, Target = world.RegionData(order.Region).Id });
                break;
            case OrderVerb.Halt:
                commands.Add(new ArmyHaltCommand { Tick = world.Tick, PlayerId = playerId, Sequence = sequence++, ArmyId = order.ArmyId });
                break;
            case OrderVerb.Raid:
                commands.Add(new ArmyRaidCommand { Tick = world.Tick, PlayerId = playerId, Sequence = sequence++, ArmyId = order.ArmyId });
                break;
            case OrderVerb.Delegate:
            case OrderVerb.Recall:
                commands.Add(new DelegateArmyCommand { Tick = world.Tick, PlayerId = playerId, Sequence = sequence++, ArmyId = order.ArmyId, Delegated = order.Verb == OrderVerb.Delegate });
                break;
        }

        return commands;
    }
}
