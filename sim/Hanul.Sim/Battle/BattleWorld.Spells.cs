using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>Battle sorcery: when sorcerer squads cast, where, and what each spell does when it lands.</summary>
public sealed partial class BattleWorld
{
    private readonly List<PendingSpell> _spells = new();
    private readonly List<int> _spellBuffer = new(256);
    private int _nextSpellId;

    /// <summary>Spells cast and not yet landed, in cast order: the client marks their spots while they wind up.</summary>
    public IReadOnlyList<PendingSpell> Spells => _spells;

    /// <summary>
    /// Once a tick: wards and cooldowns run down, spells whose wind-up is over land, and every few ticks each ready
    /// sorcerer squad looks for a spot to cast on: the commander's spot when one was given, otherwise the best target in
    /// reach for its kind of spell.
    /// </summary>
    private void UpdateSpells()
    {
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (squad.WardTicks > 0)
            {
                squad.WardTicks--;
            }

            if (squad.SpellCooldown > 0)
            {
                squad.SpellCooldown--;
            }
        }

        for (int i = 0; i < _spells.Count; i++)
        {
            if (_spells[i].LandTick <= Tick)
            {
                Land(_spells[i]);
            }
        }

        _spells.RemoveAll(s => s.LandTick <= Tick);

        if (Tick % SpellRules.CastCheckInterval != 0)
        {
            return;
        }

        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            UnitSpell? spell = _unitTypes[squad.UnitIndex].Spell;
            if (spell is null || squad.SpellCooldown > 0 || !squad.IsFighting || squad.Alive == 0 || squad.BlindTicks > 0
                || squad.Order == SquadOrderKind.Extract)
            {
                continue;
            }

            FixVec2? target = squad.CastOrdered ? OrderedSpot(squad, spell) : ChooseSpot(squad, spell);
            if (target is FixVec2 spot)
            {
                Cast(squad, spell, spot);
            }
        }
    }

    /// <summary>The commander's spot once the squad has it in reach; until then the squad holds its spell for it.</summary>
    private FixVec2? OrderedSpot(Squad squad, UnitSpell spell)
    {
        Fix64 range = spell.Range;
        return FixVec2.DistanceSquared(squad.Anchor, squad.CastTarget) <= range * range ? squad.CastTarget : null;
    }

    /// <summary>
    /// Where a squad left to itself casts, or null to wait: fire, thunder and dread fall on the strongest enemy squad in
    /// reach (fire never where friends stand close), a ward on the friend in reach losing most men in the press, a
    /// healing rite on the friend in reach with the most wounds to bind.
    /// </summary>
    private FixVec2? ChooseSpot(Squad caster, UnitSpell spell)
    {
        Fix64 rangeSquared = spell.Range * spell.Range;
        bool hostile = spell.Kind is SpellKind.Fire or SpellKind.Thunder or SpellKind.Dread;
        Squad? best = null;
        FixVec2 bestSpot = FixVec2.Zero;
        long bestScore = 0;
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad other = _squads[i];
            if (!other.IsFighting || other.Alive == 0 || (other.Side != caster.Side) != hostile)
            {
                continue;
            }

            if (hostile && other.Hidden)
            {
                continue;
            }

            if (FixVec2.DistanceSquared(caster.Anchor, other.Anchor) > rangeSquared)
            {
                continue;
            }

            FixVec2 spot = Centroid(other);
            long score;
            switch (spell.Kind)
            {
                case SpellKind.Fire:
                    score = FriendsNear(caster.Side, spot, spell.Radius + SpellRules.FriendlyFireMargin) ? 0 : other.Alive;
                    break;
                case SpellKind.Dread:
                    score = (_unitTypes[other.UnitIndex].Traits & UnitTraits.Monster) != 0 ? 0 : other.Alive;
                    break;
                case SpellKind.Thunder:
                    score = other.Alive;
                    break;
                case SpellKind.Ward:
                    score = other.WardTicks == 0 && EnemyNear(other.Side, other.Anchor, SpellRules.PressRadius)
                        ? (long)(other.AliveAtLastCheck - other.Alive + 1) * 1000 + other.Alive
                        : 0;
                    break;
                case SpellKind.Mend:
                    long wounds = WoundsOf(other);
                    score = wounds >= spell.Power * SpellRules.MendThreshold ? wounds : 0;
                    break;
                default:
                    score = 0;
                    break;
            }

            if (score > bestScore)
            {
                best = other;
                bestScore = score;
                bestSpot = spot;
            }
        }

        return best is null ? null : bestSpot;
    }

    private void Cast(Squad squad, UnitSpell spell, FixVec2 spot)
    {
        // A thinned circle casts weaker: half the power from the circle itself, half from the share still standing.
        int power = System.Math.Max(1, spell.Power * (squad.SoldierCount + squad.Alive) / (2 * System.Math.Max(1, squad.SoldierCount)));
        _spells.Add(new PendingSpell(
            _nextSpellId++,
            squad.Id,
            squad.Side,
            spell.Kind,
            squad.Anchor,
            ClampToField(spot),
            Tick,
            Tick + spell.Windup,
            power,
            spell.Radius,
            spell.Duration * SimClock.BattleTicksPerSecond));
        squad.SpellCooldown = spell.Cooldown * SimClock.BattleTicksPerSecond;
        squad.SpellCasts++;
        squad.CastOrdered = false;
        squad.Hidden = false;
        _lastHurtTick = Tick;
    }

    /// <summary>What a spell does where it lands. Damage joins the tick's other blows, so it lands with them.</summary>
    private void Land(PendingSpell spell)
    {
        Fix64 radiusSquared = spell.Radius * spell.Radius;
        switch (spell.Kind)
        {
            case SpellKind.Fire:
            case SpellKind.Thunder:
            {
                bool fire = spell.Kind == SpellKind.Fire;
                _spellBuffer.Clear();
                _grid.Query(spell.Target, spell.Radius + Fix64.One, _spellBuffer);
                for (int k = 0; k < _spellBuffer.Count; k++)
                {
                    ref readonly Soldier target = ref _soldiers[_spellBuffer[k]];
                    if (!target.IsAlive || (!fire && target.Side == spell.Side) || FixVec2.DistanceSquared(target.Position, spell.Target) > radiusSquared)
                    {
                        continue;
                    }

                    // Fire is turned a little by armour; a bolt from the sky is not.
                    int defence = fire ? _unitTypes[target.UnitIndex].Stats.Defense / 2 : 0;
                    int damage = System.Math.Max(1, spell.Power - defence + Random.NextInt(0, 6));
                    _pendingHits.Add(new PendingHit(target.Id, damage, TargetIsGeneral: false, SourceGeneralId: -1, Terror: true));
                    if (!fire)
                    {
                        Squad struck = _squads[target.SquadId];
                        struck.DisorderTicks = System.Math.Max(struck.DisorderTicks, spell.DurationTicks);
                    }
                }

                for (int i = 0; i < _generals.Length; i++)
                {
                    General g = _generals[i];
                    if (g.IsAlive && (fire || g.Side != spell.Side) && FixVec2.DistanceSquared(g.Position, spell.Target) <= radiusSquared)
                    {
                        int damage = System.Math.Max(1, (spell.Power - (fire ? g.Stats.Defense / 2 : 0)) / 2);
                        _pendingHits.Add(new PendingHit(g.Id, damage, TargetIsGeneral: true, SourceGeneralId: -1));
                    }
                }

                if (fire && FireRules.Burns(_weather))
                {
                    _fire.TryIgnite(_field, spell.Target, Random);
                    _fire.TryIgnite(_field, spell.Target + new FixVec2(spell.Radius / 2, Fix64.Zero), Random);
                    _fire.TryIgnite(_field, spell.Target - new FixVec2(spell.Radius / 2, Fix64.Zero), Random);
                }

                break;
            }

            case SpellKind.Dread:
                for (int i = 0; i < _squads.Length; i++)
                {
                    Squad squad = _squads[i];
                    if (squad.Side != spell.Side && squad.IsFighting && (_unitTypes[squad.UnitIndex].Traits & UnitTraits.Monster) == 0
                        && FixVec2.DistanceSquared(squad.Anchor, spell.Target) <= radiusSquared)
                    {
                        squad.Morale = Fix64.Max(Fix64.Zero, squad.Morale - Fix64.FromInt(spell.Power));
                        if (squad.Morale < WaverMorale)
                        {
                            squad.State = SquadState.Wavering;
                        }
                    }
                }

                break;

            case SpellKind.Ward:
                for (int i = 0; i < _squads.Length; i++)
                {
                    Squad squad = _squads[i];
                    if (squad.Side == spell.Side && squad.IsFighting && FixVec2.DistanceSquared(squad.Anchor, spell.Target) <= radiusSquared)
                    {
                        squad.WardTicks = System.Math.Max(squad.WardTicks, spell.DurationTicks);
                    }
                }

                break;

            case SpellKind.Mend:
                for (int i = 0; i < _squads.Length; i++)
                {
                    Squad squad = _squads[i];
                    if (squad.Side != spell.Side || !squad.IsFighting || FixVec2.DistanceSquared(squad.Anchor, spell.Target) > radiusSquared)
                    {
                        continue;
                    }

                    int full = _unitTypes[squad.UnitIndex].Stats.Hp;
                    int end = squad.FirstSoldier + squad.SoldierCount;
                    for (int j = squad.FirstSoldier; j < end; j++)
                    {
                        if (_soldiers[j].IsAlive && _soldiers[j].State == SoldierState.Fighting)
                        {
                            _soldiers[j].Hp = System.Math.Min(full, _soldiers[j].Hp + spell.Power);
                        }
                    }

                    Fix64 maxMorale = Fix64.FromInt(_unitTypes[squad.UnitIndex].Stats.Morale);
                    squad.Morale = Fix64.Min(maxMorale, squad.Morale + Fix64.FromInt(spell.Power / 4));
                }

                break;

            default:
                break;
        }
    }

    private bool FriendsNear(int side, FixVec2 spot, Fix64 radius)
    {
        Fix64 radiusSquared = radius * radius;
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (squad.Side == side && squad.Alive > 0 && squad.State != SquadState.Destroyed && FixVec2.DistanceSquared(Centroid(squad), spot) <= radiusSquared)
            {
                return true;
            }
        }

        for (int i = 0; i < _generals.Length; i++)
        {
            if (_generals[i].Side == side && _generals[i].IsAlive && FixVec2.DistanceSquared(_generals[i].Position, spot) <= radiusSquared)
            {
                return true;
            }
        }

        return false;
    }

    private bool EnemyNear(int side, FixVec2 spot, Fix64 radius)
    {
        Fix64 radiusSquared = radius * radius;
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (squad.Side != side && squad.IsFighting && squad.Alive > 0 && FixVec2.DistanceSquared(squad.Anchor, spot) <= radiusSquared)
            {
                return true;
            }
        }

        return false;
    }

    internal long WoundsOf(Squad squad)
    {
        int full = _unitTypes[squad.UnitIndex].Stats.Hp;
        long wounds = 0;
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            if (_soldiers[i].IsAlive)
            {
                wounds += full - _soldiers[i].Hp;
            }
        }

        return wounds;
    }

    /// <summary>The share of a blow that gets through to a soldier: two thirds under a ward, never less than one.</summary>
    private int Warded(int soldierId, int damage) =>
        _squads[_soldiers[soldierId].SquadId].WardTicks > 0 ? System.Math.Max(1, damage * 2 / 3) : damage;

    /// <summary>Sets a soldier's hp directly, for tests of healing.</summary>
    internal void SetHpForTests(int soldierId, int hp) => _soldiers[soldierId].Hp = hp;

    private void HashSpells(StateHasher hasher)
    {
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad q = _squads[i];
            hasher.Add(q.SpellCooldown);
            hasher.Add(q.SpellCasts);
            hasher.Add(q.WardTicks);
            hasher.Add(q.CastOrdered ? 1 : 0);
            hasher.Add(q.CastTarget);
        }

        hasher.Add(_nextSpellId);
        hasher.Add(_spells.Count);
        foreach (PendingSpell s in _spells)
        {
            hasher.Add(s.Id);
            hasher.Add(s.CasterSquadId);
            hasher.Add(s.Side);
            hasher.Add((byte)s.Kind);
            hasher.Add(s.Origin);
            hasher.Add(s.Target);
            hasher.Add(s.CastTick);
            hasher.Add(s.LandTick);
            hasher.Add(s.Power);
            hasher.Add(s.Radius);
            hasher.Add(s.DurationTicks);
        }
    }

    private void WriteSpells(SimWriter writer)
    {
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad q = _squads[i];
            writer.WriteInt32(q.SpellCooldown);
            writer.WriteInt32(q.SpellCasts);
            writer.WriteInt32(q.WardTicks);
            writer.WriteBool(q.CastOrdered);
            writer.WriteFixVec2(q.CastTarget);
        }

        writer.WriteInt32(_nextSpellId);
        writer.WriteInt32(_spells.Count);
        foreach (PendingSpell s in _spells)
        {
            writer.WriteInt32(s.Id);
            writer.WriteInt32(s.CasterSquadId);
            writer.WriteByte(s.Side);
            writer.WriteByte((byte)s.Kind);
            writer.WriteFixVec2(s.Origin);
            writer.WriteFixVec2(s.Target);
            writer.WriteInt32(s.CastTick);
            writer.WriteInt32(s.LandTick);
            writer.WriteInt32(s.Power);
            writer.WriteFix64(s.Radius);
            writer.WriteInt32(s.DurationTicks);
        }
    }

    /// <summary>Reads what <see cref="WriteSpells"/> wrote; the squads must already be loaded.</summary>
    private void ReadSpells(SimReader reader)
    {
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad q = _squads[i];
            q.SpellCooldown = reader.ReadInt32();
            q.SpellCasts = reader.ReadInt32();
            q.WardTicks = reader.ReadInt32();
            q.CastOrdered = reader.ReadBool();
            q.CastTarget = reader.ReadFixVec2();
        }

        _nextSpellId = reader.ReadInt32();
        int count = reader.ReadInt32();
        _spells.Clear();
        for (int i = 0; i < count; i++)
        {
            _spells.Add(new PendingSpell(
                reader.ReadInt32(),
                reader.ReadInt32(),
                reader.ReadByte(),
                (SpellKind)reader.ReadByte(),
                reader.ReadFixVec2(),
                reader.ReadFixVec2(),
                reader.ReadInt32(),
                reader.ReadInt32(),
                reader.ReadInt32(),
                reader.ReadFix64(),
                reader.ReadInt32()));
        }
    }
}

/// <summary>A spell on its way down: cast by a squad at a spot, landing when its wind-up is over.</summary>
public sealed record PendingSpell(
    int Id,
    int CasterSquadId,
    byte Side,
    SpellKind Kind,
    FixVec2 Origin,
    FixVec2 Target,
    int CastTick,
    int LandTick,
    int Power,
    Fix64 Radius,
    int DurationTicks);

/// <summary>The numbers of battle sorcery that are the same for every circle.</summary>
public static class SpellRules
{
    /// <summary>Ticks between a ready circle's looks for a target.</summary>
    public const int CastCheckInterval = 5;

    /// <summary>Tiles beyond a fireball's reach that friends must stand clear before a circle left to itself throws it.</summary>
    public static readonly Fix64 FriendlyFireMargin = Fix64.FromInt(3);

    /// <summary>A friend this close to an enemy squad is in the press and worth a ward.</summary>
    public static readonly Fix64 PressRadius = Fix64.FromInt(7);

    /// <summary>A circle left to itself mends only a squad with at least this many times its power in wounds.</summary>
    public const int MendThreshold = 4;
}
