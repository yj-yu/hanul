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
    private readonly (int First, int Last)[]? _enemyColumns;
    private int[] _items;
    private int[] _cellOf;
    private int[] _occupiedCells;
    private int _occupiedCount;

    public SpatialGrid(int fieldSize, int cellSize, int capacity) : this(fieldSize, cellSize, capacity, trimEnemyQueries: false)
    {
    }

    internal SpatialGrid(int fieldSize, int cellSize, int capacity, bool trimEnemyQueries)
    {
        if (fieldSize <= 0 || cellSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cellSize), "Field and cell sizes must be positive.");
        }

        _cellSize = cellSize;
        _cellsPerSide = (fieldSize + cellSize - 1) / cellSize;
        _cellStart = new int[_cellsPerSide * _cellsPerSide];
        _cellCount = new int[_cellsPerSide * _cellsPerSide];
        _cellSide = new ushort[_cellCount.Length];
        if (trimEnemyQueries)
            _enemyColumns = new (int, int)[2 * _cellsPerSide];
        _items = new int[System.Math.Max(1, capacity)];
        _cellOf = new int[_items.Length];
        _occupiedCells = new int[System.Math.Min(_items.Length, _cellCount.Length)];
    }

    public int CellsPerSide => _cellsPerSide;

    public int CellSize => _cellSize;

    public void Rebuild(ReadOnlySpan<Soldier> soldiers)
    {
        if (_items.Length < soldiers.Length)
        {
            _items = new int[soldiers.Length];
            _cellOf = new int[soldiers.Length];
            Array.Resize(ref _occupiedCells, System.Math.Min(soldiers.Length, _cellCount.Length));
        }

        for (int i = 0; i < _occupiedCount; i++)
            _cellCount[_occupiedCells[i]] = 0;
        _occupiedCount = 0;

        if (_enemyColumns is { } columns)
            Array.Fill(columns, (_cellsPerSide, -1));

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
                _occupiedCells[_occupiedCount++] = cell;
                _cellSide[cell] = side;
                IncludeEnemyCell(cell, side);
            }
            else if (_cellSide[cell] != side && _cellSide[cell] != MixedSides)
            {
                _cellSide[cell] = MixedSides;
                IncludeEnemyCell(cell, side);
            }
            _cellCount[cell]++;
        }

        // Queries determine cell order separately, so only populated buckets need storage.
        int start = 0;
        for (int i = 0; i < _occupiedCount; i++)
        {
            int cell = _occupiedCells[i];
            _cellStart[cell] = start;
            start += _cellCount[cell];
            _cellCount[cell] = 0;
        }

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

    // The bounds cover every cell that can contain an opponent. They also apply when the
    // query is widened to look up soldiers that moved after the tick-start grid was built.
    internal void LimitEnemyColumns(int row, int side, ref int first, ref int last)
    {
        if (_enemyColumns is not { } columns || (uint)side > 1)
            return;

        var (min, max) = columns[side * _cellsPerSide + row];
        first = Math.Max(first, min);
        last = Math.Min(last, max);
    }

    private void IncludeEnemyCell(int cell, int occupantSide)
    {
        if (_enemyColumns is not { } columns)
            return;

        int row = cell / _cellsPerSide;
        int x = cell - row * _cellsPerSide;
        if (occupantSide != 0)
            Extend(ref columns[row], x);
        if (occupantSide != 1)
            Extend(ref columns[_cellsPerSide + row], x);

        static void Extend(ref (int First, int Last) range, int column)
        {
            range.First = Math.Min(range.First, column);
            range.Last = Math.Max(range.Last, column);
        }
    }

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
