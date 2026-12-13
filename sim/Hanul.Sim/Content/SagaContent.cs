using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Content;

/// <summary>The shelf of the codex an entry of lore sits on.</summary>
public enum LoreCategory : byte
{
    /// <summary>The great ideas of the world: the one sky, the veins, the Mandate, Heavenspire.</summary>
    World,

    /// <summary>What happened, from the Parting to the present age.</summary>
    History,

    /// <summary>The seven realms and the lands beyond the sea.</summary>
    Realm,

    /// <summary>The eight non-human peoples.</summary>
    People,

    /// <summary>Living legends: rulers, generals, sages and shadows.</summary>
    Figure,

    /// <summary>Great veins, holy places, old towers and battlefields.</summary>
    Place,

    /// <summary>Questions nobody has answered yet.</summary>
    Mystery,

    /// <summary>What seers have said will come.</summary>
    Prophecy,

    /// <summary>The timeline of the world, age by age, from the Parting to the present year.</summary>
    Era,

    /// <summary>The ruling houses and the chronicles of their reigns.</summary>
    Dynasty,

    /// <summary>Tales the world tells: oaths, betrayals, rivals, lost heirs, loyal deaths.</summary>
    Legend,

    /// <summary>Folktales told by hearths and ferries: goblins, fox spirits, grateful beasts, dragon kings, mountain gods.</summary>
    Folktale,

    /// <summary>The gods, the creation and the conflicting accounts the faiths give of them.</summary>
    Myth,
}

/// <summary>
/// An entry of the codex: a piece of the world's lore with a short summary and the full text. Some entries are known
/// from the start (to everyone, or to those of the cultures named); the rest are found by holding or standing in the
/// regions named, by meeting a people, or when a beat of the saga reveals them.
/// </summary>
public sealed record LoreDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LoreCategory Category { get; init; } = LoreCategory.World;

    /// <summary>One line shown in the list and on a discovery notice.</summary>
    public required LocalizedText Summary { get; init; }

    /// <summary>The full entry; paragraphs are split by a blank line.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Place within its shelf; lower first, then by id.</summary>
    public int Order { get; init; } = 100;

    /// <summary>Known to everyone from the first day.</summary>
    public bool Known { get; init; }

    /// <summary>Known from the first day to courts and heroes of these cultures.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Found by a court that holds any of these regions, or a hero who stands in one.</summary>
    public IReadOnlyList<ContentId> Regions { get; init; } = Array.Empty<ContentId>();

    /// <summary>Found by a court that holds, or a hero who stands in, a region where this people has a village.</summary>
    public ContentId? People { get; init; }

    /// <summary>Who wrote or tells this account and what they want believed; nobody in the world tells the whole truth.</summary>
    public LocalizedText? Source { get; init; }

    /// <summary>The entry this is one telling of; the codex lines up every account of the same event.</summary>
    public ContentId? AccountOf { get; init; }

    /// <summary>
    /// Faith families that tell this: courts and heroes keeping a faith of one of them know it, and others hear it by
    /// ruling, or standing in, a region whose people keep such a faith.
    /// </summary>
    public IReadOnlyList<ContentId> FaithFamilies { get; init; } = Array.Empty<ContentId>();
}

/// <summary>Whose story a beat of the saga is.</summary>
public enum SagaScope : byte
{
    /// <summary>Happens once in the world, seen by every court; the first court that meets the conditions sets it off.</summary>
    World,

    /// <summary>Happens once to each court that meets the conditions (of the cultures named, when any).</summary>
    Court,

    /// <summary>Happens once to each played hero that meets the conditions (of the cultures named, when any).</summary>
    Hero,
}

/// <summary>How the pilgrim chose to acknowledge earlier help.</summary>
public enum PilgrimAccountReception : byte
{
    Thanks,
    Referral
}

/// <summary>What must hold on a day for a beat of the saga to happen. Every condition given must hold; none is random.</summary>
public sealed record SagaCondition
{
    /// <summary>The campaign day the beat waits for.</summary>
    public int MinDay { get; init; }

    /// <summary>After this day the beat can no longer happen; -1 for never.</summary>
    public int MaxDay { get; init; } = -1;

    /// <summary>The season this scene can open in, by the active calendar's season id.</summary>
    public string? Season { get; init; }

    /// <summary>Beats that must have happened (to the same court or hero, or in the world) first.</summary>
    public IReadOnlyList<ContentId> After { get; init; } = Array.Empty<ContentId>();

    /// <summary>When given, at least one of these beats must have happened to this keeper or in the world.</summary>
    public IReadOnlyList<ContentId> AfterAny { get; init; } = Array.Empty<ContentId>();

    /// <summary>The minimum time to wait after each named beat appeared in this keeper's saga.</summary>
    public IReadOnlyList<SagaDelayRef> AfterDays { get; init; } = Array.Empty<SagaDelayRef>();

    /// <summary>Star shards (regions that keep one) the court holds at least; for a hero, the court served.</summary>
    public int Shards { get; init; }

    /// <summary>Regions the court must hold, all of them.</summary>
    public IReadOnlyList<ContentId> Holds { get; init; } = Array.Empty<ContentId>();

    /// <summary>Regions the hero must stand in (any of them); for a court, a region its armies stand in.</summary>
    public IReadOnlyList<ContentId> Reach { get; init; } = Array.Empty<ContentId>();

    /// <summary>The named seasonal crossing from the scene's region is outside its open window.</summary>
    public ContentId? ClosedSeasonalCrossingTo { get; init; }

    /// <summary>Travel directly from this place after the promised visit's departure date.</summary>
    public ContentId? ArriveFrom { get; init; }

    /// <summary>A sea region the hero must cross between the departure and arrival ports.</summary>
    public ContentId? ArriveViaSea { get; init; }

    /// <summary>The leg leading to this meeting must have started during campaign night.</summary>
    public bool DepartAtNight { get; init; }

    /// <summary>Record this observation when the hero searches the coast at this tide.</summary>
    public string? TideSurvey { get; init; }

    /// <summary>Places that must be available on this campaign map for the story to start.</summary>
    public IReadOnlyList<ContentId> MapRegions { get; init; } = Array.Empty<ContentId>();

    /// <summary>A hero must be free and standing in the region, with no ride or battle under way.</summary>
    public bool AtRest { get; init; }

    /// <summary>Only hold the founding hearing if a former age left no attested law.</summary>
    public bool UnsettledSuccession { get; init; }

    /// <summary>Require a living regent exercising the court's powers.</summary>
    public bool UnderRegency { get; init; }

    /// <summary>Days after the current ruler took the throne from a regency.</summary>
    public int? RulerAfterRegency { get; init; }

    /// <summary>The ruling character must currently keep this public faith.</summary>
    public ContentId? RulerFaith { get; init; }

    /// <summary>Bind a local resident who returned from market exile on or after this hero beat.</summary>
    public ContentId? MarketHomecomingAfter { get; init; }

    /// <summary>Bind the actual traveler when their sponsor hears the completed pilgrimage in person.</summary>
    public PilgrimAccountReception? PilgrimAccount { get; init; }

    /// <summary>The played hero completes their own rite where another public family of faiths is practiced.</summary>
    public bool CrossTraditionPilgrimage { get; init; }

    /// <summary>The played hero completes a rite at a guest shrine opened by one of these recorded outcomes.</summary>
    public IReadOnlyList<ContentId> GuestShrinePilgrimage { get; init; } = Array.Empty<ContentId>();

    /// <summary>Bind a predecessor who taught this heir how to respond to a shortage.</summary>
    public ChildhoodResponse? InheritedReliefLesson { get; init; }

    /// <summary>Bind the predecessor at the place where the heir experienced the named childhood lesson.</summary>
    public SagaChildhoodReturn? InheritedChildhoodReturn { get; init; }

    /// <summary>Bind the dead person from a recent battle loss remembered by this hero here.</summary>
    public bool MournedBattleDead { get; init; }

    /// <summary>Bind a living former prisoner when they meet the hero who released them in a different region.</summary>
    public bool FreedCaptiveReunion { get; init; }

    /// <summary>Meet a sworn ally who remembers the same recent defeat as the hero.</summary>
    public bool SharedDefeatWithSwornKin { get; init; }

    /// <summary>Carry the named person from this earlier hero beat into the current scene.</summary>
    public ContentId? SubjectFrom { get; init; }

    /// <summary>Wait until the person bound by SubjectFrom is alive and here in person.</summary>
    public bool SubjectHere { get; init; }

    /// <summary>Meet a local, non-ruling house head who can accept the hero as heir.</summary>
    public bool LocalHouseHead { get; init; }

    /// <summary>Bind an adult resident present in the town to an authored local witness role.</summary>
    public bool LocalWitness { get; init; }

    /// <summary>The court no longer holds its own seat of old (the capital of its culture).</summary>
    public bool LostSeat { get; init; }

    /// <summary>At least this many courts of the world have fallen (hold no land).</summary>
    public int Fallen { get; init; }

    /// <summary>The court has begun its great work.</summary>
    public bool Wonder { get; init; }

    /// <summary>The hero must stand at the finished work held by the sponsor of this earlier choice.</summary>
    public ContentId? SponsoredWonder { get; init; }

    /// <summary>The hero stands at a great work still being built by the sponsor of this design.</summary>
    public ContentId? SponsoredConstruction { get; init; }

    /// <summary>Minimum days advanced on the sponsored work's current schedule.</summary>
    public int ConstructionProgressDays { get; init; }

    /// <summary>The sponsor of this earlier hero design must have won by holding its great work.</summary>
    public ContentId? SponsoredWorkVictory { get; init; }

    /// <summary>Someone has won the age.</summary>
    public bool Victory { get; init; }

    /// <summary>The way the campaign was won, when the story needs a particular ending.</summary>
    public VictoryKind? VictoryKind { get; init; }

    /// <summary>The beat only appears while the campaign is still undecided.</summary>
    public bool BeforeVictory { get; init; }

    /// <summary>When given, any one of these records must already be known to the keeper.</summary>
    public IReadOnlyList<ContentId> KnowsAny { get; init; } = Array.Empty<ContentId>();

    /// <summary>Every named record must be known before this beat appears.</summary>
    public IReadOnlyList<ContentId> KnowsAll { get; init; } = Array.Empty<ContentId>();

    /// <summary>None of these records may already be known to the keeper.</summary>
    public IReadOnlyList<ContentId> KnowsNone { get; init; } = Array.Empty<ContentId>();

    /// <summary>The hero must have read an inscription in this region recording this past outcome.</summary>
    public ContentId? ReadInscription { get; init; }

    /// <summary>Require a documented court outcome in this world, regardless of the hero's allegiance.</summary>
    public SagaCourtOutcome? HeardCourtOutcome { get; init; }

    /// <summary>The hero witnessed the current local custom or read the inscription that carried it here.</summary>
    public ContentId? ObservanceNotice { get; init; }

    /// <summary>The hero must stand at a visited memorial raised by one of these inherited outcomes.</summary>
    public IReadOnlyList<ContentId> VisitMemorial { get; init; } = Array.Empty<ContentId>();

    /// <summary>At the same memorial, require a prayer (true) or silent remembrance (false).</summary>
    public bool? MemorialPrayer { get; init; }

    /// <summary>At the same memorial, require that the hero has tended the site.</summary>
    public bool MemorialTended { get; init; }

    /// <summary>When several choices settle the same custom, use their latest witnessed decision at the site.</summary>
    public IReadOnlyList<ContentId> InscriptionChoiceGroup { get; init; } = Array.Empty<ContentId>();

    /// <summary>The hero must have entered or explored each of these landmarks.</summary>
    public IReadOnlyList<ContentId> VisitedLandmarks { get; init; } = Array.Empty<ContentId>();

    /// <summary>The hero must take part in this local observance on the day it is held.</summary>
    public ContentId? LocalFestival { get; init; }

    /// <summary>The hero must be present when this local observance goes unfunded.</summary>
    public ContentId? MissedLocalFestival { get; init; }

    /// <summary>The inherited road kitchen is unable to serve a meal while preserving the town's grain reserve.</summary>
    public bool RoadMealShortage { get; init; }

    /// <summary>Require an active kitchen from one of these scenes the hero witnessed here, and too little grain to serve travelers.</summary>
    public IReadOnlyList<ContentId> ShortageAtRoadKitchen { get; init; } = Array.Empty<ContentId>();

    /// <summary>The court is at war with another living court.</summary>
    public bool AtWar { get; init; }

    /// <summary>The court is at war with the principal court still holding this native capital.</summary>
    public ContentId? AtWarWithSeat { get; init; }

    /// <summary>The market is short of food and this adjoining town's trade road is closed by hostile courts.</summary>
    public ContentId? WartimeFoodFrom { get; init; }

    /// <summary>Register this scene when the hero escorts food from this town to the named market and it is unloaded.</summary>
    public ContentId? EscortedReliefFrom { get; init; }

    /// <summary>Record the scene when the hero completes a court's public relief mission for this hardship.</summary>
    public ContentId? DeliveredReliefFor { get; init; }

    /// <summary>The hero delivered this story courier quest or pilgrim referral at their current location.</summary>
    public ContentId? DeliveredStoryQuest { get; init; }

    /// <summary>Record this scene when a hero successfully performs the named story activity.</summary>
    public ContentId? PerformedActivity { get; init; }

    /// <summary>The place this beat names is suffering this hardship.</summary>
    public ContentId? Hardship { get; init; }

    /// <summary>For a hero: renown at least this.</summary>
    public int Fame { get; init; }

    /// <summary>For a hero: one of these posts (drifter, courtier, general, governor, ruler, captain, chief, companion).</summary>
    public IReadOnlyList<string> Posts { get; init; } = Array.Empty<string>();

    /// <summary>A people the court (or the hero's court) must stand well with.</summary>
    public ContentId? People { get; init; }

    /// <summary>The standing with <see cref="People"/> that is needed.</summary>
    public int Standing { get; init; } = 40;

    /// <summary>Earlier answers this beat follows: each names a beat and the option its keeper chose there.</summary>
    public IReadOnlyList<SagaChoiceRef> Chose { get; init; } = Array.Empty<SagaChoiceRef>();

    /// <summary>Stop offering this beat once the same keeper has answered the named question.</summary>
    public ContentId? BeforeChoice { get; init; }

    /// <summary>When given, the same keeper must have made at least one of these choices.</summary>
    public IReadOnlyList<SagaChoiceRef> ChoseAny { get; init; } = Array.Empty<SagaChoiceRef>();

    /// <summary>For a hero: a signboard won from this hall at any point in their life.</summary>
    public ContentId? HallWon { get; init; }

    /// <summary>A hero who fought this hall's master and whose last bout there was a loss.</summary>
    public ContentId? HallLost { get; init; }

    /// <summary>The hero's first wrestling bout after the invitation must end with this result.</summary>
    public bool? WrestlingWon { get; init; }

    /// <summary>For a hero: a living nemesis (someone who beat them, or whom they swore to beat) is needed.</summary>
    public bool Nemesis { get; init; }
}

/// <summary>A beat and the minimum number of days that must elapse after it appears.</summary>
public sealed record SagaDelayRef
{
    public required ContentId Beat { get; init; }
    public required int Days { get; init; }

    /// <summary>The hero must return to the region where the earlier beat took place.</summary>
    public bool SameRegion { get; init; }
}

/// <summary>A beat and the option chosen at it, for a beat that follows one branch of a story.</summary>
public sealed record SagaChoiceRef
{
    public required ContentId Beat { get; init; }

    public int Option { get; init; }
}

/// <summary>
/// A beat of the saga, the story of the age: a headline and a passage for the chronicle, the lore it reveals and,
/// optionally, a story quest the court posts. World beats make the main storyline; court beats the arcs of each realm;
/// hero beats the personal story of a played hero.
/// </summary>
public sealed record SagaBeatDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>The passage; {court}, {ruler}, {hero}, {region} and {year} stand for the court, its ruler, the hero, the region and the year of Strife.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Alternate narration drawn from the same hero's resolved choice in an earlier scene.</summary>
    public SagaRememberedChoice? RememberedChoice { get; init; }
    public SagaScope Scope { get; init; } = SagaScope.World;

    /// <summary>Chapter of the age, 1 (발단) to 5 (결말); orders the chronicle and the codex's saga page.</summary>
    public int Act { get; init; } = 1;

    /// <summary>For court and hero beats: only those of these cultures; any when empty.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    public SagaCondition When { get; init; } = new();

    /// <summary>Lore the beat reveals (to every court for a world beat, else to its court or hero).</summary>
    public IReadOnlyList<ContentId> Lore { get; init; } = Array.Empty<ContentId>();

    /// <summary>A story quest the court posts when the beat happens (offered to the hero for a hero beat).</summary>
    public ContentId? Quest { get; init; }

    /// <summary>Where the story quest leads; the court's seat when omitted.</summary>
    public ContentId? QuestRegion { get; init; }

    /// <summary>A local landmark a guide shows the hero when the scene occurs.</summary>
    public ContentId? RevealLandmark { get; init; }

    /// <summary>The court of the place can sponsor this beat for an unaffiliated hero.</summary>
    public bool LocalSponsor { get; init; }

    /// <summary>A resolved choice can be recalled in the annals and later worlds.</summary>
    public bool KeepInAnnals { get; init; }

    /// <summary>Show this follow-up's destination and timing beside the hero's earlier scene in the chronicle.</summary>
    public bool PromisedVisit { get; init; }

    /// <summary>A later event whose outcome is added to an earlier choice when both have happened.</summary>
    public SagaAnnalsEcho? AnnalsEcho { get; init; }

    /// <summary>The single place governed by a court record or witnessed by a hero's local record.</summary>
    internal ContentId? CharterSite => Scope switch
    {
        SagaScope.Court when When.Holds.Count == 1 => When.Holds[0],
        SagaScope.Hero when When.Reach.Count == 1 => When.Reach[0],
        _ => null,
    };

    /// <summary>Start serving the annals echo's road meal as soon as this outcome is witnessed.</summary>
    public bool OpensRoadKitchen { get; init; }

    /// <summary>What the named subject says when the hero meets them in town after this outcome.</summary>
    public LocalizedText? SubjectGreeting { get; init; }

    /// <summary>What the same subject will tell a hero they trust or distrust.</summary>
    public SagaSubjectGreetingTone? SubjectGreetingTone { get; init; }

    public LocalizedText? SubjectGreetingFor(int relation) => relation switch
    {
        <= -20 => SubjectGreetingTone?.Guarded ?? SubjectGreeting,
        >= 20 => SubjectGreetingTone?.Trusted ?? SubjectGreeting,
        _ => SubjectGreeting,
    };

    /// <summary>Word of the outcome from a local resident, even when the scene's subject was elsewhere.</summary>
    public SagaResidentGreeting? ResidentGreeting { get; init; }

    /// <summary>The local witness's change in regard for the hero when the meeting begins.</summary>
    public int WitnessFirstImpression { get; init; }

    /// <summary>For a hero beat: renown the hero gains.</summary>
    public int Fame { get; init; }

    /// <summary>Change in public order at the place when the beat happens.</summary>
    public int LocalOrder { get; init; }

    /// <summary>Food added to or lost from the local granary when the beat happens.</summary>
    public int LocalFood { get; init; }

    /// <summary>A hardship that starts once per holding, when its court's story first opens there.</summary>
    public ContentId? StartsHardship { get; init; }

    /// <summary>The story this beat belongs to; a story switched off at the world's setting never plays. Part of no story when null.</summary>
    /// <summary>The painted story scene its card shows (a name under client/assets/story); null takes the chain's.</summary>
    public string? Scene { get; init; }

    public ContentId? Chain { get; init; }

    /// <summary>
    /// The choices the beat puts to its court or hero, if any. The beat waits for the answer; one left unanswered for
    /// <see cref="Wait"/> days takes the <see cref="Ai"/> option.
    /// </summary>
    public IReadOnlyList<SagaOption> Options { get; init; } = Array.Empty<SagaOption>();

    /// <summary>The fallback for unanswered choices and the tie-break when dispositions favour several options equally.</summary>
    public int Ai { get; init; }

    /// <summary>Days the choice waits before the default is taken.</summary>
    public int Wait { get; init; } = 10;
}

/// <summary>Passages to use in place of the usual scene text after a known choice.</summary>
public sealed record SagaRememberedChoice(ContentId Beat, IReadOnlyList<SagaChoicePassage> Passages);

public sealed record SagaChoicePassage(int Option, LocalizedText Text);

public sealed record SagaChildhoodReturn
{
    public required ChildhoodExample Example { get; init; }
    public required ChildhoodResponse Response { get; init; }
}

/// <summary>The seat where a court recorded the outcome heard by a traveler.</summary>
public sealed record SagaResidentGreeting(LocalizedText Line, LocalizedText Guarded);
public sealed record SagaSubjectGreetingTone(LocalizedText? Guarded, LocalizedText? Trusted);

public sealed record SagaCourtOutcome(ContentId Seat, ContentId Beat);

/// <summary>A brief inscription belonging to a choice that this beat follows.</summary>
public sealed record SagaAnnalsEcho(
    ContentId Beat, LocalizedText Text, SagaRoadMeal? RoadMeal = null, SagaMemorial? Memorial = null,
    IReadOnlyList<ContentId>? GuestShrineFaiths = null, bool PreservesSuccession = false);

/// <summary>A place left by an attested decision. An unspecified region uses the place where the choice was made.</summary>
public sealed record SagaMemorial(ContentId? Region, LocalizedText Names, LocalizedText Text);

/// <summary>A meal offered to empty-handed travelers by the place that keeps this decision alive.</summary>
public sealed record SagaRoadMeal(int Grain, int Reserve, ContentId? Region = null,
    bool OnlyWithoutSilver = false, LocalizedText? Place = null);

/// <summary>One answer to a beat of the saga: its words, what follows, and what it costs or brings.</summary>
public sealed record SagaOption
{
    public required LocalizedText Names { get; init; }

    /// <summary>What happens when it is chosen, for the chronicle.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Renown for the hero (hero beats) or the ruler (court beats).</summary>
    public int Fame { get; init; }

    /// <summary>Silver for the hero, or for the court's treasury.</summary>
    public int Silver { get; init; }

    /// <summary>Silver the hero must have and pay in full to choose this answer.</summary>
    public int PersonalCost { get; init; }

    /// <summary>Packed rations paid by the hero in the region where the choice was offered.</summary>
    public int RationCost { get; init; }

    /// <summary>Share the missed observance's provisions using either personal silver or local grain.</summary>
    public SagaObservanceAid? ObservanceAid { get; init; }

    /// <summary>Stress for the hero or the ruler; negative eases it.</summary>
    public int Stress { get; init; }

    /// <summary>Piety for the hero or ruler who made the choice.</summary>
    public int Piety { get; init; }

    /// <summary>How the hero or ruler is regarded in the place where the choice was offered.</summary>
    public int Repute { get; init; }

    /// <summary>The rule this court adopts for its next succession.</summary>
    public SuccessionLaw? CourtSuccession { get; init; }

    /// <summary>Who holds the court temporarily when a minor's claim is preserved.</summary>
    public RegencyRule? CourtRegency { get; init; }

    /// <summary>Treasury silver paid to the named opponent to end the war and begin the standard truce.</summary>
    public int? PeaceTribute { get; init; }

    /// <summary>Change in a named subject's personal relation toward the hero.</summary>
    public int SubjectRelation { get; init; }

    /// <summary>Enter the named person's house as its heir.</summary>
    public bool JoinSubjectHouse { get; init; }

    /// <summary>Days the sponsored design adds or saves on future great works of the court that received it.</summary>
    public int? GreatWorkDays { get; init; }

    /// <summary>Terms for recognizing the finished work, while the sponsor still holds it.</summary>
    public SagaWonderTerms? WonderTerms { get; init; }

    /// <summary>A treasury-funded test while the great work is being built.</summary>
    public SagaConstructionTrial? ConstructionTrial { get; init; }

    /// <summary>Pause great-work progress until a witnessed reply or the review deadline.</summary>
    public SagaConstructionHold? ConstructionHold { get; init; }

    /// <summary>A court's judgment affecting the place named by its beat.</summary>
    public SagaRegionalJudgment? RegionalJudgment { get; init; }

    /// <summary>Set an existing city tax at a held town, using the court's treasury if needed.</summary>
    public SagaTaxEdict? TaxEdict { get; init; }

    /// <summary>How the keeper's existing facets incline them to this answer when no player chooses.</summary>
    public IReadOnlyList<FacetValue> Leans { get; init; } = Array.Empty<FacetValue>();

    /// <summary>Lore the choice reveals to whoever made it.</summary>
    public IReadOnlyList<ContentId> Lore { get; init; } = Array.Empty<ContentId>();

    /// <summary>The hero must be able to send a relief wagon between the hearing's two courts.</summary>
    public bool RequiresReliefPassage { get; init; }

    /// <summary>Ensure a public mission is posted for this scene's hardship, even if another town already has a mission.</summary>
    public bool RequestsPublicRelief { get; init; }

    /// <summary>The keeper must have witnessed this beat before the response is available.</summary>
    public ContentId? RequiresBeat { get; init; }
}

/// <summary>Changes to a finished work's required standing days and the order of its host region.</summary>
public sealed record SagaWonderTerms(int Days, int Order);

/// <summary>Silver spent and days added to the active building project.</summary>
public sealed record SagaConstructionTrial(int Cost, int Days);

/// <summary>The release beat and the maximum wait measured from the review's day.</summary>
public sealed record SagaConstructionHold(ContentId ReleaseBeat, int Days)
{
    public const int MaxDays = 12;
}

/// <summary>Regional food spent reopening an unfunded observance. Zero uses the answer's personal cost instead.</summary>
public sealed record SagaObservanceAid(int Grain = 0);

/// <summary>A court changes one existing city tax at its town.</summary>
public sealed record SagaTaxEdict(ContentId Region, ContentId Tax, int Level, int Cost = 0);

/// <summary>One local decision's costs, public order change and relief for the triggering hardship.</summary>
public sealed record SagaRegionalJudgment
{
    public int Cost { get; init; }
    public int Order { get; init; }
    public int ReliefDays { get; init; }
    public int Grain { get; init; }
    public int GrainReserve { get; init; }

    /// <summary>When specified, send the grain to this adjoining town instead of spending it locally.</summary>
    public ContentId? GrainDestination { get; init; }
}

/// <summary>A story of the saga (a chain of beats) that the world's setting may switch on or off before a game.</summary>
public sealed record SagaChainDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>A line for the setting screen.</summary>
    public required LocalizedText Summary { get; init; }

    /// <summary>The kind of tale, shown as a tag (oath, betrayal, rival, heir …).</summary>
    public string Kind { get; init; } = "tale";

    /// <summary>Whose story it is.</summary>
    public SagaScope Scope { get; init; } = SagaScope.Hero;

    /// <summary>Played unless switched off.</summary>
    public bool Default { get; init; } = true;

    /// <summary>The painted story scene (a name under client/assets/story) its cards show, unless a beat names its own.</summary>
    public string? Scene { get; init; }
}

/// <summary>An age a new game may begin in: the year of Strife it opens on and the lore everyone already knows by then.</summary>
public sealed record SagaEraDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Summary { get; init; }

    /// <summary>The year of Strife on the first day.</summary>
    public int Year { get; init; } = 24;

    /// <summary>Lore known to everyone from the first day in this age.</summary>
    public IReadOnlyList<ContentId> Lore { get; init; } = Array.Empty<ContentId>();

    /// <summary>Stories this age switches off (the setting can switch them back on).</summary>
    public IReadOnlyList<ContentId> Quiet { get; init; } = Array.Empty<ContentId>();

    /// <summary>Order on the setting screen.</summary>
    public int Order { get; init; } = 100;
}

/// <summary>Whose opening a prologue is.</summary>
public enum PrologueScope : byte
{
    /// <summary>Plays first for every new game.</summary>
    World,

    /// <summary>Plays after the world's for a new game of the cultures named.</summary>
    Culture,

    /// <summary>Plays last for a new hero game (of the cultures named, when any).</summary>
    Hero,
}

/// <summary>One painted panel of a prologue: the picture (a scene painted by tools/storypaint) and its words.</summary>
public sealed record ProloguePanel
{
    /// <summary>Name of the painted scene under client/assets/story.</summary>
    public required string Scene { get; init; }

    public required LocalizedText Text { get; init; }

    /// <summary>A small caption over the picture (a place and year); optional.</summary>
    public LocalizedText? Caption { get; init; }
}

/// <summary>The opening of a new game, told in painted panels: the world's, then the chosen culture's, then the hero's.</summary>
public sealed record PrologueDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public PrologueScope Scope { get; init; } = PrologueScope.World;

    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Order among prologues of the same scope; lower first.</summary>
    public int Order { get; init; } = 100;

    public required IReadOnlyList<ProloguePanel> Panels { get; init; }
}
