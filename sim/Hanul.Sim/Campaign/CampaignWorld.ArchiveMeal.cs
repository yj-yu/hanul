using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public readonly record struct ArchiveMealOffer(int Hero, int Army, int Region, int Patron, int Child,
    int Strength, int Rice, int Silver, int Day, int DueDay, long Grain);
public readonly record struct ArchiveReceipt(int Patron, int Day, int DueDay, int Strength, bool Kitchen);

public sealed record ArchiveMealCommand : SimCommand
{
    public required ArchiveMealOffer Offer { get; init; }
    public required bool Kitchen { get; init; }
}

public sealed partial class CampaignWorld
{
    private const uint ArchiveMealsTag = 0x314d5241; // ARM1
    private readonly SortedDictionary<int, ArchiveReceipt> _archiveMeals = new();

    public ArchiveReceipt? ArchiveReceiptFor(int hero) =>
        _archiveMeals.TryGetValue(hero, out var receipt) ? receipt : null;

    // SagaDaily checks the departing day AFTER feeding the soldiers. The first
    // possible reading is at the end of EarliestDay, not at its opening bell.
    public int ArchiveBellDay(int hero)
    {
        if (SealCarriedBy(hero) is not { Served: true } seal) return -1;
        foreach (var visit in PromisedSagaVisits(hero))
            if (visit.SourceEntry == seal.Offer.Entry && visit.Region == seal.Offer.Archive)
                return Math.Max(Day, visit.EarliestDay) + 1;
        return -1;
    }

    public ArchiveMealOffer? ArchiveMealFor(int hero)
    {
        if (_archiveMeals.ContainsKey(hero) || SealCarriedBy(hero) is not { Served: true } seal) return null;
        var o = seal.Offer;
        int r = o.Archive;
        if (!CanCarrySeal(hero, r, out var army) || army == null || army.Id != o.Army
            || army.Food > Fix64.FromInt(MaxFoodDays - 1) || SupplyAtArmyCamp(army, r) != null
            || CampProvisionsOf(hero) is { Status: CampProvisionStatus.Preparing }
            || CharacterById(o.Child) is not { IsAlive: true, House: >= 0 } child
            || CharacterById(o.To) is not { IsAlive: true } parent || parent.House != child.House
            || parent.Faction != _regions[r].Owner || CityAt(r) is not { Peril: < 2 } city
            || MarketFoodAt(r).InCrisis) return null;
        int due = ArchiveBellDay(hero);
        if (due < 0 || army.Food >= MarchRationsNeeded(due * TicksPerDay - Tick)) return null;
        int rice = CommodityIndexOf(ContentId.Parse("core:commodity/rice"));
        long grain = (long)army.Strength * SoldierGrain;
        if (!CampStaple(rice) || CampGrainSurplus(city, rice) < grain) return null;
        int price = Math.Max(1, CampGrainCost(city, rice, grain));
        if (city.Coffer > long.MaxValue - 100L * price) return null;

        // A local relative decides whether to pay. Offices, opinion, the money
        // in their own purse and even the household may have changed on the road.
        var bearer = CharacterById(hero)!;
        Character? best = null;
        int highest = int.MinValue;
        foreach (var person in _people)
        {
            if (person.House != child.House || person.Faction != parent.Faction
                || person.Post != CharacterPost.Courtier || person.Army >= 0 || IsHero(person.Id)
                || person.Id == o.To || person.Id == o.From || person.Id == o.Child || person.Silver < price
                || !person.IsAdultAt(Day, DaysPerYear) || !AtSealDesk(person, r)) continue;
            int goodwill = OpinionOf(person, bearer), trust = OpinionOf(person, parent);
            int compassion = PersonalityOf(person).Compassion;
            if (goodwill < 0 || trust < 10 || compassion < 30) continue;
            int score = compassion + trust + goodwill;
            if (score > highest || (score == highest && best != null && person.Id < best.Id))
                (best, highest) = (person, score);
        }
        return best == null ? null : new(hero, army.Id, r, best.Id, child.Id, army.Strength, rice, price, Day, due, grain);
    }

    private bool ShareArchiveMeal(ArchiveMealCommand command)
    {
        var q = command.Offer;
        if (HeroOf(command.PlayerId) != q.Hero || ArchiveMealFor(q.Hero) != q) return false;
        var patron = CharacterById(q.Patron)!;
        var city = CityAt(q.Region)!;
        patron.Silver -= q.Silver;
        city.Coffer += 100L * q.Silver;
        city.Stock[q.Rice] -= q.Grain;
        _cityDirty = true;
        if (!command.Kitchen) ArmyById(q.Army)!.Food += Fix64.One;
        _archiveMeals.Add(q.Hero, new(q.Patron, q.Day, q.DueDay, q.Strength, command.Kitchen));
        patron.ChangeRelation(q.Hero, 3);
        SoulOf(q.Patron)?.Remember(new Memory(Day, MemoryKind.MetHero, q.Hero, q.Region, 3));
        SoulOf(q.Hero)?.Remember(new Memory(Day, MemoryKind.Met, q.Patron, q.Region, 3));
        return true;
    }

    private SimWriter? ArchiveMealBlock()
    {
        if (_archiveMeals.Count == 0) return null;
        var block = new SimWriter();
        foreach (var (hero, slip) in _archiveMeals)
        {
            block.WriteInt32(hero);
            block.WriteInt32(slip.Patron);
            block.WriteInt32(slip.Day);
            block.WriteInt32(slip.DueDay);
            block.WriteInt32(slip.Strength);
            block.WriteBool(slip.Kitchen);
        }
        return block;
    }

    private void LoadArchiveMeals(SimReader reader)
    {
        _archiveMeals.Clear();
        if (!reader.TryReadTag(ArchiveMealsTag)) return;
        var bytes = reader.ReadBytes();
        if (bytes.Length == 0 || bytes.Length % 21 != 0 || bytes.Length / 21 > _heirSeals.Count)
            throw new InvalidDataException("Invalid archive meal count.");
        var block = new SimReader(bytes);
        int previous = -1;
        while (!block.EndOfData)
        {
            int hero = block.ReadInt32(), patron = block.ReadInt32(), day = block.ReadInt32(),
                due = block.ReadInt32(), strength = block.ReadInt32();
            byte kitchen = block.ReadByte();
            if (hero <= previous || SealCarriedBy(hero) is not { Served: true } seal || hero == patron ||
                CharacterById(patron) == null || patron == seal.Offer.Child || patron == seal.Offer.From || patron == seal.Offer.To ||
                day < seal.Offer.Day || day > Day || due <= day || due > int.MaxValue / TicksPerDay ||
                strength <= 0 || kitchen > 1)
                throw new InvalidDataException("Invalid archive meal.");
            _archiveMeals.Add(hero, new(patron, day, due, strength, kitchen == 1));
            previous = hero;
        }
    }
}
