using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

public readonly record struct GuestGrainOffer(int Commander, int Army, int Region, int Governor,
    int Owner, int Strength, int Stores, int Price, int BasicBags, int Kindness, int SponsorCost, int Day)
{
    public bool CanSponsor => Kindness >= 0;
    public int Bags(bool sponsor) => BasicBags + (sponsor ? 1 : 0);
    public int Cost(bool sponsor) => Price * Bags(sponsor) + (sponsor ? SponsorCost : 0);
}

public sealed record GuestGrainCommand : SimCommand
{
    public required GuestGrainOffer Offer { get; init; }
    public required bool Sponsor { get; init; }
}

public sealed partial class CampaignWorld
{
    // A foreign garrison may sell the next ration to a stranded guest. Never draw
    // from civilian stock, or offer grain that the regular supply route can cover.
    public GuestGrainOffer? GuestGrainFor(int commander)
    {
        if (!IsHero(commander) || CharacterById(commander) is not { IsAlive: true, HeldBy: < 0, TravelTo: < 0 } hero
            || IsJailed(hero) || IsBusy(hero) || IsAsleep(hero) || hero.Post is CharacterPost.Prisoner or CharacterPost.Child
            || ArmyLedBy(commander) is not { IsAlive: true, State: ArmyState.Idle, Faction: >= 0,
                Outlaw: false, AtSea: false, Node: >= 0, Pursuing: < 0, Strength: > 0 } army
            || army.Faction != hero.Faction
            || CampProvisionsOf(commander) is { Status: CampProvisionStatus.Preparing })
        {
            return null;
        }

        // A winter night consumes 1½ sacks. Buy the whole shortfall at once,
        // accounting for any grain already carried, so a second sale cannot follow.
        Fix64 shortfall = MarchRationsNeeded(TicksPerDay - Tick % TicksPerDay) - army.Food;
        if (shortfall <= Fix64.Zero || shortfall > Fix64.FromInt(2)) return null;
        int basicBags = Fix64.Ceiling(shortfall).FloorToInt();
        int r = army.Node;
        RegionState town = _regions[r];
        if (town.Owner < 0 || town.Owner == army.Faction || AtWar(army.Faction, town.Owner)
            || IsSea(r) || town.CapturingFaction >= 0 || LocationOf(hero) != r
            || CityAt(r) is not { Peril: < 2 } city || MarketFoodAt(r).InCrisis || SupplyAtArmyCamp(army, r) is not null
            || GovernorOf(r) is not { IsAlive: true, HeldBy: < 0, TravelTo: < 0, Army: < 0 } governor
            || governor.Faction != town.Owner || IsHero(governor.Id) || LocationOf(governor) != r
            || IsJailed(governor) || IsBusy(governor) || IsAsleep(governor))
        {
            return null;
        }

        int spare = town.Food - Math.Clamp(FoodCap(r) / 5, 1, MaxFoodDays);
        int rice = CommodityIndexOf(ContentId.Parse("core:commodity/rice"));
        if (spare < basicBags || !CampStaple(rice)) return null;
        int price = Math.Max(1, CampGrainCost(city, rice, (long)army.Strength * SoldierGrain));
        bool CanSell(int bags, int gift) => spare >= bags && hero.Silver >= (long)bags * price + gift
            && city.Coffer <= long.MaxValue - 100L * bags * price;
        if (!CanSell(basicBags, 0)) return null;

        int kindness = -1;
        int cost = 0;
        if (PersonalityOf(governor).Compassion >= 30 || OpinionOf(governor, hero) >= 10 || GratitudeOf(commander, r) >= VolunteerGratitude)
        {
            foreach (int i in KindnessesAt(r))
            {
                var deed = KindnessDefs[i];
                if (deed.Id.Value == "core:kindness/feed_orphans" && KindnessObstacle(hero, i) is null
                    && CanSell(basicBags + 1, deed.Cost))
                {
                    kindness = i;
                    cost = deed.Cost;
                    break;
                }
            }
        }
        return new(commander, army.Id, r, governor.Id, town.Owner, army.Strength, town.Food, price, basicBags, kindness, cost, Day);
    }

    private bool TradeGuestGrain(GuestGrainCommand command)
    {
        GuestGrainOffer offer = command.Offer;
        if (HeroOf(command.PlayerId) != offer.Commander || GuestGrainFor(offer.Commander) != offer
            || (command.Sponsor && !offer.CanSponsor)) return false;

        Character hero = CharacterById(offer.Commander)!;
        Character governor = CharacterById(offer.Governor)!;
        int bags = offer.Bags(command.Sponsor);
        if (command.Sponsor)
        {
            DoKindness(hero, offer.Kindness);
            _grainHearths[offer.Region] = (hero.Id, Day);
            governor.ChangeRelation(hero.Id, 4);
            hero.ChangeRelation(governor.Id, 4);
            SoulOf(governor.Id)?.Remember(new Memory(Day, MemoryKind.MetHero, hero.Id, offer.Region, 4));
            SoulOf(hero.Id)?.Remember(new Memory(Day, MemoryKind.Met, governor.Id, offer.Region, 4));
        }
        hero.Silver -= bags * offer.Price;
        CityAt(offer.Region)!.Coffer += 100L * bags * offer.Price;
        _cityDirty = true;
        _regions[offer.Region].Food -= bags;
        ArmyById(offer.Army)!.Food += Fix64.FromInt(bags);
        return true;
    }
}
