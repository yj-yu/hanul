using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Officers (부관): court members who ride to war at a general's side. Those bound to the general (spouse, sworn kin,
/// blood, a lover, a mentor, an old comrade or a close friend) volunteer when the general's court is at war and the army
/// stands where they are; a played court or hero can call or send away anyone willing. Officers strengthen the general
/// in battle, share the victory and the danger of a rout, and come home with memories of the fight that bind them
/// closer. Their state lives in their <see cref="Soul"/> (army and day joined).
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Officers an army can carry beside its general.</summary>
    public const int MaxOfficers = 3;

    /// <summary>Feeling for the general at which a court member volunteers without a bond.</summary>
    public const int VolunteerOpinion = 35;

    /// <summary>Regions a volunteer will ride, inside their court's own land, to join a general.</summary>
    public const int VolunteerReach = 3;

    /// <summary>Lowest feeling for the general with which a court member answers a call at all.</summary>
    public const int WillingOpinion = 0;

    /// <summary>In a hundred: an officer of a routed army falls, or (next band) is taken.</summary>
    public const int OfficerFallOdds = 8;

    public const int OfficerCaptureOdds = 20;

    /// <summary>The officers riding with the army, by id.</summary>
    public List<Character> OfficersOf(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        var officers = new List<Character>();
        for (int i = 0; i < _souls.Count && i < _people.Count; i++)
        {
            if (_souls[i].Officer == army.Id && _people[i].IsAlive)
            {
                officers.Add(_people[i]);
            }
        }

        return officers;
    }

    /// <summary>The army the person rides in as an officer, or null.</summary>
    public Army? OfficerArmyOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return SoulOf(person.Id) is { Officer: >= 0 } soul ? ArmyById(soul.Officer) : null;
    }

    public bool IsOfficer(Character person) => SoulOf(person.Id) is { Officer: >= 0 };

    /// <summary>
    /// Why <paramref name="person"/> cannot ride as an officer of <paramref name="army"/> now, or null when they can:
    /// "general" (no living general), "self", "court" (not of the army's court), "busy" (leads, governs, rules, rides
    /// with a hero, is held or is a played hero), "young", "away", "full", "already" or "unwilling".
    /// </summary>
    public string? OfficerObstacle(Army army, Character person, bool volunteering = false)
    {
        ArgumentNullException.ThrowIfNull(army);
        ArgumentNullException.ThrowIfNull(person);
        if (!army.IsAlive || army.Militia || army.Free || CharacterById(army.General) is not { IsAlive: true } general)
        {
            return "general";
        }

        if (person.Id == general.Id)
        {
            return "self";
        }

        if (SoulOf(person.Id) is { Officer: >= 0 } soul)
        {
            return soul.Officer == army.Id ? "already" : "busy";
        }

        if (!person.IsAlive || person.Faction < 0 || person.Faction != army.Faction)
        {
            return "court";
        }

        if (person.Post is not (CharacterPost.Courtier or CharacterPost.General) || person.Army >= 0 || person.Governs >= 0
            || person.Follows >= 0 || person.HeldBy >= 0 || person.TravelTo >= 0 || IsHero(person.Id) || IsJailed(person))
        {
            return "busy";
        }

        if (!person.IsAdultAt(Day, DaysPerYear))
        {
            return "young";
        }

        int where = LocationOf(person);
        int camp = RegionOf(army);
        if (where != camp && !(volunteering && camp >= 0 && where >= 0 && _regions[camp].Owner == army.Faction && Hops(where, camp) is >= 0 and <= VolunteerReach))
        {
            return "away";
        }

        if (OfficerCount(army) >= MaxOfficers)
        {
            return "full";
        }

        int opinion = OpinionOf(person, general);
        if (volunteering ? !Bound(person, general) && opinion < VolunteerOpinion : opinion < WillingOpinion && !Bound(person, general))
        {
            return "unwilling";
        }

        return null;
    }

    private int OfficerCount(Army army)
    {
        int count = 0;
        for (int i = 0; i < _souls.Count; i++)
        {
            if (_souls[i].Officer == army.Id && i < _people.Count && _people[i].IsAlive)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>A bond that makes someone ride to war for another without being asked.</summary>
    private bool Bound(Character person, Character general) =>
        BondOf(person, general) is BondKind.Spouse or BondKind.Sworn or BondKind.Kin or BondKind.Lover or BondKind.Mentor or BondKind.Comrade or BondKind.Friend;

    /// <summary>
    /// What the officers add to their general: hit points and attack by their valour, defence by their command, and
    /// a little more for each one bound to the general by oath or marriage; capped like the hero's company.
    /// </summary>
    public (int HpPercent, int AttackPercent, int Defense) OfficerBonus(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        int valour = 0;
        int command = 0;
        int bound = 0;
        Character? general = CharacterById(army.General);
        for (int i = 0; i < _souls.Count && i < _people.Count; i++)
        {
            Character person = _people[i];
            if (_souls[i].Officer != army.Id || !person.IsAlive)
            {
                continue;
            }

            valour += EffectiveAbility(person, Ability.Valour);
            command += EffectiveAbility(person, Ability.Command);
            if (general is not null && (person.Spouse == general.Id || person.IsSwornTo(general.Id)))
            {
                bound++;
            }
        }

        return (Math.Min(24, valour / 10), Math.Min(20, valour / 14 + bound * 3), Math.Min(4, command / 60));
    }

    private void JoinAsOfficer(Army army, Character person, Character general, bool called)
    {
        Soul soul = _souls[person.Id];
        if (soul.Aim >= 0)
        {
            soul.ClearAim();
        }

        soul.Officer = army.Id;
        soul.OfficerSince = Day;
        person.Region = RegionOf(army);
        soul.Remember(new Memory(Day, MemoryKind.RodeWith, general.Id, person.Region, called ? 1 : 0));
        if (SoulOf(general.Id) is { } generalSoul)
        {
            generalSoul.Remember(new Memory(Day, MemoryKind.RodeWith, person.Id, person.Region, called ? 1 : 0));
        }

        person.ChangeRelation(general.Id, 3);
        general.ChangeRelation(person.Id, 3);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.OfficerJoined, person.Region, army.Id, -1, army.Faction, person.Id, general.Id, Value: called ? 1 : 0));
    }

    /// <summary>Lets an officer go: they stay where the army stands (or ride home when it is gone).</summary>
    private void ReleaseOfficer(Character person, OfficerParting why)
    {
        Soul soul = _souls[person.Id];
        int armyId = soul.Officer;
        if (armyId < 0)
        {
            return;
        }

        soul.Officer = -1;
        Army? army = ArmyById(armyId);
        if (army is not null && army.IsAlive)
        {
            person.Region = RegionOf(army);
        }
        else if (person.IsAlive && person.HeldBy < 0 && ValidFaction(person.Faction) && CapitalOf(person.Faction) is var home and >= 0)
        {
            person.Region = home;
        }

        soul.RestUntil = Math.Max(soul.RestUntil, Day + 3);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.OfficerLeft, Math.Max(0, person.Region), armyId, -1, person.Faction, person.Id, army?.General ?? -1, Value: (int)why));
    }

    /// <summary>Every tick: officers stay with their army, and are let go the moment they can no longer ride with it.</summary>
    private void OfficersStep()
    {
        for (int i = 0; i < _souls.Count && i < _people.Count; i++)
        {
            Soul soul = _souls[i];
            if (soul.Officer < 0)
            {
                continue;
            }

            Character person = _people[i];
            Army? army = ArmyById(soul.Officer);
            OfficerParting? why = null;
            if (!person.IsAlive || person.HeldBy >= 0 || person.Post == CharacterPost.Prisoner)
            {
                why = OfficerParting.Lost;
            }
            else if (army is null || !army.IsAlive || CharacterById(army.General) is not { IsAlive: true })
            {
                why = OfficerParting.ArmyGone;
            }
            else if (person.Faction != army.Faction || person.Army >= 0 || person.Governs >= 0 || person.Follows >= 0 || IsHero(person.Id)
                || person.Post is not (CharacterPost.Courtier or CharacterPost.General))
            {
                why = OfficerParting.Called;
            }

            if (why is { } parting)
            {
                ReleaseOfficer(person, parting);
                continue;
            }

            person.Region = RegionOf(army!);
            person.TravelTo = -1;
        }
    }

    /// <summary>Each morning: when a court is at war, those bound to one of its generals ride out to join them.</summary>
    private void OfficersDaily()
    {
        for (int i = 0; i < _souls.Count && i < _people.Count; i++)
        {
            Soul soul = _souls[i];
            if (soul.Officer < 0 || ArmyById(soul.Officer) is not { IsAlive: true } army || !ValidFaction(army.Faction))
            {
                continue;
            }

            // A long peace sends the officers home to court.
            if (!AtWarWithAnyone(army.Faction) && Day - soul.OfficerSince >= 10 && army.State != ArmyState.InBattle)
            {
                ReleaseOfficer(_people[i], OfficerParting.Peace);
            }
        }

        for (int a = 0; a < _armies.Count; a++)
        {
            Army army = _armies[a];
            if (!army.IsAlive || army.Militia || army.Free || army.State == ArmyState.InBattle || !ValidFaction(army.Faction)
                || !AtWarWithAnyone(army.Faction) || CharacterById(army.General) is not { IsAlive: true } general)
            {
                continue;
            }

            int here = RegionOf(army);
            if (here < 0)
            {
                continue;
            }

            // Only a successful volunteer changes this company's roster during
            // the pass. Keep the same candidate and roll order without counting
            // every living officer again for each person in the world.
            int vacancies = MaxOfficers - OfficerCount(army);
            for (int i = 0; i < _people.Count && vacancies > 0; i++)
            {
                Character person = _people[i];
                if (person.Faction != army.Faction || person.Region < 0 || Hops(person.Region, here) is < 0 or > VolunteerReach
                    || OfficerObstacle(army, person, volunteering: true) is not null)
                {
                    continue;
                }

                int odds = 30 + (person.HasTrait(CharacterTrait.Brave) ? 20 : 0) + (person.HasTrait(CharacterTrait.Ambitious) ? 10 : 0)
                    - (person.HasTrait(CharacterTrait.Cautious) ? 15 : 0) + (person.HasTrait(CharacterTrait.Loyal) ? 10 : 0)
                    + (SoulOf(person.Id)?.FacetOf(Facet.Courage) ?? 0) / 5 + (SoulOf(person.Id)?.FacetOf(Facet.Honor) ?? 0) / 10;
                if (_soulRandom.NextInt(100) < odds)
                {
                    JoinAsOfficer(army, person, general, called: false);
                    vacancies--;
                }
            }
        }
    }

    private void CallOfficer(CallOfficerCommand command)
    {
        Army? army = CommandedArmy(command.ArmyId, command.PlayerId);
        Character? person = CharacterById(command.CharacterId);
        if (army is null || person is null || CharacterById(army.General) is not { } general)
        {
            return;
        }

        EnsureSouls();
        if (command.Dismiss)
        {
            if (SoulOf(person.Id) is { } soul && soul.Officer == army.Id)
            {
                ReleaseOfficer(person, OfficerParting.Dismissed);
            }

            return;
        }

        if (OfficerObstacle(army, person) is null)
        {
            JoinAsOfficer(army, person, general, called: true);
        }
    }

    /// <summary>
    /// Officers share the battle: they count it, remember fighting beside their general and each other (which binds them
    /// closer), share the renown and spoils of a victory, and when their army is routed some fall and some are taken.
    /// </summary>
    private void OfficersAfterBattle(Army a, Army b, Army? winner, Army? loser, int region)
    {
        if (_souls.Count == 0)
        {
            return;
        }

        foreach (Army army in new[] { a, b })
        {
            List<Character> officers = OfficersOf(army);
            if (officers.Count == 0)
            {
                continue;
            }

            Character? general = CharacterById(army.General);
            bool won = winner is not null && winner.Id == army.Id;
            bool routed = loser is not null && loser.Id == army.Id && !army.IsAlive;
            int value = won ? 1 : 0;
            foreach (Character officer in officers)
            {
                officer.Battles++;
                Soul soul = _souls[officer.Id];
                if (general is not null)
                {
                    RememberFightingBeside(officer, general, region, won);
                    officer.ChangeRelation(general.Id, won ? 4 : 2);
                    general.ChangeRelation(officer.Id, won ? 4 : 2);
                }

                foreach (Character other in officers)
                {
                    if (other.Id != officer.Id)
                    {
                        soul.Remember(new Memory(Day, MemoryKind.FoughtBeside, other.Id, region, value));
                        officer.ChangeRelation(other.Id, won ? 3 : 2);
                    }
                }

                if (won)
                {
                    officer.Fame += 3;
                    officer.Silver += VictorySpoils / 4;
                    Record(officer, DeedKind.Victory, region);
                    AddStress(officer, -3);
                }
                else if (loser is not null && loser.Id == army.Id)
                {
                    Record(officer, DeedKind.Defeat, region);
                    AddStress(officer, 6);
                }
            }

            if (!routed)
            {
                continue;
            }

            int captor = winner is null ? -1 : SideOf(winner);
            foreach (Character officer in officers)
            {
                if (!officer.IsAlive)
                {
                    continue;
                }

                int roll = _soulRandom.NextInt(100);
                if (roll < OfficerFallOdds)
                {
                    ReleaseOfficer(officer, OfficerParting.Lost);
                    Die(officer, Day, CampaignEventKind.CharacterFell, officer.Faction, army.Id);
                }
                else if (roll < OfficerFallOdds + OfficerCaptureOdds && ValidFaction(captor))
                {
                    ReleaseOfficer(officer, OfficerParting.Lost);
                    Capture(officer, captor, region);
                }
                else
                {
                    ReleaseOfficer(officer, OfficerParting.ArmyGone);
                }
            }
        }
    }
}

/// <summary>Why an officer stopped riding with an army.</summary>
public enum OfficerParting
{
    /// <summary>The army or its general is gone.</summary>
    ArmyGone,

    /// <summary>Fell or was taken.</summary>
    Lost,

    /// <summary>The court gave them another post, or they left it.</summary>
    Called,

    /// <summary>Peace came and they went home.</summary>
    Peace,

    /// <summary>The general sent them away.</summary>
    Dismissed,
}
