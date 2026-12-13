using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public enum TechniqueFit
{
    GeneralUse, RallyShakenTroops, FollowThroughBreach, CrowdedGround, ExposedArchers,
    NoArchers, PoorVisibility, ProtectSiegeLine, TreatDefenders, OpenGroundCavalry, NoCavalry, RestrictedCavalry,
    WeatherDampenedCharge, ProtectArchersFromCharge,
    BreakUnsteadyLine,
}

public enum TechniquePairFit { Independent, CoverShotsAndCharges, ProtectAndTreat, OverlappingRallies, BreakAndPress, WardAndObscure }

[Flags]
public enum OpeningPressure { None = 0, EnemyFire = 1, CavalryCharge = 2, ShakenAllies = 4 }

public readonly record struct TechniqueOpeningCoverage(OpeningPressure Pressures, OpeningPressure Covered)
{
    public OpeningPressure Uncovered => Pressures & ~Covered;
}

public readonly record struct SignaturePlacement(int Slot, TechniqueFit ReplacedFit);

public readonly record struct SignatureDeployment(ContentId Path, GeneralTraining Training, TechniqueFit Fit,
    IReadOnlyList<SignaturePlacement> Placements)
{
    public TechniqueFit ReplacedFit => Placements[0].ReplacedFit;
}
public sealed record DeploymentForce(IReadOnlyList<(ContentId Unit, int Count)> Units,
    int Total, int Ranged, int Charging, int Garrison)
{
    internal int RangedPercent => Total > 0 ? Ranged * 100 / Total : 0;
    internal int ChargingPercent => Total > 0 ? Charging * 100 / Total : 0;
    internal IReadOnlyList<(int Morale, int Count)> StartingMorale { get; init; } = [];
    internal int BelowMoralePercent(int threshold) => Total > 0
        ? (int)(StartingMorale.Where(entry => entry.Morale < threshold).Sum(entry => (long)entry.Count) * 100 / Total)
        : 0;
}

public readonly record struct TechniqueOpeningBudget(int FirstCost, int SecondCost, int Capacity)
{
    public int Cost => FirstCost + SecondCost;
    public bool CanCastEach => Math.Max(FirstCost, SecondCost) <= Capacity;
    public bool CanRally => General.RallyStaminaCost <= Capacity;
    public int StartingStamina(bool withRally) => Math.Max(0, Capacity - (withRally ? General.RallyStaminaCost : 0));
    public int Shortfall(bool withRally) => Math.Max(0, Cost + (withRally ? General.RallyStaminaCost : 0) - Capacity);
    public int RecoverySeconds(bool withRally) => BattleWorld.StaminaRecoverySeconds(Shortfall(withRally));
}

/// <summary>Counters the commander can cast first, and how many enemy threats they can answer before recovering.</summary>
public readonly record struct TechniqueOpeningReadiness(OpeningPressure Available, OpeningPressure Delayed, int ImmediateEnemyCounters);

/// <summary>Earliest seconds from the opening budget. Null means there is no relevant, affordable counter.</summary>
public readonly record struct TechniqueOpeningRecovery(int? EnemyFire, int? CavalryCharge, int? ShakenAllies, int? BothEnemyCounters);

public sealed record TechniqueBriefing(IReadOnlyList<GeneralSkill> CultureSkills, IReadOnlyList<TechniqueFit> CultureFits,
    IReadOnlyList<SignatureDeployment> Signatures, BattleWeather Weather, BattleTechniqueChoice Recommended, DeploymentForce Enemy)
{
    public TechniquePairFit RecommendedPairFit { get; init; }
    public required BattleTechniqueChoice RallyRecommended { get; init; }
    public int MaxStamina { get; init; }
    internal CampaignBattles.TechniqueContext Context { get; init; }

    public TechniqueOpeningBudget OpeningBudgetOf(GeneralSkill? first, GeneralSkill? second) =>
        new(first?.Stamina ?? 0, second?.Stamina ?? 0, MaxStamina);

    public TechniquePairFit PairFitOf(GeneralSkill? first, GeneralSkill? second) =>
        CampaignBattles.AssessTechniquePair(first, second, Context).Fit;

    public TechniqueOpeningCoverage OpeningCoverageOf(GeneralSkill? first, GeneralSkill? second, bool withRally = false) =>
        CampaignBattles.AssessOpeningCoverage(CampaignBattles.OpeningPressures(Context), first, second, MaxStamina, withRally);

    public TechniqueOpeningReadiness OpeningReadinessOf(GeneralSkill? first, GeneralSkill? second, bool withRally = false) =>
        CampaignBattles.AssessOpeningReadiness(CampaignBattles.OpeningPressures(Context), first, second, OpeningBudgetOf(first, second), withRally);

    public TechniqueOpeningRecovery OpeningRecoveryOf(GeneralSkill? first, GeneralSkill? second, bool withRally = false) =>
        CampaignBattles.AssessOpeningRecovery(CampaignBattles.OpeningPressures(Context), first, second, OpeningBudgetOf(first, second), withRally);
}

public static partial class CampaignBattles
{
    /// <summary>Provisional practice earned from one technique before campaign eligibility is checked.</summary>
    public static int TechniquePracticePoints(GeneralSkillKind kind, BattleTechniqueTally tally)
    {
        if (kind == GeneralSkillKind.BreakCharge)
        {
            if (tally.ChargeHitsWeakened == 0)
                return 0;
            return tally.ChargeHitsWeakened >= BattleTechniquePractice.ChargeHitsForMaxPoints ? BattleTechniquePractice.MaxPoints : 1;
        }

        if (tally.EffectiveCasts <= 0)
            return 0;
        return tally.DecisiveCasts > 0 || tally.EffectiveCasts >= BattleTechniquePractice.EffectiveCastsForMaxPoints
            ? BattleTechniquePractice.MaxPoints : 1;
    }

    public static IReadOnlyList<BattleTechniquePractice> TechniquePracticeOf(BattleWorld field, bool armyBOnLeft)
    {
        var practice = new List<BattleTechniquePractice>();
        foreach (General commander in field.Generals)
        {
            if (!commander.IsAlive || commander.FieldCorps != 0)
                continue;
            int army = armyBOnLeft ? 1 - commander.Side : commander.Side;
            for (int slot = 0; slot < commander.Stats.Skills.Count; slot++)
            {
                int points = TechniquePracticePoints(commander.Stats.Skills[slot].Kind, commander.TechniqueTallyAt(slot));
                if (points > 0)
                    practice.Add(new BattleTechniquePractice(army, commander.Stats.Skills[slot].Id, points));
            }
        }
        return practice;
    }

    private static IReadOnlyList<BattleTechniqueUse> TechniqueUseOf(BattleWorld field, bool armyBOnLeft)
    {
        var uses = new List<BattleTechniqueUse>(General.MaxSkills * 2);
        foreach (General commander in field.Generals)
        {
            if (commander.FieldCorps != 0)
                continue;

            int army = armyBOnLeft ? 1 - commander.Side : commander.Side;
            for (int slot = 0; slot < commander.Stats.Skills.Count; slot++)
            {
                GeneralSkill skill = commander.Stats.Skills[slot];
                BattleTechniqueTally tally = commander.TechniqueTallyAt(slot);
                uses.Add(new BattleTechniqueUse(army, skill.Id, skill.Names,
                    tally.Casts, tally.EffectiveCasts, tally.DecisiveCasts)
                {
                    Profile = BattleTechniqueProfile.Of(skill), Effects = BattleTechniqueEffects.Of(tally),
                });
            }
        }
        return uses;
    }

    /// <summary>Ranks the commander's learned signatures against their culture loadout for this encounter.</summary>
    public static BattleTechniqueChoice? RecommendTechnique(CampaignWorld world, PendingBattle battle, Army army)
    {
        if (BriefTechniques(world, battle, army) is not { } briefing)
            return null;

        bool expectsRally = briefing.MaxStamina >= General.RallyStaminaCost
            && OpeningPressures(briefing.Context).HasFlag(OpeningPressure.ShakenAllies);
        return expectsRally ? briefing.RallyRecommended : briefing.Recommended;
    }

    public static TechniqueBriefing? BriefTechniques(CampaignWorld world, PendingBattle battle, Army army)
    {
        if (world.CharacterById(army.General) is not { IsAlive: true } general
            || world.ArmyById(army.Id == battle.ArmyA ? battle.ArmyB : battle.ArmyA) is not { } enemy)
            return null;

        var learned = world.LearnedTechniquesOf(general).ToArray();
        if (learned.Length == 0)
            return null;

        Assault? assault = AssaultOf(world, battle);
        var context = new TechniqueContext(world.RegionData(battle.Region).Terrain,
            WeatherRules.Draw(SeedFor(world.Seed, battle), world.CurrentSeason?.Weather),
            assault is not null, assault?.Defender == army.Id,
            DeploymentForceOf(world, army, assault, SpiritIn(world, battle, army).Total),
            DeploymentForceOf(world, enemy, assault, SpiritIn(world, battle, enemy).Total));
        GeneralStats baseline = world.GeneralStatsFor(army, equipSignature: false);
        OpeningPressure pressures = OpeningPressures(context);
        var culture = baseline.Skills;
        var standard = culture.Select(skill => AssessTechnique(skill, context)).ToArray();
        TechniqueFit[] cultureFits = standard.Select(item => item.Fit).ToArray();
        int cultureScore = standard.Sum(item => item.Score);
        var signatures = new List<SignatureDeployment>(learned.Length);
        var signatureScores = new List<int>(learned.Length);
        foreach (var (path, training) in learned)
        {
            var signature = AssessTechnique(training.Signature, context);
            var placements = new List<SignaturePlacement> { new(training.Slot, ReplacedFit(training.Slot)) };
            for (int slot = 0; slot < culture.Count; slot++)
                if (slot != training.Slot && CampaignWorld.CanPlaceSignature(culture, training.Signature, slot))
                    placements.Add(new SignaturePlacement(slot, ReplacedFit(slot)));

            signatures.Add(new SignatureDeployment(path, training, signature.Fit, placements));
            signatureScores.Add(signature.Score);
        }
        var recommendation = PickLoadout(withRally: false);
        return new TechniqueBriefing(culture, cultureFits, signatures, context.Weather, recommendation.Choice, context.Enemy)
        {
            RecommendedPairFit = recommendation.Fit,
            RallyRecommended = PickLoadout(withRally: true).Choice,
            MaxStamina = baseline.MaxStamina,
            Context = context,
        };

        (BattleTechniqueChoice Choice, TechniquePairFit Fit) PickLoadout(bool withRally)
        {
            BattleTechniqueChoice choice = new(army.Id, false);
            var best = Rank(CultureSkillAt(0), CultureSkillAt(1), cultureScore, withRally);
            for (int index = 0; index < signatures.Count; index++)
            {
                SignatureDeployment option = signatures[index];
                foreach (SignaturePlacement placement in option.Placements)
                {
                    int slot = placement.Slot;
                    int score = cultureScore + signatureScores[index] - (slot < standard.Length ? standard[slot].Score : 0);
                    var candidate = Rank(option.Training.Signature, CultureSkillAt(1 - slot), score, withRally);
                    if (candidate.Priority.CompareTo(best.Priority) <= 0)
                        continue;
                    best = candidate;
                    choice = new BattleTechniqueChoice(army.Id, true, option.Path, slot == option.Training.Slot ? null : slot);
                }
            }

            BattleTechniqueChoice bestSingle = choice;
            for (int first = 0; first < signatures.Count; first++)
            {
                for (int second = first + 1; second < signatures.Count; second++)
                {
                    SignatureDeployment a = signatures[first], b = signatures[second];
                    if (a.Training.Signature.Kind == b.Training.Signature.Kind)
                        continue;
                    var candidate = Rank(a.Training.Signature, b.Training.Signature, signatureScores[first] + signatureScores[second], withRally);
                    if (candidate.Priority.CompareTo(best.Priority) <= 0)
                        continue;

                    // Keep the strongest single choice in its familiar slot when adding a second signature.
                    if (bestSingle.SignaturePath == b.Path)
                        (a, b) = (b, a);
                    int slot = bestSingle.SignaturePath == a.Path
                        ? bestSingle.SignatureSlot ?? a.Training.Slot : a.Training.Slot;
                    best = candidate;
                    choice = new BattleTechniqueChoice(army.Id, true, a.Path, slot, b.Path);
                }
            }
            return (choice, best.Fit);
        }

        ((bool CanCast, int ImmediateCounters, int CounterOptions, int DelayedCounters, int NegativeCounterWait, int NegativeShortfall,
            int Score) Priority, TechniquePairFit Fit) Rank(
            GeneralSkill? first, GeneralSkill? second, int baseScore, bool withRally)
        {
            var budget = new TechniqueOpeningBudget(first?.Stamina ?? 0, second?.Stamina ?? 0, baseline.MaxStamina);
            var pair = AssessTechniquePair(first, second, context);
            var readiness = AssessOpeningReadiness(pressures, first, second, budget, withRally);
            var recovery = AssessOpeningRecovery(pressures, first, second, budget, withRally);
            int counterWait = recovery.BothEnemyCounters ?? recovery.EnemyFire ?? recovery.CavalryCharge ?? 0;
            // Give priority to counters that can be used when the threat arrives. A second option can still
            // be worth carrying when only one of the two counters fits before stamina recovers.
            return ((budget.CanCastEach, readiness.ImmediateEnemyCounters, CountEnemyCounters(readiness.Available),
                CountEnemyCounters(readiness.Delayed), -counterWait, -budget.Shortfall(withRally), baseScore + pair.Score), pair.Fit);
        }

        GeneralSkill? CultureSkillAt(int slot) => slot < culture.Count ? culture[slot] : null;
        TechniqueFit ReplacedFit(int slot) => slot < standard.Length ? standard[slot].Fit : TechniqueFit.GeneralUse;
    }

    internal readonly record struct TechniqueContext(Terrain Terrain, BattleWeather Weather, bool Siege, bool Defending,
        DeploymentForce Ally, DeploymentForce Enemy);

    internal static DeploymentForce DeploymentForceOf(CampaignWorld world, Army army, Assault? assault, int moraleShift = 0)
    {
        List<(ContentId Unit, int Count)> blocks = Blocks(army);
        IReadOnlyList<(ContentId Unit, int Count)> garrison = AssaultGarrison(world, assault, army);
        blocks.AddRange(garrison);
        int total = 0;
        int ranged = 0;
        int charging = 0;
        var morale = new List<(int Morale, int Count)>(blocks.Count);
        foreach (var (id, count) in blocks)
        {
            if (count <= 0)
                continue;
            UnitType unit = world.Content.GetUnit(id);
            total += count;
            morale.Add((BattleWorld.StartingSquadMorale(unit.Stats.Morale, moraleShift), count));
            if (unit.Stats.IsRanged)
                ranged += count;
            if (BattleWorld.IsChargeCounterThreat(unit))
                charging += count;
        }
        return new DeploymentForce(blocks, total, ranged, charging, garrison.Sum(block => block.Count)) { StartingMorale = morale };
    }

    private static bool ChargeRestricted(TechniqueContext context) => context.Siege
        || context.Terrain is Terrain.Forest or Terrain.Jungle or Terrain.Mountain or Terrain.River or Terrain.Coast;

    internal static OpeningPressure OpeningPressures(TechniqueContext context)
    {
        OpeningPressure pressures = OpeningPressure.None;
        int missileThreshold = context.Weather is BattleWeather.Fog or BattleWeather.Rain ? 35 : 20;
        if (context.Enemy.RangedPercent >= missileThreshold)
            pressures |= OpeningPressure.EnemyFire;
        if (context.Enemy.ChargingPercent >= 20 && !ChargeRestricted(context) && WeatherRules.ChargeDivisor(context.Weather) == 1)
            pressures |= OpeningPressure.CavalryCharge;
        if (context.Ally.BelowMoralePercent(BattleWorld.WaveringMorale) >= 20)
            pressures |= OpeningPressure.ShakenAllies;
        return pressures;
    }

    internal static TechniqueOpeningCoverage AssessOpeningCoverage(OpeningPressure pressures, GeneralSkill? first, GeneralSkill? second,
        int maxStamina, bool withRally)
    {
        OpeningPressure covered = CoverageOf(first) | CoverageOf(second);
        if (withRally && maxStamina >= General.RallyStaminaCost)
            covered |= OpeningPressure.ShakenAllies;
        return new TechniqueOpeningCoverage(pressures, covered & pressures);

        OpeningPressure CoverageOf(GeneralSkill? skill) => skill is null || skill.Stamina > maxStamina
            ? OpeningPressure.None : CountersPressure(skill.Kind);
    }

    private static OpeningPressure CountersPressure(GeneralSkillKind kind) => kind switch
    {
        GeneralSkillKind.Bulwark or GeneralSkillKind.Fog => OpeningPressure.EnemyFire,
        GeneralSkillKind.BreakCharge => OpeningPressure.CavalryCharge,
        GeneralSkillKind.Bind or GeneralSkillKind.Fervour => OpeningPressure.ShakenAllies,
        _ => OpeningPressure.None,
    };

    private static int CountEnemyCounters(OpeningPressure coverage) => System.Numerics.BitOperations.PopCount(
        (uint)(coverage & (OpeningPressure.EnemyFire | OpeningPressure.CavalryCharge)));

    internal static TechniqueOpeningReadiness AssessOpeningReadiness(OpeningPressure pressures, GeneralSkill? first,
        GeneralSkill? second, TechniqueOpeningBudget budget, bool withRally)
    {
        bool rallyFirst = withRally && budget.CanRally;
        OpeningPressure covered = AssessOpeningCoverage(pressures, first, second, budget.Capacity, rallyFirst).Covered;
        OpeningPressure available = AssessOpeningCoverage(pressures, first, second, budget.StartingStamina(rallyFirst), false).Covered;
        if (rallyFirst)
            available |= covered & OpeningPressure.ShakenAllies;

        int enemyCounters = CountEnemyCounters(available);
        if (budget.Shortfall(rallyFirst) > 0)
            enemyCounters = Math.Min(enemyCounters, 1);

        return new TechniqueOpeningReadiness(available, covered & ~available, enemyCounters);
    }

    internal static TechniqueOpeningRecovery AssessOpeningRecovery(OpeningPressure pressures, GeneralSkill? first, GeneralSkill? second,
        TechniqueOpeningBudget budget, bool withRally)
    {
        bool rallied = withRally && budget.CanRally;
        int stamina = budget.StartingStamina(rallied);
        int? arrows = CounterCost(OpeningPressure.EnemyFire);
        int? charge = CounterCost(OpeningPressure.CavalryCharge);
        int? morale = rallied && pressures.HasFlag(OpeningPressure.ShakenAllies) ? 0 : CounterCost(OpeningPressure.ShakenAllies);
        return new TechniqueOpeningRecovery(Recovery(arrows), Recovery(charge), Recovery(morale), Recovery(arrows + charge));

        int? CounterCost(OpeningPressure pressure)
        {
            if (!pressures.HasFlag(pressure))
                return null;
            int a = Cost(first), b = Cost(second);
            int cheapest = Math.Min(a, b);
            return cheapest == int.MaxValue ? null : cheapest;

            int Cost(GeneralSkill? skill) => skill is not null && skill.Stamina <= budget.Capacity && CountersPressure(skill.Kind) == pressure
                ? skill.Stamina : int.MaxValue;
        }

        int? Recovery(int? cost) => cost is int needed ? BattleWorld.StaminaRecoverySeconds(needed - stamina) : null;
    }

    internal static (int Score, TechniquePairFit Fit) AssessTechniquePair(GeneralSkill? first, GeneralSkill? second,
        TechniqueContext context)
    {
        if (first is null || second is null)
            return (0, TechniquePairFit.Independent);

        if (HasBoth(GeneralSkillKind.Fog, GeneralSkillKind.BreakCharge)
            && context.Enemy.RangedPercent >= 20 && context.Enemy.ChargingPercent >= 20
            && !ChargeRestricted(context) && WeatherRules.ChargeDivisor(context.Weather) == 1)
            return (12, TechniquePairFit.CoverShotsAndCharges);

        if (HasBoth(GeneralSkillKind.Bulwark, GeneralSkillKind.Fog)
            && context.Enemy.RangedPercent >= 35 && context.Weather is BattleWeather.Clear or BattleWeather.Snow)
            return (8, TechniquePairFit.WardAndObscure);

        if (HasBoth(GeneralSkillKind.Bulwark, GeneralSkillKind.FieldAid)
            && (context.Enemy.RangedPercent >= 20 || context.Defending))
            return (9, TechniquePairFit.ProtectAndTreat);

        if (HasBoth(GeneralSkillKind.Bind, GeneralSkillKind.Fervour) && context.Ally.BelowMoralePercent(50) < 20)
            return (-10, TechniquePairFit.OverlappingRallies);

        if (HasBoth(GeneralSkillKind.Terror, GeneralSkillKind.Fervour)
            && context.Ally.RangedPercent < 50 && context.Enemy.RangedPercent < 50)
        {
            GeneralSkill terror = first.Kind == GeneralSkillKind.Terror ? first : second;
            if (context.Enemy.BelowMoralePercent(BattleWorld.WaveringMorale + terror.Power) >= 20)
                return (10, TechniquePairFit.BreakAndPress);
        }

        return (0, TechniquePairFit.Independent);

        bool HasBoth(GeneralSkillKind a, GeneralSkillKind b) =>
            first.Kind == a && second.Kind == b || first.Kind == b && second.Kind == a;
    }

    private static (int Score, TechniqueFit Fit) AssessTechnique(GeneralSkill skill, TechniqueContext context)
    {
        int archers = context.Enemy.RangedPercent;
        int cavalry = context.Enemy.ChargingPercent;
        int alliedArchers = context.Ally.RangedPercent;
        bool inAssault = context.Siege && !context.Defending;
        bool poorVisibility = context.Weather is BattleWeather.Fog or BattleWeather.Rain;
        int chargeDivisor = WeatherRules.ChargeDivisor(context.Weather);
        bool chargeRestricted = ChargeRestricted(context);
        bool defendArchers = cavalry >= 20 && alliedArchers >= 30 && !chargeRestricted && chargeDivisor == 1;
        int shaken = skill.Kind == GeneralSkillKind.Bind ? context.Ally.BelowMoralePercent(50) : 0;
        int unsettled = skill.Kind == GeneralSkillKind.Terror
            ? context.Enemy.BelowMoralePercent(BattleWorld.WaveringMorale + skill.Power) : 0;
        var (weight, fit) = skill.Kind switch
        {
            GeneralSkillKind.Bind => (12 + shaken / 3 + (context.Defending ? 8 : 0),
                shaken >= 20 ? TechniqueFit.RallyShakenTroops : TechniqueFit.GeneralUse),
            GeneralSkillKind.Fervour => (18 + (100 - alliedArchers) / 7 + (inAssault ? 5 : 0),
                inAssault ? TechniqueFit.FollowThroughBreach : TechniqueFit.GeneralUse),
            GeneralSkillKind.Terror => (23 + unsettled / 4 + (context.Siege && context.Defending ? 7 : 0),
                unsettled >= 20 ? TechniqueFit.BreakUnsteadyLine : TechniqueFit.GeneralUse),
            GeneralSkillKind.Sweep => (26 + (chargeRestricted ? 12 : 0) - archers / 6,
                chargeRestricted ? TechniqueFit.CrowdedGround : TechniqueFit.GeneralUse),
            GeneralSkillKind.Fog => (context.Enemy.Ranged == 0 ? -18 : 9 + archers * 2 / 3 + (context.Siege ? 9 : 0) - (poorVisibility ? 5 : 0),
                context.Enemy.Ranged == 0 ? TechniqueFit.NoArchers : poorVisibility ? TechniqueFit.PoorVisibility : TechniqueFit.ExposedArchers),
            GeneralSkillKind.Bulwark => (20 + archers / 3 + (context.Siege ? 18 : 0),
                context.Siege ? TechniqueFit.ProtectSiegeLine : TechniqueFit.GeneralUse),
            GeneralSkillKind.FieldAid => (23 + (100 - alliedArchers) / 6 + (context.Defending ? 10 : 0),
                context.Defending ? TechniqueFit.TreatDefenders : TechniqueFit.GeneralUse),
            GeneralSkillKind.BreakCharge => (
                context.Enemy.Charging == 0 ? -20 : 6 + cavalry * 4 / (5 * chargeDivisor)
                    + (defendArchers ? alliedArchers / 6 : 0) - (context.Siege ? 31 : chargeRestricted ? 19 : 0),
                context.Enemy.Charging == 0 ? TechniqueFit.NoCavalry : chargeRestricted ? TechniqueFit.RestrictedCavalry
                    : chargeDivisor > 1 ? TechniqueFit.WeatherDampenedCharge
                    : defendArchers ? TechniqueFit.ProtectArchersFromCharge : TechniqueFit.OpenGroundCavalry),
            _ => (0, TechniqueFit.GeneralUse),
        };
        return (weight + skill.Rank * 3 + skill.Radius.FloorToInt() / 2 - skill.Stamina / 9 - skill.Cooldown / 12, fit);
    }
}
