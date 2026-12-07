namespace Hanul.Sim.Campaign.Ai;

public enum StewardAdviceKind : byte { Tax, Relief, Work }

/// <summary>A steward's reason for a campaign order. Amount and threshold use the order's own units.</summary>
public readonly record struct StewardAdvice(StewardAdviceKind Kind, int Tick, int Region, int Amount, int Threshold, TaxLevel Tax = TaxLevel.Normal);
