using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>How two factions stand to each other: at war they fight on sight, at peace they pass, allies answer an attack on the other.</summary>
public enum Stance : byte
{
    War,
    Peace,
    Alliance,
}

/// <summary>What one court does to or asks of another.</summary>
public enum DiplomaticAction : byte
{
    /// <summary>Open war at once; blocked by a truce. Allies of the attacked join against the attacker.</summary>
    DeclareWar,

    /// <summary>Ask for peace, with silver to sweeten it; peace brings a year of truce.</summary>
    OfferPeace,

    /// <summary>Ask for a defensive pact.</summary>
    ProposeAlliance,

    /// <summary>Walk away from a pact at once; the other court remembers.</summary>
    BreakAlliance,

    /// <summary>Send silver for goodwill, taken at once.</summary>
    SendGift,

    /// <summary>Offer a prisoner back to their court for silver.</summary>
    Ransom,

    /// <summary>The side ahead in a war asks silver for peace (see <see cref="CampaignWorld.TributeAsked"/>).</summary>
    DemandTribute,

    /// <summary>The side ahead in a war asks for the region it went to war for, and peace with it.</summary>
    DemandCession,
}

/// <summary>
/// An offer one court made another, waiting for an answer until it expires. Peace, alliance and ransom are offers; a
/// declaration of war, a broken pact and a gift take effect at once and never appear here.
/// </summary>
public sealed class DiplomaticOffer
{
    public DiplomaticOffer(int id, int from, int to, DiplomaticAction action, int silver, int character, int madeDay, int expiresDay)
    {
        Id = id;
        From = from;
        To = to;
        Action = action;
        Silver = silver;
        Character = character;
        MadeDay = madeDay;
        ExpiresDay = expiresDay;
    }

    public int Id { get; }

    public int From { get; }

    public int To { get; }

    public DiplomaticAction Action { get; }

    /// <summary>Silver that changes hands on acceptance: paid by the offerer for peace, by the receiver for a ransom.</summary>
    public int Silver { get; }

    /// <summary>The prisoner a ransom is about, or -1.</summary>
    public int Character { get; }

    public int MadeDay { get; }

    /// <summary>Day the offer lapses unanswered.</summary>
    public int ExpiresDay { get; }
}

/// <summary>A court (the player's faction) acts toward another faction.</summary>
public sealed record DiplomacyCommand : SimCommand
{
    public required int Target { get; init; }

    public required DiplomaticAction Action { get; init; }

    /// <summary>Silver offered with peace or sent as a gift.</summary>
    public int Silver { get; init; }
}

/// <summary>A court answers an offer made to it.</summary>
public sealed record AnswerOfferCommand : SimCommand
{
    public required int OfferId { get; init; }

    public required bool Accept { get; init; }
}
