using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly Queue<Vector2> _exitSteps = new();
    private TownSpatialView? _spatial;
    private bool _spatialDirty = true;
    private bool SpatialActive => _spatial is { Visible: true };

    private void PrepareSpatial()
    {
        string[] args = OS.GetCmdlineUserArgs();
        if (DisplayServer.GetName() != "headless" && (args.Contains("--hd2d-town") || args.Contains("--hd2d-field")))
        {
            _spatial = new TownSpatialView { Visible = false, ShowBehindParent = true };
            AddChild(_spatial);
        }
    }

    private void UpdateSpatial(CampaignWorld world)
    {
        if (_spatial is null)
        {
            return;
        }

        bool active = !GameOptions.LowGraphics;
        _spatial.SetActive(active);
        if (!active)
        {
            return;
        }

        if (_spatialDirty)
        {
            _spatialDirty = false;
            BuildSpatial(world, _spatial);
        }

        float hour = world.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        Color tint = Daylight.Tint(hour);
        _spatial.BeginFrame(-_camera, 1f, tint, hour);
        StageFieldActors(_spatial, world, tint);
        _spatial.EndFrame();
    }

    private void BuildSpatial(CampaignWorld world, TownSpatialView spatial)
    {
        bool onWay = _way >= 0;
        Texture2D? fromTile = null;
        Texture2D? toTile = null;
        Vector2 bearing = Vector2.Right;
        if (onWay)
        {
            Region from = world.RegionData(_wayFrom);
            Region to = world.RegionData(_wayTo);
            bearing = new Vector2(to.Position.X - from.Position.X, to.Position.Y - from.Position.Y);
            fromTile = _ground?.Tile(from.Terrain.ToString().ToLowerInvariant());
            toTile = _ground?.Tile(to.Terrain.ToString().ToLowerInvariant());
        }

        spatial.PresentField(new Vector2(FieldWidth, FieldHeight), _tile, fromTile, toTile, bearing, _sea);
        foreach ((Vector2 centre, Vector2 radii) in _seas)
        {
            spatial.AddFieldPool(centre, radii, _waterTile, WaterColor);
        }
        foreach ((Vector2 centre, Vector2 radii) in _mud)
        {
            spatial.AddFieldPool(centre, radii, _ground?.Tile("marsh"), new Color("#66513f"), muddy: true);
        }

        if (_river)
        {
            var river = new Vector2[121];
            for (int i = 0; i < river.Length; i++)
            {
                float y = (i - 30) * 10f;
                river[i] = new Vector2(RiverX(y), y);
            }
            spatial.AddFieldRiver(river, RiverHalf, _waterTile, WaterColor);
            foreach (Vector2 bridge in _bridges)
            {
                spatial.AddFieldBridge(bridge);
            }
        }

        if (onWay)
        {
            Way way = world.Ways[_way];
            float width = 4f + way.Worn * 0.009f;
            spatial.AddFieldRoad(_wayRoad, width, world.IsRoad(_wayFrom, _wayTo), true, span: WayWidth);
            if (_wayCliffs)
            {
                spatial.AddFieldCliff(WayWidth, 12f);
                spatial.AddFieldCliff(WayWidth, WayHeight - 8f);
            }
        }
        else
        {
            for (int i = 0; i < _roads.Count; i++)
            {
                bool highway = _roadIsHighway[i];
                spatial.AddFieldRoad(_roads[i], highway ? 11f : 6f, highway, false, !_exits[i].ToSea);
            }
            if (_hasTown)
            {
                spatial.AddFieldTown(_townPieces, _townAt, _gate, world.Content.TownStyleOf(world.RegionData(_region).Culture));
            }
        }

        spatial.AddFieldNature(_decor);
    }

    private void WalkToExit(Exit exit)
    {
        _walkTo = exit.Point;
        if (!SpatialActive || _sea || CanWalkStraight(_hero, exit.Point))
        {
            return;
        }

        Vector2[] road = _roads[_exits.IndexOf(exit)];
        int entry = -1;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < road.Length; i++)
        {
            float distance = road[i].DistanceSquaredTo(_hero);
            if (distance < nearest && CanWalkStraight(_hero, road[i]))
            {
                entry = i;
                nearest = distance;
            }
        }
        if (entry < 0)
        {
            return;
        }

        _walkTo = road[entry];
        for (int i = entry + 1; i < road.Length; i++)
        {
            _exitSteps.Enqueue(road[i]);
        }
    }

    private bool CanWalkStraight(Vector2 start, Vector2 end)
    {
        int steps = Math.Max(1, Mathf.CeilToInt(start.DistanceTo(end) / 5f));
        for (int i = 1; i <= steps; i++)
        {
            if (!Walkable(start.Lerp(end, i / (float)steps)))
            {
                return false;
            }
        }
        return true;
    }

    private void StageFieldActors(TownSpatialView view, CampaignWorld world, Color tint)
    {
        if (_run?.Hero is not { } hero || _sprites is null || _sea)
        {
            return;
        }

        int follower = 0;
        foreach (Character person in world.People)
        {
            if (follower >= 3 || person.Follows != hero.Id || !person.IsAlive)
            {
                continue;
            }

            int index = Math.Min(_trail.Count - 1, ++follower * 4);
            if (index < 0)
            {
                break;
            }

            Vector2 feet = _trail[index];
            bool faceLeft = _way >= 0 || index + 1 >= _trail.Count ? _faceLeft
                : FieldScreenX(_trail[Math.Max(0, index - 1)] - feet) < 0f;
            AddActor(person, feet, faceLeft, _walked + follower * 3);
        }
        AddActor(hero, _hero, _faceLeft, _walked);

        void AddActor(Character person, Vector2 feet, bool faceLeft, float walked)
        {
            ImageTexture? sheet = FieldPersonSheet(world, person.Culture, person);
            if (sheet is null)
            {
                return;
            }
            view.AddSprite(sheet, FieldPersonFrame(walked, _moving), feet, new Vector2(0f, 3f - SpriteSize / 2f), tint, faceLeft);
        }
    }

    private float FieldScreenX(Vector2 direction) =>
        SpatialActive ? _spatial!.GroundToView(direction).X - _spatial.GroundToView(Vector2.Zero).X : direction.X;

    private Vector2 FieldPoint(Vector2 world, Vector2 offset) =>
        SpatialActive ? _spatial!.GroundToView(world) : world + offset;

    private float FieldDepth(Vector2 world) =>
        SpatialActive ? _spatial!.GroundToView(world).Y : world.Y;

    private Vector2 FieldWorld(Vector2 screen) =>
        SpatialActive ? _spatial!.ViewToGround(screen) : screen + _camera;
}
