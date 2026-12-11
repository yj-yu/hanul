using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownPanel
{
    internal readonly record struct TrainingJourney(int Town, int TravelTicks, int GateToll, ActivityDef Activity, TechniquePracticePreview Preview)
    {
        public long CompletionTicks => TravelTicks + (long)Activity.Hours * CampaignWorld.TicksPerHour;
        public int RequiredSilver => Activity.Requires.MinSilver + Activity.Cost;
        public int SilverShortfall(int purse) => Math.Max(0, RequiredSilver - purse);
        public int FastRouteShortfall(int purse) => Math.Max(0, RequiredSilver + GateToll - purse);
    }

    private DoorCard? _trainingJourneyCard;
    private (CampaignRun Run, int Hero, int Origin, int Tick, int Silver, ContentId Skill, int Practice, int Target)? _journeySearch;
    private TrainingJourney[] _trainingJourneys = [];

    internal event Func<int, ContentId, string, string, bool>? TrainingRoadRequested;
    internal event Action<ContentId, string>? TrainingDojoRequested;

    private GeneralTraining? BlockedPlannedTraining(CampaignRun run, Character hero, int activity)
    {
        if (_trainingFilter is not { } practice || run.TrainingVisitHere() != activity
            || run.World.ActivityObstacle(hero, run.World.ActivityList[activity]) is null)
            return null;

        return run.World.GeneralTrainingForPractice(hero, practice.Id) is { NextPracticeLevel: > 0 } training ? training : null;
    }

    internal IReadOnlyList<TrainingJourney> TrainingJourneys(CampaignRun run, Character hero, GeneralTraining training)
    {
        int origin = run.StationaryTownOf(hero);
        if (origin < 0 || !run.World.MayTravel(hero) || training.NextPracticeLevel <= 0)
            return Array.Empty<TrainingJourney>();

        var key = (run, hero.Id, origin, run.World.Tick, hero.Silver, training.PracticeSkill.Id, training.Practice, training.NextPractice);
        if (_journeySearch == key)
            return _trainingJourneys;

        CampaignWorld world = run.World;
        var activities = world.ActivityList
            .Where(activity => !activity.Story && !activity.Crime && activity.PracticeGain(training.PracticeSkill.Id).Max > 0
                && !world.ActivityOffered(hero, activity))
            .Select(activity => (Activity: activity, Preview: training.PreviewPractice(activity)))
            .ToArray();
        IReadOnlyList<(int Ticks, int GateToll)> routes = activities.Length > 0
            ? world.KnownRoadTravelEstimates(hero) : Array.Empty<(int, int)>();
        TrainingJourney[] offers = world.LandRegions
            .Where(town => town != origin && (uint)town < (uint)routes.Count && routes[town].Ticks < int.MaxValue && world.HasTown(town))
            .SelectMany(town => activities
                .Where(offer => world.ActivityOfferedAt(hero, offer.Activity, town))
                .Select(offer => new TrainingJourney(town, routes[town].Ticks, routes[town].GateToll, offer.Activity, offer.Preview))
                .GroupBy(offer => offer.Preview.Milestone)
                .Select(group => ByRecommendation(group, hero.Silver).First()))
            .ToArray();
        var ordered = ByRecommendation(offers, hero.Silver).ToArray();
        TrainingJourney[] affordable = ordered.Where(offer => offer.SilverShortfall(hero.Silver) == 0).ToArray();
        var highlighted = affordable.Length > 0 ? affordable : ordered;
        var closest = highlighted.OrderBy(offer => offer.TravelTicks).Take(1);
        var strongestMilestone = highlighted.Where(offer => offer.Preview.Milestone != TechniqueMilestone.FurtherPractice)
            .OrderByDescending(offer => offer.Preview.Milestone).Take(1);
        _trainingJourneys = ByRecommendation(closest.Concat(strongestMilestone).Concat(ordered)
            .Distinct().Take(DoorCard.MaxChoices), hero.Silver).ToArray();
        _journeySearch = key;
        return _trainingJourneys;
    }

    private static IOrderedEnumerable<TrainingJourney> ByRecommendation(IEnumerable<TrainingJourney> offers, int purse) => offers
        .OrderBy(offer => offer.SilverShortfall(purse) > 0)
        .ThenBy(offer => offer.FastRouteShortfall(purse) > 0)
        .ThenBy(offer => offer.CompletionTicks)
        .ThenByDescending(offer => offer.Preview.Milestone)
        .ThenBy(offer => offer.RequiredSilver + offer.GateToll)
        .ThenByDescending(offer => offer.Preview.MinimumGain)
        .ThenBy(offer => offer.Town)
        .ThenBy(offer => offer.Activity.Id.Value, StringComparer.Ordinal);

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
            string purpose = Loc.F("{0} 수련", training.Signature.Names.Local());
            var choices = new List<DoorChoice>();
            if (run.Hero == hero && run.World.GeneralTrainingForPractice(hero, training.PracticeSkill.Id, training.Signature.Id) is { NextPracticeLevel: > 0 } current)
            {
                foreach (TrainingJourney journey in TrainingJourneys(run, hero, current))
                {
                    choices.Add(TrainingJourneyChoice(run, hero, current, journey, () =>
                    {
                        if (_run == run && run.Hero == hero
                            && run.World.GeneralTrainingForPractice(hero, current.PracticeSkill.Id, current.Signature.Id) is { NextPracticeLevel: > 0 } live
                            && TrainingJourneys(run, hero, live).Any(candidate => candidate.Town == journey.Town && candidate.Activity.Id == journey.Activity.Id)
                            && TrainingRoadRequested?.Invoke(journey.Town, journey.Activity.Id, $"{purpose}, {journey.Activity.Names.Local()}", live.Signature.Id) == true)
                            Close();
                    }));
                }
            }
            string body = choices.Count > 0 ? Loc.T("지금 소지금으로 가능한 수련을 먼저 보여 줍니다.")
                : Loc.T("지금 알려진 길로 갈 수 있는 수련처가 없다.");
            return (title, body, choices);
        });
    }

    internal static DoorChoice TrainingJourneyChoice(CampaignRun run, Character hero, GeneralTraining training,
        TrainingJourney journey, Action previewRoad)
    {
        string caption = Loc.F("{0}, 마치기까지 약 {1}", run.RegionName(journey.Town), TimeText.JourneyDuration(journey.CompletionTicks));
        string outcome = GeneralSkillText.PracticeResult(training, journey.Preview);
        string lesson = Loc.F("{0}, 이동 {1}, 수련 {2}", journey.Activity.Names.Local(),
            TimeText.JourneyDuration(journey.TravelTicks), TimeText.JourneyDuration((long)journey.Activity.Hours * CampaignWorld.TicksPerHour));
        var details = new List<string>(5);
        int shortfall = journey.SilverShortfall(hero.Silver);
        if (shortfall > 0)
            details.Add(Loc.F("수련에 은 {0} 부족", shortfall));
        else if (journey.FastRouteShortfall(hero.Silver) is > 0 and var routeShortfall)
            details.Add(Loc.F("빠른 길로 가면 은 {0} 부족", routeShortfall));
        if (journey.Activity.Cost > 0)
            details.Add(Loc.F("수련비 은 {0}", journey.Activity.Cost));
        if (journey.Activity.Requires.MinSilver > 0)
            details.Add(Loc.F("수련 뒤 남겨야 할 은 {0}", journey.Activity.Requires.MinSilver));
        if (journey.GateToll > 0)
            details.Add(Loc.F("빠른 길 통행료 은 {0}", journey.GateToll));
        details.Add(outcome);
        details.Add(lesson);
        string hint = string.Join(", ", details);
        return new DoorChoice(caption, null, previewRoad, hint);
    }
}
