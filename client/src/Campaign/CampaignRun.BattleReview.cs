using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private readonly Dictionary<int, (int Army, int Commander, int Deployed)> _battleReviewsAwaited = new();
    private readonly List<SavedBattleReview> _recentBattleReviews = new(SavedBattleReview.Limit);
    private readonly List<SavedBattleReview> _unreadBattleReviews = new();

    internal IEnumerable<SavedBattleReview> RecentBattleReviews
    {
        get
        {
            for (int i = _recentBattleReviews.Count - 1; i >= 0; i--)
            {
                SavedBattleReview review = _recentBattleReviews[i];
                if (World.Tick - review.Tick > SavedBattleReview.Lifetime)
                    yield break;

                yield return review;
            }
        }
    }

    private SavedBattleReview[] BattleReviewsForSave() => _recentBattleReviews.Where(review =>
        World.Tick - review.Tick <= SavedBattleReview.Lifetime || review.HasRecentTechniqueUse(World.Tick)).ToArray();

    internal SavedBattleReview? PreviousTechniqueReview(int commander) =>
        _recentBattleReviews.LastOrDefault(review => review.Commander == commander && review.HasRecentTechniqueUse(World.Tick));

    internal (SavedBattleReview Review, BattleTechniqueUse Use)? RecentBattlePractice(Character hero, GeneralTraining training) =>
        PreviousTechniqueUse(hero.Id, training.Signature.Id, castOnly: true);

    internal (SavedBattleReview Review, BattleTechniqueUse Use)? PreviousTechniqueUse(int commander, string skill, bool castOnly = false)
    {
        for (int i = _recentBattleReviews.Count - 1; i >= 0; i--)
        {
            SavedBattleReview review = _recentBattleReviews[i];
            if (review.Commander != commander || !review.HasRecentTechniqueUse(World.Tick))
                continue;

            foreach (BattleTechniqueUse use in review.TechniqueUses)
            {
                if (use.Skill == skill && (!castOnly || use.Casts > 0))
                    return (review, use);
            }
        }
        return null;
    }

    internal readonly record struct BattlePracticeOption(BattleTechniqueUse Use, GeneralTraining Training, ActivityDef? Lesson,
        DojoDef? Hall)
    {
        public bool CanPractiseHere => Lesson is not null || Hall is not null;
    }

    internal IEnumerable<BattlePracticeOption> BattlePracticeOptions(SavedBattleReview review)
    {
        if (Hero is not { } hero || hero.Id != review.Commander || InFields?.Invoke() == true
            || StationaryTownOf(hero) is not (>= 0 and var town) || !review.HasRecentTechniqueUse(World.Tick)
            || !_recentBattleReviews.Contains(review))
            yield break;

        var useBySkill = review.TechniqueUses.Where(use => use.Casts > use.EffectiveCasts)
            .ToDictionary(use => use.Skill, StringComparer.Ordinal);
        foreach (var (_, training) in World.LearnedTechniquesOf(hero).Where(option => option.Training.NextPracticeLevel > 0))
        {
            if (!useBySkill.TryGetValue(training.Signature.Id, out BattleTechniqueUse use))
                continue;

            ActivityDef? lesson = World.ActivityList.Where(activity => !activity.Story && !activity.Crime
                && activity.PracticeGain(training.PracticeSkill.Id).Max > 0 && World.ActivityObstacle(hero, activity) is null)
                .OrderByDescending(activity => training.PreviewPractice(activity).Milestone)
                .ThenBy(activity => activity.Hours).ThenBy(activity => activity.Cost)
                .ThenBy(activity => activity.Id.Value, StringComparer.Ordinal).FirstOrDefault();
            DojoDef? hall = lesson is not null ? null : World.DojosAt(town)
                .Where(index => World.DojoObstacle(hero, index) is null)
                .Select(index => World.DojoDefs[index])
                .FirstOrDefault(dojo => dojo.Curriculum?.Skill == training.PracticeSkill.Id && World.DojoPracticeOf(hero, dojo).HasValue);
            yield return new BattlePracticeOption(use, training, lesson, hall);
        }
    }

    internal IEnumerable<DojoJourney> BattlePracticeSchools(Character hero, GeneralTraining training)
    {
        var abilities = World.DojoDefs.Where(hall => hall.Curriculum?.Skill == training.PracticeSkill.Id)
            .Select(CampaignWorld.DojoAbility).Distinct();
        foreach (Ability ability in abilities)
        {
            foreach (DojoJourney school in World.DojosByRoad(hero, ability))
            {
                DojoDef hall = World.DojoDefs[school.Dojo];
                if (hall.Curriculum?.Skill == training.PracticeSkill.Id && World.DojoPracticeOf(hero, hall).HasValue)
                    yield return school;
            }
        }
    }

    internal SavedBattleReview[] TakeBattleReviews()
    {
        if (_unreadBattleReviews.Count == 0)
            return Array.Empty<SavedBattleReview>();

        SavedBattleReview[] reports = _unreadBattleReviews.ToArray();
        _unreadBattleReviews.Clear();
        return reports;
    }

    private void RequestPlayerBattleReview(PendingBattle battle)
    {
        if (Autoplay || !InvolvesPlayer(battle))
            return;

        int id = CampaignHandoff.PlayerArmyIsB(this, battle) ? battle.ArmyB : battle.ArmyA;
        if (World.ArmyById(id) is { } army)
            _battleReviewsAwaited.TryAdd(battle.Id, (army.Id, army.General, army.Strength));
    }

    internal ArmyPursuitForecast? QuoteBattlePursuit(SavedBattleReview review)
    {
        if (AwaitingBattle is not null || AutoResolvingBattle is not null || _campWait is not null
            || review.PursuitArmy < 0 || review.WinningArmy != review.Army || review.RetreatTo < 0
            || RecentBattleReviews.FirstOrDefault(item => item.Army == review.Army) != review
            || World.ArmyById(review.Army) is not { Militia: false } army || !CanReadArmySupplyLine(army)
            || PendingArmyManeuver(army.Id) is not null
            || World.ArmyById(review.PursuitArmy) is not { } quarry)
        {
            return null;
        }

        ArmyPursuitForecast? forecast = World.ForecastPursuit(army, quarry, review.RetreatTo);
        return forecast is { AdvanceToRally: not null } || forecast is { Chase: not null } && army.Pursuing != quarry.Id
            ? forecast : null;
    }

    private const int PursuitRestHours = 2;

    internal ArmyPursuitRestForecast? QuoteBattlePursuitRest(SavedBattleReview review)
    {
        if (QuoteBattlePursuit(review) is not { Chase: not null }
            || World.ArmyById(review.Army) is not { } army || QuoteArmyRest(army, PursuitRestHours) is null
            || World.ArmyById(review.PursuitArmy) is not { } quarry)
            return null;

        return World.ForecastPursuitAfterRest(army, quarry, review.RetreatTo, PursuitRestHours);
    }

    internal bool RestBeforePursuit(SavedBattleReview review, ArmyPursuitRestForecast shown) =>
        QuoteBattlePursuitRest(review) == shown && WaitForArmyRest(review.Army, PursuitRestHours);

    internal bool PursueBattleRetreat(SavedBattleReview review)
    {
        if (QuoteBattlePursuit(review) is not { Chase: not null }
            || World.ArmyById(review.Army)?.Pursuing == review.PursuitArmy)
            return false;

        Pursue(review.Army, review.PursuitArmy);
        return true;
    }

    internal bool AdvanceToBattleRally(SavedBattleReview review)
    {
        if (QuoteBattlePursuit(review) is not { AdvanceToRally: not null } forecast)
            return false;

        March(review.Army, World.RegionData(forecast.Rally).Id);
        return true;
    }

    internal Army? WithdrawingArmy(SavedBattleReview review)
    {
        if (AwaitingBattle is not null || AutoResolvingBattle is not null || _campWait is not null
            || review.WinningArmy < 0 || review.WinningArmy == review.Army || review.RetreatTo < 0
            || RecentBattleReviews.FirstOrDefault(item => item.Army == review.Army) != review
            || World.ArmyById(review.Army) is not { } army || !CanReadArmySupplyLine(army)
            || PendingArmyManeuver(army.Id) is not null || !World.CanRedirectWithdrawal(army, review.RetreatTo))
            return null;

        return army;
    }

    internal bool OrderWithdrawal(SavedBattleReview review, int destination)
    {
        if (WithdrawingArmy(review) is not { } army
            || !World.WithdrawalRefuges(army, review.RetreatTo, review.Region).Any(refuge => refuge.Region == destination))
            return false;

        March(army.Id, World.RegionData(destination).Id, World.RegionData(review.RetreatTo).Id);
        return true;
    }

    internal BattleRecoveryRest? QuoteBattleRecovery(SavedBattleReview review)
    {
        if (review.Wounds is not { } wounds || RecentBattleReviews.FirstOrDefault(item => item.Army == review.Army) != review
            || World.ArmyById(review.Army) is not { } army || World.ForecastBattleRecovery(army, wounds) is not { } recovery
            || QuoteArmyRest(army, recovery.Hours) != recovery.Camp)
            return null;

        return recovery;
    }

    internal bool RestAfterBattle(SavedBattleReview review, BattleRecoveryRest shown) =>
        QuoteBattleRecovery(review) == shown && WaitForArmyRest(review.Army, shown.Hours);

    private void ObservePlayerBattleReview(CampaignEvent e)
    {
        if (e.LandBattle is not { } result || !_battleReviewsAwaited.Remove(result.BattleId, out var army))
            return;

        int remaining = army.Army == e.ArmyA ? result.StrengthA : result.StrengthB;
        int opponent = army.Army == e.ArmyA ? e.ArmyB : e.ArmyA;
        int pursuitArmy = army.Army == result.WinningArmy && result.RetreatTo >= 0 ? opponent : -1;
        if (_recentBattleReviews.Count == SavedBattleReview.Limit)
            _recentBattleReviews.RemoveAt(0);

        Character? commander = World.CharacterById(army.Commander);
        BattleReviewCommanderStatus status = commander switch
        {
            { IsAlive: false } => BattleReviewCommanderStatus.Killed,
            { Post: CharacterPost.Prisoner } => BattleReviewCommanderStatus.Captured,
            { IsAlive: true } when remaining == 0 => BattleReviewCommanderStatus.Escaped,
            _ => BattleReviewCommanderStatus.None,
        };
        int escapeRegion = status == BattleReviewCommanderStatus.Escaped ? World.LocationOf(commander!) : -1;
        var report = new SavedBattleReview(result.BattleId, e.Tick, e.Region, army.Army, army.Commander,
            army.Deployed, remaining, result.WinningArmy, result.RetreatTo, status, escapeRegion, pursuitArmy)
        {
            Wounds = army.Army == e.ArmyA ? result.WoundsA : result.WoundsB,
            TechniqueUses = army.Commander < 0 ? [] : result.TechniqueUses
                .Where(use => use.Army == (army.Army == e.ArmyA ? 0 : 1)).ToArray(),
        };
        _recentBattleReviews.Add(report);
        _unreadBattleReviews.Add(report);
        Time.Pause();
    }
}
