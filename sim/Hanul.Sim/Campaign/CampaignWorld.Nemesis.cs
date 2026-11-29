using Hanul.Sim.Campaign.People;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 숙적: a general beaten twice running by the same foe swears that foe their nemesis. Beating the nemesis at last
/// lifts a weight (stress, fame, valour) and ends the feud; losing to them again cuts deeper; and when the nemesis
/// dies by any hand, the feud ends with mixed relief.
/// </summary>
public sealed partial class CampaignWorld
{
    public const int NemesisRelation = -30;

    public const int AvengedFame = 15;

    /// <summary>Feuds read after a decisive battle, before wounds and marks.</summary>
    internal void Feud(Character? winner, Character? loser, int region)
    {
        if (winner is null || loser is null || !winner.IsAlive || !loser.IsAlive)
        {
            return;
        }

        if (winner.Nemesis == loser.Id)
        {
            AddStress(winner, -30);
            winner.Fame += AvengedFame;
            winner.Raise(Ability.Valour, 2);
            winner.Nemesis = -1;
            Record(winner, DeedKind.AvengedNemesis, loser.Id);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.NemesisAvenged, region, -1, -1, winner.Faction, winner.Id, loser.Id));
        }

        if (loser.Nemesis == winner.Id)
        {
            AddStress(loser, 10);
        }
        else if (loser.Nemesis < 0 && loser.LastBeatenBy == winner.Id)
        {
            loser.Nemesis = winner.Id;
            loser.ChangeRelation(winner.Id, NemesisRelation);
            Record(loser, DeedKind.SworeNemesis, winner.Id);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.NemesisSworn, region, -1, -1, loser.Faction, loser.Id, winner.Id));
        }

        loser.LastBeatenBy = winner.Id;
    }

    /// <summary>A feud whose nemesis has died ends: relief, and a little emptiness.</summary>
    private void NemesisDaily()
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.Nemesis < 0)
            {
                continue;
            }

            Character? foe = CharacterById(person.Nemesis);
            if (!person.IsAlive)
            {
                person.Nemesis = -1;
                continue;
            }

            if (foe is null || !foe.IsAlive)
            {
                person.Nemesis = -1;
                AddStress(person, -15);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.NemesisGone, LocationOf(person), -1, -1, person.Faction, person.Id, foe?.Id ?? -1));
            }
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteNemesisHash(StateHasher hasher)
    {
        hasher.Add(_people.Count);
        for (int i = 0; i < _people.Count; i++)
        {
            hasher.Add(_people[i].Nemesis);
            hasher.Add(_people[i].LastBeatenBy);
        }
    }

    private void SaveNemesis(SimWriter writer)
    {
        writer.WriteInt32(_people.Count);
        for (int i = 0; i < _people.Count; i++)
        {
            writer.WriteInt32(_people[i].Nemesis);
            writer.WriteInt32(_people[i].LastBeatenBy);
        }
    }

    private void LoadNemesis(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count != _people.Count)
        {
            throw new InvalidDataException($"Snapshot has feuds for {count} people, the world has {_people.Count}.");
        }

        for (int i = 0; i < count; i++)
        {
            _people[i].Nemesis = reader.ReadInt32();
            _people[i].LastBeatenBy = reader.ReadInt32();
        }
    }
}
