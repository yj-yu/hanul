using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly record struct WatchPost(Vector2 Door, Vector2 Outer, Vector2? Fire, float Station = 0);
    private readonly WatchPost?[] _posts = new WatchPost?[2];
    // The first pair also supplies the starting feet when a levy is called.
    private readonly Vector2?[] _watchFeet = new Vector2?[4];
    private int _frontWatch;
    private (Vector2[]? Road, int Region, bool OnWay) _postKey;
    private (Army Army, int General, int Day, ImageTexture Cloth)? _watchColours;

    // A paired signal belongs to the ground. A levy, battle or disbandment
    // can change its occupants without moving the stands or rerolling scenery.
    private void DrawGateWatch(TownSpatialView? view, Color tint, List<(float Y, Action Draw)>? order)
    {
        int town = WatchedTown();
        var duty = town >= 0 && _run != null ? _run.DutyAt(town) : default;
        if (town < 0 || _run == null || _sprites == null || WatchAtRegionalGate(town, duty))
        {
            Array.Clear(_watchFeet);
            // The hidden baskets must not intercept a click on the road.
            Array.Clear(_posts);
            _postKey = (null, -1, false);
            view?.SetWatchFire(0, null, false, false);
            view?.SetWatchFire(1, null, false, false);
            return;
        }

        var key = (OnWay ? _wayRoad : _roads.FirstOrDefault(), town, OnWay);
        if (_postKey != key)
        {
            _postKey = key;
            Array.Clear(_watchFeet);
            _watchClash = null;
            for (int i = 0; i < 2; i++) _posts[i] = PlaceWatchPost(town, i * 2 - 1);
            // Keep a lone survivor in view in front of the commander's silk.
            // Choose once for this road so an orbit cannot change the post.
            _frontWatch = _posts[0] is { } first && (_posts[1] is not { } second
                || FieldScreenDirection(first.Door - second.Door).Y > 0) ? 0 : 1;
        }
        Army? standard = duty.Company;
        bool local = _run.ViewFaction >= 0 && _run.World.Regions[town].Owner == _run.ViewFaction;
        if (local && OnWay && !OnContact && !UiFx.Still &&
            _run.LastGateClash(town) is { } clash && DrawGateLevy(clash, duty, view, ColumnLight(tint), order))
            return;
        bool deployed = local && OnWay && !OnContact && duty.Militia?.State == ArmyState.InBattle;
        bool greeting = local && !duty.Contested && !OnContact && duty.Posted(1) && RoyalArrival(town);
        Array.Clear(_watchFeet);
        for (int i = 0; i < 2; i++)
        {
            int side = WatchSide(duty, i);
            var fire = local ? _posts[i]?.Fire : null;
            bool posted = duty.Posted(side);
            var unit = duty.UnitAt(side);
            if (view != null) view.SetWatchFire(i, fire, posted && !deployed, unit != null);
            else if (fire is { } pit && InView(pit, 42))
                OrderWatchFire(order!, pit, posted && !deployed, unit != null);
            if (!posted || _posts[i] is not { } post) continue;

            // Walk out when the column reaches the bend. Lead it back to the
            // door. Use distance, not frame time, so a paused reload, reversal
            // or change of zoom finds each watchman in the same place.
            float range = _hero.DistanceTo(post.Door);
            int salute = greeting ? SalutePose(range) : 0;
            float step = local && !duty.Contested && !OnContact && !UiFx.Still
                ? Mathf.SmoothStep(21f, 76f, range) * (1 - Mathf.SmoothStep(88f, 163f, range)) : 0f;
            Vector2 feet = post.Door.Lerp(post.Outer, step);
            bool walking = step > .001f && step < .999f && _moving;
            Vector2 heading = walking && salute == 0
                ? (post.Outer - post.Door) * (range > 88 ? 1 : -1) : _hero - feet;
            if (heading.LengthSquared() < 4 || range > 175) heading = new Vector2(-side, .6f);
            float walked = step * post.Door.DistanceTo(post.Outer);
            Color light = ColumnLight(tint);
            if (!DrawWatchman(view, order, light, unit, side + 1, feet, heading, walked, walking,
                salute == 0 && (unit == null || _run.World.IsNight), salute, standard != null)) continue;
            _watchFeet[i] = feet;
            if (standard != null)
            {
                WatchStandard(standard, feet, side, view, light, order);
                standard = null;
            }
        }
    }

    // On a clear march both directions use the real gate for the first
    // and last stretch. The road's fallback watch would be a second pair
    // of the same villagers, standing among the files already on the way.
    private bool WatchAtRegionalGate(int town, GateDuty duty)
    {
        if (!OnWay || _march is not { } leg || OnContact || duty.Contested || duty.IsLevy
            || _run is not { } run || run.LastGateClash(town) != null) return false;
        bool arriving = town == leg.To;
        int other = arriving ? leg.From : leg.To;
        float distance = arriving ? 1f - leg.Progress : leg.Progress;
        // A blocked lane keeps the whole approach on the road. The gate
        // then needs its road posts even as the commander reaches town.
        return distance > GateFraction(run.World, leg) && _gateTried != (run, town, other)
            && ClearGateMarch(leg, town, other);
    }

    private int WatchSide(GateDuty duty, int slot) =>
        OnWay && !duty.Posted(-1) ? (slot == _frontWatch ? 1 : -1) : slot * 2 - 1;

    private bool DrawWatchman(TownSpatialView? view, List<(float Y, Action Draw)>? order, Color light,
        ContentId? unit, int look, Vector2 feet, Vector2 heading, float walked, bool walking, bool lamp,
        int salute = 0, bool bearingFlag = false)
    {
        var direction = FieldScreenDirection(heading);
        var facing = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, look >= 2, false);
        if (unit is { } type)
        {
            var sprites = _sprites!;
            var directional = sprites.ForDirectionalUnit(type, facing.Rear);
            var sheet = directional ?? sprites.ForUnit(type);
            if (sheet == null) return false;
            int pose = walking ? UnitSprites.WalkFrame(walked, directional != null) : 0;
            DrawFileSoldier(view, order, sheet, sprites.FrameRect(pose, sheet, look), feet, light, facing.Left, lamp);
        }
        else
        {
            var culture = _run!.World.RegionData(_postKey.Region).Culture;
            var art = RoadFolkFrame(culture, "trainee", facing.Rear, walked, look, moving: walking);
            if (art.Sheet == null) return false;
            DrawFileSoldier(view, order, art.Sheet, art.Frame, feet, light, facing.Left, lamp);
        }
        // Leave the garrison's colours in the outside hand.
        if (salute != 0) DrawSalute(view, order, feet, bearingFlag ? look >= 2 : facing.Left, salute);
        return true;
    }

    private int WatchedTown()
    {
        if (Peek || _run == null || _sea) return -1;
        if (!OnWay) return _hasTown ? _region : -1;
        if (_waySea || _wayRoad.Length < 2 || _run.ViewFaction < 0) return -1;
        bool left = _hero.X < WayWidth / 2f;
        // At a fork we still need the opponent's flag and pursuit input.
        // Keep the sentries on the actual shoulders of the road behind it.
        int town = left == _reverseFord ? _wayTo : _wayFrom;
        if ((uint)town >= (uint)_run.World.RegionCount || !_run.World.HasTown(town)
            || _run.World.Regions[town].Owner != _run.ViewFaction
            || _run.Explorer?.Regions[town] == RegionKnowledge.Unknown) return -1;
        return town;
    }

    private WatchPost? PlaceWatchPost(int town, int side)
    {
        if (!OnWay)
        {
            Vector2 door = _gate + new Vector2(side * 16, 20);
            if (!Walkable(door) || IsWater(door) || _rackFeet?.DistanceSquaredTo(door) < 18 * 18) return null;
            for (int y = 54; y <= 78; y += 12)
            {
                Vector2 pit = _gate + new Vector2(side * 32, y);
                if (Free(pit)) return Post(door, pit - Vector2.Right * (side * 16f), pit);
            }
            return new(door, door, null);
        }

        bool left = (town == _wayFrom) != _reverseFord;
        for (int attempt = 0; attempt < 7; attempt++)
        {
            float fromEnd = .082f + (attempt % 2 == 0 ? 1 : -1) * ((attempt + 1) / 2) * .017f;
            float t = left ? fromEnd : 1f - fromEnd;
            var forward = RoadPoint(t - .008f).DirectionTo(RoadPoint(t + .008f));
            var across = -forward.Orthogonal() * side;
            var centre = RoadPoint(t);
            var pit = centre + across * 41;
            var door = centre + across * 22;
            if (Free(pit) && Free(door))
                return Post(door, door + forward * (left ? 30 : -30), pit) with { Station = t };
        }
        return null;

        WatchPost Post(Vector2 a, Vector2 b, Vector2 pit)
        {
            for (int j = 1; j <= 10; j++)
            {
                var foot = a.Lerp(b, j / 10f);
                if (!Free(foot) || foot.DistanceSquaredTo(pit) < 13 * 13) return new(a, a, pit);
            }
            return new(a, b, pit);
        }

        bool Free(Vector2 at)
        {
            if (!Walkable(at) || IsWater(at) || NearRoad(at, 10f)) return false;
            foreach (var prop in _decor)
                if (prop.Feet.DistanceSquaredTo(at) < 13 * 13) return false;
            if (OnWay)
            {
                foreach (var node in _nodes)
                    if (node.Feet.DistanceSquaredTo(at) < 20 * 20) return false;
            }
            else
            {
                if (_rackFeet?.DistanceSquaredTo(at) < 24 * 24) return false;
                foreach (var light in _townLights)
                    if (light.Feet.DistanceSquaredTo(at) < 15 * 15) return false;
                foreach (var site in _sites)
                    if (site.Feet.DistanceSquaredTo(at) < 30 * 30) return false;
            }
            return true;
        }
    }

    private void WatchStandard(Army army, Vector2 feet, int side, TownSpatialView? view, Color tint,
        List<(float Y, Action Draw)>? order)
    {
        if (_watchColours is not { } cached || cached.Army != army || cached.General != army.General
            || cached.Day != _run!.World.Day)
        {
            var realm = new Color(_run!.Content.GetCulture(army.Culture).Palette.Accent1);
            var cloth = Heraldry.Shared.ArmyBanner(_run.World, army, realm, 13, 15);
            _watchColours = (army, army.General, _run.World.Day, cloth);
        }
        var banner = _watchColours.Value.Cloth;
        if (view == null) OrderColumnBanner(order!, banner, feet, side);
        else
        {
            _columnPole ??= ColumnPole();
            float scale = OnWay && army.Militia ? .67f : 1f;
            view.AddSprite(_columnPole, new Rect2(0, 0, 3, 29), feet,
                new Vector2(side * 7, -20) * scale, tint, pixelSize: scale);
            view.AddSprite(banner, new Rect2(0, 0, 13, 15), feet, FlagOffset(side) * scale,
                tint, side < 0, pixelSize: scale);
        }
    }

    private bool PointsAtWatch(Vector2 point)
    {
        if (!TownWalkAllowed || OnGateMarch || _postcardFrame || _postKey.Region != _region || _postKey.OnWay
            || point.Y < FieldHeaderHeight || _captionClockBounds.HasPoint(point)
            || FieldActionOverlaps(new Rect2(point, Vector2.One)) || _guide != null || _spatialDirty && SpatialActive)
            return false;
        foreach (var at in _watchFeet)
        {
            if (at is not { } feet) continue;
            bool hit = SpatialActive
                ? _spatial!.TrySpritePixel(point, feet, new Vector2(15, 21), Vector2.Up * 10, out _, out _)
                : new Rect2(feet - _camera - new Vector2(8, 21), new Vector2(16, 22)).HasPoint(point);
            if (hit) return HasGateVenue("barracks");
        }
        // A wiped-out watch has no sentry to click. Keep the same route
        // through the gate available on the unlit baskets.
        if (_run is { ViewFaction: >= 0 } run && run.World.Regions[_region].Owner == run.ViewFaction)
        {
            foreach (var post in _posts)
            {
                if (post?.Fire is not { } pit) continue;
                var nearest = Geometry2D.GetClosestPointToSegment(point, RackPoint(pit, 15), RackPoint(pit, 1));
                if (point.DistanceSquaredTo(nearest) <= 10 * 10) return HasGateVenue("barracks");
            }
        }
        return false;
    }

    private void OrderWatchFire(List<(float Y, Action Draw)> order, Vector2 feet, bool lit, bool armed)
    {
        order.Add((FieldDepth(feet), () =>
        {
            var at = (feet - _camera).Round();
            var top = at + Vector2.Up * 14;
            var iron = new Color("#273033");
            DrawEllipse(at, new(9, 3), Shadow);
            if (lit) DrawFieldGlow(top, 22f, new Color(1, .54f, .12f, .54f));
            for (int sign = -1; sign <= 1; sign += 2)
                DrawLine(at + Vector2.Right * (sign * 5), top + Vector2.Right * (sign * 2), iron, 3);
            DrawRect(new Rect2(top + new Vector2(-7, 0), new Vector2(14, 4)), iron);
            DrawRect(new Rect2(top + new Vector2(-8, -1), new Vector2(16, 2)),
                armed ? new Color("#4cbdad") : new Color("#937156"));
            if (!lit) return;
            DrawRect(new Rect2(top + new Vector2(-5, -6), new Vector2(10, 6)), new Color("#ef571d"));
            DrawRect(new Rect2(top + new Vector2(-2, -10), new Vector2(5, 10)), new Color("#ffd237"));
            DrawRect(new Rect2(top + new Vector2(-1, -5), new Vector2(3, 5)), new Color("#fff7b9"));
        }));
    }
}
