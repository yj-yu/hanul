namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    // FinishRally owns the one simulation step. Reuse only the very field
    // that sent this levy out. A changed destination or another battle must
    // still go through the normal campaign startup and its pending orders.
    internal bool ResumeRallyRoad()
    {
        if (_run is not { ReturnFromRally: true, HeroMode: true, Autoplay: false,
                Sleeping: false, HeroInCustody: false, AwaitingBattle: null, AutoResolvingBattle: null,
                Hero: { IsAlive: true, Army: < 0, TravelTo: < 0, Follows: < 0 } hero } run
            || CampaignHandoff.Active || CampaignHandoff.Run != run || CampaignOverlayOpen
            || _townView is not { Active: false } || _fieldView is not { Active: true, Visible: true } field
            || run.PendingArmyManeuver() != null) return false;

        int region = World.LocationOf(hero);
        if (region < 0 || region != _approachingTown || _gateStamp != TownView.GateStamp(World, region)
            || !field.ReturnWatchToGate(run, region)) return false;

        _clip?.Hide();
        ShowTime(0f);
        PresentExplorationFocus();
        UpdateHud(exploring: true);
        // EnterFields normally records this in the saved chronicle. Consume
        // the return only after all presentation work has succeeded.
        run.Note(Loc.F("{0}의 들판으로 나섰다", run.RegionName(region)));
        run.ReturnFromRally = false;
        return true;
    }
}
