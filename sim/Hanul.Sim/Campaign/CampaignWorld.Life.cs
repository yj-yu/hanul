using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The town life (저잣거리): what a hero can do in the place they stand besides war. Activities, encounters,
/// interactions with other people, games of chance and ventures all come from content; this part keeps each person's
/// skills, notoriety and busy hours, checks the places and the people, rolls the checks and applies the effects.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Notoriety from which the watch of a held land starts looking for the person.</summary>
    public const int WantedHeat = 25;

    /// <summary>Days an unanswered encounter waits.</summary>
    public const int EncounterDays = 2;

    /// <summary>Odds in a hundred that something befalls a hero on arriving in a new region.</summary>
    public const int ArrivalEncounterOdds = 35;

    /// <summary>Lines the town-life log keeps.</summary>
    public const int MaxLifeNotes = 64;

    private static readonly string[] PostKeys = { "drifter", "child", "courtier", "general", "governor", "ruler", "prisoner", "captain", "chief", "companion" };

    private readonly SortedDictionary<int, LifeRecord> _lives = new();
    private readonly List<ActiveEncounter> _activeEncounters = new();
    private readonly List<Venture> _ventures = new();
    private readonly List<LifeNote> _lifeNotes = new();
    private int _nextEncounterId;
    private int _nextVentureId;

    private SkillDef[]? _skillDefs;
    private ActivityDef[]? _activityDefs;
    private EncounterDef[]? _encounterDefs;
    private InteractionDef[]? _interactionDefs;
    private VentureDef[]? _ventureDefs;

    /// <summary>The skills of the content, in id order; a record's practice is indexed by this list.</summary>
    public IReadOnlyList<SkillDef> SkillList => _skillDefs ??= _content.Skills.ToArray();

    public IReadOnlyList<ActivityDef> ActivityList => _activityDefs ??= _content.Activities.ToArray();

    public IReadOnlyList<EncounterDef> EncounterList => _encounterDefs ??= _content.Encounters.ToArray();

    public IReadOnlyList<InteractionDef> InteractionList => _interactionDefs ??= _content.Interactions.ToArray();

    public IReadOnlyList<VentureDef> VentureList => _ventureDefs ??= _content.Ventures.ToArray();

    /// <summary>Every venture standing, in founding order.</summary>
    public IReadOnlyList<Venture> Ventures => _ventures;

    /// <summary>Encounters waiting for an answer.</summary>
    public IReadOnlyList<ActiveEncounter> ActiveEncounters => _activeEncounters;

    /// <summary>The latest lines of the town-life log, oldest first (presentation only).</summary>
    public IReadOnlyList<LifeNote> LifeNotes => _lifeNotes;

    /// <summary>The person's town-life record, or null when they never did anything of the town life.</summary>
    public LifeRecord? LifeOf(int person) => _lives.TryGetValue(person, out LifeRecord? record) ? record : null;

    /// <summary>The encounter waiting for the person's answer, or null.</summary>
    public ActiveEncounter? EncounterOf(int person)
    {
        for (int i = 0; i < _activeEncounters.Count; i++)
        {
            if (_activeEncounters[i].Person == person)
            {
                return _activeEncounters[i];
            }
        }

        return null;
    }

    /// <summary>The person's level in the skill (by index), 0..10.</summary>
    public int SkillLevel(int person, int skill) =>
        skill >= 0 && LifeOf(person) is { } record && skill < record.Practice.Length ? LifeRecord.LevelOf(record.Practice[skill]) : 0;

    public int SkillIndex(ContentId id)
    {
        IReadOnlyList<SkillDef> skills = SkillList;
        for (int i = 0; i < skills.Count; i++)
        {
            if (skills[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    private int SkillLevel(int person, ContentId? skill) => skill is { } id ? SkillLevel(person, SkillIndex(id)) : 0;

    /// <summary>The person's notoriety, 0..100.</summary>
    public int HeatOf(int person) => LifeOf(person)?.Heat ?? 0;

    /// <summary>Whether the person is taken up by something until a later tick.</summary>
    public bool IsBusy(Character person) => LifeOf(person.Id) is { } record && record.BusyUntil > Tick;

    /// <summary>Whether the person sits in a lockup.</summary>
    public bool IsJailed(Character person) => LifeOf(person.Id) is { } record && record.JailedUntil > Tick;

    /// <summary>Hours until the person is free again, rounded up.</summary>
    public int BusyHoursLeft(Character person) =>
        LifeOf(person.Id) is { } record && record.BusyUntil > Tick ? (record.BusyUntil - Tick + TicksPerHour - 1) / TicksPerHour : 0;

    /// <summary>The person's town-life record, made on first need (tests and tools reach it directly).</summary>
    internal LifeRecord LifeOrNew(Character person) => Life(person);

    private LifeRecord Life(Character person)
    {
        if (!_lives.TryGetValue(person.Id, out LifeRecord? record))
        {
            record = new LifeRecord(person.Id, SkillList.Count) { LastRegion = LastReachedRegion(person) };
            _lives.Add(person.Id, record);
        }

        return record;
    }

    private void Practise(Character person, int skill, int amount)
    {
        if (skill < 0 || amount == 0)
        {
            return;
        }

        LifeRecord record = Life(person);
        int previous = record.Practice[skill];
        record.Practice[skill] = Math.Max(0, previous + amount);
        if (amount > 0)
        {
            UpdateGeneralTechniqueAfterPractice(person, skill, previous, record.Practice[skill]);
        }
    }

    /// <summary>Adds notoriety (a negative amount lets it fade); notoriety earned sullies the good name of the town where it was earned.</summary>
    internal void AddHeat(Character person, int amount)
    {
        if (amount == 0)
        {
            return;
        }

        LifeRecord record = Life(person);
        record.Heat = Math.Clamp(record.Heat + amount, 0, LifeRecord.MaxHeat);
        if (amount > 0)
        {
            AddRepute(person, LocationOf(person), -((amount + 1) / 2));
        }
    }

    private void Note(LifeNote note)
    {
        if (!IsHero(note.Person))
        {
            TellTown(note);
            return;
        }

        _lifeNotes.Add(note);
        if (_lifeNotes.Count > MaxLifeNotes)
        {
            _lifeNotes.RemoveAt(0);
        }
    }

    // ---------------------------------------------------------------- who and where

    /// <summary>Whether the person can take part in the town life at all: alive, grown, free, standing on land and not in a lockup or a scene.</summary>
    private string? LifeStateObstacle(Character person)
    {
        if (!person.IsAlive)
        {
            return "self";
        }

        if (!person.IsAdultAt(Day, DaysPerYear) || person.Post is CharacterPost.Prisoner or CharacterPost.Child || person.HeldBy >= 0)
        {
            return "state";
        }

        if (IsJailed(person))
        {
            return "jailed";
        }

        if (person.TravelTo >= 0)
        {
            return "travel";
        }

        int where = LocationOf(person);
        if (where < 0 || where >= _regions.Length || _sea[where])
        {
            return "place";
        }

        if (EncounterOf(person.Id) is not null)
        {
            return "encounter";
        }

        return IsBusy(person) ? "busy" : null;
    }

    /// <summary>
    /// Why the person, standing where they stand, does not meet the requirement: "fame", "heat", "skill", "ability",
    /// "trait", "development", "building", "terrain", "culture", "port", "land", "calling", "repute", "business" (keeps no such venture), "hardship" (the land is spared it), "married", "silver"; null when they do.
    /// </summary>
    public string? RequireObstacle(Character person, LifeRequire requires, int extraSilver = 0) =>
        RequireObstacle(person, requires, extraSilver, checkSilver: true);

    private string? RequireObstacle(Character person, LifeRequire requires, int extraSilver, bool checkSilver, int? target = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(requires);
        int where = target ?? LocationOf(person);
        if (person.Fame < requires.MinFame)
        {
            return "fame";
        }

        int heat = HeatOf(person.Id);
        if (heat > requires.MaxHeat || heat < requires.MinHeat)
        {
            return "heat";
        }

        if (requires.Skill is { } skill && SkillLevel(person.Id, skill) < requires.SkillLevel)
        {
            return "skill";
        }

        if (requires.Ability is { } ability && (person.Get(AbilityOf(ability)) < requires.AbilityMin
            || (requires.AbilityMax > 0 && person.Get(AbilityOf(ability)) > requires.AbilityMax)))
        {
            return "ability";
        }

        if (requires.Cache && (LifeOf(person.Id)?.CacheRegion ?? -1) != where)
        {
            return "cache";
        }

        if (requires.Traits.Count > 0 && !HasAnyTrait(person, requires.Traits))
        {
            return "trait";
        }

        if (requires.Calling is { } calling && (LifeOf(person.Id) is not { Calling: >= 0 } life
            || CallingList[life.Calling].Id != calling || life.CallingRank < requires.CallingRank))
        {
            return "calling";
        }

        if (requires.Venture is { } kind && VentureOfKind(person.Id, kind) is null)
        {
            return "business";
        }

        if (requires.Hardship is { } hard && !SuffersHardship(where, hard))
        {
            return "hardship";
        }

        int repute = ReputeIn(person.Id, where);
        if ((requires.MinRepute is { } least && repute < least) || (requires.MaxRepute is { } most && repute > most))
        {
            return "repute";
        }

        if (requires.Married && person.Spouse < 0)
        {
            return "married";
        }

        if (checkSilver && person.Silver < requires.MinSilver + extraSilver)
        {
            return "silver";
        }

        if (where < 0 || where >= _regions.Length)
        {
            return "place";
        }

        int development = _regionRealm[where].Development;
        if (development < requires.MinDevelopment || (requires.MaxDevelopment > 0 && development > requires.MaxDevelopment))
        {
            return "development";
        }

        if (requires.Buildings.Count > 0 && !StandsAny(where, requires.Buildings))
        {
            return "building";
        }

        if (requires.Terrains.Count > 0 && !NamesTerrain(requires.Terrains, _regionData[where].Terrain))
        {
            return "terrain";
        }

        if (requires.Cultures.Count > 0 && !requires.Cultures.Contains(_regionData[where].Culture))
        {
            return "culture";
        }

        if (requires.Port && !_regionData[where].Port)
        {
            return "port";
        }

        if (requires.Land == "held" && _regions[where].Owner < 0 || requires.Land == "wild" && _regions[where].Owner >= 0)
        {
            return "land";
        }

        return ExploreRequireObstacle(requires, where);
    }

    private bool StandsAny(int region, IReadOnlyList<ContentId> buildings)
    {
        List<int> standing = _regionRealm[region].Buildings;
        for (int i = 0; i < standing.Count; i++)
        {
            if (buildings.Contains(_buildingDefs[standing[i]].Id))
            {
                return true;
            }
        }

        return false;
    }

    private static bool NamesTerrain(IReadOnlyList<string> names, Terrain terrain)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (Enum.TryParse(names[i], ignoreCase: true, out Terrain named) && named == terrain)
            {
                return true;
            }
        }

        return false;
    }

    private static Ability AbilityOf(string name) => name switch
    {
        "valour" => Ability.Valour,
        "wisdom" => Ability.Wisdom,
        "command" => Ability.Command,
        "governance" => Ability.Governance,
        _ => Ability.Charm,
    };

    /// <summary>The chance in a hundred that the person passes the check: 50 at the difficulty, three more for every point above it, between 5 and 95.</summary>
    public int CheckChance(Character person, LifeCheck check)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(check);
        int level = SkillLevel(person.Id, check.Skill);
        int score = check.Ability is { } ability
            ? person.Get(AbilityOf(ability)) + (check.Skill is null ? 0 : level * 6)
            : 10 + level * 12;
        score += CallingBonus(person, check.Skill) + ReputeBonus(person);
        return Math.Clamp(50 + (score - check.Difficulty) * 3 / 2, 5, 95);
    }

    private bool Roll(Character person, LifeCheck? check) => check is null || Random.NextInt(100) < CheckChance(person, check);

    // ---------------------------------------------------------------- activities

    /// <summary>
    /// Why the person cannot do the activity now: the state codes of the town life ("self", "state", "jailed", "travel",
    /// "place", "encounter", "busy"), any requirement code, or "crime" for a crime in the land of the court they rule; null when they can.
    /// </summary>
    public string? ActivityObstacle(Character person, ActivityDef def) =>
        ActivityObstacle(person, def, forListing: false);

    /// <summary>Whether this activity belongs in the local list, even while busy or short on silver.</summary>
    public bool ActivityOffered(Character person, ActivityDef def) =>
        ActivityObstacle(person, def, forListing: true) is null;

    /// <summary>Whether a town can offer this activity to the traveller with their current qualifications.</summary>
    public bool ActivityOfferedAt(Character person, ActivityDef def, int town) =>
        HasTown(town) && ActivityObstacle(person, def, forListing: true, town) is null;

    private string? ActivityObstacle(Character person, ActivityDef def, bool forListing, int? target = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(def);
        int where = target ?? LocationOf(person);
        if (def.Story && (target.HasValue && where != LocationOf(person) || ReadyStoryActivity(person, def.Id, out _) < 0))
        {
            return "storyActivity";
        }

        string? state = LifeStateObstacle(person);
        if (state is not null && !(forListing && state is "busy" or "encounter"))
        {
            return state;
        }

        if (def.Crime && person.Post == CharacterPost.Ruler && _regions[where].Owner == person.Faction)
        {
            return "crime";
        }

        return RequireObstacle(person, def.Requires, def.Cost, checkSilver: !forListing, where);
    }

    /// <summary>The activities offered to the person where they stand, in content order.</summary>
    public List<ActivityDef> ActivitiesFor(Character person)
    {
        var open = new List<ActivityDef>();
        foreach (ActivityDef def in ActivityList)
        {
            if (ActivityOffered(person, def))
            {
                open.Add(def);
            }
        }

        return open;
    }

    private void DoActivity(DoActivityCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !_content.TryGetActivity(command.Activity, out ActivityDef? def) || ActivityObstacle(hero, def!) is not null)
        {
            return;
        }

        if (command.MarketShift is { } offer)
        {
            ShareMarketShift(hero, def!, offer);
            return;
        }

        PerformActivity(hero, def!);
    }

    private LifeRecord BeginActivity(Character person, ActivityDef def)
    {
        LifeRecord record = Life(person);
        person.Silver -= def.Cost;
        record.BusyUntil = Tick + def.Hours * TicksPerHour;
        return record;
    }

    /// <summary>Does the activity for the person, who must be able to (tests call it directly).</summary>
    internal void PerformActivity(Character person, ActivityDef def)
    {
        int where = LocationOf(person);
        int subject = -1;
        int storyBeat = def.Story ? ReadyStoryActivity(person, def.Id, out subject) : -1;
        if (def.Story && storyBeat < 0)
        {
            return;
        }

        LifeRecord record = BeginActivity(person, def);
        bool success = Roll(person, def.Check);
        var tally = new LifeTally(person, record.Heat);
        ApplyLife(person, null, where, success ? def.Success : def.Failure, ref tally);
        if (success && !def.Crime && tally.Item >= 0 && def.Check?.Skill == SmithingSkill)
        {
            MarkLocalCraft(person, def, tally.Item);
            WitnessChildhood(person, where, ChildhoodExample.Smithing);
        }

        if (def.Check?.Skill is { } skill)
        {
            Practise(person, SkillIndex(skill), def.Practice);
        }

        if (def.Crime && _regions[where].Owner >= 0)
        {
            AddHeat(person, success ? 3 : 10);
        }

        Note(tally.Close(Tick, LifeNoteKind.Activity, IndexOf(ActivityList, def), success, where, -1, record.Heat));
        if (success && storyBeat >= 0 && person.IsAlive)
        {
            RecordSagaBeat(storyBeat, ServiceOf(person), person, where, subject);
        }

        if (person.IsAlive && def.EncounterOdds > 0 && EncounterOf(person.Id) is null && Random.NextInt(100) < def.EncounterOdds)
        {
            DrawEncounter(person, def.Venue, where);
        }
    }

    private static int IndexOf<T>(IReadOnlyList<T> list, T item)
        where T : class
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    // ---------------------------------------------------------------- effects

    /// <summary>What the effects of one step did to the person, for the log.</summary>
    private struct LifeTally
    {
        private readonly Character _person;
        private readonly int _silver;
        private readonly int _fame;
        private readonly int _stress;
        private readonly int _heat;

        public LifeTally(Character person, int heat)
        {
            _person = person;
            _silver = person.Silver;
            _fame = person.Fame;
            _stress = person.Stress;
            _heat = heat;
            Item = -1;
            Detail = -1;
            Detail2 = -1;
            Other = -1;
        }

        public int Item { get; set; }

        public int Detail { get; set; }

        public int Detail2 { get; set; }

        public int Other { get; set; }

        public readonly LifeNote Close(int tick, LifeNoteKind kind, int def, bool success, int region, int option, int heat) =>
            new(tick, _person.Id, kind, def, success, _person.Silver - _silver, _person.Fame - _fame, _person.Stress - _stress,
                heat - _heat, Other, region, Detail, Detail2, option, Item);
    }

    private int Amount(LifeEffect effect) =>
        effect.Max is { } max && max > effect.Amount ? effect.Amount + Random.NextInt(max - effect.Amount + 1) : effect.Amount;

    private void ApplyLife(Character person, Character? other, int where, IReadOnlyList<LifeEffect> effects, ref LifeTally tally, bool skipSilver = false)
    {
        for (int e = 0; e < effects.Count && person.IsAlive; e++)
        {
            LifeEffect effect = effects[e];
            if (skipSilver && effect.Kind == LifeEffectKind.Silver)
            {
                continue;
            }

            int amount = Amount(effect);
            switch (effect.Kind)
            {
                case LifeEffectKind.Silver:
                    person.Silver = Math.Max(0, person.Silver + amount);
                    break;
                case LifeEffectKind.Fame:
                    person.Fame = Math.Max(0, person.Fame + amount);
                    break;
                case LifeEffectKind.Stress:
                    AddStress(person, amount);
                    break;
                case LifeEffectKind.Ability:
                    person.Raise(AbilityOf(effect.Ability!), amount);
                    break;
                case LifeEffectKind.Skill:
                    Practise(person, SkillIndex(effect.Skill!.Value), amount);
                    break;
                case LifeEffectKind.Heat:
                    AddHeat(person, amount);
                    break;
                case LifeEffectKind.Repute:
                    AddRepute(person, where, amount);
                    break;
                case LifeEffectKind.Relief:
                    // The region credits the court when the hero serves the region's holder.
                    int benefactor = where >= 0 && person.Faction >= 0 && person.Faction == _regions[where].Owner
                        ? person.Faction
                        : -1;
                    if (Relieve(where, amount, benefactor, effect.Hardship))
                    {
                        WitnessChildhood(person, where, ChildhoodExample.Relief);
                    }

                    break;
                case LifeEffectKind.VentureMembers:
                case LifeEffectKind.VentureLevel:
                case LifeEffectKind.VentureFame:
                    ApplyVentureEffect(person, effect.Kind, amount);
                    break;
                case LifeEffectKind.Relation:
                    if (other is { IsAlive: true })
                    {
                        person.ChangeRelation(other.Id, amount);
                        other.ChangeRelation(person.Id, amount);
                    }

                    break;
                case LifeEffectKind.Prestige:
                    AddPrestige(HouseOf(person), amount);
                    break;
                case LifeEffectKind.Item:
                    if (_content.TryGetItem(effect.Item!.Value, out ItemDef? itemDef))
                    {
                        Item item = Forge(itemDef!, person);
                        tally.Item = item.Id;
                        Record(person, DeedKind.GotItem, item.Id);
                    }

                    break;
                case LifeEffectKind.Busy:
                {
                    LifeRecord record = Life(person);
                    record.BusyUntil = Math.Max(record.BusyUntil, Tick) + amount * TicksPerHour;
                    break;
                }

                case LifeEffectKind.Jail:
                    Jail(person, Math.Max(1, amount));
                    break;
                case LifeEffectKind.Encounter:
                    if (_content.TryGetEncounter(effect.Encounter!.Value, out EncounterDef? next))
                    {
                        OpenEncounter(person, IndexOf(EncounterList, next!), where, other?.Id ?? -1);
                    }

                    break;
                case LifeEffectKind.Rumor:
                    HearRumor(person, where, ref tally);
                    break;
                case LifeEffectKind.Bribe:
                {
                    int paid = Math.Min(person.Silver, Math.Max(0, amount));
                    person.Silver -= paid;
                    int holder = _regions[where].Owner;
                    if (ValidFaction(holder))
                    {
                        _factions[holder].Silver += paid;
                    }

                    break;
                }

                case LifeEffectKind.Companion:
                    if (other is not null)
                    {
                        JoinForNothing(person, other, where);
                    }

                    break;
                case LifeEffectKind.OtherSilver:
                    if (other is { IsAlive: true })
                    {
                        other.Silver = Math.Max(0, other.Silver + amount);
                    }

                    break;
                case LifeEffectKind.OtherStress:
                    if (other is { IsAlive: true })
                    {
                        AddStress(other, amount);
                    }

                    break;
                case LifeEffectKind.OtherFame:
                    if (other is { IsAlive: true })
                    {
                        other.Fame = Math.Max(0, other.Fame + amount);
                    }

                    break;
                case LifeEffectKind.RelationRuler:
                    if (RulerOf(_regions[where].Owner) is { IsAlive: true } ruler && ruler.Id != person.Id)
                    {
                        person.ChangeRelation(ruler.Id, amount);
                        ruler.ChangeRelation(person.Id, amount);
                    }

                    break;
                case LifeEffectKind.Cache:
                    if (amount < 0)
                    {
                        Life(person).CacheRegion = -1;
                    }
                    else
                    {
                        HideCache(person, where, ref tally);
                    }

                    break;
                case LifeEffectKind.Order:
                    if (_regions[where].Owner >= 0)
                    {
                        RegionRealm realm = _regionRealm[where];
                        realm.Order = Math.Clamp(realm.Order + amount, 0, MaxOrder);
                    }

                    break;
                case LifeEffectKind.Cure:
                    person.Afflictions = Affliction.None;
                    break;
                case LifeEffectKind.Reveal:
                    RevealNear(person, where, Math.Max(1, amount));
                    break;
                case LifeEffectKind.Chart:
                    ChartAround(person, where, Math.Max(1, amount));
                    break;
                case LifeEffectKind.Lore:
                    HearTale(person, effect.Lore!.Value, where);
                    break;
                case LifeEffectKind.SellWares:
                    tally.Detail = SellWares(person, amount);
                    break;
            }
        }
    }

    private void Jail(Character person, int days)
    {
        LifeRecord record = Life(person);
        int until = Tick + days * TicksPerDay;
        record.JailedUntil = Math.Max(record.JailedUntil, until);
        record.BusyUntil = Math.Max(record.BusyUntil, until);
        person.TravelTo = -1;
        person.ArriveTick = -1;
        AddStress(person, 4 + days * 2);
    }

    /// <summary>A drifter standing with the person rides with them without asking a fee, when the company has room.</summary>
    private void JoinForNothing(Character hero, Character person, int where)
    {
        string? why = CompanionObstacle(hero, person);
        if (why is not (null or "silver") || !IsHero(hero.Id))
        {
            return;
        }

        person.Post = CharacterPost.Companion;
        person.Faction = -1;
        person.Follows = hero.Id;
        person.Region = where;
        person.Army = -1;
        person.Governs = -1;
        JoinWithBackground(person);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CompanionJoined, where, -1, -1, hero.Faction, person.Id, hero.Id));
        Record(person, DeedKind.JoinedCompany, hero.Id);
        Record(hero, DeedKind.TookCompanion, person.Id);
    }

    // ---------------------------------------------------------------- rumours and caches

    private void HearRumor(Character person, int where, ref LifeTally tally)
    {
        // Gather what is true and worth the telling, then pick one; the order of the kinds is fixed.
        var kinds = new List<RumorKind>(6);
        int outlaws = -1;
        for (int i = 0; i < _armies.Count && outlaws < 0; i++)
        {
            if (_armies[i].IsAlive && _armies[i].Outlaw && _armies[i].Node >= 0)
            {
                outlaws = i;
            }
        }

        if (outlaws >= 0)
        {
            kinds.Add(RumorKind.Outlaws);
        }

        int talent = -1;
        int best = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character p = _people[i];
            if (p.Id != person.Id && p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(Day, DaysPerYear) && p.AbilitySum > best)
            {
                best = p.AbilitySum;
                talent = p.Id;
            }
        }

        if (talent >= 0)
        {
            kinds.Add(RumorKind.Talent);
        }

        int treasure = -1;
        for (int i = 0; i < _items.Count && treasure < 0; i++)
        {
            if (_items[i].Owner < 0 && _items[i].Region >= 0)
            {
                treasure = i;
            }
        }

        if (treasure >= 0)
        {
            kinds.Add(RumorKind.Treasure);
        }

        int warA = -1;
        int warB = -1;
        for (int a = 0; a < _factions.Length && warA < 0; a++)
        {
            for (int b = a + 1; b < _factions.Length; b++)
            {
                if (RulerOf(a) is not null && RulerOf(b) is not null && AtWar(a, b))
                {
                    warA = a;
                    warB = b;
                    break;
                }
            }
        }

        if (warA >= 0)
        {
            kinds.Add(RumorKind.War);
        }

        kinds.Add(RumorKind.Cache);
        kinds.Add(RumorKind.Wealth);
        int hardTimes = NearHardship(where);
        if (hardTimes >= 0)
        {
            kinds.Add(RumorKind.Hardship);
        }

        RumorKind kind = kinds[Random.NextInt(kinds.Count)];
        int region = where;
        int detail = -1;
        int detail2 = -1;
        int other = -1;
        switch (kind)
        {
            case RumorKind.Outlaws:
            {
                // A random band rather than the first, so the tavern does not repeat itself.
                var bands = new List<int>();
                for (int i = 0; i < _armies.Count; i++)
                {
                    if (_armies[i].IsAlive && _armies[i].Outlaw && _armies[i].Node >= 0)
                    {
                        bands.Add(i);
                    }
                }

                Army band = _armies[bands[Random.NextInt(bands.Count)]];
                region = RegionOf(band);
                detail = band.Id;
                detail2 = BountyOf(band);
                other = band.General;
                break;
            }

            case RumorKind.Talent:
                other = talent;
                region = _people[talent].Region;
                break;
            case RumorKind.Treasure:
                detail = treasure;
                region = _items[treasure].Region;
                break;
            case RumorKind.War:
                detail = warA;
                detail2 = warB;
                break;
            case RumorKind.Cache:
                HideCache(person, where, ref tally);
                return;
            case RumorKind.Hardship:
                region = _hardships[hardTimes].Region;
                detail = _hardships[hardTimes].Def;
                detail2 = Math.Max(0, _hardships[hardTimes].Until - Day);
                break;
            case RumorKind.Wealth:
            {
                int richest = where;
                int income = RegionIncome(where);
                int[] links = _links[where];
                for (int i = 0; i < links.Length; i++)
                {
                    if (!_sea[links[i]] && RegionIncome(links[i]) > income)
                    {
                        income = RegionIncome(links[i]);
                        richest = links[i];
                    }
                }

                region = richest;
                detail = income;
                break;
            }
        }

        tally.Other = other;
        Note(new LifeNote(Tick, person.Id, LifeNoteKind.Rumor, (int)kind, true, Other: other, Region: region, Detail: detail, Detail2: detail2));
    }

    /// <summary>The person learns of a cache hidden in a land region one or two links away.</summary>
    private void HideCache(Character person, int where, ref LifeTally tally)
    {
        var near = new List<int>();
        int[] links = _links[where];
        for (int i = 0; i < links.Length; i++)
        {
            if (!_sea[links[i]])
            {
                near.Add(links[i]);
            }

            int[] further = _links[links[i]];
            for (int j = 0; j < further.Length; j++)
            {
                if (!_sea[further[j]] && further[j] != where && !near.Contains(further[j]))
                {
                    near.Add(further[j]);
                }
            }
        }

        near.Sort();
        int region = near.Count == 0 ? where : near[Random.NextInt(near.Count)];
        Life(person).CacheRegion = region;
        tally.Detail = region;
        Note(new LifeNote(Tick, person.Id, LifeNoteKind.Rumor, (int)RumorKind.Cache, true, Region: region, Detail: region));
    }

    // ---------------------------------------------------------------- daily

    private void LifeDaily()
    {
        for (int i = _activeEncounters.Count - 1; i >= 0; i--)
        {
            ActiveEncounter active = _activeEncounters[i];
            if (Day > active.ExpiresDay || !_people[active.Person].IsAlive)
            {
                _activeEncounters.RemoveAt(i);
            }
        }

        foreach (LifeRecord record in _lives.Values)
        {
            Character person = _people[record.Person];
            if (!person.IsAlive)
            {
                continue;
            }

            int where = LocationOf(person);
            if (record.Heat > 0)
            {
                record.Heat = Math.Max(0, record.Heat - (where >= 0 && _regions[where].Owner >= 0 ? 1 : 2));
            }

            for (int a = record.Asked.Count - 1; a >= 0; a--)
            {
                LifeAsked asked = record.Asked[a];
                int askedDay = asked.Interaction is MarketShiftRegionKey or MarketSackOpenedKey ? asked.Day / TicksPerDay : asked.Day;
                if (Day - askedDay > 60)
                {
                    record.Asked.RemoveAt(a);
                }
            }

            if (record.Heat >= WantedHeat && where >= 0 && _regions[where].Owner >= 0 && person.Army < 0 && !IsJailed(person)
                && _regions[where].Owner != person.Faction && Random.NextInt(100) < record.Heat / (ReputeIn(person.Id, where) >= HidingRepute ? 10 : 5))
            {
                Arrest(person, record, where);
            }
        }

        // Heroes who came somewhere new may meet something on the way in.
        for (int h = 0; h < _heroes.Count; h++)
        {
            Character hero = _people[_heroes[h]];
            if (!hero.IsAlive)
            {
                continue;
            }

            LifeRecord record = Life(hero);
            int where = LastReachedRegion(hero);
            if (where == record.LastRegion)
            {
                continue;
            }

            int cameFrom = record.LastRegion;
            record.LastRegion = where;
            if (where >= 0 && !_sea[where] && LifeStateObstacle(hero) is null or "busy" && EncounterOf(hero.Id) is null
                && Random.NextInt(100) < ArrivalEncounterOdds)
            {
                _arrivalGround = cameFrom >= 0 && cameFrom < _regions.Length && IsRoad(cameFrom, where) ? "road" : "wild";
                DrawEncounter(hero, "road", where);
                _arrivalGround = null;
            }
        }

        CallingsDaily();
        ReputeDaily();
        VenturesDaily();
        VentureHappeningsDaily();
        TownFolkDaily();
        HardshipsDaily();
    }

    private void Arrest(Character person, LifeRecord record, int where)
    {
        int holder = _regions[where].Owner;
        int fine = record.Heat * 2;
        int paid = Math.Min(person.Silver, fine);
        person.Silver -= paid;
        if (ValidFaction(holder))
        {
            _factions[holder].Silver += paid;
        }

        int days = paid >= fine ? 0 : 1 + record.Heat / 25;
        if (days > 0)
        {
            Jail(person, days);
        }

        record.Heat /= 2;
        AddStress(person, 6);
        if (person.Faction >= 0 && RulerOf(person.Faction) is { IsAlive: true } lord && lord.Id != person.Id)
        {
            lord.ChangeRelation(person.Id, -8);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Arrested, where, -1, -1, holder, person.Id, Value: days, Amount: paid));
        Note(new LifeNote(Tick, person.Id, LifeNoteKind.Arrest, days, false, Silver: -paid, Region: where, Detail: holder));
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteLifeHash(StateHasher hasher)
    {
        hasher.Add(_lives.Count);
        foreach (LifeRecord record in _lives.Values)
        {
            hasher.Add(record.Person);
            hasher.Add(record.Practice.Length);
            for (int i = 0; i < record.Practice.Length; i++)
            {
                hasher.Add(record.Practice[i]);
            }

            hasher.Add(record.Heat);
            hasher.Add(record.BusyUntil);
            hasher.Add(record.JailedUntil);
            hasher.Add(record.CacheRegion);
            hasher.Add(record.LastRegion);
            hasher.Add(record.Calling);
            hasher.Add(record.CallingRank);
            hasher.Add(record.ExamDay);
            hasher.Add(record.Repute.Count);
            foreach (KeyValuePair<int, int> repute in record.Repute)
            {
                hasher.Add(repute.Key);
                hasher.Add(repute.Value);
            }

            hasher.Add(record.Asked.Count);
            for (int i = 0; i < record.Asked.Count; i++)
            {
                hasher.Add(record.Asked[i].Other);
                hasher.Add(record.Asked[i].Interaction);
                hasher.Add(record.Asked[i].Day);
            }
        }

        hasher.Add(_activeEncounters.Count);
        for (int i = 0; i < _activeEncounters.Count; i++)
        {
            ActiveEncounter active = _activeEncounters[i];
            hasher.Add(active.Id);
            hasher.Add(active.Person);
            hasher.Add(active.Def);
            hasher.Add(active.Scene);
            hasher.Add(active.Other);
            hasher.Add(active.Region);
            hasher.Add(active.ExpiresDay);
            hasher.Add(active.Venture);
        }

        hasher.Add(_ventures.Count);
        for (int i = 0; i < _ventures.Count; i++)
        {
            Venture venture = _ventures[i];
            hasher.Add(venture.Id);
            hasher.Add(venture.Def);
            hasher.Add(venture.Owner);
            hasher.Add(venture.Region);
            hasher.Add(venture.FoundedDay);
            hasher.Add(venture.Level);
            hasher.Add(venture.Members);
            hasher.Add(venture.Earned);
        }

        hasher.Add(_nextEncounterId);
        hasher.Add(_nextVentureId);
        HashHardships(hasher);
    }

    private void SaveLife(SimWriter writer)
    {
        writer.WriteInt32(_lives.Count);
        foreach (LifeRecord record in _lives.Values)
        {
            writer.WriteInt32(record.Person);
            writer.WriteInt32(record.Practice.Length);
            for (int i = 0; i < record.Practice.Length; i++)
            {
                writer.WriteInt32(record.Practice[i]);
            }

            writer.WriteInt32(record.Heat);
            writer.WriteInt32(record.BusyUntil);
            writer.WriteInt32(record.JailedUntil);
            writer.WriteInt32(record.CacheRegion);
            writer.WriteInt32(record.LastRegion);
            writer.WriteInt32(record.Calling);
            writer.WriteInt32(record.CallingRank);
            writer.WriteInt32(record.ExamDay);
            writer.WriteInt32(record.Repute.Count);
            foreach (KeyValuePair<int, int> repute in record.Repute)
            {
                writer.WriteInt32(repute.Key);
                writer.WriteInt32(repute.Value);
            }

            writer.WriteInt32(record.Asked.Count);
            for (int i = 0; i < record.Asked.Count; i++)
            {
                writer.WriteInt32(record.Asked[i].Other);
                writer.WriteInt32(record.Asked[i].Interaction);
                writer.WriteInt32(record.Asked[i].Day);
            }
        }

        writer.WriteInt32(_activeEncounters.Count);
        for (int i = 0; i < _activeEncounters.Count; i++)
        {
            ActiveEncounter active = _activeEncounters[i];
            writer.WriteInt32(active.Id);
            writer.WriteInt32(active.Person);
            writer.WriteInt32(active.Def);
            writer.WriteInt32(active.Scene);
            writer.WriteInt32(active.Other);
            writer.WriteInt32(active.Region);
            writer.WriteInt32(active.ExpiresDay);
            writer.WriteInt32(active.Venture);
        }

        writer.WriteInt32(_ventures.Count);
        for (int i = 0; i < _ventures.Count; i++)
        {
            Venture venture = _ventures[i];
            writer.WriteInt32(venture.Id);
            writer.WriteInt32(venture.Def);
            writer.WriteInt32(venture.Owner);
            writer.WriteInt32(venture.Region);
            writer.WriteInt32(venture.FoundedDay);
            writer.WriteInt32(venture.Level);
            writer.WriteInt32(venture.Members);
            writer.WriteInt32(venture.Earned);
        }

        writer.WriteInt32(_nextEncounterId);
        writer.WriteInt32(_nextVentureId);
        SaveHardships(writer);
    }

    private void LoadLife(SimReader reader)
    {
        _lives.Clear();
        int lives = reader.ReadInt32();
        for (int n = 0; n < lives; n++)
        {
            int person = reader.ReadInt32();
            int skills = reader.ReadInt32();
            var record = new LifeRecord(person, Math.Max(skills, SkillList.Count));
            for (int i = 0; i < skills; i++)
            {
                int practice = reader.ReadInt32();
                if (i < record.Practice.Length)
                {
                    record.Practice[i] = practice;
                }
            }

            record.Heat = reader.ReadInt32();
            record.BusyUntil = reader.ReadInt32();
            record.JailedUntil = reader.ReadInt32();
            record.CacheRegion = reader.ReadInt32();
            record.LastRegion = reader.ReadInt32();
            record.Calling = reader.ReadInt32();
            record.CallingRank = reader.ReadInt32();
            record.ExamDay = reader.ReadInt32();
            int reputes = reader.ReadInt32();
            for (int i = 0; i < reputes; i++)
            {
                int region = reader.ReadInt32();
                record.Repute[region] = reader.ReadInt32();
            }

            int asked = reader.ReadInt32();
            for (int i = 0; i < asked; i++)
            {
                record.Asked.Add(new LifeAsked(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
            }

            _lives.Add(person, record);
        }

        _activeEncounters.Clear();
        int encounters = reader.ReadInt32();
        for (int i = 0; i < encounters; i++)
        {
            int id = reader.ReadInt32();
            int person = reader.ReadInt32();
            int def = reader.ReadInt32();
            int scene = reader.ReadInt32();
            int other = reader.ReadInt32();
            int region = reader.ReadInt32();
            int expires = reader.ReadInt32();
            _activeEncounters.Add(new ActiveEncounter(id, person, def, other, region, expires) { Scene = scene, Venture = reader.ReadInt32() });
        }

        _ventures.Clear();
        int ventures = reader.ReadInt32();
        for (int i = 0; i < ventures; i++)
        {
            var venture = new Venture(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32())
            {
                Level = reader.ReadInt32(),
                Members = reader.ReadInt32(),
                Earned = reader.ReadInt32(),
            };
            _ventures.Add(venture);
        }

        _nextEncounterId = reader.ReadInt32();
        _nextVentureId = reader.ReadInt32();
        LoadHardships(reader);
        _lifeNotes.Clear();
    }
}
