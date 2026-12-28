using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum FieldKitchenChoice : byte { Keep, Tend, Share }

/// <summary>One day's provisions can pay for one meal service. The client never sets the price or the effect.</summary>
public readonly record struct FieldKitchenOffer(int Battle, int Opened, int Commander, int Army, int Region, int Witness,
    int Wounded, int Portions, int Morale, int Fatigue, int Commodity, int FoodDays)
{
    public bool CanTend => Wounded > 0 && (Morale > 0 || Fatigue > 0);
    public bool CanShare => Commodity >= 0;
}

public readonly record struct KitchenAdvice(FieldKitchenChoice Preferred, int Relative, int Coverage, int AfterCoverage);

public sealed record FieldKitchenCommand : SimCommand
{
    public required FieldKitchenOffer Offer { get; init; }
    public required FieldKitchenChoice Choice { get; init; }
}

public sealed partial class CampaignWorld
{
    private const uint FieldKitchenTag = 0x314E544B; // KTN1
    private readonly record struct Kitchen(int Battle, int Opened, int Commander, int Army, int Region, int Witness,
        int Wounded, int Morale, int Fatigue, int Portions);
    private readonly List<Kitchen> _kitchens = new();

    private void OpenKitchen(PendingBattle battle, PledgeOffer pledge, Army army, BattleWoundImpact? wounds)
    {
        if (pledge.Witness < 0 || !IsHero(pledge.Commander) || !army.IsAlive || army.General != pledge.Commander
            || army.Food < Fix64.One || army.AtSea || RegionOf(army) != battle.Region)
            return;

        var kitchen = new Kitchen(battle.Id, Tick, pledge.Commander, army.Id, battle.Region, pledge.Witness,
            wounds?.Wounded ?? 0, wounds?.MoraleLoss ?? 0, wounds?.FatigueGain ?? 0, army.Strength);
        if (QuoteKitchen(kitchen) is not null)
            _kitchens.Add(kitchen);
    }

    /// <summary>Available for one campaign hour while the returning company is still near the battlefield.</summary>
    public FieldKitchenOffer? FieldKitchenFor(int commander)
    {
        foreach (Kitchen kitchen in _kitchens)
        {
            if (kitchen.Commander == commander)
                return QuoteKitchen(kitchen);
        }
        return null;
    }

    private FieldKitchenOffer? QuoteKitchen(Kitchen k)
    {
        if (Tick - k.Opened >= TicksPerHour || !IsHero(k.Commander)
            || ArmyById(k.Army) is not { IsAlive: true, AtSea: false } army || army.State == ArmyState.InBattle
            || army.General != k.Commander || RegionOf(army) != k.Region || army.Food < Fix64.One
            || k.Portions <= 0 || k.Portions != army.Strength || (uint)k.Wounded > (uint)k.Portions
            || CharacterById(k.Commander) is not { IsAlive: true, HeldBy: < 0 } hero || IsJailed(hero)
            || CharacterById(k.Witness) is not { IsAlive: true, HeldBy: < 0 } witness || IsJailed(witness)
            || witness.Post == CharacterPost.Prisoner || LastPledge(k.Commander) is not { } last
            || last.Other != k.Witness || last.Region != k.Region || last.Day != k.Opened / TicksPerDay)
            return null;

        int commodity = -1;
        if (_cityRules is not null && CityAt(k.Region) is { } city)
        {
            // Prefer the staple with the greatest shortfall. Equal deficits keep the content order.
            long best = long.MinValue;
            foreach (int c in _cityRules.KindMembers[(int)CommodityKind.Staple])
            {
                long deficit = city.Desired[c] - city.Stock[c];
                if (city.Desired[c] > 0 && deficit > best)
                {
                    commodity = c;
                    best = deficit;
                }
            }
        }

        var offer = new FieldKitchenOffer(k.Battle, k.Opened, k.Commander, k.Army, k.Region, k.Witness,
            k.Wounded, army.Strength, Math.Min(k.Morale, MaxMorale - army.Morale.FloorToInt()),
            Math.Min(k.Fatigue, army.Fatigue.FloorToInt()), commodity, army.Food.FloorToInt());
        return offer.CanShare || offer.CanTend ? offer : null;
    }

    /// <summary>The witness speaks for their own household, remembering that grain kept in reserve
    /// cannot improve current market coverage beyond full demand. This preview consumes no random draws.</summary>
    public KitchenAdvice KitchenAdvice(FieldKitchenOffer offer)
    {
        if (FieldKitchenFor(offer.Commander) != offer)
            throw new ArgumentException("The kitchen is no longer open.", nameof(offer));

        Character witness = CharacterById(offer.Witness)!;
        int relative = -1;
        MarketFoodStatus food = MarketFoodAt(offer.Region);
        int after = food.Coverage;
        if (offer.CanShare && CityAt(offer.Region) is { } city)
        {
            int staple = offer.Commodity;
            long shortage = Math.Max(0L, city.Desired[staple] - city.Stock[staple]);
            long added = Math.Min(shortage, (long)offer.Portions * SoldierGrain);
            after = (food with { Stock = food.Stock + added }).Coverage;
            // Of the family members still here, help the most distressed. Ties retain the lower id.
            int highest = -1;
            foreach (Character person in _people)
            {
                if (person.Id == offer.Commander || person.Id == witness.Id || !person.IsAlive
                    || person.Region != offer.Region || person.TravelTo >= 0 || person.Army >= 0 || person.Follows >= 0
                    || person.HeldBy >= 0 || person.Post == CharacterPost.Prisoner || IsJailed(person)
                    || IsOfficer(person) || person.Stress <= highest
                    || (person.Id != witness.Spouse && !IsCloseKin(person, witness)))
                    continue;
                relative = person.Id;
                highest = person.Stress;
            }
        }

        FieldKitchenChoice preferred = FieldKitchenChoice.Keep;
        if (offer.CanShare && food.InCrisis)
            preferred = FieldKitchenChoice.Share;
        else if (offer.FoodDays > 2)
        {
            if (relative >= 0 || (offer.CanShare && !food.HasRoomToFeedReturnees
                && (!offer.CanTend || PersonalityOf(witness).Compassion >= 0)))
                preferred = FieldKitchenChoice.Share;
            else if (offer.CanTend)
                preferred = FieldKitchenChoice.Tend;
        }
        return new KitchenAdvice(preferred, relative, food.Coverage, after);
    }

    private void ServeFieldKitchen(FieldKitchenCommand command)
    {
        FieldKitchenOffer o = command.Offer;
        if (HeroOf(command.PlayerId) != o.Commander || FieldKitchenFor(o.Commander) != o)
            return;

        Army army = ArmyById(o.Army)!;
        int recipient = -1;
        switch (command.Choice)
        {
            case FieldKitchenChoice.Keep:
                break;
            case FieldKitchenChoice.Tend when o.CanTend:
                // Severely wounded survivors are already in the roster. Undo at most the burden of this battle.
                army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + Fix64.FromInt(o.Morale));
                army.Fatigue -= Fix64.FromInt(o.Fatigue);
                break;
            case FieldKitchenChoice.Share when o.CanShare:
                KitchenAdvice advice = KitchenAdvice(o);
                if (advice.Relative >= 0 && CharacterById(advice.Relative) is { } relative)
                {
                    // The named portion is part of the same grain delivery, not a second grant.
                    AddStress(relative, -2);
                    SoulOf(relative.Id)?.Remember(new Memory(Day, MemoryKind.KitchenRecipient, o.Commander, o.Region, o.Witness));
                }
                City city = CityAt(o.Region)!;
                bool hadRoom = FoodStatus(city, 0).HasRoomToFeedReturnees;
                city.Stock[o.Commodity] += (long)o.Portions * SoldierGrain;
                _cityDirty = true;
                MarketFoodStatus after = FoodStatus(city, 0);
                if (!hadRoom && after.HasRoomToFeedReturnees)
                    RememberMarketRelief(city, CharacterById(o.Commander)!, after.Coverage);
                WitnessPassMeal(o);
                recipient = advice.Relative;
                break;
            default:
                return;
        }

        _kitchens.RemoveAll(k => k.Commander == o.Commander);
        if (command.Choice != FieldKitchenChoice.Keep)
        {
            army.Food -= Fix64.One;
            bool tend = command.Choice == FieldKitchenChoice.Tend;
            int count = tend ? o.Wounded : o.Portions;
            SoulOf(o.Commander)?.Remember(new Memory(Day, tend ? MemoryKind.FieldKitchenWounded : MemoryKind.FieldKitchenVillage,
                o.Witness, o.Region, count));
            SoulOf(o.Witness)?.Remember(new Memory(Day, tend ? MemoryKind.WitnessedKitchenWounded : MemoryKind.WitnessedKitchenVillage,
                o.Commander, o.Region, count));
        }
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FieldKitchenSettled, o.Region, o.Army, -1, army.Faction,
            o.Commander, o.Witness, People: o.Wounded, Value: (int)command.Choice, Amount: o.Portions));
        if (command.Choice == FieldKitchenChoice.Share)
            InviteKitchenVisit(o, army, recipient);
    }

    private void CloseDepartedKitchens()
    {
        for (int i = _kitchens.Count - 1; i >= 0; i--)
            if (Tick + 1 - _kitchens[i].Opened >= TicksPerHour || QuoteKitchen(_kitchens[i]) is null)
                _kitchens.RemoveAt(i);
    }

    // Like the other optional snapshot tails, an empty kitchen changes neither old saves nor hashes.
    private SimWriter? FieldKitchenBlock()
    {
        if (_kitchens.Count == 0)
            return null;
        var block = new SimWriter();
        foreach (Kitchen k in _kitchens)
        {
            block.WriteInt32(k.Battle);
            block.WriteInt32(k.Opened);
            block.WriteInt32(k.Commander);
            block.WriteInt32(k.Army);
            block.WriteInt32(k.Region);
            block.WriteInt32(k.Witness);
            block.WriteInt32(k.Wounded);
            block.WriteInt32(k.Morale);
            block.WriteInt32(k.Fatigue);
            block.WriteInt32(k.Portions);
        }
        return block;
    }

    private void LoadFieldKitchens(SimReader reader)
    {
        _kitchens.Clear();
        if (!reader.TryReadTag(FieldKitchenTag))
            return;
        var block = new SimReader(reader.ReadBytes());
        const int size = 10 * sizeof(int);
        if (block.Remaining == 0 || block.Remaining % size != 0 || block.Remaining / size > _heroes.Count)
            throw new InvalidDataException("Invalid field kitchen count.");
        while (!block.EndOfData)
        {
            var k = new Kitchen(block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32(),
                block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32());
            var (morale, fatigue) = BattleWoundBurden(k.Wounded, k.Portions);
            if (k.Opened < 0 || k.Opened > Tick || k.Battle < 0 || k.Wounded < 0
                || (uint)k.Morale > (uint)morale || (uint)k.Fatigue > (uint)fatigue || _kitchens.Any(x => x.Commander == k.Commander)
                || QuoteKitchen(k) is null)
                throw new InvalidDataException("Invalid field kitchen.");
            _kitchens.Add(k);
        }
    }
}
