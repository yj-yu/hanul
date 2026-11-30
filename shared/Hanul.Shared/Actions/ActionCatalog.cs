using System.Text;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Shared.Actions;

/// <summary>Where an entry of the catalog comes from, and so how the client runs it.</summary>
public enum ActionKind
{
    /// <summary>An activity of the town life (<see cref="ActivityDef"/>).</summary>
    Activity,

    /// <summary>A dealing with another person (<see cref="InteractionDef"/>).</summary>
    Interaction,

    /// <summary>Founding a venture (<see cref="VentureDef"/>).</summary>
    Venture,

    /// <summary>A built-in action (<see cref="BuiltinActionDef"/>).</summary>
    Builtin,
}

/// <summary>
/// One thing the player can do, whatever list it used to live in: an activity, a dealing, a venture or a built-in verb.
/// Every menu, recommendation and typed search draws from the same <see cref="ActionCatalog"/> of these.
/// </summary>
public sealed class ActionEntry
{
    internal ActionEntry(string key, ActionKind kind, int index, ActionCategory category, LocalizedText names)
    {
        Key = key;
        Kind = kind;
        Index = index;
        Category = category;
        Names = names;
    }

    /// <summary>The content id ("core:activity/drink", "core:action/dine").</summary>
    public string Key { get; }

    public ActionKind Kind { get; }

    /// <summary>Position in the world's list of its kind (activities, interactions, ventures) or in the built-ins.</summary>
    public int Index { get; }

    public ActionCategory Category { get; }

    public LocalizedText Names { get; }

    public LocalizedText? Text { get; init; }

    public ActionTarget Target { get; init; }

    public ActionMode Mode { get; init; } = ActionMode.Hero;

    /// <summary>The town place it is done at (tavern, market …), or null.</summary>
    public string? Venue { get; init; }

    /// <summary>Hours it takes, when known.</summary>
    public int Hours { get; init; }

    /// <summary>Silver it costs up front, when known.</summary>
    public int Cost { get; init; }

    /// <summary>The built-in definition, for <see cref="ActionKind.Builtin"/>.</summary>
    public BuiltinActionDef? Builtin { get; init; }

    /// <summary>Indices into <see cref="ActionCatalog.Intents"/> of the intents it serves.</summary>
    public IReadOnlyList<int> Intents { get; internal set; } = Array.Empty<int>();

    /// <summary>Its words for the typed search, in one language: name, then name with description.</summary>
    public IEnumerable<string> SearchText(bool english)
    {
        string name = english ? Names.En : Names.Ko;
        yield return name;
        if (Text is { } text)
        {
            string body = (english ? text.En : text.Ko).Replace("{other}", english ? "them" : "상대", StringComparison.Ordinal);
            yield return name + ". " + body;
        }
    }
}

/// <summary>
/// The one registry of everything the player can do: built from the world's content (activities, interactions, ventures)
/// and the built-in actions, sorted into the big <see cref="ActionCategory"/> groups and tied to the intents that each
/// serves. Static for a world; <see cref="ActionAdvisor"/> asks which entries are open right now.
/// </summary>
public sealed class ActionCatalog
{
    private readonly List<ActionEntry> _entries = new();

    private ActionCatalog(ActionContent content)
    {
        Intents = content.Intents;
    }

    public IReadOnlyList<ActionEntry> Entries => _entries;

    public IReadOnlyList<IntentDef> Intents { get; }

    /// <summary>The entry of a content id, or null.</summary>
    public ActionEntry? Find(string key) => _entries.FirstOrDefault(e => e.Key == key);

    /// <summary>Builds the catalog of a world from its content and the packs' intents and built-in actions.</summary>
    public static ActionCatalog Build(CampaignWorld world, ActionContent content)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);
        var catalog = new ActionCatalog(content);
        var facts = new List<HashSet<string>>();

        for (int i = 0; i < world.ActivityList.Count; i++)
        {
            ActivityDef def = world.ActivityList[i];
            catalog._entries.Add(new ActionEntry(def.Id.ToString(), ActionKind.Activity, i, CategoryOf(def), def.Names)
            {
                Text = def.Text,
                Venue = def.Venue,
                Hours = def.Hours,
                Cost = def.Cost,
            });
            var f = Facts("activity", def.Id.ToString(), def.Success, def.Venue, null);
            AddSkill(f, def.Check?.Skill);
            AddSkill(f, def.Requires.Skill);
            if (def.Crime)
            {
                f.Add("effect:heat+");
            }

            facts.Add(f);
        }

        for (int i = 0; i < world.InteractionList.Count; i++)
        {
            InteractionDef def = world.InteractionList[i];
            catalog._entries.Add(new ActionEntry(def.Id.ToString(), ActionKind.Interaction, i, ActionCategory.Talk, def.Names)
            {
                Text = def.Text,
                Target = ActionTarget.Person,
                Cost = def.Cost,
            });
            var f = Facts("interaction", def.Id.ToString(), def.Success, null, def.Special == InteractionSpecial.None ? null : Snake(def.Special.ToString()));
            AddSkill(f, def.Skill);
            if (def.Crime)
            {
                f.Add("effect:heat+");
            }

            facts.Add(f);
        }

        for (int i = 0; i < world.VentureList.Count; i++)
        {
            VentureDef def = world.VentureList[i];
            catalog._entries.Add(new ActionEntry(def.Id.ToString(), ActionKind.Venture, i, ActionCategory.Work, def.Names)
            {
                Text = def.Text,
                Cost = def.Cost,
            });
            facts.Add(Facts("venture", def.Id.ToString(), Array.Empty<LifeEffect>(), null, null));
        }

        for (int i = 0; i < content.Actions.Count; i++)
        {
            BuiltinActionDef def = content.Actions[i];
            catalog._entries.Add(new ActionEntry(def.Id, ActionKind.Builtin, i, def.Category, def.Names)
            {
                Text = def.Text,
                Target = def.Target,
                Mode = def.Mode,
                Builtin = def,
            });
            var f = Facts(def.Verb == "gamble" ? "gamble" : "builtin", def.Id, Array.Empty<LifeEffect>(), null, null);
            f.Add("action:" + def.Id);
            facts.Add(f);
        }

        for (int e = 0; e < catalog._entries.Count; e++)
        {
            var served = new List<int>();
            for (int n = 0; n < content.Intents.Count; n++)
            {
                if (Serves(content.Intents[n].Links, facts[e]))
                {
                    served.Add(n);
                }
            }

            catalog._entries[e].Intents = served;
        }

        return catalog;
    }

    /// <summary>The big group of an activity: the wilds are travel, paid work is work, everything else is life.</summary>
    public static ActionCategory CategoryOf(ActivityDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        if (def.Venue == "wilds")
        {
            return ActionCategory.Travel;
        }

        int silver = def.Success.Where(e => e.Kind == LifeEffectKind.Silver).Sum(e => e.Amount);
        int ease = -def.Success.Where(e => e.Kind == LifeEffectKind.Stress).Sum(e => e.Amount);
        if (def.Crime || (silver > 0 && silver >= ease))
        {
            return ActionCategory.Work;
        }

        return def.Venue == "office" ? ActionCategory.Rule : ActionCategory.Life;
    }

    /// <summary>"RelationRuler" to "relation_ruler", as content writes effect kinds.</summary>
    public static string Snake(string name)
    {
        var builder = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c) && i > 0)
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    private static readonly HashSet<LifeEffectKind> Gains = new()
    {
        LifeEffectKind.Item, LifeEffectKind.Rumor, LifeEffectKind.Encounter, LifeEffectKind.Companion, LifeEffectKind.Cache,
    };

    private static HashSet<string> Facts(string kind, string id, IReadOnlyList<LifeEffect> success, string? venue, string? special)
    {
        var facts = new HashSet<string>(StringComparer.Ordinal) { "kind:" + kind, "id:" + id };
        foreach (LifeEffect effect in success)
        {
            string sign = Gains.Contains(effect.Kind) || effect.Amount >= 0 ? "+" : "-";
            facts.Add("effect:" + Snake(effect.Kind.ToString()) + sign);
            AddSkill(facts, effect.Skill);
        }

        if (venue is not null)
        {
            facts.Add("venue:" + venue);
        }

        if (special is not null)
        {
            facts.Add("special:" + special);
        }

        return facts;
    }

    private static void AddSkill(HashSet<string> facts, ContentId? skill)
    {
        if (skill is { } s)
        {
            facts.Add("skill:" + s);
        }
    }

    private static bool Serves(IntentLinks links, HashSet<string> facts) =>
        links.Effects.Any(x => facts.Contains("effect:" + x))
        || links.Venues.Any(x => facts.Contains("venue:" + x))
        || links.Skills.Any(x => facts.Contains("skill:" + x))
        || links.Specials.Any(x => facts.Contains("special:" + x))
        || links.Kinds.Any(x => facts.Contains("kind:" + x))
        || links.Activities.Any(x => facts.Contains("id:" + x))
        || links.Interactions.Any(x => facts.Contains("id:" + x))
        || links.Actions.Any(x => facts.Contains("id:" + x));
}
