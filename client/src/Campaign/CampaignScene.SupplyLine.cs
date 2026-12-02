using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _supplyLineCard;
    private int _supplyLineArmy;

    private void OpenSupplyLine()
    {
        if (_run is null || _run.AwaitingBattle is not null || _hudLayer is null)
        {
            return;
        }

        if (_supplyLineCard is null)
        {
            _supplyLineCard = new DoorCard
            {
                Name = "SupplyLine",
                Position = new Vector2((ViewWidth - 320f) / 2, 50),
                ZIndex = 9,
            };
            _supplyLineCard.Closed += () => _run?.CancelArmySupplyWait();
            _hudLayer.AddChild(_supplyLineCard);
        }

        _supplyLineCard.Close();
        _supplyLineArmy = _selectedArmy >= 0 ? _selectedArmy : _run.Hero is { } hero ? World.ArmyLedBy(hero.Id)?.Id ?? -1 : -1;
        _explorePanel?.DismissArrival();
        _supplyLineCard.Open(SupplyLineChoices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) SupplyLineChoices()
    {
        CampaignRun run = _run!;
        DoorCard card = _supplyLineCard!;
        string title = Loc.T("보급선 확인");
        var close = new DoorChoice(Loc.T("닫기"), null, card.Close);
        string? receiptStatus = run.ArmySupplyReceipt(_supplyLineArmy) is { } receipt
            ? Loc.F("자정 장부 · 군량 {0:0.##} → {1:0.##}일분", receipt.Before.ToDouble(), receipt.After.ToDouble())
            : null;
        if (World.ArmyById(_supplyLineArmy) is not { } army || !run.CanReadArmySupplyLine(army))
        {
            return (title, receiptStatus ?? Loc.T("직접 지휘하는 외지 주둔군을 고른다."), new[] { close });
        }

        string camp = Loc.F("{0} · 군량 {1:0.#}일분", run.RegionName(army.Node), army.Food.ToDouble());
        City? supplier = World.SupplyDepotOf(army);
        DoorChoice wait = run.ArmySupplyWaitDue(army.Id) is not null
            ? new DoorChoice(Loc.T("대기 취소"), null, run.CancelArmySupplyWait, KeepOpen: true)
            : new DoorChoice(Loc.T("자정 보급 기다리기"), supplier is null
                ? Loc.T("지금 열린 보급선이 없다.")
                : army.Food.FloorToInt() >= CampaignWorld.MaxFoodDays - 1 ? Loc.T("지금은 필요한 군량이 가득하다.") : null,
                () =>
                {
                    if (!run.WaitForArmySupply(army.Id))
                    {
                        card.Notice(Loc.T("보급 상황이 달라졌다."));
                    }
                }, KeepOpen: true);
        string? waitStatus = receiptStatus ?? (run.ArmySupplyWaitDue(army.Id) is int due
            ? Loc.F("{0} 장부를 기다리는 중", run.Clock(due)) : null);
        int depot = supplier?.Region ?? World.LinksOf(army.Node)
            .Where(region => World.Regions[region].Owner == army.Faction && World.CityAt(region) is not null)
            .DefaultIfEmpty(-1).Min();
        if (depot < 0)
        {
            string noDepot = camp + "\n" + Loc.T("인접한 아군 장터가 없다.");
            return (title, waitStatus is null ? noDepot : noDepot + "\n" + waitStatus, new[] { wait, close });
        }

        string depotName = run.RegionName(depot);
        string ledger = supplier is not null
            ? Loc.F("직전 장부 · {0}에서 보급 가능", depotName)
            : Loc.F("직전 장부 · {0}에서 보급 중단", depotName);
        string presence = waitStatus ?? ObservedSupplyPresence(run, depot, army.Faction, supplier is not null);
        var focus = new DoorChoice(Loc.F("지도에서 {0} 보기", depotName), null, () =>
        {
            card.Close();
            LookAtRegion(depot);
        });
        return (title, $"{camp}\n{ledger}\n{presence}", new[] { wait, focus, close });
    }

    private string ObservedSupplyPresence(CampaignRun run, int depot, int faction, bool ledgerOpen)
    {
        // The logistics ledger uses the last city reckoning. Only the currently visible map can testify about the army there now.
        if (!MapFrame.HasPoint(Screen(_regionPixels[depot]))
            || (run.HeroMode && (run.Explorer is not { } explorer || explorer.Regions[depot] != RegionKnowledge.Visited)))
        {
            return Loc.T("현재 주둔 상황을 지도에서 확인할 수 없다.");
        }

        foreach (Army observer in World.Armies)
        {
            if (observer is not { IsAlive: true } || observer.Node != depot
                || !_armyPixels.TryGetValue(observer.Id, out Vector2 pin) || !MapFrame.HasPoint(pin))
            {
                continue;
            }

            int side = World.SideOf(observer);
            if (observer.Outlaw || (side >= 0 && side != faction && World.AtWar(side, faction)))
            {
                return ledgerOpen
                    ? Loc.T("적대군이 보인다 · 다음 보급에 위험")
                    : Loc.T("현재 지도에 적대군 주둔이 보인다.");
            }
        }

        return ledgerOpen
            ? Loc.T("현재 지도에 보이는 적대 주둔군이 없다.")
            : Loc.T("보이는 적대군 없음 · 장부는 아직 차단");
    }
}