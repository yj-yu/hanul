using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float FieldBridgeDeckHeight = 0.68f;
    private const float MaxFieldBridgeCrown = 5.8f;
    private const float MountainTrailRow = 210f;
    private readonly List<Rect2> _fieldBridgeSpans = new();
    private const int ActorGroundCacheSize = 128;
    private (Vector2 Point, float Height, bool Present)[]? _actorGroundCache;
    private FieldRelief? _fieldRelief;
    private Texture2D? _fieldRockAlbedo;
    private bool _fieldRockAlbedoLoaded;

    private Vector3 GroundSpatial(Vector2 at, float above = 0f) =>
        Spatial(at, above + FieldSurfaceLevel(at));

    // Reuse exact heights for actor placement, shadows, and repeated screen projections.
    // The terrain builder and inverse pointer rays still sample their original surface directly.
    private Vector3 GroundActorSpatial(Vector2 at, float above = 0f)
    {
        if (_fieldRelief is null)
        {
            return GroundSpatial(at, above);
        }

        var cache = _actorGroundCache ??= new (Vector2 Point, float Height, bool Present)[ActorGroundCacheSize];
        ref var sample = ref cache[at.GetHashCode() & (ActorGroundCacheSize - 1)];
        if (!sample.Present || sample.Point != at)
        {
            sample = (at, FieldSurfaceLevel(at), true);
        }
        return Spatial(at, above + sample.Height);
    }

    private void ClearActorGroundCache()
    {
        if (_actorGroundCache is { } cache)
        {
            Array.Clear(cache);
        }
    }

    private float FieldSurfaceLevel(Vector2 at)
    {
        float ground = _fieldRelief?.Height(at) ?? 0f;
        foreach (Rect2 span in _fieldBridgeSpans)
        {
            if (span.HasPoint(at))
            {
                return Mathf.Max(ground, FieldBridgeSurface(span, at.X));
            }
        }
        return ground;
    }

    private static float FieldBridgeSurface(Rect2 span, float x)
    {
        float across = Mathf.Clamp((x - span.Position.X) / span.Size.X * 2f - 1f, -1f, 1f);
        float crown = Mathf.Clamp(span.Size.X * 0.055f, 2.1f, MaxFieldBridgeCrown);
        return FieldBridgeDeckHeight + (1f - across * across) * crown;
    }

    private Texture2D? FieldRockAlbedo()
    {
        if (MaterialTile(TerrainMaterialAtlas.Palette(_fieldBiome).Rock) is { } atlasRock)
        {
            return atlasRock;
        }
        if (_fieldRockAlbedoLoaded)
        {
            return _fieldRockAlbedo;
        }

        _fieldRockAlbedoLoaded = true;
        _fieldRockAlbedo = AtmosphereImage("schist-albedo.jpg");
        return _fieldRockAlbedo;
    }

    private Vector2? _projectedFacingOrigin;

    internal Vector2 FieldDirection(Vector2 direction)
    {
        // The direction endpoint changes with each actor. Their reference point is shared by this camera.
        Vector2 origin = _projectedFacingOrigin ??= ProjectToView(_followFocus);
        return ProjectToView(_followFocus + Spatial(direction)) - origin;
    }

    internal Vector2 FieldWalkDirection(Vector2 world, Vector2 screen)
    {
        float height = FieldSurfaceLevel(world);
        Vector2 view = ProjectToView(Spatial(world, height));
        return ViewToGround(view + screen, height) - ViewToGround(view, height);
    }

    internal static float CliffValleySide(Vector2 bearing)
    {
        float heading = Mathf.Atan2(bearing.Y * DepthScale, bearing.X);
        return MathF.CopySign(1f, Mathf.Cos(heading + Mathf.DegToRad(Azimuth)));
    }

    internal Vector2 FieldPointer(Vector2 screen)
    {
        if (_fieldRelief is not { } relief)
        {
            return ViewToGround(screen);
        }

        Vector2 pixel = screen * _renderDensity;
        Vector3 origin = _camera.ProjectRayOrigin(pixel);
        Vector3 step = _camera.ProjectRayNormal(pixel);
        // Skip bands above both terrain and bridge decks. Retain the original band grid and first-hit bracket.
        const int bandHeight = 20;
        float ceiling = Mathf.Max(relief.PointerCeiling, FieldBridgeDeckHeight + MaxFieldBridgeCrown) + 0.01f;
        int firstBand = Mathf.FloorToInt(Mathf.Min(220f, ceiling) / bandHeight) * bandHeight;
        float previous = (firstBand + bandHeight - origin.Y) / step.Y;
        for (int band = firstBand; band >= -300; band -= bandHeight)
        {
            float next = (band - origin.Y) / step.Y;
            Vector3 point = origin + step * next;
            if (point.Y <= FieldSurfaceLevel(Local(point)))
            {
                for (int refinement = 0; refinement < 8; refinement++)
                {
                    float mid = (previous + next) * 0.5f;
                    point = origin + step * mid;
                    if (point.Y > FieldSurfaceLevel(Local(point)))
                    {
                        previous = mid;
                    }
                    else
                    {
                        next = mid;
                    }
                }
                return Local(origin + step * next);
            }
            previous = next;
        }
        return ViewToGround(screen);

        static Vector2 Local(Vector3 point) => new(point.X, point.Z / DepthScale);
    }

    internal void AddMountainPassScenery(FieldRelief relief, int width)
    {
        float valley = relief.ValleySide;
        var posts = new List<Transform3D>();
        var rails = new List<Transform3D>();
        Vector3 previousPost = Vector3.Zero;
        for (int x = -264; x <= width + 260; x += 18)
        {
            float trailY = relief.TrailY(x);
            if (x > 50 && x < width - 48)
            {
                Vector2 post = new(x, trailY + valley * (35f + Mathf.Sin(x * 0.031f) * 3f));
                Vector3 top = GroundSpatial(post, 6.4f);
                posts.Add(FieldTransform(post, 4f, new Vector3(3.1f, 9f, 3.1f), 0.25f));
                if (previousPost != Vector3.Zero)
                {
                    Vector3 delta = top - previousPost;
                    var orientation = new Basis(Vector3.Up, -Mathf.Atan2(delta.Z, delta.X));
                    rails.Add(new Transform3D(orientation.Scaled(new Vector3(delta.Length(), 1.2f, 1.2f)), (top + previousPost) * 0.5f));
                }
                previousPost = top;
            }
        }

        AddMountainValleyStream(relief, width);
        AddValleyMist(relief, width);
        AddMountainValleyGroves(relief, width);
        AddMountainRoadsideGroves(relief, width);
        AddMountainPassOutcrops(relief, width);
        AddMountainCairns(relief);
        var timber = new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#725b4c")) };
        AddFieldInstances(timber, posts);
        AddFieldInstances(timber, rails);

        var caveSteps = new List<Transform3D>(14);
        foreach (float x in new[] { 271f, width - 271f })
        {
            float y = relief.TrailY(x);
            Vector2 entrance = new(x, y - valley * 48f);
            Node3D cave = AddFieldCave(entrance, Vector2.Down * valley);
            cave.Visible = true;
            cave.Scale = new Vector3(1.61f, 1.25f, 1.38f);
            for (int step = 0; step < 7; step++)
            {
                Vector2 foot = new(x, y - valley * (22f + step * 3.7f));
                caveSteps.Add(FieldTransform(foot, 0.4f + step * 0.31f,
                    new Vector3(25f, 1f + step * 0.63f, 6.3f), 0f));
            }
        }
        var tread = (ShaderMaterial)CliffRock("#66685b").SurfaceGetMaterial(0)!.Duplicate();
        tread.SetShaderParameter("texture_weight", 0.46f);
        AddFieldInstances(new BoxMesh { Material = tread }, caveSteps);
    }

    private void PresentFieldRelief(Vector2 start, Vector2 end, Material material, FieldRelief relief)
    {
        FieldRiverChannel? river = relief.River;
        int terrainColumns = Mathf.CeilToInt((end.X - start.X) / 14f) + 1;
        const int channelSteps = 12;
        int columns = river is null ? terrainColumns : terrainColumns + channelSteps;
        float rowSpacing = relief.MountainPass || river is not null ? 8f : relief.TravelBank is not null ? 10f : 16f;
        int rows = Mathf.CeilToInt((end.Y - start.Y) / rowSpacing) + 1;
        float riverMiddle = river?.CentreAt((start.Y + end.Y) * 0.5f) ?? 0f;
        int westSteps = Mathf.Clamp(Mathf.RoundToInt((riverMiddle - start.X) / 14f), 1, terrainColumns - 2);
        int eastSteps = terrainColumns - 1 - westSteps;
        relief.Cache(start, end, terrainColumns, rows);
        // Keep the full height grid for the normals. Only the sampled strips need GPU vertices.
        List<int>? sampledRows = relief.MountainPass ? MountainSurfaceRows(start.Y, end.Y, rows) : null;
        int meshRows = sampledRows?.Count ?? rows;
        var positions = new Vector3[columns * rows];
        Vector3[] meshPositions = sampledRows is null ? positions : new Vector3[columns * meshRows];
        var normals = new Vector3[meshPositions.Length];
        var uvs = new Vector2[meshPositions.Length];
        bool seasonal = relief.HasSeasonalGround;
        BasaltRidge? volcanicRidge = relief.VolcanicRidge;
        Color[]? cover = river is not null || seasonal || volcanicRidge is not null ? new Color[meshPositions.Length] : null;
        int outputRow = 0;
        for (int y = 0; y < rows; y++)
        {
            bool keep = sampledRows is null || y == sampledRows[outputRow];
            float across = Mathf.Lerp(start.Y, end.Y, y / (rows - 1f));
            float centre = river?.CentreAt(across) ?? 0f;
            float halfWidth = river?.HalfWidthAt(across) ?? 0f;
            float span = halfWidth + FieldRiverChannel.ProfileMargin;
            for (int x = 0; x < columns; x++)
            {
                float along = river is null ? Mathf.Lerp(start.X, end.X, x / (columns - 1f)) : ChannelColumn(centre, span, x);
                var at = new Vector2(along, across + (relief.MountainPass ? relief.TrailY(along) - MountainTrailRow : 0f));
                int i = y * columns + x;
                Vector3 point = Spatial(at, relief.Height(at));
                positions[i] = point;
                if (!keep)
                {
                    continue;
                }

                int vertex = outputRow * columns + x;
                if (sampledRows is not null)
                {
                    meshPositions[vertex] = point;
                }

                uvs[vertex] = at;
                if (cover is not null)
                {
                    float bank = relief.ForestBank?.Sample(at).Rock ?? relief.TravelBank?.Sample(at).Rock ?? 0f;
                    if (river is not null)
                    {
                        float side = Mathf.Sign(along - centre);
                        float margin = Mathf.Abs(along - centre) - halfWidth;
                        float dampWidth = 48f + 18f * Mathf.Sin(across * 0.022f + side * 1.7f);
                        bank = Mathf.SmoothStep(7f, 18f, margin) * (1f - Mathf.SmoothStep(33f, 46f + dampWidth, margin));
                    }
                    cover[vertex] = new Color(bank, seasonal ? relief.SeasonExposure(at) : 0f, 0f,
                        volcanicRidge?.ExposedRock(at) ?? 0f);
                }
            }

            if (keep)
            {
                outputRow++;
            }
        }

        for (int row = 0; row < meshRows; row++)
        {
            int y = sampledRows?[row] ?? row;
            for (int x = 0; x < columns; x++)
            {
                int vertex = row * columns + x;
                Vector3 north = positions[Math.Max(y - 1, 0) * columns + x];
                Vector3 south = positions[Math.Min(y + 1, rows - 1) * columns + x];
                Vector3 west = positions[y * columns + Math.Max(x - 1, 0)];
                Vector3 east = positions[y * columns + Math.Min(x + 1, columns - 1)];
                normals[vertex] = (south - north).Cross(east - west).Normalized();
                if (seasonal && cover is not null && cover[vertex].G > 0f)
                {
                    float dip = (north.Y + south.Y + west.Y + east.Y) * 0.25f - meshPositions[vertex].Y;
                    cover[vertex].B = Mathf.SmoothStep(0.09f, 0.92f, dip);
                }
            }
        }

        _ground.Mesh = ReliefSurface(material, columns, meshRows, meshPositions, normals, uvs, cover);

        float ChannelColumn(float centre, float span, int column)
        {
            if (column <= westSteps)
            {
                return Mathf.Lerp(start.X, centre - span, column / (float)westSteps);
            }
            int across = column - westSteps;
            if (across <= channelSteps)
            {
                return Mathf.Lerp(centre - span, centre + span, across / (float)channelSteps);
            }
            return Mathf.Lerp(centre + span, end.X, (across - channelSteps) / (float)eastSteps);
        }
    }

    private static List<int> MountainSurfaceRows(float start, float end, int rows)
    {
        // Keep the ledge, stream and main valley slopes at their original resolution.
        // Only the extended backdrop beyond them needs fewer strips.
        var rowsToDraw = new List<int>(rows);
        for (int row = 0; row < rows; row++)
        {
            float across = Mathf.Lerp(start, end, row / (rows - 1f));
            if (Mathf.Abs(across - MountainTrailRow) <= 330f || row % 4 == 0 || row == rows - 1)
            {
                rowsToDraw.Add(row);
            }
        }
        return rowsToDraw;
    }

    private static ArrayMesh ReliefSurface(Material material, int columns, int rows, Vector3[] positions,
        Vector3[] normals, Vector2[] uvs, Color[]? cover)
    {
        int strips = rows - 1;
        var indices = new int[(columns - 1) * strips * 6];
        int index = 0;
        for (int y = 0; y < strips; y++)
        {
            int near = y * columns;
            int far = near + columns;
            for (int x = 0; x < columns - 1; x++)
            {
                indices[index++] = near + x;
                indices[index++] = near + x + 1;
                indices[index++] = far + x;
                indices[index++] = far + x;
                indices[index++] = near + x + 1;
                indices[index++] = far + x + 1;
            }
        }

        var channels = new Godot.Collections.Array();
        channels.Resize((int)Mesh.ArrayType.Max);
        channels[(int)Mesh.ArrayType.Vertex] = positions;
        channels[(int)Mesh.ArrayType.Normal] = normals;
        channels[(int)Mesh.ArrayType.TexUV] = uvs;
        if (cover is not null)
        {
            channels[(int)Mesh.ArrayType.Color] = cover;
        }
        channels[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, channels);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}
