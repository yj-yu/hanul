using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownPanel
{
    private readonly record struct TrainingJourney(int Town, int Ticks, ActivityDef Activity);

    private DoorCard? _trainingJourneyCard;
    private (CampaignRun Run, int Hero, int Origin, int Tick, ContentId Skill)? _journeySearch;
    private TrainingJourney[] _trainingJourneys = [];

    internal event Func<int, ContentId, string, bool>? TrainingRoadRequested;

    private IReadOnlyList<TrainingJourney> TrainingJourneys(CampaignRun run, Character hero, GeneralTraining training)
    {
        int origin = run.StationaryTownOf(hero);
        if (origin < 0 || training.NextPracticeLevel <= 0)
            return Array.Empty<TrainingJourney>();

        var key = (run, hero.Id, origin, run.World.Tick, training.PracticeSkill.Id);
        if (_journeySearch == key)
            return _trainingJourneys;

        CampaignWorld world = run.World;
        IReadOnlyList<int> ticks = world.KnownRoadTravelTicks(hero);
        ActivityDef[] activities = world.ActivityList
            .Where(activity => !activity.Story && !activity.Crime && activity.PracticeGain(training.PracticeSkill.Id).Max > 0
                && !world.ActivityOffered(hero, activity))
            .OrderByDescending(activity => activity.PracticeGain(training.PracticeSkill.Id).Min)
            .ThenBy(activity => activity.Hours).ThenBy(activity => activity.Cost).ToArray();
        _trainingJourneys = activities.Length == 0 || ticks.Count == 0 ? [] : world.LandRegions
            .Where(town => town != origin && (uint)town < (uint)ticks.Count && ticks[town] < int.MaxValue && world.HasTown(town))
            .OrderBy(town => ticks[town]).ThenBy(town => town)
            .Select(town => (Town: town, Activity: activities.FirstOrDefault(activity => world.ActivityOfferedAt(hero, activity, town))))
            .Where(candidate => candidate.Activity is not null)
            .Take(DoorCard.MaxChoices)
            .Select(candidate => new TrainingJourney(candidate.Town, ticks[candidate.Town], candidate.Activity!))
            .ToArray();
        _journeySearch = key;
        return _trainingJourneys;
    }

    private void OpenTrainingJourneyCard(CampaignRun run, Character hero, GeneralTraining training)
    {
        if (TrainingJourneys(run, hero, training).Count == 0)
            return;

        if (_trainingJourneyCard is null)
        {
            _trainingJourneyCard = new DoorCard { Name = "TrainingJourneys", Position = new Vector2(146, 91) };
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
                    string caption = Loc.F("{0}, 약 {1}", run.RegionName(journey.Town), TimeText.Duration(journey.Ticks));
                    int cost = journey.Activity.Requires.MinSilver + journey.Activity.Cost;
                    string lesson = Loc.F("{0}, {1}시간", journey.Activity.Names.Local(), journey.Activity.Hours);
                    string hint = cost > 0 ? lesson + ", " + Loc.F("은 {0}", cost) : lesson;
                    choices.Add(new DoorChoice(caption, null, () =>
                    {
                        _journeySearch = null;
                        if (_run == run && run.Hero == hero && TrainingJourneys(run, hero, current).Any(candidate =>
                            candidate.Town == journey.Town && candidate.Activity.Id == journey.Activity.Id)
                            && TrainingRoadRequested?.Invoke(journey.Town, journey.Activity.Id, $"{purpose}, {journey.Activity.Names.Local()}") == true)
                            Close();
                    }, hint));
                }
            }
            return (title, choices.Count > 0 ? purpose : Loc.T("지금 알려진 길로 갈 수 있는 수련처가 없다."), choices);
        });
    }
}
