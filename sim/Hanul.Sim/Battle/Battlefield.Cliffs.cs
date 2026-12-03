namespace Hanul.Sim.Battle;

public sealed partial class Battlefield
{
    private sealed partial class Painter
    {
        public void RockFaces(bool mountain)
        {
            // Match the path grid so a cliff's visual footprint and routing footprint agree at its ends.
            int placed = 0;
            int target = mountain ? 5 : 2;
            for (int attempt = 0; attempt < 110 && placed < target; attempt++)
            {
                int x = _rng.NextInt(_size / 6, _size * 5 / 6) & ~1;
                int y = _rng.NextInt(_size / 8, _size * 7 / 8) & ~1;
                int width = mountain ? _rng.NextInt(2, 5) * FieldPaths.CellTiles : 4;
                int depth = mountain ? _rng.NextInt(1, 3) * FieldPaths.CellTiles : 2;
                if (!RockFits(x, y, width, depth))
                {
                    continue;
                }

                PaintRock(x, y, width, depth);
                int shoulderX = _rng.NextBool() ? x : x + width - 2;
                if (RockFits(shoulderX, y - 2, 2, 2, reserveGap: false))
                {
                    PaintRock(shoulderX, y - 2, 2, 2);
                }

                placed++;
            }
        }

        private bool RockFits(int x, int y, int width, int depth, bool reserveGap = true)
        {
            if (!Clear(x + width / 2, y + depth / 2, Math.Max(width, depth) / 2 + 3))
            {
                return false;
            }

            for (int row = y; row < y + depth; row++)
            {
                for (int column = x; column < x + width; column++)
                {
                    if (Get(column, row) != Ground.Hill)
                    {
                        return false;
                    }
                }
            }

            if (reserveGap)
            {
                const int gap = 5;
                for (int row = y - gap; row < y + depth + gap; row++)
                {
                    for (int column = x - gap; column < x + width + gap; column++)
                    {
                        if (Get(column, row) is Ground.Cliff or Ground.Road or Ground.Ford)
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        private void PaintRock(int x, int y, int width, int depth)
        {
            for (int row = y; row < y + depth; row++)
            {
                for (int column = x; column < x + width; column++)
                {
                    Set(column, row, Ground.Cliff);
                }
            }
        }
    }
}
