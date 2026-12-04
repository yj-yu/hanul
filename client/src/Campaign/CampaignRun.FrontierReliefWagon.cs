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

    internal string SendFrontierReliefWagon(FrontierReliefWagonQuote quote)
    {
        if (Hero is not { } hero || World.QuoteFrontierReliefWagon(hero, quote.To, quote.Units) != quote)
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
                && passer.From == quote.From && passer.To == quote.To && World.PasserKindOf(passer).Role == "relief")
            ? Loc.F("{0}행 구호 수레를 보냈다.", RegionName(quote.To))
            : Loc.T("구호 수레의 출발 조건이 바뀌었다.");
    }
}
