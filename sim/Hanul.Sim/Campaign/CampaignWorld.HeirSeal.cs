using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public readonly record struct HeirSealOffer(int Hero, int Army, int Entry, int Home, int From, int Child,
    int To, int Destination, int Archive, int Day);
public readonly record struct HeirSeal(HeirSealOffer Offer, bool Served, int Bags, int Paid);
public readonly record struct HeirRiceOffer(HeirSeal Seal, int Bags, int Silver, int Rice, long Grain, int Strength, int Day);

public sealed record CarryHeirSealCommand : SimCommand
{
    public required HeirSealOffer Offer { get; init; }
}

public sealed record ReceiveHeirRiceCommand : SimCommand
{
    public required HeirRiceOffer Offer { get; init; }
    public bool LetterOnly { get; init; }
}

public sealed partial class CampaignWorld
{
    // One child's print per bearer. The archive and the family letter are separate:
    // accepting a commission never answers the saga, reveals its contents or skips the visit.
    private readonly SortedDictionary<int, HeirSeal> _heirSeals = new();
    private const uint HeirSealTag = 0x314c5348; // HSL1

    public HeirSeal? SealCarriedBy(int hero) => _heirSeals.TryGetValue(hero, out var seal) ? seal : null;

    private bool IsHeirEntry(int entry, int hero, int home) =>
        (uint)entry < SagaLog.Count && SagaLog[entry].Hero == hero && SagaLog[entry].Region == home
        && SagaBeats[SagaLog[entry].Beat].Id.Value == "core:saga/lh1_letter";

    public int HeirLetterAt(int hero, int home)
    {
        if (GrainHearthDays(hero, home) == 0 || _heirSeals.ContainsKey(hero)) return -1;
        for (int i = SagaLog.Count - 1; i >= 0; --i)
            if (IsHeirEntry(i, hero, home) && (SagaWaits(i) || SagaChosen(i) == 0)) return i;
        return -1;
    }

    private bool AtSealDesk(Character person, int region) =>
        person.IsAlive && person.HeldBy < 0 && person.TravelTo < 0 && person.Follows < 0
        && !IsJailed(person) && !IsBusy(person) && !IsAsleep(person) && LocationOf(person) == region;

    private bool CanCarrySeal(int hero, int town, out Army? company)
    {
        company = ArmyLedBy(hero);
        return IsHero(hero) && CharacterById(hero) is { Faction: >= 0 } leader && AtSealDesk(leader, town)
            && company is { IsAlive: true, AtSea: false, Outlaw: false, Militia: false, Strength: > 0,
                State: ArmyState.Idle, Raiding: false, Delegated: false, Pursuing: < 0, Path.Count: 0 }
            && company.Faction == leader.Faction && company.Node == town && !IsDazed(company)
            && _regions[town].Owner >= 0 && _regions[town].CapturingFaction < 0
            && !AtWar(company.Faction, _regions[town].Owner);
    }

    public HeirSealOffer? HeirSealFor(int hero)
    {
        if (CharacterById(hero) is not { } bearer || LocationOf(bearer) is not (>= 0 and var home)
            || HeirLetterAt(hero, home) is not (>= 0 and var entry) || SagaChosen(entry) != 0
            || !CanCarrySeal(hero, home, out var army) || army == null
            || GovernorOf(home) is not { Spouse: >= 0, Army: < 0 } sender || IsHero(sender.Id)
            || sender.Faction != _regions[home].Owner || !AtSealDesk(sender, home)
            || CharacterById(sender.Spouse) is not { IsAlive: true, Governs: >= 0 } receiver
            || receiver.Spouse != sender.Id || IsHero(receiver.Id) || receiver.Faction != sender.Faction
            || OpinionOf(sender, bearer) < 0 || OpinionOf(receiver, sender) < 30
            || PersonalityOf(sender).Compassion < 30 && OpinionOf(sender, bearer) < 10
            || CityAt(home) is not { Peril: < 2 } || MarketFoodAt(home).InCrisis) return null;

        int stop = receiver.Governs;
        if (stop == home || GovernorOf(stop) != receiver || _regions[stop].Owner != sender.Faction
            || _regions[stop].CapturingFaction >= 0 || IsSea(stop) || !IsLinked(home, stop)
            || !CanResumeMarch(army, [stop]) || ForecastMarch(army, [stop], true) is not { FirstShortfallTick: null }
            || CityAt(stop) is not { Peril: < 2 }) return null;

        // A family post is useful only if it is on the bearer’s actual way to the archive.
        var child = _people.FirstOrDefault(c => c.IsAlive && c.Post == CharacterPost.Child
            && IsParent(sender, c) && IsParent(receiver, c) && c.HeldBy < 0 && c.TravelTo < 0 && LocationOf(c) == home);
        if (child == null) return null;
        foreach (var visit in PromisedSagaVisits(hero))
        {
            if (visit.SourceEntry == entry && FindPath(army, home, visit.Region) is { Count: > 1 } path && path[0] == stop)
                return new(hero, army.Id, entry, home, sender.Id, child.Id, receiver.Id, stop, visit.Region, Day);
        }
        return null;
    }

    private bool CarryHeirSeal(CarryHeirSealCommand command)
    {
        var o = command.Offer;
        if (HeroOf(command.PlayerId) != o.Hero || HeirSealFor(o.Hero) != o) return false;
        var army = ArmyById(o.Army)!;
        RecallPassCommand(army.Id);
        _armyWithdrawals.Remove(army.Id);
        SetPath(army, [o.Destination]);
        _heirSeals.Add(o.Hero, new HeirSeal(o, false, 0, 0));
        return true;
    }

    public HeirRiceOffer? HeirRiceFor(int hero)
    {
        if (SealCarriedBy(hero) is not { Served: false } seal) return null;
        var o = seal.Offer;
        int r = o.Destination;
        if (!CanCarrySeal(hero, r, out var army) || army == null || army.Id != o.Army
            || CharacterById(o.To) is not { } host || !AtSealDesk(host, r) || IsHero(host.Id)) return null;

        // A parent can still take the print if the public market cannot spare a single grain.
        HeirRiceOffer note = new(seal, 0, 0, -1, 0, army.Strength, Day);
        if (GovernorOf(r) != host || host.Faction != _regions[r].Owner || host.Spouse != o.From
            || CharacterById(o.From) is not { IsAlive: true } sender || sender.Spouse != host.Id
            || OpinionOf(host, sender) < 30 || Day - o.Day >= MonthDays
            || CityAt(r) is not { Peril: < 2 } city || MarketFoodAt(r).InCrisis
            || CampProvisionsOf(hero) is { Status: CampProvisionStatus.Preparing }) return note;

        int rice = CommodityIndexOf(ContentId.Parse("core:commodity/rice"));
        if (!CampStaple(rice)) return note;
        foreach (var visit in PromisedSagaVisits(hero))
        {
            if (visit.SourceEntry != o.Entry || visit.Region != o.Archive || visit.EarliestDay <= Day) continue;
            // Only bridge the midnights before the promised visit. The agreed unit
            // is a full day of food for this formation, not a fixed number of men.
            var gap = MarchRationsNeeded(visit.EarliestDay * TicksPerDay - Tick) - army.Food;
            if (gap <= Fix64.Zero) return note;
            int bags = Math.Min(3, Math.Min(Fix64.Ceiling(gap).FloorToInt(), MaxFoodDays - Fix64.Ceiling(army.Food).FloorToInt()));
            long spare = CampGrainSurplus(city, rice);
            for (; bags > 0; --bags)
            {
                long grain = (long)army.Strength * SoldierGrain * bags;
                if (grain > spare) continue;
                int price = Math.Max(1, CampGrainCost(city, rice, grain));
                if (price <= CharacterById(hero)!.Silver && city.Coffer <= long.MaxValue - 100L * price)
                    return new(seal, bags, price, rice, grain, army.Strength, Day);
            }
        }
        return note;
    }

    private bool ReceiveHeirRice(ReceiveHeirRiceCommand command)
    {
        var q = command.Offer;
        var o = q.Seal.Offer;
        if (HeroOf(command.PlayerId) != o.Hero || HeirRiceFor(o.Hero) != q
            || (!command.LetterOnly && q.Bags <= 0)) return false;
        var bearer = CharacterById(o.Hero)!;
        var host = CharacterById(o.To)!;
        if (!command.LetterOnly)
        {
            var city = CityAt(o.Destination)!;
            bearer.Silver -= q.Silver;
            city.Coffer += 100L * q.Silver;
            city.Stock[q.Rice] -= q.Grain;
            _cityDirty = true;
            ArmyById(o.Army)!.Food += Fix64.FromInt(q.Bags);
        }
        _heirSeals[o.Hero] = new(o, true, command.LetterOnly ? 0 : q.Bags, command.LetterOnly ? 0 : q.Silver);
        host.ChangeRelation(bearer.Id, 4);
        host.ChangeRelation(o.From, 3);
        SoulOf(host.Id)?.Remember(new Memory(Day, MemoryKind.MetHero, bearer.Id, o.Destination, 4));
        SoulOf(bearer.Id)?.Remember(new Memory(Day, MemoryKind.Met, host.Id, o.Destination, 4));
        return true;
    }

    private SimWriter? HeirSealBlock()
    {
        if (_heirSeals.Count == 0) return null;
        var data = new SimWriter();
        foreach (var seal in _heirSeals.Values)
        {
            var o = seal.Offer;
            data.WriteInt32(o.Hero);
            data.WriteInt32(o.Army);
            data.WriteInt32(o.Entry);
            data.WriteInt32(o.Home);
            data.WriteInt32(o.From);
            data.WriteInt32(o.Child);
            data.WriteInt32(o.To);
            data.WriteInt32(o.Destination);
            data.WriteInt32(o.Archive);
            data.WriteInt32(o.Day);
            data.WriteBool(seal.Served);
            data.WriteInt32(seal.Bags);
            data.WriteInt32(seal.Paid);
        }
        return data;
    }

    private void LoadHeirSeals(SimReader reader)
    {
        _heirSeals.Clear();
        if (!reader.TryReadTag(HeirSealTag)) return;
        var bytes = reader.ReadBytes();
        if (bytes.Length == 0 || bytes.Length % 49 != 0 || bytes.Length / 49 > _people.Count)
            throw new InvalidDataException("Invalid handprint count.");
        var data = new SimReader(bytes);
        int previous = -1;
        while (!data.EndOfData)
        {
            var o = new HeirSealOffer(data.ReadInt32(), data.ReadInt32(), data.ReadInt32(), data.ReadInt32(),
                data.ReadInt32(), data.ReadInt32(), data.ReadInt32(), data.ReadInt32(), data.ReadInt32(), data.ReadInt32());
            byte served = data.ReadByte();
            var seal = new HeirSeal(o, served == 1, data.ReadInt32(), data.ReadInt32());
            // Offices, armies, marriage and life can all change after the journey.
            if (served > 1 || o.Hero <= previous || o.Army < 0 || CharacterById(o.Hero) == null
                || CharacterById(o.Child) is not { } child || child.BirthDay > o.Day
                || CharacterById(o.From) is not { } sender || CharacterById(o.To) is not { } recipient
                || !IsParent(sender, child) || !IsParent(recipient, child) || o.From == o.To
                || (uint)o.Home >= RegionCount || (uint)o.Destination >= RegionCount || (uint)o.Archive >= RegionCount
                || o.Home == o.Destination || o.Destination == o.Archive || o.Day < 0 || o.Day > Day
                || !IsHeirEntry(o.Entry, o.Hero, o.Home) || SagaChosen(o.Entry) != 0 || SagaLog[o.Entry].Day > o.Day
                || seal.Bags is < 0 or > 3 || seal.Paid < 0 || (seal.Bags == 0) != (seal.Paid == 0)
                || !seal.Served && seal.Bags != 0)
                throw new InvalidDataException("Invalid handprint.");
            _heirSeals.Add(o.Hero, seal);
            previous = o.Hero;
        }
    }
}
