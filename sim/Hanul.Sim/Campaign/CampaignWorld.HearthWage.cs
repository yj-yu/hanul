using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum HearthReason { Guarded, Neighbours, Family, Livelihood, Trust, Road, Empty }

// At most one decision per homecoming. This records what the two could see at payday,
// not the occupation or location of either person after they go their separate ways.
public readonly record struct HearthWage(int Battle, int Hero, int Guest, int Home, int Tick,
    int Due, int Purse, int Savings, HearthReason Reason)
{
    public bool Left => Reason is HearthReason.Neighbours or HearthReason.Family or HearthReason.Livelihood or HearthReason.Empty;
    public int Spent { get; init; }
}

public sealed partial class CampaignWorld
{
    private const uint HearthWageTag = 0x31475748; // HWG1
    private readonly SortedDictionary<int, HearthWage> _hearthWages = new();

    // Like life notes, these receipts are for the current screen only and never drive a rule.
    private readonly Dictionary<int, (int Leader, int Tick, int Amount)> _hearthReceipts = new();
    public int? HearthPaidAt(int hero, int guest, int tick) =>
        _hearthReceipts.TryGetValue(guest, out var receipt) && receipt.Leader == hero && receipt.Tick == tick
            ? receipt.Amount : null;

    public HearthWage? WageFor(int hero)
    {
        if (HearthFor(hero) is not { Stage: HearthStage.Lit } h || !_hearthWages.TryGetValue(h.Battle, out var wage))
            return null;
        if (FruitFor(hero) is { } f && f.Battle == h.Battle)
            return wage with { Spent = f.Price + (f.Stage == FruitStage.Lost ? 0 : f.Fee) };
        return wage;
    }

    public bool AwaitingHearthPay(HearthJourney h) =>
        h.Stage == HearthStage.Lit && HearthFor(h.Hero) == h && !_hearthWages.ContainsKey(h.Battle)
        && Tick - h.Changed < 7 * TicksPerDay
        && CharacterById(h.Guest) is { IsAlive: true, Post: CharacterPost.Companion } guest
        && guest.Follows == h.Hero && CharacterById(h.Hero) is { IsAlive: true } hero
        && DrawsCompanionWage(guest, hero);

    // Called only from the failed-payment branch after the ordinary loss of loyalty and regard.
    // A decision to stay replaces that day's wanderer roll, not the cost of failing to pay.
    private HearthWage? MissedHearthPay(Character hero, Character guest, int due)
    {
        if (_firesides.Count == 0 || HearthFor(hero.Id) is not { Guest: var id } h
            || id != guest.Id || !AwaitingHearthPay(h))
            return null;
        var wage = new HearthWage(h.Battle, hero.Id, guest.Id, h.Home, Tick + 1, due, hero.Silver,
            guest.Silver, ChooseHearthLife(h, hero, guest, due));
        _hearthWages.Add(h.Battle, wage);
        return wage;
    }

    private HearthReason ChooseHearthLife(HearthJourney h, Character hero, Character guest, int due)
    {
        int regard = guest.RelationWith(hero.Id);
        if (guest.Loyalty == 0 || regard <= CompanionGrudge)
            return HearthReason.Empty;
        if (hero.Faction < 0 || hero.TravelTo >= 0 || guest.TravelTo >= 0 || IsJailed(guest) || IsJailed(hero)
            || hero.HeldBy >= 0 || guest.HeldBy >= 0 || _regions[h.Home].Owner != hero.Faction
            || _regions[h.Home].CapturingFaction >= 0 || CityAt(h.Home) is { Peril: >= 2 }
            || _armies.Exists(a => a.IsAlive && a.Node == h.Home && a.Raiding)
            || (hero.Army < 0 ? hero.Region != h.Home : !AtHearth(h with { Army = hero.Army }, ArmyById(hero.Army))))
            return HearthReason.Road;

        // A shared surname is not a family tie. Only free kin actually living here can take them in.
        foreach (var relative in _people)
            if (relative.IsAlive && relative.Id != hero.Id && relative.Id != guest.Id
                && (relative.Id == guest.Spouse || IsCloseKin(guest, relative))
                && relative.TravelTo < 0 && relative.Follows < 0 && relative.Army < 0
                && relative.HeldBy < 0 && !IsJailed(relative) && relative.Region == h.Home)
                return HearthReason.Family;

        if (guest.Silver < 3 * due || regard < 0 || guest.HasTrait(CharacterTrait.Greedy))
            return HearthReason.Livelihood;
        var soul = SoulOf(guest.Id);
        bool loyal = guest.HasTrait(CharacterTrait.Loyal) || regard >= SwornRelation;
        if (h.Protected && (loyal || (soul?.FacetOf(Facet.Honor) ?? 0) >= 0))
            return HearthReason.Guarded;
        // The neighbour must still live and work here. Their job isn't an empty place to take.
        if (!loyal && h.Lost > 0 && HearthResident(h) is { Home: >= 0, Job: CommonerJob.Worker }
            && ((soul?.FacetOf(Facet.Ambition) ?? 0) <= 0 || (soul?.FacetOf(Facet.Compassion) ?? 0) > 0))
            return HearthReason.Neighbours;
        return loyal || (regard >= 10 && !guest.HasTrait(CharacterTrait.Ambitious))
            ? HearthReason.Trust : HearthReason.Livelihood;
    }

    private SimWriter? HearthWageBlock()
    {
        if (_hearthWages.Count == 0)
            return null;
        var data = new SimWriter();
        foreach (var wage in _hearthWages.Values)
        {
            data.WriteInt32(wage.Battle);
            data.WriteInt32(wage.Tick);
            data.WriteInt32(wage.Due);
            data.WriteInt32(wage.Purse);
            data.WriteInt32(wage.Savings);
            data.WriteInt32((int)wage.Reason);
        }
        return data;
    }

    private void LoadHearthWages(SimReader reader)
    {
        _hearthWages.Clear();
        _hearthReceipts.Clear();
        if (!reader.TryReadTag(HearthWageTag))
            return;
        var data = new SimReader(reader.ReadBytes());
        if (data.EndOfData)
            throw new InvalidDataException("Empty hearth wage ledger.");
        int previous = -1;
        while (!data.EndOfData)
        {
            int battle = data.ReadInt32(), tick = data.ReadInt32(), due = data.ReadInt32();
            int purse = data.ReadInt32(), savings = data.ReadInt32();
            var reason = (HearthReason)data.ReadInt32();
            if (battle <= previous || _firesides.Find(f => f.Trip.Battle == battle)?.Trip is not { Stage: HearthStage.Lit } h
                || tick <= h.Changed || tick > Tick || tick % TicksPerDay != 0 || tick - h.Changed > 7 * TicksPerDay
                || due <= 0 || purse < 0 || purse >= due || savings < 0 || !Enum.IsDefined(reason)
                || (reason == HearthReason.Guarded && !h.Protected)
                || (reason == HearthReason.Neighbours && (h.Lost == 0 || h.Returned != 1)))
                throw new InvalidDataException("Invalid hearth wage decision.");
            _hearthWages.Add(battle, new HearthWage(battle, h.Hero, h.Guest, h.Home, tick, due, purse, savings, reason));
            previous = battle;
        }
    }
}
