using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>An available lesson at the settlement. Duration is hours for an activity or days for a course.</summary>
public readonly record struct LocalTechniquePractice(ActivityDef? Lesson, DojoDef? Hall, int Duration, int Cost,
    TechniquePracticePreview Progress, int? CheckChance = null, int AbilityGain = 0);

public sealed partial class CampaignWorld
{
    /// <summary>Short or inexpensive lessons, strong gains and a local course when available.</summary>
    public IReadOnlyList<LocalTechniquePractice> LocalPracticeOptions(Character hero, GeneralTraining training)
    {
        if (training.NextPracticeLevel <= 0 || !AtRestForSaga(hero) || !HasTown(LocationOf(hero)) || !IsHero(hero.Id))
            return [];

        var lessons = ActivityList.Where(lesson => !lesson.Story && !lesson.Crime
                && lesson.PracticeGain(training.PracticeSkill.Id).Max > 0 && ActivityObstacle(hero, lesson) is null)
            .Select(lesson => new LocalTechniquePractice(lesson, null, lesson.Hours, lesson.Cost,
                training.PreviewPractice(lesson), lesson.Check is { } check ? CheckChance(hero, check) : null))
            .OrderBy(offer => offer.Duration).ThenBy(offer => offer.Cost)
            .ThenByDescending(offer => offer.Progress.MinimumGain)
            .ThenByDescending(offer => offer.Progress.MaximumGain)
            .ThenByDescending(offer => offer.CheckChance ?? 100)
            .ThenBy(offer => offer.Lesson!.Id.Value, StringComparer.Ordinal)
            .ToArray();
        var choices = lessons.Take(1)
            .Concat(lessons.OrderBy(offer => offer.Cost).Take(1))
            .Concat(lessons.OrderByDescending(offer => offer.Progress.MinimumGain).Take(1))
            .Concat(lessons.OrderByDescending(offer => offer.Progress.MaximumGain).Take(1))
            .Distinct().ToList();

        var school = DojosAt(LocationOf(hero))
            .Where(index => DojoDefs[index].Curriculum?.Skill == training.PracticeSkill.Id && DojoObstacle(hero, index) is null)
            .Select(index => DojoDefs[index])
            .Select(hall => (Hall: hall, Practice: DojoPracticeOf(hero, hall)))
            .Where(item => item.Practice.HasValue)
            .Select(item =>
            {
                int gain = item.Practice!.Value.Points;
                return new LocalTechniquePractice(null, item.Hall, DojoDays(hero, item.Hall), DojoFee(hero, item.Hall),
                    new TechniquePracticePreview(training.Practice, training.NextPractice, gain, gain),
                    AbilityGain: DojoGain(hero, item.Hall));
            })
            .OrderByDescending(offer => offer.Progress.Milestone)
            .ThenByDescending(offer => offer.Progress.MinimumGain).ThenBy(offer => offer.Duration).ThenBy(offer => offer.Cost)
            .ThenByDescending(offer => offer.AbilityGain)
            .FirstOrDefault();
        if (school.Hall is not null)
            choices.Add(school);

        return choices;
    }
}
