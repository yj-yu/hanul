using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal bool AtHearing(Testimony t) => HeroMode && !Autoplay && t.Hero == HeroId
        && Hero is { } person && StationaryTownOf(person) == t.Town && person.Faction == t.Faction;

    internal bool MayAnswer(Testimony t, TestimonyChoice choice) =>
        AtHearing(t) && CanWatchPay() && World.CanAnswerTestimony(t, choice);

    internal void Answer(Testimony t, TestimonyChoice choice)
    {
        if (!MayAnswer(t, choice)) return;
        Time.Pause();
        _simulation.Submit(new AnswerTestimonyCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Report = t, Choice = choice,
        });
        if (!StepOnce()) return;
        CheckTestimony();
    }

    // A dispatch comes from a force already on the campaign map. It is a sighting,
    // never a reservation: other armies can reach the band first.
    internal readonly record struct Sighting(int Army, int Region, int Men, int Hours);

    internal Sighting? NearbyOutlaws(Testimony t)
    {
        if (!AtHearing(t) || World.TestimonyFor(HeroId) != t || !CanWatchPay()
            || Hero is not { Army: >= 0 } hero || PendingArmyManeuver(hero.Army) is not null
            || World.ArmyById(hero.Army) is not { State: ArmyState.Idle, IsAlive: true, Delegated: false, Raiding: false } ours
            || ours.General != HeroId || ours.Path.Count != 0 || ours.Node != t.Town) return null;
        Sighting? best = null;
        int earliest = int.MaxValue;
        foreach (var force in World.Armies)
        {
            if (!force.Outlaw || !force.IsAlive || force.State != ArmyState.Idle || force.Node < 0
                || force.Node == t.Town || !World.Hostile(ours, force)
                || World.FindPath(ours, t.Town, force.Node) is not { Count: > 0 and <= 2 } path
                || World.ForecastMarch(ours, path, newOrder: true) is not { } trip
                || trip.ArrivalTick >= earliest) continue;
            earliest = trip.ArrivalTick;
            int hours = (earliest - World.Tick + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
            best = new Sighting(force.Id, force.Node, force.Strength, hours);
        }
        return best;
    }

    internal void RideFromWard(Testimony t, Sighting target)
    {
        if (t.Stage is TestimonyStage.Heard or TestimonyStage.Closed || NearbyOutlaws(t) != target) return;
        Time.Pause();
        March(Hero!.Army, World.RegionData(target.Region).Id);
        if (StepOnce()) CheckTestimony();
    }

    private void CheckTestimony()
    {
        if (!HeroMode || Autoplay || World.TestimonyFor(HeroId) is not { } t || t.Tick != World.Tick
            || t.Stage == TestimonyStage.Serving) return;
        if (t.Stage == TestimonyStage.Closed)
        {
            if (t.Diverted > 0 && t.Tick == t.Muster + CampaignWorld.TicksPerDay && World.Regions[t.Town].Owner == t.Faction)
                Note(Loc.F("{0}에서 장정 {1}명이 하루 간병을 마쳤다.", RegionName(t.Town), t.Diverted));
            return;
        }
        if (AtHearing(t)) Time.Pause();
        string listener = PersonName(t.Listener), town = RegionName(t.Town);
        Note(t.Stage switch
        {
            TestimonyStage.Heard => Loc.F("{0}에서 {1} 장수의 생환 약속 파기를 증언했다. 이 말을 들은 {2} 님이 사비 {3}냥을 냈다.",
                town, PeopleText.Subject(PersonName(t.Witness)), listener, t.Silver),
            TestimonyStage.Kept => Loc.F("{0}에서 세 시간 동안 부상병 곁을 지켰다.", town),
            TestimonyStage.Broken => Loc.F("{0}의 간병을 마치지 못했다. 빈자리는 장정들이 맡는다.", town),
            TestimonyStage.Supplied => Loc.F("{0}의 간병 일손을 구하려고 장터에 군량 {1}인분을 보냈다.", town, t.Grain),
            TestimonyStage.Local => Loc.F("{0}의 간병을 {1} 님에게 맡겼다.", town, listener),
            _ => Loc.F("{0} 점호에서 간병으로 빠진 장정 {1}명. 다음 자정에 돌아온다.", town, t.Diverted),
        });
    }
}
