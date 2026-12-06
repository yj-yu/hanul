using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private const int ReliefPostingDays = 2;
    private readonly Dictionary<int, CampaignEvent> _frontierReliefFrom = new();
    private readonly Dictionary<int, CampaignEvent> _frontierReliefAt = new();

    private void ObserveFrontierReliefPosting(CampaignEvent item)
    {
        if (item is not { Kind: CampaignEventKind.MarketCargoPosted, ReliefCargo: { } relief })
        {
            return;
        }

        _frontierReliefFrom[relief.Origin] = item;
        if (item.Amount > 0)
        {
            _frontierReliefAt[item.Region] = item;
        }
    }

    internal CampaignEvent? RecentFrontierReliefFrom(int region) => RecentReliefPosting(_frontierReliefFrom, region);
    internal CampaignEvent? RecentFrontierReliefAt(int region) => RecentReliefPosting(_frontierReliefAt, region);

    internal Passer? FrontierReliefWagonFrom(int region) => FindFrontierReliefWagon(region, incoming: false);
    internal Passer? FrontierReliefWagonTo(int region) => FindFrontierReliefWagon(region, incoming: true);

    private Passer? FindFrontierReliefWagon(int region, bool incoming)
    {
        Passer? earliest = null;
        foreach (Passer passer in World.Passers)
        {
            if ((incoming ? passer.To : passer.From) == region && World.PasserKindOf(passer).Role == "relief"
                && (earliest is null || passer.Arrive < earliest.Arrive))
            {
                earliest = passer;
            }
        }
        return earliest;
    }

    private CampaignEvent? RecentReliefPosting(Dictionary<int, CampaignEvent> postings, int region) =>
        postings.TryGetValue(region, out CampaignEvent? item) && RecentReliefPosting(item) ? item : null;

    private bool RecentReliefPosting(CampaignEvent item) =>
        World.Tick - item.Tick < ReliefPostingDays * CampaignWorld.TicksPerDay;

    private SavedFrontierRelief[] SaveFrontierReliefPostings() =>
        _frontierReliefFrom.Values.Concat(_frontierReliefAt.Values)
            .Where(RecentReliefPosting).Distinct()
            .OrderBy(item => item.Tick).ThenBy(item => item.Value)
            .Select(item =>
            {
                FrontierReliefCargo relief = item.ReliefCargo!.Value;
                return new SavedFrontierRelief(item.Tick, item.Value, relief.Origin, item.Region,
                    World.CommodityList[relief.Commodity].Id, item.Amount);
            }).ToArray();

    private void RestoreFrontierReliefPostings(IReadOnlyList<SavedFrontierRelief>? saved)
    {
        if (saved is null)
        {
            return;
        }

        foreach (SavedFrontierRelief posting in saved.OrderBy(item => item.Tick).ThenBy(item => item.Wagon))
        {
            if (World.CommodityIndexOf(posting.Commodity) is int commodity and >= 0)
            {
                var item = new CampaignEvent(posting.Tick, CampaignEventKind.MarketCargoPosted, posting.To, -1, -1, -1,
                    Value: posting.Wagon, Amount: posting.Units, ReliefCargo: new FrontierReliefCargo(posting.From, commodity));
                if (RecentReliefPosting(item))
                {
                    ObserveFrontierReliefPosting(item);
                }
            }
        }
    }

    private string FrontierReliefChronicle(CampaignEvent item, FrontierReliefCargo cargo)
    {
        string town = RegionName(item.Region);
        string food = World.CommodityList[cargo.Commodity].Names.Local();
        if (item.Kind == CampaignEventKind.FrontierReliefDispatched)
        {
            return Loc.F("{0}에 {1} {2}짐을 보냈다. 오늘 재고로는 도착 뒤 {3}%.", town, food, item.Amount, item.People);
        }
        if (item.Amount < 0)
        {
            return Loc.F("{0}행 구호 수레가 도적에게 털려 {1} {2}짐을 잃었다.", town, food, -item.Amount);
        }
        if (item.Amount == 0)
        {
            return Loc.F("{0} 성문이 막혀 구호 식량을 출발지로 돌려보냈다.", town);
        }

        string line = Loc.F("{0}에 {1} {2}짐이 닿았다.", town, food, item.Amount);
        if (item.ReliefImpact is { } impact)
        {
            line += " " + (impact.Before == impact.After
                ? Loc.F("입고 때 식량 재고는 {0}%였다.", impact.After)
                : Loc.F("입고 때 식량 재고가 {0}%에서 {1}%로 올랐다.", impact.Before, impact.After));
            if (impact.Restored)
            {
                line += " " + Loc.T("돌아오는 주민을 먹일 만큼 식량이 모였다.");
                if (impact.SponsorGratitude > 0)
                    line += " " + Loc.F("마을 은혜 +{0}", impact.SponsorGratitude);
            }
        }
        return line;
    }

    internal string SendFrontierReliefWagon(FrontierReliefWagonQuote quote)
    {
        if (Hero is not { } hero || World.QuoteFrontierReliefWagon(hero, quote.To, quote.Units, quote.Commodity) != quote)
        {
            return Loc.T("구호 수레의 출발 조건이 바뀌었다.");
        }

        int submittedAt = World.Tick;
        _simulation.Submit(new SendFrontierReliefWagonCommand
        {
            Tick = submittedAt, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = quote,
        });
        if (Time.Running || !StepOnce())
        {
            return Loc.T("구호 수레 출발을 요청했다.");
        }

        return World.Passers.Any(passer => passer.Start == submittedAt && passer.Way == quote.Way
                && passer.From == quote.From && passer.To == quote.To && passer.Goods == quote.Commodity && passer.Units == quote.Units
                && World.PasserKindOf(passer).Role == "relief")
            ? Loc.F("{0}행 구호 수레를 보냈다.", RegionName(quote.To))
            : Loc.T("구호 수레의 출발 조건이 바뀌었다.");
    }
}
