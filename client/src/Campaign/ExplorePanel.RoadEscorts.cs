using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class ExplorePanel
{
    private bool BuildEscortEntries(CampaignWorld world, Character hero)
    {
        CampaignRun run = _run!;
        bool any = false;
        foreach (RoadEscort escort in world.ActiveRoadEscorts(hero))
        {
            any = true;
            _rows!.AddChild(Row(Loc.F("상단 호위 · {0} · 예상 품삯 은 {1}", run.RegionName(escort.Destination), escort.Pay),
                UiPalette.GoldHi, wrap: true));
            string status = escort.AtDestination
                ? Loc.T("정산 때까지 이곳에 머물러야 한다.")
                : Loc.F("상단 도착 예정 · {0}", run.Clock(escort.Arrive));
            _rows.AddChild(Row(Loc.F("{0} · 정산 {1}", status, run.Clock(escort.Settle)), UiPalette.CreamLo, wrap: true));
        }
        return any;
    }
}
