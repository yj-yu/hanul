using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private readonly record struct PatrolDuty(int Traveller, int Owner, int Way, int Guards, int Due);
    private readonly SortedList<int, PatrolDuty> _localPatrols = new();

    // Only the cart left on a different road needs a commander. Reserve the
    // opportunity, not soldiers. A siege or a change of heart can still stop it.
    private void LeaveWatchToTown(Character traveller, int destination)
    {
        if (QuoteRally(traveller) is not { } cart || cart.To == destination
            || WartimeTradeBlocked(cart.Town, cart.To) || LocalWatchCaptain(cart.Town, traveller.Id) == null)
            return;

        int ride = RideTicksAt(cart.To, cart.Town, Tick);
        int due = Tick + Math.Clamp(ride / 2, 2 * TicksPerHour, 6 * TicksPerHour);
        Way way = _ways[cart.Way];
        if (!CanCompleteSeasonalCrossing(cart.To, cart.Town, Tick, ride)
            || WildOf(way).Tidal && (IsHighTide(Tick) || FloodOvertakes(way, Tick, Tick + ride))) return;
        _localPatrols.Add(cart.Town, new PatrolDuty(traveller.Id, _regions[cart.Town].Owner, cart.Way, cart.Guards, due));
    }

    private void ResolveLocalWatches()
    {
        for (int i = _localPatrols.Count - 1; i >= 0; i--)
        {
            int town = _localPatrols.Keys[i];
            PatrolDuty duty = _localPatrols.Values[i];
            if (_regions[town].Owner != duty.Owner || CharacterById(duty.Traveller) is not { } rider
                || rider.Region == town && rider.TravelTo < 0
                || rider.TravelTo == town && IsReturningOnRoad(rider))
            {
                _localPatrols.RemoveAt(i);
                continue;
            }
            if (Tick < duty.Due) continue;
            _localPatrols.RemoveAt(i);
            int guards = Math.Min(duty.Guards, _regions[town].Recruits);
            int to = _ways[duty.Way].Other(town);
            if (guards < MinGuards || RallyAt(town)?.Offer.Day == Day || WartimeTradeBlocked(town, to)
                || !Adjacent(town, to) || LocalWatchCaptain(town, rider.Id) is not { } captain)
                continue;

            var offer = new RallyOffer(captain.Id, town, to, duty.Way, Day, guards);
            var (won, losses, damage) = LocalWatchOutcome(offer, captain);
            ApplyRally(new RallyReport(offer, won, losses, won ? offer.Delivery(damage) : 0) { Local = true }, captain);
        }
    }

    // Keep both earlier rally formats byte-identical. Completed patrols refer
    // to their town's sole report, so a new rally replaces all traces together.
    private const uint LocalWatchTag = 0x3157434C; // LCW1
    internal bool HasLocalWatch() => _localPatrols.Count != 0 || _rallies.Count != 0 && _rallies.Values.Any(r => r.Local);

    private SimWriter? LocalWatchBlock()
    {
        if (!HasLocalWatch()) return null;
        var w = new SimWriter();
        w.WriteInt32(_rallies.Values.Count(r => r.Local));
        foreach (var report in _rallies.Values)
            if (report.Local) w.WriteInt32(report.Offer.Town);
        w.WriteInt32(_localPatrols.Count);
        foreach (var (town, duty) in _localPatrols)
        {
            w.WriteInt32(town);
            w.WriteInt32(duty.Traveller);
            w.WriteInt32(duty.Owner);
            w.WriteInt32(duty.Way);
            w.WriteInt32(duty.Guards);
            w.WriteInt32(duty.Due);
        }
        return w;
    }

    private void LoadLocalWatches(SimReader reader)
    {
        _localPatrols.Clear();
        if (!reader.TryReadTag(LocalWatchTag)) return;
        var r = new SimReader(reader.ReadBytes());
        int count = r.ReadInt32(), last = -1;
        if ((uint)count > _rallies.Count) throw new InvalidDataException("Invalid local watch count.");
        for (int i = 0; i < count; i++)
        {
            int town = r.ReadInt32();
            if (town <= last || !_rallies.TryGetValue(town, out var report))
                throw new InvalidDataException("Unknown local watch.");
            _rallies[town] = report with { Local = true };
            last = town;
        }
        count = r.ReadInt32();
        last = -1;
        if ((uint)count > _regions.Length) throw new InvalidDataException("Invalid pending watch count.");
        for (int i = 0; i < count; i++)
        {
            int town = r.ReadInt32();
            var duty = new PatrolDuty(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
            if (town <= last || (uint)town >= _regions.Length || CityAt(town) == null || _sea[town]
                || CharacterById(duty.Traveller) == null || (uint)duty.Owner >= _factions.Length
                || (uint)duty.Way >= _ways.Count || !WaysOf(town).Contains(duty.Way)
                || WildOf(_ways[duty.Way]).Sea || _sea[_ways[duty.Way].Other(town)]
                || duty.Guards is < MinGuards or > MaxGuards || duty.Due < Tick || duty.Due > (long)Tick + 6 * TicksPerHour)
                throw new InvalidDataException("Invalid pending watch.");
            _localPatrols.Add(town, duty);
            last = town;
        }
        if (!r.EndOfData || !HasLocalWatch()) throw new InvalidDataException("Invalid local watches.");
    }
}
