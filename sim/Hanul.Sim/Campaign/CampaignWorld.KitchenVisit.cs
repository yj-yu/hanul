using Hanul.Sim.Campaign.People;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum KitchenVisitStage { Word, Riding, Waiting, Nursing }

/// <summary>One volunteer seeks the returning column at its announced next stop, never at an inferred future location.</summary>
public readonly record struct KitchenVisit(int Commander, int Army, int Witness, int Visitor, int From, int To,
    int Wounded, int Fatigue, int Started, int Until, KitchenVisitStage Stage);

public sealed partial class CampaignWorld
{
    private const uint KitchenVisitTag = 0x3153564B; // KVS1
    private readonly List<KitchenVisit> _kitchenVisits = new();

    public KitchenVisit? KitchenVisitFor(int commander)
    {
        foreach (var visit in _kitchenVisits)
            if (visit.Commander == commander)
                return visit;
        return null;
    }

    private bool CanKeepKitchenWatch(Character person, bool family)
    {
        if (!HasOwnWill(person) || !MayTravel(person) || person.TravelTo >= 0 || person.Stress >= 70
            || IsOfficer(person) || IsBusy(person) || IsAsleep(person) || IsWorkingMarketShift(person) || MissionOf(person.Id) is not null
            || SoulOf(person.Id) is not { } soul || InnStaysOrReturns(soul) || ReliefReturnIntentOf(soul) is not null
            || _kitchenVisits.Any(v => v.Visitor == person.Id))
            return false;

        var nature = PersonalityOf(person);
        if (nature.Compassion + nature.Honor - person.Stress / 2 < (family ? -30 : 20))
            return false;

        // A watch cannot leave a dependent child without their other parent.
        bool AvailableParent(int id) => CharacterById(id) is
            { IsAlive: true, HeldBy: < 0, Army: < 0, TravelTo: < 0, Follows: < 0 } parent
            && parent.Region == person.Region && parent.Post != CharacterPost.Prisoner
            && !IsJailed(parent) && !IsOfficer(parent);
        foreach (Character child in _people)
            if (child.IsAlive && IsParent(person, child) && !child.IsAdultAt(Day, DaysPerYear)
                && child.Region == person.Region && child.TravelTo < 0
                && !AvailableParent(child.Father == person.Id ? child.Mother : child.Father))
                return false;
        return true;
    }

    private void InviteKitchenVisit(FieldKitchenOffer offer, Army army, int family)
    {
        int to = army.EdgeTo;
        if (!offer.CanTend || offer.Fatigue <= 0 || KitchenVisitFor(offer.Commander) is not null
            || army.State != ArmyState.Marching || army.Node >= 0 || army.EdgeFrom != offer.Region
            || to == offer.Region || (uint)to >= _regions.Length || IsSea(to) || !HasTown(to)
            || _regions[to].Owner != army.Faction || !MarketFoodAt(to).HasRoomToFeedReturnees)
            return;

        int visitor = -1;
        if (CharacterById(family) is { } person && CanKeepKitchenWatch(person, family: true)
            && MarketFoodAt(offer.Region).HasRoomToFeedReturnees && MarketHomeEdgeOpen(offer.Region, to, Tick)
            && TravelTicks(offer.Region, to) < 2 * TicksPerDay)
        {
            visitor = family;
            StartMarketJourney(person, to);
        }
        // Without a rider the news must travel with the signatory or the survivors.
        var visit = new KitchenVisit(offer.Commander, offer.Army, offer.Witness, visitor, offer.Region, to,
            offer.Wounded, Math.Min(2, offer.Fatigue), Tick, Tick + 2 * TicksPerDay,
            visitor < 0 ? KitchenVisitStage.Word : KitchenVisitStage.Riding);
        _kitchenVisits.Add(visit);
        if (visitor >= 0)
            ReportKitchenVisit(visit, CampaignEventKind.KitchenVisitSetOut);
    }

    // A governor can open their hall without leaving their post. A withdrawn army must still
    // physically march back. Losing the town or losing its governor closes this option.
    public bool OffersKitchenShelter(KitchenVisit visit) =>
        visit.Stage == KitchenVisitStage.Word && KitchenVisitFor(visit.Commander) == visit
        && ArmyById(visit.Army) is { IsAlive: true, State: ArmyState.Marching } army
        && army.EdgeFrom == visit.From && army.EdgeTo == visit.To && army.General == visit.Commander
        && !army.Militia && !IsDazed(army) && CanHostKitchenWatch(visit, army);

    private bool CanHostKitchenWatch(KitchenVisit visit, Army army) =>
        CharacterById(visit.Witness) is { IsAlive: true, Post: CharacterPost.Governor, HeldBy: < 0,
            Army: < 0, TravelTo: < 0, Follows: < 0, Stress: < 70 } signer
        && signer.Region == visit.From && signer.Governs == visit.From && signer.Faction == army.Faction
        && !IsHero(signer.Id) && !IsOfficer(signer) && !IsJailed(signer) && !IsBusy(signer)
        && signer.RelationWith(visit.Commander) > -40 && _regions[visit.From].Owner == army.Faction
        && !HostileArmyAt(visit.From, army) && MarketFoodAt(visit.From).HasRoomToFeedReturnees
        && !_kitchenVisits.Any(v => v.Commander != visit.Commander && v.Visitor == visit.Witness);

    private int GateVolunteer(KitchenVisit visit)
    {
        int best = -1, score = int.MinValue;
        foreach (Character person in _people)
        {
            if (person.Region != visit.To || person.Id == visit.Witness || !CanKeepKitchenWatch(person, family: false))
                continue;
            var nature = PersonalityOf(person);
            int desire = nature.Compassion + nature.Honor + person.RelationWith(visit.Commander) - person.Stress;
            if (desire >= 0 && desire > score)
                (best, score) = (person.Id, desire);
        }
        return best;
    }

    private void ReportKitchenVisit(KitchenVisit visit, CampaignEventKind kind, int amount = 0)
    {
        _events.Add(new CampaignEvent(Tick, kind, visit.To, visit.Army, -1, ArmyById(visit.Army)?.Faction ?? -1,
            visit.Commander, visit.Visitor, People: visit.Wounded, Value: visit.From, Amount: amount));
    }

    private void StepKitchenVisits()
    {
        for (int i = _kitchenVisits.Count - 1; i >= 0; i--)
        {
            KitchenVisit visit = _kitchenVisits[i];
            if (AdvanceKitchenVisit(ref visit))
                _kitchenVisits[i] = visit;
            else
                _kitchenVisits.RemoveAt(i);
        }
    }

    private Army? ReturningColumn(KitchenVisit v) =>
        ArmyById(v.Army) is { IsAlive: true, AtSea: false } army && army.General == v.Commander
        && IsHero(v.Commander) && CharacterById(v.Commander) is { IsAlive: true, HeldBy: < 0 } leader && !IsJailed(leader)
        && _regions[v.To].Owner == army.Faction && army.Strength >= v.Wounded
        && (army.Node >= 0 ? army.Node == v.To : army.EdgeTo == v.To) ? army : null;

    // ResolveBattle may also be called directly, immediately followed by a save. Reconcile changed
    // routes and lost columns without advancing the watch or moving a traveller a second time.
    private void ReconcileKitchenBattle(int first, int second)
    {
        for (int i = _kitchenVisits.Count - 1; i >= 0; i--)
        {
            KitchenVisit v = _kitchenVisits[i];
            if (v.Army != first && v.Army != second)
                continue;
            TurnBackToHall(ref v);
            if (ReturningColumn(v) is { } army && (v.Stage != KitchenVisitStage.Nursing
                || army.Node == v.To && army.State == ArmyState.Idle && !HostileArmyAt(v.To, army)))
                _kitchenVisits[i] = v;
            else
            {
                MissKitchenVisit(v);
                _kitchenVisits.RemoveAt(i);
            }
        }
    }

    private void TurnBackToHall(ref KitchenVisit v)
    {
        if (v.Stage == KitchenVisitStage.Word && ArmyById(v.Army) is { IsAlive: true } back
            && (back.Node >= 0 ? back.Node == v.From : back.EdgeTo == v.From)
            && back.General == v.Commander && back.Strength >= v.Wounded && Tick < v.Until && CanHostKitchenWatch(v, back))
        {
            v = v with { To = v.From, Visitor = v.Witness, Stage = KitchenVisitStage.Waiting };
            ReportKitchenVisit(v, CampaignEventKind.KitchenVisitWaiting, 2);
        }
    }

    private bool AdvanceKitchenVisit(ref KitchenVisit v)
    {
        // Campaign movement and the ordinary traveller arrival run first.
        TurnBackToHall(ref v);
        if (ReturningColumn(v) is not { } army || (v.Stage != KitchenVisitStage.Nursing && Tick >= v.Until))
            return MissKitchenVisit(v);

        bool atGate = army.Node == v.To && army.State == ArmyState.Idle && !HostileArmyAt(v.To, army);
        if (v.Stage == KitchenVisitStage.Word)
        {
            if (CharacterById(v.Witness) is not { IsAlive: true, HeldBy: < 0, Post: not CharacterPost.Prisoner } signer || IsJailed(signer))
                return false;
            bool firsthand = signer.Region == v.To && signer.TravelTo < 0 && signer.Follows < 0
                && signer.Army < 0 && !IsOfficer(signer);
            // Otherwise the survivors themselves can carry the news, but only after reaching the town.
            if (!firsthand && !atGate)
                return true;
            if (!MarketFoodAt(v.To).HasRoomToFeedReturnees)
                return false;
            int local = GateVolunteer(v);
            if (local < 0)
                return false;
            v = v with { Visitor = local, Stage = KitchenVisitStage.Waiting };
            ReportKitchenVisit(v, CampaignEventKind.KitchenVisitWaiting, firsthand ? 1 : 3);
        }

        if (CharacterById(v.Visitor) is not { } helper || (v.From == v.To ? !CanHostKitchenWatch(v, army)
            : !MayTravel(helper) || !HasOwnWill(helper) || IsOfficer(helper) || IsWorkingMarketShift(helper)))
            return MissKitchenVisit(v);
        if (v.Stage == KitchenVisitStage.Riding)
        {
            // Caravans may stop trading after a change of ruler. A rider already on the road
            // keeps travelling normally, but an occupied bandit camp breaks the rendezvous.
            int way = WayBetween(v.From, v.To);
            if (way >= 0 && _ways[way].Camp > 0)
                return MissKitchenVisit(v);
            if (helper.Region == v.From && helper.TravelTo == v.To)
                return true;
            if (helper.Region != v.To || helper.TravelTo >= 0 || !MarketFoodAt(v.To).HasRoomToFeedReturnees)
                return MissKitchenVisit(v);
            v = v with { Stage = KitchenVisitStage.Waiting };
            ReportKitchenVisit(v, CampaignEventKind.KitchenVisitWaiting);
        }

        if (helper.TravelTo >= 0 || helper.Region != v.To || (v.Stage == KitchenVisitStage.Nursing && !atGate))
            return MissKitchenVisit(v);
        if (v.Stage == KitchenVisitStage.Waiting)
        {
            if (!atGate)
                return true;
            if (!MarketFoodAt(v.To).HasRoomToFeedReturnees)
                return MissKitchenVisit(v);
            v = v with { Stage = KitchenVisitStage.Nursing, Until = Tick + TicksPerHour };
            ReportKitchenVisit(v, CampaignEventKind.KitchenWatchStarted);
            return true;
        }

        if (Tick < v.Until)
            return true;

        int relieved = Math.Min(v.Fatigue, army.Fatigue.FloorToInt());
        army.Fatigue -= Fix64.FromInt(relieved);
        SoulOf(v.Visitor)?.Remember(new Memory(Day, MemoryKind.KitchenWatchKept, v.Commander, v.From, v.To));
        SoulOf(v.Commander)?.Remember(new Memory(Day, MemoryKind.KitchenWatchReceived, v.Visitor, v.From, v.To));
        ReportKitchenVisit(v, CampaignEventKind.KitchenWatchFinished, relieved);
        return false;
    }

    private bool MissKitchenVisit(KitchenVisit visit)
    {
        if (visit.Visitor >= 0)
            ReportKitchenVisit(visit, CampaignEventKind.KitchenVisitMissed);
        return false;
    }

    private SimWriter? KitchenVisitBlock()
    {
        if (_kitchenVisits.Count == 0)
            return null;
        var block = new SimWriter();
        foreach (var v in _kitchenVisits)
        {
            block.WriteInt32(v.Commander);
            block.WriteInt32(v.Army);
            block.WriteInt32(v.Witness);
            block.WriteInt32(v.Visitor);
            block.WriteInt32(v.From);
            block.WriteInt32(v.To);
            block.WriteInt32(v.Wounded);
            block.WriteInt32(v.Fatigue);
            block.WriteInt32(v.Started);
            block.WriteInt32(v.Until);
            block.WriteInt32((int)v.Stage);
        }
        return block;
    }

    private void LoadKitchenVisits(SimReader reader)
    {
        _kitchenVisits.Clear();
        if (!reader.TryReadTag(KitchenVisitTag))
            return;
        var block = new SimReader(reader.ReadBytes());
        const int size = 11 * sizeof(int);
        if (block.Remaining == 0 || block.Remaining % size != 0 || block.Remaining / size > _heroes.Count)
            throw new InvalidDataException("Invalid visit count.");
        while (!block.EndOfData)
        {
            var v = new KitchenVisit(block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32(),
                block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32(),
                block.ReadInt32(), (KitchenVisitStage)block.ReadInt32());
            if (!Enum.IsDefined(v.Stage) || !IsHero(v.Commander) || v.Witness == v.Commander || CharacterById(v.Witness) is null
                || (uint)v.From >= _regions.Length || (uint)v.To >= _regions.Length || IsSea(v.From) || IsSea(v.To)
                || (v.From == v.To ? v.Visitor != v.Witness || v.Stage is not (KitchenVisitStage.Waiting or KitchenVisitStage.Nursing)
                    : !IsLinked(v.From, v.To) || v.Visitor == v.Witness)
                || v.Wounded < 1 || ReturningColumn(v) is not { } army || v.Fatigue is < 1 or > 2
                || v.Started < 0 || v.Started > Tick || v.Until < Tick || KitchenVisitFor(v.Commander) is not null
                || (v.Stage == KitchenVisitStage.Nursing ? v.Until - Tick > TicksPerHour
                    : v.Until - v.Started != 2 * TicksPerDay)
                || (v.Stage == KitchenVisitStage.Word ? v.Visitor != -1 : v.Visitor == v.Commander
                    || CharacterById(v.Visitor) is null || _kitchenVisits.Any(other => other.Visitor == v.Visitor)))
                throw new InvalidDataException("Invalid kitchen visit.");
            if (v.Stage != KitchenVisitStage.Word)
            {
                Character helper = CharacterById(v.Visitor)!;
                bool riding = v.Stage == KitchenVisitStage.Riding;
                if ((v.From == v.To ? !CanHostKitchenWatch(v, army) : !MayTravel(helper) || !HasOwnWill(helper) || IsOfficer(helper))
                    || (riding ? helper.Region != v.From || helper.TravelTo != v.To || helper.ArriveTick < Tick
                        : helper.Region != v.To || helper.TravelTo >= 0)
                    || (v.Stage == KitchenVisitStage.Nursing && (army.Node != v.To || army.State != ArmyState.Idle
                        || v.Until - v.Started < TicksPerHour || v.Until - v.Started > 2 * TicksPerDay + TicksPerHour)))
                    throw new InvalidDataException("Kitchen visit does not match the journey.");
            }
            _kitchenVisits.Add(v);
        }
    }
}
