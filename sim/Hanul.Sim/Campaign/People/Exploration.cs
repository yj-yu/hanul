namespace Hanul.Sim.Campaign.People;

/// <summary>
/// One place of the wide world: a ruin, a shrine, a den, a hidden village or a named landmark, standing a little way
/// off its region's town. Where sites stand follows from the content and the world's seed alone; what happens to them
/// (emptied, found first by someone) is state.
/// </summary>
public sealed class Site
{
    public Site(int id, int region, int kind, int landmark, int prefix, int offsetX, int offsetY)
    {
        Id = id;
        Region = region;
        Kind = kind;
        Landmark = landmark;
        Prefix = prefix;
        OffsetX = offsetX;
        OffsetY = offsetY;
    }

    public int Id { get; }

    public int Region { get; }

    /// <summary>Index of its kind in <see cref="CampaignWorld.SiteKindList"/>.</summary>
    public int Kind { get; }

    /// <summary>Index of its landmark in <see cref="CampaignWorld.LandmarkList"/>, or -1 for a site of no name of its own.</summary>
    public int Landmark { get; }

    /// <summary>Index of the prefix its name is made with, or -1 for a landmark.</summary>
    public int Prefix { get; }

    /// <summary>Map units from the region's town to the site, for drawing.</summary>
    public int OffsetX { get; }

    public int OffsetY { get; }

    /// <summary>Day its heart was emptied, or -1 while it still holds its treasure.</summary>
    public int EmptiedDay { get; set; } = -1;

    /// <summary>Who emptied it last, or -1.</summary>
    public int EmptiedBy { get; set; } = -1;

    /// <summary>Who found it first, or -1 while nobody has.</summary>
    public int FirstFoundBy { get; set; } = -1;
}

/// <summary>What an explorer knows of a region.</summary>
public enum RegionKnowledge : byte
{
    /// <summary>Beyond the edge of their map.</summary>
    Unknown,

    /// <summary>Seen from a neighbouring region, heard of or charted.</summary>
    Known,

    /// <summary>Set foot in.</summary>
    Visited,
}

/// <summary>What an explorer knows of a site.</summary>
public enum SiteKnowledge : byte
{
    Unknown,

    /// <summary>Heard of: they know roughly where, and arriving there finds it however hidden.</summary>
    Rumoured,

    Found,

    /// <summary>Found and visited: its first-visit blessing is spent.</summary>
    Visited,
}

/// <summary>What a line of the travel journal records.</summary>
public enum JournalKind : byte
{
    /// <summary>Where the journey began (Region).</summary>
    Began,

    /// <summary>Set foot in a new region.</summary>
    Region,

    /// <summary>Set foot on a new continent (Value its index in the content's continents).</summary>
    Landfall,

    /// <summary>Found a site.</summary>
    Found,

    /// <summary>Heard of a site.</summary>
    Rumour,

    /// <summary>Visited a site and had its blessing.</summary>
    Visited,

    /// <summary>Took a delve to its heart (Value the silver brought out).</summary>
    Cleared,

    /// <summary>Was carried out of a delve, the haul lost.</summary>
    Fled,

    /// <summary>Earned a feat (Value its index).</summary>
    Feat,

    /// <summary>Studied a chart (Value the item's id).</summary>
    Chart,

    /// <summary>Put out onto the open sea (Region the sea).</summary>
    Voyage,

    /// <summary>Hired a guide (Value the silver).</summary>
    Guide,

    /// <summary>Heard a traveller report a bandit camp (Value the way index).</summary>
    BanditReport,

    /// <summary>Greeted a named traveller. Region is their destination at the time, Site the person and Value the way.</summary>
    NamedRoadGreeting,

    /// <summary>Personally broke a bandit camp on the way stored in Value.</summary>
    BanditCampCleared,

    /// <summary>Heard about a shortage in Region. Value is the share of food demand covered when the news was heard.</summary>
    MarketShortageReport,

    /// <summary>Paid respects at an inherited memorial. Value is one if the hero prayed.</summary>
    MemorialHonored,

    /// <summary>After unloading relief, the market still lacked food for returning residents.</summary>
    ReliefNeedsFollowUp,

    /// <summary>After unloading relief, the market no longer needed food for returning residents.</summary>
    ReliefMarketRecovered,

    /// <summary>Turned back toward Region at tick Site after encountering bandits on way Value.</summary>
    BanditRetreat,

    /// <summary>Met the gang stored in Site on the way stored in Value.</summary>
    BanditEncountered,

    /// <summary>Requested a bounty in Region for way Value. Site holds the amount pledged.</summary>
    BanditComplaint,

    /// <summary>Heard at Region that the camp on way Value is gone. Site is the hunter, or -1 for a returned bounty.</summary>
    BanditClearanceHeard,

    /// <summary>Returned to Region at tick Site because of a report about way Value.</summary>
    BanditReportRetreat,

    /// <summary>The traveller in Site marked a road through Value to Region in return for food.</summary>
    RoadFoodDirections,

    /// <summary>Discussed visiting Region with the guide in Site. Value is the day the directions were given.</summary>
    RoadDirectionsDiscussed,

    /// <summary>A rest stop at Region recorded with guide Site. Value is its kind.</summary>
    RoadRestStopRecorded,

    /// <summary>Stopped at Region to rest. Value is the kind of stop.</summary>
    RoadRestStopUsed,

    /// <summary>The guide in Site arranged a different way to use this stop. Value is its arrangement.</summary>
    RoadRestStopArranged,

    /// <summary>The traveller copied a stop in Region from their predecessor in Site. Value is the kind.</summary>
    RoadRestStopInherited,

    /// <summary>The keeper at Region remembers predecessor Site and has yet to meet the current traveller.</summary>
    RoadRestWelcomePassed,

    /// <summary>Site records the day of the predecessor's last rest, for the shared interval before a return.</summary>
    RoadRestStopUseInherited,

    /// <summary>Posted a warning for travelers leaving Region on way Value, using firsthand evidence from day Site.</summary>
    BanditRoadNoticePosted,

    /// <summary>Goods saved by a warning, Site units on way Value. The author has yet to hear in Region.</summary>
    BanditRoadCargoNewsPending,

    /// <summary>Learned in Region that a warning saved Site units of cargo on way Value.</summary>
    BanditRoadCargoNewsHeard,

    /// <summary>Heard a traveller repeat the warning given in Region on day Site for way Value.</summary>
    BanditRoadWarningRelayed,

    /// <summary>Rider Site saw bandits while crossing way Value and told the hero on that road.</summary>
    BanditWitnessReport,
}

/// <summary>One line of the travel journal.</summary>
public readonly record struct JournalEntry(int Day, JournalKind Kind, int Region, int Site, int Value)
{
    public bool IsBanditReport => Kind is JournalKind.BanditReport or JournalKind.BanditRetreat
        or JournalKind.BanditEncountered or JournalKind.BanditRoadWarningRelayed or JournalKind.BanditWitnessReport;
    public int BanditNewsDay => Kind == JournalKind.BanditRoadWarningRelayed ? Site : Day;

    public bool IsBanditClearance => Kind is JournalKind.BanditCampCleared or JournalKind.BanditClearanceHeard;

    public bool IsMarketReport => Kind is JournalKind.MarketShortageReport
        or JournalKind.ReliefNeedsFollowUp or JournalKind.ReliefMarketRecovered;
}

/// <summary>What one step of a delve came to.</summary>
public enum DelveOutcome : byte
{
    None,

    /// <summary>At the threshold.</summary>
    Entered,

    /// <summary>Silver (Amount) added to the haul.</summary>
    Treasure,

    /// <summary>An item added to the haul (Amount its index in the content's items).</summary>
    Item,

    /// <summary>A trap seen in time.</summary>
    TrapAvoided,

    /// <summary>A trap sprung: a wound.</summary>
    Trap,

    /// <summary>A guardian beaten (Amount silver it guarded).</summary>
    GuardianBeaten,

    /// <summary>A guardian that drew blood: a wound.</summary>
    Guardian,

    /// <summary>Old writing, carvings, a story: renown and calm.</summary>
    Lore,

    /// <summary>Dust and nothing else.</summary>
    Empty,

    /// <summary>Reached the heart and took its treasure (Amount the silver brought out); the delve ends.</summary>
    Heart,

    /// <summary>The heart's keeper threw them back: a wound, and the heart still waits.</summary>
    HeartGuarded,

    /// <summary>Three wounds: carried out, the haul lost; the delve ends.</summary>
    CarriedOut,

    /// <summary>Walked out with the haul (Amount the silver); the delve ends.</summary>
    Left,

    /// <summary>A place one visits rather than delves: its blessing taken.</summary>
    Visited,

    /// <summary>Bypassed an ordinary room through its side passage, forgoing its loot.</summary>
    Detour,
}

/// <summary>A mark the explorer left on their map: a star, a warning, a note.</summary>
public enum MapMark : byte
{
    None,
    Star,
    Danger,
    Treasure,
    Question,
    Home,
    Flag,
}

/// <summary>A mark on the explorer's map, with a short note.</summary>
public sealed record MapNote(int Region, MapMark Mark, string Note);

/// <summary>
/// One traveller's knowledge of the world: the regions they have seen and walked, the sites they have heard of, found
/// and visited, their journal and feats, the guide riding with them, the delve they are in and the marks on their map.
/// Only heroes keep one.
/// </summary>
public sealed class Explorer
{
    public const int MaxJournal = 800;

    public const int MaxNotes = 64;

    public const int MaxNoteLength = 48;

    public const int MaxWounds = 3;

    public Explorer(int person, int regions, int sites)
    {
        Person = person;
        Regions = new RegionKnowledge[regions];
        Sites = new SiteKnowledge[sites];
    }

    public int Person { get; }

    /// <summary>By region index.</summary>
    public RegionKnowledge[] Regions { get; }

    /// <summary>By site id.</summary>
    public SiteKnowledge[] Sites { get; }

    /// <summary>Oldest first.</summary>
    public List<JournalEntry> Journal { get; } = new();

    /// <summary>Counts entries appended to this journal instance, even when old entries roll out.</summary>
    public long JournalRevision { get; private set; }

    public int FirstUnreadJournalIndex(long seenRevision) =>
        Journal.Count - (int)Math.Clamp(JournalRevision - seenRevision, 0L, Journal.Count);

    public JournalEntry? LatestMarketReport(int region)
    {
        for (int i = Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry entry = Journal[i];
            if (entry.Region == region && entry.IsMarketReport)
            {
                return entry;
            }
        }
        return null;
    }

    internal void AppendJournal(JournalEntry entry)
    {
        if (Journal.Count >= MaxJournal)
        {
            Journal.RemoveAt(0);
        }

        Journal.Add(entry);
        JournalRevision++;
    }

    /// <summary>Feats earned, by index in the content's feats, ascending.</summary>
    public List<int> Feats { get; } = new();

    /// <summary>Charts already studied, by item id, ascending.</summary>
    public List<int> Charts { get; } = new();

    /// <summary>Continents set foot on, by index in the content's continents, ascending.</summary>
    public List<int> Continents { get; } = new();

    /// <summary>Marks on the map, by region ascending.</summary>
    public List<MapNote> Notes { get; } = new();

    /// <summary>Region they were last seen in, or -1 before the journey began.</summary>
    public int LastRegion { get; set; } = -1;

    /// <summary>The guide rides with them until this day (exclusive), or -1.</summary>
    public int GuideUntil { get; set; } = -1;

    /// <summary>Times they put out onto the open sea.</summary>
    public int Voyages { get; set; }

    /// <summary>Delves taken to the heart.</summary>
    public int Delves { get; set; }

    /// <summary>Day they last searched, and where.</summary>
    public int SearchDay { get; set; } = -1;

    public int SearchRegion { get; set; } = -1;

    /// <summary>The site they are delving, or -1.</summary>
    public int DelveSite { get; set; } = -1;

    /// <summary>Rooms behind them in the delve.</summary>
    public int DelveRoom { get; set; }

    public int DelveWounds { get; set; }

    /// <summary>Silver carried so far, theirs once they walk out.</summary>
    public int HaulSilver { get; set; }

    /// <summary>Items carried so far, by index in the content's items.</summary>
    public List<int> HaulItems { get; } = new();

    /// <summary>What the last step of the delve came to, its amount, and the line of the room it happened in.</summary>
    public DelveOutcome LastOutcome { get; set; }

    public int LastAmount { get; set; }

    public int LastRoomText { get; set; } = -1;

    /// <summary>The site the last outcome happened at, or -1.</summary>
    public int LastSite { get; set; } = -1;

    public bool Guided(int day) => GuideUntil > day;
}
