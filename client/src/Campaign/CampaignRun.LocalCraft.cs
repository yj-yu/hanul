using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private ActionExecution RunLocalCraftSale(LocalCraftSaleQuote? chosen)
    {
        if (chosen is not { } quote || Hero is not { } seller
            || !World.CanSellLocalCraft(seller, quote.Buyer, quote.Item, quote.Region, quote.Silver, quote.EquippedBySeller))
        {
            return new(Loc.T("장비 거래 조건이 바뀌었다."), Blocked: true);
        }

        _simulation.Submit(new SellLocalCraftCommand
        {
            Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(seller.Id), Sequence = _sequence++,
            Buyer = quote.Buyer, Item = quote.Item, Region = quote.Region, Silver = quote.Silver,
            EquippedBySeller = quote.EquippedBySeller,
        });

        if (Time.Running)
        {
            return new(Loc.T("장비 거래를 요청했다."));
        }

        bool settled = false;
        void Observe(CampaignEvent e)
        {
            settled |= e.Kind == CampaignEventKind.LocalCraftSold && e.CharacterA == seller.Id
                && e.CharacterB == quote.Buyer && e.Value == quote.Item;
        }

        EventSeen += Observe;
        try
        {
            if (!StepOnce(wait: false))
            {
                return new(Loc.T("장비 거래를 요청했다."));
            }
        }
        finally
        {
            EventSeen -= Observe;
        }

        return settled
            ? new(Loc.F("{0}에게 {1} 판매 · 은 {2}", PersonName(quote.Buyer), quote.Gear.Names.Local(), quote.Silver))
            : new(Loc.T("장비 거래 조건이 바뀌었다."), Blocked: true);
    }
}
