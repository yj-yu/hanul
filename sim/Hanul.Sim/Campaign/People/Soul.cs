using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign.People;

/// <summary>What a person remembers having lived through with someone or somewhere.</summary>
public enum MemoryKind : byte
{
    /// <summary>Met on the road and talked; Value is how well it went (-20..20).</summary>
    Met,

    /// <summary>Became fast friends.</summary>
    Befriended,

    /// <summary>Fell out badly.</summary>
    Quarrelled,

    /// <summary>Won a duel against the other.</summary>
    WonDuel,

    /// <summary>Lost a duel to the other.</summary>
    LostDuel,

    /// <summary>Swore kinship with the other.</summary>
    SwornKin,

    /// <summary>Courted the other.</summary>
    Courted,

    /// <summary>Wed the other.</summary>
    Wed,

    /// <summary>Was taken in by the court of the other (its ruler).</summary>
    TakenIn,

    /// <summary>Was turned away by the court of the other (its ruler).</summary>
    TurnedAway,

    /// <summary>Beat the other in battle.</summary>
    BeatInBattle,

    /// <summary>Was beaten by the other in battle.</summary>
    BeatenInBattle,

    /// <summary>Saw a holy place or wonder in the region.</summary>
    SawWonder,

    /// <summary>Came home to the region.</summary>
    CameHome,

    /// <summary>Studied in the region.</summary>
    Studied,

    /// <summary>Walked a region never seen before.</summary>
    SawNewLand,

    /// <summary>Made a pile of silver in the region; Value is the silver.</summary>
    MadeFortune,

    /// <summary>Gave up an aim as out of reach; Value is the aim's index.</summary>
    GaveUp,

    /// <summary>Greeted the other, a hero of the road.</summary>
    MetHero,

    /// <summary>Walked out of the court of the other (its ruler); Value is the court.</summary>
    LeftCourt,

    /// <summary>Fought beside the other (general or fellow officer) in the region; Value 1 for a victory, 0 for a defeat.</summary>
    FoughtBeside,

    /// <summary>Rode to war at the other's side as their officer.</summary>
    RodeWith,

    /// <summary>Lost the other, someone dear (spouse, kin, sworn kin or friend), to death; Value is the <see cref="BondKind"/>.</summary>
    Mourned,

    /// <summary>Outlived the other, a nemesis or rival; Value is the <see cref="BondKind"/>.</summary>
    OutlivedFoe,

    RumourUnclear,
    RumourCorroborated,
    RumourFabricated,
    RumourCorrected,
    RumourNamed,
    ReputationDefended,
    DefendedReputation,
    PilgrimHelpReceived,
    PilgrimHelpGiven,
    PilgrimLetterSent,
    PilgrimLetterReceived,
    PilgrimThanked,
    PilgrimThanksReceived,
    ChildhoodHeard,
    ChildhoodTrusted,
    ReleasedBy,
    ReleasedCaptive,
    CaptiveAdviceGiven,
    CaptiveAdviceReceived,
    DisplacedByHardship,
    InnWelcomedGuest,
    InnWelcomed,
    InnReturning,
    InnRidingAlong,
    InnLodged,
    InnLodgedAlong,
    InnHostedParty,
    LearnedFromMaster,
    TeachingOnOwn,
    ReachedIndependentSchool,
    IndependentLessonGiven,
    LearnedAtIndependentSchool,
    ReturningAfterRelief,
    ReturnedAfterRelief,

    /// <summary>Worked a paid shift with the other person in the town; Value is the silver earned.</summary>
    SharedMarketShift,
    MetOnRoad,
    PilgrimAccountHeard,
    DisplacedByMarketHunger,
    ReturnedAfterMarketRecovery,
    ReceivedRoadFood,

    /// <summary>In refuge Value, Other told the resident that the road to Region could take them home.</summary>
    ShownMarketHomeRoad,

    /// <summary>After hearing relief news from Other, stayed with family in Value rather than returning to Region.</summary>
    StayedWithFamilyAfterRelief,

    /// <summary>Other restored the local market to the stock needed to feed returning residents. Value is the coverage.</summary>
    WitnessedMarketRelief,

    /// <summary>Lost someone close in battle; Value is the original bond and Region is where they fell.</summary>
    MournedBattleDead,

    /// <summary>Told Other why they fled Region; prevents asking again about the same displacement.</summary>
    DisplacementDiscussed,

    /// <summary>Spoke with Other about the paid shift started on the day in Value.</summary>
    SharedShiftDiscussed,

    /// <summary>Revisited the meal given by Other on the day in Value, either in town or by offering provisions.</summary>
    RoadFoodDiscussed,

    /// <summary>Reunited with someone first greeted on the road; Value is the day of that greeting.</summary>
    RoadGreetingDiscussed,

    /// <summary>Other's household history mattered more than a difference of belief, or made that difference harder to bear.</summary>
    HouseFaithRemembered,

    /// <summary>A feud was brought up when Other was considered for a match.</summary>
    HouseMatchRemembered,

    /// <summary>The shipment paid for or escorted by Other made this market able to feed returnees.</summary>
    WitnessedSponsoredRelief,
    WitnessedEscortedRelief,

    /// <summary>Other chose a thank-you for the homecoming on the day in Value.</summary>
    MarketWelcomeSettled,

    /// <summary>While following Other's advice to reach Region, chose a detour around the bandit camp on way Value.</summary>
    MarketHomeDetour,

    /// <summary>Other publicly named this person as the planter of rumour Value.</summary>
    NamedByRumourInvestigator,

    /// <summary>Other discussed the aftermath of rumour Value with this person.</summary>
    RumourAftermathDiscussed,

    // Value holds the silver requested, or zero for a conversation.
    PersonalSupportReceived,
    PersonalSupportGiven,
    PersonalSupportTurnedDown,
    PersonalSupportDeclined,

    /// <summary>Gave Other provisions in return for earlier personal support. Value is the number of meals.</summary>
    ReturnedPersonalSupport,

    /// <summary>Returned a favor at a later meeting, with Value silver or time given when Value is zero.</summary>
    PersonalFavorRepaid,

    /// <summary>Other returned an earlier favor.</summary>
    PersonalFavorReturned,

    /// <summary>A court heard from its official Value about the court of the other ruler.</summary>
    CourtReferral,

    /// <summary>Other's court heard of the traveler's aid between towns. Value is the local witness.</summary>
    TownReferral,

    /// <summary>Other returned a favor with Value provisions for the road.</summary>
    PersonalFavorProvisionsReceived,

    /// <summary>Other split their victory spoils. Value is the witness's change in opinion.</summary>
    SpoilsCaredForTroops,
    SpoilsKeptAuthority,
    SpoilsSpentTooFreely,
    SpoilsKeptTooMuch,

    /// <summary>Other held the rite. Value is the fallen person whose name was included or passed over.</summary>
    HonoredMyFallen,
    PassedOverMyFallen,

    /// <summary>Heard the other house's account of the feud with Value as the mediator.</summary>
    HouseAccountsHeard,

    /// <summary>News of the shared rite reached a mourner elsewhere. Value is the fallen person.</summary>
    HeardMyFallenHonored,
    /// <summary>Other asks the hero to visit in Region. Value is the fallen person.</summary>
    MemorialVisitInvitation,
    /// <summary>Other told the hero about the fallen person in Value.</summary>
    MemorialStoryHeard,
    /// <summary>Told Other the story of the fallen person in Value.</summary>
    MemorialStoryShared,

    /// <summary>Told Other about the pilgrimage completed at the shrine in Value.</summary>
    PilgrimAccountShared,

    /// <summary>Shared a meal with Other to remember a reconciliation agreed on the day in Value.</summary>
    SharedHousePeaceMeal,

    /// <summary>Supported Other at their inheritance under a peace agreed on the day in Value.</summary>
    BackedHeirUnderHousePeace,

    /// <summary>Kept the faith in Value under ruler Other thanks to the house peace made in Region.</summary>
    FaithKeptUnderHousePeace,

    /// <summary>Met Other in Region to tell them about the road to Value.</summary>
    RoadDirectionsReunionHeld,

    /// <summary>Married Other under the house peace made in Region on the day in Value.</summary>
    MarriedUnderHousePeace,

    /// <summary>Kept the faith in Value under ruler Other by reading the accord made in Region.</summary>
    FaithKeptByWrittenAccord,

    /// <summary>Heard how Other's journey to Region went. Value is one if the guide showed them the way to a well.</summary>
    RoadDirectionsStoryHeard,

    /// <summary>Backed Other at their inheritance after hearing both houses' accounts of the peace made on day Value.</summary>
    BackedHeirWhoHeardBothHouses,

    /// <summary>Accepted a house settlement after Other retold a childhood peace lesson. Value is the childhood response.</summary>
    AcceptedAfterHouseLesson,

    /// <summary>Kept the faith in Value under ruler Other after they honored a parent's written accord in Region.</summary>
    FaithKeptByInheritedAccord,

    /// <summary>Kept or broke pledge Value before witness Other (-1 if no one could attend).</summary>
    BattlePledgeKept,
    BattlePledgeBroken,

    /// <summary>Witnessed commander Other keep or break pledge Value.</summary>
    WitnessedBattlePledgeKept,
    WitnessedBattlePledgeBroken,

    // Other is the signatory opposite us. Value counts the severely wounded or civilian portions.
    FieldKitchenWounded,
    FieldKitchenVillage,
    WitnessedKitchenWounded,
    WitnessedKitchenVillage,

    // Other supplied the meal and Value is the local witness who spoke for this family.
    KitchenRecipient,

    // Region is the grain donation, Value is the town where the night watch took place.
    KitchenWatchKept,
    KitchenWatchReceived,

    // Other is the companion or leader reunited in Region. Value is the ransom paid.
    RescuedByCompanion,
    RescuedLeader,

    /// <summary>Set out with Other from Region towards Value. Each traveller keeps their own arrival time.</summary>
    SetOutTogether,
}

/// <summary>A conversation held: the day, the first speaker, the other, where, and which talk (an index into the content's talks).</summary>
public readonly record struct Conversation(int Day, int A, int B, int Region, int Talk);

/// <summary>One remembered moment: the day, what it was, who else was in it (or -1), where, and a number it carries.</summary>
public readonly record struct Memory(int Day, MemoryKind Kind, int Other, int Region, int Value);

/// <summary>
/// The inner life of one person: the aim they pursue now (an index into the campaign's aims), where it takes them or
/// whom it is after, since when, how many aims they have seen through, and the moments they remember. Played heroes
/// keep a soul too (their memories), but their player chooses their road.
/// </summary>
public sealed class Soul
{
    /// <summary>How many moments a person can keep.</summary>
    public const int MaxMemories = 16;

    /// <summary>Axes of temperament everyone carries.</summary>
    public const int FacetCount = 8;

    /// <summary>Quirks one person carries at most.</summary>
    public const int MaxQuirks = 3;

    public Soul(int person)
    {
        Person = person;
    }

    public int Person { get; }

    /// <summary>Index into the campaign's aim list, or -1 for no aim yet.</summary>
    public int Aim { get; set; } = -1;

    /// <summary>The region the aim takes them to, or -1.</summary>
    public int Target { get; set; } = -1;

    /// <summary>The person the aim is after (a foe, a beloved, a lord), or -1.</summary>
    public int TargetPerson { get; set; } = -1;

    /// <summary>The court the aim is about (the lord sought), or -1.</summary>
    public int TargetFaction { get; set; } = -1;

    /// <summary>Day the aim was taken up.</summary>
    public int Since { get; set; }

    /// <summary>Day before which no new aim is taken up (a pause after one ends).</summary>
    public int RestUntil { get; set; }

    /// <summary>Aims seen through in this life.</summary>
    public int Fulfilled { get; set; }

    /// <summary>Aims given up in this life.</summary>
    public int Abandoned { get; set; }

    /// <summary>Regions stepped into while pursuing aims.</summary>
    public int Steps { get; set; }

    /// <summary>Remembered moments, oldest first, at most <see cref="MaxMemories"/>.</summary>
    public List<Memory> Memories { get; } = new();

    /// <summary>The army they ride in as an officer beside its general, or -1.</summary>
    public int Officer { get; set; } = -1;

    /// <summary>Day they joined that army.</summary>
    public int OfficerSince { get; set; }

    /// <summary>The temperament: eight facets from -100 to 100, indexed by <see cref="Facet"/>.</summary>
    public sbyte[] Facets { get; } = new sbyte[FacetCount];

    /// <summary>Indices into the campaign's quirk list, at most <see cref="MaxQuirks"/>.</summary>
    public List<int> Quirks { get; } = new();

    /// <summary>Index into the campaign's voice list, or -1.</summary>
    public int Voice { get; set; } = -1;

    /// <summary>The temperament has been drawn (at birth, or when the person first came into the world).</summary>
    public bool Tempered { get; set; }

    /// <summary>Index into the campaign's habit list of what they were last seen doing with a free stretch of day, or -1.</summary>
    public int Habit { get; set; } = -1;

    /// <summary>Day of that habit.</summary>
    public int HabitDay { get; set; } = -1;

    /// <summary>Dread, 0 to 100: how much others fear this person. Compared against the boldness of whoever might cross them.</summary>
    public int Dread { get; set; }

    /// <summary>Memories made since the temperament last took them in; each nudges the facets a little.</summary>
    public int Fresh { get; set; }

    public bool HasAim => Aim >= 0;

    /// <summary>The value of one facet, -100 to 100.</summary>
    public int FacetOf(Facet facet) => Facets[(int)facet];

    /// <summary>Adds a moment, keeping the most recent wedding under a house peace when other memories fill up.</summary>
    public void Remember(Memory memory)
    {
        if (memory.Kind == MemoryKind.MarriedUnderHousePeace)
        {
            int previous = Memories.FindIndex(item => item.Kind == MemoryKind.MarriedUnderHousePeace);
            if (previous >= 0)
            {
                if (previous >= Memories.Count - Fresh)
                    Fresh--;
                Memories.RemoveAt(previous);
            }
        }

        Memories.Add(memory);
        Fresh = Math.Min(Fresh + 1, MaxMemories);
        if (Memories.Count > MaxMemories)
        {
            int remove = Memories[0].Kind == MemoryKind.MarriedUnderHousePeace ? 1 : 0;
            // Retain only the latest personal oath during its term, even through a busy campaign.
            if (Memories[remove].Kind is MemoryKind.BattlePledgeKept or MemoryKind.BattlePledgeBroken
                && memory.Day - Memories[remove].Day < CampaignWorld.PledgeDays
                && Memories.FindLastIndex(m => m.Kind is MemoryKind.BattlePledgeKept or MemoryKind.BattlePledgeBroken) == remove)
            {
                remove++;
                if (Memories[remove].Kind == MemoryKind.MarriedUnderHousePeace)
                    remove++;
            }
            Memories.RemoveAt(remove);
        }
    }

    /// <summary>The most recent day the person remembers something of this kind with this other, or int.MinValue.</summary>
    public int LastWith(int other, MemoryKind kind)
    {
        for (int i = Memories.Count - 1; i >= 0; i--)
        {
            if (Memories[i].Other == other && Memories[i].Kind == kind)
            {
                return Memories[i].Day;
            }
        }

        return int.MinValue;
    }

    public void ClearAim()
    {
        Aim = -1;
        Target = -1;
        TargetPerson = -1;
        TargetFaction = -1;
    }
}

/// <summary>
/// A piece of talk going round: what it is about, who and where, the day it started, and how many regions away from
/// its origin it has been carried so far (it travels a region every couple of days until it dies down).
/// </summary>
public sealed class Rumour
{
    public Rumour(int id, int day, RumourKind kind, int subject, int other, int region, int faction, int line, int maxReach)
    {
        Id = id;
        Day = day;
        Kind = kind;
        Subject = subject;
        Other = other;
        Region = region;
        Faction = faction;
        Line = line;
        MaxReach = maxReach;
    }

    public int Id { get; }

    public int Day { get; }

    public RumourKind Kind { get; }

    /// <summary>The person it is about, or -1.</summary>
    public int Subject { get; }

    /// <summary>The other person in it, or -1.</summary>
    public int Other { get; }

    /// <summary>Where it happened (and where the talk started).</summary>
    public int Region { get; }

    /// <summary>The court it names, or -1.</summary>
    public int Faction { get; }

    /// <summary>Index into the campaign's rumour lines, or -1 when the content has none of this kind.</summary>
    public int Line { get; }

    /// <summary>Regions away from the origin it has reached: at most <see cref="MaxReach"/>, or one more where a traveller carried it.</summary>
    public int Reach { get; set; }

    /// <summary>How far it will go before it dies down: farther for greater news.</summary>
    public int MaxReach { get; }

    /// <summary>
    /// The regions where it is told, ascending. It reaches the regions next to them along the roads (and, less surely,
    /// over open country and sea), and travellers and marching armies carry it ahead of them.
    /// </summary>
    public List<int> Regions { get; } = new();

    /// <summary>Who planted it (a 계책), or -1 for talk that started by itself.</summary>
    public int Planter { get; internal set; } = -1;

    /// <summary>How readily it swells in the telling, 0 to 100: the farther from its origin, the more it is twisted.</summary>
    public int Swell { get; internal set; }

    /// <summary>The court a planted rumour works on (the one it sours or unsettles), or -1.</summary>
    public int Target { get; internal set; } = -1;

    /// <summary>The saved effect of a planted rumour, or the hardship index plus one for genuine relief news.</summary>
    public int Effect { get; set; }

    /// <summary>The hardship the supplies addressed, or -1 for older reports without cargo details.</summary>
    internal int ReliefHardship => Kind == RumourKind.ReliefDelivered && !Planted ? Effect - 1 : -1;

    internal void NoteReliefCargo(int hardship) => Effect = hardship + 1;

    /// <summary>Found out for a lie somewhere on its way: it dies at the end of the day.</summary>
    public bool Debunked { get; set; }

    /// <summary>Planted by someone rather than started by events.</summary>
    public bool Planted => Planter >= 0;

    /// <summary>Whether it is told in the region.</summary>
    public bool Knows(int region) => Regions.BinarySearch(region) >= 0;

    /// <summary>Starts telling it in the region; false when it was told there already.</summary>
    internal bool Tell(int region)
    {
        int at = Regions.BinarySearch(region);
        if (at >= 0)
        {
            return false;
        }

        Regions.Insert(~at, region);
        return true;
    }
}

/// <summary>One reason a person thinks well or ill of another, as the relations screen lists them.</summary>
public enum OpinionReason : byte
{
    /// <summary>What they lived through together: talk, battles, favours and slights, as the feeling stands.</summary>
    History,

    /// <summary>How their natures get on.</summary>
    Nature,

    /// <summary>Of the same people.</summary>
    Culture,

    /// <summary>Wed to each other.</summary>
    Spouse,

    /// <summary>Parent, child or sibling.</summary>
    Kin,

    /// <summary>Sworn kin.</summary>
    Sworn,

    /// <summary>The nemesis.</summary>
    Nemesis,

    /// <summary>Became fast friends once.</summary>
    Friendship,

    /// <summary>Fell out badly once.</summary>
    Quarrel,

    /// <summary>Lost a duel to them.</summary>
    Shamed,

    /// <summary>Beaten by them in battle.</summary>
    Beaten,

    /// <summary>Taken into their court.</summary>
    TakenIn,

    /// <summary>Turned away from their court.</summary>
    TurnedAway,

    /// <summary>Learned at their feet.</summary>
    Taught,

    /// <summary>The lord they serve, by how loyal they are.</summary>
    Lord,

    /// <summary>Fought side by side.</summary>
    Comrades,

    /// <summary>Judged the general by what they did with shared loot.</summary>
    Spoils,

    MemorialRite,
}

/// <summary>A reason and what it weighs.</summary>
public readonly record struct OpinionPart(OpinionReason Reason, int Value);

/// <summary>What one person is to another, as the relations screen names it (strongest bond first).</summary>
public enum BondKind : byte
{
    None,
    Spouse,
    Sworn,
    Kin,
    Lover,
    Mentor,
    Comrade,
    Friend,
    Nemesis,
    Rival,
}

/// <summary>Something a person said aloud when a thing they will remember happened: who, about whom, where, and the line.</summary>
public readonly record struct Remark(int Day, int Person, int Other, int Region, int Reaction);
