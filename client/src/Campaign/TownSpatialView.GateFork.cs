using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Only the short, dry prefixes of the regional roads cross the scene
    // boundary. Keep their source UVs and wheel tracks, never the field nodes.
    internal sealed class GateFork
    {
        internal readonly record struct Vertex(Vector2 Town, float Rise, Vector3 Normal, Vector2 UV, Vector2 Path, Color Grade);
        internal readonly record struct Stone(Vector2 A, Vector2 B, Vector2 C, Vector2 D, float Back, float Front, Color Colour)
        {
            internal Rect2 Bounds => new Rect2(A, Vector2.Zero).Expand(B).Expand(C).Expand(D);
        }

        internal sealed class Branch(bool highway, int columns)
        {
            internal readonly bool Highway = highway;
            internal readonly int Columns = columns;
            internal readonly List<Vertex> Vertices = new(columns * 12);
            internal readonly List<Rect2> Bands = new();
            internal Rect2 Previous;
        }

        internal readonly List<Branch> Roads = new();
        internal readonly List<Stone> Stones = new();
        internal int Revision { get; private set; }
        private Rect2 _extent, _apron;

        internal void Clear()
        {
            Roads.Clear();
            Stones.Clear();
            _extent = _apron = default;
            Revision++;
        }

        internal void Add(Branch road, Rect2 band)
        {
            _extent = Roads.Count == 0 ? band : _extent.Merge(band);
            if (road.Bands.Count == 0) Roads.Add(road);
            road.Bands.Add(band);
        }

        internal void Add(Stone stone)
        {
            _apron = Stones.Count == 0 ? stone.Bounds : _apron.Merge(stone.Bounds);
            Stones.Add(stone);
        }

        // The dressing pass works in the town grid, before the Z stretch.
        internal bool Overlaps(Vector2 townPoint, float radius)
        {
            if (Stones.Count != 0 && townPoint.DistanceSquaredTo(townPoint.Clamp(_apron.Position, _apron.End)) <= radius * radius)
                return true;
            if (Roads.Count == 0 || !_extent.Grow(radius).HasPoint(townPoint)) return false;
            foreach (var road in Roads)
            foreach (var band in road.Bands)
                if (townPoint.DistanceSquaredTo(townPoint.Clamp(band.Position, band.End)) <= radius * radius)
                    return true;
            return false;
        }
    }

    // Match the side strips in AddOutskirts (700 units at most 40 apart).
    // Cover the bend and the near shoulder of a road running along the wall.
    private const float ForkRimStep = 700f / 18f;
    private const int ForkRimColumns = 7;
    private const float ForkRimReach = ForkRimStep * ForkRimColumns;

    // A measured side gate looks out over the level ground of the regional
    // fork. Ease the distant hills into this bank. Leave the entire joint
    // with the harbour, river and corner strips at its original elevation.
    // ForkRim interpolates these same vertices for props and road picking.
    private static float ApproachHeight(Vector2 point, Vector2 size, Terrain terrain, int region,
        GateSurvey? approach, float shore)
    {
        float natural = OutskirtsHeight(point, size, terrain, region);
        if (approach is not { Inward.X: not 0 } || point.Y <= 0f || point.Y >= size.Y) return natural;
        float edge = approach.Inward.X > 0 ? 0f : size.X;
        float distance = (edge - point.X) * approach.Inward.X;
        if (distance <= 0f || distance >= ForkRimReach + 120f) return natural;
        float end = shore < size.Y ? HarbourShoreAt(point.X, edge, shore, region) : shore;
        float gap = Mathf.Min(point.Y, end - point.Y);
        float across = Mathf.Abs(point.Y - approach.Landing.Y) * DepthScale;
        float reach = GateSurvey.ForkHalfWidth;
        float bed = Mathf.SmoothStep(8f, 78f, gap)
            * (1f - Mathf.SmoothStep(reach - 56f, reach + 82f, across))
            * (1f - Mathf.SmoothStep(ForkRimReach - 76f, ForkRimReach + 120f, distance));
        return Mathf.Lerp(natural, Deck, bed);
    }

    private bool ClearForkGround(GateSurvey survey, Rect2 band)
    {
        var plan = survey.Plan;
        const int tile = TownGround.Tile;
        // Only a side approach reshapes the outer rim. Keep a south fork
        // on the measured deck rather than hovering over the corner hills.
        float rim = survey.South ? 0f : ForkRimReach;
        if (survey.Occupancy.Length != plan.Tiles.Length || band.Position.Y < 0 || band.End.Y >= plan.Height * tile
            || band.Position.X < -rim || band.End.X > plan.Width * tile + rim)
            return false;
        // A band entirely on the west rim must not inherit column zero's occupancy.
        int left = Math.Max(0, Mathf.FloorToInt(band.Position.X / tile));
        int right = Math.Min(plan.Width, Mathf.CeilToInt(band.End.X / tile));
        int bottom = Mathf.CeilToInt(band.End.Y / tile);
        for (int y = Mathf.FloorToInt(band.Position.Y / tile); y < bottom; y++)
        for (int x = left; x < right; x++)
            if (survey.Occupancy[y * plan.Width + x] != 0
                || plan[x, y] is TownTile.Water or TownTile.Bridge or TownTile.Wall or TownTile.Tower or TownTile.Gate)
                return false;
        if (_fieldBridgeSpans.Count != 0)
        {
            Rect2 field = new Rect2(survey.ToField(band.Position), Vector2.Zero).Expand(survey.ToField(band.End));
            foreach (var bridge in _fieldBridgeSpans)
                if (bridge.Bounds.Intersects(field)) return false;
        }
        return true;
    }

    // The gate tile already has a raised sill in town. Cut the field strip
    // at its outer edge, keeping the original bevel and worn colour.
    private void KeepGateStone(GateSurvey survey, Vector2 a, Vector2 b, Vector2 c, Vector2 d,
        float back, float front, Color colour)
    {
        float edge = survey.Front.Y + (TownGround.Tile * .5f + .02f) / (survey.South ? 1f : DepthScale);
        if (c.Y <= edge) return;
        if (a.Y < edge)
        {
            float cut = (edge - a.Y) / (c.Y - a.Y);
            a = a.Lerp(c, cut);
            b = b.Lerp(d, cut);
            back = Mathf.Lerp(back, front, cut);
        }
        if (!OnLevelSoil(a) || !OnLevelSoil(b) || !OnLevelSoil(c) || !OnLevelSoil(d)) return;
        var stone = new GateFork.Stone(survey.ToTown(a), survey.ToTown(b), survey.ToTown(c), survey.ToTown(d),
            Lift(back), Lift(front), colour);
        if (ClearForkGround(survey, stone.Bounds)) survey.Fork.Add(stone);

        // Map the .21 joints and .30–.354 faces below the .12 snow layer.
        static float Lift(float height) => .10f + .014f * Mathf.Clamp((height - .21f) / .144f, 0f, 1f);
    }

    private bool KeepForkRow(GateSurvey survey, GateFork.Branch road, Vector3[] row, Func<Vector2, bool> water)
    {
        // The first junction, including its return bend beside the wall.
        var centre = Foot(row.Length / 2);
        if (centre.Y < survey.Front.Y + 6f || centre.Y > survey.FieldFoot.Y + GateSurvey.ForkDepth
            || Mathf.Abs(centre.X - survey.FieldFoot.X) > GateSurvey.ForkHalfWidth) return false;
        int previous = road.Vertices.Count - road.Columns;
        for (int i = 0; i < row.Length; i += row.Length / 2)
        {
            Vector2 at = Foot(i);
            if (!Dry(at) || previous >= 0 && !Dry(at.Lerp(road.Vertices[previous + i].UV, .5f))) return false;
        }

        var left = survey.ToTown(Foot(0));
        Rect2 span = new Rect2(left, Vector2.Zero).Expand(survey.ToTown(Foot(row.Length - 1)));
        if (previous >= 0)
        {
            Rect2 band = span.Merge(road.Previous);
            if (!ClearForkGround(survey, band)) return false;
            survey.Fork.Add(road, band);
        }
        road.Previous = span;
        return true;

        Vector2 Foot(int index) => new(row[index].X, row[index].Z / DepthScale);
        bool Dry(Vector2 point) => !water(point) && OnLevelSoil(point);
    }

    private MeshInstance3D? _forkMesh;
    private (GateFork Fork, int Revision, StreetFloor Ground)? _shownFork;
    private ForkRim? _gateRim;
    private readonly List<ShaderMaterial> _forkPaint = new(2);

    // The waiting party stands on the same triangles as the short road ends.
    internal float GateRoadHeight(Vector2 townFoot) => _gateRim?.Height(townFoot) ?? Deck;

    internal void ShowGateFork(GateSurvey? survey)
    {
        var street = _builtStreet;
        if (survey != null && street != null && _shownFork is { } shown
            && shown == (survey.Fork, survey.Fork.Revision, street.Shape)) return;

        _shownFork = null;
        _gateRim = null;
        HideGateCart();
        _roadPick?.Dispose();
        _roadPick = null;
        _roadFaces.Clear();
        foreach (var material in _forkPaint) _fieldTiledMaterials.Remove(material);
        _forkPaint.Clear();
        if (_forkMesh != null) _forkMesh.Mesh = null;
        if (survey == null || street == null) return;

        // A failed hidden pass must leave the live entrance free to retry
        // both the road and its picking faces.
        var key = (survey.Fork, survey.Fork.Revision, street.Shape);
        var rim = _gateRim = new ForkRim(survey, street);
        if (survey.Fork.Roads.Count == 0 && survey.Fork.Stones.Count == 0)
        {
            _shownFork = key;
            return;
        }
        var mesh = new ArrayMesh();
        if (survey.Fork.Roads.Count > 0)
        {
            var verge = MaterialTile(TerrainMaterialAtlas.Palette(street.Terrain).Ground) ?? street.Rim;
            Append(false, verge);
            Append(true, verge);
        }
        if (survey.Fork.Stones.Count > 0)
        {
            using var slabs = FieldSurface();
            int first = 0;
            foreach (var stone in survey.Fork.Stones)
            {
                if (!rim.Clear(stone.Bounds)) continue;
                slabs.SetColor(stone.Colour);
                var a = SlabPoint(stone.A, stone.Back);
                var b = SlabPoint(stone.B, stone.Back);
                var c = SlabPoint(stone.C, stone.Front);
                var d = SlabPoint(stone.D, stone.Front);
                RoadFace(a, b, c);
                RoadFace(b, d, c);
                RoadIndices(slabs, first, 2, 2);
                first += 4;
            }
            Vector3 SlabPoint(Vector2 at, float lift)
            {
                float height = rim.Height(at) + lift;
                FieldVertex(slabs, at, height);
                return Spatial(at, height);
            }
            if (first > 0)
            {
                slabs.SetMaterial(_streetMaterial);
                slabs.Commit(mesh);
            }
        }
        if (mesh.GetSurfaceCount() == 0)
        {
            _shownFork = key;
            return;
        }
        if (_forkMesh == null)
        {
            // Keep this outside the cached fortification list and the deck /
            // rim surfaces used by snow. It lives only in the town viewport.
            _forkMesh = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _ground.AddChild(_forkMesh);
        }
        _forkMesh.Mesh = mesh;
        _shownFork = key;

        void Append(bool highway, Texture2D? verge)
        {
            using var surface = FieldSurface();
            int first = 0;
            foreach (var road in survey.Fork.Roads)
            {
                if (road.Highway != highway) continue;
                int rows = 1;
                foreach (var band in road.Bands)
                {
                    if (!rim.Clear(band)) break;
                    rows++;
                }
                if (rows < 2) continue;
                int count = rows * road.Columns;
                var strip = new Vector4[road.Columns * 2];
                float end = road.Vertices[count - 1].Path.X;
                float fade = Mathf.Min(46f, end * .68f);
                for (int i = 0; i < count; i++)
                {
                    var vertex = road.Vertices[i];
                    var grade = vertex.Grade;
                    // Lose the wheel marks first, then reveal the local earth.
                    // Round off the shoulders before the centre of the track.
                    // Use travelled distance so short curved segments fade too.
                    float remaining = end - vertex.Path.X;
                    if (remaining < fade)
                    {
                        float t = remaining / fade;
                        float side = vertex.Path.Y;
                        grade.B *= Mathf.SmoothStep(.30f, 1f, t);
                        grade.G *= Mathf.SmoothStep(.10f, 1f, t);
                        grade.R *= Mathf.SmoothStep(0f, .52f + .42f * Mathf.Abs(side) + .06f * side, t);
                    }
                    surface.SetColor(grade);
                    surface.SetUV(vertex.UV);
                    surface.SetUV2(vertex.Path);
                    surface.SetNormal(rim.Turn * vertex.Normal);
                    // The crown peaks at .086, leaving clearance below even the recessed joints.
                    float y = rim.Height(vertex.Town) + .034f + .060f * vertex.Rise;
                    Vector3 point = Spatial(vertex.Town, y);
                    surface.AddVertex(point);
                    // Two rows suffice. Match the same diagonal as RoadIndices.
                    int slot = i % strip.Length;
                    strip[slot] = new Vector4(point.X, point.Y, point.Z, grade.R);
                    if (i > road.Columns && i % road.Columns != 0)
                    {
                        int prev = (slot + road.Columns) % strip.Length;
                        RoadInk(strip[prev - 1], strip[prev], strip[slot - 1]);
                        RoadInk(strip[prev], strip[slot], strip[slot - 1]);
                    }
                }
                RoadIndices(surface, first, road.Columns, rows);
                first += count;
            }
            if (first == 0) return;
            var paint = GradedRoad(street.Terrain, highway);
            BindRegionalRoadVerge(paint, verge, street.Terrain);
            if (_fieldDaylight != default) paint.SetShaderParameter("daylight", _fieldDaylight);
            _forkPaint.Add(paint);
            surface.SetMaterial(paint);
            surface.Commit(mesh);
        }
    }

    private sealed class ForkRim
    {
        internal readonly Basis Turn;
        private readonly BuiltStreet _street;
        private readonly Vector2 _size;
        private readonly float _border, _shore;
        private readonly int _rows;
        private readonly bool _harbour;
        private readonly int _outward;

        internal ForkRim(GateSurvey survey, BuiltStreet street)
        {
            _street = street;
            _outward = -survey.Inward.X;
            Turn = new Basis(Vector3.Up, _outward * Mathf.Pi * .5f);
            var plan = survey.Plan;
            _size = new Vector2(plan.Width, plan.Height) * street.Tile;
            _border = _outward < 0 ? 0 : plan.Width * street.Tile;
            _harbour = HasOpenHarbour(plan);
            _shore = _harbour ? HarbourShore(plan, _outward < 0 ? 0 : plan.Width - 1, street.Tile)
                : plan.Height * street.Tile;
            _rows = Mathf.CeilToInt(_shore / 40f);
        }

        internal bool Clear(Rect2 band)
        {
            foreach (var building in _street.Buildings)
                if (!(building.Shape == StructureShape.Tree && building.Bounds.Size == Vector2.Zero)
                    && band.Intersects(building.Bounds))
                    return false;
            if (!_harbour) return true;
            float edge = _outward < 0 ? band.Position.X : band.End.X;
            if ((edge - _border) * _outward <= 0f) return true;
            return band.End.Y + 8f < Mathf.Min(Shore(edge), Shore(_outward < 0 ? band.End.X : band.Position.X));
        }

        private float Shore(float x) => _harbour ? HarbourShoreAt(x, _border, _shore, _street.Region) : _shore;

        // The rim is a coarse, triangulated grid. Sampling the continuous
        // height function between its vertices would bury a track on a slope.
        internal float Height(Vector2 at)
        {
            float distance = (at.X - _border) * _outward;
            if (distance <= 0f) return Deck;
            int column = Math.Min(ForkRimColumns - 1, Mathf.FloorToInt(distance / ForkRimStep));
            float near = _border + _outward * column * ForkRimStep;
            float left = _outward < 0 ? near - ForkRimStep : near;
            float right = left + ForkRimStep;
            float x = (at.X - left) / ForkRimStep;
            float a = Shore(left) / _rows, b = Shore(right) / _rows;
            float step = Mathf.Lerp(a, b, x);
            int row = Mathf.FloorToInt(at.Y / step);
            float y = at.Y - row * step;
            float diagonal = (1f - x) * a;
            float low = Z(right, row * b), high = Z(left, (row + 1) * a);
            if (y <= diagonal)
                return x * low + y / a * high + (1f - x - y / a) * Z(left, row * a);
            float far = (y - diagonal) / b;
            return (x - far) * low + (1f - x) * high + far * Z(right, (row + 1) * b);

            float Z(float px, float py) => ApproachHeight(new Vector2(px, py), _size, _street.Terrain, _street.Region,
                _street.Approach, _shore);
        }
    }
}
