using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _supplyLineCard;
    private int _supplyLineArmy;
    private SavedBattleReview? _supplyLineBattle;

    private void OpenSupplyLine() => OpenSupplyLine(null);

    private void OpenSupplyLine(SavedBattleReview? battle) => OpenArmyLogistics(battle, spoils: false);

    private void OpenArmyLogistics(SavedBattleReview? battle, bool spoils)
    {
        if (CampaignOverlayOpen || _run is not { AwaitingBattle: null, AutoResolvingBattle: null } run || _hudLayer is null)
        {
            return;
        }

        int heroArmy = run.Hero is { } hero ? World.ArmyLedBy(hero.Id)?.Id ?? -1 : -1;
        int armyId = spoils ? heroArmy : battle?.Army ?? (_selectedArmy >= 0 ? _selectedArmy : heroArmy);
        bool canReadArmy = World.ArmyById(armyId) is { } army
            && (spoils ? run.CanShareArmySpoils(army) : run.CanReadArmySupplyLine(army));
        bool canReadTechniques = !spoils && battle is { } report && report.HasRecentTechniqueUse(run.World.Tick);
        if (!canReadArmy && !canReadTechniques)
            return;

        if (_supplyLineCard is null)
        {
            _supplyLineCard = new DoorCard
            {
                Name = "SupplyLine",
                Position = new Vector2((ViewWidth - 320f) / 2, 50),
                ZIndex = 9,
                BodyMaxHeight = 72,
                SelectedHintHeight = 56,
            };
            _supplyLineCard.Closed += () => _run?.CancelArmyCampWait();
            _hudLayer.AddChild(_supplyLineCard);
        }

        _supplyLineCard.Close();
        _supplyLineArmy = armyId;
        _supplyLineBattle = battle;
        _explorePanel?.DismissArrival();
        if (spoils)
            OpenSpoilsPage(fromOrders: false);
        else if (canReadArmy)
            _supplyLineCard.Open(SupplyLineChoices);
        else if (battle is { } techniqueReview)
            _supplyLineCard.Open(() => TechniqueReviewChoices(run, _supplyLineCard, techniqueReview));
    }

    private (string, string, IReadOnlyList<DoorChoice>) SupplyLineChoices()
    {
        CampaignRun run = _run!;
        DoorCard card = _supplyLineCard!;
        string title = _supplyLineBattle is null ? Loc.T("군량과 휴식") : Loc.T("전투 뒤 부대 명령");
        var close = new DoorChoice(Loc.T("닫기"), null, card.Close);
        string? receiptStatus = run.ArmyCampReceipt(_supplyLineArmy) is { } receipt
            ? receipt.Rested
                ? Loc.F("휴식 끝, 피로 {0} → {1}", receipt.Before.FloorToInt(), receipt.After.FloorToInt())
                : Loc.F("자정 장부, 군량 {0:0.##} → {1:0.##}일분", receipt.Before.ToDouble(), receipt.After.ToDouble())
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
        var waiting = run.ArmyCampWait(army.Id);
        string? notice = receiptStatus;
        if (waiting is { } wait)
        {
            notice = wait.Resting ? Loc.F("{0}까지 쉬는 중", run.Clock(wait.Due))
                : Loc.F("{0} 장부를 기다리는 중", run.Clock(wait.Due));
            choices.Add(new DoorChoice(Loc.T("대기 취소"), null, run.CancelArmyCampWait, KeepOpen: true));
        }
        else if (run.IsWaitingAtArmyCamp(army))
        {
            if (_supplyLineBattle is { } report && run.QuoteBattleRecovery(report) is { } recovery)
            {
                choices.Add(new DoorChoice(Loc.T("전투 뒤 휴식 비교"), null,
                    () => card.Open(() => BattleRecoveryChoices(run, card, report)), KeepOpen: true,
                    Hint: Loc.F("{0}까지 쉬면 예상 피로 {1}", run.Clock(recovery.Camp.UntilTick), recovery.Camp.FatigueAfter.FloorToInt())));
            }
            else
            {
                AddArmyRestChoices(run, card, army, choices);
            }
            if (run.ArmySupplyWaitBlock(army) is { } blocked)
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
        else if (CanHaltForBattleRecovery(run, army))
        {
            choices.Add(new DoorChoice(Loc.F("{0}에서 쉬기 위해 정지", campName), null,
                () => HaltAtSupplyCamp(run, army.Id, camp), KeepOpen: true));
        }
        else if (source is { RationsAvailable.Sign: > 0 })
        {
            choices.Add(new DoorChoice(Loc.F("{0}에서 보급을 위해 정지", campName), null,
                () => HaltAtSupplyCamp(run, army.Id, camp), KeepOpen: true));
        }

        if (depot >= 0)
        {
            notice ??= ObservedSupplyPresence(run, depot, army.Faction, ledgerOpen: source is not null);
        }

        if (waiting is null && run.SupplyMarchOf(army) is { } plan && army.Node == camp)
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

        if (run.QuoteSpoilsRations(army) is not null)
        {
            choices.Insert(0, new DoorChoice(Loc.T("전리품으로 군량 사기"), null,
                () => card.Open(() => SpoilsRationChoices(run, card)), KeepOpen: true));
        }

        if (_supplyLineBattle is { } pursuit && run.QuoteBattlePursuit(pursuit) is { } chase)
        {
            choices.Insert(0, new DoorChoice(Loc.F("{0}의 퇴각에 대응", run.ArmyLabel(pursuit.PursuitArmy)), null,
                () => card.Open(() => BattlePursuitChoices(run, card, pursuit)), KeepOpen: true,
                Hint: chase.ChaseRegion != chase.Rally
                    ? Loc.F("적의 퇴각로가 {0} 쪽으로 이어집니다.", run.RegionName(chase.ChaseRegion))
                    : Loc.F("적이 향하는 곳은 {0}입니다.", run.RegionName(chase.Rally))));
        }

        if (_supplyLineBattle is { } defeat && run.WithdrawingArmy(defeat) is not null)
        {
            choices.Insert(0, new DoorChoice(Loc.T("퇴각할 곳 고르기"), null,
                () => card.Open(() => WithdrawalChoices(run, card, defeat)), KeepOpen: true));
        }

        if (run.CanShareArmySpoils(army))
        {
            choices.Add(new DoorChoice(Loc.T("전리품 나누기"), null, () => OpenSpoilsPage(fromOrders: true), KeepOpen: true));
        }
        if (choices.Count < DoorCard.MaxChoices - 1 && _supplyLineBattle is { TechniqueUses.Count: > 0 } techniqueReview)
        {
            choices.Add(new DoorChoice(Loc.T("기술 사용 기록"), null,
                () => card.Open(() => TechniqueReviewChoices(run, card, techniqueReview)),
                KeepOpen: true));
        }

        if (depot >= 0 && choices.Count < DoorCard.MaxChoices - 1)
            choices.Add(new DoorChoice(Loc.F("지도에서 {0} 보기", run.RegionName(depot)), null, () => LookAtRegion(depot)));

        choices.Add(close);
        string fatigue = Loc.F("피로 {0}", army.Fatigue.FloorToInt());
        string body = $"{position}, {fatigue}\n{sourceStatus}";
        if (_supplyLineBattle is { } battle)
            body = JoinHint(BattleReviewSummary(run, battle), BattleWoundText(battle), body);
        return (title, notice is null ? body : $"{body}\n{notice}", choices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) WithdrawalChoices(CampaignRun run, DoorCard card, SavedBattleReview review, bool inland = false)
    {
        string title = Loc.T("퇴각할 곳 고르기");
        var back = new DoorChoice(Loc.T("전투 뒤 명령으로"), null, () => card.Open(SupplyLineChoices), KeepOpen: true);
        if (run.WithdrawingArmy(review) is not { } army)
            return (title, Loc.T("부대의 퇴각 상황이 달라졌습니다."), new[] { back });

        ArmyWithdrawalRefuge[] refuges = World.WithdrawalRefuges(army, review.RetreatTo, review.Region).ToArray();
        bool more = !inland && refuges.Any(refuge => refuge.LegsPastRally == 2);
        var choices = new List<DoorChoice>();
        foreach (ArmyWithdrawalRefuge refuge in refuges.Where(refuge => inland == (refuge.LegsPastRally == 2))
            .OrderByDescending(option => option.Region == review.RetreatTo)
            .ThenBy(option => option.March.ArrivalTick).Take(DoorCard.MaxChoices - (more ? 2 : 1)))
        {
            string label = refuge.Region == review.RetreatTo
                ? Loc.F("{0}에서 멈추기", run.RegionName(refuge.Region))
                : Loc.F("{0}까지 더 물러나기", run.RegionName(refuge.Region));
            if (refuge.UnprotectedTicks > 0)
                label = Loc.F("{0} (추격에 노출)", label);

            string supply = refuge.March.FirstShortfallTick is int shortfall
                ? Loc.F("{0}에 군량 부족 예상", run.Clock(shortfall))
                : Loc.F("도착 시 군량 {0:0.#}일분", (army.Food - refuge.March.RationsNeeded).ToDouble());
            string hint = JoinHint(
                Loc.F("도착 {0}, 피로 {1}, 성벽 {2}", run.Clock(refuge.March.ArrivalTick), refuge.March.ArrivalFatigue.FloorToInt(), refuge.Walls),
                Loc.F("{0}, 창고 군량 {1:0.#}일분", supply, refuge.Stores.ToDouble()));
            choices.Add(new DoorChoice(label, null, () =>
            {
                if (run.OrderWithdrawal(review, refuge.Region))
                    card.Close();
                else
                    card.Notice(Loc.T("부대의 퇴각 상황이 달라졌습니다."));
            }, Hint: hint, KeepOpen: true));
        }

        if (more)
            choices.Add(new DoorChoice(Loc.T("더 먼 후방 고을"), null,
                () => card.Open(() => WithdrawalChoices(run, card, review, inland: true)), KeepOpen: true));
        if (inland)
            back = new DoorChoice(Loc.T("가까운 퇴각로로"), null, () => card.Open(() => WithdrawalChoices(run, card, review)), KeepOpen: true);

        string body = choices.Count == 0 ? Loc.T("지금 확인할 수 있는 퇴각로가 없습니다.")
            : Loc.F("추격 보호는 {0}에 끝납니다. 그 뒤에도 이동 중이면 다시 공격받을 수 있습니다.",
                run.Clock(World.Tick + army.GraceTicks));
        choices.Add(back);
        return (title, body, choices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) SpoilsRationChoices(CampaignRun run, DoorCard card)
    {
        string title = Loc.T("전리품으로 군량 사기");
        var back = new DoorChoice(Loc.T("군량과 휴식으로"), null, () => card.Open(SupplyLineChoices), KeepOpen: true);
        if (World.ArmyById(_supplyLineArmy) is not { } army || run.QuoteSpoilsRations(army) is not { } full)
            return (title, Loc.T("전리품으로 군량을 살 조건이 달라졌습니다."), new[] { back });

        string body = Loc.F("지금 군량 {0:0.##}일분, 전리품 은 {1}푼", army.Food.ToDouble(), full.SpoilsBefore);
        var choices = new List<DoorChoice>(3);
        if (run.QuoteSpoilsRations(army, 1) is { } shortOrder && shortOrder != full)
            Add(shortOrder, 1);
        Add(full, 2);
        choices.Add(back);
        return (title, body, choices);

        void Add(SpoilsRationOffer order, int targetDays)
        {
            double total = (army.Food + order.Rations).ToDouble();
            string label = Math.Round(total, 2) == 1
                ? Loc.F("군량 하루분까지 (은 {0}푼)", order.Silver)
                : Loc.F("군량 {0:0.##}일분까지 (은 {1}푼)", total, order.Silver);
            string hint = Loc.F("{0}에서 군량 {1:0.##}일분 구입, 전리품 은 {2}푼 남음",
                run.RegionName(order.Market), order.Rations.ToDouble(), order.SpoilsBefore - order.Silver);
            choices.Add(new DoorChoice(label, null, () =>
            {
                string notice = run.OrderSpoilsRations(order, targetDays);
                card.Open(SupplyLineChoices);
                card.Notice(notice);
            }, Hint: hint, KeepOpen: true));
        }
    }

    private (string, string, IReadOnlyList<DoorChoice>) BattlePursuitChoices(CampaignRun run, DoorCard card, SavedBattleReview review)
    {
        string title = Loc.T("퇴각로 대응");
        var back = new DoorChoice(Loc.T("전투 뒤 명령으로"), null, () => card.Open(SupplyLineChoices), KeepOpen: true);
        if (_run != run || run.QuoteBattlePursuit(review) is not { } pursuit)
            return (title, Loc.T("지금은 이 부대를 추격할 수 없습니다."), new[] { back });

        string rally = run.RegionName(pursuit.Rally);
        string chaseRegion = run.RegionName(pursuit.ChaseRegion);
        string body = pursuit.ChaseRegion == pursuit.Rally
            ? Loc.F("적의 첫 퇴각지는 {0}입니다.", rally)
            : Loc.F("적의 퇴각로가 {0} 너머 {1} 쪽으로 이어집니다.", rally, chaseRegion);
        if (pursuit.EarliestClash is int earliest)
            body += "\n" + Loc.F("{0}에 적이 머물면 {1}부터 다시 맞붙을 수 있습니다.",
                chaseRegion, run.Clock(earliest));

        var choices = new List<DoorChoice>();
        if (pursuit.Chase is { } chase && run.World.ArmyById(review.Army)?.Pursuing != review.PursuitArmy)
        {
            choices.Add(new DoorChoice(Loc.T("적을 계속 추격"), null, () => Order(run.PursueBattleRetreat(review)),
                Hint: Loc.F("{0}까지 {1}", chaseRegion, MarchHint(chase)), KeepOpen: true));
        }
        if (pursuit.AdvanceToRally is { } advance)
        {
            choices.Add(new DoorChoice(Loc.F("{0}까지만 진군", rally), null, () => Order(run.AdvanceToBattleRally(review)),
                Hint: MarchHint(advance), KeepOpen: true));
        }

        int shortHours = CampaignRun.ShortPursuitRestHours;
        ArmyPursuitRestForecast? shortRest = run.QuoteBattlePursuitRest(review, shortHours);
        if (shortRest is { } brief)
            AddRest(brief, shortHours, Loc.F("{0}까지 쉬고 다시 판단", run.Clock(brief.Rest.UntilTick)));

        if (run.QuoteBattleRecovery(review) is { } recovery && recovery.Camp != shortRest?.Rest
            && run.QuoteBattlePursuitRest(review, recovery.Hours) is { } woundRest)
        {
            string label = recovery.ReachesBaseline
                ? Loc.F("부상 여파를 덜고 {0}에 다시 판단", run.Clock(woundRest.Rest.UntilTick))
                : Loc.F("부상병과 더 쉬고 {0}에 다시 판단", run.Clock(woundRest.Rest.UntilTick));
            AddRest(woundRest, recovery.Hours, label);
        }

        choices.Add(back);
        return (title, body, choices);

        void AddRest(ArmyPursuitRestForecast rest, int hours, string label)
        {
            string hint = rest.AfterRest?.Chase is { } after
                ? Loc.F("휴식 후 출발하면 {0} 도착 예상 {1}, 피로 {2}", run.RegionName(rest.AfterRest.Value.ChaseRegion),
                    run.Clock(after.ArrivalTick), after.ArrivalFatigue.FloorToInt())
                : Loc.T("휴식을 마치면 지금 경로로는 추격하기 어렵습니다.");
            if (rest.AfterRest is { EarliestClash: int restedClash } rested && rested.ChaseRegion == pursuit.ChaseRegion
                && pursuit.EarliestClash is int immediateClash)
            {
                hint += "\n" + (restedClash == immediateClash
                    ? Loc.F("적이 머물면 교전 가능 시각은 {0} 그대로입니다.", run.Clock(restedClash))
                    : Loc.F("적이 머물면 교전 가능 시각이 {0}에서 {1}로 바뀝니다.",
                        run.Clock(immediateClash), run.Clock(restedClash)));
            }
            if (rest.Rest.FirstShortfallTick is not null || rest.AfterRest?.Chase?.FirstShortfallTick is not null)
                hint += "\n" + Loc.T("새 보급이 없으면 군량이 떨어질 수 있습니다.");

            choices.Add(new DoorChoice(label, null, () =>
            {
                if (run.RestBeforePursuit(review, hours, rest))
                    card.Open(SupplyLineChoices);
                else
                    card.Notice(Loc.T("퇴각로 상황이 달라졌습니다."));
            }, Hint: hint, KeepOpen: true));
        }

        string MarchHint(ArmyMarchForecast march)
        {
            string arrival = Loc.F("도착 예상 {0}, 피로 {1}", run.Clock(march.ArrivalTick), march.ArrivalFatigue.FloorToInt());
            return march.FirstShortfallTick.HasValue
                ? $"{arrival}\n{Loc.T("가는 길에 군량이 떨어질 수 있습니다.")}"
                : arrival;
        }

        void Order(bool accepted)
        {
            if (accepted)
                card.Close();
            else
                card.Notice(Loc.T("퇴각로 상황이 달라졌습니다."));
        }
    }

    private (string, string, IReadOnlyList<DoorChoice>) BattleRecoveryChoices(CampaignRun run, DoorCard card, SavedBattleReview review)
    {
        string title = Loc.T("전투 뒤 휴식 비교");
        var back = new DoorChoice(Loc.T("전투 뒤 명령으로"), null, () => card.Open(SupplyLineChoices), KeepOpen: true);
        if (run.QuoteBattleRecovery(review) is not { } recovery || World.ArmyById(review.Army) is not { } army
            || review.Wounds is not { } wounds)
            return (title, Loc.T("지금은 이곳에서 쉴 수 없습니다."), new[] { back });

        string label = recovery.ReachesBaseline ? Loc.T("부상으로 늘어난 피로 풀기") : Loc.T("전투 뒤 피로 줄이기");
        var choices = new List<DoorChoice> { ArmyRestChoice(run, card, label, recovery.Camp, () =>
        {
            if (!run.RestAfterBattle(review, recovery))
                return false;
            card.Open(SupplyLineChoices);
            return true;
        }) };
        AddArmyRestChoices(run, card, army, choices, excludedUntil: recovery.Camp.UntilTick,
            started: () => card.Open(SupplyLineChoices));
        choices.Add(back);
        return (title, JoinHint(BattleWoundText(review),
            Loc.F("지금 피로 {0}, 재정비 목표 {1}", army.Fatigue.FloorToInt(), wounds.FatigueBefore)), choices);
    }

    private static void AddArmyRestChoices(CampaignRun run, DoorCard card, Army army, List<DoorChoice> choices,
        int? excludedUntil = null, Action? started = null)
    {
        const int shortHours = 2;
        const int longHours = 6;
        if (run.QuoteArmyRest(army, shortHours) is not { } shortRest)
            return;

        Add(Loc.T("짧게 쉬기"), shortHours, shortRest);
        if (run.QuoteArmyRest(army, longHours) is { } longRest && longRest.UntilTick > shortRest.UntilTick)
            Add(Loc.T("더 오래 쉬기"), longHours, longRest);

        void Add(string label, int hours, ArmyCampRest rest)
        {
            if (rest.UntilTick == excludedUntil)
                return;
            choices.Add(ArmyRestChoice(run, card, label, rest, () =>
            {
                if (!run.WaitForArmyRest(army.Id, hours))
                    return false;
                started?.Invoke();
                return true;
            }));
        }
    }

    private static DoorChoice ArmyRestChoice(CampaignRun run, DoorCard card, string label, ArmyCampRest rest, Func<bool> start)
    {
        string action = Loc.F("{0} (예상 피로 {1})", label, rest.FatigueAfter.FloorToInt());
        string hint = Loc.F("{0}에 휴식 끝", run.Clock(rest.UntilTick));
        if (rest.FirstShortfallTick is not null)
            hint += "\n" + Loc.T("새 보급이 없으면 쉬는 동안 군량이 떨어집니다.");

        return new DoorChoice(action, null, () =>
        {
            if (!start())
                card.Notice(Loc.T("지금은 이곳에서 쉴 수 없습니다."));
        }, Hint: hint, KeepOpen: true);
    }

    private bool CanHaltForBattleRecovery(CampaignRun run, Army army) =>
        _supplyLineBattle?.Army == army.Id && army.State == ArmyState.Marching && army.Fatigue.Sign > 0
        && (army.Node >= 0 || run.PendingArmyManeuver(army.Id) is null);

    private void HaltAtSupplyCamp(CampaignRun run, int armyId, int camp)
    {
        if (_run == run && run.AwaitingBattle is null && run.AutoResolvingBattle is null
            && World.ArmyById(armyId) is { } army && run.CanReadArmySupplyLine(army)
            && (army.Node >= 0 || run.PendingArmyManeuver(army.Id) is null)
            && CampaignRun.ArmySupplyCamp(army) == camp
            && (CanHaltForBattleRecovery(run, army) || World.SupplyAtArmyCamp(army, camp) is { RationsAvailable.Sign: > 0 }))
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
