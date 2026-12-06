using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownPanel
{
    private readonly record struct TrainingJourney(int Town, int TravelTicks, ActivityDef Activity, TechniquePracticePreview Preview)
    {
        public long CompletionTicks => TravelTicks + (long)Activity.Hours * CampaignWorld.TicksPerHour;
        public int Silver => Activity.Requires.MinSilver + Activity.Cost;
    }

    private DoorCard? _trainingJourneyCard;
    private (CampaignRun Run, int Hero, int Origin, int Tick, ContentId Skill, int Practice, int Target)? _journeySearch;
    private TrainingJourney[] _trainingJourneys = [];

    internal event Func<int, ContentId, string, bool>? TrainingRoadRequested;

    private IReadOnlyList<TrainingJourney> TrainingJourneys(CampaignRun run, Character hero, GeneralTraining training)
    {
        int origin = run.StationaryTownOf(hero);
        if (origin < 0 || training.NextPracticeLevel <= 0)
            return Array.Empty<TrainingJourney>();

        var key = (run, hero.Id, origin, run.World.Tick, training.PracticeSkill.Id, training.Practice, training.NextPractice);
        if (_journeySearch == key)
            return _trainingJourneys;

        CampaignWorld world = run.World;
        var activities = world.ActivityList
            .Where(activity => !activity.Story && !activity.Crime && activity.PracticeGain(training.PracticeSkill.Id).Max > 0
                && !world.ActivityOffered(hero, activity))
            .Select(activity => (Activity: activity, Preview: training.PreviewPractice(activity)))
            .ToArray();
        IReadOnlyList<int> ticks = activities.Length > 0 ? world.KnownRoadTravelTicks(hero) : Array.Empty<int>();
        TrainingJourney[] offers = world.LandRegions
            .Where(town => town != origin && (uint)town < (uint)ticks.Count && ticks[town] < int.MaxValue && world.HasTown(town))
            .SelectMany(town => activities
                .Where(offer => world.ActivityOfferedAt(hero, offer.Activity, town))
                .Select(offer => new TrainingJourney(town, ticks[town], offer.Activity, offer.Preview))
                .GroupBy(offer => offer.Preview.Milestone)
                .Select(group => ByCompletion(group).First()))
            .ToArray();
        var ordered = ByCompletion(offers).ToArray();
        var closest = ordered.OrderBy(offer => offer.TravelTicks).Take(1);
        var strongestMilestone = ordered.Where(offer => offer.Preview.Milestone != TechniqueMilestone.FurtherPractice)
            .OrderByDescending(offer => offer.Preview.Milestone).Take(1);
        _trainingJourneys = ByCompletion(closest.Concat(strongestMilestone).Concat(ordered)
            .Distinct().Take(DoorCard.MaxChoices)).ToArray();
        _journeySearch = key;
        return _trainingJourneys;
    }

    private static IOrderedEnumerable<TrainingJourney> ByCompletion(IEnumerable<TrainingJourney> offers) => offers
        .OrderBy(offer => offer.CompletionTicks)
        .ThenByDescending(offer => offer.Preview.Milestone)
        .ThenBy(offer => offer.Silver)
        .ThenByDescending(offer => offer.Preview.MinimumGain)
        .ThenBy(offer => offer.Town)
        .ThenBy(offer => offer.Activity.Id.Value, StringComparer.Ordinal);

    private static string TrainingJourneyDuration(long ticks)
    {
        long hours = (ticks + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        if (ticks >= CampaignWorld.TicksPerDay)
            return hours % 24 == 0 ? Loc.F("{0}일", hours / 24) : Loc.F("{0}일 {1}시간", hours / 24, hours % 24);
        return ticks % CampaignWorld.TicksPerHour == 0 ? Loc.F("{0}시간", hours) : TimeText.Duration(ticks);
    }

    private void OpenTrainingJourneyCard(CampaignRun run, Character hero, GeneralTraining training)
    {
        if (TrainingJourneys(run, hero, training).Count == 0)
            return;

        if (_trainingJourneyCard is null)
        {
            const float width = 528f;
            _trainingJourneyCard = new DoorCard
            {
                Name = "TrainingJourneys", CardWidth = width, Position = new Vector2((PanelWidth - width) / 2f, 77),
            };
            AddChild(_trainingJourneyCard);
        }
        _trainingJourneyCard.Open(() =>
        {
            string title = Loc.T("다른 고을 수련");
            string purpose = Loc.F("{0} 수련", training.PracticeSkill.Names.Local());
            var choices = new List<DoorChoice>();
            if (run.Hero == hero && run.World.GeneralTrainingOf(hero) is { NextPracticeLevel: > 0 } current
                && current.PracticeSkill.Id == training.PracticeSkill.Id)
            {
                foreach (TrainingJourney journey in TrainingJourneys(run, hero, current))
                {
                    string caption = Loc.F("{0}, 마치기까지 약 {1}", run.RegionName(journey.Town), TrainingJourneyDuration(journey.CompletionTicks));
                    string outcome = GeneralSkillText.PracticeResult(current, journey.Preview);
                    string lesson = Loc.F("{0}, 이동 {1}, 수련 {2}", journey.Activity.Names.Local(),
                        TrainingJourneyDuration(journey.TravelTicks), TrainingJourneyDuration((long)journey.Activity.Hours * CampaignWorld.TicksPerHour));
                    string hint = $"{outcome}, {lesson}";
                    if (journey.Silver > 0)
                        hint += ", " + Loc.F("은 {0}", journey.Silver);
                    choices.Add(new DoorChoice(caption, null, () =>
                    {
                        if (_run == run && run.Hero == hero
                            && run.World.GeneralTrainingOf(hero) is { NextPracticeLevel: > 0 } ready
                            && ready.PracticeSkill.Id == current.PracticeSkill.Id
                            && run.World.ActivityOfferedAt(hero, journey.Activity, journey.Town)
                            && TrainingRoadRequested?.Invoke(journey.Town, journey.Activity.Id, $"{purpose}, {journey.Activity.Names.Local()}") == true)
                            Close();
                    }, hint));
                }
            }
            string body = choices.Count > 0 ? Loc.T("수련이 끝나는 시간이 빠른 순서입니다.")
                : Loc.T("지금 알려진 길로 갈 수 있는 수련처가 없다.");
            return (title, body, choices);
        });
    }
}
