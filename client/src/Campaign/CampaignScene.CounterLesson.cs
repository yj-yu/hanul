using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Func<(string, string, IReadOnlyList<DoorChoice>)> SchoolDoorCard(string venue, Character hero)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        int region = _townView!.Region;
        Ability ability = venue == "yard" ? Ability.Valour : Ability.Wisdom;

        // Keep this master's offer fixed while the player reads it. Prefer the school
        // they travelled here for, then a course they can take in the hall's discipline.
        int planned = run.DojoVisit is { } visit && visit.Hero == hero.Id && visit.Region == region
            ? world.DojoIndexOf(visit.School) : -1;
        int dojo = world.DojosAt(region)
            .Where(i => CampaignWorld.DojoAbility(world.DojoDefs[i]) == ability)
            .OrderByDescending(i => i == planned)
            .ThenBy(i => world.DojoObstacle(hero, i) is not null)
            .ThenByDescending(i => CampaignWorld.DojoGain(hero, world.DojoDefs[i]))
            .ThenByDescending(i => world.DojoDefs[i].Cap)
            .FirstOrDefault(-1);
        int? reviewedScore = null;
        int? submitted = null;
        return Choices;

        (string, string, IReadOnlyList<DoorChoice>) Choices()
        {
            string title = LifeText.Venue(venue);
            var compare = new DoorChoice(Loc.T("도장 수련을 본다"), null, () => OpenDojos(ability), PeopleText.Ability(ability));
            var other = new DoorChoice(Loc.T("이곳에서 할 일을 본다"), null, () => OpenActionMenu(venue: venue));
            var leave = new DoorChoice(Loc.T("물러난다"), null, () => { });
            bool resolved = submitted < world.Tick;
            if (resolved)
                submitted = null;
            if (world.CourseOf(hero.Id) is { } course && world.DojoIndexOf(course.Dojo) is >= 0 and var active)
            {
                reviewedScore = null;
                if (resolved && active == dojo && course.Region == region)
                {
                    _townView?.KeeperSays(ability == Ability.Valour
                        ? Loc.IsEnglish ? "Start with your stance." : "먼저 자세부터 잡아 보게."
                        : Loc.IsEnglish ? "Open the first scroll." : "첫 두루마리를 펴 보게.");
                }
                var current = world.DojoDefs[active];
                int remaining = Math.Max(0, course.DueDay - world.Day);
                string left = Loc.IsEnglish && remaining == 1 ? "1 day left" : Loc.F("{0}일 남음", remaining);
                string progress = Loc.IsEnglish ? $"In training · {left}" : $"수련 중 · {left}";
                var done = new DoorChoice(Loc.IsEnglish ? "End conversation" : "대화를 마친다", null,
                    () => { }, Loc.T("고을을 떠나면 수련이 끊긴다"));
                return (title, $"{current.Names.Local()}\n{current.Master.Local()}\n{progress}", [done, compare, other]);
            }
            if (dojo < 0)
                return (title, Loc.T("이 고을에는 지금 맞는 수련이 없다."), [compare, other, leave]);

            var hall = world.DojoDefs[dojo];
            int score = hero.Get(ability);
            int gain = CampaignWorld.DojoGain(hero, hall);
            int fee = CampaignWorld.DojoFee(hero, hall);
            string days = Loc.F("{0}일", CampaignWorld.DojoDays(hero, hall));
            string cost = Loc.IsEnglish ? $"{fee} silver" : Loc.F("은 {0}", fee);
            string lesson = $"{PeopleText.Ability(ability)} {score} → {score + gain}";
            if (gain == 0 && world.DojoPracticeOf(hero, hall) is { } practice)
                lesson = Loc.F("{0} 수련 +{1}", world.SkillList[practice.Skill].Names.Local(), practice.Points);
            string terms = $"{hall.Names.Local()}\n{hall.Master.Local()}\n{lesson} · {days} · {cost}";
            string? blocked = Blocked(fee);
            if (reviewedScore != score || blocked is not null)
                reviewedScore = null;
            if (reviewedScore.HasValue)
            {
                string pay = Loc.IsEnglish ? $"Pay {fee} silver and train" : $"은 {fee} 내고 수련 시작";
                return (title, terms, [
                    new DoorChoice(pay, null, Enrol, Loc.T("고을을 떠나면 수련이 끊긴다"), KeepOpen: true),
                    new DoorChoice(Loc.T("돌아가기"), null, () => reviewedScore = null, KeepOpen: true),
                ]);
            }
            var ask = new DoorChoice(Loc.IsEnglish ? "Ask to train" : "수련을 청한다", blocked,
                () => reviewedScore = score, Loc.T("고을을 떠나면 수련이 끊긴다"), KeepOpen: true);
            return (title, terms, [ask, compare, other, leave]);

            void Enrol()
            {
                // Both tuition and duration depend on the score. Do not charge a
                // changed quote, or repeat an order before the next campaign tick.
                if (reviewedScore != hero.Get(ability) || Blocked(fee) is not null)
                    return;
                reviewedScore = null;
                submitted = world.Tick;
                run.TrainAtDojo(dojo);
                if (!run.Time.Running)
                    run.StepOnce();
            }
        }

        string? Blocked(int fee)
        {
            if (_run != run || run.Hero != hero || run.StationaryTownOf(hero) != region
                || run.AwaitingBattle is not null || run.AutoResolvingBattle is not null || submitted == world.Tick)
                return Loc.T("지금은 수련할 수 없다");
            return world.DojoObstacle(hero, dojo) switch
            {
                null => null,
                "silver" => Loc.F("수련비 은 {0}이 모자란다", Math.Max(0, fee - hero.Silver)),
                "taught" => Loc.T("이 사범에게서는 더 배울 것이 없다"),
                "busy" => Loc.T("이미 수련 중이다"),
                "travel" => Loc.T("고을에 도착한 뒤 도장을 이용할 수 있다"),
                _ => Loc.T("지금은 수련할 수 없다"),
            };
        }
    }
}
