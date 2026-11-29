namespace Hanul.Sim.Campaign.People;

/// <summary>What a court asks of the people it sends out: scatter an outlaw band, drive invaders off a region, or take one.</summary>
public enum MissionKind : byte
{
    /// <summary>Scatter the outlaw band the mission names, wherever it has roamed to.</summary>
    HuntOutlaws,

    /// <summary>Stand in one of the court's regions when no invader is left in it.</summary>
    DriveOut,

    /// <summary>Stand in an enemy region when it falls to the court.</summary>
    TakeRegion,
}

public enum MissionState : byte
{
    Open,
    Taken,
    Done,
    Failed,

    /// <summary>The errand became moot: the target is gone, the war ended or somebody else did it. Nobody is blamed.</summary>
    Withdrawn,
}

/// <summary>Why a fief left its holder's hands.</summary>
public enum FiefLoss : byte
{
    Conquered,
    Left,
    Died,
}

/// <summary>
/// An errand a court posts for its generals, the captains it hires and the heroes who serve it, with silver, renown and
/// merit for whoever carries it out and a grudge for whoever lets it lapse. Missions are plain state the campaign world
/// hashes and saves; closed ones stay a while for the chronicle and are then dropped.
/// </summary>
public sealed class Mission
{
    public Mission(int id, MissionKind kind, int faction, int region, int targetArmy, int issuedDay, int dueDay, int rewardSilver, int rewardFame, int merit)
    {
        Id = id;
        Kind = kind;
        Faction = faction;
        Region = region;
        TargetArmy = targetArmy;
        IssuedDay = issuedDay;
        DueDay = dueDay;
        RewardSilver = rewardSilver;
        RewardFame = rewardFame;
        Merit = merit;
    }

    public int Id { get; }

    public MissionKind Kind { get; }

    /// <summary>The court that posted it.</summary>
    public int Faction { get; }

    /// <summary>The region concerned; for a hunt, where the outlaws were last seen.</summary>
    public int Region { get; internal set; }

    /// <summary>The outlaw band a hunt is after, or -1.</summary>
    public int TargetArmy { get; }

    public int IssuedDay { get; }

    /// <summary>Last day the errand counts; after it an open one lapses and a taken one has failed.</summary>
    public int DueDay { get; }

    /// <summary>Silver the court pays on completion, as far as its treasury allows.</summary>
    public int RewardSilver { get; }

    public int RewardFame { get; }

    /// <summary>Merit toward the court's ranks; only those sworn to the court earn it.</summary>
    public int Merit { get; }

    public MissionState State { get; internal set; }

    /// <summary>Id of the person who took it, or -1 while open.</summary>
    public int Assignee { get; internal set; } = -1;

    /// <summary>Day it was done, failed or withdrawn, or -1 while it runs.</summary>
    public int ClosedDay { get; internal set; } = -1;

    public bool Closed => State is MissionState.Done or MissionState.Failed or MissionState.Withdrawn;
}
