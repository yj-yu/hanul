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
        if (CampaignOverlayOpen || _run is not { AwaitingBattle: null, AutoResolvingBattle: null } run || _hudLayer is null)
        {
            return;
        }

        int armyId = _selectedArmy >= 0 ? _selectedArmy : run.Hero is { } hero ? World.ArmyLedBy(hero.Id)?.Id ?? -1 : -1;
        if (World.ArmyById(armyId) is not { } army || !run.CanReadArmySupplyLine(army))
            return;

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
        _supplyLineArmy = armyId;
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
            ? Loc.F("자정 장부, 군량 {0:0.##} → {1:0.##}일분", receipt.Before.ToDouble(), receipt.After.ToDouble())
            : null;
        if (World.ArmyById(_supplyLineArmy) is not { } army || !run.CanReadArmySupplyLine(army))
        {
            return (title, receiptStatus ?? Loc.T("보급을 확인할 부대를 고르세요."), new[] { close });
        }

        int camp = CampaignRun.ArmySupplyCamp(army);
        string campName = run.RegionName(camp);
        string position = army.Node >= 0
            ? Loc.F("{0}, 군량 {1:0.#}일분", campName, army.Food.ToDouble())
            : Loc.F("다음 고을 {0}, 군량 {1:0.#}일분", campName, army.Food.ToDouble());
        ArmyCampSupply? source = World.SupplyAtArmyCamp(army, camp);
        int depot = source switch
        {
            { IsLocal: false } market => market.Region,
            null => World.LinksOf(camp)
                .Where(region => World.Regions[region].Owner == army.Faction && World.CityAt(region) is not null)
                .DefaultIfEmpty(-1).Min(),
            _ => -1,
        };
        var choices = new List<DoorChoice>();
        string sourceStatus = source switch
        {
            { IsLocal: true } local => Loc.F("고을 창고에 군량 {0:0.##}일분", local.RationsAvailable.ToDouble()),
            { } market => Loc.F("{0} 장터에서 살 수 있는 군량 {1:0.##}일분",
                run.RegionName(market.Region), market.RationsAvailable.ToDouble()),
            null when depot >= 0 => Loc.F("직전 장부, {0}에서 보급 중단", run.RegionName(depot)),
            null => Loc.T("인접한 아군 장터가 없다."),
        };
        string? notice = receiptStatus ?? (run.ArmySupplyWaitDue(army.Id) is int due
            ? Loc.F("{0} 장부를 기다리는 중", run.Clock(due)) : null);

        if (run.IsWaitingAtArmyCamp(army))
        {
            if (run.ArmySupplyWaitDue(army.Id) is not null)
            {
                choices.Add(new DoorChoice(Loc.T("대기 취소"), null, run.CancelArmySupplyWait, KeepOpen: true));
            }
            else if (run.ArmySupplyWaitBlock(army) is { } blocked)
            {
                notice ??= blocked;
            }
            else
            {
                choices.Add(new DoorChoice(Loc.T("자정 보급 기다리기"), null, () =>
                {
                    if (!run.WaitForArmySupply(army.Id))
                        card.Notice(Loc.T("보급 상황이 달라졌다."));
                }, KeepOpen: true));
            }
        }
        else if (run.PendingArmyManeuver(army.Id) is { Kind: SavedArmyManeuverKind.Halt })
        {
            notice ??= Loc.T("정지 명령이 대기 중입니다.");
        }
        else if (army.Node < 0 && run.PendingArmyManeuver(army.Id) is not null)
        {
            notice ??= Loc.T("대기 중인 명령에 따라 다음 정차지가 달라질 수 있습니다.");
        }
        else if (source is { RationsAvailable.Sign: > 0 })
        {
            choices.Add(new DoorChoice(Loc.F("{0}에서 보급을 위해 정지", campName), null,
                () => HaltAtSupplyCamp(run, army.Id, camp), KeepOpen: true));
        }

        if (depot >= 0)
        {
            notice ??= ObservedSupplyPresence(run, depot, army.Faction, ledgerOpen: source is not null);
            choices.Add(new DoorChoice(Loc.F("지도에서 {0} 보기", run.RegionName(depot)), null, () => LookAtRegion(depot)));
        }

        if (run.SupplyMarchOf(army) is { } plan && army.Node == camp)
        {
            if (run.CanResumeSupplyMarch(army, plan))
            {
                string? onward = plan.Path.Count > 1 ? string.Join(" → ", plan.Path.Select(run.RegionName)) : null;
                var resume = new DoorChoice(Loc.F("{0}까지 행군 재개", run.RegionName(plan.Path[^1])), null, () =>
                {
                    if (run.ResumeSupplyMarch(army.Id))
                        card.Close();
                    else
                        card.Notice(Loc.T("남은 경로를 다시 확인하세요."));
                }, Hint: onward, KeepOpen: true);
                choices.Insert(0, resume);
            }
            else if (run.IsWaitingAtArmyCamp(army))
            {
                notice ??= Loc.T("남은 경로로 행군할 수 없습니다.");
            }
        }

        choices.Add(close);
        string body = $"{position}\n{sourceStatus}";
        return (title, notice is null ? body : $"{body}\n{notice}", choices);
    }

    private void HaltAtSupplyCamp(CampaignRun run, int armyId, int camp)
    {
        if (_run == run && run.AwaitingBattle is null && run.AutoResolvingBattle is null
            && World.ArmyById(armyId) is { } army && run.CanReadArmySupplyLine(army)
            && (army.Node >= 0 || run.PendingArmyManeuver(army.Id) is null)
            && CampaignRun.ArmySupplyCamp(army) == camp && World.SupplyAtArmyCamp(army, camp) is { RationsAvailable.Sign: > 0 })
        {
            run.HaltForSupplyCamp(army, camp);
            _supplyLineCard!.Close();
        }
        else
        {
            _supplyLineCard!.Notice(Loc.T("보급 상황이 달라졌다."));
        }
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
                    ? Loc.T("적대군이 보인다, 다음 보급에 위험")
                    : Loc.T("현재 지도에 적대군 주둔이 보인다.");
            }
        }

        return ledgerOpen
            ? Loc.T("현재 지도에 보이는 적대 주둔군이 없다.")
            : Loc.T("보이는 적대군 없음, 장부는 아직 차단");
    }
}