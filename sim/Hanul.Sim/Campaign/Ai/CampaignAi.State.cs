using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>
/// The court's council, once a day: seat the fittest in empty seats (and, now and then, a far better hand in place of a
/// weak one), set each minister to the duty the moment needs, and reform a law when authority allows and the change pays
/// in realm effects and in the estates' approval, the council's voice weighing in.
/// </summary>
public sealed partial class CampaignAi
{
    /// <summary>Authority a court keeps back after paying for a reform, against affairs that ask for it.</summary>
    public const int AuthorityReserve = 20;

    private void State(CampaignWorld world, List<SimCommand> commands)
    {
        if (world.RegionsHeld(Faction) == 0 || world.SeatList.Count == 0)
        {
            return;
        }

        FactionState state = world.StateOf(Faction);
        FactionRealm realm = world.RealmOfFaction(Faction);
        int order = world.AverageOrder(Faction);
        bool war = world.AtWarWithAnyone(Faction);
        int balance = realm.LastIncome - realm.LastUpkeep - realm.LastWages;
        var seated = new HashSet<int>();
        for (int s = 0; s < world.SeatList.Count; s++)
        {
            SeatDef seat = world.SeatList[s];
            Character? minister = world.MinisterOf(Faction, s);
            Character? best = world.BestCandidate(Faction, s);
            bool replace = minister is null
                ? best is not null
                : best is not null && best != minister && (world.Day + s) % 30 == 0 && best.Get(seat.Ability) >= minister.Get(seat.Ability) + 25;
            if (replace && best is not null && seated.Add(best.Id))
            {
                commands.Add(new AppointMinisterCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Seat = seat.Id, CharacterId = best.Id });
            }

            if ((world.Day + s) % 10 == 0)
            {
                int duty = world.DutyFor(Faction, s, order, war, balance);
                if (duty >= 0 && duty != state.Duties[s])
                {
                    commands.Add(new SetDutyCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Seat = seat.Id, Duty = seat.Duties[duty].Key });
                }
            }
        }

        if (state.Reform >= 0 || world.Day % 5 != Faction % 5)
        {
            return;
        }

        int pick = -1;
        int pickValue = 30;
        for (int l = 0; l < world.LawList.Count; l++)
        {
            if (world.ReformObstacle(Faction, l) is not null || state.Authority < world.ReformCost(Faction, l) + AuthorityReserve)
            {
                continue;
            }

            int value = LawValue(world, l, state);
            if (value > pickValue)
            {
                pick = l;
                pickValue = value;
            }
        }

        if (pick >= 0)
        {
            commands.Add(new ReformCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Law = world.LawList[pick].Id });
        }
    }

    /// <summary>What reforming to a law is worth over the law in force: its realm effects at the seat, the estates it pleases or angers (the angry ones counting thrice), and the council's voice.</summary>
    private int LawValue(CampaignWorld world, int law, FactionState state)
    {
        int seat = world.CapitalOf(Faction);
        if (seat < 0)
        {
            return 0;
        }

        bool war = world.AtWarWithAnyone(Faction);
        int current = world.LawInForce(Faction, world.GroupOfLaw(law));
        int value = EffectsValue(world, seat, world.LawList[law].Effects, war);
        if (current >= 0)
        {
            value -= EffectsValue(world, seat, world.LawList[current].Effects, war);
        }

        for (int b = 0; b < world.BlocList.Count; b++)
        {
            int shift = world.LawBloc(law, b) - (current >= 0 ? world.LawBloc(current, b) : 0);
            int approval = state.Approval[b];
            int weight = approval <= CampaignWorld.AngryApproval ? 3 : approval >= CampaignWorld.PleasedApproval + 10 ? 0 : 1;
            value += shift * weight * (shift < 0 && approval + shift <= CampaignWorld.AngryApproval ? 3 : 1);
        }

        return value + world.SupportFor(Faction, law) * 10;
    }
}
