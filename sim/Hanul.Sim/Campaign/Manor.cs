using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>Whose a manor is: a court's seat, a granted fief, a holding someone bought, or crown land the court keeps.</summary>
public enum ManorKind : byte
{
    /// <summary>The seat of a court; its ruler is the lord and the treasury pays.</summary>
    Seat,

    /// <summary>A fief granted to a member of the court, who is its lord and pays from their own purse.</summary>
    Fief,

    /// <summary>Bought by a person for themselves; it stays theirs, whoever holds the land around it.</summary>
    Holding,

    /// <summary>Land of the court without a lord of its own; the ruler looks after it and the treasury pays.</summary>
    Crown,
}

/// <summary>How much the manor's people are given to eat a day.</summary>
public enum Ration : byte
{
    None,
    Half,
    Normal,
    Extra,
}

/// <summary>How hard the lord taxes the manor's people.</summary>
public enum Levy : byte
{
    None,
    Light,
    Normal,
    Heavy,
}

/// <summary>What a commoner does with their days.</summary>
public enum CommonerJob : byte
{
    /// <summary>Lives in the manor and works nowhere in particular.</summary>
    Idle,

    /// <summary>Works at one of the manor's buildings.</summary>
    Worker,

    /// <summary>Carries the manor's arms in its garrison.</summary>
    Soldier,
}

/// <summary>
/// One of the manor's people (백성): the head of a household, named by the manor's culture, with three talents that grow
/// with what they do. Each stands for five people of their household when they go to war.
/// </summary>
public sealed class Commoner
{
    public const int MaxTalent = 20;

    public Commoner(int id, string given, string family, Sex sex, int birthDay)
    {
        Id = id;
        GivenName = given;
        FamilyName = family;
        Sex = sex;
        BirthDay = birthDay;
    }

    /// <summary>Number within the manor, never reused.</summary>
    public int Id { get; }

    public string GivenName { get; }

    public string FamilyName { get; }

    public Sex Sex { get; }

    public int BirthDay { get; }

    /// <summary>Strength and nerve: soldiers and heavy labour (1 to 20).</summary>
    public int Brawn { get; set; }

    /// <summary>Hand skill: workshops and fields work faster.</summary>
    public int Craft { get; set; }

    /// <summary>Wits and learning: school, markets and the making of officers.</summary>
    public int Wits { get; set; }

    /// <summary>Born with a gift: one talent far above their neighbours'.</summary>
    public bool Gifted { get; set; }

    public CommonerJob Job { get; set; }

    /// <summary>Building id they work at, or -1.</summary>
    public int Work { get; set; } = -1;

    /// <summary>Building id they live in, or -1 when homeless.</summary>
    public int Home { get; set; } = -1;

    /// <summary>For a soldier, the index of the weapon ware they carry, or -1.</summary>
    public int Arms { get; set; } = -1;

    /// <summary>A soldier who was given armour.</summary>
    public bool Armour { get; set; }

    /// <summary>Days of practice toward the next point of their trade's talent.</summary>
    public int Practice { get; set; }

    public int ArrivedDay { get; set; }

    public int Talents => Brawn + Craft + Wits;

    public int BestTalent => Math.Max(Brawn, Math.Max(Craft, Wits));

    public int AgeAt(int day, int daysPerYear) => Math.Max(0, day - BirthDay) / Math.Max(1, daysPerYear);
}

/// <summary>A building placed on a manor's grid, standing or still being raised.</summary>
public sealed class ManorBuilding
{
    public ManorBuilding(int id, int estate, int x, int y)
    {
        Id = id;
        Estate = estate;
        X = x;
        Y = y;
    }

    /// <summary>Number within the manor, never reused.</summary>
    public int Id { get; }

    /// <summary>Index into <see cref="CampaignWorld.EstateList"/>.</summary>
    public int Estate { get; }

    public int X { get; }

    public int Y { get; }

    /// <summary>Days of building left; 0 once it stands.</summary>
    public int BuildDays { get; set; }

    /// <summary>Work done toward the next cycle of its recipe, in percent-days.</summary>
    public int Progress { get; set; }

    /// <summary>Its last cycle found every input in store (or needed none).</summary>
    public bool Supplied { get; set; } = true;

    public bool Standing => BuildDays <= 0;
}

/// <summary>
/// A lord's own estate (장원): a grid of tiles in one region on which buildings are placed, the commoners who live and
/// work there, the wares in its stores, and how the lord feeds and taxes them. Its ring of walls defends the region.
/// </summary>
public sealed class Manor
{
    public const int GridWidth = 28;
    public const int GridHeight = 16;

    public Manor(int id, int region, ManorKind kind, string culture, int wares)
    {
        Id = id;
        Region = region;
        Kind = kind;
        Culture = culture;
        Stores = new int[wares];
    }

    public int Id { get; }

    public int Region { get; }

    public ManorKind Kind { get; set; }

    /// <summary>The person who owns a fief or a holding; -1 for seats and crown land.</summary>
    public int Holder { get; set; } = -1;

    /// <summary>The lord as reckoned at the last daily update, or -1 when nobody holds it.</summary>
    public int Lord { get; set; } = -1;

    /// <summary>Culture id whose names its people bear.</summary>
    public string Culture { get; }

    /// <summary>The steward runs it day to day: builds, staffs, feeds, taxes and sells by rule.</summary>
    public bool Steward { get; set; }

    public Ration Ration { get; set; } = Ration.Normal;

    public Levy Levy { get; set; } = Levy.Light;

    /// <summary>The people's mood, 0 (they leave) to 100 (they flock in).</summary>
    public int Happiness { get; set; } = 60;

    /// <summary>Count of each ware in store, by ware index.</summary>
    public int[] Stores { get; }

    public List<ManorBuilding> Buildings { get; } = new();

    public List<Commoner> People { get; } = new();

    public int NextBuilding { get; set; }

    public int NextCommoner { get; set; }

    public int FoundedDay { get; set; }

    /// <summary>Day the manor was last raided, besieged or sacked.</summary>
    public int HarmDay { get; set; } = -100000;

    /// <summary>Days in a row the people did not get all they were to eat.</summary>
    public int Hungry { get; set; }

    /// <summary>Soldiers sent off to war, all told.</summary>
    public int Mustered { get; set; }

    /// <summary>Commoners raised to the court, all told.</summary>
    public int Promoted { get; set; }

    // Reckoned at the daily update, for the screens; derived, never hashed.

    public int LastLevy { get; set; }

    /// <summary>Net silver the manor paid into (or took from) its purse today; derived, not saved.</summary>
    public int LastSilver { get; set; }

    public int LastEaten { get; set; }

    public int LastNeed { get; set; }

    public int LastVariety { get; set; }

    public int HappinessTarget { get; set; } = 60;

    public Commoner? CommonerById(int id)
    {
        for (int i = 0; i < People.Count; i++)
        {
            if (People[i].Id == id)
            {
                return People[i];
            }
        }

        return null;
    }

    public ManorBuilding? BuildingById(int id)
    {
        for (int i = 0; i < Buildings.Count; i++)
        {
            if (Buildings[i].Id == id)
            {
                return Buildings[i];
            }
        }

        return null;
    }
}

/// <summary>What a manor's ring of walls amounts to: whether it closes around the hall, what it is made of, its towers and gate, and who stands in it.</summary>
public readonly record struct ManorDefense(
    bool Enclosed,
    int Ring,
    bool StoneRing,
    int Towers,
    int Gates,
    int GateStrength,
    int Inside,
    int Soldiers,
    int Men)
{
    /// <summary>Wall levels the manor adds to its region: one for a closed ring, two of stone, one more with four towers.</summary>
    public int Walls => Enclosed ? (StoneRing ? 2 : 1) + (Towers >= 4 ? 1 : 0) : 0;
}

/// <summary>Why a manor action cannot be taken now, for the screens; null when it can.</summary>
public static class ManorObstacle
{
    public const string Lord = "lord";
    public const string Place = "place";
    public const string Ground = "ground";
    public const string Development = "development";
    public const string Unique = "unique";
    public const string Silver = "silver";
    public const string Wares = "wares";
    public const string Full = "full";
    public const string Arms = "arms";
    public const string Talent = "talent";
    public const string Army = "army";
    public const string Market = "market";
    public const string Store = "store";
    public const string Taken = "taken";
    public const string Here = "here";
}
