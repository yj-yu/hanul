using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>The last day an army's general read a war proclamation.</summary>
public sealed record ProclamationDay(int Army, int Day);

/// <summary>
/// 격문: while the hero's court is at war, a played hero leading an army (resting or marching, not in battle) may read
/// a war proclamation once every <see cref="ProclaimEvery"/> days. It puts heart into the soldiers (its own lift plus a
/// twentieth of the general's charm, never past full morale) and, in a town the court holds, draws a few volunteers
/// (never past the town's recruit cap); the scribes and criers cost silver. It is weaker than a camp game but works on
/// the march, so it is the way to steady an army between battles of a long campaign.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between proclamations in one army.</summary>
    public const int ProclaimEvery = 12;

    /// <summary>Fame a proclamation adds to the general.</summary>
    public const int ProclaimFame = 1;

    private readonly List<ProclamationDay> _proclamationDays = new();
    private ProclamationDef[]? _proclamationDefs;

    /// <summary>The war proclamations, in content id order.</summary>
    public IReadOnlyList<ProclamationDef> ProclamationDefs => _proclamationDefs ??= Content.Proclamations.ToArray();

    /// <summary>The last proclamation of every army that has read one, by army id.</summary>
    public IReadOnlyList<ProclamationDay> ProclamationDays => _proclamationDays;

    /// <summary>The proclamations the army's general may read (indices into <see cref="ProclamationDefs"/>).</summary>
    public IReadOnlyList<int> ProclamationsFor(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        var found = new List<int>();
        for (int i = 0; i < ProclamationDefs.Count; i++)
        {
            if (ProclamationDefs[i].Cultures.Count == 0 || ProclamationDefs[i].Cultures.Contains(army.Culture))
            {
                found.Add(i);
            }
        }

        return found;
    }

    /// <summary>Day the army last heard a proclamation, or -1.</summary>
    public int LastProclamationOf(int army)
    {
        for (int i = 0; i < _proclamationDays.Count; i++)
        {
            if (_proclamationDays[i].Army == army)
            {
                return _proclamationDays[i].Day;
            }
        }

        return -1;
    }

    /// <summary>The morale proclamation <paramref name="proclamation"/> would put into the hero's army.</summary>
    public int ProclamationLift(Character hero, int proclamation)
    {
        ArgumentNullException.ThrowIfNull(hero);
        return ProclamationDefs[proclamation].Morale + (EffectiveAbility(hero, Ability.Charm) / 20);
    }

    /// <summary>
    /// Why the hero cannot read proclamation <paramref name="proclamation"/> now ("dead", "army", "battle", "peace",
    /// "text", "soon", "silver"), or null when they can.
    /// </summary>
    public string? ProclaimObstacle(Character hero, int proclamation)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        if (ArmyLedBy(hero.Id) is not { } army)
        {
            return "army";
        }

        if (army.State == ArmyState.InBattle)
        {
            return "battle";
        }

        if (army.Faction < 0 || !AtWarWithAnyone(army.Faction))
        {
            return "peace";
        }

        if (proclamation < 0 || proclamation >= ProclamationDefs.Count || !ProclamationsFor(army).Contains(proclamation))
        {
            return "text";
        }

        int last = LastProclamationOf(army.Id);
        if (last >= 0 && Day - last < ProclaimEvery)
        {
            return "soon";
        }

        return hero.Silver < ProclamationDefs[proclamation].Cost ? "silver" : null;
    }

    private void ProclaimCommanded(ProclaimCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && ProclaimObstacle(hero, command.Proclamation) is null)
        {
            Proclaim(hero, command.Proclamation);
        }
    }

    /// <summary>The hero reads the proclamation to the army they lead (call only when <see cref="ProclaimObstacle"/> is null).</summary>
    internal void Proclaim(Character hero, int proclamation)
    {
        Army army = ArmyLedBy(hero.Id)!;
        ProclamationDef def = ProclamationDefs[proclamation];
        hero.Silver -= def.Cost;
        hero.Fame += ProclaimFame;
        Fix64 before = army.Morale;
        army.Morale = Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + Fix64.FromInt(ProclamationLift(hero, proclamation)));
        int region = army.Node;
        int volunteers = 0;
        if (region >= 0 && region < _regions.Length && _regions[region].Owner == army.Faction && def.Recruits > 0)
        {
            int cap = Math.Max(_regions[region].Recruits, RecruitCap(region));
            volunteers = Math.Min(def.Recruits, cap - _regions[region].Recruits);
            _regions[region].Recruits += volunteers;
        }

        int at = _proclamationDays.FindIndex(p => p.Army == army.Id);
        if (at >= 0)
        {
            _proclamationDays[at] = new ProclamationDay(army.Id, Day);
        }
        else
        {
            _proclamationDays.Add(new ProclamationDay(army.Id, Day));
            _proclamationDays.Sort((a, b) => a.Army.CompareTo(b.Army));
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ProclamationRead, region, army.Id, volunteers, army.Faction, hero.Id,
            Value: proclamation, Amount: (army.Morale - before).FloorToInt()));
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteProclamationHash(StateHasher hasher)
    {
        hasher.Add(_proclamationDays.Count);
        for (int i = 0; i < _proclamationDays.Count; i++)
        {
            hasher.Add(_proclamationDays[i].Army);
            hasher.Add(_proclamationDays[i].Day);
        }
    }

    private void SaveProclamations(SimWriter writer)
    {
        writer.WriteInt32(_proclamationDays.Count);
        for (int i = 0; i < _proclamationDays.Count; i++)
        {
            writer.WriteInt32(_proclamationDays[i].Army);
            writer.WriteInt32(_proclamationDays[i].Day);
        }
    }

    private void LoadProclamations(SimReader reader)
    {
        _proclamationDays.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int army = reader.ReadInt32();
            int day = reader.ReadInt32();
            _proclamationDays.Add(new ProclamationDay(army, day));
        }
    }
}
