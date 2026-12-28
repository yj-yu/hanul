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
    private static ReadOnlySpan<float> BackPosts => [0f, .30f, .60f, .90f, 1f];

    // Ground only the feet that remain when a wall is cut away. Use the
    // floor's existing red channel so shadows also work without a sun map.
    private static void ShadeRoomPosts(Rect2 bounds, Action<Vector2, int, float, float, float, float, float> pool)
    {
        foreach (float fraction in BackPosts)
        {
            if (fraction is 0f or 1f) continue; // shared with the side foundations
            var foot = bounds.Position + new Vector2(bounds.Size.X * fraction, 0f);
            pool(foot, 0, 9f, 6.2f, .64f, 2f, 0f);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            float edge = bounds.GetCenter().X + side * bounds.Size.X * .5f;
            for (int i = 0; i <= 4; ++i)
            {
                var foot = new Vector2(edge - side * 2.2f, bounds.Position.Y + i * bounds.Size.Y * .25f);
                pool(foot, 0, 8.2f, 7.3f, .71f, 1.5f, 0f);
            }
            var jamb = new Vector2(bounds.GetCenter().X + side * 16f, bounds.End.Y);
            pool(jamb, 0, 7.2f, 6.5f, .78f, 1.4f, 0f);
        }
    }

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
        Color worn = joinery.Lerp(wood.Pin, .37f);
        bool close = !GameOptions.LowGraphics;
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
        Timber(back, new(0, 6.5f, 2f), new(span, 1.1f, 4.3f), joinery);
        Timber(back, new(0, tall - 6.5f, 1f), new(span, 1.8f, 1.5f), dark);
        foreach (float fraction in BackPosts)
        {
            float x = span * (fraction - 0.5f);
            Timber(back, new Vector3(x, tall * 0.51f, 1.85f), new Vector3(3.1f, tall, 4.9f), beam);
            Timber(back, new Vector3(x, 4.1f, 2.6f), new Vector3(5.1f, 4f, 5f), joinery);
            Timber(back, new(x, tall - 8.1f, 3.5f), new(6f, 3.7f, 6f), lacquer);
            Timber(back, new(x, tall - 5.6f, 3.6f), new(12f, 1.7f, 7f), wood.Beam);
            Timber(back, new(x, tall - 8f, 6.6f), new(1.9f, 1.8f, .55f), wood.Pin);
            if (close)
            {
                Timber(back, new(x, 6.8f, 2.5f), new(5.2f, 1.1f, 5.5f), dark);
                Timber(back, new(x, tall - 10.6f, 3f), new(4.9f, 1.6f, 5.5f), wood.Beam);
            }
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
            Timber(back, new(middle, centre, .27f),
                new(aperture + 3.9f, RoomWindowLintel - RoomWindowSill + 3.5f, .48f), dark);
            Timber(back, new Vector3(middle, centre, .65f),
                new Vector3(aperture, RoomWindowLintel - RoomWindowSill, .54f), _roomPanes);
            Timber(back, new Vector3(middle, centre, 2.05f), new Vector3(aperture, .86f, 2.62f), beam);
            Timber(back, new Vector3(middle, RoomWindowSill - 1.14f, 3.35f),
                new Vector3(aperture + 4.2f, 1.08f, 5.8f), beam);
            Timber(back, new Vector3(middle, RoomWindowSill, 2.5f), new Vector3(aperture + 3.2f, 1.5f, 5f), joinery);
            Timber(back, new Vector3(middle, RoomWindowLintel, 2.05f), new Vector3(aperture + 1.7f, 1.4f, 3.8f), beam);
            if (close)
            {
                Timber(back, new(middle, RoomWindowSill + .65f, 4.6f), new(aperture + 3.5f, .75f, 1.7f), worn);
                Timber(back, new(middle, RoomWindowLintel + .7f, 2.9f), new(aperture + 4f, .92f, 4.4f), lacquer);
            }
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
        // Two flush courses on top of the existing sill. The outer one
        // catches wear, the inner one leaves the joint with the floor dark.
        Timber(entry, new(0, -.24f, .43f), new(27.6f, .48f, .82f), dark);
        Timber(entry, new(0, -.24f, (SillEnd + .84f) * .5f), new(27.6f, .48f, SillEnd - .96f), worn);
        foreach (int side in new[] { -1, 1 })
        {
            Timber(entry, new Vector3(side * 16f, 2f, 0.4f), new Vector3(3.6f, 6.2f, 5.4f), beam);
            Timber(entry, new Vector3(side * 16f, 5.25f, 0.4f), new Vector3(4.2f, 0.85f, 5.95f), joinery);
            Timber(entry, new(side * 16f, .76f, .02f), new(4.2f, 1.5f, 5.1f), stone);
            if (close) Timber(entry, new(side * 16f, 3.2f, -2.35f), new(1.7f, 1.6f, .4f), wood.Pin);
            BaseAndRail(side);
        }
        CutSill();

        _roomWestWall = Side(bounds.Position.X, -1f);
        _roomEastWall = Side(bounds.End.X, 1f);

        foreach (var (parent, pieces) in parts)
            AddRoomParts(pieces, static () => new BoxMesh { Size = Vector3.One }, parent);

        void Timber(Node3D parent, Vector3 at, Vector3 size, RoomFinish finish)
        {
            if (!parts.TryGetValue(parent, out var pieces)) parts.Add(parent, pieces = new());
            pieces.Add(new Transform3D(Basis.Identity.ScaledLocal(size), at), finish);
        }

        // The near wall is cut at the existing 3.05-unit height. Carry the
        // post joints through its cap and face the exposed skirt in stone.
        void CutSill()
        {
            float z = -depth - 3f;
            Timber(entry, new(0, -4.8f, z), new(span + 4f, 9.2f, 4.1f), stone.Darkened(.31f));
            Timber(entry, new(0, .72f, z), new(span + 4f, 2.48f, 4.68f), dark);
            Timber(entry, new(0, 2.32f, z), new(span + 5f, 1.18f, 5f), joinery);
            Timber(entry, new(0, 2.62f, z - 1.93f), new(span + 5f, .67f, 1.1f), worn);
            foreach (float fraction in BackPosts)
            {
                if (fraction is 0f or 1f) continue;
                float x = span * (fraction - .5f);
                Timber(entry, new(x, 1.26f, z), new(7.6f, 3.48f, 6f), dark);
                Timber(entry, new(x, 2.2f, z), new(5.7f, 1.7f, 5.45f), lacquer);
                if (close) Timber(entry, new(x, -.9f, z - 2.24f), new(5.6f, 3.4f, 1.4f), stone);
            }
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
            // The recess behind the beam and the lower kickboard turn with
            // the plaster. Keep the whole profile inside the column heads.
            Timber(wall, new(-direction * 1.9f, height - 4.2f, mid), new(1.1f, 2.9f, depth), dark);
            Timber(wall, new(-direction * 1.9f, height * .13f, mid), new(1.2f, height * .205f, depth), lacquer);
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
                if (!close) continue;
                Timber(wall, new(0, 5.25f, z), new(7.8f, 1.8f, 8.2f), dark);
                Timber(wall, new(-direction * 3.25f, height * .49f, z), new(.64f, height * .58f, 3.9f), lacquer);
                if (i == 4) continue;
                float centre = z + depth * .125f;
                Timber(wall, new(-direction * 2f, height * .55f, centre), new(.85f, height * .55f, 1.8f), joinery);
                if (family is not (RoofFamily.Tile or RoofFamily.Wood)) continue;
                for (int seam = -1; seam <= 1; seam += 2)
                    Timber(wall, new(direction * 6.35f, height + 3.7f, centre + seam * depth / 16f),
                        new(7.8f, 1.45f, 2.7f), tile.Lightened(.13f));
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
        Color recess = wood.Beam.Lerp(wood.Iron, .68f);
        bool close = !GameOptions.LowGraphics;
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
            Pair(x, 4.6f, 2.45f, 5.25f, 1.25f, 6.15f, recess);
            Pair(x, top - 4.6f, 2.2f, 5.8f, 3.2f, 6.4f, cedar);
            Pair(x, top - 4.6f, -1.2f, 1.7f, 1.6f, .6f, wood.Pin);
            if (close)
            {
                Pair(x, top * .48f, .12f, 2.5f, top * .65f, 1f, cedar);
                Pair(x, top - 6.5f, 2.2f, 4.6f, 1.3f, 5.9f, recess);
                // The innermost bracket stops at the same edge as the original jamb.
                Pair(i == -1 ? x + 1.8f : x, top - 3.15f, 2f, 9.4f, 1.3f, 7.4f, wood.Beam);
            }
        }

        float centre = left + bay * .5f;
        Pair(centre, 7.1f, 2.5f, bay, 1.9f, 5.1f, cedar);
        Pair(centre, 8.2f, 2.5f, bay, .6f, 5.6f, lip);
        Pair(centre, top - 11f, 2.65f, bay, 1.5f, 4.3f, wood.Beam);
        Pair(centre, top - 10.4f, .6f, bay - 2.4f, .75f, 1.8f, lip);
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
            // The middle field is tall, the two outer lights are shallow.
            // Narrow bars sit behind the framing and ahead of the paper,
            // so the leaves overlap correctly when seen from the side.
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Pair(x + sign * (panel - 1.25f) * .5f, 10.4f + paper, z - .32f,
                    1.38f, 2f * paper, 1.73f, wood.Beam);
                Pair(x, 10.4f + (1 + sign) * paper, z - .58f, panel, 1.5f, 1.64f, cedar);
                Pair(x + sign * panel * .154f, 10.4f + paper, z - .08f,
                    .85f, 2f * paper, 1.05f, recess);
                Pair(x, 10.4f + paper * (1 + sign * .48f), z - .28f,
                    panel - 1.6f, .92f, 1.23f, wood.Beam);
            }
            if (close && panel > 7.5f) Pair(x, 7.1f, z - .95f, panel - 6.5f, 2.8f, .48f, cedar);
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
