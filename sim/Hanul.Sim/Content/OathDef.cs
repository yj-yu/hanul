namespace Hanul.Sim.Content;

/// <summary>What an oath binds its swearer to do before the days run out.</summary>
public enum OathKind : byte
{
    /// <summary>Beat the nemesis the swearer has now.</summary>
    Vengeance,

    /// <summary>Win <see cref="OathDef.Goal"/> more battles.</summary>
    Victories,

    /// <summary>Stand in a far region the oath names when it is sworn.</summary>
    Pilgrimage,

    /// <summary>Gain <see cref="OathDef.Goal"/> more renown.</summary>
    Renown,

    /// <summary>Deliver a named relief shipment and give its fee back to the town.</summary>
    ReliefDelivery,
}

/// <summary>
/// A vow a hero swears aloud (to avenge, to win, to walk to a far shrine, to make a name): while it is kept the
/// swearer is lifted by it, kept to the end it pays in name and calm, and broken it costs both.
/// </summary>
public sealed record OathDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public OathKind Kind { get; init; }

    /// <summary>Days the swearer has to keep it.</summary>
    public int Days { get; init; } = 60;

    /// <summary>Battles to win or renown to gain; unused by vengeance and pilgrimage.</summary>
    public int Goal { get; init; }

    /// <summary>Ability shifts (lowercase names) while the oath stands.</summary>
    public IReadOnlyDictionary<string, int> Abilities { get; init; } = new Dictionary<string, int>();

    /// <summary>Abilities raised for good when the oath is kept.</summary>
    public IReadOnlyDictionary<string, int> Reward { get; init; } = new Dictionary<string, int>();

    public int RewardFame { get; init; } = 10;
    public int RewardPiety { get; init; }

    /// <summary>Extra provisions bought with the relief courier's waived reward.</summary>
    public int ReliefGiftFood { get; init; }

    /// <summary>Stress eased when the oath is kept.</summary>
    public int RewardCalm { get; init; } = 15;

    /// <summary>Renown lost when the oath is broken.</summary>
    public int BreakFame { get; init; } = 10;

    /// <summary>Stress added when the oath is broken.</summary>
    public int BreakStress { get; init; } = 20;
}
