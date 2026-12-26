using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal readonly record struct CampState(int Men, int Fatigue, double Food, int Stores);
    internal readonly record struct WardCamp(int Army, int Town, int Arrival, CampState Before, CampState? After = null);
    internal WardCamp? WardStop { get; private set; }

    // Observe arrival and the actual next levy. No second recruitment, healing or supply grant.
    private int WardRoadArmy() => HeroMode && !Autoplay && Hero is { Army: >= 0 } hero
        && World.ArmyById(hero.Army) is { State: ArmyState.Marching, Node: < 0 } ? hero.Army : -1;

    private void CheckWardHome(int moving)
    {
        if (moving < 0 && WardStop is null) return;
        if (!HeroMode || Autoplay || Hero is not { Army: >= 0 } hero
            || World.ArmyById(hero.Army) is not { State: ArmyState.Idle, IsAlive: true, Node: >= 0, Delegated: false } army
            || army.General != HeroId || World.TestimonyFor(HeroId) is not { Stage: TestimonyStage.Closed } t
            || army.Node != t.Town || hero.Faction != t.Faction || World.Regions[t.Town].Owner != t.Faction
            || World.PendingBattles.Any(b => b.ArmyA == army.Id || b.ArmyB == army.Id))
        {
            WardStop = null;
            return;
        }
        CampState Count() => new(army.Strength, army.Fatigue.FloorToInt(), army.Food.ToDouble(), World.Regions[t.Town].Food);
        if (moving == army.Id && World.Tick - t.Opened <= 7 * CampaignWorld.TicksPerDay)
        {
            WardStop = new WardCamp(army.Id, t.Town, World.Tick, Count());
            Time.Pause();
        }
        else if (WardStop is { } stop)
        {
            if (stop.Army != army.Id || stop.After is not null) WardStop = null;
            else if (World.Tick % CampaignWorld.TicksPerDay == 0)
            {
                CampState before = stop.Before, after = Count();
                WardStop = stop with { After = after };
                Time.Pause();
                Note(Loc.F("{0} 귀환 뒤 첫 점호. 병력 {1} → {2}명, 피로 {3} → {4}, 곳간 {5} → {6}일.",
                    RegionName(stop.Town), before.Men, after.Men, before.Fatigue, after.Fatigue, before.Stores, after.Stores));
            }
        }
    }

    internal void DismissWardStop() => WardStop = null;
}
