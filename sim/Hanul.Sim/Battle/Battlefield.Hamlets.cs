namespace Hanul.Sim.Battle;

public sealed partial class Battlefield
{
    private sealed partial class Painter
    {
        private const int HamletHalfWidth = 9;
        private const int HamletHalfDepth = 5;

        public void RoadsideHamlets()
        {
            int side = _rng.NextBool() ? 1 : -1;
            int offset = _rng.NextBool() ? 4 : -4;
            PlaceHamlet(side, offset);
            if (_rng.NextInt(3) != 0)
            {
                PlaceHamlet(-side, -offset);
            }
        }

        private void PlaceHamlet(int side, int offset)
        {
            int middle = _size / 2;
            for (int shift = 0; shift <= 48; shift += 6)
            {
                int x = middle + offset + (offset > 0 ? shift : -shift);
                int road = RoadRow(x);
                if (road < 0)
                {
                    continue;
                }

                for (int distance = 11; distance <= 38; distance += 3)
                {
                    int y = road + side * distance;
                    if (!HamletFits(x, y) || !SpurFits(x, road, y))
                    {
                        continue;
                    }

                    int lean = _rng.NextBool() ? -1 : 1;
                    Plot(x - 6 + lean, y - 3);
                    Plot(x + 6 + lean, y - 4);
                    Plot(x - 6 - lean, y + 4);
                    Plot(x + 6 - lean, y + 3);
                    Plot(x, y + side * 4);

                    for (int sy = road + side; sy != y - side; sy += side)
                    {
                        Set(x, sy, Ground.Road);
                    }

                    for (int row = y - 1; row <= y + 1; row++)
                    {
                        for (int column = x - 5; column <= x + 5; column++)
                        {
                            Set(column, row, Ground.Courtyard);
                        }
                    }

                    return;
                }
            }
        }

        private int RoadRow(int x)
        {
            int middle = _size / 2;
            for (int offset = 0; offset <= _size * 31 / 100; offset++)
            {
                if (Get(x, middle - offset) == Ground.Road)
                {
                    return middle - offset;
                }

                if (Get(x, middle + offset) == Ground.Road)
                {
                    return middle + offset;
                }
            }

            return -1;
        }

        private bool HamletFits(int x, int y)
        {
            if (!Clear(x, y, HamletHalfWidth))
            {
                return false;
            }

            for (int row = y - HamletHalfDepth; row <= y + HamletHalfDepth; row++)
            {
                for (int column = x - HamletHalfWidth; column <= x + HamletHalfWidth; column++)
                {
                    if (Get(column, row) != Ground.Open)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private bool SpurFits(int x, int road, int y)
        {
            for (int row = Math.Min(road, y); row <= Math.Max(road, y); row++)
            {
                if (Get(x, row) is not (Ground.Open or Ground.Road))
                {
                    return false;
                }
            }

            return true;
        }

        private void Plot(int centreX, int centreY)
        {
            int startX = centreX - HamletPlotSize / 2;
            int startY = centreY - HamletPlotSize / 2;
            for (int y = startY; y < startY + HamletPlotSize; y++)
            {
                for (int x = startX; x < startX + HamletPlotSize; x++)
                {
                    Set(x, y, Ground.Hamlet);
                }
            }
        }
    }
}
