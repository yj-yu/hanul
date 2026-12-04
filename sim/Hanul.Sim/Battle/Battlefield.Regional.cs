using System.Text;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;

namespace Hanul.Sim.Battle;

public sealed partial class Battlefield
{
    public const int HamletPlotSize = 3;

    private enum ChannelForm { Classic, Gorge, Meander, Floodplain }
    private enum ShoreForm { Classic, Bay, Headlands, Estuary }
    private enum ShoreEdge { Unspecified, North, South, West, East }

    // Road endpoints in percent of field size from the centre line. The army deployment axis remains west–east.
    private readonly record struct RoadApproach(int West, int East);
    private readonly record struct RegionalSite(RoadApproach? Road, ShoreEdge Shore, ChannelForm Channel, ShoreForm Coast);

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
        int upland = 0;
        int lowland = 0;
        int seaLinks = 0;
        bool riverMouth = false;
        // Sorting makes equal geographic choices independent of the order of links in the authored file.
        foreach (RegionLink link in region.Neighbours.OrderBy(link => link.Region))
        {
            Region neighbour = content.GetRegion(link.Region);
            var offset = new MapPoint(neighbour.Position.X - region.Position.X, neighbour.Position.Y - region.Position.Y);
            if (!neighbour.IsSea)
            {
                upland += neighbour.Terrain is Terrain.Mountain or Terrain.Hills ? 1 : 0;
                lowland += neighbour.Terrain is Terrain.Coast or Terrain.Plain or Terrain.River ? 1 : 0;
                riverMouth |= neighbour.Terrain == Terrain.River;
            }

            if (neighbour.IsSea)
            {
                seaLinks++;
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

        ChannelForm channel = region.Terrain switch
        {
            Terrain.Mountain => ChannelForm.Gorge,
            Terrain.River when upland > lowland => ChannelForm.Gorge,
            Terrain.River when lowland > upland => ChannelForm.Floodplain,
            Terrain.River => ChannelForm.Meander,
            _ => ChannelForm.Classic,
        };
        ShoreEdge shore = region.Terrain == Terrain.Coast && sea.HasValue ? EdgeOf(sea.Value) : ShoreEdge.Unspecified;
        ShoreForm coast = region.Terrain switch
        {
            Terrain.Coast when riverMouth => ShoreForm.Estuary,
            Terrain.Coast when seaLinks > 1 => ShoreForm.Headlands,
            Terrain.Coast => ShoreForm.Bay,
            _ => ShoreForm.Classic,
        };
        return new RegionalSite(road, shore, channel, coast);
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

        private (int[] Bend, int[] Width, int Span) ChannelProfile(ChannelForm form)
        {
            (int reach, int swing, int broad, int narrow) = form switch
            {
                ChannelForm.Gorge => (36, 5, 5, 3),
                ChannelForm.Floodplain => (54, 10, 15, 9),
                _ => (45, 11, 10, 6),
            };
            int span = _rng.NextInt(reach - 7, reach + 8);
            int points = (_size - 1) / span + 2;
            var bend = new int[points];
            var widths = new int[points];
            int flank = _rng.NextBool() ? -1 : 1;
            for (int i = 0; i < points; i++)
            {
                bend[i] = flank * _rng.NextInt(2, swing + 1);
                flank = -flank;
                widths[i] = _rng.NextInt(narrow, broad + 1);
            }

            return (bend, widths, span);
        }

        private static int SampleProfile(int[] points, int span, int row)
        {
            int index = row / span;
            int progress = row % span;
            // Integer smoothstep joins successive bends without a corner or a broken bank.
            int eased = progress * progress * (3 * span - 2 * progress);
            return points[index] + (points[index + 1] - points[index]) * eased / (span * span * span);
        }

        private void RegionalCoast(ShoreEdge edge, ShoreForm form)
        {
            int span = _rng.NextInt(_size * 20 / 100, _size * 31 / 100);
            int length = (_size - 1) / span + 2;
            var depth = new int[length];
            var shelf = new int[length];
            bool inlet = _rng.NextBool();
            for (int i = 0; i < length; i++)
            {
                depth[i] = form switch
                {
                    ShoreForm.Headlands => inlet ? _rng.NextInt(16, 23) : _rng.NextInt(6, 10),
                    ShoreForm.Estuary => inlet ? _rng.NextInt(13, 19) : _rng.NextInt(9, 14),
                    _ => inlet ? _rng.NextInt(15, 22) : _rng.NextInt(8, 13),
                };
                shelf[i] = form == ShoreForm.Estuary ? _rng.NextInt(5, 9) : _rng.NextInt(2, 4);
                inlet = !inlet;
            }

            for (int along = 0; along < _size; along++)
            {
                int water = SampleProfile(depth, span, along);
                int shallows = SampleProfile(shelf, span, along);
                PaintShoreColumn(edge, along, water, shallows);

                // A rocky shoulder grows inland only where the exposed headland reaches its crest.
                if (form != ShoreForm.Headlands || water > 11)
                {
                    continue;
                }

                for (int rise = 4; rise < 8; rise++)
                {
                    (int x, int y) = ShoreCell(edge, along, water + shallows + rise);
                    if (Get(x, y) == Ground.Open)
                    {
                        Set(x, y, Ground.Hill);
                    }
                }
            }
        }

        private void PaintShoreColumn(ShoreEdge edge, int along, int depth, int shallows)
        {
            for (int inland = 0; inland < depth + shallows; inland++)
            {
                (int x, int y) = ShoreCell(edge, along, inland);
                Set(x, y, inland < depth ? Ground.Water : Ground.Ford);
            }
        }

        private (int X, int Y) ShoreCell(ShoreEdge edge, int along, int inland) => edge switch
        {
            ShoreEdge.West => (inland, along),
            ShoreEdge.East => (_size - 1 - inland, along),
            ShoreEdge.South => (along, _size - 1 - inland),
            _ => (along, inland),
        };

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
