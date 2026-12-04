using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign.People;

/// <summary>
/// One item in the world: an instance of an <see cref="ItemDef"/> with a history of its own. It is held by a person
/// or lies in a region, may be bound to a house as an heirloom that follows the headship, and remembers the
/// victories won in the hands that held it.
/// </summary>
public sealed class Item
{
    public Item(int id, ContentId def, int madeDay)
    {
        Id = id;
        Def = def;
        MadeDay = madeDay;
    }

    public int Id { get; }

    /// <summary>The kind of item, a content id.</summary>
    public ContentId Def { get; }

    /// <summary>Campaign day it entered the world.</summary>
    public int MadeDay { get; }

    /// <summary>Character holding it, or -1 while it lies somewhere.</summary>
    public int Owner { get; set; } = -1;

    /// <summary>Whether the holder wears or rides it; treasures are never equipped.</summary>
    public bool Equipped { get; set; }

    /// <summary>House the item belongs to as an heirloom, or -1; an heirloom passes to the head of the house, not to a spouse or a victor.</summary>
    public int Heirloom { get; set; } = -1;

    /// <summary>Region it lies in while nobody holds it, or -1.</summary>
    public int Region { get; set; } = -1;

    /// <summary>Battles won while it was equipped: the fame of the item itself.</summary>
    public int Legend { get; set; }

    /// <summary>Renown the piece has earned in the world (on top of what its tier starts with); it rises in stage as this grows.</summary>
    public int Renown { get; set; }

    /// <summary>The fame stage last acknowledged (0 unknown .. 3 legendary), or -1 before the world first sees it.</summary>
    public int Stage { get; set; } = -1;

    /// <summary>Index of the title it earned in the world's relic titles, or -1.</summary>
    public int Title { get; set; } = -1;

    /// <summary>Who or what the title names (a region, person or house id by the title's kind), or -1.</summary>
    public int TitleSubject { get; set; } = -1;

    /// <summary>The artisan who made it to order, or -1.</summary>
    public int Maker { get; set; } = -1;

    /// <summary>The holder the world last saw it with (-1 nobody), or -2 before it was first seen; a change writes its history.</summary>
    public int Keeper { get; set; } = -2;

    /// <summary>What befell the piece, oldest first: its history (내력).</summary>
    public List<ItemMark> Marks { get; } = new();
}

/// <summary>What befell an artifact; the kinds its history is written in.</summary>
public enum ItemMarkKind : byte
{
    /// <summary>Was first seen in the world (subject: the holder or -1).</summary>
    Made,

    /// <summary>Was made to order (subject: the artisan).</summary>
    Crafted,

    /// <summary>Came into the hands of the person.</summary>
    Held,

    /// <summary>Was borne to victory at the region.</summary>
    Victory,

    /// <summary>Rose to a fame stage (subject: the stage).</summary>
    Rose,

    /// <summary>Earned its title (subject: the title index).</summary>
    Named,

    /// <summary>Was lost at the region.</summary>
    Lost,

    /// <summary>Was offered at a shrine or shown at a feast by the person.</summary>
    Honoured,

    /// <summary>Was stolen from the person.</summary>
    Stolen,

    /// <summary>Was found again and brought back by the person.</summary>
    Recovered,

    /// <summary>Was forged by its current maker and has never left their hands.</summary>
    LocalCraft,

    /// <summary>Returned to the world from the age numbered by the subject.</summary>
    FromPastAge,
}

/// <summary>One line of an artifact's history: the day, what befell it and whom or what it concerned.</summary>
public readonly record struct ItemMark(int Day, ItemMarkKind Kind, int Subject);

/// <summary>What a person did or lived through; the kinds a chronicle of a life is written in.</summary>
public enum DeedKind : byte
{
    /// <summary>Won a battle at the region.</summary>
    Victory,

    /// <summary>Lost a battle at the region.</summary>
    Defeat,

    /// <summary>Taken prisoner by the faction.</summary>
    Captured,

    /// <summary>Set free by the faction.</summary>
    Freed,

    /// <summary>Got away from a lost battle at the region.</summary>
    Escaped,

    /// <summary>Married the person.</summary>
    Married,

    /// <summary>A child (the person) was born to them.</summary>
    Child,

    /// <summary>Took the seat of the faction.</summary>
    Crowned,

    /// <summary>Named heir by the person.</summary>
    NamedHeir,

    /// <summary>Entered the faction's service.</summary>
    Recruited,

    /// <summary>Walked out on the faction.</summary>
    Left,

    /// <summary>Given command of the army.</summary>
    Appointed,

    /// <summary>Their faction took the region under their rule.</summary>
    TookRegion,

    /// <summary>Came to hold the item.</summary>
    GotItem,

    /// <summary>Founded the house.</summary>
    FoundedHouse,

    /// <summary>Wiped out an outlaw band at the region.</summary>
    ScatteredOutlaws,

    /// <summary>Raised a band of their own at the region.</summary>
    RaisedBand,

    /// <summary>Hired their band out to the faction.</summary>
    TookContract,

    /// <summary>Swore to the faction of their own will.</summary>
    SworeService,

    /// <summary>Carried out an errand of the court (the region concerned).</summary>
    DidMission,

    /// <summary>Let an errand of the court lapse (the region concerned).</summary>
    FailedMission,

    /// <summary>Rose to a court rank (the rank).</summary>
    RoseInRank,

    /// <summary>Was granted a region in fief (the region).</summary>
    GotFief,

    /// <summary>Lost a fief with the land (the region).</summary>
    LostFief,

    /// <summary>Inherited a fief from kin (the region).</summary>
    InheritedFief,

    /// <summary>Carried a plot through (the person, region or -1 by kind).</summary>
    SchemeDone,

    /// <summary>Was found out plotting (the person, or -1).</summary>
    PlotExposed,

    /// <summary>Broke under stress (the affliction).</summary>
    BrokeDown,

    /// <summary>Lost the seat of the faction to a faction at court.</summary>
    Deposed,

    /// <summary>Won the claimed region in war.</summary>
    WonClaim,

    /// <summary>Led the house onto a legacy (the track).</summary>
    TookLegacy,

    /// <summary>Took to the hills as an outlaw at the region.</summary>
    TurnedOutlaw,

    /// <summary>Bought the faction's pardon and entered its service.</summary>
    Pardoned,

    /// <summary>Took a lasting wound in battle (the scar).</summary>
    Scarred,

    /// <summary>Earned a battle mark (the mark).</summary>
    EarnedMark,

    /// <summary>Won the tournament held by the faction.</summary>
    WonTournament,

    /// <summary>Joined the company of the hero (the person).</summary>
    JoinedCompany,

    /// <summary>Parted from the hero (the person) they rode with.</summary>
    PartedWays,

    /// <summary>Took the person into their company as a companion.</summary>
    TookCompanion,

    /// <summary>Swore kinship with the person.</summary>
    SworeKinship,

    /// <summary>Swore a nemesis (the person).</summary>
    SworeNemesis,

    /// <summary>Beat their nemesis (the person) at last.</summary>
    AvengedNemesis,

    /// <summary>Was the first to find a landmark (the site).</summary>
    FoundLandmark,

    /// <summary>Took a delve to its heart (the site).</summary>
    ClearedSite,

    /// <summary>Earned a feat of the wide world (its index).</summary>
    EarnedFeat,

    /// <summary>Was raised from the commoners of a manor at the region into the court.</summary>
    RoseFromCommons,

    /// <summary>Saw an aim through (subject: the aim's index).</summary>
    FulfilledAim,

    /// <summary>Won a duel (subject: the other).</summary>
    WonDuel,

    /// <summary>Lost a duel (subject: the other).</summary>
    LostDuel,

    /// <summary>Took up a played hero's story as their heir (subject: the elder).</summary>
    TookUpStory,

    /// <summary>Took the subject as a disciple.</summary>
    TookDisciple,

    /// <summary>Took the throne of the faction after a regency.</summary>
    CrownedAfterRegency,
}

/// <summary>One line of a person's chronicle: the day, what happened and whom or what it concerned (a person, region, faction, army, item or house id by kind).</summary>
public readonly record struct Deed(int Day, DeedKind Kind, int Subject);
