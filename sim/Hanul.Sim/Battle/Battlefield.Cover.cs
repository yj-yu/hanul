namespace Hanul.Sim.Battle;

public sealed partial class Battlefield
{
    private sealed partial class Painter
    {
        public void StoneBoundaries(bool upland)
        {
            int middle = _size / 2;
            for (int side = -1; side <= 1; side += 2)
            {
                int placed = 0;
                for (int attempt = 0; attempt < 16 && placed < 2; attempt++)
                {
                    int width = _rng.NextInt(5, 10);
                    int x = middle + _rng.NextInt(-26, 27);
                    int road = RoadRow(x);
                    int y = road + side * _rng.NextInt(6, 18);
                    if (road < 0 || !Clear(x, y, width / 2 + 1) || !BankFits(x, y, width, upland))
                    {
                        continue;
                    }

                    int first = x - width / 2;
                    int gap = placed == 0 ? width / 2 : -1;
                    for (int i = 0; i < width; i++)
                    {
                        if (i != gap)
                        {
                            Set(first + i, y, Ground.StoneBank);
                        }
                    }

                    placed++;
                }
            }
        }

        private bool BankFits(int x, int y, int width, bool upland)
        {
            int first = x - width / 2;
            bool nearSlope = false;
            for (int column = first; column < first + width; column++)
            {
                if (Get(column, y) != Ground.Open || Get(column, y - 1) == Ground.StoneBank || Get(column, y + 1) == Ground.StoneBank)
                {
                    return false;
                }

                nearSlope |= Get(column, y - 2) == Ground.Hill || Get(column, y + 2) == Ground.Hill;
            }

            return !upland || nearSlope;
        }

        public void ReedBeds(bool coast)
        {
            int mid = _size / 2;
            bool lateralCoast = coast && (Get(0, mid) == Ground.Water || Get(_size - 1, mid) == Ground.Water);
            int edge = !coast ? mid : Get(0, mid) == Ground.Water || Get(mid, 0) == Ground.Water ? 0 : _size - 1;

            for (int patch = 0; patch < 5; patch++)
            {
                int centre = _rng.NextInt(_size * 16 / 100, _size * 84 / 100);
                int span = _rng.NextInt(4, 10);
                int direction = coast ? (edge == 0 ? 1 : -1) : (patch % 2 == 0 ? -1 : 1);
                for (int along = centre - span; along <= centre + span; along++)
                {
                    int width = Math.Abs(along - centre) < span / 2 ? 3 : 1;
                    int start = coast ? edge : RiverCentre(along);
                    if (start >= 0)
                    {
                        PaintReeds(along, start, direction, width, alongIsY: !coast || lateralCoast, coast);
                    }
                }
            }
        }

        private int RiverCentre(int row)
        {
            int mid = _size / 2;
            for (int distance = 0; distance <= _size / 10; distance++)
            {
                if (Get(mid - distance, row) == Ground.Water)
                {
                    return mid - distance;
                }

                if (Get(mid + distance, row) == Ground.Water)
                {
                    return mid + distance;
                }
            }

            return -1;
        }

        private void PaintReeds(int along, int edge, int direction, int width, bool alongIsY, bool coast)
        {
            // Leave the fords and their approaches open. Seek a strip only on real deep-water banks.
            int across = edge;
            int search = _size * 14 / 100;
            bool water = false;
            for (int i = 0; i <= search; i++, across += direction)
            {
                (int x, int y) = alongIsY ? (across, along) : (along, across);
                Ground here = Get(x, y);
                if (here == Ground.Ford && !coast)
                {
                    return;
                }

                if (here is Ground.Water or Ground.Ford)
                {
                    water |= here == Ground.Water;
                    continue;
                }

                if (water)
                {
                    Grow(x, y);
                }

                return;
            }

            void Grow(int x, int y)
            {
                for (int step = 0; step < width; step++)
                {
                    int tx = x + (alongIsY ? step * direction : 0);
                    int ty = y + (alongIsY ? 0 : step * direction);
                    if (Get(tx, ty) != Ground.Open || !Clear(tx, ty, 1)
                        || Get(tx - 1, ty) == Ground.Road || Get(tx + 1, ty) == Ground.Road
                        || Get(tx, ty - 1) == Ground.Road || Get(tx, ty + 1) == Ground.Road)
                    {
                        break;
                    }

                    Set(tx, ty, Ground.Marsh);
                }
            }
        }
    }
}
