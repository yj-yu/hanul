using Hanul.Sim.Battle;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The people of the campaign: each faction's court (ruler, generals, governors, courtiers and their families), the
/// drifters waiting in taverns and the prisoners of war. The daily step ages them, moves their loyalty, lets couples
/// have children and sends the disloyal away; battles make and break generals. Everything here is hashed and saved.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Campaign days in a year when the calendar does not say: four seasons of 24 days.</summary>
    public const int DefaultDaysPerYear = 96;

    /// <summary>Silver each treasury opens with.</summary>
    public const int StartingSilver = 500;

    /// <summary>Days a refused recruiter or suitor waits before trying the same person again.</summary>
    public const int RefusalDays = 10;

    /// <summary>Below this loyalty a courtier may walk out any day.</summary>
    public const int LeavingLoyalty = 25;

    /// <summary>Children a couple can have.</summary>
    public const int MaxChildren = 6;

    /// <summary>One in this many days an unmarried court member looks for a spouse of their own.</summary>
    public const int CourtshipOdds = 150;

    /// <summary>Court members marry of their own accord between these ages; outside them only a proposal does.</summary>
    public const int CourtshipMinAge = 18;

    public const int CourtshipMaxAge = 50;

    private static readonly int TraitCount = Enum.GetValues<CharacterTrait>().Length;

    private readonly List<Character> _people = new();

    private void AddPerson(Character person)
    {
        _people.Add(person);
        person.TravelStatusChanged = _onTravelStatusChanged ??= SetTraveller;
        if (person.TravelTo >= 0)
        {
            SetTraveller(person.Id, true);
        }
    }

    /// <summary>Everyone who ever lived in this world, by id; the dead stay so chronicles can name them.</summary>
    public IReadOnlyList<Character> People => _people;

    /// <summary>Campaign days in a year: one turn of the calendar, or <see cref="DefaultDaysPerYear"/> without one.</summary>
    public int DaysPerYear => _calendar is null || _calendar.YearDays <= 0 ? DefaultDaysPerYear : _calendar.YearDays;

    public Character? CharacterById(int id) => id >= 0 && id < _people.Count ? _people[id] : null;

    public int AgeOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.AgeAt(Day, DaysPerYear);
    }

    public Character? RulerOf(int faction) =>
        faction >= 0 && faction < _factions.Length ? CharacterById(_factions[faction].Ruler) : null;

    /// <summary>The region a person is in: with the army they lead, beside the hero they ride with, or where they stand; -1 only for a general whose army is gone.</summary>
    public int LocationOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (person.Follows >= 0 && CharacterById(person.Follows) is { IsAlive: true, Follows: < 0 } leader)
        {
            return LocationOf(leader);
        }

        if (person.Army >= 0)
        {
            Army? army = ArmyById(person.Army);
            if (army is not null && army.IsAlive)
            {
                return RegionOf(army);
            }
        }

        return person.Region;
    }

    public Character? GovernorOf(int region)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Governs == region)
            {
                return person;
            }
        }

        return null;
    }

    public int OwnedRegions(int faction)
    {
        int count = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == faction)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// The faction's seat: a minor lord's own seat while it holds it, else its culture's capital while it holds it,
    /// else its best-fed region, or -1 when it holds no ground.
    /// </summary>
    public int CapitalOf(int faction)
    {
        if (faction < 0 || faction >= _factions.Length)
        {
            return -1;
        }

        int own = _factions[faction].Seat;
        if (own >= 0 && _regions[own].Owner == faction)
        {
            return own;
        }

        ContentId culture = _factions[faction].Culture;
        int best = -1;
        int bestFood = -1;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner != faction)
            {
                continue;
            }

            if (_regionData[r].Capital && _regionData[r].Culture == culture)
            {
                return r;
            }

            if (_regionData[r].Food > bestFood)
            {
                best = r;
                bestFood = _regionData[r].Food;
            }
        }

        return best;
    }

    /// <summary>Silver a drifter asks to enter service: more for ability and renown.</summary>
    public static int RecruitCost(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return 40 + person.AbilitySum / 2 + person.Fame;
    }

    /// <summary>Percent chance a drifter takes the faction's offer: the ruler's charm and fame, the drifter's nature and how they feel about the ruler.</summary>
    public int RecruitChance(int faction, Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        Character? ruler = RulerOf(faction);
        int chance = 35 + (ruler?.Charm ?? 20) / 2;
        if (person.HasTrait(CharacterTrait.Greedy))
        {
            chance += 15;
        }

        if (person.HasTrait(CharacterTrait.Ambitious))
        {
            chance += OwnedRegions(faction) * 2 - 10;
        }

        if (person.HasTrait(CharacterTrait.Loyal))
        {
            chance -= 10;
        }

        if (ruler is not null)
        {
            chance += person.RelationWith(ruler.Id) / 2;
            chance += (int)(HouseOf(ruler)?.Rank ?? HouseRank.Common) * 3;
            if (ruler.Fame > 60)
            {
                chance += 10;
            }
        }

        return Math.Clamp(chance, 5, 95);
    }

    /// <summary>True while one of the faction's field armies rests in the region.</summary>
    public bool FactionArmyAt(int region, int faction)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && !army.Militia && army.Node == region && army.Faction == faction)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Battle numbers for the general of an army: the culture's archetype scaled by the person's valour (70 is the
    /// archetype itself, each point one percent of hp and attack) and steadied by their command, then raised by the
    /// gear they wear and the companions riding with them, and cut by hunger and weariness when the general is a played
    /// hero who rode out unfed or unrested. An army nobody leads fights with the plain archetype.
    /// </summary>
    public GeneralStats GeneralStatsFor(Army army, bool? equipSignature = null, ContentId? signaturePath = null,
        int? signatureSlot = null, ContentId? secondSignaturePath = null)
    {
        ArgumentNullException.ThrowIfNull(army);
        return FieldStats(army, CharacterById(army.General), equipSignature, signaturePath, signatureSlot, secondSignaturePath);
    }

    /// <summary>Preview command without temporarily moving a person, their gear or their officers.</summary>
    public GeneralStats PreviewCommand(Army army, Character candidate)
    {
        ArgumentNullException.ThrowIfNull(army);
        ArgumentNullException.ThrowIfNull(candidate);
        return FieldStats(army, candidate, null, null, null, null);
    }

    private GeneralStats FieldStats(Army army, Character? general, bool? equipSignature,
        ContentId? signaturePath, int? signatureSlot, ContentId? secondSignaturePath)
    {
        GeneralStats stats = BattleSetup.GeneralStatsOf(_content, army.Culture);
        if (general is null || !general.IsAlive)
        {
            return stats;
        }

        int valour = EffectiveAbility(general, Ability.Valour);
        int command = EffectiveAbility(general, Ability.Command);
        (int gearHp, int gearAttack, int gearDefense, int gearSpeed) = GearBonus(general, stats);
        (int companyHp, int companyAttack, int companyDefense) = CompanionBonus(general);
        (int officerHp, int officerAttack, int officerDefense) = OfficerBonus(army);
        companyHp += officerHp;
        companyAttack += officerAttack;
        companyDefense += officerDefense;
        int condition = ConditionPercent(general);
        int hp = (stats.Hp * (30 + valour) / 100 + gearHp) * (100 + companyHp) / 100 * condition / 100;
        int attack = (stats.Attack * (30 + valour) / 100 + gearAttack) * (100 + companyAttack) / 100 * condition / 100;
        int defense = stats.Defense + (command - 50) / 10 + gearDefense + companyDefense;
        Fix64 speed = stats.Speed * Fix64.FromFraction(Math.Max(40, 100 + gearSpeed), 100);
        return stats with
        {
            Hp = Math.Max(100, hp),
            Attack = Math.Max(5, attack),
            Defense = Math.Max(0, defense),
            Speed = speed,
            Skills = GrownSkills(general, stats.Skills, equipSignature, signaturePath, signatureSlot, secondSignaturePath),
        };
    }

    /// <summary>
    /// Culture skills and learned signatures grow with victories and practice.
    /// </summary>
    public IReadOnlyList<GeneralSkill> GrownSkills(Character person, IReadOnlyList<GeneralSkill> skills, bool? equipSignature = null,
        ContentId? signaturePath = null, int? signatureSlot = null, ContentId? secondSignaturePath = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(skills);
        int rank = SkillPaths.RankFor(person.Victories);
        SkillPathDef? learnedPath = equipSignature == false ? null : signaturePath is { } chosen
            ? KnowsTechnique(person, chosen) ? FindTechniquePath(chosen) : null : LearnedTechniquePath(person);
        TrainingTechniqueDef? technique = learnedPath?.Technique;
        if (technique is not null && learnedPath is not null && equipSignature == true && signatureSlot is 0 or 1
            && secondSignaturePath is { } second && KnowsTechnique(person, second)
            && FindTechniquePath(second) is { Technique: { } other } otherPath && technique.Skill.Kind != other.Skill.Kind)
        {
            GeneralSkill firstSkill = GrowTechnique(learnedPath, technique, rank, TechniquePractice(person, technique));
            GeneralSkill secondSkill = GrowTechnique(otherPath, other, rank, TechniquePractice(person, other));
            return signatureSlot == 0 ? [firstSkill, secondSkill] : [secondSkill, firstSkill];
        }

        if (technique is null && skills.Count == 0)
        {
            return skills;
        }

        int techniqueSlot = technique is null ? -1
            : signatureSlot is int requested && CanPlaceSignature(skills, technique.Skill, requested)
                ? requested : TechniqueSlot(skills, technique.Skill);
        if (techniqueSlot >= 0 && techniqueSlot < skills.Count && !(equipSignature ?? !_preferCultureSkill.Contains(person.Id)))
        {
            techniqueSlot = -1;
        }

        if (techniqueSlot < 0 && rank == 0)
        {
            return skills;
        }

        var grown = new GeneralSkill[Math.Max(skills.Count, techniqueSlot + 1)];
        for (int slot = 0; slot < grown.Length; slot++)
        {
            grown[slot] = slot == techniqueSlot && learnedPath is not null && technique is not null
                ? GrowTechnique(learnedPath, technique, rank, TechniquePractice(person, technique))
                : GrowCultureSkill(person, skills[slot], slot, rank);
        }

        return grown;
    }

    /// <summary>The path a person grows a skill of this kind along, or null when no path fits it.</summary>
    public SkillPathDef? SkillPathOf(Character person, GeneralSkillKind kind, int slot)
    {
        ArgumentNullException.ThrowIfNull(person);
        IReadOnlyList<SkillPathDef> paths = _content.CultureSkillPaths;
        SkillPathDef? best = null;
        int bestScore = int.MinValue;
        int fitting = 0;
        for (int i = 0; i < paths.Count; i++)
        {
            fitting += paths[i].Fits(kind) ? 1 : 0;
        }

        if (fitting == 0)
        {
            return null;
        }

        Soul? soul = SoulOf(person.Id);
        int pick = (person.Id + slot) % fitting;
        int seen = 0;
        for (int i = 0; i < paths.Count; i++)
        {
            if (!paths[i].Fits(kind))
            {
                continue;
            }

            // Without a temperament the person's id spreads them over the paths; the second skill leans to the next one.
            int score = soul is { Tempered: true } ? soul.Facets[(int)paths[i].Facet] * 4 - (seen == (slot % fitting) ? 0 : 1) : (seen == pick ? 1 : 0);
            if (score > bestScore)
            {
                best = paths[i];
                bestScore = score;
            }

            seen++;
        }

        return best;
    }

    private static bool AdultPost(CharacterPost post) =>
        post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor or CharacterPost.Ruler or CharacterPost.Captain or CharacterPost.Chief;

    /// <summary>The posts of grown people outside every court.</summary>
    private static bool RoadPost(CharacterPost post) =>
        post is CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief or CharacterPost.Companion;

    private bool ValidFaction(int faction) => faction >= 0 && faction < _factions.Length;

    // ---------------------------------------------------------------- generation

    private void CreatePeople(CampaignSetup setup)
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            GenerateCourt(f, setup);
        }

        for (int i = 0; i < setup.Drifters; i++)
        {
            int region = _landRegions[Random.NextInt(_landRegions.Length)];
            Culture culture = _content.GetCulture(_regionData[region].Culture);
            Character drifter = NewPerson(culture, faction: -1, Random.NextInt(16, 41), CharacterPost.Drifter, region, opening: setup);
            drifter.Fame = Random.NextInt(0, 15);
            drifter.Silver = 60 + Random.NextInt(121);
            if (Random.NextInt(5) == 0 && DrawItem(null, 1, 1) is { } ware)
            {
                Forge(ware, drifter);
            }
        }

        AssignDrifterBackgrounds();
    }

    /// <summary>A ruler and perhaps a family, a general for every army, a governor for every region but the seat, and four courtiers.</summary>
    private void GenerateCourt(int f, CampaignSetup setup)
    {
        Faction faction = _factions[f];
        Culture culture = _content.GetCulture(faction.Culture);
        int seat = CapitalOf(f);
        if (seat < 0)
        {
            for (int i = 0; i < _armies.Count && seat < 0; i++)
            {
                if (_armies[i].Faction == f)
                {
                    seat = RegionOf(_armies[i]);
                }
            }
        }

        seat = Math.Max(0, seat);
        faction.Silver = StartingSilver;

        Character ruler = NewPerson(culture, f, Random.NextInt(35, 56), CharacterPost.Ruler, seat,
            bias: new[] { Ability.Command, Ability.Governance, Ability.Charm }, opening: setup);
        ruler.Loyalty = Character.MaxLoyalty;
        ruler.Fame = 50;
        faction.Ruler = ruler.Id;
        if (HouseOf(ruler) is { } dynasty)
        {
            // The ruling house starts with a name: notable at least, greater with every region it holds.
            dynasty.Prestige = House.NotablePrestige + OwnedRegions(f) * 10;
            dynasty.Seat = seat;
        }

        if (DrawItem(culture.Id, 3, 3) is { } relic)
        {
            // Every dynasty keeps one treasure of its culture; it follows the headship, not the spouse or the victor.
            Forge(relic, ruler, heirloomHouse: ruler.House);
        }

        if (Random.NextInt(4) < 3)
        {
            Sex sex = ruler.Sex == Sex.Male ? Sex.Female : Sex.Male;
            Character spouse = NewPerson(culture, f, Random.NextInt(30, 52), CharacterPost.Courtier, seat,
                sex, new[] { Ability.Charm, Ability.Wisdom }, opening: setup);
            spouse.Loyalty = 90;
            int children = Random.NextInt(0, 4);
            var births = new int[children];
            int wedDay = Day - 2 * DaysPerYear;
            for (int c = 0; c < children; c++)
            {
                int age = Random.NextInt(0, 23);
                births[c] = Day - age * DaysPerYear - Random.NextInt(DaysPerYear);
                wedDay = Math.Min(wedDay, births[c] - DaysPerYear / 2);
            }

            // The wedding is dated before the first child, so the chronicle reads in order.
            Marry(ruler, spouse, wedDay);
            for (int c = 0; c < children; c++)
            {
                CreateChild(ruler, spouse, births[c], f, seat, setup);
            }
        }

        Ability? previous = null;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.Faction != f || !army.IsAlive || army.Militia || army.General >= 0)
            {
                continue;
            }

            HeroSetup? pick = setup.Commander is { } entry && entry.Army == army.Id ? entry.Officer : null;
            Character general = NewPerson(culture, f, Random.NextInt(25, 51), CharacterPost.General, -1,
                bias: setup.OfficerTraining ? null : [Ability.Valour, Ability.Command, Ability.Valour],
                draft: pick, previous: previous, opening: setup);
            previous = general.BestAbility();
            general.Army = army.Id;
            army.General = general.Id;
            general.Loyalty = Random.NextInt(60, 91);
            general.Fame = Random.NextInt(10, 31);
            general.Silver = Random.NextInt(60);
            AddPrestige(HouseOf(general), 10);
            if (Random.NextInt(2) == 0 && DrawItem(culture.Id, 1, 2) is { } arms)
            {
                Forge(arms, general);
            }
        }

        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner != f || r == seat)
            {
                continue;
            }

            Character governor = NewPerson(culture, f, Random.NextInt(28, 58), CharacterPost.Governor, r,
                bias: new[] { Ability.Governance, Ability.Wisdom, Ability.Governance }, opening: setup);
            governor.Governs = r;
            governor.Loyalty = Random.NextInt(55, 86);
            governor.Silver = Random.NextInt(60);
            AddPrestige(HouseOf(governor), 8);
        }

        for (int i = 0; i < 4; i++)
        {
            var bias = new[] { (Ability)Random.NextInt(Character.AbilityCount), (Ability)Random.NextInt(Character.AbilityCount) };
            Character courtier = NewPerson(culture, f, Random.NextInt(18, 45), CharacterPost.Courtier, seat, bias: bias, opening: setup);
            courtier.Loyalty = Random.NextInt(50, 81);
            courtier.Fame = Random.NextInt(0, 11);
            courtier.Silver = Random.NextInt(40);
        }
    }

    private string OpeningName(CampaignSetup? setup, Culture culture, string family, string given)
    {
        if (setup?.OfficerTraining != true)
        {
            return given;
        }

        // Explicitly named characters win ties. Name revisions must never consume the world's next roll.
        HeroSetup? reserved = setup.Commander?.Officer;
        bool Taken(string name) =>
            (reserved?.Culture == culture.Id && reserved.FamilyName.Trim() == family && reserved.GivenName.Trim() == name)
            || _people.Any(p => p.Culture == culture.Id && p.FamilyName == family && p.GivenName == name);
        var local = new DeterministicRandom(Seed ^ (ulong)_people.Count ^ 0x4E414D45UL);
        return CommanderDraft.RefineName(culture, family, given, local, Taken);
    }

    /// <summary>A grown person of the culture: named by its rules, abilities 15..60 plus 15 for each bias, two traits.</summary>
    private Character NewPerson(Culture culture, int faction, int age, CharacterPost post, int region, Sex? sex = null, Ability[]? bias = null,
        OpeningCourtPerson? named = null, HeroSetup? draft = null, Ability? previous = null, CampaignSetup? opening = null)
    {
        int birthDay = Day - age * DaysPerYear - Random.NextInt(DaysPerYear);
        Sex drawn = named?.Sex ?? sex ?? (Random.NextBool() ? Sex.Male : Sex.Female);
        string given = named?.Given ?? PersonNames.Given(culture, Random);
        string family;
        House? house;
        if (named is null)
        {
            house = PickHouse(culture, faction, out family);
        }
        else
        {
            family = named.Family;
            house = null;
        }
        if (draft is not null)
        {
            family = draft.FamilyName.Trim();
            given = draft.GivenName.Trim();
            drawn = draft.Sex;
            birthDay += (age - draft.Age) * DaysPerYear;
            house = FindHouse(culture.Id, family);
        }
        else if (named is null)
        {
            given = OpeningName(opening, culture, family, given);
        }

        var person = new Character(_people.Count, culture.Id, drawn, given, family, culture.NameRules.FamilyFirst, culture.NameRules.Separator, birthDay)
        {
            Faction = faction,
            Post = post,
            Region = region,
        };
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            person.Set((Ability)a, 15 + Random.NextInt(46));
        }

        if (bias is not null)
        {
            for (int b = 0; b < bias.Length; b++)
            {
                person.Raise(bias[b], 15);
            }
        }

        DrawTraits(person);
        if (draft is not null)
        {
            person.TraitA = draft.TraitA;
            person.TraitB = draft.TraitB;
            for (int a = 0; a < Character.AbilityCount; a++)
            {
                person.Set((Ability)a, draft.Abilities[a]);
            }
        }
        else if (post == CharacterPost.General && opening?.OfficerTraining == true)
        {
            CommanderDraft.TrainFounder(person, previous);
        }

        FounderBlood(person);
        ChosenLooks(person, draft?.Looks);
        AddPerson(person);
        if (house is null)
        {
            FoundHouse(family, culture.Id, person);
        }
        else
        {
            JoinHouse(person, house);
        }

        return person;
    }

    private void DrawTraits(Character person)
    {
        int first = Random.NextInt(TraitCount);
        int second = Random.NextInt(TraitCount - 1);
        if (second >= first)
        {
            second++;
        }

        person.TraitA = (CharacterTrait)first;
        person.TraitB = (CharacterTrait)second;
    }

    /// <summary>A child of two people: the father's house, abilities seeded from both parents, one trait often inherited; grown up already when born before today.</summary>
    private Character NewChild(Character father, Character mother, int birthDay, int faction, int region) =>
        CreateChild(father, mother, birthDay, faction, region, null);

    private Character CreateChild(Character father, Character mother, int birthDay, int faction, int region, CampaignSetup? opening)
    {
        Culture culture = _content.GetCulture(father.Culture);
        Sex sex = Random.NextBool() ? Sex.Male : Sex.Female;
        string given = OpeningName(opening, culture, father.FamilyName, PersonNames.Given(culture, Random));
        var child = new Character(_people.Count, father.Culture, sex, given, father.FamilyName, father.FamilyFirst, father.Separator, birthDay)
        {
            Faction = faction,
            Region = region,
            Father = father.Id,
            Mother = mother.Id,
            Post = CharacterPost.Child,
            Loyalty = 70,
        };
        // The blood first: the aptitudes it gives set where the abilities start and how fast they grow.
        InheritBlood(child, father, mother);
        InheritLooks(child, father, mother);
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            child.Set((Ability)a, EffectiveAptitude(child, (Ability)a) * 2 + Random.NextInt(2, 8));
        }

        AddBloodAbilities(child);

        // Blood tells: each of the parents' four traits has three chances in ten to pass down; the rest is drawn fresh.
        CharacterTrait[] pool = { father.TraitA, father.TraitB, mother.TraitA, mother.TraitB };
        CharacterTrait? inheritedA = null;
        CharacterTrait? inheritedB = null;
        for (int t = 0; t < pool.Length; t++)
        {
            if (Random.NextInt(10) >= 3)
            {
                continue;
            }

            if (inheritedA is null)
            {
                inheritedA = pool[t];
            }
            else if (inheritedB is null && pool[t] != inheritedA)
            {
                inheritedB = pool[t];
            }
        }

        CharacterTrait first = inheritedA ?? (CharacterTrait)Random.NextInt(TraitCount);
        CharacterTrait secondTrait;
        if (inheritedB is { } blood && blood != first)
        {
            secondTrait = blood;
        }
        else
        {
            int second = Random.NextInt(TraitCount - 1);
            if (second >= (int)first)
            {
                second++;
            }

            secondTrait = (CharacterTrait)second;
        }

        child.TraitA = first;
        child.TraitB = secondTrait;

        int age = child.AgeAt(Day, DaysPerYear);
        for (int year = 1; year <= age && year <= Character.AdultAge; year++)
        {
            GrowChild(child);
        }

        if (age >= Character.AdultAge)
        {
            child.Post = faction >= 0 ? CharacterPost.Courtier : CharacterPost.Drifter;
        }

        father.Children++;
        mother.Children++;
        AddPerson(child);
        InheritFaith(child, father, mother);
        House? house = HouseOf(father);
        if (house is null)
        {
            FoundHouse(father.FamilyName, father.Culture, child);
        }
        else
        {
            JoinHouse(child, house);
        }

        Record(father, DeedKind.Child, child.Id, birthDay);
        Record(mother, DeedKind.Child, child.Id, birthDay);
        return child;
    }

    private void GrowChild(Character child)
    {
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            child.Raise((Ability)a, ChildGrowth(child, (Ability)a));
        }

        if (child.Education >= 0 && child.Education < Character.AbilityCount)
        {
            child.Raise((Ability)child.Education, 2);
        }

        if (child.HasTrait(CharacterTrait.Brave))
        {
            child.Raise(Ability.Valour, 1);
        }

        if (child.HasTrait(CharacterTrait.Scholarly))
        {
            child.Raise(Ability.Wisdom, 1);
        }

        if (child.HasTrait(CharacterTrait.Charming))
        {
            child.Raise(Ability.Charm, 1);
        }
    }

    private void Marry(Character a, Character b, int day = int.MinValue)
    {
        if (day == int.MinValue)
            RememberMarriageUnderHousePeace(a, b, LocationOf(a));

        a.Spouse = b.Id;
        b.Spouse = a.Id;
        Record(a, DeedKind.Married, b.Id, day);
        Record(b, DeedKind.Married, a.Id, day);
        a.ChangeRelation(b.Id, 30);
        b.ChangeRelation(a.Id, 30);
        if (day == int.MinValue)
        {
            HouseMarriage(a, b);
        }

        House? houseA = HouseOf(a);
        House? houseB = HouseOf(b);
        if (houseA is not null && houseB is not null && houseA.Id != houseB.Id)
        {
            // Marrying into a ruling house lifts the other house's name.
            if (IsRulingHouse(houseA))
            {
                AddPrestige(houseB, RoyalMarriagePrestige);
            }

            if (IsRulingHouse(houseB))
            {
                AddPrestige(houseA, RoyalMarriagePrestige);
            }
        }
    }

    // ---------------------------------------------------------------- the daily step

    /// <summary>Once a day: the treasuries fill, empty thrones are filled, and every living person has their day. Tests call it with a day of their own.</summary>
    internal void PeopleDaily(int day)
    {
        CollectSilver();
        if (day > 0 && day % DaysPerYear == 0)
        {
            HousesYearly();
            HouseConnectionsYearly();
            HouseSettlementsYearly();
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            Character? ruler = RulerOf(f);
            if (ruler is null || !ruler.IsAlive || ruler.Post != CharacterPost.Ruler)
            {
                Succeed(f, ruler);
            }
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive)
            {
                continue;
            }

            if (day > person.BirthDay && (day - person.BirthDay) % DaysPerYear == 0)
            {
                Birthday(person, day);
                if (!person.IsAlive)
                {
                    continue;
                }
            }

            switch (person.Post)
            {
                case CharacterPost.Courtier:
                case CharacterPost.General:
                case CharacterPost.Governor:
                    DriftLoyalty(person, day);
                    break;
                case CharacterPost.Drifter:
                    person.Silver += DrifterWage;
                    if (!IsHero(person.Id) && (person.Spouse < 0 || !IsHero(person.Spouse)))
                    {
                        // A hero rides where their player sends them, and a hero's spouse keeps the house where they wed.
                        Wander(person);
                    }

                    break;
                default:
                    break;
            }

            if (person.IsAlive && person.Spouse < 0 && person.Faction >= 0 && AdultPost(person.Post))
            {
                Courtship(person, day);
            }

            if (person.IsAlive && person.Sex == Sex.Female && person.Spouse >= 0 && (person.Faction >= 0 ? AdultPost(person.Post) : RoadPost(person.Post)))
            {
                // Children come to court families and to families of the road alike.
                TryBirth(person, day);
            }
        }

        ChildhoodDaily(day);
        RegencyDaily();
    }

    /// <summary>
    /// Court members find spouses of their own: an unmarried adult looks around the court once in
    /// <see cref="CourtshipOdds"/> days and marries the best-liked unmarried member of the other sex near their age.
    /// A ruler's marriage is a matter of state and only happens through a <see cref="ProposeMarriageCommand"/>.
    /// </summary>
    private void Courtship(Character single, int day)
    {
        if (single.Post == CharacterPost.Ruler || IsHero(single.Id))
        {
            // A hero's heart is their player's to give.
            return;
        }

        int age = single.AgeAt(day, DaysPerYear);
        if (age < CourtshipMinAge || age > CourtshipMaxAge || Random.NextInt(CourtshipOdds) != 0)
        {
            return;
        }

        Character? match = null;
        (Character Person, HouseConnection Tie)? refused = null;
        int best = int.MinValue;
        for (int i = 0; i < _people.Count; i++)
        {
            Character other = _people[i];
            if (!other.IsAlive || other.Id == single.Id || other.Faction != single.Faction || other.Sex == single.Sex || other.Spouse >= 0
                || !AdultPost(other.Post)
                || other.Post == CharacterPost.Ruler || AreKin(single, other) || IsHero(other.Id))
            {
                continue;
            }

            int otherAge = other.AgeAt(day, DaysPerYear);
            if (otherAge < CourtshipMinAge || otherAge > CourtshipMaxAge)
            {
                continue;
            }

            HouseConnection? tie = HouseConnectionOf(single, other);
            int regard = tie?.Regard ?? 0;
            if (tie is { } feud && FeudBarsMarriage(single, other, feud))
            {
                refused ??= (other, feud);
                continue;
            }

            int score = single.RelationWith(other.Id) * 2 - Math.Abs(age - otherAge)
                + (regard + HouseMarriagePeaceBonus(single, other)) * 2;
            if (score > best)
            {
                best = score;
                match = other;
            }
        }

        if (match is null)
        {
            if (refused is { } pair)
            {
                RememberMarriageRefusal(single, pair.Person, pair.Tie, LocationOf(single));
            }

            return;
        }

        Marry(single, match);
        int where = LocationOf(single);
        if (where < 0)
        {
            where = CapitalOf(single.Faction);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Marriage, where, -1, -1, single.Faction, single.Id, match.Id));
    }

    /// <summary>Each held region pays a tenth of its food in silver, and a governor adds a tenth of their governance.</summary>
    private void CollectSilver()
    {
        _fiefHolders ??= new int[_regions.Length];
        IndexFiefs(_fiefHolders);
        ClearRealmIncome();
        for (int r = 0; r < _regions.Length; r++)
        {
            int owner = _regions[r].Owner;
            if (owner < 0)
            {
                continue;
            }

            int income = RegionIncome(r);
            NoteRealmIncome(owner, income);

            int share = 0;
            Character? holder = _fiefHolders![r] >= 0 ? _people[_fiefHolders[r]] : null;
            if (holder is not null && holder.Faction == owner)
            {
                // The holder of the fief takes their share before the treasury sees the rest.
                share = income / FiefShareDivisor;
                holder.Silver += share;
            }

            _factions[owner].Silver += income - share;
        }
    }

    /// <summary>Children grow a little each year and come of age at sixteen; grown people change slowly and, with the years, may die.</summary>
    private void Birthday(Character person, int day)
    {
        int age = person.AgeAt(day, DaysPerYear);
        if (person.Post == CharacterPost.Child)
        {
            GrowChild(person);
            if (age >= Character.AdultAge)
            {
                ComeOfAge(person);
            }

            return;
        }

        if (age >= 50)
        {
            person.Raise(Ability.Valour, -1);
        }

        if (person.HasTrait(CharacterTrait.Scholarly) && person.Wisdom < 90)
        {
            person.Raise(Ability.Wisdom, 1);
        }

        if (person.HasTrait(CharacterTrait.Cautious) && age < 50 && age % 2 == 0)
        {
            person.Raise(Ability.Wisdom, 1);
        }

        if (person.HasTrait(CharacterTrait.Charming) && age < 50 && person.Charm < 90)
        {
            person.Raise(Ability.Charm, 1);
        }

        if (person.Post == CharacterPost.Governor && age < 60 && person.Governance < 80)
        {
            person.Raise(Ability.Governance, 1);
        }

        if (person.Post == CharacterPost.General && age < 55 && person.Command < 80 && person.Battles > 0)
        {
            person.Raise(Ability.Command, 1);
        }

        int odds = BloodDeathOdds(person, age < 40 ? 150 : age < 55 ? 50 : age < 65 ? 14 : age < 75 ? 6 : 3);
        if (Random.NextInt(odds) == 0)
        {
            Die(person, day, CampaignEventKind.CharacterDied, person.Faction);
        }
    }

    private void ComeOfAge(Character person)
    {
        person.Post = person.Faction >= 0 ? CharacterPost.Courtier : CharacterPost.Drifter;
        person.Loyalty = 70;
        person.Education = -1;
        ApplyLegacy(person);
        ApplyChildhood(person);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ComingOfAge, LocationOf(person), -1, -1, person.Faction, person.Id));
    }

    /// <summary>Strikes the person from the living, frees their posts and their spouse, and passes a ruler's seat on.</summary>
    internal void Die(Character person, int day, CampaignEventKind kind, int faction, int armyId = -1)
    {
        int where = LocationOf(person);
        int heir = IsHero(person.Id) ? HeirOf(person) : -1;
        Mourn(person, where, kind == CampaignEventKind.CharacterFell);
        person.DeathDay = day;
        Unseat(person);
        person.Follows = -1;
        int followed = heir >= 0 ? PassCompanions(person, heir) : 0;
        ReleaseCompanions(person, where, CompanionParting.LeaderLost);
        DropMissions(person, blame: false);
        InheritFief(person);
        ManorOnDeath(person);
        PassHeadship(person);
        IntrigueOnDeath(person);
        InheritItems(person, where);
        LifeOnDeath(person);
        if (person.Spouse >= 0)
        {
            Character? spouse = CharacterById(person.Spouse);
            if (spouse is not null)
            {
                spouse.Spouse = -1;
            }

            person.Spouse = -1;
        }

        person.HeldBy = -1;
        if (where >= 0)
        {
            person.Region = where;
        }

        _events.Add(new CampaignEvent(Tick, kind, where, armyId, -1, faction, person.Id));
        if (person.Post == CharacterPost.Ruler && ValidFaction(person.Faction) && _factions[person.Faction].Ruler == person.Id)
        {
            Succeed(person.Faction, person);
        }

        if (IsHero(person.Id))
        {
            HeroLineOnDeath(person, heir, followed);
        }
    }

    /// <summary>Takes the person out of whatever they lead or govern.</summary>
    private void Unseat(Character person)
    {
        if (person.Army >= 0)
        {
            Army? army = ArmyById(person.Army);
            if (army is not null && army.General == person.Id)
            {
                army.General = -1;
            }

            person.Army = -1;
        }

        person.Governs = -1;
    }

    /// <summary>
    /// The seat passes on by the culture's law: to the named heir, the eldest child, the most valorous of the blood or
    /// the court's choice; failing those, to the spouse, the house and at last the ablest at court. A court with nobody
    /// grown leaves the seat empty until someone comes of age. Passed-over children and ambitious courtiers resent the choice.
    /// </summary>
    private void Succeed(int f, Character? old)
    {
        if (TryRegencyOnSuccession(f, old))
        {
            return;
        }

        SuccessionLaw law = SuccessionLawOf(f);
        House? house = old is null ? null : HouseOf(old);
        Character? heir = null;
        if (old is not null)
        {
            Character? named = house is null ? null : CharacterById(house.Heir);
            if (named is not null && !Eligible(named, f))
            {
                named = null;
            }

            var children = new List<Character>();
            var kin = new List<Character>();
            for (int i = 0; i < _people.Count; i++)
            {
                Character person = _people[i];
                if (!Eligible(person, f))
                {
                    continue;
                }

                if (person.Father == old.Id || person.Mother == old.Id)
                {
                    children.Add(person);
                }
                else if (house is not null && person.House == house.Id)
                {
                    kin.Add(person);
                }
            }

            switch (law)
            {
                case SuccessionLaw.Chosen:
                    heir = named ?? Eldest(children);
                    break;
                case SuccessionLaw.Strongest:
                    heir = Best(children, p => p.Valour + p.Command + 20 + (p == named ? 10 : 0), Best(kin, p => p.Valour + p.Command + (p == named ? 10 : 0)));
                    break;
                case SuccessionLaw.OpenBow:
                case SuccessionLaw.LandedBow:
                    heir = BowTrialSuccessor(f, law);
                    break;
                case SuccessionLaw.DucalJoust:
                case SuccessionLaw.ChurchJoust:
                    heir = JoustSuccessor(f, law == SuccessionLaw.ChurchJoust);
                    break;
                case SuccessionLaw.Elective:
                    heir = Best(CourtOf(f), p => p.Command + p.Governance + p.Charm + (house is not null && p.House == house.Id ? 20 : 0) + (p == named ? 20 : 0) + (int)(HouseOf(p)?.Rank ?? HouseRank.Common) * 5);
                    break;
                default:
                    heir = Eldest(children);
                    break;
            }

            if (heir is null && old.Spouse >= 0)
            {
                Character? spouse = CharacterById(old.Spouse);
                if (spouse is not null && Eligible(spouse, f))
                {
                    heir = spouse;
                }
            }

            heir ??= Eldest(kin);
        }

        heir ??= law switch
        {
            SuccessionLaw.OpenBow or SuccessionLaw.LandedBow => BowTrialSuccessor(f, law),
            SuccessionLaw.DucalJoust or SuccessionLaw.ChurchJoust => JoustSuccessor(f, law == SuccessionLaw.ChurchJoust),
            _ => Best(CourtOf(f), p => p.Command + p.Governance + p.Charm),
        };
        if (heir is null)
        {
            _factions[f].Ruler = -1;
            return;
        }

        Enthrone(f, heir, old, house);
    }

    /// <summary>
    /// Seats the heir: posts, fame and house are set, the court's ambitious and the late (or deposed) ruler's
    /// passed-over children resent it, and claims and factions take note.
    /// </summary>
    private void Enthrone(int f, Character heir, Character? old, House? house)
    {
        _regencies.Remove(f);
        heir.Governs = -1;
        heir.Post = CharacterPost.Ruler;
        heir.Loyalty = Character.MaxLoyalty;
        heir.Fame += 20;
        heir.Merit = 0;
        heir.Fief = -1;
        DropMissions(heir, blame: false);
        _factions[f].Ruler = heir.Id;
        Record(heir, DeedKind.Crowned, f);
        House? risen = HouseOf(heir);
        if (risen is not null)
        {
            risen.Head = heir.Id;
            if (risen.Heir == heir.Id)
            {
                risen.Heir = -1;
            }

            risen.Seat = CapitalOf(f);
            if (old is not null && (heir.Father == old.Id || heir.Mother == old.Id))
            {
                risen.Generations++;
            }

            AddPrestige(risen, house is not null && risen.Id == house.Id ? 15 : SeatPrestige);
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || person.Faction != f || person.Id == heir.Id)
            {
                continue;
            }

            if (person.HasTrait(CharacterTrait.Ambitious))
            {
                person.Loyalty = Math.Max(0, person.Loyalty - 10);
            }

            if (old is not null && AdultPost(person.Post) && (person.Father == old.Id || person.Mother == old.Id))
            {
                // A passed-over child of the late ruler takes it hard.
                person.Loyalty = Math.Max(0, person.Loyalty - 15);
                person.ChangeRelation(heir.Id, -20);
            }
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RulerSucceeded, LocationOf(heir), -1, -1, f, heir.Id, old?.Id ?? -1));
        if (old is not null)
        {
            HouseInheritance(heir, f, CapitalOf(f));
        }

        IntrigueAfterSuccession(f, heir, old);
    }

    private Character? BowTrialSuccessor(int faction, SuccessionLaw law) =>
        Best(law == SuccessionLaw.LandedBow ? LandedCourtOf(faction) : CourtOf(faction), person => person.Valour);

    private Character? JoustSuccessor(int faction, bool churchVote)
    {
        int faith = FaithOfFaction(faction);
        return Best(LandedCourtOf(faction), person => person.Valour * 2 + person.Command
            + (churchVote && FaithOf(person) == faith && !IsExcommunicated(person) ? 12 * PietyLevelOf(PietyOf(person)) : 0));
    }

    private List<Character> LandedCourtOf(int faction)
    {
        List<Character> court = CourtOf(faction);
        List<Character> landed = court.FindAll(person => person.Post == CharacterPost.Governor
            && (uint)person.Governs < (uint)_regions.Length && _regions[person.Governs].Owner == faction);
        return landed.Count > 0 ? landed : court;
    }

    private bool Eligible(Character person, int f) =>
        person.IsAlive && person.Faction == f && AdultPost(person.Post) && person.Post != CharacterPost.Ruler;

    private List<Character> CourtOf(int f)
    {
        var court = new List<Character>();
        for (int i = 0; i < _people.Count; i++)
        {
            if (Eligible(_people[i], f))
            {
                court.Add(_people[i]);
            }
        }

        return court;
    }

    private static Character? Eldest(List<Character> people)
    {
        Character? eldest = null;
        for (int i = 0; i < people.Count; i++)
        {
            if (eldest is null || people[i].BirthDay < eldest.BirthDay)
            {
                eldest = people[i];
            }
        }

        return eldest;
    }

    /// <summary>The highest-scoring person, ties to the earlier id; <paramref name="fallback"/> when the list is empty.</summary>
    private static Character? Best(List<Character> people, Func<Character, int> score, Character? fallback = null)
    {
        Character? best = null;
        int bestScore = int.MinValue;
        for (int i = 0; i < people.Count; i++)
        {
            int value = score(people[i]);
            if (value > bestScore)
            {
                bestScore = value;
                best = people[i];
            }
        }

        return best ?? fallback;
    }

    /// <summary>Loyalty drifts toward what the person's nature, post and ruler deserve; the unhappy may walk out.</summary>
    private void DriftLoyalty(Character person, int day)
    {
        int f = person.Faction;
        Character? ruler = RulerOf(f);
        int target = 50;
        target += ruler is null ? -20 : ruler.Charm / 4;
        target += person.Post == CharacterPost.Courtier ? -5 : 10;
        if (person.HasTrait(CharacterTrait.Loyal))
        {
            target += 25;
        }

        if (person.HasTrait(CharacterTrait.Ambitious))
        {
            target += OwnedRegions(f) >= 6 ? 5 : -15;
            if (ruler is not null && person.Fame > ruler.Fame)
            {
                target -= 10;
            }
        }

        if (person.HasTrait(CharacterTrait.Greedy))
        {
            target += _factions[f].Silver < 100 ? -15 : 5;
        }

        if (person.HasTrait(CharacterTrait.Pious))
        {
            target += 10;
        }

        if (person.HasTrait(CharacterTrait.Wanderer))
        {
            target -= 10;
        }

        if (ruler is not null)
        {
            target += person.RelationWith(ruler.Id) / 2;
        }

        // Rank and land are what a court has to give: those who hold them are the harder to pry loose.
        target += person.Rank * 2 + (person.Fief >= 0 ? 10 : 0);
        target += IntrigueLoyaltyShift(person);
        target += SoulLoyaltyShift(person);
        target = Math.Clamp(target, 0, Character.MaxLoyalty);
        int step = person.HasTrait(CharacterTrait.Stubborn) ? 1 : 2;
        person.Loyalty = target > person.Loyalty
            ? Math.Min(target, person.Loyalty + step)
            : Math.Max(target, person.Loyalty - step);

        if (person.HasTrait(CharacterTrait.Loyal) || IsHero(person.Id))
        {
            // The loyal never walk out; a hero walks out only when their player says so.
            return;
        }

        if (person.Loyalty < LeavingLoyalty)
        {
            if (Random.NextInt(100) < LeavingLoyalty - person.Loyalty)
            {
                Leave(person, day);
            }
        }
        else if (person.HasTrait(CharacterTrait.Wanderer) && person.Loyalty < 50 && Random.NextInt(200) == 0)
        {
            Leave(person, day);
        }
    }

    /// <summary>The person quits the court and takes to the road where they stand.</summary>
    private void Leave(Character person, int day)
    {
        int where = LocationOf(person);
        if (where < 0)
        {
            where = CapitalOf(person.Faction);
        }

        int old = person.Faction;
        Unseat(person);
        ResetService(person, FiefLoss.Left);
        person.Faction = -1;
        person.Post = CharacterPost.Drifter;
        person.Region = Math.Max(0, where);
        person.Loyalty = 0;
        person.LastApproach = day;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterLeft, person.Region, -1, -1, old, person.Id));
        Record(person, DeedKind.Left, old);
        SoulsOnLeave(person, old);
    }

    /// <summary>A drifter moves on to a neighbouring region about once in ten days.</summary>
    private void Wander(Character person)
    {
        if (person.Region < 0 || Random.NextInt(10) != 0)
        {
            return;
        }

        int[] links = _links[person.Region];
        if (links.Length > 0)
        {
            int to = links[Random.NextInt(links.Length)];
            if (!SoulSteers(person))
            {
                // Someone with a road of their own keeps to it; the idle drift only takes the aimless.
                person.Region = to;
            }
        }
    }

    internal int ChooseUncommittedRide(Character person)
    {
        if (!HasOwnWill(person) || !MayTravel(person) || SoulSteers(person) || IsBusy(person) || IsAsleep(person)
            || MissionOf(person.Id) is not null || SoulOf(person.Id) is { } soul
            && (InnStaysOrReturns(soul) || InnKeepingRoom(soul) || MarketExileOf(soul) is not null
                || ReliefReturnIntentOf(soul) is not null))
            return -1;

        int here = person.Region;
        int[] links = _links[here];
        if (links.Length == 0)
            return -1;

        // Read only the traveller's own relationships. One strong tie in each direction matters more than crowd size.
        Span<(int Trust, int Grudge)> ties = stackalloc (int, int)[links.Length + 1];
        ties.Clear();
        foreach (Relation relation in person.Relations)
        {
            if (relation.Value is > -20 and < 20
                || CharacterById(relation.Other) is not { IsAlive: true, TravelTo: < 0, HeldBy: < 0, Follows: < 0 } contact
                || ArmyById(contact.Army) is { IsAlive: true, Node: < 0 })
                continue;

            int location = LocationOf(contact);
            int slot = location == here ? links.Length : Array.IndexOf(links, location);
            if (slot >= 0)
            {
                ties[slot].Trust = Math.Max(ties[slot].Trust, relation.Value);
                ties[slot].Grudge = Math.Min(ties[slot].Grudge, relation.Value);
            }
        }

        AiPersonality nature = PersonalityOf(person);
        int familySeat = HouseById(person.House)?.Seat ?? -1;
        int best = -1;
        int threshold = 5 + (nature.Rationality - nature.Energy) / 12;
        int tiesHere = (ties[^1].Trust + ties[^1].Grudge) / 4;
        int residentValue = RoadOpportunity(here) + tiesHere;
        for (int i = 0; i < links.Length; i++)
        {
            int to = links[i];
            int tiesAtDestination = (ties[i].Trust + ties[i].Grudge) / 4;
            if ((tiesAtDestination <= 0 && tiesHere >= 0) || _sea[to] || !RefugePassageOpen(here, to) || TravelObstacle(person, to) is not null)
                continue;

            int familiarity = Math.Clamp(ReputeIn(person.Id, to) / 8, -10, 10);
            int kin = to == familySeat ? 14 : here == familySeat ? -10 : 0;
            int days = RideTicks(person, here, to) / TicksPerDay;
            int value = RoadOpportunity(to) + tiesAtDestination - residentValue + familiarity + kin + nature.Sociability / 18
                - days * Math.Clamp(9 + nature.Rationality / 20, 5, 14);
            if (value > threshold)
            {
                best = to;
                threshold = value;
            }
        }
        return best;

        int RoadOpportunity(int region)
        {
            RegionState state = _regions[region];
            return Math.Min(8, state.Food / 5) + (_cities[region] is { } town ? 5 - 8 * town.Peril : 0)
                - (state.CapturingFaction >= 0 ? 24 : 0);
        }
    }

    internal void TryBirth(Character mother, int day)
    {
        Character? father = CharacterById(mother.Spouse);
        if (father is null || !father.IsAlive)
        {
            return;
        }

        int age = mother.AgeAt(day, DaysPerYear);
        if (age < Character.AdultAge || age > 44 || mother.Children >= MaxChildren)
        {
            return;
        }

        int odds = BloodBirthOdds(father, mother, mother.Children < 3 ? 240 : 600);
        if (Random.NextInt(odds) != 0)
        {
            return;
        }

        int where = LocationOf(mother);
        if (where < 0)
        {
            where = LocationOf(father);
        }

        if (where < 0 && ValidFaction(mother.Faction))
        {
            where = CapitalOf(mother.Faction);
        }

        Character child = NewChild(father, mother, day, mother.Faction, Math.Max(0, where));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Birth, child.Region, -1, -1, mother.Faction, child.Id, mother.Id));
        AfterBirth(child, father, mother, day, Math.Max(0, where));
    }

    // ---------------------------------------------------------------- what battles and sieges do to people

    /// <summary>Both generals count the battle; the winner gains renown, the two learn to hate each other, and a general whose army is gone meets their fate.</summary>
    private void AfterBattle(Army a, Army b, int generalA, int generalB, Army? winner, Army? loser, int region)
    {
        Character? ga = CharacterById(generalA);
        Character? gb = CharacterById(generalB);
        if (ga is not null && ga.IsAlive)
        {
            ga.Battles++;
            CompanionsFought(ga);
        }

        if (gb is not null && gb.IsAlive)
        {
            gb.Battles++;
            CompanionsFought(gb);
        }

        if (winner is null || loser is null)
        {
            return;
        }

        WarScore(winner.Faction, loser.Faction);
        Character? gw = winner == a ? ga : gb;
        Character? gl = winner == a ? gb : ga;
        if (gw is not null && gw.IsAlive)
        {
            CreditCharacterVictory(gw);
            gw.Fame += 8;
            gw.Silver += VictorySpoils;
            AddPrestige(HouseOf(gw), VictoryPrestige);
            gw.Loyalty = Math.Min(Character.MaxLoyalty, gw.Loyalty + 3);
            if (gw.Victories % 3 == 0)
            {
                gw.Raise(Ability.Command, 1);
            }

            Record(gw, DeedKind.Victory, region);
            AddStress(gw, gw.HasTrait(CharacterTrait.Brave) ? -10 : -5);
            LootAfterVictory(gw, gl, loser.Culture, region);
            if (!loser.Outlaw && gw.Faction >= 0 && gw.Faction == SideOf(winner))
            {
                AddMerit(gw, loser.Militia ? MilitiaVictoryMerit : VictoryMerit);
            }
        }

        if (gl is not null && gl.IsAlive)
        {
            gl.Fame = Math.Max(0, gl.Fame - 3);
            AddPrestige(HouseOf(gl), -1);
            Record(gl, DeedKind.Defeat, region);
            AddStress(gl, gl.HasTrait(CharacterTrait.Brave) || gl.HasTrait(CharacterTrait.Ambitious) ? 12 : 8);
        }

        if (gw is not null && gl is not null && gw.IsAlive && gl.IsAlive)
        {
            gw.ChangeRelation(gl.Id, -10);
            gl.ChangeRelation(gw.Id, -10);
        }

        BattleScars(gw, gl, region);
        SoulsAfterBattle(gw, gl, region);
        OfficersAfterBattle(a, b, winner, loser, region);

        if (gw is not null && gw.IsAlive)
        {
            CompanionsAfterVictory(gw, region);
        }

        if (gl is not null && gl.IsAlive)
        {
            // The company meets its fate before the general does, so a taken general leaves only the survivors on the road.
            CompanionsAfterDefeat(gl, !loser.IsAlive, SideOf(winner), loser.Id, region);
        }

        if (gl is not null && gl.IsAlive && !loser.IsAlive && gl.Post != CharacterPost.Prisoner)
        {
            FateOfBeatenGeneral(gl, loser.Id, SideOf(winner), region, gw, winner.Free);
        }
    }

    /// <summary>
    /// Two in five beaten generals are taken: a court keeps them, while a band sells them back to their court on the
    /// field and hands them to its employer only when nobody pays. Three in twenty fall. The rest ride home to the
    /// seat, or back to the road when they serve nobody.
    /// </summary>
    private void FateOfBeatenGeneral(Character general, int armyId, int captor, int region, Character? victor, bool byBand)
    {
        int roll = Random.NextInt(100);
        if (roll < 40)
        {
            Plunder(general, victor, region);
            bool sold = byBand && victor is not null && victor.IsAlive && FieldRansom(general, victor, region);
            if (!sold && ValidFaction(captor))
            {
                Capture(general, captor, region);
                return;
            }
        }
        else if (roll < 55)
        {
            Plunder(general, victor, region);
            Die(general, Day, CampaignEventKind.CharacterFell, general.Faction, armyId);
            return;
        }

        {
            Unseat(general);
            int home = ValidFaction(general.Faction) ? CapitalOf(general.Faction) : -1;
            general.Region = home >= 0 ? home : region;
            if (general.Faction < 0)
            {
                general.Post = CharacterPost.Drifter;
            }
            else if (general.Post != CharacterPost.Ruler)
            {
                general.Post = CharacterPost.Courtier;
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterEscaped, general.Region, armyId, -1, general.Faction, general.Id));
            Record(general, DeedKind.Escaped, region);
        }
    }

    /// <summary>The person becomes a prisoner of <paramref name="captor"/>; a captured ruler's court chooses a new head.</summary>
    internal void Capture(Character person, int captor, int region)
    {
        bool wasRuler = person.Post == CharacterPost.Ruler;
        int faction = person.Faction;
        Unseat(person);
        person.Follows = -1;
        ReleaseCompanions(person, region, CompanionParting.LeaderLost);
        DropMissions(person, blame: false);
        person.Post = CharacterPost.Prisoner;
        person.HeldBy = captor;
        person.HeldSince = Day;
        person.Region = region;
        person.LastApproach = Day - RefusalDays;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterCaptured, region, -1, -1, captor, person.Id));
        Record(person, DeedKind.Captured, captor);
        ClearCaptiveRelease(person);
        if (wasRuler && ValidFaction(faction) && _factions[faction].Ruler == person.Id)
        {
            Succeed(faction, person);
        }
    }

    /// <summary>A destroyed, disbanded or merged army leaves its general a courtier where it ended.</summary>
    private void UnseatGeneral(Army army)
    {
        Character? general = CharacterById(army.General);
        army.General = -1;
        if (general is null || !general.IsAlive)
        {
            return;
        }

        general.Army = -1;
        general.Region = Math.Max(0, RegionOf(army));
        if (general.Post == CharacterPost.General)
        {
            general.Post = CharacterPost.Courtier;
        }
        else if (general.Post is CharacterPost.Captain or CharacterPost.Chief)
        {
            general.Post = CharacterPost.Drifter;
            general.Faction = -1;
        }
    }

    /// <summary>When two armies become one, the general of the absorbed army takes the other if it has none.</summary>
    private void MergeGenerals(Army source, Army into)
    {
        Character? general = CharacterById(source.General);
        if (general is not null && general.IsAlive && into.General < 0)
        {
            source.General = -1;
            general.Army = into.Id;
            into.General = general.Id;
            return;
        }

        UnseatGeneral(source);
    }

    /// <summary>The governor of a region that changes hands is taken three times in ten; otherwise they flee to the seat, or to the road if their faction holds nothing.</summary>
    private void OnRegionCaptured(int region, int captor)
    {
        RealmRegionCaptured(region, captor);
        CityCaptured(region, captor);
        ManorRegionCaptured(region, captor);
        if (ValidFaction(captor) && RulerOf(captor) is { } lord)
        {
            AddPrestige(HouseOf(lord), CapturePrestige);
            Record(lord, DeedKind.TookRegion, region);
        }

        OnRegionCapturedForService(region, captor, _regions[region].Owner);
        IntrigueRegionCaptured(region, captor, _regions[region].Owner);
        FaithRegionCaptured(region, captor, _regions[region].Owner);
        if (!_defecting)
        {
            ScoreRegionTaken(region, _regions[region].Owner, captor);
        }

        RegionLost(_regions[region].Owner, captor);
        SearchVault(region, captor);

        Character? governor = GovernorOf(region);
        if (governor is null || governor.Faction == captor)
        {
            return;
        }

        if (Random.NextInt(10) < 3)
        {
            Capture(governor, captor, region);
            return;
        }

        if (SubmitsToConqueror(governor, region, captor))
        {
            int old = governor.Faction;
            Unseat(governor);
            ResetService(governor, FiefLoss.Left);
            LeaveCourtFaction(governor.Id);
            governor.Faction = captor;
            governor.Post = CharacterPost.Governor;
            governor.Governs = region;
            governor.Region = region;
            governor.Loyalty = SubmittedLoyalty;
            Record(governor, DeedKind.Recruited, captor);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.GovernorSubmitted, region, -1, -1, captor, governor.Id, RulerOf(captor)?.Id ?? -1, Value: old));
            return;
        }

        Unseat(governor);
        int home = CapitalOf(governor.Faction);
        if (home >= 0)
        {
            governor.Post = CharacterPost.Courtier;
            governor.Region = home;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterEscaped, home, -1, -1, governor.Faction, governor.Id));
        }
        else
        {
            Leave(governor, Day);
        }
    }

    /// <summary>Loyalty below which a native governing for a foreign court may submit to whoever takes their land.</summary>
    public const int SubmitBelowLoyalty = 60;

    /// <summary>Loyalty a governor who submitted starts with under the new lord.</summary>
    public const int SubmittedLoyalty = 45;

    /// <summary>
    /// A governor born to the land they govern, serving a court of another culture and not of its ruling house, would rather
    /// keep their seat than flee: when the land falls they bow to the conqueror (unless taken, or bound by loyalty).
    /// </summary>
    public bool SubmitsToConqueror(Character governor, int region, int captor)
    {
        int previous = governor.Faction;
        if (!ValidFaction(captor) || !ValidFaction(previous) || IsHero(governor.Id) || governor.Post != CharacterPost.Governor
            || governor.Loyalty >= SubmitBelowLoyalty || governor.Culture != _regionData[region].Culture || _factions[previous].Culture == governor.Culture)
        {
            return false;
        }

        Character? ruler = RulerOf(previous);
        return ruler is null || (HouseOf(ruler) is not { } house || HouseOf(governor) != house) && governor.Spouse != ruler.Id;
    }

    // ---------------------------------------------------------------- commands

    private void Recruit(RecruitCharacterCommand command)
    {
        int f = command.PlayerId;
        Character? person = CharacterById(command.CharacterId);
        if (!ValidFaction(f) || person is null || !person.IsAlive || person.Post != CharacterPost.Drifter
            || person.Faction >= 0 || person.Region < 0 || person.TravelTo >= 0)
        {
            return;
        }

        if (_regions[person.Region].Owner != f && !FactionArmyAt(person.Region, f))
        {
            return;
        }

        if (Day - person.LastApproach < RefusalDays)
        {
            return;
        }

        if (IsHero(person.Id))
        {
            // A hero chooses their own lord; envoys come back with a polite no.
            person.LastApproach = Day;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterRefused, person.Region, -1, -1, f, person.Id, RulerOf(f)?.Id ?? -1));
            return;
        }

        int cost = RecruitCost(person);
        if (_factions[f].Silver < cost)
        {
            return;
        }

        int chance = RecruitChance(f, person);
        person.LastApproach = Day;
        Character? ruler = RulerOf(f);
        if (Random.NextInt(100) >= chance)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterRefused, person.Region, -1, -1, f, person.Id, ruler?.Id ?? -1));
            return;
        }

        _factions[f].Silver -= cost;
        person.Faction = f;
        person.Post = CharacterPost.Courtier;
        person.Loyalty = 50 + (ruler?.Charm ?? 0) / 5;
        if (ruler is not null)
        {
            person.ChangeRelation(ruler.Id, 10);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterRecruited, person.Region, -1, -1, f, person.Id, ruler?.Id ?? -1));
        Record(person, DeedKind.Recruited, f);
    }

    public bool CanAppoint(int faction, Character person, CharacterPost post, int target)
    {
        if (!ValidFaction(faction) || !person.IsAlive || person.Faction != faction || !AdultPost(person.Post))
        {
            return false;
        }

        return post switch
        {
            CharacterPost.General => ArmyById(target) is { IsAlive: true, Militia: false, Node: >= 0 } army
                && army.Faction == faction && army.State != ArmyState.InBattle && army.General != person.Id
                && (_regions[army.Node].Owner == faction || LocationOf(person) == army.Node),
            CharacterPost.Governor => target >= 0 && target < _regions.Length && _regions[target].Owner == faction
                && person.Post != CharacterPost.Ruler && person.Governs != target,
            CharacterPost.Courtier => person.Army >= 0 || person.Governs >= 0,
            _ => false,
        };
    }

    private void Appoint(AppointCommand command)
    {
        int f = command.PlayerId;
        Character? person = CharacterById(command.CharacterId);
        if (person is null || !CanAppoint(f, person, command.Post, command.Target))
        {
            return;
        }

        switch (command.Post)
        {
            case CharacterPost.General:
            {
                Army army = ArmyById(command.Target)!;
                Character? previous = CharacterById(army.General);
                if (previous is not null && previous.IsAlive)
                {
                    previous.Army = -1;
                    previous.Region = army.Node;
                    if (previous.Post == CharacterPost.General)
                    {
                        previous.Post = CharacterPost.Courtier;
                    }
                }

                Unseat(person);
                person.Army = army.Id;
                army.General = person.Id;
                person.Region = -1;
                if (person.Post != CharacterPost.Ruler)
                {
                    person.Post = CharacterPost.General;
                }

                _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterAppointed, army.Node, army.Id, -1, f, person.Id));
                Record(person, DeedKind.Appointed, army.Id);
                break;
            }

            case CharacterPost.Governor:
            {
                int r = command.Target;
                Character? previous = GovernorOf(r);
                if (previous is not null)
                {
                    previous.Governs = -1;
                    previous.Post = CharacterPost.Courtier;
                    previous.Region = r;
                }

                Unseat(person);
                person.Governs = r;
                person.Region = r;
                person.Post = CharacterPost.Governor;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterAppointed, r, -1, -1, f, person.Id));
                break;
            }

            case CharacterPost.Courtier:
            {
                int where = LocationOf(person);
                Unseat(person);
                person.Region = where >= 0 ? where : Math.Max(0, CapitalOf(f));
                if (person.Post != CharacterPost.Ruler)
                {
                    person.Post = CharacterPost.Courtier;
                }

                _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterAppointed, person.Region, -1, -1, f, person.Id));
                break;
            }

            default:
                return;
        }
    }

    public bool CanProposeCourtMarriage(int faction, Character first, Character second) =>
        CanArrangeMarriage(faction, first, second) && !IsHero(first.Id) && !IsHero(second.Id);

    private bool CanArrangeMarriage(int faction, Character first, Character second)
    {
        if (!ValidFaction(faction) || first.Id == second.Id || !first.IsAlive || !second.IsAlive
            || (first.Faction != faction && second.Faction != faction)
            || (first.Faction != faction && !Marriageable(first)) || (second.Faction != faction && !Marriageable(second))
            || first.Post is CharacterPost.Child or CharacterPost.Prisoner
            || second.Post is CharacterPost.Child or CharacterPost.Prisoner
            || first.Spouse >= 0 || second.Spouse >= 0 || first.Sex == second.Sex
            || !first.IsAdultAt(Day, DaysPerYear) || !second.IsAdultAt(Day, DaysPerYear) || AreKin(first, second))
        {
            return false;
        }

        Character other = second.Faction != faction ? second : first.Faction != faction ? first : second;
        return Day - other.LastApproach >= RefusalDays;
    }

    private void ProposeMarriage(ProposeMarriageCommand command)
    {
        int f = command.PlayerId;
        Character? a = CharacterById(command.CharacterId);
        Character? b = CharacterById(command.SpouseId);
        if (a is null || b is null || !CanArrangeMarriage(f, a, b))
        {
            return;
        }

        Character other = b.Faction != f ? b : a.Faction != f ? a : b;
        if (IsHero(a.Id) || IsHero(b.Id))
        {
            // A played hero, on the road or sworn to this very court, marries by their own choice, not a court's envoys.
            Character hero = IsHero(b.Id) ? b : a;
            hero.LastApproach = Day;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.MarriageRefused, Math.Max(0, LocationOf(hero)), -1, -1, f, hero == b ? a.Id : b.Id, hero.Id));
            return;
        }

        int chance = 45 + (a.Charm + b.Charm) / 4 + a.RelationWith(b.Id) / 2 + b.RelationWith(a.Id) / 2;
        if (other.Post == CharacterPost.Drifter)
        {
            chance -= 10;
        }

        if (other.Faction != f && other.Faction >= 0)
        {
            // A match between courts: the suitor's house must be worth leaving home for, and the loyal will not go.
            Character? ownRuler = RulerOf(f);
            int ownRank = ownRuler is null ? 0 : (int)(HouseOf(ownRuler)?.Rank ?? HouseRank.Common);
            int theirRank = (int)(HouseOf(other)?.Rank ?? HouseRank.Common);
            chance += (ownRank - theirRank) * 8 - 10;
            if (other.HasTrait(CharacterTrait.Loyal))
            {
                chance -= 15;
            }
        }

        if (other.HasTrait(CharacterTrait.Ambitious) && OwnedRegions(f) < 4)
        {
            chance -= 15;
        }

        chance = Math.Clamp(chance + HouseMarriagePeaceBonus(a, b), 10, 95);
        int where = LocationOf(a);
        if (where < 0)
        {
            where = LocationOf(b);
        }

        if (where < 0)
        {
            where = Math.Max(0, CapitalOf(f));
        }

        other.LastApproach = Day;
        if (Random.NextInt(100) >= chance)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.MarriageRefused, where, -1, -1, f, a.Id, b.Id));
            return;
        }

        int oldFaction = other.Faction;
        Marry(a, b);
        foreach (Character person in new[] { a, b })
        {
            if (person.Post == CharacterPost.Drifter || person.Faction != f)
            {
                Unseat(person);
                ResetService(person, FiefLoss.Left);
                person.Faction = f;
                person.Post = CharacterPost.Courtier;
                person.Loyalty = 60;
                person.Region = where;
            }
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Marriage, where, -1, -1, f, a.Id, b.Id));
        if (oldFaction >= 0 && oldFaction != f)
        {
            // A marriage between courts is a pact: two years of peace between the two, and warmer feelings.
            SignTruce(f, oldFaction, Day + MarriageTruceDays);
            CourtsWed(f, oldFaction);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.TruceSigned, where, -1, -1, f, a.Id, b.Id, -1, oldFaction));
        }
    }

    /// <summary>
    /// Why a hero cannot ask for this hand now: "self", "post", "state" (a ruler marries by treaty), "hero" (another
    /// player's), "wed", "taken", "sex", "age", "kin", "silver" (the gift), "place" (not standing together), "wait"
    /// (refused lately) or null when they can.
    /// </summary>
    public string? ProposeObstacle(Character hero, Character other, int gift)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(other);
        if (!hero.IsAlive || !other.IsAlive || hero.Id == other.Id)
        {
            return "self";
        }

        if (hero.Post is CharacterPost.Child or CharacterPost.Prisoner || other.Post is CharacterPost.Child or CharacterPost.Prisoner
            || (other.Post == CharacterPost.Companion && other.Follows != hero.Id))
        {
            return "post";
        }

        if (other.Post == CharacterPost.Ruler)
        {
            return "state";
        }

        if (IsHero(other.Id))
        {
            return "hero";
        }

        if (hero.Spouse >= 0)
        {
            return "wed";
        }

        if (other.Spouse >= 0)
        {
            return "taken";
        }

        if (hero.Sex == other.Sex)
        {
            return "sex";
        }

        if (!hero.IsAdultAt(Day, DaysPerYear) || !other.IsAdultAt(Day, DaysPerYear))
        {
            return "age";
        }

        if (AreKin(hero, other))
        {
            return "kin";
        }

        if (gift < 0 || gift > hero.Silver)
        {
            return "silver";
        }

        int where = LocationOf(hero);
        if (where < 0 || where != LocationOf(other))
        {
            return "place";
        }

        return Day - other.LastApproach < RefusalDays ? "wait" : null;
    }

    /// <summary>
    /// The odds in a hundred that a hero's suit is accepted: charm, friendship, the hero's name and the gift speak for
    /// it; a suit from the road is weaker and a bandit's weaker still, the loyal do not leave their court, and the
    /// ambitious want a bigger name than their own.
    /// </summary>
    public int ProposalChance(Character hero, Character other, int gift)
    {
        int chance = ProposalChanceWithoutFeud(hero, other, gift);
        return MarriageFeud(hero, other).HasValue ? Math.Max(5, chance - HouseFeudProposalPenalty) : chance;
    }

    private const int HouseFeudProposalPenalty = 20;

    private int ProposalChanceWithoutFeud(Character hero, Character other, int gift)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(other);
        int chance = 40 + (hero.Charm + other.Charm) / 4 + hero.RelationWith(other.Id) / 4 + other.RelationWith(hero.Id) / 2
            + Math.Min(20, hero.Fame / 10) + Math.Min(20, Math.Max(0, gift) / 10);
        chance += hero.Post switch
        {
            CharacterPost.Drifter => -10,
            CharacterPost.Captain => -5,
            CharacterPost.Chief => -25,
            _ => 0,
        };
        if (other.Faction >= 0 && other.Faction != hero.Faction)
        {
            chance -= 5;
            if (other.HasTrait(CharacterTrait.Loyal))
            {
                chance -= 20;
            }

            if (other.HasTrait(CharacterTrait.Ambitious) && hero.Fame < other.Fame)
            {
                chance -= 15;
            }
        }

        if (other.HasTrait(CharacterTrait.Greedy))
        {
            chance += Math.Min(15, Math.Max(0, gift) / 20);
        }

        if (other.HasTrait(CharacterTrait.Charming) || hero.HasTrait(CharacterTrait.Charming))
        {
            chance += 5;
        }

        return Math.Clamp(chance + HouseMarriagePeaceBonus(hero, other), 5, 95);
    }

    /// <summary>
    /// A hero asks for someone's hand where the two stand. On a yes the gift changes hands and the spouse follows the
    /// hero: into the hero's court as a courtier, or out of their own court onto the road, keeping house where they
    /// wed. A ruling hero's marriage into another court is a pact between the two courts as any ruler's is.
    /// </summary>
    private void HeroPropose(HeroProposeCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Character? other = CharacterById(command.SpouseId);
        if (hero is null || other is null || ProposeObstacle(hero, other, command.Gift) is not null)
        {
            return;
        }

        int where = LocationOf(hero);
        other.LastApproach = Day;
        int chance = ProposalChanceWithoutFeud(hero, other, command.Gift);
        HouseConnection? feud = MarriageFeud(hero, other);
        int accepted = feud.HasValue ? Math.Max(5, chance - HouseFeudProposalPenalty) : chance;
        int roll = Random.NextInt(100);
        if (roll >= accepted)
        {
            if (feud is not { } tie || roll >= chance || !RememberMarriageRefusal(hero, other, tie, where))
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.MarriageRefused, where, -1, -1, hero.Faction, hero.Id, other.Id));
            return;
        }

        hero.Silver -= command.Gift;
        other.Silver += command.Gift;
        int oldFaction = other.Faction;
        Marry(hero, other);
        if (other.Post == CharacterPost.Companion)
        {
            // A companion wed stays a companion: the road is their home together.
        }
        else if (hero.Faction >= 0 && other.Faction != hero.Faction)
        {
            Unseat(other);
            ResetService(other, FiefLoss.Left);
            other.Faction = hero.Faction;
            other.Post = CharacterPost.Courtier;
            other.Loyalty = 60;
            other.Region = where;
        }
        else if (hero.Faction < 0 && other.Faction >= 0)
        {
            Unseat(other);
            ResetService(other, FiefLoss.Left);
            other.Faction = -1;
            other.Post = CharacterPost.Drifter;
            other.Loyalty = 0;
            other.Region = where;
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Marriage, where, -1, -1, hero.Faction, hero.Id, other.Id));
        if (hero.Post == CharacterPost.Ruler && oldFaction >= 0 && oldFaction != hero.Faction)
        {
            SignTruce(hero.Faction, oldFaction, Day + MarriageTruceDays);
            CourtsWed(hero.Faction, oldFaction);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.TruceSigned, where, -1, -1, hero.Faction, hero.Id, other.Id, -1, oldFaction));
        }
    }

    private static bool Marriageable(Character other) =>
        other.Post is CharacterPost.Drifter or CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor;

    private static bool AreKin(Character a, Character b) =>
        a.Father == b.Id || a.Mother == b.Id || b.Father == a.Id || b.Mother == a.Id
        || (a.Father >= 0 && a.Father == b.Father) || (a.Mother >= 0 && a.Mother == b.Mother);

    private void Educate(EducateCommand command)
    {
        int f = command.PlayerId;
        Character? child = CharacterById(command.CharacterId);
        if (!ValidFaction(f) || child is null || !child.IsAlive || child.Faction != f || child.Post != CharacterPost.Child)
        {
            return;
        }

        child.Education = (int)command.Focus;
    }

    private void DecidePrisoner(PrisonerCommand command)
    {
        int f = command.PlayerId;
        Character? person = CharacterById(command.CharacterId);
        if (!ValidFaction(f) || person is null || !person.IsAlive || person.Post != CharacterPost.Prisoner || person.HeldBy != f)
        {
            return;
        }

        int where = person.Region;
        Character? ruler = RulerOf(f);
        switch (command.Fate)
        {
            case PrisonerFate.Ransom:
                OfferRansom(f, person);
                break;

            case PrisonerFate.Release:
                PrisonerFreed(person.Faction, f);
                ResetService(person, FiefLoss.Left);
                person.HeldBy = -1;
                person.Faction = -1;
                person.Post = CharacterPost.Drifter;
                person.Loyalty = 0;
                if (ruler is not null)
                {
                    person.ChangeRelation(ruler.Id, 20);
                    RememberCaptiveRelease(person, ruler, where);
                }

                _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterReleased, where, -1, -1, f, person.Id, ruler?.Id ?? -1));
                Record(person, DeedKind.Freed, f);
                break;

            case PrisonerFate.Recruit:
            {
                if (Day - person.LastApproach < RefusalDays)
                {
                    return;
                }

                person.LastApproach = Day;
                int chance = 20 + (ruler?.Charm ?? 20) / 2 - person.Loyalty / 2;
                if (ruler is not null)
                {
                    chance += person.RelationWith(ruler.Id) / 2;
                }

                if (person.HasTrait(CharacterTrait.Loyal))
                {
                    chance -= 30;
                }

                if (person.HasTrait(CharacterTrait.Greedy) || person.HasTrait(CharacterTrait.Ambitious))
                {
                    chance += 10;
                }

                chance = Math.Clamp(chance, 5, 90);
                if (Random.NextInt(100) >= chance)
                {
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterRefused, where, -1, -1, f, person.Id, ruler?.Id ?? -1));
                    return;
                }

                ResetService(person, FiefLoss.Left);
                person.HeldBy = -1;
                person.Faction = f;
                person.Post = CharacterPost.Courtier;
                person.Loyalty = 40;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterRecruited, where, -1, -1, f, person.Id, ruler?.Id ?? -1));
                Record(person, DeedKind.Recruited, f);
                break;
            }

            case PrisonerFate.Execute:
            {
                PrisonerKilled(person.Faction, f);
                Die(person, Day, CampaignEventKind.CharacterExecuted, f);
                bool cruel = ruler is not null && ruler.HasTrait(CharacterTrait.Cruel);
                if (ruler is not null && (ruler.HasTrait(CharacterTrait.Kind) || ruler.HasTrait(CharacterTrait.Pious)))
                {
                    // Putting a captive to death goes against a gentle nature.
                    AddStress(ruler, AgainstNatureStress);
                }
                if (ruler is not null)
                {
                    ruler.Fame += 5;
                }

                if (cruel)
                {
                    break;
                }

                for (int i = 0; i < _people.Count; i++)
                {
                    Character courtier = _people[i];
                    if (courtier.IsAlive && courtier.Faction == f && courtier.Post != CharacterPost.Ruler
                        && (courtier.HasTrait(CharacterTrait.Kind) || courtier.HasTrait(CharacterTrait.Pious)))
                    {
                        courtier.Loyalty = Math.Max(0, courtier.Loyalty - 10);
                    }
                }

                break;
            }

            default:
                return;
        }
    }

    // ---------------------------------------------------------------- hash and snapshots

    private void WritePeopleHash(StateHasher hasher)
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            hasher.Add(_factions[f].Ruler);
            hasher.Add(_factions[f].Silver);
        }

        hasher.Add(_people.Count);
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            hasher.Add(person.Id);
            hasher.Add(person.Culture.Value);
            hasher.Add((int)person.Sex);
            hasher.Add(person.GivenName);
            hasher.Add(person.FamilyName);
            hasher.Add(person.FamilyFirst);
            hasher.Add(person.Separator);
            hasher.Add(person.BirthDay);
            hasher.Add(person.Faction);
            hasher.Add((int)person.Post);
            hasher.Add(person.Region);
            hasher.Add(person.Army);
            hasher.Add(person.Governs);
            hasher.Add((int)person.TraitA);
            hasher.Add((int)person.TraitB);
            hasher.Add(person.Loyalty);
            hasher.Add(person.Fame);
            hasher.Add(person.Silver);
            hasher.Add(person.Merit);
            hasher.Add(person.Fief);
            hasher.Add(person.Spouse);
            hasher.Add(person.Father);
            hasher.Add(person.Mother);
            hasher.Add(person.Children);
            hasher.Add(person.HeldBy);
            hasher.Add(person.HeldSince);
            hasher.Add(person.Education);
            hasher.Add(person.Battles);
            hasher.Add(person.Victories);
            hasher.Add(person.DeathDay);
            hasher.Add(person.LastApproach);
            hasher.Add(person.House);
            hasher.Add(person.Follows);
            hasher.Add(person.TravelTo);
            hasher.Add(person.ArriveTick);
            for (int a = 0; a < Character.AbilityCount; a++)
            {
                hasher.Add(person.Get((Ability)a));
            }

            hasher.Add(person.Relations.Count);
            for (int r = 0; r < person.Relations.Count; r++)
            {
                hasher.Add(person.Relations[r].Other);
                hasher.Add(person.Relations[r].Value);
            }

            hasher.Add(person.Sworn.Count);
            for (int s = 0; s < person.Sworn.Count; s++)
            {
                hasher.Add(person.Sworn[s]);
            }

            hasher.Add(person.Deeds.Count);
            for (int d = 0; d < person.Deeds.Count; d++)
            {
                hasher.Add(person.Deeds[d].Day);
                hasher.Add((int)person.Deeds[d].Kind);
                hasher.Add(person.Deeds[d].Subject);
            }
        }
    }

    private void SavePeople(SimWriter writer)
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            writer.WriteInt32(_factions[f].Ruler);
            writer.WriteInt32(_factions[f].Silver);
        }

        writer.WriteInt32(_people.Count);
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            writer.WriteInt32(person.Id);
            writer.WriteString(person.Culture.Value);
            writer.WriteInt32((int)person.Sex);
            writer.WriteString(person.GivenName);
            writer.WriteString(person.FamilyName);
            writer.WriteBool(person.FamilyFirst);
            writer.WriteString(person.Separator);
            writer.WriteInt32(person.BirthDay);
            writer.WriteInt32(person.Faction);
            writer.WriteInt32((int)person.Post);
            writer.WriteInt32(person.Region);
            writer.WriteInt32(person.Army);
            writer.WriteInt32(person.Governs);
            writer.WriteInt32((int)person.TraitA);
            writer.WriteInt32((int)person.TraitB);
            writer.WriteInt32(person.Loyalty);
            writer.WriteInt32(person.Fame);
            writer.WriteInt32(person.Silver);
            writer.WriteInt32(person.Merit);
            writer.WriteInt32(person.Fief);
            writer.WriteInt32(person.Spouse);
            writer.WriteInt32(person.Father);
            writer.WriteInt32(person.Mother);
            writer.WriteInt32(person.Children);
            writer.WriteInt32(person.HeldBy);
            writer.WriteInt32(person.HeldSince);
            writer.WriteInt32(person.Education);
            writer.WriteInt32(person.Battles);
            writer.WriteInt32(person.Victories);
            writer.WriteInt32(person.DeathDay);
            writer.WriteInt32(person.LastApproach);
            writer.WriteInt32(person.House);
            writer.WriteInt32(person.Follows);
            writer.WriteInt32(person.TravelTo);
            writer.WriteInt32(person.ArriveTick);
            for (int a = 0; a < Character.AbilityCount; a++)
            {
                writer.WriteInt32(person.Get((Ability)a));
            }

            writer.WriteInt32(person.Relations.Count);
            for (int r = 0; r < person.Relations.Count; r++)
            {
                writer.WriteInt32(person.Relations[r].Other);
                writer.WriteInt32(person.Relations[r].Value);
            }

            writer.WriteInt32(person.Sworn.Count);
            for (int s = 0; s < person.Sworn.Count; s++)
            {
                writer.WriteInt32(person.Sworn[s]);
            }

            writer.WriteInt32(person.Deeds.Count);
            for (int d = 0; d < person.Deeds.Count; d++)
            {
                writer.WriteInt32(person.Deeds[d].Day);
                writer.WriteInt32((int)person.Deeds[d].Kind);
                writer.WriteInt32(person.Deeds[d].Subject);
            }
        }
    }

    private void LoadPeople(SimReader reader)
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            _factions[f].Ruler = reader.ReadInt32();
            _factions[f].Silver = reader.ReadInt32();
        }

        foreach (Character person in _people)
        {
            person.TravelStatusChanged = null;
        }
        _people.Clear();
        _travellers.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            if (id != i)
            {
                throw new InvalidDataException($"Snapshot person {id} is out of order at {i}.");
            }

            ContentId culture = ContentId.Parse(reader.ReadString());
            var sex = (Sex)reader.ReadInt32();
            string given = reader.ReadString();
            string family = reader.ReadString();
            bool familyFirst = reader.ReadBool();
            string separator = reader.ReadString();
            int birthDay = reader.ReadInt32();
            var person = new Character(id, culture, sex, given, family, familyFirst, separator, birthDay)
            {
                Faction = reader.ReadInt32(),
                Post = (CharacterPost)reader.ReadInt32(),
                Region = reader.ReadInt32(),
                Army = reader.ReadInt32(),
                Governs = reader.ReadInt32(),
                TraitA = (CharacterTrait)reader.ReadInt32(),
                TraitB = (CharacterTrait)reader.ReadInt32(),
                Loyalty = reader.ReadInt32(),
                Fame = reader.ReadInt32(),
                Silver = reader.ReadInt32(),
                Merit = reader.ReadInt32(),
                Fief = reader.ReadInt32(),
                Spouse = reader.ReadInt32(),
                Father = reader.ReadInt32(),
                Mother = reader.ReadInt32(),
                Children = reader.ReadInt32(),
                HeldBy = reader.ReadInt32(),
                HeldSince = reader.ReadInt32(),
                Education = reader.ReadInt32(),
                Battles = reader.ReadInt32(),
                Victories = reader.ReadInt32(),
                DeathDay = reader.ReadInt32(),
                LastApproach = reader.ReadInt32(),
                House = reader.ReadInt32(),
                Follows = reader.ReadInt32(),
                TravelTo = reader.ReadInt32(),
                ArriveTick = reader.ReadInt32(),
            };
            for (int a = 0; a < Character.AbilityCount; a++)
            {
                person.Set((Ability)a, reader.ReadInt32());
            }

            int relations = reader.ReadInt32();
            for (int r = 0; r < relations; r++)
            {
                person.Relations.Add(new Relation(reader.ReadInt32(), reader.ReadInt32()));
            }

            int sworn = reader.ReadInt32();
            for (int s = 0; s < sworn; s++)
            {
                person.Sworn.Add(reader.ReadInt32());
            }

            int deeds = reader.ReadInt32();
            for (int d = 0; d < deeds; d++)
            {
                int day = reader.ReadInt32();
                var kind = (DeedKind)reader.ReadInt32();
                person.Deeds.Add(new Deed(day, kind, reader.ReadInt32()));
            }

            AddPerson(person);
        }
    }
}
