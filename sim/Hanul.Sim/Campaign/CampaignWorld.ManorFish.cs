using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>The fish in one person's satchel and the space in their manor's food store.</summary>
public readonly record struct ManorFishStorage(int Manor, int Carried, int Space)
{
    public int Amount => Math.Min(Carried, Space);
}

public sealed record StoreManorFishCommand : SimCommand
{
    public required ManorFishStorage Offer { get; init; }
}

public sealed partial class CampaignWorld
{
    private static readonly ContentId FishWare = ContentId.Parse("core:ware/fish");
    private static readonly ContentId FishCommodity = ContentId.Parse("core:commodity/fish");

    public ManorFishStorage? ManorFishStorageOf(Character hero, Manor manor)
    {
        if (!hero.IsAlive || !IsHero(hero.Id) || manor.Lord != hero.Id || hero.TravelTo >= 0 || hero.Follows >= 0
            || LocationOf(hero) != manor.Region
            || (hero.Army >= 0 && ArmyById(hero.Army) is not { IsAlive: true, State: ArmyState.Idle })
            || WayfarerOf(hero.Id) is not { } wayfarer)
        {
            return null;
        }

        int ware = WareIndexOf(FishWare);
        int commodity = CommodityIndexOf(FishCommodity);
        if (ware < 0 || commodity < 0 || TownCommodityOf(ware) != commodity
            || _wareDefs[ware].Kind != WareKind.Food || _wareDefs[ware].Store != WareStore.Food)
        {
            return null;
        }

        int room = Math.Max(0, StoreCapOf(manor, WareStore.Food) - StoredIn(manor, WareStore.Food));
        return new ManorFishStorage(manor.Id, wayfarer.Satchel[commodity], room);
    }

    private void StoreManorFish(StoreManorFishCommand command)
    {
        ManorFishStorage offer = command.Offer;
        if (offer.Amount <= 0 || CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || ManorById(offer.Manor) is not { } manor || ManorFishStorageOf(hero, manor) != offer)
        {
            return;
        }

        WayfarerOf(hero.Id)!.Satchel[CommodityIndexOf(FishCommodity)] -= offer.Amount;
        manor.Stores[WareIndexOf(FishWare)] += offer.Amount;
    }
}
