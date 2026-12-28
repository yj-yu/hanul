using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

public enum ArmyState
{
    /// <summary>Resting at a region.</summary>
    Idle,

    /// <summary>On a march link or passing through regions along its path.</summary>
    Marching,

    /// <summary>Frozen on the map until the battle it is in is resolved.</summary>
    InBattle,

    /// <summary>Wiped out; kept so ids stay stable and chronicles can name it.</summary>
    Destroyed,
}

/// <summary>A block of one unit type in an army: how many men stand in it now and how many it is meant to have.</summary>
/// <summary>
/// A block of one unit type in an army. <see cref="People"/> is the index of the people whose mercenary band
/// the block is (-1 for the faction's own soldiers); mercenaries are never refilled from a region's recruits.
/// <see cref="Veterans"/> of the men have lived through a battle: every survivor of a fought battle becomes one,
/// recruits never are, and they fight steadier (<see cref="Battle.Veterancy"/>).
/// </summary>
public readonly record struct ArmySquad(ContentId Unit, int Count, int Full, int People = -1, int Veterans = 0)
{
    public ArmySquad(ContentId unit, int count)
        : this(unit, count, count)
    {
    }

    /// <summary>The block with <paramref name="count"/> men left after losses; the veterans fall last on paper, so as many stay as fit.</summary>
    public ArmySquad Shrunk(int count) => this with { Count = count, Veterans = Math.Min(Veterans, count) };

    /// <summary>The block after a battle: every one of the <paramref name="survivors"/> is now a veteran.</summary>
    public ArmySquad Seasoned(int survivors) => this with { Count = survivors, Veterans = survivors };

    public bool Mercenary => People >= 0;
}

/// <summary>A faction on the campaign map: a culture's realm in the slice, a house or a court later.</summary>
public sealed class Faction
{
    public Faction(int index, ContentId culture, LocalizedText names)
    {
        Index = index;
        Culture = culture;
        Names = names;
    }

    public int Index { get; }

    public ContentId Culture { get; }

    public LocalizedText Names { get; }

    /// <summary>A minor lord's seat region index, or -1 for a culture's main court (which rules from the culture's capital).</summary>
    public int Seat { get; internal set; } = -1;

    /// <summary>True for a lesser lord or free city rather than a culture's main court.</summary>
    public bool Minor => Seat >= 0;

    /// <summary>Id of the person on the seat, or -1 while the court has nobody grown to take it.</summary>
    public int Ruler { get; set; } = -1;

    /// <summary>The treasury: regions pay in daily and recruiting pays out.</summary>
    public int Silver { get; set; }

    /// <summary>Ships waiting at the court's harbours; armies borrow them to cross the sea and bring them back ashore.</summary>
    public int Ships { get; set; }
}

/// <summary>
/// A general's army on the campaign map. It sits at a region (<see cref="Node"/>) or marches along the link from
/// <see cref="EdgeFrom"/> to <see cref="EdgeTo"/> with <see cref="Progress"/> map units covered. Food is counted in
/// days; morale and fatigue run 0..100 and carry into the battles the army fights.
/// </summary>
public sealed class Army
{
    public Army(int id, int faction, ContentId culture, List<ArmySquad> squads)
    {
        Id = id;
        Faction = faction;
        Culture = culture;
        Squads = squads;
    }

    public int Id { get; }

    /// <summary>Faction index, or -1 for a band outside every court; a captain who swears to a court brings their band with them.</summary>
    public int Faction { get; internal set; }

    public ContentId Culture { get; }

    /// <summary>True for a band outside every court: a captain's free band or outlaws.</summary>
    public bool Free => Faction < 0;

    /// <summary>Outlaws: they live off whatever land they stand in, fight everyone but other outlaws and take no contract.</summary>
    public bool Outlaw { get; set; }

    /// <summary>Faction a free band fights for under contract, or -1.</summary>
    public int Employer { get; set; } = -1;

    /// <summary>Campaign day the band's contract runs out.</summary>
    public int ContractUntil { get; set; }

    /// <summary>Silver an outlaw band has carried off; whoever scatters the band takes it.</summary>
    public int Loot { get; set; }

    /// <summary>Silver this army has carried off from town markets it raided, for the screens and the chronicle.</summary>
    public int Plundered { get; set; }

    /// <summary>푼 of plunder not yet a whole silver's worth, kept for the next hour's take.</summary>
    public int PlunderCarry { get; set; }

    /// <summary>Unit blocks in a fixed order; a battle lays them out and reports survivors in the same order.</summary>
    public List<ArmySquad> Squads { get; }

    /// <summary>Region index while resting or passing a region; -1 while on a link.</summary>
    public int Node { get; set; }

    public int EdgeFrom { get; set; } = -1;

    public int EdgeTo { get; set; } = -1;

    /// <summary>Map units covered along the current link, from <see cref="EdgeFrom"/>.</summary>
    public Fix64 Progress { get; set; }

    /// <summary>Regions still to reach, next first.</summary>
    public List<int> Path { get; } = new();

    public ArmyState State { get; set; }

    /// <summary>Days of food carried.</summary>
    public Fix64 Food { get; set; }

    public Fix64 Morale { get; set; }

    public Fix64 Fatigue { get; set; }

    /// <summary>Ships carrying the army while it is at sea; zero on land.</summary>
    public int Ships { get; set; }

    /// <summary>True while the army is afloat.</summary>
    public bool AtSea => Ships > 0;

    /// <summary>The court's own AI commands this army for its player, who handed it over (위임) and may take it back.</summary>
    public bool Delegated { get; set; }

    /// <summary>Ticks during which a beaten army cannot be engaged while it falls back.</summary>
    public int GraceTicks { get; set; }

    public int Battles { get; set; }

    public int Victories { get; set; }

    /// <summary>
    /// A levy raised from a region's recruits to defend it: it never marches, disbands back into recruits when beaten,
    /// and takes no reinforcements.
    /// </summary>
    public bool Militia { get; set; }

    /// <summary>Id of the hostile army this one follows wherever it goes, or -1; the march re-plans as the quarry moves.</summary>
    public int Pursuing { get; set; } = -1;

    /// <summary>True while the army strips the region it stands in instead of taking it.</summary>
    public bool Raiding { get; set; }

    /// <summary>Id of the person leading the army, or -1; the general's valour and command shape the battles it fights.</summary>
    public int General { get; set; } = -1;

    public bool IsAlive => State != ArmyState.Destroyed;

    public int Strength
    {
        get
        {
            int total = 0;
            for (int i = 0; i < Squads.Count; i++)
            {
                total += Squads[i].Count;
            }

            return total;
        }
    }

    /// <summary>Establishment strength: what the army would have with every block filled.</summary>
    public int FullStrength
    {
        get
        {
            int total = 0;
            for (int i = 0; i < Squads.Count; i++)
            {
                total += Squads[i].Full;
            }

            return total;
        }
    }
}

/// <summary>The current supply available to a unit if it camps in a region.</summary>
public readonly record struct ArmyCampSupply(int Region, bool IsLocal, Fix64 RationsAvailable);

/// <summary>Expected arrival and food charges along a fixed march, before any resupply.</summary>
public readonly record struct ArmyMarchForecast(int ArrivalTick, Fix64 RationsNeeded, int? FirstShortfallTick, Fix64 ArrivalFatigue);

/// <summary>Approach to the quarry's current destination and the earliest meeting there if it stays.</summary>
public readonly record struct ArmyPursuitForecast(ArmyMarchForecast? Chase, int ChaseRegion, int Rally,
    int? EarliestClash, ArmyMarchForecast? AdvanceToRally);

/// <summary>How long an army will rest, how much fatigue will remain, and when it might run out of food.</summary>
public readonly record struct ArmyCampRest(int UntilTick, Fix64 FatigueAfter, int? FirstShortfallTick);

public readonly record struct BattleWoundImpact(int Wounded, int MoraleLoss, int FatigueGain, int FatigueBefore);

public readonly record struct BattleRecoveryRest(int Hours, ArmyCampRest Camp, bool ReachesBaseline);

/// <summary>A short rest followed by a projected chase along the currently known retreat route.</summary>
public readonly record struct ArmyPursuitRestForecast(ArmyCampRest Rest, ArmyPursuitForecast? AfterRest);

/// <summary>Who holds a region now and how far an intruder has come toward taking it.</summary>
public sealed class RegionState
{
    /// <summary>Faction index, or -1 for an unclaimed region.</summary>
    public int Owner { get; set; } = -1;

    /// <summary>Days of food in store for armies that rest here.</summary>
    public int Food { get; set; }

    /// <summary>Men the region has raised and not yet sent to an army; grows daily while the region has an owner.</summary>
    public int Recruits { get; set; }

    /// <summary>Faction whose armies are taking the region, or -1.</summary>
    public int CapturingFaction { get; set; } = -1;

    public int CaptureTicks { get; set; }
}

/// <summary>Two hostile armies have met; the host runs the battle (live or headless) and reports a <see cref="BattleOutcome"/>.</summary>
public sealed record PendingBattle(int Id, int ArmyA, int ArmyB, int Region, int Tick);

/// <summary>
/// Result of a battle between the two armies of a <see cref="PendingBattle"/>: 0 means army A won, 1 army B, 2 a
/// draw; survivors are listed per squad in each army's squad order.
/// </summary>
public sealed record BattleOutcome(int Winner, IReadOnlyList<int> SurvivorsA, IReadOnlyList<int> SurvivorsB)
{
    public const int Draw = 2;
    public IReadOnlyList<BattleTechniquePractice> TechniquePractice { get; init; } = [];
    public IReadOnlyList<BattleTechniqueUse> TechniqueUses { get; init; } = [];
    public PledgeChoice? Pledge { get; init; }
    public IReadOnlyList<int> SevereWoundsA { get; init; } = [];
    public IReadOnlyList<int> SevereWoundsB { get; init; } = [];
}

/// <summary>One main commander's equipped technique and actual casts. Army uses campaign battle order, A then B.</summary>
public readonly record struct BattleTechniqueUse(int Army, string Skill, LocalizedText Names,
    int Casts, int EffectiveCasts, int DecisiveCasts)
{
    public BattleTechniqueProfile? Profile { get; init; }
    public BattleTechniqueEffects Effects { get; init; }

    /// <summary>A charge counter proves its value when a hit loses damage, even if earlier casts reached a formation.</summary>
    public bool HasRecordedImpact(GeneralSkillKind kind) =>
        kind == GeneralSkillKind.BreakCharge ? Effects.ChargeHitsWeakened > 0 : EffectiveCasts > 0;
}

/// <summary>Recorded effects summed over casts. A formation or person can be counted again on a later cast.</summary>
public readonly record struct BattleTechniqueEffects(int Formations, int SoldiersHit, int CommandersHit, int Treated,
    int SevereWoundsCleared, int Steadied, int WaveringCrossings, int RoutCrossings,
    int ChargeHitsWeakened = 0, int ChargeDamagePrevented = 0)
{
    internal static BattleTechniqueEffects Of(BattleTechniqueTally tally) =>
        new(tally.FormationsAffected, tally.SoldiersHit, tally.CommandersHit, tally.SoldiersTreated, tally.SevereWoundsCleared,
            tally.SteadiedFormations, tally.WaveringThresholdCrossings, tally.RoutThresholdCrossings,
            tally.ChargeHitsWeakened, tally.ChargeDamagePrevented);

    internal bool Fits(int effectiveCasts) => this == default || effectiveCasts > 0
        && Formations >= 0 && SoldiersHit >= 0 && CommandersHit >= 0 && Treated >= 0
        && SevereWoundsCleared >= 0 && SevereWoundsCleared <= Treated
        && Steadied >= 0 && WaveringCrossings >= 0 && RoutCrossings >= 0
        && (long)Steadied + WaveringCrossings + RoutCrossings <= Formations
        && ChargeHitsWeakened >= 0 && ChargeDamagePrevented >= ChargeHitsWeakened
        && (ChargeHitsWeakened > 0 || ChargeDamagePrevented == 0);
}

/// <summary>The technique values the commander actually carried into this battle.</summary>
public readonly record struct BattleTechniqueProfile(int Rank, int Power, int Duration, Fix64 Radius, int Cooldown, int Stamina,
    SkillFlourish Flourish)
{
    public static BattleTechniqueProfile Of(GeneralSkill skill) =>
        new(skill.Rank, skill.Power, skill.Duration, skill.Radius, skill.Cooldown, skill.Stamina, skill.Flourish);

    public GeneralSkill ApplyTo(GeneralSkill skill) => skill with
    {
        Rank = Rank, Power = Power, Duration = Duration, Radius = Radius,
        Cooldown = Cooldown, Stamina = Stamina, Flourish = Flourish,
    };
}

/// <summary>Eligible practice from the surviving commander of army A (0) or B (1).</summary>
public readonly record struct BattleTechniquePractice(int Army, string Skill, int Points)
{
    public const int MaxPoints = 2;
    public const int EffectiveCastsForMaxPoints = 3;
    public const int ChargeHitsForMaxPoints = 3;
}

public enum CampaignEventKind
{
    /// <summary>ArmyA put to sea from the region toward sea region Value on Amount ships.</summary>
    FleetSailed,

    /// <summary>ArmyA could not put to sea toward Value: the lane is shut or the court lacks the Amount ships it needs.</summary>
    FleetHeld,

    /// <summary>ArmyA came ashore at the region and its ships went home.</summary>
    FleetLanded,

    /// <summary>Fleets met at sea: ArmyA (of Faction) beat ArmyB, losing Value men to the loser's Amount.</summary>
    NavalBattle,

    /// <summary>A storm caught ArmyA at sea and drowned Amount men.</summary>
    Storm,

    /// <summary>The season or the age opened the sea region to fleets for the first time.</summary>
    SeaLaneOpened,

    /// <summary>The faction's navigators charted the waters around the sea region and Amount regions came out of the fog.</summary>
    SeaExplored,

    /// <summary>The faction set eyes on continent Value for the first time, at the region.</summary>
    ContinentSighted,

    /// <summary>The faction began trading with faction Value.</summary>
    TradeOpened,

    /// <summary>War, a lost harbour or a shut lane cut the faction's trade with faction Value.</summary>
    TradeCut,

    /// <summary>The court (Faction) raised a fleet, ArmyA, afloat on the sea region off one of its harbours.</summary>
    FleetRaised,

    BattleOpened,
    BattleResolved,
    RegionCaptured,
    ArmyDestroyed,
    ArmyStarving,

    /// <summary>A remnant too small to fight went into a friendly region and became recruits.</summary>
    ArmyDisbanded,

    /// <summary>A region's recruits took up arms against an intruder standing in it (ArmyA is the militia).</summary>
    MilitiaRaised,

    /// <summary>An army began carrying off the food and scattering the recruits of the region it stands in (ArmyA).</summary>
    RaidBegun,

    /// <summary>A raided region has nothing left to take (ArmyA is the raider).</summary>
    RegionPlundered,

    /// <summary>Army A marched its men into army B and was struck off.</summary>
    ArmyMerged,

    /// <summary>A drifter (CharacterA) entered the faction's service; CharacterB is the ruler who won them.</summary>
    CharacterRecruited,

    /// <summary>A drifter or prisoner (CharacterA) turned the faction's offer down.</summary>
    CharacterRefused,

    /// <summary>A courtier (CharacterA) walked out on the faction and took to the road.</summary>
    CharacterLeft,

    /// <summary>CharacterA took a post: general of ArmyA, governor of the region, or was relieved.</summary>
    CharacterAppointed,

    /// <summary>CharacterA and CharacterB married.</summary>
    Marriage,

    /// <summary>CharacterB turned down CharacterA's proposal.</summary>
    MarriageRefused,

    /// <summary>CharacterA was born to CharacterB.</summary>
    Birth,

    /// <summary>CharacterA turned sixteen and joined the court.</summary>
    ComingOfAge,

    /// <summary>CharacterA died of age or illness.</summary>
    CharacterDied,

    /// <summary>CharacterA fell leading ArmyA in battle.</summary>
    CharacterFell,

    /// <summary>CharacterA was taken prisoner by the faction.</summary>
    CharacterCaptured,

    /// <summary>CharacterA got away from a lost battle or a fallen region to the faction's seat.</summary>
    CharacterEscaped,

    /// <summary>The faction set its prisoner CharacterA free.</summary>
    CharacterReleased,

    /// <summary>The faction put its prisoner CharacterA to death.</summary>
    CharacterExecuted,

    /// <summary>CharacterA took the faction's seat after CharacterB.</summary>
    RulerSucceeded,

    /// <summary>A faction hired a people's mercenary band into an army (People names the people).</summary>
    BandHired,

    /// <summary>A faction sent a mercenary band away.</summary>
    BandDismissed,

    /// <summary>A mercenary band died to the last; its people remember the faction it fell for.</summary>
    BandFell,

    /// <summary>The ruler (CharacterB) named CharacterA heir to the seat.</summary>
    HeirNamed,

    /// <summary>A marriage between the faction's court and another (Value) bought them a truce.</summary>
    TruceSigned,

    /// <summary>The house of CharacterA rose to the rank in Value.</summary>
    HouseRose,

    /// <summary>CharacterA came by item Value: loot after a victory or a find in a captured vault.</summary>
    ItemFound,

    /// <summary>CharacterB gave item Value to CharacterA.</summary>
    ItemGiven,

    /// <summary>CharacterA took item Value from the beaten CharacterB.</summary>
    ItemTaken,

    /// <summary>CharacterA inherited item Value from the late CharacterB.</summary>
    ItemInherited,

    /// <summary>The faction declared war on faction Value.</summary>
    WarDeclared,

    /// <summary>The faction offered faction Value peace, with Amount silver.</summary>
    PeaceOffered,

    /// <summary>The faction and faction Value made peace; Amount silver changed hands.</summary>
    PeaceMade,

    /// <summary>The faction proposed an alliance to faction Value.</summary>
    AllianceOffered,

    /// <summary>The faction and faction Value swore a pact.</summary>
    AllianceFormed,

    /// <summary>The faction walked out on its pact with faction Value.</summary>
    AllianceBroken,

    /// <summary>The faction sent faction Value a gift of Amount silver.</summary>
    GiftSent,

    /// <summary>The faction offered prisoner CharacterA back to faction Value for Amount silver.</summary>
    RansomOffered,

    /// <summary>The faction paid faction Value Amount silver for CharacterA.</summary>
    RansomPaid,

    /// <summary>The faction turned down faction Value's offer (Amount is the DiplomaticAction).</summary>
    OfferRefused,

    /// <summary>Faction Value's offer to the faction went unanswered (Amount is the DiplomaticAction).</summary>
    OfferLapsed,

    /// <summary>A band of Amount outlaws (ArmyA) gathered in the region.</summary>
    OutlawsGathered,

    /// <summary>The outlaws of ArmyA were wiped out by ArmyB; CharacterA (or the faction when there is none) took Amount silver in loot and bounty.</summary>
    OutlawsScattered,

    /// <summary>CharacterA raised a band (ArmyA) of Amount men in the region.</summary>
    BandRaised,

    /// <summary>CharacterA took Amount more men into their band (ArmyA) in the region.</summary>
    BandGrew,

    /// <summary>CharacterA's band (ArmyA) took the faction's contract for Value days at Amount silver a day.</summary>
    ContractSigned,

    /// <summary>CharacterA's band (ArmyA) left the faction's service; Value is the <see cref="ContractEnd"/>.</summary>
    ContractEnded,

    /// <summary>Amount unpaid men walked out of ArmyA, the band of CharacterA.</summary>
    Deserted,

    /// <summary>The faction paid CharacterB Amount silver on the field to let its beaten general CharacterA go.</summary>
    FieldRansom,

    /// <summary>CharacterA swore to the faction before its ruler CharacterB; ArmyA is the band they brought, or -1.</summary>
    EnteredService,

    /// <summary>A court posted an errand (Faction, Region; Value the kind, Amount the silver offered, ArmyA the target band of a hunt).</summary>
    MissionPosted,

    /// <summary>Somebody took an errand (CharacterA; Value the kind).</summary>
    MissionTaken,

    /// <summary>An errand was carried out (CharacterA; Value the kind, Amount the silver paid).</summary>
    MissionDone,

    /// <summary>An errand lapsed or was given up (CharacterA; Value the kind).</summary>
    MissionFailed,

    /// <summary>An errand became moot (Value the kind; CharacterA whoever held it, or -1).</summary>
    MissionWithdrawn,

    /// <summary>Merit raised somebody to a new court rank (CharacterA; Value the rank).</summary>
    Promoted,

    /// <summary>A court granted a region in fief (CharacterA the holder, CharacterB the ruler).</summary>
    FiefGranted,

    /// <summary>A fief left its holder (CharacterA; Value a <see cref="People.FiefLoss"/>).</summary>
    FiefLost,

    /// <summary>A fief passed to kin (CharacterA the heir, CharacterB the late holder).</summary>
    FiefInherited,

    /// <summary>CharacterA began a plot (Value the <see cref="People.SchemeKind"/>) against CharacterB, or court Amount for a network, or for region Amount.</summary>
    SchemeStarted,

    /// <summary>CharacterA's plot (Value the kind) against CharacterB worked; Amount the court or region where it applies.</summary>
    SchemeSucceeded,

    /// <summary>CharacterA's plot (Value the kind) came to nothing without being found out.</summary>
    SchemeFailed,

    /// <summary>CharacterA's plot (Value the kind) against CharacterB was found out.</summary>
    SchemeExposed,

    /// <summary>CharacterA was murdered; who did it is a secret.</summary>
    Murdered,

    /// <summary>The faction's spymaster (CharacterB) uncovered a secret (Value the <see cref="People.SecretKind"/>, Amount its id) of CharacterA.</summary>
    SecretUncovered,

    /// <summary>A secret of CharacterA (Value the kind, Amount what it was about) came out; CharacterB told it, or -1.</summary>
    SecretExposed,

    /// <summary>CharacterA called in a hook on CharacterB (Value the <see cref="People.HookDemand"/>).</summary>
    HookUsed,

    /// <summary>CharacterA's mind broke under stress (Value the affliction gained, 0 for none).</summary>
    StressBreak,

    /// <summary>CharacterA (or the faction, when -1) gained a claim (Value the <see cref="People.ClaimKind"/>) on the region, or on a seat.</summary>
    ClaimGained,

    /// <summary>The faction went to war against faction Value over its claim on the region (CharacterA the claimant, or -1 for the court's own).</summary>
    ClaimPressed,

    /// <summary>The faction took the region it claimed from faction Value and the war ended (CharacterA the claimant, or -1).</summary>
    ClaimWon,

    /// <summary>The faction made CharacterA its spymaster.</summary>
    SpymasterAppointed,

    /// <summary>A faction rose at court (CharacterA its leader, CharacterB its claimant; Value the <see cref="People.CourtFactionKind"/>).</summary>
    FactionFormed,

    /// <summary>A faction (Amount its id; CharacterA its leader, CharacterB its claimant, Value its kind) put its demand to the ruler.</summary>
    FactionDemand,

    /// <summary>The ruler (CharacterB) answered the faction led by CharacterA: Value 1 gave way, 0 refused; Amount the kind.</summary>
    FactionAnswered,

    /// <summary>The faction led by CharacterA rose against the ruler CharacterB: Value 1 it won, 0 it was broken; Amount the kind.</summary>
    Revolt,

    /// <summary>The house headed by CharacterA took a step (Amount the level) on legacy track Value.</summary>
    LegacyUnlocked,

    /// <summary>A court event (Value its index in <see cref="CampaignWorld.CourtEventDefs"/>, Amount the pending id) befell CharacterA, with CharacterB.</summary>
    CourtEventFired,

    /// <summary>CharacterA answered a court event with option Value (Amount the event's index).</summary>
    CourtEventChosen,
    /// <summary>A court began raising a building (Value) in the region; Amount is the silver paid.</summary>
    BuildingStarted,

    /// <summary>A building (Value) stands finished in the region.</summary>
    BuildingCompleted,

    /// <summary>The region grew to development level Value.</summary>
    RegionDeveloped,

    /// <summary>The court learned the doctrine Value.</summary>
    DoctrineLearned,

    /// <summary>The court proclaimed the edict Value.</summary>
    EdictEnacted,

    /// <summary>The court revoked the edict Value.</summary>
    EdictRevoked,

    /// <summary>The court could not pay for the edict Value and it lapsed.</summary>
    EdictLapsed,

    /// <summary>The court set its tax to the level Value.</summary>
    TaxChanged,

    /// <summary>The affair Value came before the court; Amount is the pending affair's id.</summary>
    AffairRaised,

    /// <summary>The court answered the affair Value; Amount is the option, plus 100 when the answer went wrong.</summary>
    AffairAnswered,

    /// <summary>Rebels rose in the region (ArmyA is their band, Amount its men).</summary>
    RebelsRose,

    /// <summary>The region threw off the court Value and went over to Faction, the court of its own people.</summary>
    RegionDefected,

    /// <summary>Faction won the campaign; Value is the <see cref="VictoryKind"/>.</summary>
    VictoryWon,

    /// <summary>The court could not pay its soldiers (Amount is the silver short); morale falls and men walk home until it can.</summary>
    WagesUnpaid,

    /// <summary>The court raised a new army (ArmyA) of Amount men in the region.</summary>
    ArmyRaised,

    /// <summary>CharacterA took to the hills at the region as chief of the outlaw band ArmyA, Amount men strong.</summary>
    TurnedOutlaw,

    /// <summary>The faction pardoned the outlaw chief CharacterA before its ruler CharacterB for Amount silver; the band ArmyA is the court's now.</summary>
    Pardoned,

    /// <summary>The court paid Amount silver to finish the building Value in the region by the next day.</summary>
    BuildingHurried,
    /// <summary>CharacterA took a lasting wound (Value, a <see cref="People.Scar"/>) in the battle at the region.</summary>
    Scarred,

    /// <summary>CharacterA earned a battle mark (Value, a <see cref="People.BattleMark"/>) at the region.</summary>
    MarkEarned,

    /// <summary>Faction will hold a tournament at its seat (the region) on day Value for a purse of Amount silver.</summary>
    TournamentAnnounced,

    /// <summary>Faction held a tournament at the region: CharacterA won Amount silver over CharacterB among Value entrants.</summary>
    TournamentHeld,

    /// <summary>Faction called off its tournament at the region; its treasury or its ruler failed it.</summary>
    TournamentCancelled,

    /// <summary>The storyteller broke a long calm at the faction's court: outlaws ArmyA (Amount strong) rose in the region at tension Value.</summary>
    CalmBroken,

    /// <summary>CharacterA, beaten twice running by CharacterB, swore them their nemesis at the region.</summary>
    NemesisSworn,

    /// <summary>CharacterA beat their nemesis CharacterB at last, at the region.</summary>
    NemesisAvenged,

    /// <summary>CharacterA's nemesis CharacterB is dead; the feud is over.</summary>
    NemesisGone,

    /// <summary>CharacterA joined the company of the hero CharacterB at the region for Amount silver.</summary>
    CompanionJoined,

    /// <summary>CharacterA would not ride with the hero CharacterB.</summary>
    CompanionRefused,

    /// <summary>CharacterA left the company of the hero CharacterB at the region (Value a <see cref="CompanionParting"/>).</summary>
    CompanionLeft,

    /// <summary>The court set the region's focus to Value (an index into the focus list, -1 for none).</summary>
    FocusSet,

    /// <summary>The lone rider CharacterA arrived at the region.</summary>
    Arrived,

    /// <summary>The hero CharacterA and their companion CharacterB swore kinship at the region.</summary>
    SwornKinship,

    /// <summary>CharacterA and CharacterB were born twins to the mother (People is her id).</summary>
    TwinsBorn,

    /// <summary>CharacterA was born with the rare blood trait Value (an index into the blood trait list).</summary>
    BloodTraitBorn,

    /// <summary>The watch of Faction caught CharacterA at the region: Amount silver fined, Value days in the lockup.</summary>
    Arrested,

    /// <summary>CharacterA founded a venture (Value its id) at the region.</summary>
    VentureFounded,

    /// <summary>The venture Value of CharacterA closed at the region: its owner died with no heir to take it, or sold it.</summary>
    VentureClosed,

    /// <summary>An encounter (Value an index into the encounter list) opened for CharacterA at the region, CharacterB playing the other part.</summary>
    EncounterOpened,

    /// <summary>CharacterA lay down for Amount hours in the region; Value 1 under a roof, 0 rough.</summary>
    Slept,

    /// <summary>CharacterA dropped from exhaustion and sleeps Amount hours where they fell.</summary>
    Collapsed,

    /// <summary>CharacterA woke; Value is the fatigue left.</summary>
    WokeUp,

    /// <summary>CharacterA paid an inn for Amount nights.</summary>
    Lodged,

    /// <summary>CharacterA ate well for Amount silver.</summary>
    Dined,

    /// <summary>Someone went through sleeping CharacterA's things and took Amount silver.</summary>
    Robbed,

    /// <summary>CharacterA found site Value in the region (Amount renown).</summary>
    SiteFound,

    /// <summary>CharacterA heard of site Value in the region.</summary>
    SiteRumoured,

    /// <summary>CharacterA visited site Value and took its blessing.</summary>
    SiteVisited,

    /// <summary>A step of CharacterA's delve of site Value came to Amount (a <see cref="People.DelveOutcome"/>).</summary>
    DelveStep,

    /// <summary>CharacterA took the delve of site Value to its heart, bringing out Amount silver.</summary>
    SiteCleared,

    /// <summary>CharacterA set foot on continent Value for the first time, in the region.</summary>
    Landfall,

    /// <summary>CharacterA earned feat Value (Amount renown).</summary>
    FeatEarned,

    /// <summary>CharacterA studied chart item Value.</summary>
    ChartStudied,

    /// <summary>CharacterA hired a guide in the region for Amount silver.</summary>
    GuideHired,

    /// <summary>CharacterA searched the region and found Amount sites.</summary>
    Searched,

    /// <summary>CharacterA finished a legendary quest for the court (Faction) and was given the item Value; Amount silver instead when the prize was already in the world (Value -1).</summary>
    LegendWon,

    /// <summary>A manor (Value) was laid out in the region; CharacterA is its lord.</summary>
    ManorFounded,

    /// <summary>A building of estate index Value finished in manor Amount.</summary>
    EstateBuilt,

    /// <summary>Commoner Amount came to live in manor Value.</summary>
    CommonerArrived,

    /// <summary>Commoner Amount gave up and left manor Value.</summary>
    CommonerLeft,

    /// <summary>Commoner Amount of manor Value died of old age.</summary>
    CommonerDied,

    /// <summary>A commoner of manor Value was raised into the court as CharacterA by their lord CharacterB.</summary>
    CommonerPromoted,

    /// <summary>Manor Value sent Amount men to war, into army ArmyA (or the region's levy when -1).</summary>
    ManorMustered,

    /// <summary>Manor Value was sacked when the region fell to Faction.</summary>
    ManorSacked,

    /// <summary>CharacterA inherited the holding (manor Value) of CharacterB.</summary>
    ManorInherited,

    /// <summary>CharacterA took up aim Value (an index into the aim list), bound for region Amount (-1: none), after CharacterB (-1: nobody).</summary>
    AimTaken,

    /// <summary>CharacterA saw aim Value through, in the region.</summary>
    AimFulfilled,

    /// <summary>CharacterA gave aim Value up as out of reach.</summary>
    AimAbandoned,

    /// <summary>CharacterA offered themselves at the seat of the court (Faction, ruled by CharacterB); Value 1 taken in, 0 turned away.</summary>
    SoughtService,

    /// <summary>CharacterA and CharacterB sat down together in the region and had talk Value (an index into the talk list, -1: none); feelings moved by Amount.</summary>
    SoulsMet,

    /// <summary>CharacterA beat CharacterB in a duel in the region; Value 1 when the loser carries a scar; Amount is the talk had.</summary>
    Duelled,

    /// <summary>A newcomer, CharacterA, came down onto the roads in the region.</summary>
    WandererAppeared,

    /// <summary>CharacterA swore the oath Value (an index into the oath list); CharacterB the nemesis named, Amount the target (person or region).</summary>
    OathSworn,

    /// <summary>CharacterA kept the oath Value.</summary>
    OathKept,

    /// <summary>CharacterA broke the oath Value when its days ran out.</summary>
    OathBroken,

    /// <summary>CharacterA was released from the vengeance Value: the nemesis CharacterB died first.</summary>
    OathReleased,

    /// <summary>Faction kept festival Value (an index into the festival list) at its seat, the region, spending Amount silver.</summary>
    FestivalKept,

    /// <summary>CharacterA won the contest of festival Value at Faction's seat, the region, over CharacterB, for Amount silver.</summary>
    FestivalContestWon,

    /// <summary>Month Value began for the played hero CharacterA, whose plan was carried out Amount times in the month before.</summary>
    MonthBegan,

    /// <summary>Monster Amount (of kind Value, an index into the monster list) settled in the region.</summary>
    MonsterAppeared,

    /// <summary>Monster Amount (kind Value) was killed in the region by CharacterA (or ArmyA of Faction); CharacterA took ArmyB silver in bounty.</summary>
    MonsterSlain,

    /// <summary>CharacterA hunted monster Amount (kind Value) in the region and was driven off; the beast is wounded.</summary>
    MonsterHuntFailed,

    /// <summary>Monster Amount (kind Value) left the region of its own accord.</summary>
    MonsterLeft,

    /// <summary>Faction's ruler CharacterA threw feast Value (an index into the feast list) for Amount silver; CharacterB took the seat of honour (or -1).</summary>
    FeastHeld,

    /// <summary>CharacterA was passed over for the seat of honour at feast Value in favour of CharacterB and lost Amount loyalty.</summary>
    FeastSnubbed,

    /// <summary>The host CharacterA raised the toast of feast Value; Amount 1 when it moved the hall, 0 when it fell flat.</summary>
    FeastToast,

    /// <summary>Incident Value (an index into the feast incident list) befell guest CharacterA at the feast of host CharacterB; Amount silver gained or lost.</summary>
    FeastIncident,

    /// <summary>CharacterA's hunger crossed the hungry line (Value 1) or the starving line (Value 2).</summary>
    Hungry,

    /// <summary>CharacterA's fatigue crossed the weary line (Value 1) or is a step from collapse (Value 2).</summary>
    Weary,

    /// <summary>Companion CharacterA told hero CharacterB of their past, story Value (an index into the story list).</summary>
    StoryTold,

    /// <summary>Hero CharacterB helped companion CharacterA with story Value and saw it through, spending Amount silver.</summary>
    StoryKept,

    /// <summary>Hero CharacterB helped companion CharacterA with story Value and fell short, spending Amount silver.</summary>
    StoryFailed,

    /// <summary>Hero CharacterB turned away from companion CharacterA's story Value; Amount 1 when the companion left.</summary>
    StorySpurned,

    /// <summary>CharacterA beat card player Value (an index into the card player list) at the tavern and took Amount silver.</summary>
    CardsWon,

    /// <summary>CharacterA lost to card player Value at the tavern and paid Amount silver.</summary>
    CardsLost,

    /// <summary>CharacterA and card player Value split the rounds at the tavern; the stakes went back.</summary>
    CardsDrawn,

    /// <summary>The town of the region grew to tier rank Value.</summary>
    CityTierRose,

    /// <summary>The town of the region shrank to tier rank Value.</summary>
    CityTierFell,

    /// <summary>The town of the region went hungry: its people had Value per mille of the grain they need.</summary>
    CityFamine,

    /// <summary>The guild Value (an index into the guild list) formed in the town of the region.</summary>
    CityGuildFormed,

    /// <summary>The guild Value of the region's town broke up.</summary>
    CityGuildDissolved,

    /// <summary>A work in the region's town was finished: Value is the workshop or district index, Amount 0 a district, 1 a new workshop, 2 a level.</summary>
    CityWorkDone,

    /// <summary>Hero CharacterA packed Amount meals of road food in region Region: before setting out for region Value, or by hand when Value is -1.</summary>
    Packed,

    /// <summary>Hero CharacterA made camp on the road for Amount hours (Value 1 when a fire and food made it a fair night, 0 when they lay down hungry).</summary>
    Camped,

    /// <summary>Faction posted wanted notice Value (an index into the notice list) on outlaw chief CharacterA of band ArmyA, offering Amount silver.</summary>
    WantedPosted,

    /// <summary>CharacterA scattered wanted chief CharacterB's band and took Amount silver from Faction's notice Value.</summary>
    WantedClaimed,

    /// <summary>Faction's notice Value on CharacterA came down: Amount 0 when its days ran out, 1 when the chief died, was taken or lost the band.</summary>
    WantedLapsed,

    /// <summary>CharacterA rode out as an officer of army ArmyA beside its general CharacterB; Value 1 when called, 0 when they volunteered.</summary>
    OfficerJoined,

    /// <summary>CharacterA stopped riding with army ArmyA (general CharacterB); Value is the <see cref="OfficerParting"/>.</summary>
    OfficerLeft,

    /// <summary>The year's harvest in the region's town came in at Value percent of a fair one (told when lean or rich).</summary>
    CityHarvest,

    /// <summary>The region's town became famed for specialty Value (an index into the specialty list).</summary>
    CitySpecialtyFamed,

    /// <summary>Merchant house Value was founded in the region's town.</summary>
    MerchantHouseFounded,

    /// <summary>Merchant house Value of the region's town went under.</summary>
    MerchantHouseFailed,

    /// <summary>Merchant house Value of the region's town let Amount units of grain it held back onto the market.</summary>
    HoardReleased,

    /// <summary>The governor of the region seized the Amount units of grain merchant house Value held back.</summary>
    HoardSeized,

    /// <summary>Pirates took the ships on the sea road from the region's harbour to region Value: Amount silver of goods lost.</summary>
    SeaRaided,

    /// <summary>Market shock Value (an index into the shock list) struck the region's town.</summary>
    CityShock,

    /// <summary>CharacterA bought horse ArmyA of line Value (an index into the horse lines) for Amount silver.</summary>
    HorseBought,

    /// <summary>A foal ArmyA of line Value was born in CharacterA's stable; Amount is its worth (speed and half the stamina).</summary>
    FoalBorn,

    /// <summary>CharacterA rode horse ArmyA in Faction's race at its seat and came in place Value, taking Amount silver.</summary>
    HorseRaceRun,

    /// <summary>CharacterA heard fortune Value (an index into the fortunes) from the teller of the region; it holds Amount days.</summary>
    FortuneTold,

    /// <summary>Hero CharacterA bought a house in region Region for Amount silver; it is their home from now on.</summary>
    HomeBought,

    /// <summary>CharacterA took up the story of the dead hero CharacterB: they are the played hero now; Amount companions came with the story.</summary>
    HeirSucceeded,

    /// <summary>The played hero CharacterA died with nobody to take up their story; the line ends.</summary>
    HeroLineEnded,

    /// <summary>CharacterA staked Amount silver on runner Value of Faction's next race.</summary>
    RaceBetPlaced,

    /// <summary>CharacterA's runner Value won Faction's race and the bet paid Amount silver.</summary>
    RaceBetWon,

    /// <summary>CharacterA's runner Value lost Faction's race and the Amount silver staked with it.</summary>
    RaceBetLost,

    /// <summary>Faction's ruler CharacterA rode out after quarry Value (an index into the quarries) with Amount riders.</summary>
    RoyalHuntHeld,

    /// <summary>CharacterA brought down quarry Value at host CharacterB's hunt and was given Amount silver.</summary>
    HuntQuarryTaken,

    /// <summary>CharacterA came off worst at host CharacterB's hunt of quarry Value and took Amount stress.</summary>
    HuntAccident,

    /// <summary>A beat of the saga (Value an index into the saga beats) happened to Faction (-1 for none) and hero CharacterA at the region.</summary>
    SagaBeat,

    /// <summary>Faction, or hero CharacterA when Faction is -1, found lore Value (an index into the codex) at the region.</summary>
    LoreFound,

    /// <summary>The court Faction (or hero CharacterA) answered saga beat Value with option Amount.</summary>
    SagaChosen,

    /// <summary>The court seated CharacterA in council seat Value.</summary>
    MinisterAppointed,

    /// <summary>The court sent CharacterA from council seat Value.</summary>
    MinisterDismissed,

    /// <summary>The court began reforming toward law Value, with council support Amount.</summary>
    ReformBegun,

    /// <summary>Law Value came into force in place of law Amount (or -1).</summary>
    LawEnacted,

    /// <summary>The court gave up its reform toward law Value.</summary>
    ReformAbandoned,

    /// <summary>Estate Value of the court fell into unrest, its approval down to Amount.</summary>
    BlocUnrest,

    /// <summary>A hero enrolled at a training hall: Value the hall, Amount the course's days.</summary>
    TrainingBegun,

    /// <summary>A hero finished a course: Value the hall, Amount the points gained.</summary>
    TrainingCompleted,

    /// <summary>A hero left a course unfinished: Value the hall.</summary>
    TrainingAbandoned,

    /// <summary>Played hero CharacterA named CharacterB to take up their story after them.</summary>
    SuccessorNamed,

    /// <summary>Hero CharacterA came by a piece of treasure map Value; Amount the pieces they now hold (ArmyA 1 when bought).</summary>
    MapPieceFound,

    /// <summary>Hero CharacterA dug up treasure Value at the region: Amount the silver, ArmyB the item (or -1).</summary>
    TreasureDug,

    /// <summary>Hero CharacterA beat the master of hall Value and took the signboard: ArmyA their score, ArmyB the master's, Amount the purse.</summary>
    HallChallengeWon,

    /// <summary>Hero CharacterA lost to the master of hall Value: ArmyA their score, ArmyB the master's.</summary>
    HallChallengeLost,

    /// <summary>Hero CharacterA won a treasure-map piece of treasure Value at cards from player ArmyA (an index into the card players); ArmyB 1 when the piece was staked, 0 when thrown in on top of silver.</summary>
    MapPieceWonAtCards,

    /// <summary>Hero CharacterA lost a staked piece of treasure Value's map at cards to player ArmyA; Amount the pieces left.</summary>
    MapPieceLostAtCards,

    /// <summary>Faction took the region's town and sacked it: Value per mille of its market carried off, Amount silver from its coffer.</summary>
    CitySacked,

    /// <summary>Hero CharacterA met danger Amount of the kind of way Value on the road out of the region.</summary>
    WildDanger,

    /// <summary>Hero CharacterA warded off danger Amount of way Value.</summary>
    WildDangerWarded,

    /// <summary>Hero CharacterA brought down beast Amount of way Value.</summary>
    WildHunted,

    /// <summary>Hero CharacterA hunted beast Amount of way Value and missed it.</summary>
    WildHuntFailed,

    /// <summary>Hero CharacterA gathered Amount (a gather index, -1 a battle's leavings) on way Value.</summary>
    WildGathered,

    /// <summary>Hero CharacterA let the spirit beast Amount of way Value go and was blessed by it.</summary>
    WildSpiritSpared,

    /// <summary>The spirit beast Amount of way Value slipped away from hero CharacterA.</summary>
    WildSpiritFled,

    /// <summary>Hero CharacterA sold Value units of catch at the region's market for Amount silver.</summary>
    CatchSold,

    /// <summary>Hero CharacterA dealt (act Amount, a PasserAct) with traveller Value on the road; People the silver that changed hands.</summary>
    PasserMet,

    /// <summary>Hero CharacterA heard news from traveller CharacterB: Amount 0 bandits, 1 a spirit beast, 2 game, 3 a highway, 4 nothing; Value the way it is about.</summary>
    PasserNews,

    /// <summary>Hero CharacterA saw caravan Value safe into the region and was paid Amount silver.</summary>
    EscortPaid,

    /// <summary>Bandits of way Value (strength Amount) barred hero CharacterA's road.</summary>
    BanditsBarred,

    /// <summary>Hero CharacterA paid the bandits of way Value a toll of Amount silver.</summary>
    BanditsPaid,

    /// <summary>Hero CharacterA broke the bandit camp of way Value and took Amount silver of its loot.</summary>
    BanditsBroken,

    /// <summary>The bandits of way Value beat hero CharacterA and took Amount silver.</summary>
    BanditsBeatHero,

    /// <summary>Hero CharacterA slipped past the bandits of way Value.</summary>
    BanditsSlipped,

    /// <summary>Bandits made camp on way Value (gang Amount).</summary>
    BanditsCamped,

    /// <summary>The bandit camp of way Value broke up (Amount 0 starved, 1 scattered by a column on the march).</summary>
    BanditsGone,

    /// <summary>The traffic hardened way Value into a highway.</summary>
    HighwayLaid,

    /// <summary>The wilds took the highway of way Value back.</summary>
    HighwayLost,

    /// <summary>Faction set the toll of its gate on way Value to Amount (0 lifted it).</summary>
    TollSet,

    /// <summary>Hero CharacterA paid Amount silver at faction's toll gate on way Value.</summary>
    TollPaid,

    /// <summary>Faction put up Amount silver for whoever breaks the bandit camp of way Value.</summary>
    RewardPosted,

    /// <summary>CharacterA (not the player's hero) broke the bandit camp of way Value and took Amount silver with the reward.</summary>
    BanditsHunted,

    /// <summary>CharacterA went after the bandits of way Value and was beaten off.</summary>
    BanditsRepelled,

    /// <summary>Faction, at war and short of silver, borrowed Amount silver from merchant house Value of the region's town.</summary>
    WarLoanTaken,

    /// <summary>Faction paid off its war loan to merchant house Value of the region's town.</summary>
    WarLoanRepaid,

    /// <summary>Faction's war loan from merchant house Value of the region's town was lost: its term ran out, or the town changed hands.</summary>
    WarLoanBroken,

    /// <summary>Ruler CharacterA of Faction vowed ambition Value (an index of the ambitions), against court Amount (-1 for none).</summary>
    AmbitionVowed,

    /// <summary>Ruler CharacterA of Faction kept ambition Value.</summary>
    AmbitionKept,

    /// <summary>Ruler CharacterA of Faction let ambition Value fail.</summary>
    AmbitionFailed,

    /// <summary>Played hero CharacterA spent the evening at home with Amount of their family.</summary>
    FamilyEvening,

    /// <summary>Hero CharacterA's spouse CharacterB moved into the house bought in the region.</summary>
    FamilyMovedIn,

    /// <summary>The hero drilled their band for a day; Amount green men became veterans.</summary>
    Drilled,

    /// <summary>Army ArmyA walked off a fought field: Amount of its survivors were green and are veterans now (CharacterA its general, if any).</summary>
    Seasoned,

    /// <summary>Hero CharacterA bought a fighting cock of line Value: ArmyA the bird's id, Amount the price.</summary>
    RoosterBought,

    /// <summary>Hero CharacterA's bird ArmyA (line Value) beat the cockpit's champion: Amount the silver won, ArmyB the champion's score.</summary>
    CockfightWon,

    /// <summary>Hero CharacterA's bird ArmyA (line Value) lost to the cockpit's champion: Amount the stake lost, ArmyB the champion's score.</summary>
    CockfightLost,

    /// <summary>Hero CharacterA's bird ArmyA (line Value) died of its wounds after a fight; Amount its wins.</summary>
    RoosterDied,

    /// <summary>CharacterA of Faction won perk Amount of lifestyle Value.</summary>
    PerkWon,

    /// <summary>Hero CharacterA held camp game Value for army ArmyA: Amount the morale it gave back, ArmyB the fatigue it lifted.</summary>
    CampGameHeld,

    /// <summary>Hero CharacterA's poem on theme Value won the gathering of court Faction: ArmyA their score, ArmyB the court poets', Amount the purse.</summary>
    PoemWon,

    /// <summary>Hero CharacterA's poem on theme Value lost at the gathering of court Faction: ArmyA their score, ArmyB the court poets'.</summary>
    PoemLost,

    /// <summary>The court's priests won the region over to faith Value from faith Amount.</summary>
    RegionConverted,

    /// <summary>Heresy Value broke out of its faith, turning Amount regions; ruler CharacterA (of Faction) took it up, or -1.</summary>
    HeresyOutbreak,

    /// <summary>CharacterA became the head of faith Value.</summary>
    HeadOfFaith,

    /// <summary>CharacterB, head of faith Value, cast out ruler CharacterA of Faction.</summary>
    Excommunicated,

    /// <summary>Ruler CharacterA of Faction atoned and was taken back into faith Value.</summary>
    Atoned,

    /// <summary>Ruler CharacterA of Faction took up faith Value, leaving faith Amount.</summary>
    FaithAdopted,

    /// <summary>The court called a holy war of faith Value on the region, held by court Amount.</summary>
    HolyWarCalled,

    /// <summary>Ruler CharacterA set out on pilgrimage to the region, a holy site of faith Value.</summary>
    PilgrimageBegun,

    /// <summary>CharacterA finished a pilgrimage at the region (a holy site of faith Value), gaining Amount piety.</summary>
    PilgrimageDone,

    /// <summary>The ruler CharacterA held a great rite of faith Value, gaining Amount piety.</summary>
    GreatRite,

    /// <summary>Ruler CharacterA of Faction took up tradition Value (an index of TraditionList), spending Amount renown.</summary>
    TraditionAdopted,

    /// <summary>Faction let tradition Value go.</summary>
    TraditionDropped,

    /// <summary>Faction entered age Value (an index of AgeList) and may keep more traditions.</summary>
    AgeReached,

    /// <summary>Faction came to accept culture Value (an index read by CultureAt) as its own.</summary>
    CultureAccepted,

    /// <summary>Hero CharacterA's birds hatched chick ArmyA of line Value: ArmyB its cap, Amount the generations of winners behind it.</summary>
    RoosterHatched,

    /// <summary>Faction pressed terms on Value: Amount the silver asked (0 when the region is asked), CharacterA the region asked or -1.</summary>
    TermsDemanded,

    /// <summary>Faction paid Value Amount silver in tribute to end the war.</summary>
    TributePaid,

    /// <summary>Value gave the region up to Faction to end the war.</summary>
    RegionCeded,

    /// <summary>Faction brought ArmyA's sorcery circle (Value 0) or beasts (Value 1) up to strength for Amount silver; CharacterA the general.</summary>
    WondersHired,

    /// <summary>Item Value, held by CharacterA (or lying in Region), rose to fame stage Amount.</summary>
    ArtifactRose,

    /// <summary>Item Value, held by CharacterA, earned title Amount (an index into the world's relic titles).</summary>
    ArtifactNamed,

    /// <summary>Artisan CharacterB (or a hired master, -1) finished item Value for patron CharacterA; Amount the quality.</summary>
    ArtifactCrafted,

    /// <summary>Patron CharacterA commissioned craft Value from artisan CharacterB (-1 a hired master), due on day Amount.</summary>
    CommissionBegun,

    /// <summary>CharacterA put to the test of option ArmyA of pending court event Amount passed (Value 1) or failed (Value 0).</summary>
    CourtEventOutcome,

    /// <summary>CharacterA of Faction brought lost item Value back from region Region.</summary>
    ArtifactRecovered,

    /// <summary>Faction opened its granaries to Region in hard times for Amount silver.</summary>
    ReliefGiven,

    /// <summary>CharacterA paid Amount silver to have legend kind Value told about them, first in Region.</summary>
    LegendTold,

    /// <summary>CharacterA's legend (kind Value) took Region from CharacterB's (kind Amount).</summary>
    LegendDisplaced,

    /// <summary>CharacterA's legend (kind Value, first told in Region) reached its last needed town; Amount the towns it holds.</summary>
    LegendComplete,

    /// <summary>Hero CharacterA threw champion Value (an index into the wrestlers) two rounds of three: ArmyA rounds won, Amount the prize in silver, ArmyB 1 when the hero became a grand champion.</summary>
    WrestlingWon,

    /// <summary>Hero CharacterA was thrown by champion Value: ArmyA rounds won.</summary>
    WrestlingLost,

    /// <summary>Hero CharacterA read war proclamation Value to army ArmyA in Region: Amount morale gained, ArmyB volunteers drawn.</summary>
    ProclamationRead,

    /// <summary>CharacterA, a native governing Region for court Value, bowed to the conqueror Faction (ruled by CharacterB) and keeps governing.</summary>
    GovernorSubmitted,

    /// <summary>Amount men of the town in Region came of their own will to march under hero CharacterA's band ArmyA.</summary>
    VolunteersJoined,

    /// <summary>CharacterA read book Value (an index into the books) in Region; Amount how it came to hand (a <see cref="BookWay"/>).</summary>
    BookRead,

    /// <summary>CharacterA gathered every book of set Value and answered its riddle; Amount the levels the set's skill rose.</summary>
    BookSetAnswered,

    /// <summary>Hero CharacterB stepped back alive and CharacterA took up the story; Amount companions followed.</summary>
    HeroRetired,

    /// <summary>CharacterA took up CharacterB's story as generation Value; Amount holds the inheritance flags (nemesis 1, oath 2, talent 4, temper 8, renown 16).</summary>
    StoryInherited,

    /// <summary>Army ArmyA (led by CharacterA) beat ArmyB in Region and took Amount silver of spoils.</summary>
    SpoilsTaken,

    /// <summary>Hero CharacterA shared army ArmyA's spoils by custom Value: ArmyB silver kept, Amount morale change.</summary>
    SpoilsShared,

    /// <summary>Hero CharacterA did good turn Value for the town at Region for Amount silver; ArmyB the town's gratitude now.</summary>
    KindnessDone,

    /// <summary>The grateful town at Region sent Amount volunteers to hero CharacterA's army ArmyA: ArmyB morale gained, Value gratitude left.</summary>
    VolunteersCame,

    /// <summary>CharacterA planted a rumour ploy (WileKind Value) about CharacterB in Region; Amount the court it works on, or -1.</summary>
    RumourPlanted,

    /// <summary>CharacterA began plot (WileKind Value) against CharacterB (or army ArmyB, or Region for an ambush).</summary>
    StratagemStarted,

    /// <summary>CharacterA's plot (WileKind Value) against CharacterB (or army ArmyB) worked in Region.</summary>
    StratagemSucceeded,

    /// <summary>CharacterA's plot (WileKind Value) against CharacterB (or army ArmyB) came to nothing.</summary>
    StratagemFailed,

    /// <summary>CharacterA's stratagem (WileKind Value) against CharacterB (or court Amount) was traced back to them.</summary>
    StratagemExposed,

    /// <summary>A rumour CharacterA planted (WileKind Value) about CharacterB was seen through in Region.</summary>
    RumourDebunked,

    /// <summary>Army ArmyA (led by CharacterB) ran into the ambush CharacterA's court (Faction) laid in Region.</summary>
    AmbushSprung,

    /// <summary>CharacterA went over to court Faction from court Amount, won by CharacterB.</summary>
    Defected,

    /// <summary>Hero CharacterA took CharacterB as a disciple; Amount how many disciples they have now.</summary>
    DiscipleTaken,

    /// <summary>Hero CharacterA taught for a day; Amount disciples learned something, Value the ability (index) the first of them learned.</summary>
    Taught,

    /// <summary>The battlefield at Region is now haunted by the restless dead (Amount spirits).</summary>
    FieldHaunted,

    /// <summary>Hero CharacterA held memorial rite Value on the field at Region for Amount silver, laying ArmyB spirits to rest.</summary>
    RiteHeld,

    /// <summary>Hero CharacterA corrected a planted rumour. CharacterB is the planter only if publicly named.</summary>
    RumourCorrectedByHero,

    /// <summary>The city steward enacted (Amount 1) or ended (Amount 0) food-crisis policy Value.</summary>
    CityFoodPolicyChanged,

    /// <summary>CharacterA corrected slander about Value. CharacterB is the planter only if publicly named.</summary>
    RumourCorrectedByWitness,
    PilgrimSponsored,
    PilgrimReferred,
    PilgrimThanked,
    ChildhoodWitnessed,
    ChildhoodDiscussed,
    ChildhoodApplied,
    CaptiveRoadAdvice,
    InnGuestWelcomed,
    InnPartyLodged,
    IndependentSchoolLessonHeld,

    /// <summary>Some of a resting army's regular levies were assigned to its chosen unit type.</summary>
    ReinforcementPriorityApplied,

    /// <summary>A pending regular priority was cancelled or lost its eligibility before assignment.</summary>
    ReinforcementPriorityCancelled,

    /// <summary>Hero CharacterA made a meal on way Value from one unit of commodity Amount.</summary>
    TrailMealCooked,

    /// <summary>CharacterA sold the forged item Value locally to CharacterB for Amount silver.</summary>
    LocalCraftSold,
    NamedRoadGreeting,

    /// <summary>Passer Value settled in Region: Amount units reached the market, negative if stolen.</summary>
    MarketCargoPosted,

    /// <summary>Hero CharacterA recovered item Value from past age Amount in Region.</summary>
    AgeRelicFound,

    /// <summary>CharacterA (of Faction) took up life's work Value (an index of the life's works).</summary>
    AspirationTaken,

    /// <summary>CharacterA climbed to stage Amount (1-based) of life's work Value.</summary>
    AspirationRose,

    /// <summary>CharacterA fulfilled life's work Value, its last stage Amount, and entered the book of lives.</summary>
    AspirationFulfilled,

    /// <summary>CharacterA set life's work Value aside: Amount 1 when they lost the seat it needed, 0 by choice.</summary>
    AspirationForsaken,

    /// <summary>Hero CharacterA bought Amount of commodity Value in the local market for People silver.</summary>
    MarketFoodBought,

    /// <summary>CharacterA gave one unit of commodity Amount to the named traveller CharacterB on way Value.</summary>
    RoadFoodGiven,

    /// <summary>The inherited observance Value could not be funded in Region.</summary>
    LocalObservanceMissed,

    /// <summary>CharacterA accepted a meal at the inherited kitchen in Region before riding to Value.</summary>
    RoadMealGiven,

    /// <summary>Hero CharacterA donated Amount of commodity Value in Region. People is the resulting food coverage percent.</summary>
    MarketFoodDonated,

    /// <summary>CharacterA took the regency for CharacterB.</summary>
    RegencyStarted,

    /// <summary>CharacterA and CharacterB acted on an old favor or feud.</summary>
    HouseTieEchoed,

    /// <summary>CharacterA turned in aboard a ship without delaying its voyage.</summary>
    RestedAfloat,

    /// <summary>CharacterA learned the signature technique named in TechniqueName.</summary>
    GeneralTechniqueLearned,

    /// <summary>CharacterA advanced a signature technique through practice or victory.</summary>
    GeneralTechniqueAdvanced,

    /// <summary>CharacterA earned practice in TechniqueName through effective use in a battle.</summary>
    GeneralTechniquePractised,
    ShortRoadCamp,
    RodePastBedtime,
    RoadFoodRepaid,
    ReliefEscortLost,

    /// <summary>Food sponsored by CharacterA made the market able to feed returnees.</summary>
    SponsoredReliefRecognized,

    /// <summary>CharacterA sent this wagon. People is the projected coverage at dispatch.</summary>
    FrontierReliefDispatched,

    /// <summary>CharacterB paused a return at Region after CharacterA showed them the route to Value.</summary>
    MarketHomewardDelayed,

    /// <summary>CharacterB got home after CharacterA showed them the route.</summary>
    MarketHomewardArrived,

    /// <summary>CharacterA accepted CharacterB's welcome. Value is the selected choice; Amount is the reward or the reported way.</summary>
    MarketWelcomeAccepted,

    /// <summary>ArmyA returned with People severely wounded, losing Value morale and gaining Amount fatigue.</summary>
    BattleWoundBurden,

    RumourAftermathDiscussed,

    /// <summary>CharacterB helped CharacterA with Amount silver, or listened when Amount is zero.</summary>
    PersonalSupport,
    TurnedBackFromBandits,

    /// <summary>CharacterA returned an earlier favor to CharacterB, with Amount silver or time when Amount is zero.</summary>
    PersonalFavorRepaid,

    /// <summary>CharacterA and CharacterB vouch to courts Faction and Value after mutual help. Amount 1 marks a report from towns.</summary>
    CourtReferral,

    /// <summary>CharacterA paid Amount silver from ArmyA's spoils for rations at Region.</summary>
    ArmyRationsBoughtWithSpoils,

    /// <summary>Adult siblings met again. CharacterA taught CharacterB, Value is the lesson and Amount is the choice.</summary>
    SiblingLessonReunion,

    /// <summary>CharacterA learned a road to CharacterB in region Value and marked Amount settlements.</summary>
    SiblingRoadDirections,

    /// <summary>CharacterB told CharacterA about bandits on way Amount while meeting on way Value.</summary>
    RoadFoodWarningShared,

    /// <summary>CharacterA read a warning about way Value and set out back to Region.</summary>
    TurnedBackOnBanditReport,

    /// <summary>Two siblings recalled a shared childhood lesson while passing on a land road.</summary>
    SiblingLessonReunionOnRoad,

    /// <summary>CharacterB marked Region on CharacterA’s map, reached from Amount, while meeting on way Value.</summary>
    RoadFoodDirectionsShared,

    /// <summary>CharacterA paid Amount silver to recall a house peace with CharacterB. Value is where it was agreed.</summary>
    SharedHousePeaceMeal,

    /// <summary>CharacterA backed heir CharacterB because the agreement made in Value still holds. Amount is the relation gain.</summary>
    HousePeaceHonoredAtInheritance,

    /// <summary>CharacterA kept the faith in Value under CharacterB thanks to the peace made in Amount.</summary>
    HousePeaceHonoredInFaith,

    /// <summary>CharacterA is resting at the roadside stop in Region. Value is its kind and Amount is the hours of rest.</summary>
    RestedAtRoadStop,

    /// <summary>CharacterA renewed the tea-house welcome once given to CharacterB in Region.</summary>
    RoadRestWelcomeRenewed,

    /// <summary>CharacterA and CharacterB married while the house peace made in Value still held.</summary>
    HousePeaceHonoredAtMarriage,

    /// <summary>CharacterA heard in Region that their warning saved Amount cargo units on road Value.</summary>
    BanditRoadCargoNewsHeard,

    /// <summary>CharacterA told guide CharacterB about Region while on road Value. Amount is one if they learned of a well.</summary>
    RoadDirectionsStoryShared,

    /// <summary>Ruler CharacterB honored a parent's written accord, letting CharacterA keep faith Value. Amount holds the accord's region.</summary>
    InheritedFaithAccordHonored,

    /// <summary>CharacterA kept pledge Value before CharacterB. Amount is the change in gratitude, prestige or fame.</summary>
    BattlePledgeKept,

    /// <summary>CharacterA broke pledge Value before CharacterB. Amount is the change in gratitude, prestige or fame.</summary>
    BattlePledgeBroken,
    FieldKitchenSettled,

    // Region is the rendezvous, Value is the kitchen, CharacterA the commander, B the helper.
    KitchenVisitSetOut,
    KitchenVisitWaiting,
    KitchenWatchStarted,
    KitchenWatchFinished,
    KitchenVisitMissed,
}

/// <summary>Why a band's contract ended.</summary>
public enum ContractEnd
{
    /// <summary>The agreed days ran out.</summary>
    Expired,

    /// <summary>The court could not pay.</summary>
    Unpaid,

    /// <summary>The captain walked away.</summary>
    Quit,

    /// <summary>The captain swore to the court and the band became its army.</summary>
    Enlisted,

    /// <summary>The band was destroyed or scattered without its captain; there is nobody left to pay.</summary>
    Lost,
}

/// <summary>Where a frontier food shipment started and which commodity it carried.</summary>
public readonly record struct FrontierReliefCargo(int Origin, int Commodity);

/// <summary>Food coverage immediately before and after unloading a relief wagon.</summary>
public readonly record struct FrontierReliefImpact(int Before, int After, bool Restored, int SponsorGratitude);

public sealed record TechniqueAdvance(GeneralSkill Previous, GeneralSkill Current);

/// <summary>The two armies' remaining strength once a land battle has been applied.</summary>
public readonly record struct LandBattleResolution(int BattleId, int WinningArmy, int StrengthA, int StrengthB, int RetreatTo)
{
    public IReadOnlyList<BattleTechniqueUse> TechniqueUses { get; init; } = [];
    public BattleWoundImpact? WoundsA { get; init; }
    public BattleWoundImpact? WoundsB { get; init; }
}

/// <summary>Something a chronicle or a client wants to tell about; events are derived from state and are not hashed.</summary>
public sealed record CampaignEvent(int Tick, CampaignEventKind Kind, int Region, int ArmyA, int ArmyB, int Faction,
    int CharacterA = -1, int CharacterB = -1, int People = -1, int Value = 0, int Amount = 0,
    FrontierReliefCargo? ReliefCargo = null, LocalizedText? RoadMealSource = null, HouseEchoDetails? HouseEcho = null,
    LocalizedText? TechniqueName = null, TechniqueAdvance? TechniqueAdvance = null, LandBattleResolution? LandBattle = null,
    FrontierReliefImpact? ReliefImpact = null, DojoPractice? DojoPractice = null, RumourAftermath? RumourAftermath = null, GeneralSkill? TechniqueLearned = null)
{
    public int WitnessRegard { get; init; }
}

/// <summary>
/// Result of one shortest-march search from a region: the ticks to reach every region and the region each is reached
/// from, so a route to any target can be read back without searching again.
/// </summary>
public sealed class MarchTable
{
    public MarchTable(int from, Fix64[] cost, int[] previous)
    {
        From = from;
        Cost = cost ?? throw new ArgumentNullException(nameof(cost));
        Previous = previous ?? throw new ArgumentNullException(nameof(previous));
    }

    public int From { get; }

    /// <summary>Ticks of march to each region; <see cref="Fix64.MaxValue"/> when unreachable.</summary>
    public IReadOnlyList<Fix64> Cost { get; }

    /// <summary>The region each region is entered from on its quickest route, -1 for the origin and unreachable ones.</summary>
    public IReadOnlyList<int> Previous { get; }

    public bool Reaches(int region) => Cost[region] != Fix64.MaxValue;

    /// <summary>Regions to pass after the origin; empty when already there, null when unreachable.</summary>
    public List<int>? PathTo(int region)
    {
        if (!Reaches(region))
        {
            return null;
        }

        var path = new List<int>();
        for (int node = region; node != From; node = Previous[node])
        {
            path.Add(node);
        }

        path.Reverse();
        return path;
    }
}
