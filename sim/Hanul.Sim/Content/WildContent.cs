namespace Hanul.Sim.Content;

/// <summary>
/// A kind of open country lying between two neighbouring towns (들길, 사냥터, 늪지, 사막길 ...): which ground of the two
/// towns calls for it, how fast it is crossed, the beasts living there, what can be gathered and the dangers of the way.
/// </summary>
public sealed record WildDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>How strongly each ground (terrain name, lowercase) of the two towns calls for this country, 1 to 9.</summary>
    public IReadOnlyDictionary<string, int> Fits { get; init; } = new Dictionary<string, int>();

    /// <summary>The ground tile the walkable country is painted with (a terrain name).</summary>
    public string Ground { get; init; } = "plain";

    /// <summary>Per mille of a lone rider's time the crossing takes; 1000 is plain ground.</summary>
    public int Speed { get; init; } = 1000;

    /// <summary>Per mille of game the country holds when nobody has worn a path through it.</summary>
    public int Game { get; init; } = 500;

    /// <summary>Per mille of things to gather it holds when nobody has worn a path through it.</summary>
    public int Bounty { get; init; } = 500;

    /// <summary>Pools, channels and mires lie about (drawn, and slow on foot).</summary>
    public bool Wet { get; init; }

    /// <summary>The way runs along the sea.</summary>
    public bool Sea { get; init; }

    /// <summary>The way runs along the shore under the tides: quick over the flats at the ebb, the long way round at the flood.</summary>
    public bool Tidal { get; init; }

    public IReadOnlyList<WildCreatureDef> Creatures { get; init; } = Array.Empty<WildCreatureDef>();

    public IReadOnlyList<WildGatherDef> Gathers { get; init; } = Array.Empty<WildGatherDef>();

    public IReadOnlyList<WildHazardDef> Hazards { get; init; } = Array.Empty<WildHazardDef>();

    /// <summary>What picking over the leavings of a battle fought nearby yields, or null when nothing can be had.</summary>
    public WildRemainsDef? Remains { get; init; }
}

/// <summary>The yield of the leavings of a battle on a way: broken arms and gear worth carrying to a smith.</summary>
public sealed record WildRemainsDef
{
    public required LocalizedText Names { get; init; }

    public required ContentId Commodity { get; init; }

    public int Units { get; init; } = 1;

    public int Hours { get; init; } = 2;
}

/// <summary>A beast of a wild country: what bringing it down yields, how hard and how dangerous it is, and when it is about.</summary>
public sealed record WildCreatureDef
{
    public required string Key { get; init; }

    public required LocalizedText Names { get; init; }

    public required ContentId Commodity { get; init; }

    public int Units { get; init; } = 1;

    /// <summary>A second yield (a deer's hide besides its meat), or null.</summary>
    public ContentId? Extra { get; init; }

    public int ExtraUnits { get; init; }

    /// <summary>Valour a hunter needs for even odds.</summary>
    public int Difficulty { get; init; } = 40;

    /// <summary>0 harmless .. 3 deadly: what a failed hunt costs in stress and hurt.</summary>
    public int Danger { get; init; }

    public int Hours { get; init; } = 2;

    /// <summary>"shy" beasts run from the hunter, "fierce" ones turn on them.</summary>
    public string Temper { get; init; } = "shy";

    public IReadOnlyList<string> Seasons { get; init; } = Array.Empty<string>();

    /// <summary>Seen only between dusk and dawn.</summary>
    public bool Night { get; init; }

    /// <summary>A spirit beast (영물): rarely met, met once a season at most, and it may be spared for a blessing.</summary>
    public bool Spirit { get; init; }
}

/// <summary>Something to gather in a wild country: what it yields, the hours it takes and when it is there.</summary>
public sealed record WildGatherDef
{
    public required string Key { get; init; }

    public required LocalizedText Names { get; init; }

    public required ContentId Commodity { get; init; }

    public int Units { get; init; } = 1;

    public int Hours { get; init; } = 2;

    /// <summary>The picture the walkable country draws it with (herb, mushroom, log, ore, shell ...).</summary>
    public string Look { get; init; } = "herb";

    public IReadOnlyList<string> Seasons { get; init; } = Array.Empty<string>();

    /// <summary>Found only on a wild way (one nobody has worn a path through).</summary>
    public bool Rare { get; init; }

    /// <summary>"low": only while the sea is out; "spring": only at the great ebb of a spring tide; null at any water.</summary>
    public string? Tide { get; init; }
}

/// <summary>A danger of a wild crossing: its odds per crossing, what it costs, when it strikes and what wards it off.</summary>
public sealed record WildHazardDef
{
    public required string Key { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Text { get; init; }

    /// <summary>Per mille a crossing meets it.</summary>
    public int Odds { get; init; }

    /// <summary>Hours it holds the traveller up.</summary>
    public int Delay { get; init; }

    public int Fatigue { get; init; }

    public int Hunger { get; init; }

    public int Stress { get; init; }

    /// <summary>"valour" or "wisdom" let a good roll shrug it off; "none" cannot be resisted.</summary>
    public string Resist { get; init; } = "wisdom";

    public IReadOnlyList<string> Seasons { get; init; } = Array.Empty<string>();

    public bool Night { get; init; }

    public bool Day { get; init; }

    /// <summary>"flood": only met when the flood tide comes in while the traveller is still on a tidal way.</summary>
    public string? Tide { get; init; }
}

/// <summary>A kind of traveller met on the wild ways (길손): what they carry, how fast they walk, which ways they keep to, what the hero can do with them and what they say; the "bandit" kind names the gangs that camp on busy wild ways.</summary>
public sealed record PasserDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>peddler, caravan, pilgrim, hunter, courier, refugee or bandit.</summary>
    public required string Role { get; init; }

    /// <summary>The figure the walkable way draws them with.</summary>
    public string Look { get; init; } = "peddler";

    /// <summary>Per mille of a lone rider's time they take over a way.</summary>
    public int Speed { get; init; } = 1000;

    /// <summary>Relative odds a traveller setting out is of this kind.</summary>
    public int Weight { get; init; } = 10;

    /// <summary>Units of goods they carry from the market they left to the one they walk to.</summary>
    public int Units { get; init; }

    /// <summary>Hired swords walking with them: bandits think twice.</summary>
    public int Guards { get; init; }

    /// <summary>Silver in their purse: a peddler's float, a caravan's escort pay, a bandit's prize.</summary>
    public int Silver { get; init; }

    /// <summary>What the hero can do with them: trade, news, escort, alms, toll.</summary>
    public IReadOnlyList<string> Offers { get; init; } = Array.Empty<string>();

    /// <summary>Where they walk: "road" (only beaten ways), "wild" (only ways gone back to the wilds), "war" (only out of a region a battle has lately swept).</summary>
    public IReadOnlyList<string> Needs { get; init; } = Array.Empty<string>();

    public IReadOnlyList<LocalizedText> Lines { get; init; } = Array.Empty<LocalizedText>();

    /// <summary>For bandits: the names their gangs go by.</summary>
    public IReadOnlyList<LocalizedText> Gangs { get; init; } = Array.Empty<LocalizedText>();
}
