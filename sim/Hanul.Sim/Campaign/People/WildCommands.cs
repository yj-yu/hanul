using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>The hero on the road stops (<see cref="Halt"/> true) to look about, hunt or gather, or walks on again; the journey waits while they stand.</summary>
public sealed record HaltOnWayCommand : SimCommand
{
    public bool Halt { get; init; } = true;
}

/// <summary>Time walked to this halt on the current leg, excluding stops and work.</summary>
public readonly record struct RoadReturn(int Way, int Departure, int Home, int ReturnTicks);

/// <summary>Leave this halt on foot for the place the hero set out from.</summary>
public sealed record ReturnOnRoadCommand : SimCommand
{
    public required RoadReturn Return { get; init; }
}

/// <summary>Turn onto the high stones at the fork of this particular shore crossing.</summary>
public sealed record TakeTideStonesCommand : SimCommand
{
    public required int From { get; init; }
    public required int Region { get; init; }
    public required int Departure { get; init; }
}

public enum RoadCampChoice { RestNow, RidePastBedtime, RestoreBedtime }

/// <summary>A decision on the current departure, made while still on the road and awake.</summary>
public sealed record ChooseRoadCampCommand : SimCommand
{
    public required int Way { get; init; }
    public required int Departure { get; init; }
    public required RoadCampChoice Choice { get; init; }
    public int Bedtime { get; init; } = -1;
}

/// <summary>
/// The hero hunts a beast of the way they are on (or of a way that starts where they stand). With <see cref="Spare"/>
/// they try to approach a spirit beast and let it go instead of bringing it down.
/// </summary>
public sealed record HuntWildCommand : SimCommand
{
    public required int Way { get; init; }

    /// <summary>Index of the beast in the way kind's creatures.</summary>
    public required int Beast { get; init; }

    public bool Spare { get; init; }
}

/// <summary>The hero gathers on the way (herbs, wood, salt, shellfish ...); <see cref="Gather"/> -1 picks over a battle's leavings.</summary>
public sealed record GatherWildCommand : SimCommand
{
    public required int Way { get; init; }

    /// <summary>Index in the way kind's gathers, or -1 for the remains of a battle.</summary>
    public required int Gather { get; init; }
}

/// <summary>The hero sells the catch of their satchel at the market of the town they stand in; the market's stock grows by it.</summary>
public sealed record SellCatchCommand : SimCommand;

/// <summary>The hero deals with someone walking the same way: buys a unit of their goods, sells them the catch, asks the news, walks with a caravan as its escort, or gives alms.</summary>
public sealed record MeetPasserCommand : SimCommand
{
    public required int Passer { get; init; }

    public required PasserAct Act { get; init; }
}

/// <summary>The hero greets a named rider while the quoted journey is still passing their own.</summary>
public sealed record GreetRoadRiderCommand : SimCommand
{
    public required RoadGreeting Greeting { get; init; }
}

/// <summary>The hero gives one unit of food to the traveller on the quoted leg.</summary>
public sealed record GiveRoadFoodCommand : SimCommand
{
    public required RoadFoodGift Gift { get; init; }
}

/// <summary>The hero chooses the named traveller’s repayment on the quoted leg.</summary>
public sealed record AcceptRoadFoodRepaymentCommand : SimCommand
{
    public required RoadFoodRepayment Offer { get; init; }
    public RoadFoodReply Reply { get; init; }
}

/// <summary>Start the conversation with the traveller who described a route you have since visited.</summary>
public sealed record TellRoadDirectionsReunionCommand : SimCommand
{
    public required RoadDirectionsReunion Reunion { get; init; }
}

/// <summary>Give a guide a firsthand account while both travellers are still within speaking distance.</summary>
public sealed record TellRoadGuideOnTheWayCommand : SimCommand
{
    public required RoadGuideReunion Reunion { get; init; }
    public bool AskAboutWell { get; init; }
}

/// <summary>Talk with the named traveller about a meal given on the road.</summary>
public sealed record TellRoadFoodReunionCommand : SimCommand
{
    public required RoadFoodReunion Reunion { get; init; }
}

/// <summary>Rest at a previously recorded roadside stop while currently at its location.</summary>
public sealed record RestAtRoadStopCommand : SimCommand
{
    public required RoadRestStop Stop { get; init; }
}

public sealed record RenewTeaWelcomeCommand : SimCommand
{
    public required RoadRestStop Stop { get; init; }
}

public readonly record struct ReportedRoadRetreat(int Way, int Departure, int ReportDay, int ReturnTicks);

/// <summary>Return along this exact journey leg while the warning on it is still current.</summary>
public sealed record TurnBackOnRoadReportCommand : SimCommand
{
    public required int Way { get; init; }
    public required int Departure { get; init; }
    public required int ReportDay { get; init; }
}

/// <summary>The hero answers the bandits of a way: pays their toll, fights them (also from either end of the way, to break the camp), or tries to slip by.</summary>
public sealed record FaceBanditsCommand : SimCommand
{
    public required int Way { get; init; }

    public required BanditAnswer Answer { get; init; }
}

/// <summary>A court (<see cref="SimCommand.PlayerId"/> is the faction) sets the toll of its gate on a highway or road it holds an end of; 0 lifts the gate.</summary>
public sealed record SetTollCommand : SimCommand
{
    public required int Way { get; init; }

    /// <summary>0 .. 3.</summary>
    public required int Rate { get; init; }
}

/// <summary>A court (<see cref="SimCommand.PlayerId"/> is the faction) puts up silver from its treasury for whoever breaks the bandit camp on a way it holds an end of.</summary>
public sealed record PostRewardCommand : SimCommand
{
    public required int Way { get; init; }

    public required int Silver { get; init; }
}
