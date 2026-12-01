namespace Hanul.Sim.Content;

/// <summary>
/// A hard time that can fall on a region (흉년, 가뭄, 큰물, 돌림병…): when it breaks out on its own or follows another,
/// how it spreads, how long it lasts, and what it does to the land while it lasts: the harvest, the levies, order,
/// outlaws and the people who flee it.
/// </summary>
public sealed record HardshipDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Text { get; init; }

    /// <summary>Seasons (calendar season ids) in which it may break out on its own.</summary>
    public IReadOnlyList<string> Seasons { get; init; } = Array.Empty<string>();

    /// <summary>Chance in a thousand a day that it breaks out on its own in a land region in one of its seasons.</summary>
    public int Chance { get; init; }

    /// <summary>Chance in a thousand a day that it breaks out where an army raids or fights.</summary>
    public int War { get; init; }

    /// <summary>Chance in a thousand a day, for each linked region suffering it, that it spreads here.</summary>
    public int Spread { get; init; }

    /// <summary>Hard times this one may follow, each with its chance in a thousand when that one ends in the region.</summary>
    public IReadOnlyList<HardshipFollow> Follows { get; init; } = Array.Empty<HardshipFollow>();

    public int MinDays { get; init; } = 10;

    public int MaxDays { get; init; } = 30;

    /// <summary>Percent of the usual daily regrowth of food the region keeps (100 untouched, 0 none).</summary>
    public int Food { get; init; } = 100;

    /// <summary>Percent of the usual daily recruits the region still gives.</summary>
    public int Recruits { get; init; } = 100;

    /// <summary>Points it adds to (a negative amount takes from) the order the region tends toward.</summary>
    public int Order { get; init; }

    /// <summary>Chance in a thousand a day that an outlaw band takes shape in the region.</summary>
    public int Outlaws { get; init; }

    /// <summary>Chance in a thousand a day for each drifter standing in the region that they flee to a linked region spared it.</summary>
    public int Flight { get; init; }

    /// <summary>Morale every army standing in the region loses each day (sickness in the camp, hunger, dread).</summary>
    public int Morale { get; init; }

    /// <summary>Per mille a day each drifter in a linked land region comes to it (good times draw folk in).</summary>
    public int Draw { get; init; }

    /// <summary>A good time rather than a hard one (a bumper harvest, a great fair): relief does not shorten it.</summary>
    public bool Boon { get; init; }

    /// <summary>Days taken off it each day an army of the region's holder stands there (an uprising put down).</summary>
    public int Suppress { get; init; }

    /// <summary>Percent of the usual prices the region's markets and inns ask while it lasts (dearth).</summary>
    public int Prices { get; init; } = 100;

    /// <summary>How a delivery responds to this crisis. Omit to use the standard relief provisions.</summary>
    public ReliefDeliveryProfile? Delivery { get; init; }
}

/// <summary>What a court sends and which local effects the delivery can change.</summary>
public sealed record ReliefDeliveryProfile
{
    public static readonly ReliefDeliveryProfile Default = new();

    public bool Available { get; init; } = true;
    public LocalizedText? Cargo { get; init; }
    public int SupplySilver { get; init; } = 24;
    public int RewardSilver { get; init; } = 12;
    public int Food { get; init; } = 20;
    public int Order { get; init; } = 2;
    public int ShortenDays { get; init; } = 8;
    public int WindowDays { get; init; } = 18;

    /// <summary>Percent of the normal chance of harmful follow-on crises after relief reached this region.</summary>
    public int FollowRiskPercent { get; init; } = 100;
}

/// <summary>A hard time that may lead into another when it ends, with its chance in a thousand.</summary>
public sealed record HardshipFollow
{
    public required ContentId Hardship { get; init; }

    public int Chance { get; init; }
}
