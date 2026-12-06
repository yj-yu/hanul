using Godot;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _reliefWagonCard;
    private int _reliefWagonPage;
    private int _reliefWagonTo = -1;
    private int? _reliefWagonCommodity;

    private void OpenFrontierReliefWagons() => OpenFrontierReliefWagons(-1);

    private void OpenReportedReliefWagon(int destination)
    {
        if (_run?.Hero is { } hero && World.QuoteFrontierReliefWagon(hero, destination) is not null)
            OpenFrontierReliefWagons(destination);
    }

    private void OpenFrontierReliefWagons(int destination)
    {
        if (_run?.Hero is null || _run.AwaitingBattle is not null || _hudLayer is null)
        {
            return;
        }

        if (_reliefWagonCard is null)
        {
            _reliefWagonCard = new DoorCard
            {
                Name = "FrontierReliefWagonCard",
                Position = new Vector2((ViewWidth - 320f) / 2, 50),
                ZIndex = 9,
                SelectedHintHeight = 48f,
            };
            _hudLayer.AddChild(_reliefWagonCard);
        }

        _reliefWagonPage = 0;
        _reliefWagonTo = destination;
        _reliefWagonCommodity = null;
        _explorePanel?.DismissArrival();
        _run.Time.Hold(ClockHold.Encounter);
        _reliefWagonCard.Open(FrontierReliefWagonChoices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) FrontierReliefWagonChoices()
    {
        CampaignRun run = _run!;
        var world = run.World;
        var choices = new List<DoorChoice>();
        string title = Loc.T("구호 수레 보내기");
        string body = Loc.T("이 장터에서는 지금 보낼 수 있는 구호 수레가 없다.");
        if (run.Hero is { } hero && world.LocationOf(hero) is >= 0 and var source)
        {
            if (_reliefWagonTo >= 0)
            {
                IReadOnlyList<FrontierReliefWagonQuote> cargo = world.FrontierReliefCargoOptions(hero, _reliefWagonTo);
                if (cargo.Count == 1)
                    return FrontierReliefAmounts(run, hero, cargo[0], title, multiple: false);
                if (cargo.Count > 1)
                {
                    if (_reliefWagonCommodity.HasValue
                        && cargo.FirstOrDefault(quote => quote.Commodity == _reliefWagonCommodity.Value) is { Units: > 0 } selected)
                        return FrontierReliefAmounts(run, hero, selected, title, multiple: true);
                    return FrontierReliefCargoChoices(run, cargo, title);
                }
            }

            _reliefWagonCommodity = null;
            _reliefWagonTo = -1;
            string? status = FrontierReliefStatus(run, source);
            var actions = new List<DoorChoice>();
            foreach (Passer wagon in world.Passers.Where(passer => passer.From == source && passer.Escort < 0)
                         .OrderByDescending(passer => passer.Start).ThenByDescending(passer => passer.Id))
            {
                if (world.QuoteReliefEscortDeparture(hero, wagon.Id) is not { } departure)
                    continue;

                string terms = Loc.F("도착 예상 {0}. 길양식 은 {1}, 길세 은 {2}.",
                    run.Clock(world.Tick + departure.Road.TravelTicks), departure.Road.RationSilver, departure.Road.GateSilver)
                    + "\n" + Loc.T("이동과 야영을 함께 한다. 도적에게 패하면 호위가 끝난다.");
                actions.Add(new DoorChoice(Loc.F("{0}행 수레 호위 출발", run.RegionName(wagon.To)), null,
                    () => DepartWithReliefWagon(run, departure), terms, KeepOpen: true));
            }

            FrontierReliefWagonQuote[] offers = world.LinksOf(source)
                .Select(to => world.QuoteFrontierReliefWagon(hero, to))
                .OfType<FrontierReliefWagonQuote>().ToArray();
            if (offers.Length > 0)
            {
                body = Loc.T("이 장터의 여유 식량을 이웃 고을에 보낸다. 교역이 끊긴 접경에도 구호 수레는 갈 수 있다.");
                foreach (FrontierReliefWagonQuote offer in offers)
                {
                    string food = world.CommodityList[offer.Commodity].Names.Local();
                    int postingDay = CampaignWorld.RoadPostingTick(world.Tick + offer.TravelTicks) / CampaignWorld.TicksPerDay;
                    string terms = Loc.F("{0} {1}짐, 은 {2}, {3} 예정", food, offer.Units, offer.Silver, run.DayText(postingDay));
                    string destination = Loc.F("{0}, 식량 재고 {1}%", run.RegionName(offer.To), world.MarketFoodAt(offer.To).Coverage);
                    actions.Add(new DoorChoice(destination, null,
                        () => _reliefWagonTo = offer.To, terms, KeepOpen: true));
                }
            }
            const int pageSize = DoorCard.MaxChoices - 2;
            int pages = Math.Max(1, (actions.Count + pageSize - 1) / pageSize);
            _reliefWagonPage = Math.Min(_reliefWagonPage, pages - 1);
            choices.AddRange(actions.Skip(_reliefWagonPage * pageSize).Take(pageSize));
            if (pages > 1)
                choices.Add(new DoorChoice(Loc.F("더 보기, {0}/{1}", _reliefWagonPage + 1, pages), null,
                    () => _reliefWagonPage = (_reliefWagonPage + 1) % pages, KeepOpen: true));

            body = status ?? body;
        }

        choices.Add(new DoorChoice(Loc.T("닫기"), null, _reliefWagonCard!.Close));
        return (title, body, choices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) FrontierReliefCargoChoices(
        CampaignRun run, IReadOnlyList<FrontierReliefWagonQuote> cargo, string title)
    {
        CampaignWorld world = run.World;
        var comparison = cargo.Select(offer => (Full: offer, Recovery: world.FrontierReliefRecoveryQuote(offer)))
            .OrderBy(option => option.Recovery?.Silver ?? int.MaxValue)
            .ThenByDescending(option => option.Recovery.HasValue ? world.FrontierReliefSourceSpare(option.Recovery.Value) : option.Full.Units)
            .ThenBy(option => option.Full.Silver);
        var choices = new List<DoorChoice>();
        foreach (var (full, recovery) in comparison)
        {
            string food = world.CommodityList[full.Commodity].Names.Local();
            string label = recovery is { } minimum
                ? Loc.F("{0} {1}짐, 은 {2}", food, minimum.Units, minimum.Silver)
                : Loc.F("{0}, 최대 {1}짐에 은 {2}", food, full.Units, full.Silver);
            string hint = recovery.HasValue
                ? Loc.F("지금 재고라면 위 물량으로 돌아오는 주민을 먹일 수 있다. 최대 {0}짐까지 마련할 수 있다.", full.Units)
                : Loc.F("현재 재고로는 이 물량을 실어도 입고 뒤 {0}%.", world.FrontierReliefCoverage(full));
            hint += "\n" + SourceReserveText(world, recovery ?? full);
            choices.Add(new DoorChoice(label, null, () => _reliefWagonCommodity = full.Commodity, hint, KeepOpen: true));
        }

        choices.Add(new DoorChoice(Loc.T("이전"), null, BackFromReliefCargo, KeepOpen: true));
        choices.Add(new DoorChoice(Loc.T("닫기"), null, _reliefWagonCard!.Close));
        return (title, Loc.F("{0}에 보낼 식량을 고른다. 현재 재고 {1}%",
            run.RegionName(cargo[0].To), world.MarketFoodAt(cargo[0].To).Coverage), choices);
    }

    private void BackFromReliefCargo()
    {
        _reliefWagonCommodity = null;
        _reliefWagonTo = -1;
    }

    private static string SourceReserveText(CampaignWorld world, FrontierReliefWagonQuote offer) =>
        Loc.F("출발지에 남는 여유분 {0}짐", world.FrontierReliefSourceSpare(offer));

    private (string, string, IReadOnlyList<DoorChoice>) FrontierReliefAmounts(
        CampaignRun run, Character hero, FrontierReliefWagonQuote full, string title, bool multiple)
    {
        CampaignWorld world = run.World;
        string food = world.CommodityList[full.Commodity].Names.Local();
        int? recovery = world.FrontierReliefRecoveryLoad(full);
        var choices = new List<DoorChoice>();
        foreach (int units in new[] { 1, full.Units / 2, recovery ?? 0, full.Units }
                     .Where(units => units > 0).Distinct().OrderBy(units => units))
        {
            if (world.QuoteFrontierReliefWagon(hero, full.To, units, full.Commodity) is { } quote)
                choices.Add(Send(quote));
        }

        choices.Add(new DoorChoice(Loc.T("이전"), null, () =>
        {
            if (multiple)
                _reliefWagonCommodity = null;
            else
                BackFromReliefCargo();
        }, KeepOpen: true));
        choices.Add(new DoorChoice(Loc.T("닫기"), null, _reliefWagonCard!.Close));
        string destination = Loc.F("{0}, 식량 재고 {1}%", run.RegionName(full.To), world.MarketFoodAt(full.To).Coverage);
        return (title, destination, choices);

        DoorChoice Send(FrontierReliefWagonQuote quote)
        {
            int posting = CampaignWorld.RoadPostingTick(world.Tick + quote.TravelTicks) / CampaignWorld.TicksPerDay;
            string outcome = Loc.F("은 {0}, {1} 입고 예정. 오늘 재고 기준 {2}%.",
                quote.Silver, run.DayOf(posting * CampaignWorld.TicksPerDay), world.FrontierReliefCoverage(quote));
            if (recovery is int minimum && quote.Units >= minimum)
                outcome += "\n" + Loc.T("지금 재고라면 돌아오는 주민을 먹일 수 있다.");
            outcome += "\n" + SourceReserveText(world, quote);
            string label = quote.Units switch
            {
                1 => Loc.F("{0} 한 짐 보내기", food),
                _ when quote.Units == recovery => Loc.F("{0} {1}짐 보내기, 귀향을 도울 양", food, quote.Units),
                _ => Loc.F("{0} {1}짐 보내기", food, quote.Units),
            };
            return new DoorChoice(label, null, () =>
            {
                BackFromReliefCargo();
                _reliefWagonCard!.Notice(run.SendFrontierReliefWagon(quote));
            }, outcome, KeepOpen: true);
        }
    }

    private void DepartWithReliefWagon(CampaignRun run, ReliefEscortDeparture departure)
    {
        if (_run != run || run.Hero is not { } hero || run.World.QuoteReliefEscortDeparture(hero, departure.Wagon) != departure)
        {
            _reliefWagonCard!.Notice(Loc.T("이 수레에 합류할 수 없게 됐다."));
            return;
        }

        run.RequestTravel(departure.To, reliefEscort: departure, afterSubmit: () =>
        {
            if (!run.Time.Running)
                run.StepOnce(wait: false);

            if (hero.TravelTo != departure.To || run.World.PasserById(departure.Wagon)?.Escort != hero.Id)
            {
                _reliefWagonCard!.Notice(Loc.T("이 수레에 합류할 수 없게 됐다."));
                return;
            }

            _reliefWagonCard!.Close();
            EnterFields();
        });
    }

    private static string? FrontierReliefStatus(CampaignRun run, int source)
    {
        CampaignWorld world = run.World;
        if (run.FrontierReliefWagonFrom(source) is { } wagon)
        {
            int posting = CampaignWorld.RoadPostingTick(wagon) / CampaignWorld.TicksPerDay;
            return Loc.F("{0}행 구호 수레가 이동 중이다. {1} 입고 예정",
                run.RegionName(wagon.To), run.DayOf(posting * CampaignWorld.TicksPerDay));
        }
        if (run.RecentFrontierReliefFrom(source) is not { ReliefCargo: { } relief } posted)
        {
            return null;
        }

        string town = run.RegionName(posted.Region);
        if (posted.Amount <= 0)
        {
            return posted.Amount < 0 ? Loc.F("{0}행 구호 수레가 도적에 털렸다.", town)
                : Loc.F("{0} 입고가 막혀 구호 수레가 돌아왔다.", town);
        }

        string food = world.CommodityList[relief.Commodity].Names.Local();
        string delivery = Loc.F("{0}에 {1} {2}짐을 전했다. 현재 식량 재고 {3}%",
            town, food, posted.Amount, world.MarketFoodAt(posted.Region).Coverage);
        return world.CityAt(posted.Region) is { } market
            ? delivery + System.Environment.NewLine + Loc.F("현지 시세, {0} 1짐에 {1}푼", food, world.PriceOf(market, relief.Commodity))
            : delivery;
    }
}
