using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>One ordinary item the named resident would buy and wear now.</summary>
public readonly record struct LocalCraftSaleQuote(int Item, int Buyer, int Region, int Silver, ItemDef Gear, bool EquippedBySeller);

public sealed record SellLocalCraftCommand : SimCommand
{
    public required int Item { get; init; }

    public required int Buyer { get; init; }

    public required int Region { get; init; }

    public required int Silver { get; init; }

    public required bool EquippedBySeller { get; init; }
}

public sealed partial class CampaignWorld
{
    private static readonly ContentId SmithCalling = ContentId.Parse("core:calling/smith");

    private void MarkLocalCraft(Character maker, ActivityDef recipe, int itemId)
    {
        if (!IsHero(maker.Id) || recipe.Requires.Calling != SmithCalling || ItemById(itemId) is not { } item
            || item.Marks.Count != 0 || !IsOrdinaryLocalGear(ItemDefOf(item)))
        {
            return;
        }

        item.Maker = maker.Id;
        AddMark(item, ItemMarkKind.LocalCraft, maker.Id);
    }

    // The first mark survives the history cap. Transfer or dropping resolves its one-time sale eligibility.
    private static void CloseLocalCraftSale(Item item)
    {
        if (item.Marks.Count > 0 && item.Marks[0] is { Kind: ItemMarkKind.LocalCraft } first)
        {
            item.Marks[0] = first with { Kind = ItemMarkKind.Made };
        }
    }

    private static bool IsOrdinaryLocalGear(ItemDef def) =>
        def.Slot is ItemSlot.Weapon or ItemSlot.Armour && def.Tier is >= 1 and <= 2 && !def.Unique && def.Chart is null;

    private int LocalCraftMarket(Character seller, Character buyer)
    {
        if (seller.Id == buyer.Id || !IsHero(seller.Id) || IsHero(buyer.Id) || seller.Army >= 0 || seller.Follows >= 0
            || LifeStateObstacle(seller) is not null || !buyer.IsAlive || !buyer.IsAdultAt(Day, DaysPerYear)
            || buyer.Post == CharacterPost.Prisoner || buyer.HeldBy >= 0 || buyer.TravelTo >= 0 || buyer.Follows >= 0
            || buyer.Army >= 0 || IsOfficer(buyer) || IsJailed(buyer) || buyer.RelationWith(seller.Id) < 0)
        {
            return -1;
        }

        int where = LocationOf(seller);
        return CityAt(where) is not null && buyer.Region == where ? where : -1;
    }

    private LocalCraftSaleQuote? QuoteLocalCraft(Character seller, Character buyer, int where, Item item)
    {
        if (item.Owner != seller.Id || item.Maker != seller.Id || item.Heirloom >= 0 || item.Title >= 0 || item.Legend != 0
            || item.Marks.Count == 0 || item.Marks[0] is not { Kind: ItemMarkKind.LocalCraft, Subject: var maker } || maker != seller.Id)
        {
            return null;
        }

        ItemDef def = ItemDefOf(item);
        return IsOrdinaryLocalGear(def) && StageOf(item) == 0 && def.Value > 0 && buyer.Silver >= def.Value
            && seller.Silver <= int.MaxValue - def.Value && ImprovesGearSlot(def, EquippedIn(buyer, def.Slot))
            ? new LocalCraftSaleQuote(item.Id, buyer.Id, where, def.Value, def, item.Equipped) : null;
    }

    /// <summary>Offer a spare first, then the least expensive valid item, in creation order on a tie.</summary>
    public LocalCraftSaleQuote? OfferLocalCraft(Character seller, Character buyer)
    {
        int where = LocalCraftMarket(seller, buyer);
        if (where < 0)
        {
            return null;
        }

        LocalCraftSaleQuote? best = null;
        foreach (Item item in _items)
        {
            if (QuoteLocalCraft(seller, buyer, where, item) is { } quote
                && (best is not { } old || (old.EquippedBySeller == quote.EquippedBySeller
                    ? quote.Silver < old.Silver : !quote.EquippedBySeller)))
            {
                best = quote;
            }
        }

        return best;
    }

    /// <summary>Whether the exact terms still apply, without choosing another item or resident.</summary>
    public bool CanSellLocalCraft(Character seller, int buyerId, int itemId, int where, int silver, bool worn) =>
        where >= 0 && CharacterById(buyerId) is { } buyer && ItemById(itemId) is { } item
        && LocalCraftMarket(seller, buyer) == where
        && QuoteLocalCraft(seller, buyer, where, item) is { } quote
        && quote.Silver == silver && quote.EquippedBySeller == worn;

    private void SellLocalCraft(SellLocalCraftCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } seller
            || !CanSellLocalCraft(seller, command.Buyer, command.Item, command.Region, command.Silver, command.EquippedBySeller))
        {
            return;
        }

        Character buyer = CharacterById(command.Buyer)!;
        Item item = ItemById(command.Item)!;
        buyer.Silver -= command.Silver;
        seller.Silver += command.Silver;
        GiveTo(item, buyer);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.LocalCraftSold, command.Region, -1, -1,
            seller.Faction, seller.Id, buyer.Id, Value: item.Id, Amount: command.Silver));
    }
}
