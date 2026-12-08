using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    public const int HouseAidRequestLimit = 16;
    private const int HouseAidReserve = 8;

    /// <summary>Whether someone in need can ask a local representative to honor a current house pact.</summary>
    public bool CanRequestHouseAid(Character petitioner, Character donor)
    {
        int town = LocationOf(petitioner);
        if ((!IsHero(petitioner.Id) && RulerOf(petitioner.Faction)?.Id != petitioner.Id)
            || IsHero(donor.Id) || !NeedsHouseAid(petitioner)
            || !CanDiscussHouseMatter(petitioner) || !CanDiscussHouseMatter(donor)
            || !HasTown(town) || LocationOf(donor) != town
            || petitioner.Faction >= 0 && donor.Faction >= 0 && AtWar(petitioner.Faction, donor.Faction)
            || HouseConnectionOf(petitioner, donor) is not { Regard: > 0 } tie)
            return false;

        var state = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB));
        return state.PactUntil > Day && state.NextAidDay <= Day && PendingCourtEventById(state.Pending) is null;
    }

    private void RequestHouseAid(RequestHouseAidCommand command)
    {
        Character? petitioner = CharacterById(HeroOf(command.PlayerId)) ?? RulerOf(command.PlayerId);
        if (petitioner is null || CharacterById(command.Donor) is not { } donor || !CanRequestHouseAid(petitioner, donor)
            || HouseConnectionOf(petitioner, donor) is not { } tie)
            return;

        var key = (tie.HouseA, tie.HouseB);
        var state = _houseSettlements[key];
        int available = SpendableHouseAid(donor, petitioner, HouseAidRequestLimit);
        Soul? soul = SoulOf(donor.Id);
        int resolve = OpinionOf(donor, petitioner) + tie.Regard
            + ((soul?.FacetOf(Facet.Honor) ?? 0) + (soul?.FacetOf(Facet.Compassion) ?? 0)) / 4;
        bool willing = resolve >= 0;
        int paid = available > 0 && willing ? available : 0;
        HouseEcho echo;
        if (paid > 0)
        {
            GiveHouseSupport(donor, petitioner, tie, paid);
            state = RememberHouseSupport(state, tie, donor, petitioner, paid);
            echo = HouseEcho.Aid;
        }
        else if (available == 0)
        {
            echo = HouseEcho.AidDeferred;
        }
        else
        {
            petitioner.ChangeRelation(donor.Id, -5);
            echo = HouseEcho.AidRefused;
        }

        int wait = paid > 0 ? DaysPerYear / 2 : DaysPerYear / 12;
        _houseSettlements[key] = state with { NextAidDay = Day + Math.Max(1, wait) };
        NoteHouseEcho(donor, petitioner, tie, echo, LocationOf(petitioner), paid);
    }

    private static int SpendableHouseAid(Character donor, Character receiver, int maximum) =>
        Math.Min(maximum, Math.Min(Math.Max(0, donor.Silver - HouseAidReserve), int.MaxValue - receiver.Silver));

    private void GiveHouseSupport(Character donor, Character receiver, HouseConnection tie, int paid)
    {
        donor.Silver -= paid;
        receiver.Silver += paid;
        AddStress(receiver, -Math.Min(10, paid));
        StrengthenHouseTie(donor, receiver, tie, 5, 2);
    }
}
