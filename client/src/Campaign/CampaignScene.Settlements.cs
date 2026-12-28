using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    // Distances are in map units. Panning cannot change a silhouette, and
    // an undiscovered settlement must not give itself away by shrinking its neighbour.
    private float[] _townSpacing = [];
    private List<int>?[] _nearbyTowns = [];

    private void MeasureTownSpacing(bool[] known)
    {
        if (_townSpacing.Length != known.Length)
        {
            _townSpacing = new float[known.Length];
            _nearbyTowns = new List<int>?[known.Length];
        }
        Array.Fill(_townSpacing, float.PositiveInfinity);
        foreach (var towns in _nearbyTowns) towns?.Clear();
        // Even at the first zoom that shows cloth, distant roofs cannot
        // cover a standard. Keep the local pairs for drawing and picking.
        float range = 96f * _fitScale;
        for (int a = 0; a < known.Length; a++)
        {
            if (!known[a] || World.IsSea(a)) continue;
            for (int b = 0; b < a; b++)
            {
                if (!known[b] || World.IsSea(b)) continue;
                float gap = _regionPixels[a].DistanceSquaredTo(_regionPixels[b]);
                _townSpacing[a] = Math.Min(_townSpacing[a], gap);
                _townSpacing[b] = Math.Min(_townSpacing[b], gap);
                if (gap > range * range) continue;
                (_nearbyTowns[a] ??= []).Add(b);
                (_nearbyTowns[b] ??= []).Add(a);
            }
        }
        for (int r = 0; r < known.Length; r++)
            _townSpacing[r] = Mathf.Sqrt(_townSpacing[r]) / _fitScale;
        if (_marks != null) _marks.TownSpacing = _townSpacing;
    }

    private float SettlementScale(int region, bool seat)
    {
        float unit = _fitScale * _zoom;
        float size = Atlas.TownScale(unit);
        if (!seat) size *= Mathf.Lerp(.75f, 1f, Mathf.SmoothStep(.7f, 1.9f, unit));
        if ((uint)region >= (uint)_townSpacing.Length) return size;
        float room = _townSpacing[region] * unit / (seat ? 35f : 41f);
        return Mathf.Min(size, Mathf.Max(seat ? .34f : .27f, room));
    }

    // Only the walls and roofs occupy this box. A label may use the space
    // beside a tall standard or above a short one.
    private Rect2 SettlementBounds(int region, Vector2 centre)
    {
        if ((uint)region >= (uint)_regionPixels.Length || World.IsSea(region) || !MapKnowsRegion(region))
            return default;
        bool seat = World.RegionData(region).Capital || _seats.Contains(region);
        if (!_atlasActive)
        {
            if (_flatTowns?.Placement(region) is { } town) return town.Walls;
            float radius = seat ? 11 : 8;
            return new Rect2(centre - Vector2.One * radius, Vector2.One * (radius * 2));
        }
        if (!seat && _fitScale * _zoom < .29f) return default;
        float scale = SettlementScale(region, seat);
        Vector2 up = seat ? new(16, 17) : new(13, 12);
        Vector2 size = seat ? new(32, 27) : new(26, 20);
        return new Rect2(centre - up * scale, size * scale);
    }

    private readonly record struct TownFlag(Vector2 Foot, int Pole, int Width, int Height, bool Left = false)
    {
        // Heraldry adds one pixel of outline at each side of the cloth.
        internal Rect2 Cloth(Vector2 offset) =>
            new(Foot + offset + new Vector2(Left ? -Width - 1 : 0, -Pole - 1), new Vector2(Width + 2, Height + 4));

        internal Rect2 Staff(Vector2 offset) =>
            new(Foot + offset + new Vector2(-1, -Pole - 3), new Vector2(3, Pole + 3));

        internal void DrawCloth(CanvasItem canvas, Texture2D cloth, Vector2 offset, bool capital, int owner, float cityX)
        {
            Vector2 top = Foot + Vector2.Up * Pole;
            if (Width <= 6 && (GameOptions.LowGraphics || UiFx.Still))
            {
                if (Left)
                    canvas.DrawTextureRect(cloth, new Rect2(top + offset + Vector2.Left * (Width + 1),
                        new Vector2(-Width - 2, Height + 2)), false);
                else canvas.DrawTexture(cloth, top + offset);
                return;
            }
            // DrawFlying starts at hoist.X on the left and hoist.X - 1 on the right.
            Heraldry.DrawFlying(canvas, cloth, top + new Vector2(Left ? 0 : 1, 1), Time.GetTicksMsec() / 1000f
                + owner * .7f + cityX * .01f, capital ? 1.1f : .8f, Left);
        }
    }

    private TownFlag SettlementFlag(int region, Vector2 centre, bool seat)
    {
        if (!_atlasActive)
        {
            Vector2 pole = _flatTowns?.Placement(region)?.Foot
                ?? (centre + new Vector2(3 + 2 * _zoom, -1 - 2 * _zoom)).Round();
            return new(pole, seat ? 22 : 16, seat ? 12 : 8, seat ? 14 : 10);
        }
        float size = SettlementScale(region, seat);
        Vector2 foot = (centre + new Vector2(seat ? 11 : 9, seat ? -2 : -1) * size).Round();
        if (seat && size >= 1.1f) return new(foot, 22, 12, 14);
        if (seat && size >= .73f) return new(foot, 17, 9, 11);
        if (size >= 1.03f) return new(foot, 16, 8, 10);
        TownFlag flag = seat || size >= .57f ? new(foot, 11, 6, 7) : new(foot, 7, 4, 4);
        if (_zoom >= 8f || _fitScale * _zoom >= .62f) return flag;

        // At regional scale only, use the western wall when the eastern
        // cloth would cover another roof or its centre's six-pixel target.
        var left = flag with { Foot = new Vector2(2 * centre.X - foot.X, foot.Y), Left = true };
        Vector2 offset = StandardOffset;
        Rect2 east = flag.Cloth(offset), west = left.Cloth(offset);
        bool onMap = MapFrame.HasPoint(centre);
        if (onMap && west.Position.X < MapFrame.Position.X) return flag;
        bool blocked = onMap && east.End.X > MapFrame.End.X;
        if ((uint)region < (uint)_nearbyTowns.Length && _nearbyTowns[region] is { } towns)
        {
            foreach (int other in towns)
            {
                Vector2 point = _projectedRegions[other];
                Rect2 roof = SettlementBounds(other, point);
                if (!roof.HasArea()) continue;
                if (Covers(west, point, roof)) return flag;
                blocked |= Covers(east, point, roof);
            }
        }
        return blocked ? left : flag;

        static bool Covers(Rect2 cloth, Vector2 point, Rect2 roof)
        {
            // Test the visible cloth, excluding the spare row on either
            // side of the wave. Hover and animation never switch the wall.
            Vector2 min = cloth.Position + Vector2.Down, max = cloth.End - Vector2.Down;
            return new Rect2(min, max - min).Intersects(roof)
                || point.DistanceSquaredTo(point.Clamp(min, max - Vector2.One)) <= 36f;
        }
    }

    private TownFlag? VisibleTownFlag(int region, Vector2 centre)
    {
        if (_art == null || _fitScale * _zoom < .3f || (uint)region >= (uint)_regionPixels.Length
            || World.IsSea(region) || !MapKnowsRegion(region) || !_factionColor.ContainsKey(World.Regions[region].Owner))
            return null;
        return SettlementFlag(region, centre, World.RegionData(region).Capital || _seats.Contains(region));
    }

    private bool OnTownFlag(int region, Vector2 centre, Vector2 point, float margin = 0)
    {
        if (VisibleTownFlag(region, centre) is not { } flag) return false;
        Vector2 offset = StandardOffset;
        return flag.Cloth(offset).Grow(margin).HasPoint(point)
            || flag.Staff(offset).Grow(Math.Min(1f, margin)).HasPoint(point);
    }

    private Rect2 SettlementBannerBounds(int region, Vector2 centre)
    {
        if (VisibleTownFlag(region, centre) is not { } flag) return default;
        Vector2 offset = StandardOffset;
        return flag.Staff(offset).Merge(flag.Cloth(offset));
    }
}
