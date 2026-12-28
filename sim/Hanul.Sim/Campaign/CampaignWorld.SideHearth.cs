using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public readonly record struct SideHearthOffer(int Hero, int Army, int Region, int Entry, int Host, int Child,
    int Parent, int From, int Strength, int Rice, int Silver, int Day, long Grain, bool WillRide);

public enum EmberStage { Packed, Lit, Riding, Together, Missed }

public readonly record struct HearthEmber(int Hero, int Army, int Region, int Child, int Parent, int From,
    int Strength, int Start, int Due, EmberStage Stage)
{
    public bool Shared => Stage != EmberStage.Packed;
}

public sealed record CookSideHearthCommand : SimCommand
{
    public required SideHearthOffer Offer { get; init; }
    public required bool Shared { get; init; }
}

public sealed partial class CampaignWorld
{
    private readonly SortedDictionary<int, HearthEmber> _embers = new();

    public HearthEmber? EmberFor(int hero) => _embers.TryGetValue(hero, out var e) ? e : null;

    // The cord on a sealed account opens a private door. The household will cook
    // two lots of spare market rice once. The commander, not the children, pays.
    public SideHearthOffer? SideHearthFor(int hero)
    {
        if (_embers.ContainsKey(hero) || ArchiveReceiptFor(hero) == null ||
            SealCarriedBy(hero) is not { Served: true } seal || KeeperHearing(hero) is not (>= 0 and var entry)
            || SagaChosen(entry) != 2) return null;
        int r = seal.Offer.Archive;
        if (_sagaLog[entry].Region != r || !CanCarrySeal(hero, r, out var army) || army == null ||
            army.Id != seal.Offer.Army || army.Food >= Fix64.One || SupplyAtArmyCamp(army, r) != null ||
            CampProvisionsOf(hero) is { Status: CampProvisionStatus.Preparing } ||
            CharacterById(_sagaLog[entry].Subject) is not { Army: < 0 } host || !AtSealDesk(host, r) ||
            host.Faction != _regions[r].Owner || OpinionOf(host, CharacterById(hero)!) < 0 ||
            CityAt(r) is not { Peril: < 2 } city || MarketFoodAt(r).InCrisis) return null;

        int rice = CommodityIndexOf(ContentId.Parse("core:commodity/rice"));
        long grain = 2L * army.Strength * SoldierGrain;
        if (!CampStaple(rice) || CampGrainSurplus(city, rice) < grain) return null;
        int price = Math.Max(1, CampGrainCost(city, rice, grain));
        if (CharacterById(hero)!.Silver < price || city.Coffer > long.MaxValue - 100L * price) return null;

        // A light can travel one road. Give priority to a household that has
        // lost a parent, then the youngest, with stable ties for siblings.
        SideHearthOffer? result = null;
        (int Loss, int Born, int Child, int Parent) best = default;
        foreach (var child in _people)
        {
            if (child.Post != CharacterPost.Child || AgeOf(child) >= 2 || !ChildAtHearth(child, r) || child.Faction != host.Faction) continue;
            Consider(child.Father, child.Mother);
            Consider(child.Mother, child.Father);

            void Consider(int id, int other)
            {
                if (CharacterById(id) is not { Post: CharacterPost.Courtier, Region: >= 0, IsAlive: true } p ||
                    IsHero(id) || p.Region == r || p.Faction != host.Faction || !Adjacent(p.Region, r) ||
                    CharacterById(other) is { IsAlive: true } carer && ChildAtHearth(carer, r)) return;
                var priority = (CharacterById(other) is { IsAlive: false } ? 1 : 0, child.BirthDay, -child.Id, -id);
                if (result != null && priority.CompareTo(best) <= 0) return;
                best = priority;
                bool ride = FreeAtPost(p, p.Region, host.Faction) && p.Governs < 0 && !IsAsleep(p)
                    && p.Stress < 90 && OpinionOf(p, child) + PersonalityOf(p).Compassion / 4 > 0
                    && !_spouseVisits.Exists(v => !v.Finished && (v.Visitor == id || v.Host == id || v.Cover == id))
                    && CanRideForVisit(p.Region, r, host.Faction, Tick + 1);
                result = new(hero, army.Id, r, entry, host.Id, child.Id, id, p.Region, army.Strength,
                    rice, price, Day, grain, ride);
            }
        }
        return result;
    }

    // Sleeping in the house is fine. Never move a child to complete the scene.
    private bool ChildAtHearth(Character who, int town) => who.IsAlive && who.HeldBy < 0 && who.Army < 0
        && who.Follows < 0 && who.TravelTo < 0 && !IsJailed(who) && LocationOf(who) == town;

    private bool CookSideHearth(CookSideHearthCommand command)
    {
        var q = command.Offer;
        if (HeroOf(command.PlayerId) != q.Hero || SideHearthFor(q.Hero) != q) return false;
        var city = CityAt(q.Region)!;
        CharacterById(q.Hero)!.Silver -= q.Silver;
        city.Coffer += 100L * q.Silver;
        city.Stock[q.Rice] -= q.Grain;
        _cityDirty = true;
        ArmyById(q.Army)!.Food += Fix64.FromInt(command.Shared ? 1 : 2);

        int start = Tick + 1;
        int due = start;
        var stage = command.Shared ? EmberStage.Lit : EmberStage.Packed;
        if (command.Shared)
        {
            var keeper = CharacterById(q.Host)!;
            keeper.ChangeRelation(q.Hero, 3);
            SoulOf(q.Host)?.Remember(new Memory(Day, MemoryKind.MetHero, q.Hero, q.Region, 3));
            SoulOf(q.Hero)?.Remember(new Memory(Day, MemoryKind.Met, q.Host, q.Region, 3));
            if (q.WillRide)
            {
                // Only the news is magical. Travel uses the normal rider clock,
                // road wear, arrival event and interruptions.
                var parent = CharacterById(q.Parent)!;
                due += TravelTicksAt(q.From, q.Region, start);
                parent.ArriveTick = due - 1;
                parent.TravelTo = q.Region;
                stage = EmberStage.Riding;
            }
        }
        _embers.Add(q.Hero, new(q.Hero, q.Army, q.Region, q.Child, q.Parent, q.From, q.Strength, start, due, stage));
        return true;
    }

    private bool IsHearthRider(Character p)
    {
        if (p.TravelTo < 0 || p.Post != CharacterPost.Courtier || IsHero(p.Id) || p.Governs >= 0) return false;
        foreach (var e in _embers.Values)
            if (e.Stage == EmberStage.Riding && e.Parent == p.Id && p.Region == e.From &&
                p.TravelTo == e.Region && p.ArriveTick == e.Due - 1)
                return !IsOfficer(p) && !IsBusy(p) && MissionOf(p.Id) == null && SameVisitRoad(e.From, e.Region, p.Faction);
        return false;
    }

    private void StepHearthRiders(int firstEvent)
    {
        if (_embers.Count == 0) return;
        List<HearthEmber>? changes = null;
        foreach (var e in _embers.Values)
        {
            if (e.Stage != EmberStage.Riding) continue;
            var parent = _people[e.Parent];
            var child = _people[e.Child];
            if (parent.TravelTo == e.Region && parent.ArriveTick == e.Due - 1 && Tick + 1 < e.Due) continue;
            bool arrived = false;
            for (int i = firstEvent; i < _events.Count; ++i)
            {
                var evt = _events[i];
                if (evt.Kind == CampaignEventKind.Arrived && evt.CharacterA == parent.Id &&
                    evt.Value == e.From && evt.Region == e.Region) arrived = true;
            }
            bool together = arrived && Tick + 1 == e.Due && ChildAtHearth(parent, e.Region) && ChildAtHearth(child, e.Region)
                && parent.Faction == _regions[e.Region].Owner && parent.Faction == child.Faction;
            if (together)
            {
                parent.ChangeRelation(child.Id, 4);
                parent.ChangeRelation(e.Hero, 3);
                SoulOf(parent.Id)?.Remember(new Memory(Day, MemoryKind.Met, child.Id, e.Region, 4));
                SoulOf(child.Id)?.Remember(new Memory(Day, MemoryKind.Met, parent.Id, e.Region, 4));
            }
            (changes ??= []).Add(e with { Stage = together ? EmberStage.Together : EmberStage.Missed });
        }
        if (changes != null)
            foreach (var e in changes) _embers[e.Hero] = e;
    }

    private const uint EmberTag = 0x31524245; // EBR1
    private SimWriter? EmberBlock()
    {
        if (_embers.Count == 0) return null;
        var data = new SimWriter();
        foreach (var e in _embers.Values)
        {
            data.WriteInt32(e.Hero);
            data.WriteInt32(e.Child);
            data.WriteInt32(e.Parent);
            data.WriteInt32(e.From);
            data.WriteInt32(e.Strength);
            data.WriteInt32(e.Start);
            data.WriteInt32(e.Due);
            data.WriteInt32((int)e.Stage);
        }
        return data;
    }

    private void LoadEmbers(SimReader reader)
    {
        _embers.Clear();
        if (!reader.TryReadTag(EmberTag)) return;
        var bytes = reader.ReadBytes();
        if (bytes.Length == 0 || bytes.Length % 32 != 0 || bytes.Length / 32 > _archiveMeals.Count)
            throw new InvalidDataException("Invalid side hearth count.");
        var data = new SimReader(bytes);
        int previous = -1;
        var riders = new HashSet<int>();
        while (!data.EndOfData)
        {
            int hero = data.ReadInt32(), child = data.ReadInt32(), parent = data.ReadInt32(), from = data.ReadInt32();
            int strength = data.ReadInt32(), start = data.ReadInt32(), due = data.ReadInt32();
            var stage = (EmberStage)data.ReadInt32();
            if (hero <= previous || ArchiveReceiptFor(hero) == null || SealCarriedBy(hero) is not { Served: true } seal
                || KeeperHearing(hero) is not (>= 0 and var entry) || SagaChosen(entry) != 2 ||
                _sagaLog[entry].Region != seal.Offer.Archive || CharacterById(child) is not { } kid ||
                CharacterById(parent) is not { } visitor || !IsParent(visitor, kid) || hero == parent ||
                (uint)from >= RegionCount || from == seal.Offer.Archive || strength < 1 || start < 1 || start > Tick ||
                (start - 1) / TicksPerDay < _sagaLog[entry].Day || due < start || !Enum.IsDefined(stage) ||
                (stage is EmberStage.Packed or EmberStage.Lit) != (start == due) ||
                stage == EmberStage.Together && due > Tick ||
                stage == EmberStage.Riding && (due <= Tick || !riders.Add(parent) || visitor.Region != from ||
                    visitor.TravelTo != seal.Offer.Archive || visitor.ArriveTick != due - 1 || !Adjacent(from, visitor.TravelTo)))
                throw new InvalidDataException("Invalid side hearth record.");
            _embers.Add(hero, new(hero, seal.Offer.Army, seal.Offer.Archive, child, parent, from, strength, start, due, stage));
            previous = hero;
        }
    }
}
