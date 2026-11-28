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

    public string? Shield { get; init; }

    public string? Mount { get; init; }

    public string? Cape { get; init; }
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
}
