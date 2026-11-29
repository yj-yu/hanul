using Hanul.Sim.Campaign.People;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Scars and battle marks: a decisive battle may leave either general with a lasting wound, and a long career earns
/// honours (veteran, unbeaten, hardened, champion) that raise an ability once and change later battles.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Percent chance the beaten general is wounded for good.</summary>
    public const int LoserScarChance = 10;

    /// <summary>Percent chance the winning general is wounded for good.</summary>
    public const int WinnerScarChance = 3;

    /// <summary>Extra percent for a brave general, who rides in the front rank.</summary>
    public const int BraveScarChance = 4;

    public const int VeteranBattles = 10;

    public const int UnbeatenStreak = 5;

    public const int HardenedScars = 2;

    private static readonly Scar[] ScarOrder = { Scar.LostEye, Scar.Lame, Scar.MaimedHand, Scar.FaceScar };

    /// <summary>Counts the streaks, may wound either general and hands out the marks a career has earned.</summary>
    private void BattleScars(Character? winner, Character? loser, int region)
    {
        Feud(winner, loser, region);
        if (winner is not null && winner.IsAlive)
        {
            winner.WinStreak++;
            MaybeScar(winner, WinnerScarChance, region);
            CheckMarks(winner, region);
        }

        if (loser is not null && loser.IsAlive)
        {
            loser.WinStreak = 0;
            if (loser.Has(BattleMark.Veteran))
            {
                AddStress(loser, -4);
            }

            MaybeScar(loser, LoserScarChance, region);
            CheckMarks(loser, region);
        }
    }

    /// <summary>Rolls for a lasting wound at <paramref name="chance"/> percent; one roll for whether, one for which.</summary>
    internal bool MaybeScar(Character person, int chance, int region)
    {
        if (person.HasTrait(CharacterTrait.Brave))
        {
            chance += BraveScarChance;
        }

        if (person.Has(BattleMark.Hardened))
        {
            chance /= 2;
        }

        if (Random.NextInt(100) >= chance)
        {
            return false;
        }

        var open = new List<Scar>(ScarOrder.Length);
        for (int i = 0; i < ScarOrder.Length; i++)
        {
            if (!person.Has(ScarOrder[i]))
            {
                open.Add(ScarOrder[i]);
            }
        }

        if (open.Count == 0)
        {
            return false;
        }

        Scar scar = open[Random.NextInt(open.Count)];
        person.Scars |= scar;
        switch (scar)
        {
            case Scar.LostEye:
                person.Raise(Ability.Valour, -4);
                break;
            case Scar.Lame:
                person.Raise(Ability.Valour, -6);
                break;
            case Scar.MaimedHand:
                person.Raise(Ability.Valour, -3);
                person.Raise(Ability.Command, -1);
                break;
            case Scar.FaceScar:
                person.Raise(Ability.Charm, -3);
                person.Fame += 5;
                break;
        }

        AddStress(person, 10);
        Record(person, DeedKind.Scarred, (int)scar);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Scarred, region, -1, -1, person.Faction, person.Id, Value: (int)scar));
        return true;
    }

    /// <summary>Hands out every mark the person's record now earns and has not earned yet.</summary>
    internal void CheckMarks(Character person, int region)
    {
        if (person.Battles >= VeteranBattles)
        {
            GrantMark(person, BattleMark.Veteran, region);
        }

        if (person.WinStreak >= UnbeatenStreak)
        {
            GrantMark(person, BattleMark.Unbeaten, region);
        }

        if (ScarCount(person.Scars) >= HardenedScars)
        {
            GrantMark(person, BattleMark.Hardened, region);
        }
    }

    internal void GrantMark(Character person, BattleMark mark, int region)
    {
        if (person.Has(mark))
        {
            return;
        }

        person.Marks |= mark;
        switch (mark)
        {
            case BattleMark.Veteran:
                person.Raise(Ability.Command, 3);
                break;
            case BattleMark.Unbeaten:
                person.Raise(Ability.Valour, 2);
                person.Fame += 10;
                break;
            case BattleMark.Champion:
                person.Raise(Ability.Charm, 2);
                break;
        }

        Record(person, DeedKind.EarnedMark, (int)mark);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MarkEarned, region, -1, -1, person.Faction, person.Id, Value: (int)mark));
    }

    public static int ScarCount(Scar scars)
    {
        int n = 0;
        for (int bits = (int)scars; bits != 0; bits &= bits - 1)
        {
            n++;
        }

        return n;
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteScarHash(StateHasher hasher)
    {
        hasher.Add(_people.Count);
        for (int i = 0; i < _people.Count; i++)
        {
            hasher.Add((int)_people[i].Scars);
            hasher.Add((int)_people[i].Marks);
            hasher.Add(_people[i].WinStreak);
        }

        WriteTournamentHash(hasher);
    }

    private void SaveScars(SimWriter writer)
    {
        writer.WriteInt32(_people.Count);
        for (int i = 0; i < _people.Count; i++)
        {
            writer.WriteInt32((int)_people[i].Scars);
            writer.WriteInt32((int)_people[i].Marks);
            writer.WriteInt32(_people[i].WinStreak);
        }

        SaveTournament(writer);
    }

    private void LoadScars(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count != _people.Count)
        {
            throw new InvalidDataException($"Snapshot has scars for {count} people, the world has {_people.Count}.");
        }

        for (int i = 0; i < count; i++)
        {
            _people[i].Scars = (Scar)reader.ReadInt32();
            _people[i].Marks = (BattleMark)reader.ReadInt32();
            _people[i].WinStreak = reader.ReadInt32();
        }

        LoadTournament(reader);
    }
}
