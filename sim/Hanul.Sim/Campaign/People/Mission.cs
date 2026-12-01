using Hanul.Sim.Content;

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

    /// <summary>A quest of the road: carry something of the court's to one of its regions, setting out from somewhere else.</summary>
    Courier,

    /// <summary>A quest of the road: bring a party of the court's to one of its regions at the head of enough men.</summary>
    Escort,

    /// <summary>A quest of the road: bring the named person of the road to the court's seat as your companion; the court takes them in.</summary>
    Introduce,

    /// <summary>Carry court-funded provisions to a town with an unresolved hardship.</summary>
    DeliverRelief,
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
/// merit for whoever carries it out and a grudge for whoever lets it lapse. A quest is an errand of the road posted from
/// content and open to anyone who passes the board. Missions are plain state the campaign world hashes and saves; closed
/// ones stay a while for the chronicle and are then dropped.
/// </summary>
public sealed class Mission
{
    public Mission(int id, MissionKind kind, int faction, int region, int targetArmy, int issuedDay, int dueDay, int rewardSilver, int rewardFame, int merit,
        ContentId? quest = null, int targetCharacter = -1, int needs = 0, bool isPublic = false, int offeredTo = -1,
        ContentId? reliefCrisis = null)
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
        Quest = quest;
        ReliefCrisis = reliefCrisis;
        TargetCharacter = targetCharacter;
        Needs = needs;
        Public = isPublic;
        OfferedTo = offeredTo;
    }

    /// <summary>The person a follow-up quest is offered to, who alone may take it while it is open; -1 for a quest anyone may take.</summary>
    public int OfferedTo { get; }

    /// <summary>The quest of the content this errand was posted from, or null for a court's own errand.</summary>
    public ContentId? Quest { get; }

    /// <summary>The kind of crisis for which the court promised a specific cargo.</summary>
    public ContentId? ReliefCrisis { get; }

    /// <summary>The person an introduction is after, or -1.</summary>
    public int TargetCharacter { get; }

    /// <summary>Men the taker must lead to carry it; 0 when a lone rider can.</summary>
    public int Needs { get; }

    /// <summary>Posted for anyone of the road, sworn to the court or not; a court's own errands go only to its people.</summary>
    public bool Public { get; }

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
