using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class ExplorePanel
{
    private bool BuildEscortEntries(CampaignWorld world, Character hero)
    {
        CampaignRun run = _run!;
        bool any = false;
        if (run.EscortPaymentReceipt is int paid)
        {
            any = true;
            string receipt = paid > 0 ? Loc.F("호위 품삯을 받았다, 은 {0}", paid) : Loc.T("정산에서 호위 품삯을 받지 못했다.");
            _rows!.AddChild(Row(receipt, paid > 0 ? UiPalette.Jade : UiPalette.Vermilion, wrap: true));
        }
        foreach (RoadEscort escort in world.ActiveRoadEscorts(hero))
        {
            any = true;
            string title = escort.Relief
                ? Loc.F("구호 수레 호위, {0}, 예상 품삯 은 {1}", run.RegionName(escort.Destination), escort.Pay)
                : Loc.F("상단 호위, {0}, 예상 품삯 은 {1}", run.RegionName(escort.Destination), escort.Pay);
            _rows!.AddChild(Row(title, UiPalette.GoldHi, wrap: true));
            string status = escort.AtDestination
                ? Loc.T("정산 때까지 이곳에 머물러야 한다.")
                : escort.Relief ? Loc.F("수레와 함께 도착 예정, {0}", run.Clock(escort.Arrive))
                : Loc.F("상단 도착 예정, {0}", run.Clock(escort.Arrive));
            _rows.AddChild(Row(Loc.F("{0}, 정산 {1}", status, run.Clock(escort.Settle)), UiPalette.CreamLo, wrap: true));
            if (escort.AtDestination && run.CanWaitAtSettlement(escort.Destination))
            {
                var actions = new HBoxContainer();
                _rows.AddChild(actions);
                int offeredHero = hero.Id;
                int? offeredWait = run.WaitingForEscort;
                bool waiting = offeredWait == escort.Passer;
                Button wait = HotkeyButtons.Make(waiting ? Loc.T("대기 취소") : Loc.T("정산까지 대기"), "clock");
                wait.Pressed += () =>
                {
                    if (!BookOpen || !ReferenceEquals(_run, run))
                    {
                        return;
                    }

                    // A settlement tick or another wait may have changed this row before the click.
                    if (EscortWaitSelection.CanApply(offeredHero, run.HeroId, offeredWait, run.WaitingForEscort))
                    {
                        if (waiting)
                        {
                            run.CloseEscortPayment();
                        }
                        else if (run.CanWaitAtSettlement(escort.Destination))
                        {
                            run.WaitForEscortPayment(escort.Passer);
                        }
                    }
                    Rebuild();
                };
                actions.AddChild(wait);
            }
        }
        return any;
    }
}
