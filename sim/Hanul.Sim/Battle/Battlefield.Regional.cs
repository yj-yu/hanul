using System.Text;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;

namespace Hanul.Sim.Battle;

public sealed partial class Battlefield
{
    public const int HamletPlotSize = 3;

    private enum ShoreEdge { Unspecified, North, South, West, East }

    // Road endpoints in percent of field size from the centre line. The army deployment axis remains west–east.
    private readonly record struct RoadApproach(int West, int East);
    private readonly record struct RegionalSite(RoadApproach? Road, ShoreEdge Shore);

    /// <summary>Draws the same land each time armies meet in this region of the campaign.</summary>
    internal static Battlefield GenerateRegional(ulong worldSeed, Region region, ContentDatabase content)
    {
        ulong seed = XxHash64.Hash(Encoding.ASCII.GetBytes(region.Id.Value), worldSeed);
        return Generate(seed, region.Terrain, 200, SiteOf(region, content));
    }

    private static RegionalSite SiteOf(Region region, ContentDatabase content)
    {
        MapPoint? west = null;
        MapPoint? east = null;
        MapPoint? northSouth = null;
        MapPoint? sea = null;
        // Sorting makes equal geographic choices independent of the order of links in the authored file.
        foreach (RegionLink link in region.Neighbours.OrderBy(link => link.Region))
        {
            Region neighbour = content.GetRegion(link.Region);
            var offset = new MapPoint(neighbour.Position.X - region.Position.X, neighbour.Position.Y - region.Position.Y);
            if (neighbour.IsSea)
            {
                if (sea is null || LengthSquared(offset) < LengthSquared(sea.Value))
                {
                    sea = offset;
                }
            }
            else if (link.Road)
            {
                if (offset.X < 0 && (west is null || MoreHorizontal(offset, west.Value)))
                {
                    west = offset;
                }
                else if (offset.X > 0 && (east is null || MoreHorizontal(offset, east.Value)))
                {
                    east = offset;
                }
                else if (offset.X == 0 && (northSouth is null || LengthSquared(offset) < LengthSquared(northSouth.Value)))
                {
                    northSouth = offset;
                }
            }
        }

        RoadApproach? road = null;
        if (west.HasValue || east.HasValue || northSouth.HasValue)
        {
            // A lone approach continues through the middle. A north/south-only road crosses the field diagonally.
            int westY = west is { } w ? Row(w) : east is { } target ? -Row(target) : Row(northSouth!.Value);
            int eastY = east is { } e ? Row(e) : -westY;
            road = new RoadApproach(westY, eastY);
        }

        return new RegionalSite(road, region.Terrain == Terrain.Coast && sea.HasValue ? EdgeOf(sea.Value) : ShoreEdge.Unspecified);
    }

    private static long LengthSquared(MapPoint point) => (long)point.X * point.X + (long)point.Y * point.Y;

    private static bool MoreHorizontal(MapPoint candidate, MapPoint current) =>
        Math.Abs((long)candidate.Y) * Math.Abs((long)current.X) < Math.Abs((long)current.Y) * Math.Abs((long)candidate.X);

    private static int Row(MapPoint offset) => (int)(30L * offset.Y / Math.Max(1L, Math.Abs((long)offset.X) + Math.Abs((long)offset.Y)));

    private static ShoreEdge EdgeOf(MapPoint sea) => Math.Abs((long)sea.X) > Math.Abs((long)sea.Y)
        ? (sea.X < 0 ? ShoreEdge.West : ShoreEdge.East)
        : (sea.Y < 0 ? ShoreEdge.North : ShoreEdge.South);

    private sealed partial class Painter
    {
        public void Ridges(bool mountain)
        {
            // Linked rises frame the fighting ground. Their broken crests leave an open central saddle and flanks.
            int slant = _rng.NextBool() ? -1 : 1;
            int height = mountain ? 12 : 8;
            for (int side = -1; side <= 1; side += 2)
            {
                int centreY = _size * (50 + side * (mountain ? 22 : 28)) / 100;
                for (int ridge = -1; ridge <= 1; ridge++)
                {
                    int cx = _size * (50 + ridge * 13) / 100;
                    int cy = centreY + ridge * slant * height + _rng.NextInt(-5, 6);
                    Ellipse(cx, cy, _size * 12 / 100, _size * height / 100, Ground.Hill, OverOpen);
                }
            }
        }

        public void FieldMargins()
        {
            // Open pastures between two irregular groves, offset so neither side starts in cover.
            int northX = _rng.NextInt(99, 105);
            int southX = _rng.NextInt(94, 97);
            int northY = _rng.NextInt(48, 68);
            int southY = _rng.NextInt(132, 151);
            Ellipse(northX, northY, 12, 7, Ground.Forest, OverOpen);
            Ellipse(northX - 9, northY + 4, 7, 6, Ground.Forest, OverOpen);
            Ellipse(southX, southY, 10, 8, Ground.Forest, OverOpen);
            Ellipse(southX + 10, southY - 3, 9, 5, Ground.Forest, OverOpen);
        }

        public void RegionalRoad(RoadApproach approach, int crossingRow, ShoreEdge shore)
        {
            // On lateral shorelines the road reaches the dry headland, with no road painted through the sea.
            int start = shore == ShoreEdge.West ? _size * 13 / 100 : 0;
            int end = shore == ShoreEdge.East ? _size * 87 / 100 : _size - 1;
            int middle = _size / 2;
            int west = middle + approach.West * _size / 100;
            int east = middle + approach.East * _size / 100;
            int previousRow = west;
            for (int x = start; x <= end; x++)
            {
                int row;
                if (crossingRow < 0)
                {
                    row = west + (east - west) * (x - start) / (end - start);
                }
                else if (x < _riverMin)
                {
                    row = west + (crossingRow - west) * (x - start) / (_riverMin - start);
                }
                else
                {
                    row = x <= _riverMax ? crossingRow : crossingRow + (east - crossingRow) * (x - _riverMax) / (end - _riverMax);
                }

                // Include the previous row at a bend so the road is connected even on diagonal approaches.
                for (int y = Math.Min(previousRow, row); y <= Math.Max(previousRow, row) + 2; y++)
                {
                    Ground ground = Get(x, y);
                    if (ground is not (Ground.Water or Ground.Ford))
                    {
                        Set(x, y, Ground.Road);
                    }
                }

                previousRow = row;
            }
        }
    }
}
