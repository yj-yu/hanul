using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>One family collecting a gate donation. After serving, only the people who ate remain on the record.</summary>
public readonly record struct FishSupper(int Hero, int Region, int Cook, int Guest, int Kin, int Tick, int Units, bool Served)
{
    public int ServeTick => Tick + CampaignWorld.TicksPerHour / 2;
    public int ClearTick => ServeTick + 2 * CampaignWorld.TicksPerDay;
    public int EndTick => ClearTick + CampaignWorld.TicksPerDay;
}

public sealed partial class CampaignWorld
{
    private const int LastSupperStart = int.MaxValue - TicksPerHour - 3 * TicksPerDay;
    private readonly SortedList<int, FishSupper> _fishSuppers = new();

    /// <summary>One table per town. An empty basket stays one more day unless the next household takes it.</summary>
    public FishSupper? FishSupperAt(int region) => _fishSuppers.TryGetValue(region, out var meal) ? meal : null;

    private bool AtFishSupper(Character person, int region)
    {
        if (!person.IsAlive || person.Region != region || person.TravelTo >= 0 || person.Follows >= 0
            || person.Army >= 0 || person.HeldBy >= 0 || IsHero(person.Id) || IsOfficer(person)
            || person.Post is not (CharacterPost.Courtier or CharacterPost.Drifter or CharacterPost.Child)
            || IsJailed(person) || IsAsleep(person) || IsBusy(person) || MissionOf(person.Id) != null)
            return false;
        int owner = _regions[region].Owner;
        return owner < 0 || person.Faction < 0 || !AtWar(owner, person.Faction);
    }

    // Only a zero-silver catch is a gift. The rest of the satchel, including surplus fish,
    // remains at market. Reserve one fish per actual place at the table before daily trading.
    private void OfferFishSupper(Character donor, City city, int fish, int offered)
    {
        int region = city.Region;
        if (offered <= 0 || Tick > LastSupperStart || city.Peril >= 2
            || FishSupperAt(region) is { } previous && Tick < previous.ClearTick)
            return;
        int owner = _regions[region].Owner;
        if (owner >= 0 && ServiceOf(donor) is >= 0 and var faction && AtWar(owner, faction))
            return;

        var here = _people.Where(p => AtFishSupper(p, region)).ToArray();
        var cooks = here.Where(HasOwnWill).Select(p => (Person: p,
            Raising: here.Any(c => IsParent(p, c) && !c.IsAdultAt(Day, DaysPerYear))));
        var cook = cooks.Where(c => c.Raising || c.Person.Silver <= 2 * MealPrice)
            .OrderByDescending(c => c.Raising).ThenBy(c => c.Person.Silver)
            .ThenByDescending(c => PersonalityOf(c.Person).Compassion)
            .ThenBy(c => c.Person.Id).Select(c => c.Person).FirstOrDefault();
        if (cook == null) return;

        int[] family = here.Where(p => p.Id != cook.Id && (IsParent(cook, p) || cook.Spouse == p.Id))
            .OrderBy(p => p.Id == cook.Spouse ? 2 : p.IsAdultAt(Day, DaysPerYear) ? 1 : 0)
            .ThenBy(p => p.Id).Take(Math.Min(offered - 1, 2)).Select(p => p.Id).ToArray();
        int units = 1 + family.Length;
        city.Stock[fish] -= units * 1000L;
        _fishSuppers[region] = new(donor.Id, region, cook.Id, family.Length > 0 ? family[0] : -1,
            family.Length > 1 ? family[1] : -1, Tick, units, false);
    }

    private void StepFishSuppers()
    {
        for (int i = _fishSuppers.Count - 1; i >= 0; i--)
        {
            FishSupper meal = _fishSuppers.Values[i];
            if (Tick + 1 >= meal.EndTick)
            {
                _fishSuppers.RemoveAt(i);
                continue;
            }
            if (meal.Served || Tick + 1 < meal.ServeTick) continue;

            int fish = CommodityIndexOf(FishCommodity);
            City city = CityAt(meal.Region)!;
            bool present = city.Peril < 2 && CharacterById(meal.Cook) is { } cook
                && HasOwnWill(cook) && AtFishSupper(cook, meal.Region);
            int guest = present && CharacterById(meal.Guest) is { } first && AtFishSupper(first, meal.Region) ? first.Id : -1;
            int kin = present && CharacterById(meal.Kin) is { } second && AtFishSupper(second, meal.Region) ? second.Id : -1;
            if (guest < 0) (guest, kin) = (kin, -1);
            int served = !present ? 0 : kin >= 0 ? 3 : guest >= 0 ? 2 : 1;
            if (served < meal.Units)
            {
                city.Stock[fish] += (meal.Units - served) * 1000L;
                _cityDirty = true;
            }
            if (!present)
            {
                _fishSuppers.RemoveAt(i);
                continue;
            }

            _fishSuppers[meal.Region] = meal with { Guest = guest, Kin = kin, Units = served, Served = true };
            foreach (int person in new[] { meal.Cook, guest, kin })
            {
                if (person < 0) continue;
                // Reuse the road-food debt. A later meeting can turn a meal into directions, a warning or provisions.
                SoulOf(person)?.Remember(new Memory(meal.ServeTick / TicksPerDay, MemoryKind.ReceivedRoadFood,
                    meal.Hero, meal.Region, fish));
                if (DailyOf(person) is { } life) life.Hunger = Math.Max(0, life.Hunger - MealFill);
            }
        }
    }

    // Optional v37 tail. A missing section is an untouched town, including its original hash.
    private const uint FishSupperTag = 0x31505346; // FSP1
    private SimWriter? FishSupperBlock()
    {
        if (_fishSuppers.Count == 0) return null;
        var writer = new SimWriter();
        foreach (FishSupper meal in _fishSuppers.Values)
        {
            writer.WriteInt32(meal.Hero);
            writer.WriteInt32(meal.Region);
            writer.WriteInt32(meal.Cook);
            writer.WriteInt32(meal.Guest);
            writer.WriteInt32(meal.Kin);
            writer.WriteInt32(meal.Tick);
            writer.WriteInt32(meal.Units);
            writer.WriteBool(meal.Served);
        }
        return writer;
    }

    private void LoadFishSuppers(SimReader reader)
    {
        _fishSuppers.Clear();
        if (!reader.TryReadTag(FishSupperTag)) return;
        const int size = 7 * sizeof(int) + 1;
        byte[] block = reader.ReadBytes();
        if (block.Length == 0 || block.Length % size != 0 || block.Length / size > _regions.Length
            || CommodityIndexOf(FishCommodity) < 0)
            throw new InvalidDataException("Invalid fish supper section.");
        var r = new SimReader(block);
        int previous = -1;
        while (!r.EndOfData)
        {
            int hero = r.ReadInt32(), region = r.ReadInt32(), cook = r.ReadInt32();
            int guest = r.ReadInt32(), kin = r.ReadInt32(), start = r.ReadInt32(), units = r.ReadInt32();
            byte served = r.ReadByte();
            var meal = new FishSupper(hero, region, cook, guest, kin, start, units, served == 1);
            if (region <= previous || CityAt(region) == null || CharacterById(hero) == null
                || CharacterById(cook) == null || hero == cook || units is < 1 or > 3
                || (units >= 2 ? CharacterById(guest) == null || guest == hero || guest == cook : guest != -1)
                || (units == 3 ? CharacterById(kin) == null || kin == hero || kin == cook || kin == guest : kin != -1)
                || start is < 0 or > LastSupperStart || start > Tick || Tick >= meal.EndTick
                || served > 1 || meal.Served != (Tick >= meal.ServeTick))
                throw new InvalidDataException("Invalid fish supper.");
            _fishSuppers.Add(region, meal);
            previous = region;
        }
    }
}
