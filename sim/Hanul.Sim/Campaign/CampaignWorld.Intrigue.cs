using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Intrigue at court: plots (murder, seduction, swaying, forged claims, spy networks) and the spymasters who run and
/// foil them, the secrets people keep and the hooks others gain on them, the stress of acting against one's nature,
/// claims and the wars fought to press them, the factions that rise inside a court, the legacies a house buys with its
/// renown and the court events that ask people to choose. Every piece is plain state the world hashes and saves.
/// </summary>
public sealed partial class CampaignWorld
{
    public const int MaxSchemesPerPerson = 2;
    public const int MaxSchemeAgents = 3;
    public const int SchemeDone = 100;

    /// <summary>Stress a person takes on for acting against their nature.</summary>
    public const int AgainstNatureStress = 20;

    public const int MaxStress = 100;

    /// <summary>Years a court remembers a lost region as its own.</summary>
    public const int AncestralClaimYears = 8;

    /// <summary>Days a ruler has to answer a faction's demand before it counts as refused.</summary>
    public const int FactionAnswerDays = 5;

    /// <summary>A faction's discontent only rises while it holds at least this share (percent) of the court's strength.</summary>
    public const int FactionPressurePercent = 35;

    /// <summary>One court in this many has an event on a given day.</summary>
    public const int CourtEventOdds = 12;

    /// <summary>Days an event waits for its player before the person's nature decides.</summary>
    public const int CourtEventDays = 6;

    /// <summary>A member of the court plots on their own about once in this many days, when their nature leads them to.</summary>
    public const int NpcSchemeOdds = 240;

    private readonly List<Scheme> _schemes = new();
    private readonly List<Secret> _secrets = new();
    private readonly List<Hook> _hooks = new();
    private readonly List<Claim> _claims = new();
    private readonly List<ClaimWar> _claimWars = new();
    private readonly List<CourtFaction> _courtFactions = new();
    private readonly List<PendingCourtEvent> _pendingCourtEvents = new();
    private int[] _spymasters = Array.Empty<int>();

    /// <summary>[a * factions + b]: the day a's network in b's court falls apart, 0 when there is none.</summary>
    private int[] _networkUntil = Array.Empty<int>();
    private int _nextSchemeId;
    private int _nextSecretId;
    private int _nextCourtFactionId;
    private int _nextCourtEventId;
    private List<CourtEventDef>? _eventDefs;

    public IReadOnlyList<Scheme> Schemes => _schemes;

    /// <summary>Secrets not yet out, oldest first.</summary>
    public IReadOnlyList<Secret> Secrets => _secrets;

    public IReadOnlyList<Hook> Hooks => _hooks;

    public IReadOnlyList<Claim> Claims => _claims;

    public IReadOnlyList<ClaimWar> ClaimWars => _claimWars;

    public IReadOnlyList<CourtFaction> CourtFactions => _courtFactions;

    public IReadOnlyList<PendingCourtEvent> PendingCourtEvents => _pendingCourtEvents;

    /// <summary>The court events of the loaded content, in id order; a <see cref="CampaignEventKind.CourtEventChosen"/> names one by its index here.</summary>
    public IReadOnlyList<CourtEventDef> CourtEventDefs => _eventDefs ??= _content.CourtEvents.ToList();

    // ---------------------------------------------------------------- queries

    /// <summary>The court's spymaster, or null when it has none fit to serve.</summary>
    public Character? SpymasterOf(int faction)
    {
        if (!ValidFaction(faction))
        {
            return null;
        }

        EnsureIntrigueTables();
        Character? spymaster = CharacterById(_spymasters[faction]);
        return spymaster is not null && spymaster.IsAlive && spymaster.Faction == faction && AdultPost(spymaster.Post) && spymaster.Post != CharacterPost.Ruler
            ? spymaster
            : null;
    }

    /// <summary>Whether court a has a network of agents in court b today.</summary>
    public bool HasNetwork(int a, int b)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b)
        {
            return false;
        }

        EnsureIntrigueTables();
        return _networkUntil[a * _factions.Length + b] > Day;
    }

    public int NetworkUntil(int a, int b)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b)
        {
            return 0;
        }

        EnsureIntrigueTables();
        return _networkUntil[a * _factions.Length + b];
    }

    public Scheme? SchemeById(int id)
    {
        for (int i = 0; i < _schemes.Count; i++)
        {
            if (_schemes[i].Id == id)
            {
                return _schemes[i];
            }
        }

        return null;
    }

    public Secret? SecretById(int id)
    {
        for (int i = 0; i < _secrets.Count; i++)
        {
            if (_secrets[i].Id == id)
            {
                return _secrets[i];
            }
        }

        return null;
    }

    public CourtFaction? CourtFactionById(int id)
    {
        for (int i = 0; i < _courtFactions.Count; i++)
        {
            if (_courtFactions[i].Id == id)
            {
                return _courtFactions[i];
            }
        }

        return null;
    }

    public PendingCourtEvent? PendingCourtEventById(int id)
    {
        for (int i = 0; i < _pendingCourtEvents.Count; i++)
        {
            if (_pendingCourtEvents[i].Id == id)
            {
                return _pendingCourtEvents[i];
            }
        }

        return null;
    }

    /// <summary>The faction inside a court that the person belongs to, or null.</summary>
    public CourtFaction? CourtFactionOf(int person)
    {
        for (int i = 0; i < _courtFactions.Count; i++)
        {
            if (_courtFactions[i].Has(person))
            {
                return _courtFactions[i];
            }
        }

        return null;
    }

    public Hook? HookOn(int holder, int target)
    {
        for (int i = 0; i < _hooks.Count; i++)
        {
            if (_hooks[i].Holder == holder && _hooks[i].Target == target)
            {
                return _hooks[i];
            }
        }

        return null;
    }

    public int SchemesOf(int owner)
    {
        int count = 0;
        for (int i = 0; i < _schemes.Count; i++)
        {
            if (_schemes[i].Owner == owner)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Steps the person's house has taken on a legacy track; 0 for the houseless.</summary>
    public int LegacyOf(Character person, LegacyTrack track) => HouseOf(person)?.Legacy(track) ?? 0;

    /// <summary>Why the person may not start the plot, or null when they may.</summary>
    public string? SchemeObstacle(Character owner, SchemeKind kind, int target, int region = -1)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (!owner.IsAlive || (!AdultPost(owner.Post) && owner.Post != CharacterPost.Captain))
        {
            return "unable";
        }

        if (SchemesOf(owner.Id) >= MaxSchemesPerPerson)
        {
            return "busy";
        }

        for (int i = 0; i < _schemes.Count; i++)
        {
            if (_schemes[i].Owner == owner.Id && _schemes[i].Kind == kind && _schemes[i].Target == target)
            {
                return "already";
            }
        }

        if (kind == SchemeKind.Network)
        {
            if (!ValidFaction(owner.Faction) || !ValidFaction(target) || target == owner.Faction)
            {
                return "target";
            }

            return NetworkUntil(owner.Faction, target) > Day + DaysPerYear / 2 ? "already" : null;
        }

        if (kind == SchemeKind.Fabricate)
        {
            if (region < 0 || region >= _regions.Length)
            {
                return "target";
            }

            int holder = _regions[region].Owner;
            if (!ValidFaction(holder) || holder == owner.Faction)
            {
                return "target";
            }

            return HasRegionClaim(owner.Id, region) ? "already" : null;
        }

        Character? victim = CharacterById(target);
        if (victim is null || !victim.IsAlive || victim.Id == owner.Id || victim.Post == CharacterPost.Child || victim.Post == CharacterPost.Prisoner)
        {
            return "target";
        }

        if (kind == SchemeKind.Seduce && (victim.Id == owner.Spouse || AreKin(owner, victim)))
        {
            return "target";
        }

        if (kind == SchemeKind.Seduce && owner.RelationWith(victim.Id) >= 60 && victim.RelationWith(owner.Id) >= 60)
        {
            return "already";
        }

        return null;
    }

    /// <summary>The plotter's strength: their own skill, their house's craft, their court's spymaster and the agents they win.</summary>
    public int SchemePower(Scheme scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        Character? owner = CharacterById(scheme.Owner);
        if (owner is null)
        {
            return 0;
        }

        int power = scheme.Kind switch
        {
            SchemeKind.Murder => (owner.Wisdom * 2 + owner.Valour) / 3,
            SchemeKind.Seduce => owner.Charm,
            SchemeKind.Sway => (owner.Charm * 2 + owner.Wisdom) / 3,
            SchemeKind.Fabricate => owner.Wisdom,
            _ => (owner.Wisdom + owner.Charm) / 2,
        };
        power += 8 * LegacyOf(owner, LegacyTrack.Intrigue);
        Character? spymaster = SpymasterOf(owner.Faction);
        if (spymaster is not null && spymaster.Id != owner.Id)
        {
            power += spymaster.Wisdom / 4;
        }

        if (spymaster is not null && spymaster.Id == owner.Id)
        {
            power += 5;
        }

        int targetCourt = TargetCourt(scheme);
        if (ValidFaction(owner.Faction) && HasNetwork(owner.Faction, targetCourt))
        {
            power += 10;
        }

        if (owner.HasTrait(CharacterTrait.Charming) && scheme.Kind is SchemeKind.Seduce or SchemeKind.Sway)
        {
            power += 10;
        }

        if (owner.HasTrait(CharacterTrait.Cruel) && scheme.Kind == SchemeKind.Murder)
        {
            power += 5;
        }

        return power + 6 * SchemeAgents(scheme);
    }

    /// <summary>What stands against the plot: the target's wits, guards and suspicion, or the watchfulness of a court.</summary>
    public int SchemeResistance(Scheme scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        Character? owner = CharacterById(scheme.Owner);
        if (scheme.Kind == SchemeKind.Network)
        {
            Character? watcher = SpymasterOf(scheme.Target);
            Character? lord = RulerOf(scheme.Target);
            return 30 + (watcher?.Wisdom ?? 0) / 2 + (lord is null ? 0 : 8 * LegacyOf(lord, LegacyTrack.Intrigue));
        }

        if (scheme.Kind == SchemeKind.Fabricate)
        {
            int holder = scheme.Region >= 0 ? _regions[scheme.Region].Owner : -1;
            return 30 + (SpymasterOf(holder)?.Wisdom ?? 0) / 3;
        }

        Character? target = CharacterById(scheme.Target);
        if (target is null)
        {
            return 0;
        }

        int likes = owner is null ? 0 : target.RelationWith(owner.Id);
        int resistance;
        switch (scheme.Kind)
        {
            case SchemeKind.Murder:
                resistance = target.Wisdom + 8 * LegacyOf(target, LegacyTrack.Intrigue) + (SpymasterOf(target.Faction)?.Wisdom ?? 0) / 3;
                resistance += target.Has(Affliction.Paranoia) ? 15 : 0;
                resistance += target.Post == CharacterPost.Ruler ? 15 : target.Army >= 0 ? 10 : 0;
                break;
            case SchemeKind.Seduce:
                resistance = target.Wisdom / 2 + (target.Spouse >= 0 ? 20 : 0) - likes / 2;
                resistance += target.HasTrait(CharacterTrait.Pious) ? 15 : 0;
                resistance += target.HasTrait(CharacterTrait.Loyal) && target.Spouse >= 0 ? 10 : 0;
                break;
            default:
                resistance = 20 + target.Wisdom / 3 - likes / 3 + (target.HasTrait(CharacterTrait.Stubborn) ? 20 : 0);
                break;
        }

        return Math.Max(0, resistance);
    }

    /// <summary>Percent chance the plot works when it is sprung.</summary>
    public int SchemeOdds(Scheme scheme)
    {
        int baseline = scheme.Kind == SchemeKind.Murder ? 40 : 50;
        return Math.Clamp(baseline + (SchemePower(scheme) - SchemeResistance(scheme)) / 2, 5, 95);
    }

    /// <summary>Per mille chance each day that the plot is found out.</summary>
    public int SchemeDiscovery(Scheme scheme)
    {
        if (scheme.Kind == SchemeKind.Sway || (scheme.Kind == SchemeKind.Seduce && CharacterById(scheme.Target)?.Spouse < 0))
        {
            return 0;
        }

        return Math.Clamp(6 + (SchemeResistance(scheme) - SchemePower(scheme)) / 4, 2, 30);
    }

    /// <summary>Members of the target's court who help the plot: they hate the target or love the plotter.</summary>
    public int SchemeAgents(Scheme scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        if (scheme.Kind is SchemeKind.Fabricate or SchemeKind.Network)
        {
            return 0;
        }

        Character? target = CharacterById(scheme.Target);
        if (target is null || !ValidFaction(target.Faction))
        {
            return 0;
        }

        int agents = 0;
        for (int i = 0; i < _people.Count && agents < MaxSchemeAgents; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || person.Faction != target.Faction || !AdultPost(person.Post) || person.Id == scheme.Owner || person.Id == target.Id
                || person.Id == target.Spouse || AreKin(person, target))
            {
                continue;
            }

            if (person.RelationWith(target.Id) <= -20 || person.RelationWith(scheme.Owner) >= 30)
            {
                agents++;
            }
        }

        return agents;
    }

    /// <summary>The court a plot reaches into.</summary>
    public int TargetCourt(Scheme scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        return scheme.Kind switch
        {
            SchemeKind.Network => scheme.Target,
            SchemeKind.Fabricate => scheme.Region >= 0 ? _regions[scheme.Region].Owner : -1,
            _ => CharacterById(scheme.Target)?.Faction ?? -1,
        };
    }

    public bool HasRegionClaim(int holder, int region)
    {
        for (int i = 0; i < _claims.Count; i++)
        {
            if (_claims[i].Holder == holder && _claims[i].Region == region)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The claim a court could go to war over for the region: its own ancestral claim, its ruler's, or a member's; null when it has none.</summary>
    public Claim? PressableClaim(int faction, int region)
    {
        if (!ValidFaction(faction) || region < 0 || region >= _regions.Length || _regions[region].Owner == faction || !ValidFaction(_regions[region].Owner))
        {
            return null;
        }

        Claim? best = null;
        int rulerId = _factions[faction].Ruler;
        for (int i = 0; i < _claims.Count; i++)
        {
            Claim claim = _claims[i];
            if (claim.Region != region)
            {
                continue;
            }

            if (claim.Kind is ClaimKind.Ancestral or ClaimKind.Holy && claim.Court == faction)
            {
                best ??= claim;
                continue;
            }

            Character? holder = CharacterById(claim.Holder);
            if (holder is null || !holder.IsAlive || holder.Faction != faction || holder.Post == CharacterPost.Prisoner)
            {
                continue;
            }

            if (holder.Id == rulerId)
            {
                return claim;
            }

            best ??= claim;
        }

        return best;
    }

    /// <summary>The faction's strength in percent of the court's: its members' weight against the ruler and the loyal.</summary>
    public int FactionPowerPercent(CourtFaction faction)
    {
        ArgumentNullException.ThrowIfNull(faction);
        int power = 0;
        for (int i = 0; i < faction.Members.Count; i++)
        {
            Character? member = CharacterById(faction.Members[i]);
            if (member is not null && member.IsAlive && member.Faction == faction.Court)
            {
                power += CourtWeight(member);
            }
        }

        Character? ruler = RulerOf(faction.Court);
        int loyal = ruler is null || !ruler.IsAlive ? 0 : CourtWeight(ruler) + 2;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (Eligible(person, faction.Court) && person.Loyalty >= 50 && CourtFactionOf(person.Id) is null)
            {
                loyal += CourtWeight(person);
            }
        }

        return power + loyal == 0 ? 0 : power * 100 / (power + loyal);
    }

    /// <summary>How much a person counts in a quarrel at court: rank, land, the men they lead and their name.</summary>
    public int CourtWeight(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        int weight = 1 + person.Rank + (person.Fief >= 0 ? 2 : 0) + person.Fame / 25;
        Army? army = person.Army >= 0 ? ArmyById(person.Army) : null;
        if (army is not null && army.IsAlive)
        {
            weight += army.Strength / 40;
        }

        return weight;
    }

    /// <summary>The option a person's nature picks for a court event: their traits' leanings, relief when stressed, and no going against their grain.</summary>
    public int CourtEventAiChoice(PendingCourtEvent pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        Character? subject = CharacterById(pending.Subject);
        return subject is null || !_content.TryGetCourtEvent(pending.EventId, out CourtEventDef? def) ? 0 : NaturalChoice(def!, subject, pending);
    }

    private int NaturalChoice(CourtEventDef def, Character subject, PendingCourtEvent? pending = null)
    {
        int best = 0;
        int bestScore = int.MinValue;
        int mediationOption = -1;
        for (int o = 0; o < def.Options.Count; o++)
        {
            CourtEventOption option = def.Options[o];
            if (IsHouseMatter(def) && subject.Silver <= 0 && option.Effects.Any(effect => effect.Kind == CourtEffectKind.HouseRepayment))
            {
                continue;
            }

            if (!CanChooseCourtOption(pending, option))
                continue;

            if (option.Effects.Any(effect => effect.Kind == CourtEffectKind.HouseMediation))
            {
                if (pending is null || HouseMediatorFor(pending) is null)
                    continue;
                mediationOption = o;
            }

            int score = FacetLean(subject, option);
            foreach (KeyValuePair<string, int> lean in option.Traits)
            {
                if (TraitNamed(lean.Key) is { } trait && subject.HasTrait(trait))
                {
                    score += lean.Value;
                }
            }

            for (int a = 0; a < option.Against.Count; a++)
            {
                if (TraitNamed(option.Against[a]) is { } trait && subject.HasTrait(trait))
                {
                    score -= 6;
                }
            }

            if (subject.Stress >= 50)
            {
                for (int e = 0; e < option.Effects.Count; e++)
                {
                    if (option.Effects[e].Kind == CourtEffectKind.Stress && option.Effects[e].Amount < 0)
                    {
                        score += 4;
                    }
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = o;
            }
        }


        // Someone who seeks peace can prepare another talk when an immediate offer would fail.
        if (mediationOption >= 0 && def.Options[best].Effects.Any(effect => effect.Kind == CourtEffectKind.HouseReconciliation))
            best = mediationOption;
        return best;
    }

    private static CharacterTrait? TraitNamed(string name) =>
        Enum.TryParse(name, ignoreCase: true, out CharacterTrait trait) && !int.TryParse(name, out _) ? trait : null;

    /// <summary>Whether the player id speaks for the person: their hero's player, or their court for its ruler.</summary>
    private bool ActsAs(int playerId, Character person) =>
        HeroOf(playerId) == person.Id || (ValidFaction(playerId) && _factions[playerId].Ruler == person.Id && person.Post == CharacterPost.Ruler);

    private void EnsureIntrigueTables()
    {
        int n = _factions.Length;
        if (_spymasters.Length != n)
        {
            _spymasters = new int[n];
            Array.Fill(_spymasters, -1);
        }

        if (_networkUntil.Length != n * n)
        {
            _networkUntil = new int[n * n];
        }
    }

    // ---------------------------------------------------------------- stress

    /// <summary>Adds (or with a negative amount, eases) stress; at the top the mind breaks.</summary>
    internal void AddStress(Character person, int amount)
    {
        if (!person.IsAlive || amount == 0)
        {
            return;
        }

        if (amount > 0 && LegacyOf(person, LegacyTrack.Kinship) >= 3)
        {
            amount -= amount / 4;
        }

        if (amount > 0)
        {
            amount = BloodStress(person, amount);
        }

        person.Stress = Math.Clamp(person.Stress + amount, 0, MaxStress);
        if (person.Stress >= MaxStress)
        {
            BreakDown(person);
        }
    }

    /// <summary>The mind gives way: a new affliction, or for one who has them all, a chance of not surviving it.</summary>
    private void BreakDown(Character person)
    {
        var open = new List<Affliction>(3);
        foreach (Affliction affliction in new[] { Affliction.Melancholy, Affliction.Paranoia, Affliction.Drink })
        {
            if (!person.Has(affliction))
            {
                open.Add(affliction);
            }
        }

        int where = LocationOf(person);
        if (open.Count == 0)
        {
            person.Stress = 70;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.StressBreak, where, -1, -1, person.Faction, person.Id));
            if (Random.NextInt(3) == 0)
            {
                Die(person, Day, CampaignEventKind.CharacterDied, person.Faction);
            }

            return;
        }

        Affliction gained = open[Random.NextInt(open.Count)];
        person.Afflictions |= gained;
        person.Stress = 50;
        switch (gained)
        {
            case Affliction.Melancholy:
                person.Raise(Ability.Charm, -5);
                break;
            case Affliction.Paranoia:
                person.Raise(Ability.Charm, -3);
                break;
            default:
                person.Raise(Ability.Governance, -5);
                person.Raise(Ability.Wisdom, -3);
                break;
        }

        Record(person, DeedKind.BrokeDown, (int)gained);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.StressBreak, where, -1, -1, person.Faction, person.Id, Value: (int)gained));
    }

    /// <summary>How the person's state of mind, house and faction move the loyalty they settle at.</summary>
    private int IntrigueLoyaltyShift(Character person)
    {
        int shift = 3 * LegacyOf(person, LegacyTrack.Kinship);
        if (person.Has(Affliction.Melancholy))
        {
            shift -= 10;
        }

        if (person.Stress >= 50)
        {
            shift -= 5;
        }

        if (CourtFactionOf(person.Id) is not null)
        {
            shift -= 10;
        }

        return shift;
    }

    // ---------------------------------------------------------------- the daily step

    internal void IntrigueDaily(int day)
    {
        EnsureIntrigueTables();
        bool yearTurn = day > 0 && day % DaysPerYear == 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || person.Post == CharacterPost.Child)
            {
                continue;
            }

            DailyStress(person, day);
            if (person.IsAlive && person.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor && !IsHero(person.Id))
            {
                NaturalPlots(person);
            }

            if (person.IsAlive && person.Post == CharacterPost.Governor && person.HasTrait(CharacterTrait.Greedy))
            {
                Skim(person);
            }
        }

        AdvanceSchemes();
        SpymastersWork();
        PruneClaims();
        for (int f = 0; f < _factions.Length; f++)
        {
            if (day % 4 == f % 4)
            {
                GatherFactions(f);
            }
        }

        FactionsDaily();
        CourtEventsDaily();
        ReignDaily();
        AmbitionsDaily();
        LifestylesDaily();
        AspirationsDaily();
        if (yearTurn)
        {
            LegaciesYearly();
        }
    }

    private void DailyStress(Character person, int day)
    {
        if (person.Post == CharacterPost.Prisoner && day % 2 == 0)
        {
            AddStress(person, 1);
        }

        if (person.Post == CharacterPost.Ruler && WearinessOf(person.Faction) >= 60 && day % 4 == person.Id % 4)
        {
            AddStress(person, 1);
        }

        if (person.Stress > 0 && day % 4 == person.Id % 4 && person.Post != CharacterPost.Prisoner)
        {
            int relief = 1 + (person.Has(Affliction.Drink) ? 1 : 0) + (LegacyOf(person, LegacyTrack.Kinship) >= 2 ? 1 : 0);
            person.Stress = Math.Max(0, person.Stress - relief);
        }
    }

    /// <summary>Courtiers plot of their own accord: the cruel and ambitious against those they hate, the charming toward those they like, the ambitious to win their lord.</summary>
    private void NaturalPlots(Character person)
    {
        if (Random.NextInt(NpcSchemeOdds) != 0 || SchemesOf(person.Id) > 0)
        {
            return;
        }

        int f = person.Faction;
        Character? ruler = RulerOf(f);
        bool gentle = person.HasTrait(CharacterTrait.Kind) || person.HasTrait(CharacterTrait.Pious);
        if ((person.HasTrait(CharacterTrait.Cruel) || person.HasTrait(CharacterTrait.Ambitious)) && !gentle)
        {
            Character? hated = null;
            int worst = -40;
            for (int i = 0; i < _people.Count; i++)
            {
                Character other = _people[i];
                if (other.IsAlive && other.Faction == f && other.Id != person.Id && AdultPost(other.Post) && person.RelationWith(other.Id) <= worst)
                {
                    worst = person.RelationWith(other.Id);
                    hated = other;
                }
            }

            if (hated is not null && SchemeObstacle(person, SchemeKind.Murder, hated.Id) is null)
            {
                BeginScheme(person, SchemeKind.Murder, hated.Id, -1);
                return;
            }
        }

        if ((person.HasTrait(CharacterTrait.Charming) || person.HasTrait(CharacterTrait.Wanderer)) && !person.HasTrait(CharacterTrait.Pious))
        {
            Character? liked = null;
            int best = 10;
            for (int i = 0; i < _people.Count; i++)
            {
                Character other = _people[i];
                if (other.IsAlive && other.Faction == f && other.Id != person.Id && other.Sex != person.Sex && AdultPost(other.Post)
                    && person.RelationWith(other.Id) >= best && SchemeObstacle(person, SchemeKind.Seduce, other.Id) is null)
                {
                    best = person.RelationWith(other.Id);
                    liked = other;
                }
            }

            if (liked is not null)
            {
                BeginScheme(person, SchemeKind.Seduce, liked.Id, -1);
                return;
            }
        }

        if ((person.HasTrait(CharacterTrait.Ambitious) || person.HasTrait(CharacterTrait.Charming)) && ruler is not null && person.RelationWith(ruler.Id) < 30
            && SchemeObstacle(person, SchemeKind.Sway, ruler.Id) is null)
        {
            BeginScheme(person, SchemeKind.Sway, ruler.Id, -1);
        }
    }

    /// <summary>A greedy governor's hand in the treasury, now and then: silver in the purse and a secret to keep.</summary>
    private void Skim(Character governor)
    {
        int f = governor.Faction;
        if (!ValidFaction(f) || _factions[f].Silver < 60 || Random.NextInt(Math.Max(2, DaysPerYear / 2)) != 0)
        {
            return;
        }

        _factions[f].Silver -= 30;
        governor.Silver += 30;
        for (int i = 0; i < _secrets.Count; i++)
        {
            if (_secrets[i].Owner == governor.Id && _secrets[i].Kind == SecretKind.Embezzlement)
            {
                return;
            }
        }

        AddSecret(SecretKind.Embezzlement, governor, f);
    }

    // ---------------------------------------------------------------- schemes

    internal Scheme BeginScheme(Character owner, SchemeKind kind, int target, int region)
    {
        var scheme = new Scheme(_nextSchemeId++, kind, owner.Id, target, region, Day);
        _schemes.Add(scheme);
        if (kind == SchemeKind.Murder && (owner.HasTrait(CharacterTrait.Kind) || owner.HasTrait(CharacterTrait.Pious)))
        {
            AddStress(owner, AgainstNatureStress);
        }

        if (kind == SchemeKind.Seduce && owner.HasTrait(CharacterTrait.Pious))
        {
            AddStress(owner, AgainstNatureStress / 2);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SchemeStarted, LocationOf(owner), -1, -1, owner.Faction, owner.Id, kind == SchemeKind.Network ? -1 : target,
            Value: (int)kind, Amount: kind == SchemeKind.Network ? target : region));
        return scheme;
    }

    private void StartScheme(StartSchemeCommand command)
    {
        Character? owner = CharacterById(command.OwnerId);
        if (owner is null || !ActsAs(command.PlayerId, owner) || SchemeObstacle(owner, command.Kind, command.Target, command.Region) is not null)
        {
            return;
        }

        BeginScheme(owner, command.Kind, command.Target, command.Kind == SchemeKind.Fabricate ? command.Region : -1);
        if (command.Kind == SchemeKind.Murder)
        {
            AgainstNature(owner, NatureAct.Murder);
        }
    }

    private void AbandonScheme(AbandonSchemeCommand command)
    {
        Scheme? scheme = SchemeById(command.SchemeId);
        Character? owner = scheme is null ? null : CharacterById(scheme.Owner);
        if (scheme is null || owner is null || !ActsAs(command.PlayerId, owner))
        {
            return;
        }

        _schemes.Remove(scheme);
    }

    /// <summary>Every plot creeps forward; some are found out on the way; those that are ready are sprung.</summary>
    private void AdvanceSchemes()
    {
        var ids = new List<int>(_schemes.Count);
        for (int i = 0; i < _schemes.Count; i++)
        {
            ids.Add(_schemes[i].Id);
        }

        for (int k = 0; k < ids.Count; k++)
        {
            Scheme? scheme = SchemeById(ids[k]);
            if (scheme is null)
            {
                continue;
            }

            Character? owner = CharacterById(scheme.Owner);
            if (owner is null || !owner.IsAlive || SchemeStale(scheme, owner))
            {
                _schemes.Remove(scheme);
                continue;
            }

            if (owner.Post == CharacterPost.Prisoner)
            {
                // Nothing moves from a cell.
                continue;
            }

            int power = SchemePower(scheme);
            int resistance = SchemeResistance(scheme);
            scheme.Progress = Math.Min(SchemeDone, scheme.Progress + Math.Clamp(2 + (power - resistance / 2) / 15, 1, 8));
            int discovery = SchemeDiscovery(scheme);
            if (discovery > 0 && Random.NextInt(1000) < discovery)
            {
                Expose(scheme, owner);
                continue;
            }

            if (scheme.Progress < SchemeDone)
            {
                continue;
            }

            _schemes.Remove(scheme);
            if (Random.NextInt(100) < SchemeOdds(scheme))
            {
                Spring(scheme, owner);
            }
            else if (scheme.Kind != SchemeKind.Sway && Random.NextInt(2) == 0)
            {
                Expose(scheme, owner);
            }
            else
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.SchemeFailed, LocationOf(owner), -1, -1, owner.Faction, owner.Id, PersonTarget(scheme), Value: (int)scheme.Kind));
            }
        }
    }

    private int PersonTarget(Scheme scheme) => scheme.Kind is SchemeKind.Network or SchemeKind.Fabricate ? -1 : scheme.Target;

    /// <summary>A plot whose ground has gone: the target is dead or out of reach, the region changed hands, the network already stands.</summary>
    private bool SchemeStale(Scheme scheme, Character owner)
    {
        switch (scheme.Kind)
        {
            case SchemeKind.Network:
                return !ValidFaction(owner.Faction) || owner.Faction == scheme.Target;
            case SchemeKind.Fabricate:
                return scheme.Region < 0 || _regions[scheme.Region].Owner == owner.Faction || !ValidFaction(_regions[scheme.Region].Owner);
            default:
                Character? target = CharacterById(scheme.Target);
                return target is null || !target.IsAlive || target.Post == CharacterPost.Child;
        }
    }

    private void Spring(Scheme scheme, Character owner)
    {
        Character? target = CharacterById(scheme.Target);
        int where = LocationOf(owner);
        switch (scheme.Kind)
        {
            case SchemeKind.Murder:
                if (target is null)
                {
                    return;
                }

                AddSecret(SecretKind.Murder, owner, target.Id);
                AddDread(owner, 15);
                if (owner.HasTrait(CharacterTrait.Cruel))
                {
                    AddStress(owner, -10);
                }
                else if (owner.HasTrait(CharacterTrait.Kind) || owner.HasTrait(CharacterTrait.Pious) || (owner.HasTrait(CharacterTrait.Loyal) && target.Post == CharacterPost.Ruler && target.Faction == owner.Faction))
                {
                    AddStress(owner, AgainstNatureStress);
                }

                Record(owner, DeedKind.SchemeDone, target.Id);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.SchemeSucceeded, where, -1, -1, owner.Faction, owner.Id, target.Id, Value: (int)scheme.Kind));
                Die(target, Day, CampaignEventKind.Murdered, target.Faction);
                return;

            case SchemeKind.Seduce:
                if (target is null)
                {
                    return;
                }

                owner.ChangeRelation(target.Id, 40);
                target.ChangeRelation(owner.Id, 40);
                if (owner.Spouse >= 0 || target.Spouse >= 0)
                {
                    Secret secret = AddSecret(SecretKind.Lover, owner, target.Id);
                    secret.Learn(target.Id);
                }

                AddStress(owner, -10);
                break;

            case SchemeKind.Sway:
                if (target is null)
                {
                    return;
                }

                target.ChangeRelation(owner.Id, 30);
                if (target.Faction == owner.Faction && target.Faction >= 0 && target.Post != CharacterPost.Ruler)
                {
                    target.Loyalty = Math.Min(Character.MaxLoyalty, target.Loyalty + 15);
                }

                break;

            case SchemeKind.Fabricate:
                if (!HasRegionClaim(owner.Id, scheme.Region))
                {
                    AddClaim(ClaimKind.Fabricated, owner.Id, -1, scheme.Region);
                    AddSecret(SecretKind.Forgery, owner, scheme.Region);
                }

                break;

            case SchemeKind.Network:
                if (ValidFaction(owner.Faction))
                {
                    _networkUntil[owner.Faction * _factions.Length + scheme.Target] = Day + 2 * DaysPerYear;
                }

                break;
        }

        Record(owner, DeedKind.SchemeDone, scheme.Kind == SchemeKind.Network ? -1 : scheme.Kind == SchemeKind.Fabricate ? scheme.Region : scheme.Target);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SchemeSucceeded, where, -1, -1, owner.Faction, owner.Id, PersonTarget(scheme), Value: (int)scheme.Kind,
            Amount: scheme.Kind == SchemeKind.Network ? scheme.Target : scheme.Region));
    }

    /// <summary>The plot comes out: the target knows who, and holds it over them; a would-be murderer of their own lord is driven from court.</summary>
    internal void Expose(Scheme scheme, Character owner)
    {
        _schemes.Remove(scheme);
        int where = LocationOf(owner);
        owner.Fame = Math.Max(0, owner.Fame - 3);
        Record(owner, DeedKind.PlotExposed, PersonTarget(scheme));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SchemeExposed, where, -1, -1, owner.Faction, owner.Id, PersonTarget(scheme), Value: (int)scheme.Kind,
            Amount: scheme.Kind == SchemeKind.Network ? scheme.Target : scheme.Region));
        int victimCourt = TargetCourt(scheme);
        switch (scheme.Kind)
        {
            case SchemeKind.Network:
            case SchemeKind.Fabricate:
                if (ValidFaction(owner.Faction) && ValidFaction(victimCourt) && owner.Faction != victimCourt)
                {
                    ChangeOpinion(victimCourt, owner.Faction, -10);
                }

                return;
        }

        Character? target = CharacterById(scheme.Target);
        if (target is null || !target.IsAlive)
        {
            return;
        }

        bool murder = scheme.Kind == SchemeKind.Murder;
        target.ChangeRelation(owner.Id, murder ? -60 : -25);
        if (target.Spouse >= 0 && scheme.Kind == SchemeKind.Seduce)
        {
            CharacterById(target.Spouse)?.ChangeRelation(owner.Id, -40);
        }

        Secret plot = AddSecret(SecretKind.Plot, owner, target.Id);
        plot.Learn(target.Id);
        GainHook(target, owner, murder, plot.Id);
        if (murder)
        {
            AddStress(target, 10);
            if (ValidFaction(owner.Faction) && owner.Faction != target.Faction && ValidFaction(target.Faction))
            {
                ChangeOpinion(target.Faction, owner.Faction, -20);
            }

            if (target.Post == CharacterPost.Ruler && owner.Faction == target.Faction && owner.Post != CharacterPost.Ruler)
            {
                Leave(owner, Day);
                owner.Fame = Math.Max(0, owner.Fame - 10);
            }
        }
    }

    // ---------------------------------------------------------------- secrets and hooks

    internal Secret AddSecret(SecretKind kind, Character owner, int other)
    {
        var secret = new Secret(_nextSecretId++, kind, owner.Id, other, Day);
        secret.Learn(owner.Id);
        _secrets.Add(secret);
        return secret;
    }

    internal void GainHook(Character holder, Character target, bool strong, int secret)
    {
        if (holder.Id == target.Id || !holder.IsAlive || !target.IsAlive)
        {
            return;
        }

        Hook? hook = HookOn(holder.Id, target.Id);
        if (hook is not null)
        {
            if (strong && !hook.Strong)
            {
                _hooks.Remove(hook);
            }
            else
            {
                return;
            }
        }

        _hooks.Add(new Hook(holder.Id, target.Id, strong, secret, Day) { ReadyDay = Day });
    }

    /// <summary>A spymaster reads the court and the courts their agents reach: now and then a secret, and the ruler holds it over its owner.</summary>
    private void SpymastersWork()
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            Character? spymaster = SpymasterOf(f);
            Character? ruler = RulerOf(f);
            if (spymaster is null || ruler is null || !ruler.IsAlive || Random.NextInt(100) >= spymaster.Wisdom / 8 + 1)
            {
                continue;
            }

            var found = new List<Secret>();
            for (int i = 0; i < _secrets.Count; i++)
            {
                Secret secret = _secrets[i];
                Character? owner = CharacterById(secret.Owner);
                if (owner is null || !owner.IsAlive || owner.Id == ruler.Id || secret.Knows(ruler.Id))
                {
                    continue;
                }

                if (owner.Faction == f || (ValidFaction(owner.Faction) && HasNetwork(f, owner.Faction)))
                {
                    found.Add(secret);
                }
            }

            if (found.Count == 0)
            {
                continue;
            }

            Secret uncovered = found[Random.NextInt(found.Count)];
            uncovered.Learn(ruler.Id);
            uncovered.Learn(spymaster.Id);
            Character target = _people[uncovered.Owner];
            GainHook(ruler, target, uncovered.Kind is SecretKind.Murder or SecretKind.Treason, uncovered.Id);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.SecretUncovered, LocationOf(ruler), -1, -1, f, target.Id, spymaster.Id, Value: (int)uncovered.Kind, Amount: uncovered.Id));
        }
    }

    private void UseHook(UseHookCommand command)
    {
        Character? holder = CharacterById(command.HolderId);
        Character? target = CharacterById(command.TargetId);
        Hook? hook = HookOn(command.HolderId, command.TargetId);
        if (holder is null || target is null || hook is null || !ActsAs(command.PlayerId, holder) || HookObstacle(hook, command.Demand) is not null)
        {
            return;
        }

        CallInHook(hook, holder, target, command.Demand);
    }

    /// <summary>Why the hook cannot be used for the demand now, or null when it can.</summary>
    public string? HookObstacle(Hook hook, HookDemand demand)
    {
        ArgumentNullException.ThrowIfNull(hook);
        Character? holder = CharacterById(hook.Holder);
        Character? target = CharacterById(hook.Target);
        if (holder is null || target is null || !holder.IsAlive || !target.IsAlive)
        {
            return "gone";
        }

        if (hook.ReadyDay > Day)
        {
            return "cooldown";
        }

        switch (demand)
        {
            case HookDemand.Loyalty:
                return target.Faction == holder.Faction && holder.Post == CharacterPost.Ruler && target.Post != CharacterPost.Ruler && AdultPost(target.Post) ? null : "court";
            case HookDemand.Silver:
                return target.Silver >= 2 ? null : "poor";
            default:
                if (!ValidFaction(holder.Faction) || target.Faction == holder.Faction || IsHero(target.Id))
                {
                    return "court";
                }

                return target.Post is CharacterPost.Drifter or CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor ? null : "post";
        }
    }

    internal void CallInHook(Hook hook, Character holder, Character target, HookDemand demand)
    {
        switch (demand)
        {
            case HookDemand.Loyalty:
                target.Loyalty = Math.Max(target.Loyalty, 80);
                LeaveCourtFaction(target.Id);
                break;
            case HookDemand.Silver:
            {
                int paid = target.Silver / 2;
                target.Silver -= paid;
                if (holder.Post == CharacterPost.Ruler && ValidFaction(holder.Faction))
                {
                    _factions[holder.Faction].Silver += paid;
                }
                else
                {
                    holder.Silver += paid;
                }

                break;
            }

            default:
            {
                int old = target.Faction;
                Unseat(target);
                ResetService(target, FiefLoss.Left);
                LeaveCourtFaction(target.Id);
                target.Faction = holder.Faction;
                target.Post = CharacterPost.Courtier;
                target.Loyalty = 50;
                int home = CapitalOf(holder.Faction);
                target.Region = home >= 0 ? home : Math.Max(0, LocationOf(holder));
                Record(target, DeedKind.Recruited, holder.Faction);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterRecruited, target.Region, -1, -1, holder.Faction, target.Id, holder.Id, Value: old));
                break;
            }
        }

        if (hook.Strong)
        {
            hook.ReadyDay = Day + DaysPerYear;
        }
        else
        {
            _hooks.Remove(hook);
        }

        target.ChangeRelation(holder.Id, -15);
        AddStress(target, 10);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.HookUsed, LocationOf(holder), -1, -1, holder.Faction, holder.Id, target.Id, Value: (int)demand));
    }

    private void ExposeSecret(ExposeSecretCommand command)
    {
        Character? holder = CharacterById(command.HolderId);
        Secret? secret = SecretById(command.SecretId);
        if (holder is null || secret is null || !holder.IsAlive || !ActsAs(command.PlayerId, holder) || !secret.Knows(holder.Id) || secret.Owner == holder.Id)
        {
            return;
        }

        RevealSecret(secret, holder);
    }

    /// <summary>The secret comes out: its owner pays in renown, in the love of the wronged and, for some deeds, in their post or claim.</summary>
    internal void RevealSecret(Secret secret, Character? teller)
    {
        _secrets.Remove(secret);
        for (int i = _hooks.Count - 1; i >= 0; i--)
        {
            if (_hooks[i].Secret == secret.Id)
            {
                _hooks.RemoveAt(i);
            }
        }

        Character owner = _people[secret.Owner];
        if (!owner.IsAlive)
        {
            return;
        }

        int where = LocationOf(owner);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SecretExposed, where, -1, -1, owner.Faction, owner.Id, teller?.Id ?? -1, Value: (int)secret.Kind, Amount: secret.Other));
        switch (secret.Kind)
        {
            case SecretKind.Murder:
            {
                owner.Fame = Math.Max(0, owner.Fame - 15);
                Character? victim = CharacterById(secret.Other);
                for (int i = 0; i < _people.Count; i++)
                {
                    Character person = _people[i];
                    if (person.IsAlive && person.Id != owner.Id && victim is not null && (person.House == victim.House || person.Id == victim.Spouse))
                    {
                        person.ChangeRelation(owner.Id, -50);
                    }
                }

                if (owner.Post == CharacterPost.Ruler)
                {
                    TremorAtCourt(owner.Faction, -10, owner.Id);
                    ChangeOpinionOfAll(owner.Faction, -10, -1);
                }
                else if (ValidFaction(owner.Faction) && !IsHero(owner.Id))
                {
                    Leave(owner, Day);
                }

                break;
            }

            case SecretKind.Lover:
            {
                Character? lover = CharacterById(secret.Other);
                Wronged(owner, lover);
                if (lover is not null && lover.IsAlive)
                {
                    Wronged(lover, owner);
                    lover.Fame = Math.Max(0, lover.Fame - 5);
                }

                owner.Fame = Math.Max(0, owner.Fame - 5);
                break;
            }

            case SecretKind.Forgery:
                for (int i = _claims.Count - 1; i >= 0; i--)
                {
                    if (_claims[i].Holder == owner.Id && _claims[i].Region == secret.Other && _claims[i].Kind == ClaimKind.Fabricated)
                    {
                        _claims.RemoveAt(i);
                    }
                }

                owner.Fame = Math.Max(0, owner.Fame - 5);
                break;

            case SecretKind.HiddenFaith:
            {
                owner.Fame = Math.Max(0, owner.Fame - 5);
                if (ValidFaction(owner.Faction) && RulerOf(owner.Faction) is { } liege && liege.Id != owner.Id)
                {
                    liege.ChangeRelation(owner.Id, -15);
                    if (HostilityOf(FaithOf(liege), FaithOf(owner)) >= 3 && !IsHero(owner.Id))
                    {
                        Leave(owner, Day);
                    }
                    else
                    {
                        owner.Loyalty = Math.Max(0, owner.Loyalty - 10);
                    }
                }

                break;
            }

            case SecretKind.Embezzlement:
                if (owner.Faction == secret.Other && owner.Post == CharacterPost.Governor)
                {
                    Unseat(owner);
                    owner.Post = CharacterPost.Courtier;
                }

                if (ValidFaction(secret.Other))
                {
                    int back = owner.Silver / 2;
                    owner.Silver -= back;
                    _factions[secret.Other].Silver += back;
                }

                owner.Loyalty = Math.Max(0, owner.Loyalty - 10);
                break;

            default:
                owner.Fame = Math.Max(0, owner.Fame - 5);
                if (ValidFaction(owner.Faction) && RulerOf(owner.Faction) is { } lord && lord.Id != owner.Id)
                {
                    lord.ChangeRelation(owner.Id, -20);
                }

                break;
        }
    }

    /// <summary>The spouse of someone found out in an affair takes it hard.</summary>
    private void Wronged(Character unfaithful, Character? lover)
    {
        Character? spouse = CharacterById(unfaithful.Spouse);
        if (spouse is null || !spouse.IsAlive)
        {
            return;
        }

        spouse.ChangeRelation(unfaithful.Id, -60);
        if (lover is not null)
        {
            spouse.ChangeRelation(lover.Id, -60);
        }

        AddStress(spouse, 15);
    }

    /// <summary>Every member of the court but one shifts loyalty by the amount.</summary>
    private void TremorAtCourt(int f, int delta, int except)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Faction == f && person.Id != except && person.Post != CharacterPost.Ruler && AdultPost(person.Post))
            {
                person.Loyalty = Math.Clamp(person.Loyalty + delta, 0, Character.MaxLoyalty);
            }
        }
    }

    private void AppointSpymaster(AppointSpymasterCommand command)
    {
        int f = command.PlayerId;
        if (!ValidFaction(f))
        {
            return;
        }

        EnsureIntrigueTables();
        if (command.CharacterId < 0)
        {
            _spymasters[f] = -1;
            return;
        }

        Character? person = CharacterById(command.CharacterId);
        if (person is null || !Eligible(person, f))
        {
            return;
        }

        _spymasters[f] = person.Id;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SpymasterAppointed, CapitalOf(f), -1, -1, f, person.Id, _factions[f].Ruler));
    }

    // ---------------------------------------------------------------- claims

    /// <summary>A region changes hands: the loser remembers it, a court that wins back its own forgets the grievance, and a claim war whose prize this was ends.</summary>
    private void IntrigueRegionCaptured(int region, int captor, int previous)
    {
        for (int i = _claims.Count - 1; i >= 0; i--)
        {
            Claim claim = _claims[i];
            if (claim.Region == region && claim.Kind is ClaimKind.Ancestral or ClaimKind.Holy && claim.Court == captor)
            {
                _claims.RemoveAt(i);
                if (RulerOf(captor) is { } lord)
                {
                    AddPrestige(HouseOf(lord), 10);
                }
            }
        }

        if (ValidFaction(previous) && previous != captor)
        {
            bool known = false;
            for (int i = 0; i < _claims.Count; i++)
            {
                if (_claims[i].Kind == ClaimKind.Ancestral && _claims[i].Court == previous && _claims[i].Region == region)
                {
                    known = true;
                }
            }

            if (!known)
            {
                AddClaim(ClaimKind.Ancestral, -1, previous, region);
            }
        }

        for (int w = _claimWars.Count - 1; w >= 0; w--)
        {
            ClaimWar war = _claimWars[w];
            if (war.Region != region || war.Attacker != captor || war.Defender != previous)
            {
                continue;
            }

            _claimWars.RemoveAt(w);
            for (int i = _claims.Count - 1; i >= 0; i--)
            {
                if (_claims[i].Region == region && (_claims[i].Holder == war.Claimant && war.Claimant >= 0 || _claims[i].Kind is ClaimKind.Ancestral or ClaimKind.Holy && _claims[i].Court == captor))
                {
                    _claims.RemoveAt(i);
                }
            }

            Character? claimant = CharacterById(war.Claimant);
            if (claimant is not null && claimant.IsAlive && claimant.Faction == captor && claimant.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor
                && claimant.Fief < 0 && FiefHolderOf(region) is null)
            {
                claimant.Fief = region;
                claimant.Loyalty = Math.Min(Character.MaxLoyalty, claimant.Loyalty + 25);
                Record(claimant, DeedKind.GotFief, region);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.FiefGranted, region, -1, -1, captor, claimant.Id, _factions[captor].Ruler));
            }

            Character? lord = RulerOf(captor);
            AddPrestige(claimant is not null ? HouseOf(claimant) : lord is null ? null : HouseOf(lord), 20);
            if (lord is not null)
            {
                Record(lord, DeedKind.WonClaim, region);
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.ClaimWon, region, -1, -1, captor, war.Claimant, -1, Value: previous));
            MakePeace(captor, previous, 0);
        }
    }

    private void PressClaim(PressClaimCommand command)
    {
        int f = command.PlayerId;
        Claim? claim = PressableClaim(f, command.Region);
        if (claim is null || RulerOf(f) is null)
        {
            return;
        }

        int t = _regions[command.Region].Owner;
        if (AtTruce(f, t))
        {
            return;
        }

        for (int i = 0; i < _claimWars.Count; i++)
        {
            if (_claimWars[i].Attacker == f && _claimWars[i].Region == command.Region)
            {
                return;
            }
        }

        if (!AtWar(f, t))
        {
            DeclareWar(f, t);

            // A just cause: the world takes it better than a war of plain greed.
            ChangeOpinion(t, f, 15);
            ChangeOpinionOfAll(f, 3, t);
        }

        // A pressed claim is what the war is now about.
        SetWarGoal(f, t, command.Region);
        int claimant = claim.Kind is ClaimKind.Ancestral or ClaimKind.Holy ? -1 : claim.Holder;
        _claimWars.Add(new ClaimWar(f, t, command.Region, claimant));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ClaimPressed, command.Region, -1, -1, f, claimant, _factions[f].Ruler, Value: t, Amount: (int)claim.Kind));
    }

    /// <summary>A war declared without a claim: the pious and the kind at court think less of their lord.</summary>
    private void UnjustWar(int f)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Faction == f && person.Post != CharacterPost.Ruler && AdultPost(person.Post)
                && (person.HasTrait(CharacterTrait.Pious) || person.HasTrait(CharacterTrait.Kind)))
            {
                person.Loyalty = Math.Max(0, person.Loyalty - 5);
            }
        }
    }

    private void PruneClaims()
    {
        int lapse = AncestralClaimYears * DaysPerYear;
        for (int i = _claims.Count - 1; i >= 0; i--)
        {
            Claim claim = _claims[i];
            Character? holder = CharacterById(claim.Holder);
            bool drop = claim.Kind switch
            {
                ClaimKind.Ancestral => Day - claim.Day > lapse || _regions[claim.Region].Owner == claim.Court || !ValidFaction(claim.Court),
                ClaimKind.Holy => Day - claim.Day > 2 * DaysPerYear || _regions[claim.Region].Owner == claim.Court || !ValidFaction(claim.Court),
                ClaimKind.Throne => holder is null || !holder.IsAlive || _factions[claim.Court].Ruler == holder.Id,
                _ => holder is null || !holder.IsAlive || (holder.Faction >= 0 && _regions[claim.Region].Owner == holder.Faction),
            };
            if (drop)
            {
                _claims.RemoveAt(i);
            }
        }

        for (int w = _claimWars.Count - 1; w >= 0; w--)
        {
            ClaimWar war = _claimWars[w];
            if (!AtWar(war.Attacker, war.Defender) || _regions[war.Region].Owner != war.Defender)
            {
                _claimWars.RemoveAt(w);
            }
        }
    }

    public bool HasThroneClaim(int person, int court)
    {
        for (int i = 0; i < _claims.Count; i++)
        {
            if (_claims[i].Kind == ClaimKind.Throne && _claims[i].Holder == person && _claims[i].Court == court)
            {
                return true;
            }
        }

        return false;
    }

    private void AddThroneClaim(Character person, int court)
    {
        if (!HasThroneClaim(person.Id, court))
        {
            AddClaim(ClaimKind.Throne, person.Id, court, -1);
        }
    }

    /// <summary>Records a claim and tells of it.</summary>
    internal Claim AddClaim(ClaimKind kind, int holder, int court, int region)
    {
        var claim = new Claim(kind, holder, court, region, Day);
        _claims.Add(claim);
        int where = region >= 0 ? region : CapitalOf(court);
        int faction = holder >= 0 ? CharacterById(holder)?.Faction ?? -1 : court;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ClaimGained, where, -1, -1, faction, holder, Value: (int)kind));
        return claim;
    }

    /// <summary>After a seat changes hands: the late ruler's other grown children keep a claim on it, and the new ruler stops plotting with any faction.</summary>
    private void IntrigueAfterSuccession(int f, Character heir, Character? old)
    {
        LeaveCourtFaction(heir.Id);
        for (int i = _claims.Count - 1; i >= 0; i--)
        {
            if (_claims[i].Kind == ClaimKind.Throne && _claims[i].Holder == heir.Id && _claims[i].Court == f)
            {
                _claims.RemoveAt(i);
            }
        }

        if (old is null)
        {
            return;
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Id != heir.Id && person.Faction == f && AdultPost(person.Post) && person.Post != CharacterPost.Ruler
                && (person.Father == old.Id || person.Mother == old.Id))
            {
                AddThroneClaim(person, f);
            }
        }

        for (int c = _courtFactions.Count - 1; c >= 0; c--)
        {
            if (_courtFactions[c].Court == f)
            {
                // A new reign: old grievances are let go for now.
                _courtFactions[c].Discontent /= 2;
                _courtFactions[c].DemandDay = -1;
            }
        }
    }

    // ---------------------------------------------------------------- factions at court

    private void LeaveCourtFaction(int person)
    {
        for (int c = _courtFactions.Count - 1; c >= 0; c--)
        {
            CourtFaction faction = _courtFactions[c];
            int at = faction.Members.BinarySearch(person);
            if (at < 0)
            {
                continue;
            }

            faction.Members.RemoveAt(at);
            if (faction.Claimant == person || faction.Members.Count < 2)
            {
                _courtFactions.RemoveAt(c);
            }
            else if (faction.Leader == person)
            {
                faction.Leader = StrongestMember(faction);
            }
        }
    }

    private int StrongestMember(CourtFaction faction)
    {
        int best = faction.Members[0];
        int bestWeight = -1;
        for (int i = 0; i < faction.Members.Count; i++)
        {
            int weight = CourtWeight(_people[faction.Members[i]]);
            if (weight > bestWeight)
            {
                bestWeight = weight;
                best = faction.Members[i];
            }
        }

        return best;
    }

    private bool Discontented(Character person, Character ruler) =>
        person.Loyalty < 40 || person.RelationWith(ruler.Id) <= -30;

    /// <summary>Every fourth day a court's malcontents band together and the reconciled drift away.</summary>
    private void GatherFactions(int f)
    {
        Character? ruler = RulerOf(f);
        if (ruler is null || !ruler.IsAlive)
        {
            return;
        }

        for (int c = _courtFactions.Count - 1; c >= 0; c--)
        {
            CourtFaction faction = _courtFactions[c];
            if (faction.Court != f)
            {
                continue;
            }

            for (int m = faction.Members.Count - 1; m >= 0; m--)
            {
                Character member = _people[faction.Members[m]];
                bool stays = Eligible(member, f) && (member.Id == faction.Claimant || member.Loyalty < 55 || member.RelationWith(ruler.Id) <= -30);
                if (!stays)
                {
                    LeaveCourtFaction(member.Id);
                    if (!_courtFactions.Contains(faction))
                    {
                        break;
                    }
                }
            }
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!Eligible(person, f) || IsHero(person.Id) || CourtFactionOf(person.Id) is not null || !Discontented(person, ruler))
            {
                continue;
            }

            // The terrified never plot against the ruler they fear; the cowed only when truly wronged.
            int fear = FearOf(person, ruler);
            if (fear >= TerrifiedMargin || (fear >= IntimidatedMargin && person.Loyalty >= 20 && person.RelationWith(ruler.Id) > -60))
            {
                continue;
            }

            Character? claimant = null;
            int liked = person.RelationWith(ruler.Id);
            for (int c = 0; c < _claims.Count; c++)
            {
                Claim claim = _claims[c];
                Character? holder = CharacterById(claim.Holder);
                if (claim.Kind != ClaimKind.Throne || claim.Court != f || holder is null || !Eligible(holder, f))
                {
                    continue;
                }

                int score = holder.Id == person.Id ? 100 : person.RelationWith(holder.Id);
                if (score > liked)
                {
                    liked = score;
                    claimant = holder;
                }
            }

            if (claimant is not null)
            {
                JoinFaction(CourtFactionKind.Claimant, f, person, claimant);
            }
            else if (person.Loyalty < 40)
            {
                JoinFaction(CourtFactionKind.Liberty, f, person, null);
            }
        }
    }

    private void JoinFaction(CourtFactionKind kind, int f, Character person, Character? claimant)
    {
        CourtFaction? faction = null;
        for (int c = 0; c < _courtFactions.Count; c++)
        {
            CourtFaction existing = _courtFactions[c];
            if (existing.Court == f && existing.Kind == kind && existing.Claimant == (claimant?.Id ?? -1))
            {
                faction = existing;
            }
        }

        if (faction is null)
        {
            // A faction needs two to begin with: the person and someone who shares the grievance.
            Character? partner = claimant is not null && claimant.Id != person.Id ? claimant : null;
            Character? ruler = RulerOf(f);
            for (int i = 0; i < _people.Count && partner is null && ruler is not null; i++)
            {
                Character other = _people[i];
                if (other.Id != person.Id && Eligible(other, f) && !IsHero(other.Id) && CourtFactionOf(other.Id) is null && other.Loyalty < 40
                    && (claimant is null || other.RelationWith(claimant.Id) > other.RelationWith(ruler.Id)))
                {
                    partner = other;
                }
            }

            if (partner is null || CourtFactionOf(partner.Id) is not null)
            {
                return;
            }

            Character leader = claimant ?? (CourtWeight(partner) > CourtWeight(person) ? partner : person);
            faction = new CourtFaction(_nextCourtFactionId++, kind, f, leader.Id, claimant?.Id ?? -1, Day);
            faction.Members.Add(Math.Min(person.Id, partner.Id));
            faction.Members.Add(Math.Max(person.Id, partner.Id));
            _courtFactions.Add(faction);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.FactionFormed, CapitalOf(f), -1, -1, f, leader.Id, claimant?.Id ?? -1, Value: (int)kind));
            return;
        }

        int at = faction.Members.BinarySearch(person.Id);
        if (at < 0)
        {
            faction.Members.Insert(~at, person.Id);
        }
    }

    /// <summary>Discontent rises with a faction's strength; at its height the faction makes its demand, and an unanswered demand is a refused one.</summary>
    private void FactionsDaily()
    {
        var ids = new List<int>(_courtFactions.Count);
        for (int c = 0; c < _courtFactions.Count; c++)
        {
            ids.Add(_courtFactions[c].Id);
        }

        for (int k = 0; k < ids.Count; k++)
        {
            CourtFaction? faction = CourtFactionById(ids[k]);
            if (faction is null)
            {
                continue;
            }

            Character? ruler = RulerOf(faction.Court);
            if (ruler is null || !ruler.IsAlive)
            {
                continue;
            }

            if (faction.DemandDay >= 0)
            {
                if (Day - faction.DemandDay >= FactionAnswerDays)
                {
                    Refuse(faction);
                }

                continue;
            }

            int percent = FactionPowerPercent(faction);
            faction.Discontent = Math.Clamp(faction.Discontent + (percent >= FactionPressurePercent ? Math.Max(1, percent / 10) : -2), 0, 100);
            if (faction.Discontent >= 100)
            {
                faction.DemandDay = Day;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.FactionDemand, CapitalOf(faction.Court), -1, -1, faction.Court, faction.Leader, faction.Claimant,
                    Value: (int)faction.Kind, Amount: faction.Id));
            }
        }
    }

    private void AnswerFaction(AnswerFactionCommand command)
    {
        CourtFaction? faction = CourtFactionById(command.CourtFactionId);
        if (faction is null || faction.Court != command.PlayerId || faction.DemandDay < 0 || RulerOf(faction.Court) is null)
        {
            return;
        }

        // Giving in shows weakness; standing firm, strength.
        if (command.Accept)
        {
            AddDread(RulerOf(faction.Court), -10);
            GiveWay(faction);
        }
        else
        {
            AddDread(RulerOf(faction.Court), 5);
            Refuse(faction);
        }
    }

    private void GiveWay(CourtFaction faction)
    {
        int f = faction.Court;
        Character ruler = RulerOf(f)!;
        _courtFactions.Remove(faction);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FactionAnswered, CapitalOf(f), -1, -1, f, faction.Leader, ruler.Id, Value: 1, Amount: (int)faction.Kind));
        if (faction.Kind == CourtFactionKind.Claimant)
        {
            Character? claimant = CharacterById(faction.Claimant);
            if (claimant is not null && Eligible(claimant, f))
            {
                // The ruler steps down and stays at court.
                ruler.Post = CharacterPost.Courtier;
                ruler.Loyalty = 40;
                Record(ruler, DeedKind.Deposed, f);
                Enthrone(f, claimant, ruler, HouseOf(ruler));
                AddStress(ruler, 20);
            }

            return;
        }

        ShareTreasury(faction, _factions[f].Silver / 2);
        for (int m = 0; m < faction.Members.Count; m++)
        {
            Character member = _people[faction.Members[m]];
            member.Loyalty = Math.Min(Character.MaxLoyalty, member.Loyalty + 25);
        }

        AddPrestige(HouseOf(ruler), -25);
        AddStress(ruler, 15);
    }

    private void ShareTreasury(CourtFaction faction, int silver)
    {
        int f = faction.Court;
        silver = Math.Clamp(silver, 0, _factions[f].Silver);
        int each = faction.Members.Count == 0 ? 0 : silver / faction.Members.Count;
        for (int m = 0; m < faction.Members.Count; m++)
        {
            _people[faction.Members[m]].Silver += each;
            _factions[f].Silver -= each;
        }
    }

    /// <summary>The ruler refuses: the faction rises, and its strength decides whether the seat changes hands or the rebels are broken.</summary>
    private void Refuse(CourtFaction faction)
    {
        int f = faction.Court;
        Character ruler = RulerOf(f)!;
        int percent = FactionPowerPercent(faction);
        _courtFactions.Remove(faction);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FactionAnswered, CapitalOf(f), -1, -1, f, faction.Leader, ruler.Id, Value: 0, Amount: (int)faction.Kind));
        bool won = Random.NextInt(100) < percent;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Revolt, CapitalOf(f), -1, -1, f, faction.Leader, ruler.Id, Value: won ? 1 : 0, Amount: (int)faction.Kind));
        AddStress(ruler, won ? 30 : 10);
        if (won)
        {
            for (int m = 0; m < faction.Members.Count; m++)
            {
                Character member = _people[faction.Members[m]];
                member.Loyalty = Math.Max(member.Loyalty, 60);
            }

            Character? claimant = CharacterById(faction.Claimant);
            if (faction.Kind == CourtFactionKind.Claimant && claimant is not null && Eligible(claimant, f))
            {
                ruler.Post = CharacterPost.Courtier;
                Record(ruler, DeedKind.Deposed, f);
                Enthrone(f, claimant, ruler, HouseOf(ruler));
                if (!IsHero(ruler.Id))
                {
                    Leave(ruler, Day);
                }

                AddThroneClaim(ruler, f);
                return;
            }

            ShareTreasury(faction, _factions[f].Silver);
            AddPrestige(HouseOf(ruler), -60);
            return;
        }

        AddPrestige(HouseOf(ruler), 10);
        for (int m = 0; m < faction.Members.Count; m++)
        {
            Character member = _people[faction.Members[m]];
            if (!member.IsAlive || member.Faction != f)
            {
                continue;
            }

            Secret treason = AddSecret(SecretKind.Treason, member, f);
            treason.Learn(ruler.Id);
            GainHook(ruler, member, true, treason.Id);
            ruler.ChangeRelation(member.Id, -20);
            member.ChangeRelation(ruler.Id, -20);
            member.Loyalty = 30;
        }

        Character? leader = CharacterById(faction.Leader);
        if (leader is not null && leader.IsAlive && leader.Faction == f && leader.Post != CharacterPost.Ruler && !IsHero(leader.Id))
        {
            leader.Fame = Math.Max(0, leader.Fame - 10);
            Leave(leader, Day);
        }
    }

    // ---------------------------------------------------------------- legacies

    private void UnlockLegacy(UnlockLegacyCommand command)
    {
        House? house = HouseById(command.HouseId);
        Character? head = house is null ? null : CharacterById(house.Head);
        if (house is null || head is null || !head.IsAlive || !ActsAs(command.PlayerId, head))
        {
            return;
        }

        TakeLegacy(house, command.Track);
    }

    /// <summary>Spends the house's renown on the next step of the track, if it has enough.</summary>
    internal bool TakeLegacy(House house, LegacyTrack track)
    {
        if (house.Legacy(track) >= House.MaxLegacy || house.Renown < house.LegacyCost(track))
        {
            return false;
        }

        house.Renown -= house.LegacyCost(track);
        house.SetLegacy(track, house.Legacy(track) + 1);
        Character? head = CharacterById(house.Head);
        if (head is not null)
        {
            Record(head, DeedKind.TookLegacy, (int)track);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.LegacyUnlocked, head is null ? -1 : LocationOf(head), -1, -1, head?.Faction ?? -1, house.Head, -1, Value: (int)track, Amount: house.Legacy(track)));
        return true;
    }

    /// <summary>The track a head of house leans to: their best ability's road, else the first not yet complete.</summary>
    public static LegacyTrack PreferredLegacy(House house, Character head)
    {
        ArgumentNullException.ThrowIfNull(house);
        ArgumentNullException.ThrowIfNull(head);
        LegacyTrack wanted = head.BestAbility() switch
        {
            Ability.Valour or Ability.Command => LegacyTrack.Martial,
            Ability.Wisdom => LegacyTrack.Intrigue,
            Ability.Governance => LegacyTrack.Stewardship,
            _ => LegacyTrack.Kinship,
        };
        if (house.Legacy(wanted) < House.MaxLegacy)
        {
            return wanted;
        }

        for (int t = 0; t < House.LegacyTracks; t++)
        {
            if (house.Legacy((LegacyTrack)t) < House.MaxLegacy)
            {
                return (LegacyTrack)t;
            }
        }

        return wanted;
    }

    /// <summary>Once a year the houses nobody plays and no ruler heads spend their renown as their heads would.</summary>
    private void LegaciesYearly()
    {
        for (int h = 0; h < _houses.Count; h++)
        {
            House house = _houses[h];
            Character? head = CharacterById(house.Head);
            if (head is null || !head.IsAlive || IsHero(head.Id) || head.Post == CharacterPost.Ruler)
            {
                continue;
            }

            TakeLegacy(house, PreferredLegacy(house, head));
        }
    }

    /// <summary>A child of a house with legacies comes of age with what the house has built.</summary>
    internal void ApplyLegacy(Character person)
    {
        House? house = HouseOf(person);
        if (house is null)
        {
            return;
        }

        int martial = house.Legacy(LegacyTrack.Martial);
        int blood = house.Legacy(LegacyTrack.Blood);
        int stewardship = house.Legacy(LegacyTrack.Stewardship);
        person.Raise(Ability.Valour, 2 * martial + blood);
        person.Raise(Ability.Command, 2 * martial + blood);
        person.Raise(Ability.Wisdom, blood);
        person.Raise(Ability.Governance, 3 * stewardship + blood);
        person.Raise(Ability.Charm, blood);
    }

    // ---------------------------------------------------------------- court events

    private void CourtEventsDaily()
    {
        for (int i = _pendingCourtEvents.Count - 1; i >= 0; i--)
        {
            PendingCourtEvent pending = _pendingCourtEvents[i];
            Character? subject = CharacterById(pending.Subject);
            if (subject is null || !subject.IsAlive)
            {
                _pendingCourtEvents.RemoveAt(i);
            }
            else if (Day >= pending.ExpiresDay)
            {
                if (_content.TryGetCourtEvent(pending.EventId, out var expiring) && expiring?.Other == HouseMediationMeeting)
                    _pendingCourtEvents.RemoveAt(i);
                else
                    Resolve(pending, CourtEventAiChoice(pending));
            }
        }

        IReadOnlyList<CourtEventDef> defs = CourtOnlyEventDefs;
        if (defs.Count == 0)
        {
            return;
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            Character? ruler = RulerOf(f);
            if (ruler is null || !ruler.IsAlive || Random.NextInt(StoryOdds(f)) != 0)
            {
                continue;
            }

            FireCourtEvent(f, ruler, defs);
        }
    }

    private void FireCourtEvent(int f, Character ruler, IReadOnlyList<CourtEventDef> defs)
    {
        int total = 0;
        for (int d = 0; d < defs.Count; d++)
        {
            total += StoryWeight(f, defs[d]);
        }

        int roll = Random.NextInt(total);
        CourtEventDef def = defs[0];
        for (int d = 0; d < defs.Count; d++)
        {
            int weight = StoryWeight(f, defs[d]);
            if (roll < weight)
            {
                def = defs[d];
                break;
            }

            roll -= weight;
        }

        var candidates = new List<Character>();
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            bool fits = def.Subject switch
            {
                CourtEventSubject.Ruler => person.Id == ruler.Id,
                CourtEventSubject.Courtier => Eligible(person, f),
                CourtEventSubject.Road => false,
                _ => person.Id == ruler.Id || Eligible(person, f),
            };
            if (fits && person.IsAlive && person.Stress >= def.MinStress && (!def.Married || person.Spouse >= 0) && HasAnyTrait(person, def.RequiresTraits) && !Awaiting(person.Id))
            {
                candidates.Add(person);
            }
        }

        if (candidates.Count == 0)
        {
            return;
        }

        Character subject = candidates[Random.NextInt(candidates.Count)];
        int other = -1;
        if (def.Other is not null)
        {
            other = PickOther(def, subject, f);
            if (other < 0)
            {
                return;
            }
        }

        var pending = new PendingCourtEvent(_nextCourtEventId++, def.Id, subject.Id, other, f, Day, Day + CourtEventDays);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtEventFired, LocationOf(subject), -1, -1, f, subject.Id, other, Value: IndexOfEvent(def.Id), Amount: pending.Id));
        if (IsHero(subject.Id) || subject.Post == CharacterPost.Ruler)
        {
            // A ruler's court and a hero's player choose for themselves.
            _pendingCourtEvents.Add(pending);
            return;
        }

        Resolve(pending, NaturalChoice(def, subject));
    }

    /// <summary>The second person of an event: the grown member of the court the subject likes least (a rival) or best (a friend), or -1.</summary>
    private int PickOther(CourtEventDef def, Character subject, int f)
    {
        Character? pick = null;
        int bestScore = int.MinValue;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.Id == subject.Id || !person.IsAlive || person.Faction != f || !AdultPost(person.Post))
            {
                continue;
            }

            int score = def.Other == "rival" ? -subject.RelationWith(person.Id) : subject.RelationWith(person.Id);
            if (score > bestScore)
            {
                bestScore = score;
                pick = person;
            }
        }

        return pick?.Id ?? -1;
    }

    private bool Awaiting(int person)
    {
        for (int i = 0; i < _pendingCourtEvents.Count; i++)
        {
            if (_pendingCourtEvents[i].Subject == person)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasAnyTrait(Character person, IReadOnlyList<string> traits)
    {
        if (traits.Count == 0)
        {
            return true;
        }

        for (int t = 0; t < traits.Count; t++)
        {
            if (TraitNamed(traits[t]) is { } trait && person.HasTrait(trait))
            {
                return true;
            }
        }

        return false;
    }

    private int IndexOfEvent(ContentId id)
    {
        IReadOnlyList<CourtEventDef> defs = CourtEventDefs;
        for (int d = 0; d < defs.Count; d++)
        {
            if (defs[d].Id == id)
            {
                return d;
            }
        }

        return -1;
    }

    public bool CanChooseCourtOption(PendingCourtEvent? pending, CourtEventOption option) =>
        option.Effects.All(effect => effect.Kind switch
        {
            CourtEffectKind.ShareMarketShift => pending is not null && CourtMarketShiftOffer(pending) is not null,
            CourtEffectKind.PayRoadMealForward => pending is not null && RoadMealToPayForward(pending) is not null,
            CourtEffectKind.ShareRoadMealForward => pending is not null && RoadMealToPayForward(pending, fromSatchel: true) is not null,
            _ => true,
        });

    private void ChooseCourtEvent(ChooseCourtEventCommand command)
    {
        PendingCourtEvent? pending = PendingCourtEventById(command.EventId);
        Character? subject = pending is null ? null : CharacterById(pending.Subject);
        if (pending is null || subject is null || !subject.IsAlive)
        {
            return;
        }

        bool allowed = HeroOf(command.PlayerId) == subject.Id || (command.PlayerId == pending.Court && (!IsHero(subject.Id) || subject.Post == CharacterPost.Ruler));
        if (!allowed || !_content.TryGetCourtEvent(pending.EventId, out CourtEventDef? def) || command.Option < 0 || command.Option >= def!.Options.Count)
        {
            return;
        }

        if (!CanChooseCourtOption(pending, def.Options[command.Option]))
            return;

        if (def.Options[command.Option].Effects.Any(effect => effect.Kind == CourtEffectKind.HouseMediation)
            && (HouseMediatorFor(pending) is not { } mediator || command.Mediator >= 0 && mediator.Id != command.Mediator))
            return;

        Resolve(pending, command.Option);
    }

    /// <summary>The chosen option takes effect; going against one's nature costs stress.</summary>
    private void Resolve(PendingCourtEvent pending, int option)
    {
        _pendingCourtEvents.Remove(pending);
        Character subject = _people[pending.Subject];
        if (!subject.IsAlive || !_content.TryGetCourtEvent(pending.EventId, out CourtEventDef? def))
        {
            return;
        }

        option = Math.Clamp(option, 0, def!.Options.Count - 1);
        CourtEventOption chosen = def.Options[option];
        Character? other = CharacterById(pending.Other);
        Character? ruler = RulerOf(pending.Court);
        int f = pending.Court;
        IReadOnlyList<CourtEffect> effects = OptionEffects(pending, option, chosen, subject);
        if (other is { IsAlive: true } && !def.Artifact)
        {
            int regard = effects.Where(effect => effect.Kind == CourtEffectKind.RelationOther).Sum(effect => effect.Amount);
            if (regard is >= 8 or <= -10)
            {
                RememberHouseDeed(subject, other, regard / 2);
            }
        }
        for (int e = 0; e < effects.Count; e++)
        {
            CourtEffect effect = effects[e];
            switch (effect.Kind)
            {
                case CourtEffectKind.Stress:
                    AddStress(subject, effect.Amount);
                    break;
                case CourtEffectKind.Silver:
                    subject.Silver = Math.Max(0, subject.Silver + effect.Amount);
                    break;
                case CourtEffectKind.HousePact:
                case CourtEffectKind.HouseRepayment:
                case CourtEffectKind.HouseAid:
                case CourtEffectKind.HouseReconciliation:
                case CourtEffectKind.HouseRetaliation:
                case CourtEffectKind.HouseTruce:
                case CourtEffectKind.HouseMemorial:
                case CourtEffectKind.HouseMediation:
                    ResolveHouseMatter(pending, def, subject, other, effect);
                    break;
                case CourtEffectKind.ShareMarketShift:
                    if (CourtMarketShiftOffer(pending) is { } shift
                        && _content.TryGetActivity(MarketShiftActivity, out ActivityDef? work))
                    {
                        ShareMarketShift(subject, work!, shift);
                    }

                    break;
                case CourtEffectKind.PayRoadMealForward:
                    PayRoadMealForward(pending, subject);
                    break;
                case CourtEffectKind.ShareRoadMealForward:
                    PayRoadMealForward(pending, subject, fromSatchel: true);
                    break;
                case CourtEffectKind.ReceiveOtherSilver:
                    if (other is { IsAlive: true } && other.Id != subject.Id)
                    {
                        int paid = Math.Clamp(other.Silver, 0, Math.Min(effect.Amount, int.MaxValue - subject.Silver));
                        other.Silver -= paid;
                        subject.Silver += paid;
                    }

                    break;
                case CourtEffectKind.Treasury:
                    if (ValidFaction(f))
                    {
                        _factions[f].Silver = Math.Max(0, _factions[f].Silver + effect.Amount);
                    }

                    break;
                case CourtEffectKind.Prestige:
                    AddPrestige(HouseOf(subject), effect.Amount);
                    break;
                case CourtEffectKind.Fame:
                    subject.Fame = Math.Max(0, subject.Fame + effect.Amount);
                    break;
                case CourtEffectKind.Loyalty:
                    if (subject.Post != CharacterPost.Ruler)
                    {
                        subject.Loyalty = Math.Clamp(subject.Loyalty + effect.Amount, 0, Character.MaxLoyalty);
                    }

                    break;
                case CourtEffectKind.RelationOther:
                    if (other is not null && other.IsAlive)
                    {
                        subject.ChangeRelation(other.Id, effect.Amount);
                        other.ChangeRelation(subject.Id, effect.Amount);
                    }

                    break;
                case CourtEffectKind.RelationRuler:
                    if (ruler is not null && ruler.Id != subject.Id)
                    {
                        subject.ChangeRelation(ruler.Id, effect.Amount);
                        ruler.ChangeRelation(subject.Id, effect.Amount);
                    }

                    break;
                case CourtEffectKind.Ability:
                    if (Enum.TryParse(effect.Ability, ignoreCase: true, out Ability ability))
                    {
                        subject.Raise(ability, effect.Amount);
                    }

                    break;
                case CourtEffectKind.Cure:
                    subject.Afflictions = Affliction.None;
                    break;
                case CourtEffectKind.CourtLoyalty:
                    TremorAtCourt(f, effect.Amount, subject.Id);
                    break;
                case CourtEffectKind.Approval:
                    ShiftApproval(f, effect.Bloc, effect.Amount);
                    break;
                case CourtEffectKind.Authority:
                    if (f >= 0 && f < _factionState.Length)
                    {
                        _factionState[f].Authority = Math.Clamp(_factionState[f].Authority + effect.Amount, 0, MaxAuthority);
                    }

                    break;
                case CourtEffectKind.Order:
                    for (int k = 0; k < _regions.Length; k++)
                    {
                        if (_regions[k].Owner == f)
                        {
                            _regionRealm[k].Order = Math.Clamp(_regionRealm[k].Order + effect.Amount, 0, MaxOrder);
                        }
                    }

                    break;
                case CourtEffectKind.ArrangeRoadRestFollowUp:
                    ArrangeRoadRestFollowUp(subject, pending, (RoadRestArrangement)effect.Amount);
                    break;
                case CourtEffectKind.MarkPublicWell:
                case CourtEffectKind.ArrangeTeaRest:
                    RecordDirectionsRestStop(subject, pending, effect.Kind == CourtEffectKind.MarkPublicWell
                        ? RoadRestStopKind.PublicWell : RoadRestStopKind.TeaHouse);
                    break;
                default:
                    ApplyArtifactEffect(effect, pending, subject, other);
                    break;
            }

            if (!subject.IsAlive)
            {
                break;
            }
        }

        if (HasAnyTrait(subject, chosen.Against) && chosen.Against.Count > 0)
        {
            AddStress(subject, AgainstNatureStress);
        }

        if (subject.IsAlive)
        {
            ApplyReignAnswer(subject, f, chosen);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtEventChosen, LocationOf(subject), -1, -1, f, subject.Id, pending.Other, Value: option, Amount: IndexOfEvent(def.Id)));
        ScheduleFollowUp(chosen, subject, pending);
    }

    // ---------------------------------------------------------------- deaths

    /// <summary>The dead plot no more and are plotted against no more; their secrets die with them; those who loved them grieve.</summary>
    private void IntrigueOnDeath(Character person)
    {
        int id = person.Id;
        for (int i = _schemes.Count - 1; i >= 0; i--)
        {
            Scheme scheme = _schemes[i];
            if (scheme.Owner == id || (scheme.Kind is not (SchemeKind.Network or SchemeKind.Fabricate) && scheme.Target == id))
            {
                _schemes.RemoveAt(i);
            }
        }

        for (int i = _hooks.Count - 1; i >= 0; i--)
        {
            if (_hooks[i].Holder == id || _hooks[i].Target == id)
            {
                _hooks.RemoveAt(i);
            }
        }

        for (int i = _secrets.Count - 1; i >= 0; i--)
        {
            Secret secret = _secrets[i];
            if (secret.Owner == id)
            {
                _secrets.RemoveAt(i);
                continue;
            }

            int at = secret.KnownBy.BinarySearch(id);
            if (at >= 0)
            {
                secret.KnownBy.RemoveAt(at);
            }
        }

        for (int i = _claims.Count - 1; i >= 0; i--)
        {
            if (_claims[i].Holder == id)
            {
                _claims.RemoveAt(i);
            }
        }

        for (int i = _claimWars.Count - 1; i >= 0; i--)
        {
            if (_claimWars[i].Claimant == id)
            {
                ClaimWar war = _claimWars[i];
                _claimWars[i] = war with { Claimant = -1 };
            }
        }

        LeaveCourtFaction(id);
        for (int i = _pendingCourtEvents.Count - 1; i >= 0; i--)
        {
            if (_pendingCourtEvents[i].Subject == id || _pendingCourtEvents[i].Other == id)
            {
                _pendingCourtEvents.RemoveAt(i);
            }
        }

        EnsureIntrigueTables();
        for (int f = 0; f < _spymasters.Length; f++)
        {
            if (_spymasters[f] == id)
            {
                _spymasters[f] = -1;
            }
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character mourner = _people[i];
            if (!mourner.IsAlive || mourner.Id == id || mourner.Post == CharacterPost.Child)
            {
                continue;
            }

            int grief = mourner.Id == person.Spouse ? 25 : person.Father == mourner.Id || person.Mother == mourner.Id ? 20
                : mourner.Father == id || mourner.Mother == id ? 15 : mourner.RelationWith(id) >= 50 ? 10 : 0;
            if (grief > 0)
            {
                AddStress(mourner, grief);
            }
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteIntrigueHash(StateHasher hasher)
    {
        EnsureIntrigueTables();
        for (int i = 0; i < _people.Count; i++)
        {
            hasher.Add(_people[i].Stress);
            hasher.Add((int)_people[i].Afflictions);
        }

        for (int h = 0; h < _houses.Count; h++)
        {
            hasher.Add(_houses[h].Renown);
            for (int t = 0; t < House.LegacyTracks; t++)
            {
                hasher.Add(_houses[h].Legacy((LegacyTrack)t));
            }
        }

        hasher.Add(_schemes.Count);
        foreach (Scheme scheme in _schemes)
        {
            hasher.Add(scheme.Id);
            hasher.Add((int)scheme.Kind);
            hasher.Add(scheme.Owner);
            hasher.Add(scheme.Target);
            hasher.Add(scheme.Region);
            hasher.Add(scheme.StartDay);
            hasher.Add(scheme.Progress);
        }

        hasher.Add(_secrets.Count);
        foreach (Secret secret in _secrets)
        {
            hasher.Add(secret.Id);
            hasher.Add((int)secret.Kind);
            hasher.Add(secret.Owner);
            hasher.Add(secret.Other);
            hasher.Add(secret.Day);
            hasher.Add(secret.KnownBy.Count);
            foreach (int knower in secret.KnownBy)
            {
                hasher.Add(knower);
            }
        }

        hasher.Add(_hooks.Count);
        foreach (Hook hook in _hooks)
        {
            hasher.Add(hook.Holder);
            hasher.Add(hook.Target);
            hasher.Add(hook.Strong);
            hasher.Add(hook.Secret);
            hasher.Add(hook.Since);
            hasher.Add(hook.ReadyDay);
        }

        hasher.Add(_claims.Count);
        foreach (Claim claim in _claims)
        {
            hasher.Add((int)claim.Kind);
            hasher.Add(claim.Holder);
            hasher.Add(claim.Court);
            hasher.Add(claim.Region);
            hasher.Add(claim.Day);
        }

        hasher.Add(_claimWars.Count);
        foreach (ClaimWar war in _claimWars)
        {
            hasher.Add(war.Attacker);
            hasher.Add(war.Defender);
            hasher.Add(war.Region);
            hasher.Add(war.Claimant);
        }

        hasher.Add(_courtFactions.Count);
        foreach (CourtFaction faction in _courtFactions)
        {
            hasher.Add(faction.Id);
            hasher.Add((int)faction.Kind);
            hasher.Add(faction.Court);
            hasher.Add(faction.Leader);
            hasher.Add(faction.Claimant);
            hasher.Add(faction.FormedDay);
            hasher.Add(faction.Discontent);
            hasher.Add(faction.DemandDay);
            hasher.Add(faction.Members.Count);
            foreach (int member in faction.Members)
            {
                hasher.Add(member);
            }
        }

        hasher.Add(_pendingCourtEvents.Count);
        foreach (PendingCourtEvent pending in _pendingCourtEvents)
        {
            hasher.Add(pending.Id);
            hasher.Add(pending.EventId.Value);
            hasher.Add(pending.Subject);
            hasher.Add(pending.Other);
            hasher.Add(pending.Court);
            hasher.Add(pending.Day);
            hasher.Add(pending.ExpiresDay);
        }

        foreach (int spymaster in _spymasters)
        {
            hasher.Add(spymaster);
        }

        foreach (int until in _networkUntil)
        {
            hasher.Add(until);
        }

        hasher.Add(_nextSchemeId);
        hasher.Add(_nextSecretId);
        hasher.Add(_nextCourtFactionId);
        hasher.Add(_nextCourtEventId);
    }

    private void SaveIntrigue(SimWriter writer)
    {
        EnsureIntrigueTables();
        for (int i = 0; i < _people.Count; i++)
        {
            writer.WriteInt32(_people[i].Stress);
            writer.WriteInt32((int)_people[i].Afflictions);
        }

        for (int h = 0; h < _houses.Count; h++)
        {
            writer.WriteInt32(_houses[h].Renown);
            for (int t = 0; t < House.LegacyTracks; t++)
            {
                writer.WriteInt32(_houses[h].Legacy((LegacyTrack)t));
            }
        }

        writer.WriteInt32(_schemes.Count);
        foreach (Scheme scheme in _schemes)
        {
            writer.WriteInt32(scheme.Id);
            writer.WriteInt32((int)scheme.Kind);
            writer.WriteInt32(scheme.Owner);
            writer.WriteInt32(scheme.Target);
            writer.WriteInt32(scheme.Region);
            writer.WriteInt32(scheme.StartDay);
            writer.WriteInt32(scheme.Progress);
        }

        writer.WriteInt32(_secrets.Count);
        foreach (Secret secret in _secrets)
        {
            writer.WriteInt32(secret.Id);
            writer.WriteInt32((int)secret.Kind);
            writer.WriteInt32(secret.Owner);
            writer.WriteInt32(secret.Other);
            writer.WriteInt32(secret.Day);
            writer.WriteInt32(secret.KnownBy.Count);
            foreach (int knower in secret.KnownBy)
            {
                writer.WriteInt32(knower);
            }
        }

        writer.WriteInt32(_hooks.Count);
        foreach (Hook hook in _hooks)
        {
            writer.WriteInt32(hook.Holder);
            writer.WriteInt32(hook.Target);
            writer.WriteBool(hook.Strong);
            writer.WriteInt32(hook.Secret);
            writer.WriteInt32(hook.Since);
            writer.WriteInt32(hook.ReadyDay);
        }

        writer.WriteInt32(_claims.Count);
        foreach (Claim claim in _claims)
        {
            writer.WriteInt32((int)claim.Kind);
            writer.WriteInt32(claim.Holder);
            writer.WriteInt32(claim.Court);
            writer.WriteInt32(claim.Region);
            writer.WriteInt32(claim.Day);
        }

        writer.WriteInt32(_claimWars.Count);
        foreach (ClaimWar war in _claimWars)
        {
            writer.WriteInt32(war.Attacker);
            writer.WriteInt32(war.Defender);
            writer.WriteInt32(war.Region);
            writer.WriteInt32(war.Claimant);
        }

        writer.WriteInt32(_courtFactions.Count);
        foreach (CourtFaction faction in _courtFactions)
        {
            writer.WriteInt32(faction.Id);
            writer.WriteInt32((int)faction.Kind);
            writer.WriteInt32(faction.Court);
            writer.WriteInt32(faction.Leader);
            writer.WriteInt32(faction.Claimant);
            writer.WriteInt32(faction.FormedDay);
            writer.WriteInt32(faction.Discontent);
            writer.WriteInt32(faction.DemandDay);
            writer.WriteInt32(faction.Members.Count);
            foreach (int member in faction.Members)
            {
                writer.WriteInt32(member);
            }
        }

        writer.WriteInt32(_pendingCourtEvents.Count);
        foreach (PendingCourtEvent pending in _pendingCourtEvents)
        {
            writer.WriteInt32(pending.Id);
            writer.WriteString(pending.EventId.Value);
            writer.WriteInt32(pending.Subject);
            writer.WriteInt32(pending.Other);
            writer.WriteInt32(pending.Court);
            writer.WriteInt32(pending.Day);
            writer.WriteInt32(pending.ExpiresDay);
        }

        writer.WriteInt32(_spymasters.Length);
        foreach (int spymaster in _spymasters)
        {
            writer.WriteInt32(spymaster);
        }

        writer.WriteInt32(_networkUntil.Length);
        foreach (int until in _networkUntil)
        {
            writer.WriteInt32(until);
        }

        writer.WriteInt32(_nextSchemeId);
        writer.WriteInt32(_nextSecretId);
        writer.WriteInt32(_nextCourtFactionId);
        writer.WriteInt32(_nextCourtEventId);
    }

    private void LoadIntrigue(SimReader reader)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            _people[i].Stress = reader.ReadInt32();
            _people[i].Afflictions = (Affliction)reader.ReadInt32();
        }

        for (int h = 0; h < _houses.Count; h++)
        {
            _houses[h].Renown = reader.ReadInt32();
            for (int t = 0; t < House.LegacyTracks; t++)
            {
                _houses[h].SetLegacy((LegacyTrack)t, reader.ReadInt32());
            }
        }

        _schemes.Clear();
        int schemes = reader.ReadInt32();
        for (int i = 0; i < schemes; i++)
        {
            int id = reader.ReadInt32();
            var kind = (SchemeKind)reader.ReadInt32();
            int owner = reader.ReadInt32();
            int target = reader.ReadInt32();
            int region = reader.ReadInt32();
            int start = reader.ReadInt32();
            _schemes.Add(new Scheme(id, kind, owner, target, region, start) { Progress = reader.ReadInt32() });
        }

        _secrets.Clear();
        int secrets = reader.ReadInt32();
        for (int i = 0; i < secrets; i++)
        {
            int id = reader.ReadInt32();
            var kind = (SecretKind)reader.ReadInt32();
            int owner = reader.ReadInt32();
            int other = reader.ReadInt32();
            var secret = new Secret(id, kind, owner, other, reader.ReadInt32());
            int knowers = reader.ReadInt32();
            for (int k = 0; k < knowers; k++)
            {
                secret.KnownBy.Add(reader.ReadInt32());
            }

            _secrets.Add(secret);
        }

        _hooks.Clear();
        int hooks = reader.ReadInt32();
        for (int i = 0; i < hooks; i++)
        {
            int holder = reader.ReadInt32();
            int target = reader.ReadInt32();
            bool strong = reader.ReadBool();
            int secret = reader.ReadInt32();
            int since = reader.ReadInt32();
            _hooks.Add(new Hook(holder, target, strong, secret, since) { ReadyDay = reader.ReadInt32() });
        }

        _claims.Clear();
        int claims = reader.ReadInt32();
        for (int i = 0; i < claims; i++)
        {
            var kind = (ClaimKind)reader.ReadInt32();
            int holder = reader.ReadInt32();
            int court = reader.ReadInt32();
            int region = reader.ReadInt32();
            _claims.Add(new Claim(kind, holder, court, region, reader.ReadInt32()));
        }

        _claimWars.Clear();
        int wars = reader.ReadInt32();
        for (int i = 0; i < wars; i++)
        {
            _claimWars.Add(new ClaimWar(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }

        _courtFactions.Clear();
        int factions = reader.ReadInt32();
        for (int i = 0; i < factions; i++)
        {
            int id = reader.ReadInt32();
            var kind = (CourtFactionKind)reader.ReadInt32();
            int court = reader.ReadInt32();
            int leader = reader.ReadInt32();
            int claimant = reader.ReadInt32();
            var faction = new CourtFaction(id, kind, court, leader, claimant, reader.ReadInt32())
            {
                Discontent = reader.ReadInt32(),
                DemandDay = reader.ReadInt32(),
            };
            int members = reader.ReadInt32();
            for (int m = 0; m < members; m++)
            {
                faction.Members.Add(reader.ReadInt32());
            }

            _courtFactions.Add(faction);
        }

        _pendingCourtEvents.Clear();
        int pendings = reader.ReadInt32();
        for (int i = 0; i < pendings; i++)
        {
            int id = reader.ReadInt32();
            ContentId eventId = ContentId.Parse(reader.ReadString());
            int subject = reader.ReadInt32();
            int other = reader.ReadInt32();
            int court = reader.ReadInt32();
            int day = reader.ReadInt32();
            _pendingCourtEvents.Add(new PendingCourtEvent(id, eventId, subject, other, court, day, reader.ReadInt32()));
        }

        _spymasters = new int[reader.ReadInt32()];
        for (int i = 0; i < _spymasters.Length; i++)
        {
            _spymasters[i] = reader.ReadInt32();
        }

        _networkUntil = new int[reader.ReadInt32()];
        for (int i = 0; i < _networkUntil.Length; i++)
        {
            _networkUntil[i] = reader.ReadInt32();
        }

        _nextSchemeId = reader.ReadInt32();
        _nextSecretId = reader.ReadInt32();
        _nextCourtFactionId = reader.ReadInt32();
        _nextCourtEventId = reader.ReadInt32();
    }
}
