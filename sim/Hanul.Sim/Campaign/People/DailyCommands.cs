using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>The hero lies down where they are for some hours: in the room they paid for, at home, or rough.</summary>
public sealed record SleepCommand : SimCommand
{
    public int Hours { get; init; } = CampaignWorld.NightHours;
}

/// <summary>The hero pays an inn of the town they stand in for some nights; the room is kept until they sleep elsewhere.</summary>
public sealed record LodgeCommand : SimCommand
{
    public int Nights { get; init; } = 1;
}

/// <summary>The hero sits down to a proper meal at the tavern: hunger gone, a little of the day's weight with it.</summary>
public sealed record DineCommand : SimCommand;

/// <summary>The hero buys meals of road food for the saddlebag at the town they stand in, to eat on the way between towns.</summary>
public sealed record PackCommand : SimCommand
{
    public int Meals { get; init; } = 1;
}

/// <summary>The hero buys a house in the town they stand in: a free bed there from now on, in place of any home they had.</summary>
public sealed record BuyHomeCommand : SimCommand;

/// <summary>The hero names a kinsman or companion to take up their story when they die, ahead of the custom's choice.</summary>
public sealed record NameSuccessorCommand : SimCommand
{
    public required int CharacterId { get; init; }
}

/// <summary>The hero drills the band they captain for a day where it rests: some of its green men become veterans.</summary>
public sealed record DrillCommand : SimCommand;

/// <summary>The hero steps back while alive and hands the story to their heir, who becomes the played hero.</summary>
public sealed record RetireCommand : SimCommand
{
    public int ReliefMissionId { get; init; } = -1;
    public int SuccessorId { get; init; } = -1;
}

/// <summary>The hero takes one of their companions as a disciple (제자): taught on the road, and in line to inherit after the hero's children and spouse.</summary>
public sealed record TakeDiscipleCommand : SimCommand
{
    public required int CharacterId { get; init; }
}

/// <summary>The hero spends a day teaching the disciples who stand with them, each learning the ability the hero leads them in most.</summary>
public sealed record TeachCommand : SimCommand;
