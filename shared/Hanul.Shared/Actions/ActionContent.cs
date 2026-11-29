using System.Text.Json;
using System.Text.Json.Serialization;
using Hanul.Sim.Content;

namespace Hanul.Shared.Actions;

/// <summary>The few big groups the action menu sorts everything into.</summary>
public enum ActionCategory
{
    /// <summary>대화·관계: talk, friendship, love, duels, companions.</summary>
    Talk,

    /// <summary>일·생계: wages, trade, ventures, contracts, crafts and shady work.</summary>
    Work,

    /// <summary>전쟁·군사: service, armies, bands, oaths.</summary>
    War,

    /// <summary>내정·경영: the realm, the court, the manor.</summary>
    Rule,

    /// <summary>여행·탐험: the road, the fields, sites and charts.</summary>
    Travel,

    /// <summary>생활: food, sleep, drink, faith, study, training, games and shopping.</summary>
    Life,
}

/// <summary>Who an action is done to.</summary>
public enum ActionTarget
{
    /// <summary>The hero alone, where they stand.</summary>
    Self,

    /// <summary>One other person, chosen on the map, in town or in the people list.</summary>
    Person,
}

/// <summary>Which way of playing offers an action.</summary>
public enum ActionMode
{
    /// <summary>Both the hero's road and the ruler's map.</summary>
    Any,

    /// <summary>Only while playing one hero.</summary>
    Hero,

    /// <summary>Only while ruling a realm with armies.</summary>
    Ruler,
}

/// <summary>A condition of the hero that makes an intent more pressing (hungry, broke, stressed …).</summary>
public sealed record IntentNeed
{
    /// <summary>silver, stress, fame, heat, hunger, fatigue, companions, friends, unmarried, masterless or relation (to the person in view).</summary>
    public required string Stat { get; init; }

    public int? Below { get; init; }

    public int? Above { get; init; }

    /// <summary>Points it adds to the recommendation when it holds.</summary>
    public int Weight { get; init; } = 20;
}

/// <summary>The actions an intent is served by: content ids, built-in actions, effects ("silver+"), venues, skills, specials and kinds.</summary>
public sealed record IntentLinks
{
    public IReadOnlyList<string> Effects { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Venues { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Skills { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Specials { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Activities { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Interactions { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Actions { get; init; } = Array.Empty<string>();

    /// <summary>Whole kinds of action: "gamble", "venture".</summary>
    public IReadOnlyList<string> Kinds { get; init; } = Array.Empty<string>();
}

/// <summary>Ways of saying one intent, in each language.</summary>
public sealed record IntentExamples
{
    public IReadOnlyList<string> Ko { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> En { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Something a player may want ("돈을 벌고 싶다"): many ways of saying it for the typed search, the actions that serve it,
/// and the needs of the hero that make the menu recommend it. Data under content/&lt;pack&gt;/intents.
/// </summary>
public sealed record IntentDef
{
    public required string Id { get; init; }

    public required ActionCategory Category { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>Shown beside a recommendation it caused ("주머니가 가볍다").</summary>
    public LocalizedText? Reason { get; init; }

    public IntentExamples Examples { get; init; } = new();

    public IntentLinks Links { get; init; } = new();

    public IReadOnlyList<IntentNeed> Needs { get; init; } = Array.Empty<IntentNeed>();
}

/// <summary>
/// A verb of the game that is no other content's: eat, sleep, take a companion, open the court. A <see cref="Verb"/> runs
/// at once through the client's action runner; a <see cref="Hotkey"/> presses that key of the hotkey table. Data under
/// content/&lt;pack&gt;/actions.
/// </summary>
public sealed record BuiltinActionDef
{
    public required string Id { get; init; }

    public required ActionCategory Category { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Text { get; init; }

    public ActionTarget Target { get; init; }

    public ActionMode Mode { get; init; }

    public string? Verb { get; init; }

    /// <summary>What the verb works on, when it needs one (the game of a "gamble").</summary>
    public string? Arg { get; init; }

    public string? Hotkey { get; init; }
}

/// <summary>The intents and built-in actions of every content pack.</summary>
public sealed class ActionContent
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public ActionContent(IReadOnlyList<IntentDef> intents, IReadOnlyList<BuiltinActionDef> actions)
    {
        Intents = intents;
        Actions = actions;
    }

    public IReadOnlyList<IntentDef> Intents { get; }

    public IReadOnlyList<BuiltinActionDef> Actions { get; }

    /// <summary>Reads content/&lt;pack&gt;/intents/*.json and actions/*.json of every pack, in path order.</summary>
    public static ActionContent LoadDirectory(string contentRoot)
    {
        var intents = new List<IntentDef>();
        var actions = new List<BuiltinActionDef>();
        foreach (string pack in Directory.EnumerateDirectories(contentRoot).Order(StringComparer.Ordinal))
        {
            if (!File.Exists(Path.Combine(pack, "pack.json")))
            {
                continue;
            }

            intents.AddRange(Read<IntentDef>(Path.Combine(pack, "intents")));
            actions.AddRange(Read<BuiltinActionDef>(Path.Combine(pack, "actions")));
        }

        return new ActionContent(intents, actions);
    }

    /// <summary>Parses one intent from JSON (tests and mods).</summary>
    public static T Parse<T>(string json) => JsonSerializer.Deserialize<T>(json, Json) ?? throw new InvalidDataException("empty json");

    private static IEnumerable<T> Read<T>(string folder)
    {
        if (!Directory.Exists(folder))
        {
            yield break;
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            T? value;
            try
            {
                value = JsonSerializer.Deserialize<T>(File.ReadAllText(file), Json);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"{file}: {e.Message}", e);
            }

            if (value is not null)
            {
                yield return value;
            }
        }
    }
}
