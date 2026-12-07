namespace Hanul.Sim.Battle.Ai;

public enum BattleAdviceKind : byte { Advance, Withdraw, Rally }

/// <summary>Reason for a queued squad command, with the morale read by the advisor at that moment.</summary>
public readonly record struct BattleAdvice(BattleAdviceKind Kind, int Squad, int Tick, int Morale, int Threshold);
