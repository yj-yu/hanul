using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>The inner life of one region: how developed and how orderly it is, what stands in it and what is being raised.</summary>
public sealed class RegionRealm
{
    /// <summary>1 (a hamlet) to <see cref="CampaignWorld.MaxDevelopment"/> (a great city).</summary>
    public int Development { get; set; } = 1;

    /// <summary>Points gathered toward the next development level.</summary>
    public int Growth { get; set; }

    /// <summary>0 (open revolt) to 100 (perfect peace).</summary>
    public int Order { get; set; } = 50;

    /// <summary>Indices into <see cref="CampaignWorld.BuildingList"/>, in the order they were raised.</summary>
    public List<int> Buildings { get; } = new();

    /// <summary>Building being raised, or -1.</summary>
    public int Project { get; set; } = -1;

    public int ProjectDays { get; set; }

    /// <summary>Silver paid for the project, half of which a cancellation returns.</summary>
    public int ProjectPaid { get; set; }

    /// <summary>Day the region last changed hands by force (or a large negative number).</summary>
    public int ConqueredDay { get; set; } = -100000;

    /// <summary>Day rebels last rose here.</summary>
    public int RebelDay { get; set; } = -100000;

    /// <summary>Index into <see cref="CampaignWorld.FocusList"/> of what the region puts first, or -1.</summary>
    public int Focus { get; set; } = -1;

    /// <summary>Day the focus was last changed; a region needs time before it turns again.</summary>
    public int FocusDay { get; set; } = -100000;

    /// <summary>The order the region drifts toward, as reckoned at the last daily update (for the screens).</summary>
    public int OrderTarget { get; set; } = 50;
}

/// <summary>A modifier from an affair answer that holds until <see cref="Until"/>.</summary>
public sealed record PassingModifier(RealmModifier Modifier, int Until, int Affair);

/// <summary>A court's management: taxes, learning, doctrines known, edicts in force and the conditions passing over it.</summary>
public sealed class FactionRealm
{
    public FactionRealm(int doctrines, int edicts, int affairs)
    {
        Known = new bool[doctrines];
        EdictReadyDay = new int[edicts];
        AffairReadyDay = new int[affairs];
    }

    public TaxLevel Tax { get; set; } = TaxLevel.Normal;

    /// <summary>Learning points gathered toward the doctrine being studied.</summary>
    public int Learning { get; set; }

    /// <summary>Doctrine being studied, or -1.</summary>
    public int Researching { get; set; } = -1;

    /// <summary>Doctrines in the order they were learned.</summary>
    public List<int> Doctrines { get; } = new();

    public bool[] Known { get; }

    /// <summary>Edicts in force, in the order proclaimed.</summary>
    public List<int> Edicts { get; } = new();

    /// <summary>Day from which each edict may be proclaimed again.</summary>
    public int[] EdictReadyDay { get; }

    /// <summary>Day from which each affair may come to this court again.</summary>
    public int[] AffairReadyDay { get; }

    public List<PassingModifier> Passing { get; } = new();

    /// <summary>Silver taken in and paid out at the last daily reckoning (for the screens).</summary>
    public int LastIncome { get; set; }

    public int LastUpkeep { get; set; }

    /// <summary>Wages owed to the court's own soldiers at the last reckoning.</summary>
    public int LastWages { get; set; }

    /// <summary>The soldiers went unpaid at the last reckoning.</summary>
    public bool Unpaid { get; set; }

    /// <summary>Day the court's own great work was completed while it held it, or -1.</summary>
    public int WonderDay { get; set; } = -1;
}

/// <summary>An affair waiting for a court's answer.</summary>
public sealed record PendingAffair(int Id, int Affair, int Faction, int Region, int RaisedDay, int DueDay);

/// <summary>How a campaign was won.</summary>
public enum VictoryKind
{
    None,

    /// <summary>The court holds most of the land, or every rival is gone.</summary>
    Conquest,

    /// <summary>The court's land grew rich and orderly enough.</summary>
    Prosperity,

    /// <summary>The court raised its culture's great work and held it.</summary>
    Heavenspire,
}
