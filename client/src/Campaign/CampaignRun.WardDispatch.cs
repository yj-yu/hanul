using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // Transient decision on the march. The campaign already saves the chronicle,
    // the exact location on the road, and any new order issued in response.
    internal readonly record struct WardDispatch(int Tick, int Army, int Victor, int Ahead, int Home, int Men, int Prize);
    internal WardDispatch? Dispatch { get; private set; }

    private void CheckWardRoad(int first)
    {
        Dispatch = null;
        if (!HeroMode || Autoplay || first == _fresh.Count || Hero is not { Army: >= 0 } hero
            || World.TestimonyFor(HeroId) is not { } t || World.Tick - t.Opened > 7 * CampaignWorld.TicksPerDay
            || World.ArmyById(hero.Army) is not { State: ArmyState.Marching, Node: < 0, Delegated: false } army
            || army.General != HeroId || army.EdgeTo == t.Town || (army.Path.Count > 0 && army.Path[^1] != army.EdgeTo))
            return;
        for (int i = first; i < _fresh.Count; i++)
        {
            var e = _fresh[i];
            if (e.Kind != CampaignEventKind.OutlawsScattered || e.Region != army.EdgeTo
                || e.ArmyB == army.Id || e.CharacterA < 0 || World.CharacterById(e.CharacterA) is not { IsAlive: true }) continue;
            Dispatch = new WardDispatch(World.Tick, army.Id, e.CharacterA, e.Region, t.Town, army.Strength, e.Amount);
            Time.Pause();
            Note(Loc.F("{0} 먼저 {1}의 도적을 몰아냈다. 우리 부대 {2}명은 아직 길 위에 있다.",
                PeopleText.Subject(PersonName(e.CharacterA)), RegionName(e.Region), army.Strength));
            return;
        }
    }

    internal ArmyMarchForecast? BackToWard(WardDispatch news)
    {
        if (Dispatch != news || World.Tick != news.Tick || !CanWatchPay()
            || World.Regions[news.Home].Owner != Hero?.Faction || PendingArmyManeuver(news.Army) is not null
            || World.ArmyById(news.Army) is not { State: ArmyState.Marching, Node: < 0, IsAlive: true } army
            || army.General != HeroId || army.EdgeTo != news.Ahead || World.IsDazed(army)
            || World.FindPath(army, news.Ahead, news.Home) is not { } path
            || !CampaignWorld.MarchTurnsBack(army, path)) return null;
        return World.ForecastMarch(army, path, newOrder: true);
    }

    internal void AnswerDispatch(WardDispatch news, bool turn)
    {
        if (Dispatch != news || World.Tick != news.Tick) return;
        if (turn)
        {
            if (BackToWard(news) is null) return;
            March(news.Army, World.RegionData(news.Home).Id);
            if (StepOnce() && World.ArmyById(news.Army)?.EdgeFrom == news.Ahead)
                Note(Loc.F("{0}에서 온 급보를 듣고 {1} 쪽으로 말머리를 돌렸다.", RegionName(news.Ahead), RegionName(news.Home)));
        }
        Dispatch = null;
    }
}
