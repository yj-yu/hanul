using System.Text.Json.Serialization;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Content;

/// <summary>Shared role grid. Balance is tuned per role; each culture fills the roles with its own units.</summary>
public enum UnitRole
{
    Infantry,
    Spear,
    Archer,
    Cavalry,
    HeavyInfantry,
    HeavyCavalry,
    Skirmisher,
    Crossbow,
    Siege,
    Support,
    Unique,
}

/// <summary>Combat numbers of a unit type. Fractional values are <see cref="Fix64"/> parsed from decimal strings.</summary>
public sealed record UnitStats
{
    public required int Hp { get; init; }

    public required int Attack { get; init; }

    public required int Defense { get; init; }

    /// <summary>Tiles per second.</summary>
    public required Fix64 Speed { get; init; }

    /// <summary>Tiles. Melee units use roughly 1.2.</summary>
    public required Fix64 Range { get; init; }

    public required int Morale { get; init; }

    public required int Cost { get; init; }

    public required int Upkeep { get; init; }

    /// <summary>Bonus damage on the first strike after moving (cavalry).</summary>
    public int Charge { get; init; }

    /// <summary>Shots per soldier; zero for melee units.</summary>
    public int Ammo { get; init; }

    /// <summary>Damage a routing soldier deals to whoever it runs through, friend or foe (war beasts); zero for everyone else.</summary>
    public int Trample { get; init; }

    /// <summary>Extra enemies a blow also catches around its target (monsters' sweeping claws and tails); zero for everyone else.</summary>
    public int Cleave { get; init; }

    [JsonIgnore]
    public bool IsRanged => Ammo > 0;

    /// <summary>Distance covered in one battle tick.</summary>
    [JsonIgnore]
    public Fix64 SpeedPerTick => Speed / SimClock.BattleTicksPerSecond;
}

/// <summary>Layer part names, resolved against the culture's sprite kit by the client.</summary>
public sealed record SpriteKit
{
    public required string Body { get; init; }

    public required string Helmet { get; init; }

    public required string Weapon { get; init; }

    /// <summary>Replaces the human head part for jackal, scaled or horned heads.</summary>
    public string? Head { get; init; }

    public string? Shield { get; init; }

    public string? Mount { get; init; }

    public string? Cape { get; init; }

    /// <summary>How many times larger the client draws the sprite: 1 for soldiers, 2 or 3 for monsters.</summary>
    public int Scale { get; init; } = 1;
}

/// <summary>One culture's version of a role: 한뫼 각궁수, 천원 강노병, and so on.</summary>
public sealed record UnitType
{
    public required ContentId Id { get; init; }

    public required ContentId Culture { get; init; }

    public required UnitRole Role { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required UnitStats Stats { get; init; }

    public required SpriteKit Sprite { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    /// <summary>The sorcery the squad casts in battle, or null for ordinary soldiers.</summary>
    public UnitSpell? Spell { get; init; }

    // -1 until first read; one int so battles fought on several threads read and publish it safely
    private int _traits = -1;

    /// <summary>The tags the battle rules act on, parsed once; tags the rules do not know stay in <see cref="Tags"/> for packs and tools.</summary>
    [JsonIgnore]
    public UnitTraits Traits
    {
        get
        {
            int bits = Volatile.Read(ref _traits);
            if (bits < 0)
            {
                bits = (int)UnitTraitNames.Parse(Tags);
                Volatile.Write(ref _traits, bits);
            }

            return (UnitTraits)bits;
        }
    }
}

/// <summary>Unit tags with a meaning in battle. Pikes (<see cref="AntiCavalry"/>) hurt <see cref="Mounted"/> soldiers and blunt their charge; <see cref="ArmorPiercing"/> shots ignore defence.</summary>
[Flags]
public enum UnitTraits
{
    None = 0,
    Melee = 1,
    Ranged = 2,
    Mounted = 4,
    AntiCavalry = 8,
    ArmorPiercing = 16,
    Elite = 32,
    Levy = 64,
    Elephant = 128,

    /// <summary>돌메: takes no charge shock, +1 melee on hills.</summary>
    StoneFooted = 256,

    /// <summary>솔바람: full speed and double cover in woods.</summary>
    ForestBorn = 512,

    /// <summary>두억: its kills shake the enemy squad twice as hard.</summary>
    Terrifying = 1024,

    /// <summary>해인: full speed in water, ford and marsh, +2 melee in water.</summary>
    Amphibious = 2048,

    /// <summary>모래이리: a fifth faster on open ground and roads.</summary>
    Swift = 4096,

    /// <summary>여우비: shots hit it two thirds as often.</summary>
    Elusive = 8192,

    /// <summary>바르가: takes no charge shock and gets no cover.</summary>
    Giant = 16384,

    /// <summary>가람: full speed in marsh and ford, +2 melee in marsh, poisoned shots sap morale.</summary>
    MarshBorn = 32768,

    /// <summary>괴수: a casualty shakes it half as hard, a friend's rout does not shake it at all, and dread spells pass it by.</summary>
    Monster = 65536,
}

/// <summary>The content spelling of each <see cref="UnitTraits"/> flag.</summary>
public static class UnitTraitNames
{
    /// <summary>Folds the tags of a unit into flags, ignoring tags the battle rules do not know.</summary>
    public static UnitTraits Parse(IEnumerable<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        UnitTraits traits = UnitTraits.None;
        foreach (string tag in tags)
        {
            traits |= tag switch
            {
                "melee" => UnitTraits.Melee,
                "ranged" => UnitTraits.Ranged,
                "mounted" => UnitTraits.Mounted,
                "anti_cavalry" => UnitTraits.AntiCavalry,
                "armor_piercing" => UnitTraits.ArmorPiercing,
                "elite" => UnitTraits.Elite,
                "levy" => UnitTraits.Levy,
                "elephant" => UnitTraits.Elephant,
                "stone_footed" => UnitTraits.StoneFooted,
                "forest_born" => UnitTraits.ForestBorn,
                "terrifying" => UnitTraits.Terrifying,
                "amphibious" => UnitTraits.Amphibious,
                "swift" => UnitTraits.Swift,
                "elusive" => UnitTraits.Elusive,
                "giant" => UnitTraits.Giant,
                "marsh_born" => UnitTraits.MarshBorn,
                "monster" => UnitTraits.Monster,
                _ => UnitTraits.None,
            };
        }

        return traits;
    }
}
