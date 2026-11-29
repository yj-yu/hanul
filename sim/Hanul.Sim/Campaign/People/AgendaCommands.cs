using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>What a played hero spends one part of the day on, month after month, until told otherwise.</summary>
public enum AgendaKind : byte
{
    /// <summary>Nothing planned: the hero is free for whatever the player does by hand.</summary>
    None,

    /// <summary>A town-life activity from content, done where the hero stands.</summary>
    Activity,

    /// <summary>출사: attend the court one is sworn to in its own land for merit and a stipend.</summary>
    Serve,

    /// <summary>교유: call on somebody standing in the same town and grow the acquaintance.</summary>
    Visit,

    /// <summary>휴양: rest, to shed weariness and fret.</summary>
    Rest,
}

/// <summary>One part of the day in a hero's monthly plan: a kind, and for an activity which one.</summary>
public readonly record struct AgendaSlot(AgendaKind Kind, ContentId? Activity = null)
{
    public static AgendaSlot Free => new(AgendaKind.None);
}

/// <summary>
/// A played hero sets the plan of their days (player id the hero's): what they do in the morning, the afternoon and the
/// evening of every day until it is changed. Missing slots are free; more than <see cref="CampaignWorld.AgendaSlots"/> are ignored.
/// </summary>
public sealed record SetAgendaCommand : SimCommand
{
    public required IReadOnlyList<AgendaSlot> Slots { get; init; }
}
