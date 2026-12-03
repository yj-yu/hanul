using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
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
            ? Loc.F("{0}(으)로 구호 수레를 보냈다.", RegionName(quote.To))
            : Loc.T("구호 수레의 출발 조건이 바뀌었다.");
    }
}
