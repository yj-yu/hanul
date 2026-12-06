using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

[Flags]
public enum GeneralButtons : byte
{
    None = 0,
    Attack = 1,
    Block = 2,
    Dash = 4,

    /// <summary>The 「집결」 shout: nearby routing squads rally at once and fighting squads take heart.</summary>
    Rally = 8,

    /// <summary>The culture's first skill (see <see cref="GeneralStats.Skills"/>).</summary>
    Skill1 = 16,

    /// <summary>The culture's second skill.</summary>
    Skill2 = 32,

    /// <summary>Challenges the nearest enemy general within <see cref="BattleWorld.DuelChallengeRadius"/> to single combat.</summary>
    Duel = 64,
}

public enum GeneralState : byte
{
    Alive = 0,
    Down = 1,
}

/// <summary>Combat numbers of a general. Content-driven archetypes replace these defaults in a later sprint.</summary>
public sealed record GeneralStats
{
    public static GeneralStats Default { get; } = new();

    public int Hp { get; init; } = 600;

    public int Attack { get; init; } = 45;

    public int Defense { get; init; } = 12;

    /// <summary>Tiles per second on foot.</summary>
    public Fix64 Speed { get; init; } = Fix64.FromInt(3);

    /// <summary>Melee reach in tiles.</summary>
    public Fix64 Reach { get; init; } = Fix64.FromFraction(3, 2);

    public int MaxStamina { get; init; } = 100;

    /// <summary>Culture skills in button order: the first answers <see cref="GeneralButtons.Skill1"/>, the second <see cref="GeneralButtons.Skill2"/>.</summary>
    public IReadOnlyList<GeneralSkill> Skills { get; init; } = Array.Empty<GeneralSkill>();

    /// <summary>Battle stats from a culture's archetype.</summary>
    public static GeneralStats From(GeneralArchetype archetype)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        return new GeneralStats
        {
            Hp = archetype.Hp,
            Attack = archetype.Attack,
            Defense = archetype.Defense,
            Speed = archetype.Speed,
            Reach = archetype.Reach,
            MaxStamina = archetype.Stamina,
            Skills = archetype.Skills,
        };
    }
}

public sealed record GeneralSetup(int Side, int PlayerId, FixVec2 Position, Fix64 Facing, GeneralStats? Stats = null)
{
    public int FieldCorps { get; init; }
    public int LeadSquadId { get; init; } = -1;
}

/// <summary>
/// One tick of player input for a general. The client sends one per tick; the server schedules it for the
/// tick it should apply to. Several inputs for the same tick resolve to the last one in sequence order.
/// </summary>
public sealed record GeneralInputCommand : SimCommand
{
    public required int GeneralId { get; init; }

    /// <summary>Desired movement direction; a length above one is normalised.</summary>
    public FixVec2 Move { get; init; }

    /// <summary>Aim direction; zero keeps the current facing (or follows movement).</summary>
    public FixVec2 Aim { get; init; }

    public GeneralButtons Buttons { get; init; }
}

public enum GeneralAbilityBlocker
{
    Unavailable,
    None,
    Cooldown,
    Stamina,
}

public readonly record struct GeneralAbilityStatus(GeneralAbilityBlocker Blocker, int CooldownTicks, int StaminaCost)
{
    public bool Ready => Blocker == GeneralAbilityBlocker.None;
}

/// <summary>
/// The player's avatar on the battlefield: moves freely, swings at everything in a cone, blocks, dashes,
/// steadies nearby squads by presence and shakes them when it falls.
/// </summary>
public sealed class General
{
    public int Id { get; init; }

    public byte Side { get; init; }

    public int PlayerId { get; init; }

    public GeneralStats Stats { get; init; } = GeneralStats.Default;
    public int FieldCorps { get; internal set; }
    public int LeadSquadId { get; internal set; } = -1;

    public FixVec2 Position { get; set; }

    public Fix64 Facing { get; set; }

    public int Hp { get; set; }

    /// <summary>0 to MaxStamina; swings, dashes and blocking spend it.</summary>
    public Fix64 Stamina { get; set; }

    public int AttackCooldown { get; set; }

    public int DashTicks { get; set; }

    public int DashCooldown { get; set; }

    public bool Blocking { get; set; }

    public GeneralState State { get; set; }

    public int Kills { get; set; }

    /// <summary>Ticks until the next 「집결」 shout is allowed.</summary>
    public int RallyCooldown { get; set; }

    /// <summary>How many times this general has shouted 「집결」; shown in the battle result.</summary>
    public int RallyShouts { get; set; }

    /// <summary>Ticks left of fighting at the front: set whenever the general's own blow lands on an enemy soldier.</summary>
    public int FrontTicks { get; set; }

    /// <summary>Whether the general is fighting in the front line now, steadying their own men.</summary>
    public bool AtTheFront => IsAlive && FrontTicks > 0;

    /// <summary>Ticks until each culture skill is allowed again, in <see cref="GeneralStats.Skills"/> order.</summary>
    public int[] SkillCooldowns { get; } = new int[MaxSkills];

    /// <summary>How many culture skills this general has used; shown in the battle result.</summary>
    public int SkillCasts { get; set; }

    /// <summary>Id of the general this one is fighting in single combat, or -1.</summary>
    public int DuelWith { get; set; } = -1;

    /// <summary>Ticks the current duel has lasted.</summary>
    public int DuelTicks { get; set; }

    /// <summary>Ticks until this general may challenge or be challenged again.</summary>
    public int DuelCooldown { get; set; }

    public int DuelsWon { get; set; }

    public int DuelsLost { get; set; }

    public bool InDuel => DuelWith >= 0;

    public const int MaxSkills = GeneralArchetype.MaxSkills;
    private BattleAbilityImpact?[]? _abilityImpacts;
    private BattleTechniqueTally[]? _techniqueTallies;

    /// <summary>Cumulative results for one technique in the general's equipped skill order.</summary>
    public BattleTechniqueTally TechniqueTallyAt(int slot) =>
        (uint)slot < MaxSkills ? _techniqueTallies?[slot] ?? default : default;

    internal void SetTechniqueTally(int slot, BattleTechniqueTally tally) =>
        (_techniqueTallies ??= new BattleTechniqueTally[MaxSkills])[slot] = tally;

    /// <summary>The last result for rally (slot zero) or a culture technique, if this world observed its execution.</summary>
    public BattleAbilityImpact? AbilityImpactAt(int slot) =>
        (uint)slot <= MaxSkills ? _abilityImpacts?[slot] : null;

    internal BattleAbilityImpact RecordAbility(int tick, int slot, GeneralSkill? skill = null)
    {
        var impact = new BattleAbilityImpact(tick, skill);
        (_abilityImpacts ??= new BattleAbilityImpact?[MaxSkills + 1])[slot] = impact;
        return impact;
    }
    public const int RallyStaminaCost = 30;

    public GeneralAbilityStatus RallyStatus => AbilityStatus(RallyCooldown, RallyStaminaCost);

    public GeneralAbilityStatus SkillStatus(int slot) =>
        (uint)slot < (uint)Math.Min(Stats.Skills.Count, MaxSkills)
            ? AbilityStatus(SkillCooldowns[slot], Stats.Skills[slot].Stamina) : default;

    private GeneralAbilityStatus AbilityStatus(int cooldown, int cost) =>
        new(!IsAlive ? GeneralAbilityBlocker.Unavailable
            : cooldown > 0 ? GeneralAbilityBlocker.Cooldown
            : Stamina < Fix64.FromInt(cost) ? GeneralAbilityBlocker.Stamina
            : GeneralAbilityBlocker.None, cooldown, cost);

    public FixVec2 PendingMove { get; set; }

    public FixVec2 PendingAim { get; set; }

    public GeneralButtons PendingButtons { get; set; }

    public bool IsAlive => State == GeneralState.Alive;

    public Fix64 SpeedPerTick => Stats.Speed / SimClock.BattleTicksPerSecond;
}
