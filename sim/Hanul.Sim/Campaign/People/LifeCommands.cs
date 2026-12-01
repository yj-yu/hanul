using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>A hero does something of the town life where they stand (player id the hero's): an activity from content.</summary>
public sealed record DoActivityCommand : SimCommand
{
    public required ContentId Activity { get; init; }

    public MarketShiftQuote? MarketShift { get; init; }
}

/// <summary>A hero answers the scene of the encounter they are in (player id the hero's), by the answer's index.</summary>
public sealed record AnswerEncounterCommand : SimCommand
{
    public required int Option { get; init; }
}

/// <summary>A hero turns to someone standing in the same place (player id the hero's) with an interaction from content.</summary>
public sealed record InteractCommand : SimCommand
{
    public required int Target { get; init; }

    public required ContentId Interaction { get; init; }
}

/// <summary>The games of chance a gambling house offers.</summary>
public enum GambleGame : byte
{
    /// <summary>홀짝: odd or even on two dice.</summary>
    OddEven,

    /// <summary>대소: low (2-6) or high (8-12) on two dice; a seven goes to the house.</summary>
    HighLow,

    /// <summary>투전: the higher card wins; the skilled draw more cards and keep the best.</summary>
    Cards,
}

/// <summary>A hero stakes silver on a game of chance where they stand (player id the hero's); cheating wins unless it is caught.</summary>
public sealed record GambleCommand : SimCommand
{
    public required GambleGame Game { get; init; }

    public required int Stake { get; init; }

    /// <summary>Odd-even: 1 odd, 0 even. High-low: 1 high, 0 low. Cards: unused.</summary>
    public int Pick { get; init; }

    public bool Cheat { get; init; }
}

/// <summary>A hero founds a venture from content in the region they stand in (player id the hero's).</summary>
public sealed record FoundVentureCommand : SimCommand
{
    public required ContentId Venture { get; init; }
}

/// <summary>A hero raises one of their ventures a level, standing in its region (player id the hero's).</summary>
public sealed record RaiseVentureCommand : SimCommand
{
    public required int VentureId { get; init; }
}

/// <summary>A hero sells one of their ventures for half of what it cost, standing in its region (player id the hero's).</summary>
public sealed record SellVentureCommand : SimCommand
{
    public required int VentureId { get; init; }
}

public sealed record WelcomeInnGuestCommand : SimCommand
{
    public required int VentureId { get; init; }
    public required int Guest { get; init; }
}

/// <summary>The hero takes up a calling at its first rank, leaving any other.</summary>
public sealed record TakeCallingCommand : SimCommand
{
    public required ContentId Calling { get; init; }
}

/// <summary>The hero sits the test for the next rank of their calling.</summary>
public sealed record CallingExamCommand : SimCommand;

/// <summary>The hero gives up their calling.</summary>
public sealed record LeaveCallingCommand : SimCommand;
