using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign.People;

/// <summary>
/// The five abilities of a person, each 1..100: 무 (valour in the field), 지 (wisdom and learning), 통 (command of
/// troops), 정 (governing a region) and 매 (charm that wins people over).
/// </summary>
public enum Ability : byte
{
    Valour,
    Wisdom,
    Command,
    Governance,
    Charm,
}

/// <summary>
/// A lasting cast of character, two per person and drawn at birth. Traits tilt loyalty, recruiting, marriage, growth and
/// what a lord does with a prisoner; they are rules, so the closed set lives here rather than in content.
/// </summary>
public enum CharacterTrait : byte
{
    /// <summary>용맹: valour keeps growing and the general stands in the front rank.</summary>
    Brave,

    /// <summary>신중: slow to leave and slow to be won; wisdom grows a little each year.</summary>
    Cautious,

    /// <summary>충직: loyalty rests high and the person never walks out on a lord.</summary>
    Loyal,

    /// <summary>야심: wants rank, restless under a lord with few regions or less fame than their own.</summary>
    Ambitious,

    /// <summary>탐욕: silver persuades; an empty treasury sours the mood.</summary>
    Greedy,

    /// <summary>학구: wisdom grows into old age.</summary>
    Scholarly,

    /// <summary>매력: charm grows and people warm quickly.</summary>
    Charming,

    /// <summary>잔혹: executes prisoners without losing face at home.</summary>
    Cruel,

    /// <summary>경건: steady loyalty; grieves when prisoners are killed.</summary>
    Pious,

    /// <summary>방랑: may leave even a content court for the road.</summary>
    Wanderer,

    /// <summary>고집: loyalty moves slowly either way.</summary>
    Stubborn,

    /// <summary>인자: loved by the court, loses heart when prisoners are killed.</summary>
    Kind,
}

public enum Sex : byte
{
    Female,
    Male,
}

/// <summary>What a person does now. A drifter serves nobody; a prisoner is held by another faction while keeping their own.</summary>
public enum CharacterPost : byte
{
    Drifter,
    Child,
    Courtier,
    General,
    Governor,
    Ruler,
    Prisoner,

    /// <summary>Leads a free band outside every court, paid from their own purse and hired out by contract.</summary>
    Captain,

    /// <summary>Leads an outlaw band: a name on the bounty boards, outside every court until one pardons them.</summary>
    Chief,

    /// <summary>Rides with a hero (<see cref="Character.Follows"/>): shares their road, their battles and their purse, and serves no court.</summary>
    Companion,
}

/// <summary>Why a companion and the hero they rode with parted.</summary>
public enum CompanionParting : byte
{
    /// <summary>The hero sent them away.</summary>
    Dismissed,

    /// <summary>Days without pay wore their goodwill out.</summary>
    Unpaid,

    /// <summary>The hero died or was taken, and the company broke up where it stood.</summary>
    LeaderLost,

    /// <summary>A wanderer's feet, or a grudge against the hero, took them elsewhere.</summary>
    Restless,

    /// <summary>The hero presented them to a court, which took them in as one of its own.</summary>
    Introduced,

    /// <summary>The hero turned away when they told of their past, and their goodwill ran out.</summary>
    Spurned,
}

/// <summary>
/// What a companion is to the company, by the ability they are best at; each role lends the hero something of its own
/// (a blade's attack, a lieutenant's defence, a counsel's calm, a steward's thrift, a bard's renown).
/// </summary>
public enum CompanionRole : byte
{
    /// <summary>Valour: fights beside the hero and sharpens the company's attack.</summary>
    Blade,

    /// <summary>Wisdom: counsel that eases the hero's mind as the days pass.</summary>
    Counsel,

    /// <summary>Command: drills the company and stiffens its defence.</summary>
    Lieutenant,

    /// <summary>Governance: keeps the purse, so the company costs less to feed.</summary>
    Steward,

    /// <summary>Charm: carries the hero's name from inn to inn.</summary>
    Bard,
}

/// <summary>How one person feels about another, -100..100; friendships and grudges grow out of what they lived through together.</summary>
public readonly record struct Relation(int Other, int Value);

/// <summary>Copies (1 or 2) of a blood trait (an index into the campaign's blood trait list) a person carries.</summary>
public readonly record struct Gene(int Trait, int Copies);

/// <summary>
/// One person of the campaign world: a ruler, a general, a governor, a courtier, a child, a drifter in a tavern or a
/// prisoner. Everything about them is plain state that the campaign world hashes and saves; the world's daily step
/// ages them, moves their loyalty and lets couples have children.
/// </summary>
public sealed class Character
{
    public const int AbilityCount = 5;
    public const int MinAbility = 1;
    public const int MaxAbility = 100;
    public const int MaxLoyalty = 100;
    public const int AdultAge = 16;

    /// <summary>Lines a chronicle keeps; the oldest is dropped when a new one is written past this.</summary>
    public const int MaxDeeds = 24;

    public const int MaxRank = 5;

    /// <summary>The court rank from which a fief may be granted.</summary>
    public const int FiefRank = 3;

    /// <summary>Merit a person needs for each rank; index 0 is rank 0.</summary>
    public static readonly int[] RankMerit = { 0, 20, 50, 100, 170, 260 };

    private readonly int[] _abilities = new int[AbilityCount];

    public Character(int id, ContentId culture, Sex sex, string givenName, string familyName, bool familyFirst, string separator, int birthDay)
    {
        Id = id;
        Culture = culture;
        Sex = sex;
        GivenName = givenName ?? throw new ArgumentNullException(nameof(givenName));
        FamilyName = familyName ?? throw new ArgumentNullException(nameof(familyName));
        FamilyFirst = familyFirst;
        Separator = separator ?? throw new ArgumentNullException(nameof(separator));
        BirthDay = birthDay;
        for (int i = 0; i < AbilityCount; i++)
        {
            _abilities[i] = MinAbility;
        }
    }

    public int Id { get; }

    public ContentId Culture { get; }

    public Sex Sex { get; }

    public string GivenName { get; }

    /// <summary>The house the person belongs to; children take their father's.</summary>
    public string FamilyName { get; internal set; }

    /// <summary>Whether the culture says the house before the given name (한뫼 솔마루한) or after (엘드마르크 발트리크 하르트만).</summary>
    public bool FamilyFirst { get; }

    public string Separator { get; }

    public string Name => FamilyFirst ? FamilyName + Separator + GivenName : GivenName + Separator + FamilyName;

    /// <summary>Campaign day of birth; negative for people born before the world started.</summary>
    public int BirthDay { get; }

    /// <summary>Faction served, or -1 for a drifter. A prisoner keeps the faction they were taken from.</summary>
    public int Faction { get; set; } = -1;

    public CharacterPost Post { get; set; }

    /// <summary>Region the person stands in, or -1 while riding with the army they lead.</summary>
    public int Region { get; set; } = -1;

    /// <summary>Id of the army the person leads, or -1.</summary>
    public int Army { get; set; } = -1;

    /// <summary>Index of the region the person governs, or -1.</summary>
    public int Governs { get; set; } = -1;

    public CharacterTrait TraitA { get; set; }

    public CharacterTrait TraitB { get; set; }

    /// <summary>0..100 toward the faction served; below the leaving line a courtier may walk out.</summary>
    public int Loyalty { get; set; }

    /// <summary>Renown earned in the field and at court; it makes recruiting easier and ambitious men restless.</summary>
    public int Fame { get; set; }

    /// <summary>The person's own purse: spoils, bounties, pay and ransoms. A captain pays their band from it.</summary>
    public int Silver { get; set; }

    /// <summary>공적: service to the court now served, never below zero; it rises with victories, errands and years and falls to nothing on leaving.</summary>
    public int Merit { get; set; }

    /// <summary>격: the court rank merit has earned, 0 (none) to <see cref="MaxRank"/>; a fief needs <see cref="FiefRank"/>.</summary>
    public int Rank => RankOfMerit(Merit);

    /// <summary>Region held in fief from the court served, or -1. The holder takes a share of its income and keeps the title through captivity.</summary>
    public int Fief { get; set; } = -1;

    public int Spouse { get; set; } = -1;

    public int Father { get; set; } = -1;

    public int Mother { get; set; } = -1;

    /// <summary>Children born to this person.</summary>
    public int Children { get; set; }

    /// <summary>Faction holding this prisoner, or -1.</summary>
    public int HeldBy { get; set; } = -1;

    /// <summary>Campaign day the prisoner was taken.</summary>
    public int HeldSince { get; set; }

    /// <summary>Ability a child's lessons favour, as an <see cref="Ability"/> value, or -1 for no tutor.</summary>
    public int Education { get; set; } = -1;

    public int Battles { get; set; }

    public int Victories { get; set; }

    /// <summary>Campaign day of death, or -1 while alive.</summary>
    public int DeathDay { get; set; } = -1;

    /// <summary>Campaign day a recruiter or suitor last tried their luck; a refusal closes the door for a while.</summary>
    public int LastApproach { get; set; } = -1000;

    /// <summary>Id of the house the person belongs to: a family name shared is a house shared.</summary>
    public int House { get; set; } = -1;

    /// <summary>Where the person comes from on the road (hunter, deserter, fallen noble), or null; set once and kept.</summary>
    public ContentId? Background { get; set; }

    /// <summary>Id of the hero this companion rides with, or -1; only a <see cref="CharacterPost.Companion"/> follows anyone.</summary>
    public int Follows { get; set; } = -1;

    private int _travelTo = -1;

    internal Action<int, bool>? TravelStatusChanged { private get; set; }

    /// <summary>Region a lone rider of the road is on the way to, or -1 when stopped.</summary>
    public int TravelTo
    {
        get => _travelTo;
        set
        {
            bool wasTravelling = _travelTo >= 0;
            _travelTo = value;
            if (wasTravelling != (value >= 0))
            {
                TravelStatusChanged?.Invoke(Id, value >= 0);
            }
        }
    }

    /// <summary>Tick the rider arrives, or -1 when not on the way anywhere.</summary>
    public int ArriveTick { get; set; } = -1;

    /// <summary>People this one has sworn kinship with (의형제), in ascending id order; the bond outlives the road and the grave.</summary>
    public List<int> Sworn { get; } = new();

    public bool IsSwornTo(int other) => Sworn.Contains(other);

    /// <summary>스트레스 0..100: acts against the person's nature, grief and captivity raise it; at 100 the mind breaks.</summary>
    public int Stress { get; set; }

    /// <summary>Scars of past breaks.</summary>
    public Affliction Afflictions { get; set; }

    /// <summary>자질: the inborn gift for each ability, 1..10, before blood traits; passed down to children and sets how fast a child grows.</summary>
    public int[] Aptitudes { get; } = { 5, 5, 5, 5, 5 };

    /// <summary>The blood traits the person carries, one or two copies each, in ascending trait index order.</summary>
    public List<Gene> Genes { get; } = new();

    /// <summary>용모: the face genome, two alleles of every look gene; the client draws the portrait from what shows.</summary>
    public Looks Looks { get; } = new();

    /// <summary>Copies (0, 1 or 2) of the blood trait at the index.</summary>
    public int CopiesOf(int trait)
    {
        for (int i = 0; i < Genes.Count; i++)
        {
            if (Genes[i].Trait == trait)
            {
                return Genes[i].Copies;
            }
        }

        return 0;
    }

    /// <summary>Sets the copies of a blood trait, keeping <see cref="Genes"/> in order; 0 removes it.</summary>
    public void SetCopies(int trait, int copies)
    {
        copies = Math.Clamp(copies, 0, 2);
        for (int i = 0; i < Genes.Count; i++)
        {
            if (Genes[i].Trait == trait)
            {
                if (copies == 0)
                {
                    Genes.RemoveAt(i);
                }
                else
                {
                    Genes[i] = new Gene(trait, copies);
                }

                return;
            }

            if (Genes[i].Trait > trait)
            {
                if (copies > 0)
                {
                    Genes.Insert(i, new Gene(trait, copies));
                }

                return;
            }
        }

        if (copies > 0)
        {
            Genes.Add(new Gene(trait, copies));
        }
    }

    public bool Has(Affliction affliction) => (Afflictions & affliction) != 0;

    /// <summary>Wounds carried out of battle.</summary>
    public Scar Scars { get; set; }

    /// <summary>Honours earned in the field and the lists.</summary>
    public BattleMark Marks { get; set; }

    /// <summary>Victories in a row since the last defeat.</summary>
    public int WinStreak { get; set; }

    /// <summary>숙적: the person sworn as nemesis after two defeats running at their hands, or -1.</summary>
    public int Nemesis { get; set; } = -1;

    /// <summary>The general who beat this one last, or -1.</summary>
    public int LastBeatenBy { get; set; } = -1;

    public bool Has(Scar scar) => (Scars & scar) != 0;

    public bool Has(BattleMark mark) => (Marks & mark) != 0;

    /// <summary>Feelings toward other people, kept in ascending id order.</summary>
    public List<Relation> Relations { get; } = new();

    /// <summary>The chronicle of the life, oldest first, at most <see cref="MaxDeeds"/> lines.</summary>
    public List<Deed> Deeds { get; } = new();

    public bool IsAlive => DeathDay < 0;

    public int Valour => _abilities[(int)Ability.Valour];

    public int Wisdom => _abilities[(int)Ability.Wisdom];

    public int Command => _abilities[(int)Ability.Command];

    public int Governance => _abilities[(int)Ability.Governance];

    public int Charm => _abilities[(int)Ability.Charm];

    /// <summary>Sum of the five abilities, 5..500; the measure recruiters pay by.</summary>
    public int AbilitySum
    {
        get
        {
            int total = 0;
            for (int i = 0; i < AbilityCount; i++)
            {
                total += _abilities[i];
            }

            return total;
        }
    }

    public int Get(Ability ability) => _abilities[(int)ability];

    public void Set(Ability ability, int value) => _abilities[(int)ability] = Math.Clamp(value, MinAbility, MaxAbility);

    public void Raise(Ability ability, int delta) => Set(ability, Get(ability) + delta);

    public bool HasTrait(CharacterTrait trait) => TraitA == trait || TraitB == trait;

    /// <summary>The rank the given merit earns.</summary>
    public static int RankOfMerit(int merit)
    {
        int rank = 0;
        while (rank < MaxRank && merit >= RankMerit[rank + 1])
        {
            rank++;
        }

        return rank;
    }

    /// <summary>The ability the person is best at; ties go to the earlier one in the enum.</summary>
    public Ability BestAbility()
    {
        var best = Ability.Valour;
        for (int i = 1; i < AbilityCount; i++)
        {
            if (_abilities[i] > _abilities[(int)best])
            {
                best = (Ability)i;
            }
        }

        return best;
    }

    /// <summary>Whole years lived at <paramref name="day"/>, with <paramref name="daysPerYear"/> campaign days to a year.</summary>
    public int AgeAt(int day, int daysPerYear) => Math.Max(0, day - BirthDay) / Math.Max(1, daysPerYear);

    public bool IsAdultAt(int day, int daysPerYear) => AgeAt(day, daysPerYear) >= AdultAge;

    public int RelationWith(int other)
    {
        int index = IndexOfRelation(other);
        return index >= 0 ? Relations[index].Value : 0;
    }

    /// <summary>Moves the feeling toward <paramref name="other"/> by <paramref name="delta"/>, clamped to -100..100.</summary>
    public void ChangeRelation(int other, int delta)
    {
        if (other < 0 || other == Id)
        {
            return;
        }

        int index = IndexOfRelation(other);
        if (index >= 0)
        {
            Relations[index] = new Relation(other, Math.Clamp(Relations[index].Value + delta, -100, 100));
            return;
        }

        int at = 0;
        while (at < Relations.Count && Relations[at].Other < other)
        {
            at++;
        }

        Relations.Insert(at, new Relation(other, Math.Clamp(delta, -100, 100)));
    }

    private int IndexOfRelation(int other)
    {
        for (int i = 0; i < Relations.Count; i++)
        {
            if (Relations[i].Other == other)
            {
                return i;
            }

            if (Relations[i].Other > other)
            {
                break;
            }
        }

        return -1;
    }
}
