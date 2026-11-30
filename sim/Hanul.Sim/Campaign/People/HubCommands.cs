using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>Do one part of a day's plan at once, from the door it belongs to (the office for 출사, the street for 교유, the inn for rest).</summary>
public sealed record ActNowCommand : SimCommand
{
    public required AgendaSlot Slot { get; init; }
}

/// <summary>출전: a played hero takes command of one of their court's armies standing where they are, from the barracks.</summary>
public sealed record TakeFieldCommand : SimCommand
{
    public required int ArmyId { get; init; }
}

/// <summary>A played hero hands back the army they lead and stays in the town it stands in.</summary>
public sealed record StandDownCommand : SimCommand;
