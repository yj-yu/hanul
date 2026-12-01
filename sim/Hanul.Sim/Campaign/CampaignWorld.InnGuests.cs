using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public readonly record struct InnParty(int Regular, int Fellow, int Day, bool Present);

public sealed partial class CampaignWorld
{
    public const int InnLodgingSilver = 4;
    private const int InnReturnDays = 60;
    private static readonly ContentId InnVenture = ContentId.Parse("core:venture/inn");

    // Filled only by riders reaching the door, then drained before the end of the same simulation step.
    private readonly List<int> _innArrivals = new();

    public bool IsInn(Venture venture) => VentureList[venture.Def].Id == InnVenture;

    public Character? InnWelcomeCandidate(Character host, Venture inn)
    {
        if (!IsInn(inn) || inn.Owner != host.Id || LocationOf(host) != inn.Region || LifeStateObstacle(host) is not null
            || SoulOf(host.Id) is not { } soul || PendingInnWelcome(soul, inn.Id))
        {
            return null;
        }

        foreach (Character visitor in _people)
        {
            if (InnTraveller(visitor, inn.Region) && SoulOf(visitor.Id) is { } guest
                && InnMemory(guest, inn.Id, MemoryKind.InnWelcomed, MemoryKind.InnLodged) is null
                && PendingGuestWelcome(guest) is null)
            {
                return visitor;
            }
        }

        return null;
    }

    public Character? InnExpectedGuest(Venture inn) =>
        IsInn(inn) && SoulOf(inn.Owner) is { } host && PendingInnWelcome(host, inn.Id)
        && InnMemory(host, inn.Id, MemoryKind.InnWelcomedGuest) is { } welcome
        ? CharacterById(welcome.Other) : null;

    public InnParty? InnLastParty(Venture inn)
    {
        if (!IsInn(inn) || SoulOf(inn.Owner) is not { } host
            || InnMemory(host, inn.Id, MemoryKind.InnHostedParty) is not { } stay
            || CharacterById(stay.Other) is not { } regular || SoulOf(regular.Id) is not { } guest
            || InnMemory(guest, inn.Id, MemoryKind.InnLodged) is not { } lodging)
        {
            return null;
        }

        bool present = Day - lodging.Day <= 1 && InnTraveller(regular, inn.Region);
        int fellow = CharacterById(lodging.Other) is { } other && (present ? InnTraveller(other, inn.Region) : other.IsAlive)
            ? other.Id : -1;
        return new InnParty(regular.Id, fellow, lodging.Day, present);
    }

    private void WelcomeInnGuest(WelcomeInnGuestCommand command)
    {
        Character? host = CharacterById(HeroOf(command.PlayerId));
        Venture? inn = VentureById(command.VentureId);
        Character? guest = host is not null && inn is not null ? InnWelcomeCandidate(host, inn) : null;
        if (host is null || inn is null || guest is null || guest.Id != command.Guest)
        {
            return;
        }

        _souls[host.Id].Remember(new Memory(Day, MemoryKind.InnWelcomedGuest, guest.Id, inn.Region, inn.Id));
        _souls[guest.Id].Remember(new Memory(Day, MemoryKind.InnWelcomed, host.Id, inn.Region, inn.Id));
        Life(host).BusyUntil = Tick + TicksPerHour;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.InnGuestWelcomed, inn.Region, -1, -1, -1,
            host.Id, guest.Id, Value: inn.Id));
    }

    private bool InnTraveller(Character guest, int region) =>
        guest.Region == region && guest.Post == CharacterPost.Drifter && Mingles(guest) && MayTravel(guest);

    private bool PendingInnWelcome(Soul host, int innId) =>
        InnMemory(host, innId, MemoryKind.InnWelcomedGuest, MemoryKind.InnHostedParty) is { Kind: MemoryKind.InnWelcomedGuest } welcome
        && Day - welcome.Day <= InnReturnDays
        && CharacterById(welcome.Other) is { IsAlive: true, HeldBy: < 0 }
        && SoulOf(welcome.Other) is { } guest
        && InnMemory(guest, innId, MemoryKind.InnWelcomed, MemoryKind.InnLodged) is { Kind: MemoryKind.InnWelcomed };

    private Memory? PendingGuestWelcome(Soul guest)
    {
        for (int i = guest.Memories.Count - 1; i >= 0; i--)
        {
            Memory record = guest.Memories[i];
            if (record.Kind == MemoryKind.InnLodged)
            {
                return null;
            }
            if (record.Kind == MemoryKind.InnWelcomed)
            {
                return Day - record.Day <= InnReturnDays ? record : null;
            }
        }
        return null;
    }

    private bool InnKeepingRoom(Soul soul)
    {
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory stop = soul.Memories[i];
            if (Day - stop.Day > 1)
            {
                break;
            }
            if (stop.Kind is MemoryKind.InnLodged or MemoryKind.InnLodgedAlong)
            {
                return true;
            }
        }
        return false;
    }

    private int? InnReturnHop(Character person, Soul soul, int plannedHop)
    {
        // An accepted room or travelling party keeps its intended leg before new detours are considered.
        if (InnStaysOrReturns(soul))
        {
            return plannedHop;
        }

        if (person.Silver < InnLodgingSilver || PendingGuestWelcome(soul) is not { } welcome || Day == welcome.Day
            || (uint)soul.Target >= (uint)_regions.Length || _sea[soul.Target]
            || !Adjacent(person.Region, welcome.Region) || _sea[welcome.Region]
            || Hops(welcome.Region, soul.Target) > Hops(person.Region, soul.Target) + 1
            || VentureById(welcome.Value) is not { } inn || !IsInn(inn) || inn.Owner != welcome.Other || inn.Region != welcome.Region
            || MissionOf(person.Id) is not null
            || CharacterById(inn.Owner) is not { IsAlive: true } host || SoulOf(host.Id) is not { } hostSoul
            || !PendingInnWelcome(hostSoul, inn.Id)
            || InnMemory(hostSoul, inn.Id, MemoryKind.InnWelcomedGuest)?.Other != person.Id
            || person.RelationWith(host.Id) < -5)
        {
            return null;
        }

        int fellow = InnFellow(person, inn);
        soul.Remember(new Memory(Day, MemoryKind.InnReturning, fellow, inn.Region, inn.Id));
        return inn.Region;
    }

    private int InnFellow(Character regular, Venture inn)
    {
        Character? free = null;
        int limit = Math.Min(_plans.Length, _people.Count);
        for (int i = 0; i < limit; i++)
        {
            Character traveller = _people[i];
            if (traveller.Id == regular.Id || traveller.Region != regular.Region || traveller.Silver < InnLodgingSilver
                || SoulOf(traveller.Id) is not { } soul || InnStaysOrReturns(soul) || MissionOf(traveller.Id) is not null)
            {
                continue;
            }

            SoulPlan plan = _plans[i];
            if (plan.Act == SoulAct.Ride && plan.Hop == inn.Region
                && (traveller.TravelTo == inn.Region || InnTraveller(traveller, regular.Region)))
            {
                soul.Remember(new Memory(Day, MemoryKind.InnRidingAlong, regular.Id, inn.Region, inn.Id));
                return traveller.Id;
            }

            if (free is null && plan.Act == SoulAct.None && !soul.HasAim && soul.RestUntil <= Day
                && InnTraveller(traveller, regular.Region) && HasOwnWill(traveller) && !IsBusy(traveller)
                && traveller.RelationWith(regular.Id) >= 0 && soul.FacetOf(Facet.Curiosity) >= -10)
            {
                free = traveller;
            }
        }

        if (free is null)
        {
            return -1;
        }

        // An available traveller accepts the recommendation without replacing anyone's long-term aim.
        free.TravelTo = inn.Region;
        free.ArriveTick = Tick + TravelTicks(regular.Region, inn.Region);
        _souls[free.Id].Remember(new Memory(Day, MemoryKind.InnRidingAlong, regular.Id, inn.Region, inn.Id));
        return free.Id;
    }

    private bool InnStaysOrReturns(Soul soul)
    {
        if (InnKeepingRoom(soul))
        {
            return true;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (memory.Day < Day)
            {
                break;
            }
            if (memory.Kind is MemoryKind.InnReturning or MemoryKind.InnRidingAlong)
            {
                return true;
            }
        }
        return false;
    }

    private void NoteInnArrival(Character rider, int region)
    {
        if (SoulOf(rider.Id) is not { } soul)
        {
            return;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory record = soul.Memories[i];
            if (record.Region == region && record.Kind is MemoryKind.InnReturning or MemoryKind.InnLodged)
            {
                if (record.Kind == MemoryKind.InnReturning)
                {
                    _innArrivals.Add(rider.Id);
                }
                return;
            }
        }
    }

    private void SettleInnArrivals()
    {
        foreach (int id in _innArrivals)
        {
            SettleInnArrival(_people[id]);
        }
        _innArrivals.Clear();
    }

    private void SettleInnArrival(Character visitor)
    {
        Soul guest = _souls[visitor.Id];
        if (visitor.Silver < InnLodgingSilver || PendingGuestWelcome(guest) is not { } welcome
            || !InnTraveller(visitor, welcome.Region)
            || InnMemory(guest, welcome.Value, MemoryKind.InnReturning) is not { } returnTrip
            || VentureById(welcome.Value) is not { } inn || inn.Owner != welcome.Other || !IsInn(inn)
            || CharacterById(inn.Owner) is not { IsAlive: true } host || SoulOf(host.Id) is not { } hostSoul
            || !PendingInnWelcome(hostSoul, inn.Id)
            || InnMemory(hostSoul, inn.Id, MemoryKind.InnWelcomedGuest)?.Other != visitor.Id)
        {
            return;
        }

        Character? second = CharacterById(returnTrip.Other);
        if (second is not null && (second.Silver < InnLodgingSilver || !InnTraveller(second, inn.Region)
            || SoulOf(second.Id) is not { } other
            || InnMemory(other, inn.Id, MemoryKind.InnRidingAlong) is not { } invitation || invitation.Day != returnTrip.Day
            || invitation.Other != visitor.Id))
        {
            second = null;
        }

        int total = InnLodgingSilver;
        visitor.Silver -= InnLodgingSilver;
        if (second is not null)
        {
            second.Silver -= InnLodgingSilver;
            total += InnLodgingSilver;
            _souls[second.Id].Remember(new Memory(Day, MemoryKind.InnLodgedAlong, visitor.Id, inn.Region, inn.Id));
        }
        host.Silver += total;
        inn.Earned += total;
        guest.Remember(new Memory(Day, MemoryKind.InnLodged, second?.Id ?? -1, inn.Region, inn.Id));
        hostSoul.Remember(new Memory(Day, MemoryKind.InnHostedParty, visitor.Id, inn.Region, inn.Id));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.InnPartyLodged, inn.Region, -1, -1, -1,
            visitor.Id, second?.Id ?? -1, Value: inn.Id, Amount: total));
    }

    private static Memory? InnMemory(Soul soul, int inn, MemoryKind kind, MemoryKind? alternate = null)
    {
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if ((memory.Kind == kind || memory.Kind == alternate) && memory.Value == inn)
            {
                return memory;
            }
        }
        return null;
    }
}
