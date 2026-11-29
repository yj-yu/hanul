using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>The numbers of a fire attack (화공).</summary>
public static class FireRules
{
    /// <summary>Seconds a cell of woods burns before it is ash.</summary>
    public const int BurnSeconds = 15;

    /// <summary>Damage a soldier standing in flames takes every second.</summary>
    public const int BurnDamage = 9;

    /// <summary>Chance a fire arrow landing in dry woods sets them alight.</summary>
    public static readonly Fix64 IgniteChance = Fix64.FromFraction(1, 3);

    /// <summary>Chance, each second, that a burning cell sets each wooded neighbour alight.</summary>
    public static readonly Fix64 SpreadChance = Fix64.FromFraction(1, 4);

    /// <summary>True when fire can take: rain and snow put every fire arrow out.</summary>
    public static bool Burns(BattleWeather weather) => weather is not (BattleWeather.Rain or BattleWeather.Snow);
}

/// <summary>
/// Fire on the battlefield: which cells of woods burn and for how long, and which are burnt out. Cells are kept in
/// ascending order so spreading, hashing and saving always walk them the same way.
/// </summary>
public sealed class BattleFire
{
    private readonly int _size;
    private readonly List<int> _burning = new();
    private readonly List<int> _seconds = new();
    private readonly List<int> _burnt = new();

    public BattleFire(int size)
    {
        _size = size;
    }

    /// <summary>True while anything burns.</summary>
    public bool Any => _burning.Count > 0;

    /// <summary>Burning cells (y * size + x), ascending.</summary>
    public IReadOnlyList<int> Burning => _burning;

    /// <summary>Burnt-out cells, ascending.</summary>
    public IReadOnlyList<int> Burnt => _burnt;

    /// <summary>Side of the square field in cells.</summary>
    public int Size => _size;

    public bool IsBurning(FixVec2 position) => Cell(position) is int cell && _burning.BinarySearch(cell) >= 0;

    public bool IsBurnt(FixVec2 position) => Cell(position) is int cell && _burnt.BinarySearch(cell) >= 0;

    /// <summary>A fire arrow lands: dry woods there may catch.</summary>
    public void TryIgnite(Battlefield field, FixVec2 position, DeterministicRandom random)
    {
        if (Cell(position) is not int cell || field.At(position) != Ground.Forest || _burnt.BinarySearch(cell) >= 0 || _burning.BinarySearch(cell) >= 0)
        {
            return;
        }

        if (random.Chance(FireRules.IgniteChance))
        {
            Insert(cell, FireRules.BurnSeconds);
        }
    }

    /// <summary>One second of fire: every burning cell may light its wooded neighbours, then burns down a second.</summary>
    public void Spread(Battlefield field, BattleWeather weather, DeterministicRandom random)
    {
        var lit = new List<int>();
        bool spreads = FireRules.Burns(weather);
        for (int i = 0; i < _burning.Count; i++)
        {
            int cell = _burning[i];
            if (spreads)
            {
                int x = cell % _size;
                int y = cell / _size;
                TrySpread(field, x + 1, y, random, lit);
                TrySpread(field, x - 1, y, random, lit);
                TrySpread(field, x, y + 1, random, lit);
                TrySpread(field, x, y - 1, random, lit);
            }

            // Rain drowns a fire three times as fast.
            _seconds[i] -= spreads ? 1 : 3;
        }

        for (int i = _burning.Count - 1; i >= 0; i--)
        {
            if (_seconds[i] <= 0)
            {
                int cell = _burning[i];
                _burning.RemoveAt(i);
                _seconds.RemoveAt(i);
                int at = _burnt.BinarySearch(cell);
                _burnt.Insert(~at, cell);
            }
        }

        foreach (int cell in lit)
        {
            if (_burning.BinarySearch(cell) < 0)
            {
                Insert(cell, FireRules.BurnSeconds);
            }
        }
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_burning.Count);
        for (int i = 0; i < _burning.Count; i++)
        {
            hasher.Add(_burning[i]);
            hasher.Add(_seconds[i]);
        }

        hasher.Add(_burnt.Count);
        foreach (int cell in _burnt)
        {
            hasher.Add(cell);
        }
    }

    public void Write(SimWriter writer)
    {
        writer.WriteInt32(_burning.Count);
        for (int i = 0; i < _burning.Count; i++)
        {
            writer.WriteInt32(_burning[i]);
            writer.WriteInt32(_seconds[i]);
        }

        writer.WriteInt32(_burnt.Count);
        foreach (int cell in _burnt)
        {
            writer.WriteInt32(cell);
        }
    }

    public void Read(SimReader reader)
    {
        _burning.Clear();
        _seconds.Clear();
        _burnt.Clear();
        int burning = reader.ReadInt32();
        for (int i = 0; i < burning; i++)
        {
            _burning.Add(reader.ReadInt32());
            _seconds.Add(reader.ReadInt32());
        }

        int burnt = reader.ReadInt32();
        for (int i = 0; i < burnt; i++)
        {
            _burnt.Add(reader.ReadInt32());
        }
    }

    private void TrySpread(Battlefield field, int x, int y, DeterministicRandom random, List<int> lit)
    {
        if (x < 0 || y < 0 || x >= _size || y >= _size || field.At(x, y) != Ground.Forest)
        {
            return;
        }

        int cell = y * _size + x;
        if (_burning.BinarySearch(cell) >= 0 || _burnt.BinarySearch(cell) >= 0 || lit.Contains(cell))
        {
            return;
        }

        if (random.Chance(FireRules.SpreadChance))
        {
            lit.Add(cell);
        }
    }

    private void Insert(int cell, int seconds)
    {
        int at = _burning.BinarySearch(cell);
        if (at >= 0)
        {
            return;
        }

        _burning.Insert(~at, cell);
        _seconds.Insert(~at, seconds);
    }

    private int? Cell(FixVec2 position)
    {
        int x = position.X.FloorToInt();
        int y = position.Y.FloorToInt();
        return x < 0 || y < 0 || x >= _size || y >= _size ? null : y * _size + x;
    }
}
