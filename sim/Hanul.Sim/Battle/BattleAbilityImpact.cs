using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

[Flags]
public enum BattleAbilityEffect
{
    Support = 1,
    Recover = 2,
    Disrupt = 4,
    Mastery = 8,
    Strike = 16,
    Commander = 32,
}

public readonly record struct FormationMoraleEffect(int Points, bool Steadied, bool CrossedWaveringLine, bool CrossedRoutLine)
{
    internal static FormationMoraleEffect Combine(FormationMoraleEffect first, FormationMoraleEffect second) =>
        new(first.Points + second.Points, first.Steadied || second.Steadied,
            first.CrossedWaveringLine || second.CrossedWaveringLine, first.CrossedRoutLine || second.CrossedRoutLine);
}

public readonly record struct BattleAbilityTarget(int Subject, BattleAbilityEffect Effect, FixVec2 Position, int Soldiers = 0,
    FormationMoraleEffect Morale = default);

/// <summary>Recent visible effects of a resolved ability. Used by the presentation and rebuilt from play after a snapshot.</summary>
public sealed class BattleAbilityImpact(int tick, GeneralSkill? skill)
{
    private readonly List<BattleAbilityTarget> _targets = new();
    private HashSet<int>? _soldiersHit;
    private HashSet<int>? _formationsAffected;

    public int Tick { get; } = tick;
    public GeneralSkill? Skill { get; } = skill;
    public IReadOnlyList<BattleAbilityTarget> Targets => _targets;
    public bool RecoveredStamina { get; internal set; }
    public int RestoredHealth { get; internal set; }
    public int SoldiersTreated { get; internal set; }
    public int SevereWoundsCleared { get; internal set; }
    internal int FormationsAffected => _formationsAffected?.Count ?? 0;
    internal int UnseenSoldiers { get; private set; }

    internal void AffectFormation(Squad squad, BattleAbilityEffect effect, bool visible = true, FormationMoraleEffect morale = default)
    {
        (_formationsAffected ??= new HashSet<int>()).Add(squad.Id);
        if (!visible)
            return;
        for (int i = 0; i < _targets.Count; i++)
        {
            BattleAbilityTarget target = _targets[i];
            if (target.Subject == squad.Id && target.Effect is not (BattleAbilityEffect.Strike or BattleAbilityEffect.Commander))
            {
                _targets[i] = target with { Effect = target.Effect | effect, Morale = FormationMoraleEffect.Combine(target.Morale, morale) };
                return;
            }
        }
        _targets.Add(new BattleAbilityTarget(squad.Id, effect, squad.Anchor, Morale: morale));
    }

    internal void HitSoldier(in Soldier soldier, bool visible)
    {
        if (!(_soldiersHit ??= new HashSet<int>()).Add(soldier.Id))
            return;
        if (!visible)
        {
            UnseenSoldiers++;
            return;
        }

        for (int i = 0; i < _targets.Count; i++)
        {
            BattleAbilityTarget target = _targets[i];
            if (target.Subject == soldier.SquadId && target.Effect == BattleAbilityEffect.Strike)
            {
                int count = target.Soldiers + 1;
                _targets[i] = target with { Soldiers = count, Position = target.Position + (soldier.Position - target.Position) / count };
                return;
            }
        }
        _targets.Add(new BattleAbilityTarget(soldier.SquadId, BattleAbilityEffect.Strike, soldier.Position, Soldiers: 1));
    }

    internal void HitGeneral(General general) =>
        _targets.Add(new BattleAbilityTarget(general.Id, BattleAbilityEffect.Commander, general.Position));
}
