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

    internal Passer? FrontierReliefWagonFrom(int region)
    {
        Passer? earliest = null;
        foreach (Passer passer in World.Passers)
        {
            if (passer.From == region && World.PasserKindOf(passer).Role == "relief"
                && (earliest is null || passer.Arrive < earliest.Arrive))
            {
                earliest = passer;
            }
        }
        return earliest;
    }

    private CampaignEvent? RecentReliefPosting(Dictionary<int, CampaignEvent> postings, int region) =>
        postings.TryGetValue(region, out CampaignEvent? item) &&
        World.Tick - item.Tick < ReliefPostingDays * CampaignWorld.TicksPerDay ? item : null;

    internal string SendFrontierReliefWagon(FrontierReliefWagonQuote quote)
    {
        if (Hero is not { } hero || World.QuoteFrontierReliefWagon(hero, quote.To) != quote)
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
