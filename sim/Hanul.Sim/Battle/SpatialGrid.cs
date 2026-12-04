using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>
/// Uniform grid over the battlefield rebuilt every tick with a counting sort. Queries return soldier ids
/// cell by cell in row-major order and ascending id within a cell, so iteration order never depends on
/// memory layout or insertion history.
/// </summary>
public sealed class SpatialGrid
{
    private const ushort MixedSides = 256;
    private readonly int _cellSize;
    private readonly int _cellsPerSide;
    private readonly int[] _cellStart;
    private readonly int[] _cellCount;
    private readonly ushort[] _cellSide;
    private int[] _items;
    private int[] _cellOf;

    public SpatialGrid(int fieldSize, int cellSize, int capacity)
    {
        if (fieldSize <= 0 || cellSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cellSize), "Field and cell sizes must be positive.");
        }

        _cellSize = cellSize;
        _cellsPerSide = (fieldSize + cellSize - 1) / cellSize;
        _cellStart = new int[_cellsPerSide * _cellsPerSide + 1];
        _cellCount = new int[_cellsPerSide * _cellsPerSide];
        _cellSide = new ushort[_cellCount.Length];
        _items = new int[System.Math.Max(1, capacity)];
        _cellOf = new int[System.Math.Max(1, capacity)];
    }

    public int CellsPerSide => _cellsPerSide;

    public int CellSize => _cellSize;

    public void Rebuild(ReadOnlySpan<Soldier> soldiers)
    {
        if (_items.Length < soldiers.Length)
        {
            _items = new int[soldiers.Length];
            _cellOf = new int[soldiers.Length];
        }

        Array.Clear(_cellCount);
        for (int i = 0; i < soldiers.Length; i++)
        {
            if (!soldiers[i].IsAlive)
            {
                _cellOf[i] = -1;
                continue;
            }

            int cell = CellIndexOf(soldiers[i].Position);
            _cellOf[i] = cell;
            ushort side = soldiers[i].Side;
            if (_cellCount[cell] == 0)
            {
                _cellSide[cell] = side;
            }
            else if (_cellSide[cell] != side)
            {
                _cellSide[cell] = MixedSides;
            }
            _cellCount[cell]++;
        }

        _cellStart[0] = 0;
        for (int c = 0; c < _cellCount.Length; c++)
        {
            _cellStart[c + 1] = _cellStart[c] + _cellCount[c];
        }

        Array.Clear(_cellCount);
        for (int i = 0; i < soldiers.Length; i++)
        {
            int cell = _cellOf[i];
            if (cell < 0)
            {
                continue;
            }

            _items[_cellStart[cell] + _cellCount[cell]] = i;
            _cellCount[cell]++;
        }
    }

    /// <summary>Appends every soldier id whose cell touches the square around <paramref name="center"/>.</summary>
    public void Query(FixVec2 center, Fix64 radius, List<int> results) =>
        Query(center, radius, results, excludedSide: -1);

    /// <summary>Omits cells containing only soldiers from the querying side. Mixed cells retain the usual order.</summary>
    internal void QueryEnemyCandidates(FixVec2 center, Fix64 radius, int side, List<int> results) =>
        Query(center, radius, results, excludedSide: side is >= 0 and <= byte.MaxValue ? side : -1);

    private void Query(FixVec2 center, Fix64 radius, List<int> results, int excludedSide)
    {
        ArgumentNullException.ThrowIfNull(results);
        var (minX, minY, maxX, maxY) = CellBounds(center, radius);
        for (int cy = minY; cy <= maxY; cy++)
        {
            for (int cx = minX; cx <= maxX; cx++)
            {
                int cell = cy * _cellsPerSide + cx;
                if (_cellSide[cell] == excludedSide)
                {
                    continue;
                }

                int start = _cellStart[cell];
                int end = start + _cellCount[cell];
                for (int k = start; k < end; k++)
                {
                    results.Add(_items[k]);
                }
            }
        }
    }

    internal (int MinX, int MinY, int MaxX, int MaxY) CellBounds(FixVec2 center, Fix64 radius) =>
        (CellCoordinate(center.X - radius), CellCoordinate(center.Y - radius),
            CellCoordinate(center.X + radius), CellCoordinate(center.Y + radius));

    internal ReadOnlySpan<int> CellSoldiers(int cell) => _items.AsSpan(_cellStart[cell], _cellCount[cell]);

    internal ReadOnlySpan<int> EnemyCandidatesInCell(int cell, int side) =>
        (uint)side <= byte.MaxValue && _cellSide[cell] == side ? ReadOnlySpan<int>.Empty : CellSoldiers(cell);

    internal Fix64 CellAxisDistanceSquared(Fix64 coordinate, int cell)
    {
        // Positions at the extremes are clamped into the first or last cell.
        Fix64 near = Fix64.FromInt(cell * _cellSize);
        Fix64 far = near + Fix64.FromInt(_cellSize);
        Fix64 distance = cell > 0 && coordinate < near ? near - coordinate
            : cell < _cellsPerSide - 1 && coordinate > far ? coordinate - far
            : Fix64.Zero;
        return distance * distance;
    }

    private int CellIndexOf(FixVec2 position) => CellCoordinate(position.Y) * _cellsPerSide + CellCoordinate(position.X);

    private int CellCoordinate(Fix64 value)
    {
        int cell = value.FloorToInt() / _cellSize;
        if (value.Raw < 0)
        {
            cell = 0;
        }

        return System.Math.Clamp(cell, 0, _cellsPerSide - 1);
    }
}
