using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private Node3D? _roomBackFrame;
    private Node3D? _roomFrontFrame;
    private Color _roomEaveTile;
    private Node3D? _roomWestWall;
    private Node3D? _roomEastWall;

    private void AddRoomArchitecture(Rect2 bounds, TownStyleDef? style)
    {
        Color trim = new Color("#665044").Lerp(MaterialColor(style?.Colors.Trim ?? "#795a48"), 0.55f);
        Color plaster = new Color("#ab9980").Lerp(MaterialColor(style?.Colors.Wall ?? "#ad967c"), 0.61f);
        var shader = RoomWallShader.Value;
        ShaderMaterial beam = WallMaterial(shader, trim, new Vector2(8f, 15f), stagger: false, 0.39f);
        ShaderMaterial infill = WallMaterial(shader, plaster, new Vector2(14f, 12f), stagger: false, 0.27f);
        PaintArchitecture(beam, TerrainMaterial.PaintedPine);
        PaintArchitecture(infill, TerrainMaterial.PaintedPlaster);
        Color joinery = trim.Lightened(0.18f);
        var wood = DoorMaterials(_roomDoorShape);
        string roof = style?.Roof ?? "curved_tile";
        var family = SurfaceForRoof(roof).Family;
        Color tile = RoofPigment(MaterialColor(style?.Colors.Roof ?? "#476b73"), family);
        if (roof == "curved_tile") tile = tile.Lerp(new Color("#456182"), .52f);
        Color crest = tile.Lerp(new Color("#b4ced8"), .30f);
        Color shade = tile.Darkened(.37f);
        Color stone = wood.Stone.Lerp(plaster, .2f);
        Color lacquer = wood.Leaf.Lerp(trim, .30f);
        Color dark = wood.Iron.Lerp(wood.Beam, .25f);
        var parts = new Dictionary<Node3D, RoomParts>();

        float span = bounds.Size.X;
        float half = span * .5f;
        float tall = _roomWallHeight;
        float depth = bounds.Size.Y * DepthScale;
        var back = new Node3D { Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.Position.Y)) };
        _roomBackFrame = back;
        _fortifications.AddChild(back);
        // Keep the backing board and the lattice on the same side of the
        // section. From the counter only the low sill below them remains.
        Timber(back, new(0, tall * .5f, -1.22f * DepthScale), new(span + 1.5f, tall, 2.7f), new Color("#63473f"));
        Timber(back, new Vector3(0f, 3.8f, 1.8f), new Vector3(span, 4.9f, 3.7f), beam);
        Timber(back, new Vector3(0f, tall - 2.5f, 1.9f), new Vector3(span + 3f, 4.8f, 5.1f), beam);
        Timber(back, new Vector3(0f, tall - 5.5f, 2.6f), new Vector3(span - 1f, 0.85f, 5.1f), joinery);
        foreach (float fraction in new[] { 0f, 0.30f, 0.60f, 0.90f, 1f })
        {
            float x = span * (fraction - 0.5f);
            Timber(back, new Vector3(x, tall * 0.51f, 1.85f), new Vector3(3.1f, tall, 4.9f), beam);
            Timber(back, new Vector3(x, 4.1f, 2.6f), new Vector3(5.1f, 4f, 5f), joinery);
            Timber(back, new(x, tall - 8.1f, 3.5f), new(6f, 3.7f, 6f), lacquer);
            Timber(back, new(x, tall - 5.6f, 3.6f), new(12f, 1.7f, 7f), wood.Beam);
            Timber(back, new(x, tall - 8f, 6.6f), new(1.9f, 1.8f, .55f), wood.Pin);
        }
        BackEave();

        _roomPanes ??= new StandardMaterial3D
        {
            AlbedoColor = new Color("#9da8b5"),
            Roughness = 1f,
            EmissionEnabled = true,
        };
        foreach (float fraction in RoomWindowFractions)
        {
            float middle = span * (fraction - 0.5f);
            float aperture = RoomWindowWidth(span);
            float centre = (RoomWindowSill + RoomWindowLintel) * .5f;
            // Recess the paper behind the lattice. The same cross rail splits
            // the real projected pool at the sill, even when the camera turns.
            Timber(back, new Vector3(middle, centre, .65f),
                new Vector3(aperture, RoomWindowLintel - RoomWindowSill, .54f), _roomPanes);
            Timber(back, new Vector3(middle, centre, 2.05f), new Vector3(aperture, .86f, 2.62f), beam);
            Timber(back, new Vector3(middle, RoomWindowSill - 1.14f, 3.35f),
                new Vector3(aperture + 4.2f, 1.08f, 5.8f), beam);
            Timber(back, new Vector3(middle, RoomWindowSill, 2.5f), new Vector3(aperture + 3.2f, 1.5f, 5f), joinery);
            Timber(back, new Vector3(middle, RoomWindowLintel, 2.05f), new Vector3(aperture + 1.7f, 1.4f, 3.8f), beam);
            foreach (float x in new[] { -0.5f, 0f, 0.5f })
            {
                Timber(back, new Vector3(middle + aperture * x, centre, 1.9f),
                    new Vector3(x == 0f ? 0.62f : 1.3f, RoomWindowLintel - RoomWindowSill, 2.6f), beam);
            }
        }

        var entry = new Node3D { Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.End.Y)) };
        _fortifications.AddChild(entry);
        // A prebuilt room can be entered from either end of the street.
        // Reserve a root among the static walls, but defer both batches
        // until we actually look out over the veranda from inside.
        _roomFrontFrame = new Node3D { Position = entry.Position, Visible = false };
        _fortifications.AddChild(_roomFrontFrame);
        _roomEaveTile = tile;
        // The veranda owns every tread beyond the sill, including the
        // landing. Leave its walking and contact surfaces unobstructed.
        foreach (int side in new[] { -1, 1 })
        {
            Timber(entry, new Vector3(side * 16f, 2f, 0.4f), new Vector3(3.6f, 6.2f, 5.4f), beam);
            Timber(entry, new Vector3(side * 16f, 5.25f, 0.4f), new Vector3(4.2f, 0.85f, 5.95f), joinery);
            BaseAndRail(side);
        }
        // Below the keeper's feet even when looking down the shallowest
        // allowed ray. The posts stand outside the walkable back edge.
        Timber(entry, new(0, .35f, -depth - 3f), new(span + 4f, 3.1f, 4f), dark);
        Timber(entry, new(0, 2.4f, -depth - 3f), new(span + 5f, 1.3f, 5f), joinery);

        _roomWestWall = Side(bounds.Position.X, -1f);
        _roomEastWall = Side(bounds.End.X, 1f);

        foreach (var (parent, pieces) in parts)
            AddRoomParts(pieces, static () => new BoxMesh { Size = Vector3.One }, parent);

        void Timber(Node3D parent, Vector3 at, Vector3 size, RoomFinish finish)
        {
            if (!parts.TryGetValue(parent, out var pieces)) parts.Add(parent, pieces = new());
            pieces.Add(new Transform3D(Basis.Identity.ScaledLocal(size), at), finish);
        }

        void BackEave()
        {
            // A short return of the roof, set behind the paper windows.
            // Stepped tile courses also keep the pick boxes exact.
            Timber(back, new(0, tall - 2.8f, -2f), new(span + 14f, 3.4f, 15f), dark);
            Timber(back, new(0, tall - 1.5f, 5.4f), new(span + 13f, 2.6f, 2.6f), lacquer);
            float rise = roof == "flat" ? .5f : 2.2f;
            for (int i = 0; i < 3; i++)
            {
                float y = tall + i * rise, z = 3.8f - i * 5.5f;
                Timber(back, new(0, y, z), new(span + 15f, 3.2f, 6.9f), i == 0 ? shade : tile);
                Timber(back, new(0, y + 1.3f, z + 3.1f), new(span + 16f, 1f, 1.8f), crest);
            }
            Timber(back, new(0, tall + rise * 2 + 2f, -9.4f), new(span + 21, 2.7f, 4f), shade);
            Timber(back, new(0, tall + rise * 2 + 3.6f, -9.4f), new(span + 22, 1.2f, 3f), crest);
            if (family is not (RoofFamily.Tile or RoofFamily.Wood)) return;
            for (int i = -16; i <= 16; i++)
            {
                float x = i * span / 32f;
                Timber(back, new(x, tall + 1.65f, 4.2f), new(1.8f, 1.4f, 7.9f), tile.Lightened(.12f));
                Timber(back, new(x, tall - .5f, 7.7f), new(2.3f, 2.1f, 1.45f), shade);
            }
        }

        void BaseAndRail(int side)
        {
            float edge = side * half;
            Timber(entry, new(edge, -5.8f, -depth * .5f), new(8f, 9f, depth + 5f), stone.Darkened(.37f));
            Timber(entry, new(edge, -1.1f, -depth * .5f), new(9f, 2.1f, depth + 7f), stone);
            // The inner rails meet the outer pair at the 80-unit posts.
            const float start = 80f, front = 11.5f;
            float run = half - start, mid = side * (half + start) * .5f;
            Rail(new(mid, 5.5f, front), new(run, 1.55f, 2.4f), wood.Leaf);
            Rail(new(mid, 1.35f, front), new(run, 1.55f, 1.8f), wood.Beam);
            for (int i = 0; i <= 2; i++)
            {
                float x = side * (start + run * i * .5f);
                Rail(new(x, 3f, front), new(3.8f, 8.8f, 3.8f), wood.Beam);
                Rail(new(x, 7.5f, front), new(5f, 1.8f, 5f), dark);
                Rail(new(x, 8.7f, front), new(3.6f, .9f, 3.6f), wood.Pin);
            }
            for (int i = 0; i <= 4; i++)
            {
                float z = -depth * i * .25f;
                Timber(entry, new(edge, .5f, z), new(9.4f, 5.8f, 9.4f), stone);
                Timber(entry, new(edge, 3.6f, z), new(8.1f, 1.6f, 8.1f), dark);
            }

            // From the counter a shallow ray can pass between the rails
            // to a walker. Keep each gap open in the veranda hit test.
            void Rail(Vector3 centre, Vector3 size, Color paint)
            {
                Timber(entry, centre, size, paint);
                _roomSteps.Add((new Aabb(centre - size * .5f, size), false));
            }
        }

        Node3D Side(float x, float direction)
        {
            var wall = new Node3D { Position = Spatial(new Vector2(x, bounds.Position.Y)) };
            _fortifications.AddChild(wall);
            float height = tall * .84f;
            float mid = depth * .5f;
            Timber(wall, new(0, height * .49f, mid), new(3.5f, height, depth), infill);
            Timber(wall, new(0, height - 1.1f, mid), new(6.2f, 3.7f, depth + 2f), beam);
            Timber(wall, new(-direction * 1.7f, height * .25f, mid), new(2.6f, 2.25f, depth), joinery);
            // Keep the lip on the outside, clear of the first walkable row.
            Timber(wall, new(direction * 4, height + .6f, mid), new(14f, 3.4f, depth + 10f), shade);
            Timber(wall, new(direction * 5, height + 2.4f, mid), new(11f, 2.5f, depth + 12f), tile);
            Timber(wall, new(direction, height + 3.8f, mid), new(3.1f, 1.8f, depth + 15f), crest);
            for (int i = 0; i <= 4; i++)
            {
                float z = depth * i * .25f;
                Timber(wall, new(0, height * .5f, z), new(6.3f, height, 6.6f), beam);
                Timber(wall, new(0, height - 6.3f, z), new(7.3f, 4f, 8f), lacquer);
                Timber(wall, new(0, height - 3.5f, z), new(9f, 2f, 12f), dark);
                Timber(wall, new(-direction * 3.8f, height - 6.2f, z), new(.7f, 1.8f, 2f), wood.Pin);
                Timber(wall, new(direction * 4f, height + 2.7f, z), new(15f, 3.1f, 3.4f), tile.Lightened(.14f));
            }
            return wall;
        }
    }

    private void RaiseRoomScreens(Node3D section)
    {
        // Keep a clear sightline to the lane between the two veranda posts.
        // The inner bay is open below a raised lattice; the outer two paper
        // leaves slide past one another on slightly offset wooden tracks.
        const float start = 82f;
        float edge = _roomBounds.Size.X * .5f;
        float width = edge - start;
        if (width < 32f || _roomPanes == null) return;
        float left = start + 3f, right = edge - 2f;
        float post = (left + right) * .5f, bay = post - left;
        float top = _roomWallHeight * .82f;
        var wood = DoorMaterials(_roomDoorShape);
        Color cedar = wood.Leaf.Lerp(wood.Beam, .36f);
        Color lip = cedar.Lightened(.22f);
        Color shade = _roomEaveTile.Darkened(.37f);
        Color crest = _roomEaveTile.Lerp(new Color("#b4ced8"), .3f);
        var parts = new RoomParts();
        void Pair(float x, float y, float z, float w, float h, float d, RoomFinish finish)
        {
            var axes = Basis.Identity.ScaledLocal(new Vector3(w, h, d));
            parts.Add(new Transform3D(axes, new Vector3(x, y, z)), finish);
            parts.Add(new Transform3D(axes, new Vector3(-x, y, z)), finish);
        }

        Pair(post, 1.4f, 2.6f, width, 2.9f, 5.5f, wood.Beam);
        Pair(post, 3f, 2.6f, width, .8f, 6.2f, lip);
        for (int i = -1; i <= 1; ++i)
        {
            float x = post + i * bay;
            Pair(x, top * .5f, 2.7f, 3.7f, top, 4.6f, wood.Beam);
            Pair(x, 2.1f, 2.7f, 5.1f, 4.3f, 5.8f, wood.Stone);
            Pair(x, top - 4.6f, 2.2f, 5.8f, 3.2f, 6.4f, cedar);
            Pair(x, top - 4.6f, -1.2f, 1.7f, 1.6f, .6f, wood.Pin);
        }

        float centre = left + bay * .5f;
        Pair(centre, 7.1f, 2.5f, bay, 1.9f, 5.1f, cedar);
        Pair(centre, 8.2f, 2.5f, bay, .6f, 5.6f, lip);
        Pair(centre, top - 11f, 3.4f, bay, 1.5f, 2.4f, wood.Beam);
        Pair(centre, top - 7f, 3.4f, bay, .9f, 1.9f, cedar);
        for (int i = 1; i <= 6; i++)
            Pair(left + bay * i / 7f, top - 7f, 3.5f, .86f, 8f, 1.3f, wood.Beam);

        float panel = bay * .5f - 1.6f;
        for (int i = 0; i < 2; ++i)
        {
            float x = post + 1.6f + panel * (i + .5f);
            float z = 1.65f + 1.95f * i;
            float paper = (top - 14f) * .5f;
            Pair(x, 7f, z, panel, 7.5f, 1.3f, cedar);
            Pair(x, 7.1f, z - .72f, panel - 4f, 4.4f, .34f, wood.Beam);
            Pair(x, 10.4f + paper, z + .5f, panel, 2f * paper, .55f, _roomPanes);
            for (int bar = -1; bar <= 1; ++bar)
            {
                Pair(x + bar * (panel - 1.2f) * .5f, 10.4f + paper, z - .15f,
                    bar == 0 ? .7f : 1.4f, 2f * paper, 1.2f, wood.Beam);
                Pair(x, 10.4f + (bar + 1) * paper, z - .5f, panel, bar == 0 ? .8f : 1.5f, 1.35f, cedar);
            }
            Pair(x - panel * .5f + 1.8f, 10f, z - 1.25f, 1.6f, 3f, .6f, wood.Iron);
        }

        // The short stepped return meets the tiled cap of the side wall.
        Pair(post, top - 1.7f, 2f, width, 3.7f, 7f, wood.Beam);
        Pair(post + 1f, top, 4f, width + 2f, 2.5f, 13f, shade);
        Pair(post + 1f, top + 1.9f, 1.9f, width + 2f, 2.2f, 9.1f, _roomEaveTile);
        Pair(post + 2f, top + 3.8f, -.3f, width + 4f, 2f, 5.6f, crest);
        for (int i = 0; i < 8; ++i)
            Pair(left + i * (width - 4f) / 7f, top + 3.2f, 1.9f, 2.1f, 1.6f, 9.4f, _roomEaveTile);

        AddRoomParts(parts, static () => new BoxMesh { Size = Vector3.One }, section);
        _roomWalls = null;
    }

    private void UpdateRoomCutaway(float facing)
    {
        if (_roomBackFrame != null) _roomBackFrame.Visible = !_roomReverse;
        if (_roomFrontFrame is { } front && front.Visible != _roomReverse)
        {
            if (_roomReverse && front.GetChildCount() == 0) RaiseRoomScreens(front);
            front.Visible = _roomReverse;
            _ridgeSamples = null;
        }
        UpdateShelfCutaway();
        ShowSide(_roomWestWall, facing);
        ShowSide(_roomEastWall, -facing);

        static void ShowSide(Node3D? wall, float away)
        {
            if (wall is null)
            {
                return;
            }
            // A head-on view retains both edges. Only the wall between
            // the eye and the floor recedes to its stone foundation.
            float exposed = Mathf.SmoothStep(-.29f, .33f, away);
            wall.Scale = new Vector3(1f, Mathf.Lerp(.135f, 1f, exposed), 1f);
        }
    }
}
