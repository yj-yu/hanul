namespace Hanul.Sim.Content;

/// <summary>What a stratagem sets out to do: the first four are rumour ploys planted at once, the rest covert plots (암계) that take days.</summary>
public enum WileKind : byte
{
    /// <summary>헐뜯기: a scandal about a person runs through the towns and sinks their name.</summary>
    Slander,

    /// <summary>이름 높이기: tales of a person's deeds run through the towns and raise their name.</summary>
    Praise,

    /// <summary>전쟁 부추기기: the tale that one court insulted another sours the second against the first.</summary>
    Provoke,

    /// <summary>민심 흔들기: talk of hard times shakes the order of a court's towns.</summary>
    Unrest,

    /// <summary>이간계: doubt between a person and their lord.</summary>
    Discord,

    /// <summary>내응 공작: a wavering member of another court comes over.</summary>
    Defect,

    /// <summary>화공: an enemy army's supplies burn.</summary>
    Sabotage,

    /// <summary>거짓 명령: an enemy army halts for days, waiting on orders that never come.</summary>
    FalseOrders,

    /// <summary>매복계: soldiers lie in wait along a road; the next battle there opens with a surprise.</summary>
    Ambush,
}

/// <summary>
/// A stratagem (계책) someone of cunning can try: its words, what it costs in silver, how many days it takes to ripen
/// (none for a rumour ploy), the cunning it asks before one may try it, and how far a ploy's rumour runs to begin with.
/// </summary>
public sealed record StratagemDef
{
    public required ContentId Id { get; init; }

    public required WileKind Kind { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Description { get; init; }

    public int Cost { get; init; } = 20;

    /// <summary>Days the plot takes to ripen; 0 for a rumour planted at once.</summary>
    public int Days { get; init; }

    /// <summary>Cunning one needs before trying it.</summary>
    public int Cunning { get; init; }

    /// <summary>For a rumour ploy, regions its rumour runs before the planter's cunning adds more.</summary>
    public int Reach { get; init; }

    /// <summary>A rumour ploy rather than a plot.</summary>
    public bool Ploy => Kind <= WileKind.Unrest;
}

/// <summary>Whether a rumour twist suits good news, bad news or any.</summary>
public enum TwistTone : byte
{
    Any,
    Good,
    Bad,
}

/// <summary>What a teller adds to a rumour that has swollen on its way (level 1 to 3).</summary>
public sealed record RumourTwistDef
{
    public required ContentId Id { get; init; }

    public required int Level { get; init; }

    public TwistTone Tone { get; init; }

    public required LocalizedText Text { get; init; }
}
