using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// What a save slot says about itself before it is opened: how to rebuild the world it came from (scenario, the two
/// border cultures, seed), whose side the player was on, and display text for the load list. The display text is
/// written by the client; nothing here is read by the simulation.
/// </summary>
public sealed record CampaignSaveHeader(
    string Scenario,
    string Left,
    string Right,
    ulong Seed,
    int PlayerFaction,
    int HeroId,
    string ContentVersion,
    string Title,
    string Subtitle,
    string SavedAt,
    int Tick,
    int Version = CampaignSaveFile.Version)
{
    public bool HeroMode => HeroId >= 0;
}

/// <summary>Player metadata carried alongside the simulation's snapshot.</summary>
public sealed record CampaignSaveExtras(IReadOnlyList<string> Chronicle, IReadOnlyList<int> AnsweredBattles,
    CampaignRoadPlan? RoadPlan = null, Guid? AnnalsRunId = null, IReadOnlyList<SavedFrontierRelief>? FrontierRelief = null,
    IReadOnlyList<SavedConversationTurn>? Conversations = null, IReadOnlyList<SavedBattleResult>? BattleResults = null,
    IReadOnlyList<SavedBattleReview>? BattleReviews = null, IReadOnlyList<SavedArmyManeuver>? ArmyManeuvers = null,
    IReadOnlyList<SavedSupplyMarch>? SupplyMarches = null, SavedDojoVisit? DojoVisit = null,
    IReadOnlyDictionary<int, int>? ChronicleLocations = null,
    IReadOnlyDictionary<int, IReadOnlyList<int>>? ChroniclePeople = null,
    SavedFamilyVisit? FamilyVisit = null, SavedTrainingVisit? TrainingVisit = null, SavedBattleTechnique? BattleTechnique = null,
    SavedRumourVisit? RumourVisit = null, IReadOnlyList<SavedRumourNote>? RumourNotes = null,
    CampaignDelegation Delegation = CampaignDelegation.None, int DelegatedRoutineMonth = -1,
    int Steward = -1, int FieldAdvisor = -1, SavedSeasonalRoadWait? SeasonalRoadWait = null);

/// <summary>The rumour a traveller intends to investigate in a particular town.</summary>
public readonly record struct SavedRumourVisit(int Hero, int Region, int Rumour)
{
    public bool Fits(CampaignWorld world, int hero)
    {
        int id = Rumour;
        int destination = Region;
        return Hero == hero && world.IsHero(hero) && world.CharacterById(hero) is { IsAlive: true } traveller
            && world.Rumours.Any(rumour => rumour.Id == id
                && (rumour.Region == destination || world.CanCheckRumourWitness(traveller, rumour, destination)
                    || world.RumourReportOf(hero, id) is { Kind: MemoryKind.RumourFabricated, Region: var town }
                        && town == destination && world.IsRumourWitnessTown(rumour, destination)));
    }
}

/// <summary>An account the player wrote down in the town where it was heard.</summary>
public readonly record struct SavedRumourNote(int Rumour, int HeardAt)
{
    public const int Limit = 6;

    public bool Fits(CampaignWorld world, Character hero, Rumour rumour) =>
        Rumour == rumour.Id && world.IsHero(hero.Id) && hero.IsAlive
        && !rumour.Debunked && world.Day - rumour.Day <= CampaignWorld.RumourDays && rumour.Planter != hero.Id
        && world.HasTown(HeardAt) && world.RumourKnownAt(rumour, HeardAt);
}

/// <summary>The technique selected for one pending campaign battle.</summary>
public readonly record struct SavedBattleTechnique(int Battle, BattleTechniqueChoice Choice)
{
    internal bool FitsBattle(CampaignWorld world, int hero, int faction, PendingBattle battle) =>
        Battle == battle.Id && (Choice.ArmyId == battle.ArmyA || Choice.ArmyId == battle.ArmyB)
        && world.ArmyById(Choice.ArmyId) is { IsAlive: true } army
        && (hero >= 0 ? army.General == hero && world.IsHero(hero) : faction >= 0 && army.Faction == faction)
        && world.CharacterById(army.General) is { IsAlive: true } person && world.FitsTechniqueChoice(army, Choice)
        && (Choice.SignaturePath.HasValue || world.GeneralTrainingOf(person) is { Learned: true });
}

/// <summary>The outcome of a fight already played while the campaign waits for another battle at the same tick.</summary>
public sealed record SavedBattleResult(int BattleId, int Winner, IReadOnlyList<int> SurvivorsA, IReadOnlyList<int> SurvivorsB, bool PlayerReview)
{
    public IReadOnlyList<BattleTechniquePractice> TechniquePractice { get; init; } = [];
    public IReadOnlyList<BattleTechniqueUse> TechniqueUses { get; init; } = [];
    public IReadOnlyList<int> SevereWoundsA { get; init; } = [];
    public IReadOnlyList<int> SevereWoundsB { get; init; } = [];

    public BattleResultCommand Command(int tick, int playerId, int sequence) => new()
    {
        Tick = tick,
        PlayerId = playerId,
        Sequence = sequence,
        BattleId = BattleId,
        Winner = Winner,
        SurvivorsA = SurvivorsA,
        SurvivorsB = SurvivorsB,
        TechniquePractice = TechniquePractice,
        TechniqueUses = TechniqueUses,
        SevereWoundsA = SevereWoundsA,
        SevereWoundsB = SevereWoundsB,
    };
}

public enum SavedArmyManeuverKind : byte { March, Halt, Pursue }

/// <summary>A player's army order waiting for the next campaign tick.</summary>
public readonly record struct SavedArmyManeuver(SavedArmyManeuverKind Kind, int Army, int Target = -1, int Via = -1,
    IReadOnlyList<int>? FixedPath = null)
{
    public static SavedArmyManeuver? FromCommand(CampaignWorld world, SimCommand command) => command switch
    {
        ArmyMoveCommand move when world.TryGetRegionIndex(move.Target, out int target)
            && (move.Via is null || world.TryGetRegionIndex(move.Via.Value, out _))
            => new SavedArmyManeuver(SavedArmyManeuverKind.March, move.ArmyId, target,
                move.Via is { } via ? world.RegionIndexOf(via) : -1, move.FixedPath),
        ArmyHaltCommand halt => new SavedArmyManeuver(SavedArmyManeuverKind.Halt, halt.ArmyId,
            halt.SupplyMarch?.Camp ?? -1, FixedPath: halt.SupplyMarch?.Path),
        ArmyPursueCommand pursue => new SavedArmyManeuver(SavedArmyManeuverKind.Pursue, pursue.ArmyId, pursue.TargetArmyId),
        _ => null,
    };

    public SimCommand Command(CampaignWorld world, int playerId, int sequence) => Kind switch
    {
        SavedArmyManeuverKind.March => new ArmyMoveCommand
        {
            Tick = world.Tick, PlayerId = playerId, Sequence = sequence, ArmyId = Army,
            Target = world.RegionData(Target).Id, Via = Via >= 0 ? world.RegionData(Via).Id : null, FixedPath = FixedPath,
        },
        SavedArmyManeuverKind.Halt => new ArmyHaltCommand
        {
            Tick = world.Tick, PlayerId = playerId, Sequence = sequence, ArmyId = Army,
            SupplyMarch = FixedPath is { } path ? new SavedSupplyMarch(Army, Target, path) : null,
        },
        SavedArmyManeuverKind.Pursue => new ArmyPursueCommand
        {
            Tick = world.Tick, PlayerId = playerId, Sequence = sequence, ArmyId = Army, TargetArmyId = Target,
        },
        _ => throw new InvalidDataException("Unknown saved army order."),
    };
}

/// <summary>The untraveled part of a march set aside for a supply stop.</summary>
public sealed record SavedSupplyMarch(int Army, int Camp, IReadOnlyList<int> Path);

public enum BattleReviewCommanderStatus : byte { None, Killed, Captured, Escaped }

/// <summary>The player's report of a resolved battle, kept outside the simulation snapshot.</summary>
public sealed record SavedBattleReview(int BattleId, int Tick, int Region, int Army, int Commander, int Deployed,
    int Remaining, int WinningArmy, int RetreatTo, BattleReviewCommanderStatus CommanderStatus, int EscapeRegion, int PursuitArmy = -1)
{
    public const int Limit = 6;
    public const int Lifetime = 2 * CampaignWorld.TicksPerDay;
    public const int TechniqueLifetime = 14 * CampaignWorld.TicksPerDay;
    public IReadOnlyList<BattleTechniqueUse> TechniqueUses { get; init; } = [];
    public BattleWoundImpact? Wounds { get; init; }

    public bool HasRecentTechniqueUse(int tick) => TechniqueUses.Count > 0 && tick - Tick is >= 0 and <= TechniqueLifetime;
}

/// <summary>A dialogue line the player actually heard, kept outside the simulation.</summary>
public readonly record struct SavedConversationTurn(int Tick, int Actor, int Person, string Name, string Question, string Answer)
{
    public const int MaxTurns = 24;
    public const int MaxTurnsPerPair = 5;
    public const int MaxNameLength = 256;
    public const int MaxQuestionLength = 768;
    public const int MaxAnswerLength = 4096;
}

/// <summary>A recent market posting shown in the player's town and relief card.</summary>
public readonly record struct SavedFrontierRelief(int Tick, int Wagon, int From, int To, ContentId Commodity, int Units);

/// <summary>A hero's pinned route and optional later destination. These are player plans, not simulation orders.</summary>
public sealed record CampaignRoadPlan(int Hero, int Origin, IReadOnlyList<int> Stops, RoadLead? Lead, int NextDestination = -1,
    RoadContinuationPreference NextPreference = RoadContinuationPreference.Fastest)
{
    public RoadRestStop? Shelter { get; init; }
}

/// <summary>A paused or active wait at the next crossing of a pinned journey.</summary>
public readonly record struct SavedSeasonalRoadWait(int Hero, int Region, int Destination, int Opening)
{
    internal SavedSeasonalRoadWait? Resolve(CampaignWorld world, int heroId, CampaignRoadPlan? road)
    {
        if (Hero != heroId || !world.IsHero(Hero) || Opening < world.Tick
            || world.CharacterById(Hero) is not { IsAlive: true, TravelTo: < 0 } hero || hero.Region != Region
            || road is not { Stops.Count: > 0 } plan || plan.Hero != Hero
            || (uint)Destination >= (uint)world.RegionCount || world.SeasonalCrossingSeason(Region, Destination) is null)
            return null;

        int next = Region == plan.Origin ? plan.Stops[0] : -1;
        for (int i = 0; i < plan.Stops.Count - 1 && next < 0; i++)
        {
            if (plan.Stops[i] == Region)
                next = plan.Stops[i + 1];
        }

        if (next != Destination || plan.Stops[^1] == Region
            || world.ForecastSeasonalWaitEnd(hero, Destination, Opening) is not int departure)
            return null;

        return this with { Opening = departure };
    }
}

/// <summary>A school the player intends to visit on a pinned journey or has just reached.</summary>
public readonly record struct SavedDojoVisit(int Hero, int Region, ContentId School, string? Technique = null);

/// <summary>The relative the player intended to meet at the journey's destination.</summary>
public readonly record struct SavedFamilyVisit(int Hero, int Region, int Person)
{
    public bool FitsJourney(CampaignWorld world, int heroId, CampaignRoadPlan? road) =>
        Hero == heroId && world.IsHero(Hero) && world.CharacterById(Hero) is { IsAlive: true } hero
        && Person != Hero && world.CharacterById(Person) is { IsAlive: true } && world.HasTown(Region)
        && (world.LocationOf(hero) == Region && hero.TravelTo < 0 || road?.Stops[^1] == Region);
}

/// <summary>A lesson the player intends to take upon arrival.</summary>
public readonly record struct SavedTrainingVisit(int Hero, int Region, ContentId Activity, string? Technique = null)
{
    public bool FitsJourney(CampaignWorld world, int heroId, CampaignRoadPlan? road) =>
        Hero == heroId && world.IsHero(Hero) && world.CharacterById(Hero) is { IsAlive: true } hero
        && world.HasTown(Region)
        && (world.LocationOf(hero) == Region && hero.TravelTo < 0
            || road is { Stops.Count: > 0 } plan && plan.Hero == Hero && plan.Stops[^1] == Region);
}

/// <summary>
/// The on-disk form of a campaign in progress: a magic number, the format version, the header, the client's extras and
/// the world's own snapshot. A world is restored by building it from the same setup and loading the snapshot into it,
/// so a save stays small and the world's rules for <see cref="CampaignWorld.Load"/> stay the single source of truth.
/// </summary>
public static class CampaignSaveFile
{
    /// <summary>The latest campaign save envelope.</summary>
    public const int Version = BattleChargeMitigationVersion;
    private const int OriginalVersion = 1;
    private const int RoadPlanVersion = 2;
    private const int AnnalsVersion = 3;
    private const int FrontierReliefVersion = 4;
    private const int ConversationVersion = 5;
    private const int BattleResultsVersion = 6;
    private const int BattleReviewsVersion = 7;
    private const int ArmyManeuversVersion = 8;
    private const int SupplyMarchesVersion = 9;
    private const int DojoVisitVersion = 10;
    private const int ChronicleLocationsVersion = 11;
    private const int ChroniclePeopleVersion = 12;
    private const int FamilyVisitVersion = 13;
    private const int TrainingVisitVersion = 14;
    private const int BattleTechniqueVersion = 15;
    private const int BattleSignatureVersion = 16;
    private const int BattlePracticeVersion = 17;
    private const int RumourVisitVersion = 18;
    private const int BattleWoundsVersion = 19;
    private const int RumourNotesVersion = 20;
    private const int BattlePursuitVersion = 21;
    private const int BattleSignatureSlotVersion = 22;
    private const int OnwardRoadPreferenceVersion = 23;
    private const int DelegationVersion = 24;
    private const int CautiousOnwardRoadVersion = 25;
    private const int NamedDelegationVersion = 26;
    private const int SecondBattleSignatureVersion = 27;
    private const int BattleTechniqueReviewVersion = 28;
    private const int BattleTechniqueProfileVersion = 29;
    private const int SeasonalRoadWaitVersion = 30;
    private const int BattleReviewWoundsVersion = 31;
    private const int RoadShelterPlanVersion = 32;
    private const int BattleTechniqueEffectsVersion = 33;
    private const int TrainingVisitTechniqueVersion = 34;
    private const int BattleChargeMitigationVersion = 35;
    private const int MaxChroniclePeoplePerLine = 4;

    private const uint Magic = 0x5653_4E48; // "HNSV" little-endian

    public static byte[] Write(CampaignSaveHeader header, CampaignSaveExtras extras, CampaignWorld world)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(extras);
        ArgumentNullException.ThrowIfNull(world);
        var writer = new SimWriter(64 * 1024);
        if (extras.AnnalsRunId == Guid.Empty)
        {
            throw new ArgumentException("An annals campaign identifier cannot be empty.", nameof(extras));
        }

        writer.WriteUInt32(Magic);
        bool hasSupplyRoutes = extras.SupplyMarches is { Count: > 0 }
            || (extras.ArmyManeuvers?.Any(order => order.FixedPath is not null) ?? false);
        SavedRumourNote[]? notes = ValidRumourNotes(world, header.HeroId, extras.RumourNotes);
        bool hasTechniqueProfiles = extras.BattleReviews?.Any(report => report.TechniqueUses.Any(use => use.Profile.HasValue)) == true
            || extras.BattleResults?.Any(result => result.TechniqueUses.Any(use => use.Profile.HasValue)) == true;
        SavedSeasonalRoadWait? seasonalWait = extras.SeasonalRoadWait?.Resolve(world, header.HeroId, extras.RoadPlan);
        bool hasTechniqueEffects = extras.BattleReviews?.Any(report => report.TechniqueUses.Any(use => use.Effects != default)) == true
            || extras.BattleResults?.Any(result => result.TechniqueUses.Any(use => use.Effects != default)) == true;
        bool hasChargeMitigation = extras.BattleReviews?.Any(report => report.TechniqueUses.Any(use => use.Effects.ChargeHitsWeakened > 0)) == true
            || extras.BattleResults?.Any(result => result.TechniqueUses.Any(use => use.Effects.ChargeHitsWeakened > 0)) == true;
        int version = hasChargeMitigation ? BattleChargeMitigationVersion
            : extras.DojoVisit?.Technique is not null || extras.TrainingVisit?.Technique is not null ? TrainingVisitTechniqueVersion
            : hasTechniqueEffects ? BattleTechniqueEffectsVersion
            : extras.RoadPlan?.Shelter is not null ? RoadShelterPlanVersion
            : extras.BattleReviews?.Any(report => report.Wounds.HasValue) == true ? BattleReviewWoundsVersion
            : seasonalWait.HasValue ? SeasonalRoadWaitVersion
            : hasTechniqueProfiles ? BattleTechniqueProfileVersion
            : extras.BattleReviews?.Any(report => report.TechniqueUses.Count > 0) == true
            || extras.BattleResults?.Any(result => result.TechniqueUses.Count > 0) == true ? BattleTechniqueReviewVersion
            : extras.BattleTechnique?.Choice.SecondSignaturePath is not null ? SecondBattleSignatureVersion
            : extras.Steward >= 0 || extras.FieldAdvisor >= 0 ? NamedDelegationVersion
            : extras.RoadPlan is { NextDestination: >= 0, NextPreference: RoadContinuationPreference.FewerBanditReports }
            ? CautiousOnwardRoadVersion
            : extras.Delegation != CampaignDelegation.None ? DelegationVersion
            : extras.RoadPlan is { NextDestination: >= 0, NextPreference: RoadContinuationPreference.LowestToll } ? OnwardRoadPreferenceVersion
            : extras.BattleTechnique?.Choice.SignatureSlot is not null ? BattleSignatureSlotVersion
            : extras.BattleReviews?.Any(report => report.PursuitArmy >= 0) == true ? BattlePursuitVersion
            : notes is { Length: > 0 } ? RumourNotesVersion
            : extras.BattleResults?.Any(result => result.SevereWoundsA.Count > 0 || result.SevereWoundsB.Count > 0) == true ? BattleWoundsVersion
            : extras.RumourVisit.HasValue ? RumourVisitVersion
            : extras.BattleResults?.Any(result => result.TechniquePractice.Count > 0) == true ? BattlePracticeVersion
            : extras.BattleTechnique?.Choice.SignaturePath is not null ? BattleSignatureVersion
            : extras.BattleTechnique is not null ? BattleTechniqueVersion
            : extras.TrainingVisit is not null ? TrainingVisitVersion
            : extras.FamilyVisit is not null ? FamilyVisitVersion
            : extras.ChroniclePeople is { Count: > 0 } ? ChroniclePeopleVersion
            : extras.ChronicleLocations is { Count: > 0 } ? ChronicleLocationsVersion
            : extras.DojoVisit is not null ? DojoVisitVersion
            : hasSupplyRoutes ? SupplyMarchesVersion
            : extras.ArmyManeuvers is { Count: > 0 } ? ArmyManeuversVersion
            : extras.BattleReviews is { Count: > 0 } ? BattleReviewsVersion
            : extras.BattleResults is { Count: > 0 } ? BattleResultsVersion
            : extras.Conversations is { Count: > 0 } ? ConversationVersion
            : extras.FrontierRelief is { Count: > 0 } ? FrontierReliefVersion
            : extras.AnnalsRunId is not null ? AnnalsVersion
            : extras.RoadPlan is not null ? RoadPlanVersion : OriginalVersion;
        writer.WriteInt32(version);
        writer.WriteString(header.Scenario);
        writer.WriteString(header.Left);
        writer.WriteString(header.Right);
        writer.WriteUInt64(header.Seed);
        writer.WriteInt32(header.PlayerFaction);
        writer.WriteInt32(header.HeroId);
        writer.WriteString(header.ContentVersion);
        writer.WriteString(header.Title);
        writer.WriteString(header.Subtitle);
        writer.WriteString(header.SavedAt);
        writer.WriteInt32(world.Tick);

        writer.WriteInt32(extras.Chronicle.Count);
        for (int i = 0; i < extras.Chronicle.Count; i++)
        {
            writer.WriteString(extras.Chronicle[i]);
        }

        writer.WriteInt32(extras.AnsweredBattles.Count);
        for (int i = 0; i < extras.AnsweredBattles.Count; i++)
        {
            writer.WriteInt32(extras.AnsweredBattles[i]);
        }

        if (version >= FrontierReliefVersion)
        {
            writer.WriteBool(extras.AnnalsRunId.HasValue);
        }
        if (extras.AnnalsRunId is Guid run)
        {
            writer.WriteString(run.ToString("N"));
        }
        if (version >= AnnalsVersion)
        {
            writer.WriteBool(extras.RoadPlan is not null);
        }

        if (extras.RoadPlan is { } plan)
        {
            WriteRoadPlan(writer, plan, version);
        }

        if (version >= FrontierReliefVersion)
        {
            WriteFrontierRelief(writer, extras.FrontierRelief ?? Array.Empty<SavedFrontierRelief>());
        }
        if (version >= ConversationVersion)
        {
            WriteConversations(writer, extras.Conversations ?? Array.Empty<SavedConversationTurn>());
        }
        if (version >= BattleResultsVersion)
        {
            IReadOnlyList<SavedBattleResult> results = extras.BattleResults ?? Array.Empty<SavedBattleResult>();
            ValidateBattleResults(world, results);
            WriteBattleResults(writer, results, version);
        }
        if (version >= BattleReviewsVersion)
        {
            WriteBattleReviews(writer, extras.BattleReviews ?? Array.Empty<SavedBattleReview>(), version);
        }
        if (version >= ArmyManeuversVersion)
        {
            WriteArmyManeuvers(writer, extras.ArmyManeuvers ?? Array.Empty<SavedArmyManeuver>(), version >= SupplyMarchesVersion);
        }
        if (version >= SupplyMarchesVersion)
        {
            WriteSupplyMarches(writer, extras.SupplyMarches ?? Array.Empty<SavedSupplyMarch>());
        }
        if (version >= ChronicleLocationsVersion)
        {
            writer.WriteBool(extras.DojoVisit.HasValue);
        }
        if (extras.DojoVisit is { } visit)
        {
            writer.WriteInt32(visit.Hero);
            writer.WriteInt32(visit.Region);
            writer.WriteString(visit.School.ToString());
            if (version >= TrainingVisitTechniqueVersion)
                writer.WriteString(visit.Technique ?? string.Empty);
        }
        if (version >= ChronicleLocationsVersion)
        {
            WriteChronicleLocations(writer, extras.ChronicleLocations, extras.Chronicle.Count, world.RegionCount);
        }
        if (version >= ChroniclePeopleVersion)
        {
            WriteChroniclePeople(writer, extras.ChroniclePeople, extras.Chronicle.Count);
        }
        if (version >= TrainingVisitVersion)
        {
            writer.WriteBool(extras.FamilyVisit.HasValue);
        }
        if (extras.FamilyVisit is { } family)
        {
            writer.WriteInt32(family.Hero);
            writer.WriteInt32(family.Region);
            writer.WriteInt32(family.Person);
        }
        if (version >= BattleTechniqueVersion)
        {
            writer.WriteBool(extras.TrainingVisit.HasValue);
        }
        if (extras.TrainingVisit is { } training)
        {
            writer.WriteInt32(training.Hero);
            writer.WriteInt32(training.Region);
            writer.WriteString(training.Activity.ToString());
            if (version >= TrainingVisitTechniqueVersion)
                writer.WriteString(training.Technique ?? string.Empty);
        }
        if (version >= BattlePracticeVersion)
            writer.WriteBool(extras.BattleTechnique.HasValue);
        if (extras.BattleTechnique is { } technique)
        {
            writer.WriteInt32(technique.Battle);
            writer.WriteInt32(technique.Choice.ArmyId);
            writer.WriteBool(technique.Choice.EquipSignature);
            if (version >= BattlePracticeVersion)
                writer.WriteBool(technique.Choice.SignaturePath.HasValue);
            if (technique.Choice.SignaturePath is { } signature)
                writer.WriteString(signature.Value);
            if (version >= BattleSignatureSlotVersion)
                writer.WriteInt32(technique.Choice.SignatureSlot ?? -1);
            if (version >= SecondBattleSignatureVersion)
            {
                writer.WriteBool(technique.Choice.SecondSignaturePath.HasValue);
                if (technique.Choice.SecondSignaturePath is { } second)
                    writer.WriteString(second.Value);
            }
        }
        if (version >= BattleWoundsVersion)
            writer.WriteBool(extras.RumourVisit.HasValue);
        if (extras.RumourVisit is { } rumour)
        {
            writer.WriteInt32(rumour.Hero);
            writer.WriteInt32(rumour.Region);
            writer.WriteInt32(rumour.Rumour);
        }
        if (version >= RumourNotesVersion)
        {
            writer.WriteInt32(notes?.Length ?? 0);
            foreach (SavedRumourNote note in notes ?? [])
            {
                writer.WriteInt32(note.Rumour);
                writer.WriteInt32(note.HeardAt);
            }
        }
        if (version >= DelegationVersion)
        {
            writer.WriteInt32((int)extras.Delegation);
            writer.WriteInt32(extras.DelegatedRoutineMonth);
        }

        if (version >= NamedDelegationVersion)
        {
            writer.WriteInt32(extras.Steward);
            writer.WriteInt32(extras.FieldAdvisor);
        }

        if (version >= SeasonalRoadWaitVersion)
            writer.WriteBool(seasonalWait.HasValue);
        if (seasonalWait is { } wait)
        {
            writer.WriteInt32(wait.Hero);
            writer.WriteInt32(wait.Region);
            writer.WriteInt32(wait.Destination);
            writer.WriteInt32(wait.Opening);
        }

        world.Save(writer);
        return writer.ToArray();
    }

    /// <summary>Reads only the header, for the load list. Throws <see cref="InvalidDataException"/> on a file that is not a save.</summary>
    public static CampaignSaveHeader ReadHeader(ReadOnlyMemory<byte> data) => ReadHeader(new SimReader(data));

    /// <summary>The setup the saved world was built from, so <see cref="Restore"/> has a world of the right shape to load into.</summary>
    public static CampaignSetup SetupFor(ContentDatabase content, CampaignSaveHeader header)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(header);
        ContentId scenario = ContentId.Parse(header.Scenario);
        return scenario == CampaignSetup.BorderWarScenario
            ? CampaignSetup.BorderWar(content, header.Seed, ContentId.Parse(header.Left), ContentId.Parse(header.Right))
            : CampaignSetup.FromScenario(content, scenario, header.Seed);
    }

    /// <summary>Rebuilds the saved world and returns it with the header and extras.</summary>
    public static (CampaignSaveHeader Header, CampaignSaveExtras Extras, CampaignWorld World, CampaignSetup Setup) Restore(ContentDatabase content, ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(content);
        var reader = new SimReader(data);
        CampaignSaveHeader header = ReadHeader(reader);
        int lines = ReadCount(reader);
        var chronicle = new List<string>(lines);
        for (int i = 0; i < lines; i++)
        {
            chronicle.Add(reader.ReadString());
        }

        int answered = ReadCount(reader);
        var battles = new List<int>(answered);
        for (int i = 0; i < answered; i++)
        {
            battles.Add(reader.ReadInt32());
        }

        CampaignSetup setup = SetupFor(content, header);
        CampaignWorld world = CampaignWorld.Create(setup);
        CampaignRoadPlan? plan = null;
        Guid? annalsRunId = null;
        IReadOnlyList<SavedFrontierRelief>? relief = null;
        List<SavedConversationTurn>? conversations = null;
        IReadOnlyList<SavedBattleResult>? battleResults = null;
        List<SavedBattleReview>? battleReviews = null;
        List<SavedArmyManeuver>? armyManeuvers = null;
        List<SavedSupplyMarch>? supplyMarches = null;
        SavedDojoVisit? dojoVisit = null;
        IReadOnlyDictionary<int, int>? chronicleLocations = null;
        IReadOnlyDictionary<int, IReadOnlyList<int>>? chroniclePeople = null;
        SavedFamilyVisit? familyVisit = null;
        SavedTrainingVisit? trainingVisit = null;
        SavedBattleTechnique? battleTechnique = null;
        SavedRumourVisit? rumourVisit = null;
        SavedRumourNote[]? rumourNotes = null;
        CampaignDelegation delegation = CampaignDelegation.None;
        int delegatedRoutineMonth = -1;
        int steward = -1;
        int fieldAdvisor = -1;
        SavedSeasonalRoadWait? seasonalWait = null;
        try
        {
            bool hasPlan = header.Version == RoadPlanVersion;
            if (header.Version >= AnnalsVersion)
            {
                bool hasAnnals = header.Version == AnnalsVersion || reader.ReadBool();
                if (hasAnnals)
                {
                    if (!Guid.TryParseExact(reader.ReadString(), "N", out Guid run) || run == Guid.Empty)
                    {
                        throw new InvalidDataException("The saved campaign has an invalid annals identifier.");
                    }
                    annalsRunId = run;
                }
                hasPlan = reader.ReadBool();
            }

            if (hasPlan)
            {
                plan = ReadRoadPlan(reader, header, world);
            }

            if (header.Version >= FrontierReliefVersion)
            {
                relief = ReadFrontierRelief(reader, header, world);
            }
            if (header.Version >= ConversationVersion)
            {
                conversations = ReadConversations(reader, header.Tick);
            }
            if (header.Version >= BattleResultsVersion)
            {
                battleResults = ReadBattleResults(reader, header.Version);
            }
            if (header.Version >= BattleReviewsVersion)
            {
                battleReviews = ReadBattleReviews(reader, header.Version);
            }
            if (header.Version >= ArmyManeuversVersion)
            {
                armyManeuvers = ReadArmyManeuvers(reader, header.Version >= SupplyMarchesVersion);
            }
            if (header.Version >= SupplyMarchesVersion)
            {
                supplyMarches = ReadSupplyMarches(reader);
            }

            if (header.Version == DojoVisitVersion || (header.Version >= ChronicleLocationsVersion && reader.ReadBool()))
            {
                int hero = reader.ReadInt32();
                int region = reader.ReadInt32();
                if (!ContentId.TryParse(reader.ReadString(), out ContentId dojo))
                    throw new InvalidDataException("The save has an invalid school identifier.");
                string? skill = header.Version >= TrainingVisitTechniqueVersion ? reader.ReadString(160) : null;
                dojoVisit = new SavedDojoVisit(hero, region, dojo, string.IsNullOrEmpty(skill) ? null : skill);
            }

            if (header.Version >= ChronicleLocationsVersion)
            {
                chronicleLocations = ReadChronicleLocations(reader, lines, world.RegionCount);
            }
            if (header.Version >= ChroniclePeopleVersion)
            {
                chroniclePeople = ReadChroniclePeople(reader, lines);
            }
            if (header.Version == FamilyVisitVersion || header.Version >= TrainingVisitVersion && reader.ReadBool())
            {
                familyVisit = new SavedFamilyVisit(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            }
            if (header.Version == TrainingVisitVersion || header.Version >= BattleTechniqueVersion && reader.ReadBool())
            {
                int hero = reader.ReadInt32();
                int town = reader.ReadInt32();
                if (!ContentId.TryParse(reader.ReadString(), out ContentId activity))
                    throw new InvalidDataException("The save has an invalid activity identifier.");
                string? skill = header.Version >= TrainingVisitTechniqueVersion ? reader.ReadString(160) : null;
                trainingVisit = new SavedTrainingVisit(hero, town, activity, string.IsNullOrEmpty(skill) ? null : skill);
            }
            if (header.Version >= BattleTechniqueVersion && (header.Version < BattlePracticeVersion || reader.ReadBool()))
            {
                int battle = reader.ReadInt32();
                int army = reader.ReadInt32();
                bool equip = reader.ReadBool();
                ContentId? signature = null;
                if (header.Version >= BattleSignatureVersion && (header.Version < BattlePracticeVersion || reader.ReadBool()))
                {
                    if (!equip || !ContentId.TryParse(reader.ReadString(), out ContentId path) || path.Category != "skillpath")
                        throw new InvalidDataException("The save has an invalid battle technique identifier.");
                    signature = path;
                }
                int slot = header.Version >= BattleSignatureSlotVersion ? reader.ReadInt32() : -1;
                if (slot < -1 || slot >= GeneralArchetype.MaxSkills)
                    throw new InvalidDataException("The save has an invalid battle technique slot.");
                ContentId? second = null;
                if (header.Version >= SecondBattleSignatureVersion && reader.ReadBool())
                {
                    if (signature is null || slot < 0 || !ContentId.TryParse(reader.ReadString(), out ContentId secondPath)
                        || secondPath.Category != "skillpath")
                        throw new InvalidDataException("The save has an invalid second battle technique identifier.");
                    second = secondPath;
                }
                battleTechnique = new SavedBattleTechnique(battle, new BattleTechniqueChoice(army, equip, signature,
                    slot >= 0 ? slot : null, second));
            }
            if (header.Version >= RumourVisitVersion
                && (header.Version < BattleWoundsVersion || reader.ReadBool()))
                rumourVisit = new SavedRumourVisit(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            if (header.Version >= RumourNotesVersion)
            {
                int count = reader.ReadInt32();
                if (count is < 0 or > SavedRumourNote.Limit)
                    throw new InvalidDataException("The save has an invalid rumour note count.");
                rumourNotes = new SavedRumourNote[count];
                for (int i = 0; i < count; i++)
                    rumourNotes[i] = new SavedRumourNote(reader.ReadInt32(), reader.ReadInt32());
            }
            if (header.Version >= DelegationVersion)
            {
                delegation = (CampaignDelegation)reader.ReadInt32();
                delegatedRoutineMonth = reader.ReadInt32();
                if ((delegation & ~CampaignDelegation.All) != 0 || delegatedRoutineMonth < -1)
                    throw new InvalidDataException("The save has invalid delegation settings.");
            }

            if (header.Version >= NamedDelegationVersion)
            {
                steward = reader.ReadInt32();
                fieldAdvisor = reader.ReadInt32();
                if (steward < -1 || fieldAdvisor < -1)
                    throw new InvalidDataException("The save has an invalid advisor identifier.");
            }

            if (header.Version >= SeasonalRoadWaitVersion && reader.ReadBool())
                seasonalWait = new SavedSeasonalRoadWait(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());

            world.Load(reader);
            delegatedRoutineMonth = Math.Min(delegatedRoutineMonth, world.MonthIndex(world.Day));
            if (battleResults is not null)
            {
                ValidateBattleResults(world, battleResults);
            }
        }
        catch (Exception ex) when (ex is not InvalidDataException)
        {
            throw new InvalidDataException("The saved world does not fit this build of the game.", ex);
        }

        if (world.Tick != header.Tick)
        {
            throw new InvalidDataException($"The saved world stops at tick {world.Tick}, but its header says {header.Tick}.");
        }

        conversations?.RemoveAll(turn => world.CharacterById(turn.Actor) is null || world.CharacterById(turn.Person) is null);
        if (battleReviews is not null)
        {
            var seen = new HashSet<int>();
            battleReviews = battleReviews.Where(report => ValidBattleReview(world, report) && seen.Add(report.BattleId))
                .OrderBy(report => report.Tick).ToList();
        }
        CampaignRoadPlan? road = ValidateRoadPlan(world, plan);
        return (header, new CampaignSaveExtras(chronicle, battles, road, annalsRunId, relief, conversations,
            battleResults, battleReviews, armyManeuvers?.Where(order => ValidArmyManeuver(world, order)).ToArray(),
            supplyMarches?.Where(plan => ValidSupplyMarch(world, plan)).ToArray(),
            dojoVisit is { } visit && ValidDojoVisit(world, header.HeroId, road, visit) ? visit : null,
            chronicleLocations, chroniclePeople,
            familyVisit is { } family && family.FitsJourney(world, header.HeroId, road) ? family : null,
            trainingVisit is { } training && content.TryGetActivity(training.Activity, out _)
                && training.FitsJourney(world, header.HeroId, road) ? training : null,
            battleTechnique is { } technique && !battles.Contains(technique.Battle)
                && battleResults?.Any(result => result.BattleId == technique.Battle) != true
                && world.PendingBattles.Any(battle => technique.FitsBattle(world, header.HeroId, header.PlayerFaction, battle))
                ? technique : null,
            rumourVisit is { } rumour && rumour.Fits(world, header.HeroId) ? rumour : null,
            ValidRumourNotes(world, header.HeroId, rumourNotes), delegation, delegatedRoutineMonth,
            world.CharacterById(steward) is not null ? steward : -1,
            world.CharacterById(fieldAdvisor) is not null ? fieldAdvisor : -1,
            seasonalWait?.Resolve(world, header.HeroId, road)), world, setup);
    }

    private static SavedRumourNote[]? ValidRumourNotes(CampaignWorld world, int heroId, IReadOnlyList<SavedRumourNote>? notes)
    {
        if (notes is null || world.CharacterById(heroId) is not { IsAlive: true } hero)
            return null;

        return notes.Where(note => world.Rumours.Any(rumour => note.Fits(world, hero, rumour)))
            .DistinctBy(note => note.Rumour).Take(SavedRumourNote.Limit).ToArray();
    }

    private static void WriteChronicleLocations(SimWriter writer, IReadOnlyDictionary<int, int>? locations, int lines, int regions)
    {
        writer.WriteInt32(locations?.Count ?? 0);
        if (locations is null)
        {
            return;
        }

        foreach ((int line, int region) in locations.OrderBy(location => location.Key))
        {
            if ((uint)line >= (uint)lines || (uint)region >= (uint)regions)
            {
                throw new ArgumentException("A chronicle location must refer to a saved line and a region in the campaign.", nameof(locations));
            }

            writer.WriteInt32(line);
            writer.WriteInt32(region);
        }
    }

    private static Dictionary<int, int> ReadChronicleLocations(SimReader reader, int lines, int regions)
    {
        int count = ReadCount(reader);
        if (count > lines || count > reader.Remaining / (2 * sizeof(int)))
        {
            throw new InvalidDataException("The save has an invalid number of chronicle locations.");
        }

        var locations = new Dictionary<int, int>(count);
        for (int i = 0; i < count; i++)
        {
            int line = reader.ReadInt32();
            int region = reader.ReadInt32();
            if ((uint)line < (uint)lines && (uint)region < (uint)regions)
            {
                locations.TryAdd(line, region);
            }
        }

        return locations;
    }

    private static void WriteChroniclePeople(SimWriter writer, IReadOnlyDictionary<int, IReadOnlyList<int>>? people, int lines)
    {
        writer.WriteInt32(people?.Count ?? 0);
        if (people is null)
        {
            return;
        }

        foreach ((int line, IReadOnlyList<int> named) in people.OrderBy(item => item.Key))
        {
            if ((uint)line >= (uint)lines || named.Count is < 1 or > MaxChroniclePeoplePerLine || named.Any(id => id < 0))
            {
                throw new ArgumentException("Invalid people for a saved chronicle line.", nameof(people));
            }

            writer.WriteInt32(line);
            writer.WriteInt32(named.Count);
            foreach (int person in named)
            {
                writer.WriteInt32(person);
            }
        }
    }

    private static Dictionary<int, IReadOnlyList<int>> ReadChroniclePeople(SimReader reader, int lines)
    {
        int count = ReadCount(reader);
        if (count > lines || count > reader.Remaining / (3 * sizeof(int)))
        {
            throw new InvalidDataException("The save has an invalid number of chronicle lines naming people.");
        }

        var people = new Dictionary<int, IReadOnlyList<int>>(count);
        for (int i = 0; i < count; i++)
        {
            int line = reader.ReadInt32();
            int names = ReadCount(reader);
            if ((uint)line >= (uint)lines || names is < 1 or > MaxChroniclePeoplePerLine || names > reader.Remaining / sizeof(int))
            {
                throw new InvalidDataException("The save has invalid people for a saved chronicle line.");
            }

            var named = new int[names];
            for (int n = 0; n < names; n++)
            {
                named[n] = reader.ReadInt32();
            }

            if (named.Any(id => id < 0) || !people.TryAdd(line, named))
            {
                throw new InvalidDataException("The save has invalid people for a saved chronicle line.");
            }
        }

        return people;
    }

    private static void WriteBattleResults(SimWriter writer, IReadOnlyList<SavedBattleResult> results, int version)
    {
        writer.WriteInt32(results.Count);
        foreach (SavedBattleResult result in results)
        {
            writer.WriteInt32(result.BattleId);
            writer.WriteInt32(result.Winner);
            writer.WriteBool(result.PlayerReview);
            WriteRoster(result.SurvivorsA);
            WriteRoster(result.SurvivorsB);
            if (version >= BattlePracticeVersion)
            {
                writer.WriteInt32(result.TechniquePractice.Count);
                foreach (BattleTechniquePractice practice in result.TechniquePractice)
                {
                    writer.WriteInt32(practice.Army);
                    writer.WriteString(practice.Skill);
                    writer.WriteInt32(practice.Points);
                }
            }
            if (version >= BattleWoundsVersion)
            {
                WriteRoster(result.SevereWoundsA);
                WriteRoster(result.SevereWoundsB);
            }
            if (version >= BattleTechniqueReviewVersion)
                WriteTechniqueUses(writer, result.TechniqueUses, version);
        }

        void WriteRoster(IReadOnlyList<int> roster)
        {
            writer.WriteInt32(roster.Count);
            foreach (int count in roster)
                writer.WriteInt32(count);
        }
    }

    private static IReadOnlyList<SavedBattleResult> ReadBattleResults(SimReader reader, int version)
    {
        int count = ReadCount(reader);
        const int minimumResultBytes = sizeof(int) * 4 + sizeof(byte);
        if (count > reader.Remaining / minimumResultBytes)
            throw new InvalidDataException("The save has a truncated set of battle results.");

        var results = new List<SavedBattleResult>(count);
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            int winner = reader.ReadInt32();
            bool playerReview = reader.ReadBool();
            var result = new SavedBattleResult(id, winner, ReadRoster(), ReadRoster(), playerReview);
            if (version >= BattlePracticeVersion)
            {
                int length = reader.ReadInt32();
                if (length is < 0 or > Battle.General.MaxSkills * 2)
                    throw new InvalidDataException("The save has an invalid set of battle practice results.");
                var practice = new BattleTechniquePractice[length];
                for (int j = 0; j < length; j++)
                    practice[j] = new BattleTechniquePractice(reader.ReadInt32(), reader.ReadString(160), reader.ReadInt32());
                result = result with { TechniquePractice = practice };
            }
            if (version >= BattleWoundsVersion)
                result = result with { SevereWoundsA = ReadRoster(), SevereWoundsB = ReadRoster() };
            if (version >= BattleTechniqueReviewVersion)
                result = result with { TechniqueUses = ReadTechniqueUses(reader, version) };
            results.Add(result);
        }
        return results;

        int[] ReadRoster()
        {
            int length = ReadCount(reader);
            if (length > reader.Remaining / sizeof(int))
                throw new InvalidDataException("The save has a truncated battle roster.");

            var survivors = new int[length];
            for (int j = 0; j < survivors.Length; j++)
                survivors[j] = reader.ReadInt32();
            return survivors;
        }
    }

    private static void ValidateBattleResults(CampaignWorld world, IReadOnlyList<SavedBattleResult> results)
    {
        var pending = world.PendingBattles.ToDictionary(battle => battle.Id);
        var seen = new HashSet<int>();
        foreach (SavedBattleResult result in results)
        {
            if (!seen.Add(result.BattleId) || !pending.TryGetValue(result.BattleId, out PendingBattle? battle)
                || result.Winner is < 0 or > BattleOutcome.Draw)
            {
                throw new InvalidDataException("The save has an invalid or duplicate result for a waiting battle.");
            }

            Assault? assault = CampaignBattles.AssaultOf(world, battle);
            ValidateRoster(battle.ArmyA, result.SurvivorsA, assault);
            ValidateRoster(battle.ArmyB, result.SurvivorsB, assault);
            ValidateWounds(result.SurvivorsA, result.SevereWoundsA);
            ValidateWounds(result.SurvivorsB, result.SevereWoundsB);
            var practice = new HashSet<(int Army, string Skill)>();
            if (result.TechniquePractice.Count > Battle.General.MaxSkills * 2
                || result.TechniquePractice.Any(effort => effort.Army is < 0 or > 1
                    || string.IsNullOrWhiteSpace(effort.Skill) || System.Text.Encoding.UTF8.GetByteCount(effort.Skill) > 160
                    || effort.Points is < 1 or > BattleTechniquePractice.MaxPoints || !practice.Add((effort.Army, effort.Skill))))
                throw new InvalidDataException("The save has invalid battle practice results.");
        }

        static void ValidateWounds(IReadOnlyList<int> survivors, IReadOnlyList<int> wounds)
        {
            if (wounds.Count == 0)
                return;
            if (wounds.Count != survivors.Count)
                throw new InvalidDataException("The saved wounds do not match the battle roster.");
            for (int i = 0; i < wounds.Count; i++)
            {
                if (wounds[i] < 0 || wounds[i] > survivors[i])
                    throw new InvalidDataException("The saved wounded count exceeds that squad's survivors or is negative.");
            }
        }

        void ValidateRoster(int armyId, IReadOnlyList<int> survivors, Assault? assault)
        {
            if (world.ArmyById(armyId) is not { } army || survivors.Count < army.Squads.Count)
                throw new InvalidDataException("The saved battle result does not match its army.");

            int i = 0;
            for (; i < army.Squads.Count; i++)
                ValidateCount(survivors[i], army.Squads[i].Count);

            if (survivors.Count == i)
                return;

            if (assault is not { Manor: int manor, Defender: var defender } || defender != armyId
                || world.ManorById(manor) is not { } site)
            {
                throw new InvalidDataException("The saved battle result has unexpected garrison troops.");
            }

            IReadOnlyList<(ContentId Unit, int Count)> garrison = world.GarrisonBlocks(site, army.Culture);
            if (survivors.Count != i + garrison.Count)
                throw new InvalidDataException("The saved battle result does not match its garrison.");

            foreach (var (_, count) in garrison)
                ValidateCount(survivors[i++], count);
        }

        static void ValidateCount(int survivors, int deployed)
        {
            if (survivors < 0 || survivors > deployed)
                throw new InvalidDataException("The saved battle result has an invalid number of survivors.");
        }
    }

    private static void WriteArmyManeuvers(SimWriter writer, IReadOnlyList<SavedArmyManeuver> orders, bool fixedPaths)
    {
        writer.WriteInt32(orders.Count);
        foreach (SavedArmyManeuver order in orders)
        {
            writer.WriteByte((byte)order.Kind);
            writer.WriteInt32(order.Army);
            writer.WriteInt32(order.Target);
            writer.WriteInt32(order.Via);
            if (fixedPaths)
                WriteMarchPath(writer, order.FixedPath ?? Array.Empty<int>());
        }
    }

    private static List<SavedArmyManeuver> ReadArmyManeuvers(SimReader reader, bool fixedPaths)
    {
        int count = ReadCount(reader);
        if (count > reader.Remaining / (sizeof(byte) + 3 * sizeof(int)))
            throw new InvalidDataException("The save has a truncated list of army orders.");

        var orders = new List<SavedArmyManeuver>(count);
        for (int i = 0; i < count; i++)
        {
            var order = new SavedArmyManeuver((SavedArmyManeuverKind)reader.ReadByte(),
                reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            int[]? route = fixedPaths ? ReadMarchPath(reader) : null;
            orders.Add(route is { Length: > 0 } ? order with { FixedPath = route } : order);
        }
        return orders;
    }

    private static bool ValidArmyManeuver(CampaignWorld world, SavedArmyManeuver order) =>
        world.ArmyById(order.Army) is { IsAlive: true } && order.Kind switch
        {
            SavedArmyManeuverKind.March => (uint)order.Target < (uint)world.RegionCount
                && (order.Via == -1 || (uint)order.Via < (uint)world.RegionCount)
                && (order.FixedPath is not { } path || (order.Via == -1 && ValidMarchPath(world, path) && path[^1] == order.Target)),
            SavedArmyManeuverKind.Halt => order.FixedPath is not { } path
                || ((uint)order.Target < (uint)world.RegionCount && ValidMarchPath(world, path)),
            SavedArmyManeuverKind.Pursue => world.ArmyById(order.Target) is { IsAlive: true },
            _ => false,
        };

    private static void WriteSupplyMarches(SimWriter writer, IReadOnlyList<SavedSupplyMarch> plans)
    {
        writer.WriteInt32(plans.Count);
        foreach (SavedSupplyMarch plan in plans)
        {
            writer.WriteInt32(plan.Army);
            writer.WriteInt32(plan.Camp);
            WriteMarchPath(writer, plan.Path);
        }
    }

    private static List<SavedSupplyMarch> ReadSupplyMarches(SimReader reader)
    {
        int count = ReadCount(reader);
        if (count > reader.Remaining / (3 * sizeof(int)))
            throw new InvalidDataException("The save has a truncated list of supply stops.");

        var plans = new List<SavedSupplyMarch>(count);
        for (int i = 0; i < count; i++)
            plans.Add(new SavedSupplyMarch(reader.ReadInt32(), reader.ReadInt32(), ReadMarchPath(reader)));
        return plans;
    }

    private static void WriteMarchPath(SimWriter writer, IReadOnlyList<int> path)
    {
        writer.WriteInt32(path.Count);
        foreach (int region in path)
            writer.WriteInt32(region);
    }

    private static int[] ReadMarchPath(SimReader reader)
    {
        int count = ReadCount(reader);
        if (count > reader.Remaining / sizeof(int))
            throw new InvalidDataException("The save has a truncated march route.");

        var path = new int[count];
        for (int i = 0; i < count; i++)
            path[i] = reader.ReadInt32();
        return path;
    }

    private static bool ValidSupplyMarch(CampaignWorld world, SavedSupplyMarch plan) =>
        world.ArmyById(plan.Army) is { IsAlive: true } && (uint)plan.Camp < (uint)world.RegionCount
        && ValidMarchPath(world, plan.Path);

    private static bool ValidMarchPath(CampaignWorld world, IReadOnlyList<int> path) =>
        path.Count > 0 && path.Count <= 2 * world.RegionCount && path.All(region => (uint)region < (uint)world.RegionCount);

    private static void WriteBattleReviews(SimWriter writer, IReadOnlyList<SavedBattleReview> reports, int version)
    {
        if (reports.Count > SavedBattleReview.Limit)
            throw new ArgumentException("Too many saved battle reviews.", nameof(reports));

        writer.WriteInt32(reports.Count);
        foreach (SavedBattleReview report in reports)
        {
            writer.WriteInt32(report.BattleId);
            writer.WriteInt32(report.Tick);
            writer.WriteInt32(report.Region);
            writer.WriteInt32(report.Army);
            writer.WriteInt32(report.Commander);
            writer.WriteInt32(report.Deployed);
            writer.WriteInt32(report.Remaining);
            writer.WriteInt32(report.WinningArmy);
            writer.WriteInt32(report.RetreatTo);
            writer.WriteByte((byte)report.CommanderStatus);
            writer.WriteInt32(report.EscapeRegion);
            if (version >= BattlePursuitVersion)
                writer.WriteInt32(report.PursuitArmy);
            if (version >= BattleTechniqueReviewVersion)
                WriteTechniqueUses(writer, report.TechniqueUses, version);
            if (version >= BattleReviewWoundsVersion)
            {
                writer.WriteBool(report.Wounds.HasValue);
                if (report.Wounds is { } wounds)
                {
                    ValidateBattleReviewWounds(report, wounds);
                    writer.WriteInt32(wounds.Wounded);
                    writer.WriteInt32(wounds.MoraleLoss);
                    writer.WriteInt32(wounds.FatigueGain);
                    writer.WriteInt32(wounds.FatigueBefore);
                }
            }
        }
    }

    private static List<SavedBattleReview> ReadBattleReviews(SimReader reader, int version)
    {
        int count = ReadCount(reader);
        if (count > SavedBattleReview.Limit)
            throw new InvalidDataException("The save has too many battle reviews.");

        var reports = new List<SavedBattleReview>(count);
        for (int i = 0; i < count; i++)
        {
            var report = new SavedBattleReview(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                (BattleReviewCommanderStatus)reader.ReadByte(), reader.ReadInt32(),
                version >= BattlePursuitVersion ? reader.ReadInt32() : -1);
            if (version >= BattleTechniqueReviewVersion)
                report = report with { TechniqueUses = ReadTechniqueUses(reader, version) };
            if (version >= BattleReviewWoundsVersion && reader.ReadBool())
            {
                var wounds = new BattleWoundImpact(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
                ValidateBattleReviewWounds(report, wounds);
                report = report with { Wounds = wounds };
            }
            reports.Add(report);
        }
        return reports;
    }

    private static void ValidateBattleReviewWounds(SavedBattleReview report, BattleWoundImpact wounds)
    {
        var (maxMoraleLoss, maxFatigueGain) = CampaignWorld.BattleWoundBurden(wounds.Wounded, report.Remaining);
        if (wounds.Wounded <= 0 || wounds.Wounded > report.Remaining || wounds.MoraleLoss < 0 || wounds.MoraleLoss > maxMoraleLoss
            || wounds.FatigueGain < 0 || wounds.FatigueGain > maxFatigueGain
            || wounds.FatigueBefore < 0 || wounds.FatigueBefore > CampaignWorld.MaxFatigue - wounds.FatigueGain)
            throw new InvalidDataException("The save has invalid returning wounds in a battle review.");
    }

    private static void WriteTechniqueUses(SimWriter writer, IReadOnlyList<BattleTechniqueUse> uses, int version)
    {
        if (!ValidTechniqueUses(uses))
            throw new ArgumentException("Invalid saved technique records.", nameof(uses));

        writer.WriteInt32(uses.Count);
        foreach (BattleTechniqueUse use in uses)
        {
            writer.WriteByte((byte)use.Army);
            writer.WriteString(use.Skill);
            writer.WriteString(use.Names.Ko);
            writer.WriteString(use.Names.En);
            writer.WriteInt32(use.Casts);
            writer.WriteInt32(use.EffectiveCasts);
            writer.WriteInt32(use.DecisiveCasts);
            if (version < BattleTechniqueProfileVersion)
                continue;
            writer.WriteBool(use.Profile.HasValue);
            if (use.Profile is { } profile)
            {
                writer.WriteByte((byte)profile.Rank);
                writer.WriteInt32(profile.Power);
                writer.WriteInt32(profile.Duration);
                writer.WriteFix64(profile.Radius);
                writer.WriteInt32(profile.Cooldown);
                writer.WriteInt32(profile.Stamina);
                writer.WriteByte((byte)profile.Flourish);
            }
            if (version >= BattleTechniqueEffectsVersion)
            {
                BattleTechniqueEffects effects = use.Effects;
                writer.WriteInt32(effects.Formations);
                writer.WriteInt32(effects.SoldiersHit);
                writer.WriteInt32(effects.CommandersHit);
                writer.WriteInt32(effects.Treated);
                writer.WriteInt32(effects.SevereWoundsCleared);
                writer.WriteInt32(effects.Steadied);
                writer.WriteInt32(effects.WaveringCrossings);
                writer.WriteInt32(effects.RoutCrossings);
                if (version >= BattleChargeMitigationVersion)
                {
                    writer.WriteInt32(effects.ChargeHitsWeakened);
                    writer.WriteInt32(effects.ChargeDamagePrevented);
                }
            }
        }
    }

    private static IReadOnlyList<BattleTechniqueUse> ReadTechniqueUses(SimReader reader, int version)
    {
        int count = ReadCount(reader);
        if (count > Battle.General.MaxSkills * 2)
            throw new InvalidDataException("Too many recorded techniques.");

        if (count == 0)
            return [];

        var uses = new BattleTechniqueUse[count];
        for (int i = 0; i < count; i++)
        {
            int side = reader.ReadByte();
            string skill = reader.ReadString(160);
            var names = new LocalizedText { Ko = reader.ReadString(256), En = reader.ReadString(256) };
            var use = new BattleTechniqueUse(side, skill, names, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            if (version >= BattleTechniqueProfileVersion && reader.ReadBool())
            {
                use = use with { Profile = new BattleTechniqueProfile(reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32(),
                    reader.ReadFix64(), reader.ReadInt32(), reader.ReadInt32(), (SkillFlourish)reader.ReadByte()) };
            }
            if (version >= BattleTechniqueEffectsVersion)
                use = use with { Effects = new BattleTechniqueEffects(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                    reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                    version >= BattleChargeMitigationVersion ? reader.ReadInt32() : 0,
                    version >= BattleChargeMitigationVersion ? reader.ReadInt32() : 0) };
            uses[i] = use;
        }

        if (!ValidTechniqueUses(uses))
            throw new InvalidDataException("Invalid saved technique records.");
        return uses;
    }

    private static bool ValidTechniqueUses(IReadOnlyList<BattleTechniqueUse> uses)
    {
        if (uses.Count > Battle.General.MaxSkills * 2)
            return false;

        var seen = new HashSet<(int Army, string Skill)>();
        return uses.All(use => use.Army is 0 or 1 && seen.Add((use.Army, use.Skill))
            && ValidLabel(use.Skill, 160) && use.Names is { } names && ValidLabel(names.Ko, 256) && ValidLabel(names.En, 256)
            && use.DecisiveCasts >= 0 && use.EffectiveCasts >= use.DecisiveCasts && use.Casts >= use.EffectiveCasts
            && use.Effects.Fits(use.EffectiveCasts)
            && (use.Profile is not { } profile || profile.Rank is >= 0 and <= SkillPaths.MaxRank
                && profile.Power >= 0 && profile.Duration >= 0 && profile.Radius > Fix64.Zero
                && profile.Cooldown >= 0 && profile.Stamina >= 0 && Enum.IsDefined(profile.Flourish)))
            && uses.Count(use => use.Army == 0) <= Battle.General.MaxSkills
            && uses.Count(use => use.Army == 1) <= Battle.General.MaxSkills;

        static bool ValidLabel(string value, int maxBytes) => !string.IsNullOrWhiteSpace(value)
            && System.Text.Encoding.UTF8.GetByteCount(value) <= maxBytes;
    }

    private static bool ValidBattleReview(CampaignWorld world, SavedBattleReview report) =>
        report.BattleId >= 0 && report.Tick >= 0 && report.Tick <= world.Tick
        && (world.Tick - report.Tick <= SavedBattleReview.Lifetime || report.HasRecentTechniqueUse(world.Tick))
        && (uint)report.Region < (uint)world.RegionCount && world.ArmyById(report.Army) is not null
        && (report.Commander == -1 || world.CharacterById(report.Commander) is not null)
        && report.Deployed >= 0 && report.Remaining >= 0
        && (report.WinningArmy == -1 || world.ArmyById(report.WinningArmy) is not null)
        && (report.RetreatTo == -1 || (uint)report.RetreatTo < (uint)world.RegionCount)
        && (report.PursuitArmy == -1 || (report.WinningArmy == report.Army && report.RetreatTo >= 0
            && report.PursuitArmy != report.Army && world.ArmyById(report.PursuitArmy) is not null))
        && report.CommanderStatus is >= BattleReviewCommanderStatus.None and <= BattleReviewCommanderStatus.Escaped
        && (report.EscapeRegion == -1 || (uint)report.EscapeRegion < (uint)world.RegionCount);

    private static void WriteConversations(SimWriter writer, IReadOnlyList<SavedConversationTurn> turns)
    {
        if (turns.Count > SavedConversationTurn.MaxTurns)
        {
            throw new ArgumentException("Too many saved conversation turns.", nameof(turns));
        }

        writer.WriteInt32(turns.Count);
        foreach (SavedConversationTurn turn in turns)
        {
            if (turn.Name.Length > SavedConversationTurn.MaxNameLength || turn.Question.Length > SavedConversationTurn.MaxQuestionLength
                || turn.Answer.Length > SavedConversationTurn.MaxAnswerLength)
            {
                throw new ArgumentException("A saved conversation line is too long.", nameof(turns));
            }

            writer.WriteInt32(turn.Tick);
            writer.WriteInt32(turn.Actor);
            writer.WriteInt32(turn.Person);
            writer.WriteString(turn.Name);
            writer.WriteString(turn.Question);
            writer.WriteString(turn.Answer);
        }
    }

    private static List<SavedConversationTurn> ReadConversations(SimReader reader, int latestTick)
    {
        int count = ReadCount(reader);
        if (count > SavedConversationTurn.MaxTurns)
        {
            throw new InvalidDataException("The save has too many conversation turns.");
        }

        var turns = new List<SavedConversationTurn>(count);
        for (int i = 0; i < count; i++)
        {
            int tick = reader.ReadInt32();
            int actor = reader.ReadInt32();
            int person = reader.ReadInt32();
            string name = reader.ReadString(3 * SavedConversationTurn.MaxNameLength);
            string question = reader.ReadString(3 * SavedConversationTurn.MaxQuestionLength);
            string answer = reader.ReadString(3 * SavedConversationTurn.MaxAnswerLength);
            if (tick >= 0 && tick <= latestTick && actor >= 0 && person >= 0 && actor != person
                && name.Length is > 0 and <= SavedConversationTurn.MaxNameLength
                && question.Length is > 0 and <= SavedConversationTurn.MaxQuestionLength
                && answer.Length is > 0 and <= SavedConversationTurn.MaxAnswerLength)
            {
                turns.Add(new SavedConversationTurn(tick, actor, person, name, question, answer));
            }
        }
        return turns;
    }

    private static void WriteFrontierRelief(SimWriter writer, IReadOnlyList<SavedFrontierRelief> postings)
    {
        writer.WriteInt32(postings.Count);
        foreach (SavedFrontierRelief posting in postings)
        {
            writer.WriteInt32(posting.Tick);
            writer.WriteInt32(posting.Wagon);
            writer.WriteInt32(posting.From);
            writer.WriteInt32(posting.To);
            writer.WriteString(posting.Commodity.Value);
            writer.WriteInt32(posting.Units);
        }
    }

    private static IReadOnlyList<SavedFrontierRelief> ReadFrontierRelief(
        SimReader reader, CampaignSaveHeader header, CampaignWorld world)
    {
        int count = ReadCount(reader);
        if (count > world.RegionCount * 2)
        {
            throw new InvalidDataException("The save has too many frontier relief receipts.");
        }

        var postings = new List<SavedFrontierRelief>(count);
        for (int i = 0; i < count; i++)
        {
            int tick = reader.ReadInt32();
            int wagon = reader.ReadInt32();
            int from = reader.ReadInt32();
            int to = reader.ReadInt32();
            string commodity = reader.ReadString();
            int units = reader.ReadInt32();
            if (tick >= 0 && tick <= header.Tick && wagon >= 0 && from != to &&
                (uint)from < (uint)world.RegionCount && (uint)to < (uint)world.RegionCount &&
                ContentId.TryParse(commodity, out ContentId id) && world.CommodityIndexOf(id) >= 0)
            {
                postings.Add(new SavedFrontierRelief(tick, wagon, from, to, id, units));
            }
        }
        return postings;
    }

    private static void WriteRoadPlan(SimWriter writer, CampaignRoadPlan plan, int version)
    {
        writer.WriteInt32(plan.Hero);
        writer.WriteInt32(plan.Origin);
        writer.WriteInt32(plan.Stops.Count);
        foreach (int stop in plan.Stops)
        {
            writer.WriteInt32(stop);
        }

        writer.WriteInt32(plan.NextDestination);
        if (version >= CautiousOnwardRoadVersion)
            writer.WriteInt32((int)plan.NextPreference);
        else if (version >= OnwardRoadPreferenceVersion)
            writer.WriteBool(plan.NextPreference == RoadContinuationPreference.LowestToll);
        writer.WriteInt32(plan.Lead is { } lead ? (int)lead.Kind : -1);
        if (plan.Lead is { } saved)
        {
            writer.WriteInt32(saved.Id);
            writer.WriteInt32(saved.Region);
            writer.WriteInt32(saved.TravelHours ?? -1);
            writer.WriteInt32(saved.NextRegion);
            writer.WriteInt32(saved.DueDay ?? -1);
        }
        if (version >= RoadShelterPlanVersion)
        {
            writer.WriteInt32(plan.Shelter?.Region ?? -1);
            if (plan.Shelter is { } shelter)
                writer.WriteInt32((int)shelter.Kind);
        }
    }

    private static CampaignRoadPlan? ReadRoadPlan(SimReader reader, CampaignSaveHeader header, CampaignWorld world)
    {
        int hero = reader.ReadInt32();
        int origin = reader.ReadInt32();
        int length = reader.ReadInt32();
        if (length < 1 || length > world.RegionCount || length > reader.Remaining / sizeof(int))
        {
            throw new InvalidDataException("The saved journey has an invalid number of stops.");
        }

        var stops = new int[length];
        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = reader.ReadInt32();
        }

        int nextDestination = reader.ReadInt32();
        RoadContinuationPreference preference = header.Version >= CautiousOnwardRoadVersion
            ? (RoadContinuationPreference)reader.ReadInt32()
            : header.Version >= OnwardRoadPreferenceVersion && reader.ReadBool()
                ? RoadContinuationPreference.LowestToll : RoadContinuationPreference.Fastest;
        if (!Enum.IsDefined(preference))
            throw new InvalidDataException("The saved journey has an invalid continuation preference.");
        int kind = reader.ReadInt32();
        RoadLead? lead = null;
        if (kind != -1)
        {
            int id = reader.ReadInt32();
            int region = reader.ReadInt32();
            int hours = reader.ReadInt32();
            int next = reader.ReadInt32();
            int due = reader.ReadInt32();
            if (Enum.IsDefined((RoadLeadKind)kind) && region == stops[^1])
            {
                lead = new RoadLead((RoadLeadKind)kind, id, region, hours < 0 ? null : hours, next, due < 0 ? null : due);
            }
        }
        RoadRestStop? shelter = null;
        if (header.Version >= RoadShelterPlanVersion && reader.ReadInt32() is >= 0 and var shelterRegion)
            shelter = new RoadRestStop(shelterRegion, (RoadRestStopKind)reader.ReadInt32());

        if (hero < 0 || hero != header.HeroId || !ValidRegion(origin) || stops.Any(stop => !ValidRegion(stop)))
        {
            return null;
        }

        bool hasNext = ValidRegion(nextDestination) && nextDestination != stops[^1];
        return new CampaignRoadPlan(hero, origin, stops, lead, hasNext ? nextDestination : -1,
            hasNext ? preference : RoadContinuationPreference.Fastest) { Shelter = shelter };

        bool ValidRegion(int region) => (uint)region < (uint)world.RegionCount;
    }

    private static CampaignRoadPlan? ValidateRoadPlan(CampaignWorld world, CampaignRoadPlan? plan)
    {
        if (plan is null || !world.IsHero(plan.Hero) || world.CharacterById(plan.Hero) is not { IsAlive: true } hero
            || world.ExplorerOf(plan.Hero) is not { } explorer || explorer.Regions[plan.Origin] == RegionKnowledge.Unknown)
        {
            return null;
        }

        // A reroute can return through the start after the leg already under way has landed.
        bool finishingFirstLeg = hero.Region == plan.Origin && hero.TravelTo == plan.Stops[0]
            || hero.Region == plan.Stops[0] && hero.TravelTo < 0;
        var distinct = new HashSet<int>();
        if (!finishingFirstLeg)
            distinct.Add(plan.Origin);
        int previous = plan.Origin;
        foreach (int stop in plan.Stops)
        {
            if (!distinct.Add(stop) || explorer.Regions[stop] == RegionKnowledge.Unknown || !world.TravelLinksOf(previous).Contains(stop))
            {
                return null;
            }

            previous = stop;
        }

        if (plan.Shelter is { } shelter && (shelter.Region == plan.Stops[^1]
            || (shelter.Region != plan.Origin || hero.Region != plan.Origin || hero.TravelTo >= 0) && !plan.Stops.Contains(shelter.Region)
            || !world.KnownRoadRestStops(hero).Contains(shelter)))
            plan = plan with { Shelter = null };
        return plan.NextDestination >= 0 && explorer.Regions[plan.NextDestination] == RegionKnowledge.Unknown
            ? plan with { NextDestination = -1, NextPreference = RoadContinuationPreference.Fastest }
            : plan;
    }
    private static bool ValidDojoVisit(CampaignWorld world, int heroId, CampaignRoadPlan? road, SavedDojoVisit visit) =>
        visit.Hero == heroId && world.IsHero(heroId) && world.CharacterById(heroId) is { IsAlive: true } hero
        && (uint)visit.Region < (uint)world.RegionCount
        && (world.LocationOf(hero) == visit.Region || road?.Stops[^1] == visit.Region)
        && world.DojoIndexOf(visit.School) is >= 0 and var dojo && world.DojosAt(visit.Region).Contains(dojo);

    private static CampaignSaveHeader ReadHeader(SimReader reader)
    {
        try
        {
            if (reader.ReadUInt32() != Magic)
            {
                throw new InvalidDataException("Not a Hanul save.");
            }

            int version = reader.ReadInt32();
            if (version is < OriginalVersion or > Version)
            {
                throw new InvalidDataException($"Save format {version} is not readable by this build (format {Version}).");
            }

            return new CampaignSaveHeader(
                Scenario: reader.ReadString(),
                Left: reader.ReadString(),
                Right: reader.ReadString(),
                Seed: reader.ReadUInt64(),
                PlayerFaction: reader.ReadInt32(),
                HeroId: reader.ReadInt32(),
                ContentVersion: reader.ReadString(),
                Title: reader.ReadString(),
                Subtitle: reader.ReadString(),
                SavedAt: reader.ReadString(),
                Tick: reader.ReadInt32(),
                Version: version);
        }
        catch (Exception ex) when (ex is not InvalidDataException)
        {
            throw new InvalidDataException("The save is cut short or damaged.", ex);
        }
    }

    private static int ReadCount(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > reader.Remaining)
        {
            throw new InvalidDataException("The save is cut short or damaged.");
        }

        return count;
    }
}
