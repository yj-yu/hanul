using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public readonly record struct SwallowOffer(int Hero, int Army, int From, int To, int Parent, int Child, int Lost,
    int Carer, int Spouse, int Little, int Governor, int Day);

public enum SwallowStage { Riding, Arrived, Missed }

public readonly record struct SwallowFlight(SwallowOffer Offer, bool Tower, int Start, int Due, SwallowStage Stage)
{
    public int Rider => Tower ? Offer.Parent : Offer.Carer;
    public int AtCot => Tower ? Offer.Carer : Offer.Parent;
    public int Receiver => Tower ? Offer.Governor : Offer.Spouse;
}

public sealed record SendSwallowCommand : SimCommand
{
    public required SwallowOffer Offer { get; init; }
    public required bool Tower { get; init; }
}

public sealed partial class CampaignWorld
{
    private readonly SortedDictionary<int, SwallowFlight> _swallows = new();

    public SwallowFlight? SwallowSentBy(int hero) => _swallows.TryGetValue(hero, out var s) ? s : null;

    // A single ember can answer one of the two households. No fixed cast. Both
    // adults must already trust one another with the cot before either can leave.
    public SwallowOffer? SwallowFor(int hero)
    {
        if (_swallows.ContainsKey(hero) || EmberFor(hero) is not { Stage: EmberStage.Together } e
            || Day != e.Due / TicksPerDay || !CanCarrySeal(hero, e.Region, out var army) || army?.Id != e.Army
            || !CanRideForVisit(e.Region, e.From, _regions[e.Region].Owner, Tick + 1)) return null;
        int faction = _regions[e.Region].Owner;
        bool Ready(Character p, int r) => FreeAtPost(p, r, faction) && !IsAsleep(p) && p.Stress < 85
            && !_spouseVisits.Exists(v => !v.Finished && (v.Visitor == p.Id || v.Host == p.Id || v.Cover == p.Id));
        bool Trusted(Character a, Character b) => a.IsSwornTo(b.Id) && b.IsSwornTo(a.Id)
            && OpinionOf(a, b) >= 40 && OpinionOf(b, a) >= 40;
        var parent = _people[e.Parent];
        var baby = _people[e.Child];
        if (parent.Post != CharacterPost.Courtier || parent.Governs >= 0 || !Ready(parent, e.Region)
            || !ChildAtHearth(baby, e.Region) || baby.Faction != faction || AgeOf(baby) >= 2
            || OpinionOf(parent, baby) <= 0 || OpinionOf(parent, _people[hero]) < 0
            || CharacterById(baby.Father == parent.Id ? baby.Mother : baby.Father) is not { IsAlive: false } lost
            || GovernorOf(e.From) is not { } governor || !Ready(governor, e.From) || !Trusted(governor, parent))
            return null;

        // Sworn and People are ordered by id. The second household must have a
        // young child at home and a willing spouse from the late parent's circle.
        foreach (int id in lost.Sworn)
        {
            var carer = _people[id];
            if (carer.Id == parent.Id || carer.Post != CharacterPost.Courtier || carer.Governs >= 0
                || !carer.IsSwornTo(lost.Id) || !Ready(carer, e.Region) || OpinionOf(carer, baby) <= 0
                || OpinionOf(parent, carer) <= 0 || OpinionOf(carer, parent) <= 0
                || CharacterById(carer.Spouse) is not { } spouse || spouse.Id == governor.Id
                || !Ready(spouse, e.From) || !Trusted(parent, spouse) || !CanWelcome(spouse, carer, e.From, e.Region))
                continue;
            foreach (var little in _people)
            {
                if (little.Post == CharacterPost.Child && little.Faction == faction && AgeOf(little) < 3
                    && IsParent(carer, little) && IsParent(spouse, little) && ChildAtHearth(little, e.From)
                    && OpinionOf(carer, little) > 0)
                    return new(hero, e.Army, e.Region, e.From, e.Parent, e.Child, lost.Id, id, spouse.Id,
                        little.Id, governor.Id, Day);
            }
        }
        return null;
    }

    private bool SendSwallow(SendSwallowCommand cmd)
    {
        var o = cmd.Offer;
        if (HeroOf(cmd.PlayerId) != o.Hero || SwallowFor(o.Hero) != o) return false;
        int start = Tick + 1;
        var s = new SwallowFlight(o, cmd.Tower, start, start + TravelTicksAt(o.From, o.To, start), SwallowStage.Riding);
        _swallows.Add(o.Hero, s);
        // The bird carries the message. Only a person who is actually there can
        // keep the watch, and the other family hasn't met the rider yet.
        if (s.Tower) RememberAtSwallowCot(o.Carer, o.Child, o.From);
        var rider = _people[s.Rider];
        rider.ArriveTick = s.Due - 1;
        rider.TravelTo = o.To;
        return true;
    }

    private void RememberAtSwallowCot(int adult, int child, int where)
    {
        SoulOf(adult)?.Remember(new Memory(Day, MemoryKind.Met, child, where, 4));
        SoulOf(child)?.Remember(new Memory(Day, MemoryKind.Met, adult, where, 4));
        _people[adult].ChangeRelation(child, 4);
    }

    private bool IsSwallowRider(Character p)
    {
        if (p.TravelTo < 0 || p.Governs >= 0 || p.Post != CharacterPost.Courtier || IsHero(p.Id)) return false;
        foreach (var s in _swallows.Values)
            if (s.Stage == SwallowStage.Riding && s.Rider == p.Id && p.Region == s.Offer.From &&
                p.TravelTo == s.Offer.To && p.ArriveTick == s.Due - 1)
                return !IsOfficer(p) && !IsBusy(p) && MissionOf(p.Id) == null && SameVisitRoad(p.Region, p.TravelTo, p.Faction);
        return false;
    }

    private void StepSwallows(int firstEvent)
    {
        List<SwallowFlight>? changed = null;
        foreach (var s in _swallows.Values)
        {
            if (s.Stage != SwallowStage.Riding) continue;
            var o = s.Offer;
            var rider = _people[s.Rider];
            if (rider.TravelTo == o.To && rider.ArriveTick == s.Due - 1 && Tick + 1 < s.Due) continue;
            var host = _people[s.Receiver];
            bool met = false;
            if (s.Due == Tick + 1 && FreeAtPost(rider, o.To, _regions[o.To].Owner)
                && FreeAtPost(host, o.To, rider.Faction) && !IsAsleep(host)
                && (s.Tower ? GovernorOf(o.To)?.Id == host.Id && host.IsSwornTo(s.Rider) && rider.IsSwornTo(host.Id)
                    : host.Spouse == rider.Id && rider.Spouse == host.Id && _people[o.Little].Faction == rider.Faction && ChildAtHearth(_people[o.Little], o.To)))
            {
                for (int i = firstEvent; i < _events.Count; i++)
                {
                    var evt = _events[i];
                    if (evt.Kind != CampaignEventKind.Arrived || evt.CharacterA != rider.Id ||
                        evt.Value != o.From || evt.Region != o.To) continue;
                    met = true;
                    SoulOf(rider.Id)?.Remember(new Memory(Day, MemoryKind.Met, host.Id, o.To, 4));
                    SoulOf(host.Id)?.Remember(new Memory(Day, MemoryKind.Met, rider.Id, o.To, 4));
                    if (!s.Tower) RememberAtSwallowCot(rider.Id, o.Little, o.To);
                    break;
                }
            }
            (changed ??= []).Add(s with { Stage = met ? SwallowStage.Arrived : SwallowStage.Missed });
        }
        if (changed != null)
            foreach (var s in changed) _swallows[s.Offer.Hero] = s;
    }

    private const uint SwallowTag = 0x314C5753; // SWL1
    private SimWriter? SwallowBlock()
    {
        if (_swallows.Count == 0) return null;
        var w = new SimWriter();
        foreach (var s in _swallows.Values)
        {
            var o = s.Offer;
            w.WriteInt32(o.Hero);
            w.WriteInt32(o.Lost);
            w.WriteInt32(o.Carer);
            w.WriteInt32(o.Spouse);
            w.WriteInt32(o.Little);
            w.WriteInt32(o.Governor);
            w.WriteInt32(s.Tower ? 1 : 0);
            w.WriteInt32(s.Start);
            w.WriteInt32(s.Due);
            w.WriteInt32((int)s.Stage);
        }
        return w;
    }

    private void LoadSwallows(SimReader reader)
    {
        _swallows.Clear();
        if (!reader.TryReadTag(SwallowTag)) return;
        var bytes = reader.ReadBytes();
        if (bytes.Length == 0 || bytes.Length % 40 != 0 || bytes.Length / 40 > _embers.Count)
            throw new InvalidDataException("Invalid swallow count.");
        var r = new SimReader(bytes);
        int previous = -1;
        var riders = new HashSet<int>();
        while (!r.EndOfData)
        {
            int hero = r.ReadInt32(), lost = r.ReadInt32(), carer = r.ReadInt32(), spouse = r.ReadInt32();
            int little = r.ReadInt32(), governor = r.ReadInt32(), tower = r.ReadInt32();
            int start = r.ReadInt32(), due = r.ReadInt32();
            var stage = (SwallowStage)r.ReadInt32();
            if (hero <= previous || EmberFor(hero) is not { Stage: EmberStage.Together } e
                || tower is < 0 or > 1 || !Enum.IsDefined(stage) || start <= e.Due || start > Tick || due <= start
                || (start - 1) / TicksPerDay != e.Due / TicksPerDay || stage == SwallowStage.Arrived && due > Tick
                || CharacterById(lost) is not { IsAlive: false } dead || !IsParent(dead, _people[e.Child])
                || CharacterById(carer) is not { } a || CharacterById(spouse) is not { } b
                || CharacterById(governor) == null || CharacterById(little) is not { } kid
                || !IsParent(a, kid) || !IsParent(b, kid)
                || new HashSet<int> { hero, e.Parent, e.Child, lost, carer, spouse, little, governor }.Count != 8)
                throw new InvalidDataException("Invalid swallow family.");
            var o = new SwallowOffer(hero, e.Army, e.Region, e.From, e.Parent, e.Child, lost, carer, spouse, little, governor, (start - 1) / TicksPerDay);
            var s = new SwallowFlight(o, tower == 1, start, due, stage);
            var rider = _people[s.Rider];
            if (stage == SwallowStage.Riding && (due <= Tick || !riders.Add(s.Rider) || rider.Region != o.From
                || rider.TravelTo != o.To || rider.ArriveTick != due - 1 || !Adjacent(o.From, o.To)))
                throw new InvalidDataException("Invalid swallow ride.");
            _swallows.Add(hero, s);
            previous = hero;
        }
    }
}
