using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float FieldBridgeDeckHeight = 0.68f;
    private const float MaxFieldBridgeCrown = 5.8f;
    private const int FieldBridgeSections = 10;
    private const float MountainTrailRow = 210f;
    private readonly List<FieldBridgeSpan> _fieldBridgeSpans = new();
    private const int ActorGroundCacheSize = 128;
    private (Vector2 Point, float Height, bool Present)[]? _actorGroundCache;
    private FieldRelief? _fieldRelief;
    private Texture2D? _fieldRockAlbedo;
    private bool _fieldRockAlbedoLoaded;

    private Vector3 GroundSpatial(Vector2 at, float above = 0f) =>
        Spatial(at, above + (TryTownBridgeHeight(at, out float bridge) ? bridge : FieldSurfaceLevel(at)));

    // Reuse exact heights for actor placement, shadows, and repeated screen projections.
    // The terrain builder and inverse pointer rays still sample their original surface directly.
    private Vector3 GroundActorSpatial(Vector2 at, float above = 0f)
    {
        if (RoomView) return Spatial(at, above + RoomStepHeight(at));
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
        if (_riverRoadBed != null && ground < RiverRoadTop)
            ground = Mathf.Max(ground, RiverRoadLevel(at));
        foreach (FieldBridgeSpan bridge in _fieldBridgeSpans)
        {
            Rect2 span = bridge.Bounds;
            if (span.HasPoint(at))
            {
                return Mathf.Max(ground, bridge.HeightAt(at.X));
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

    private readonly record struct FieldBridgeSpan(Rect2 Bounds, float SectionWidth, FieldBridgeSlope[] Deck)
    {
        // Use the mesh's ten planar sections for feet, rails and camera.
        internal float HeightAt(float x)
        {
            int i = Math.Clamp((int)((x - Bounds.Position.X) / SectionWidth), 0, Deck.Length - 1);
            return Deck[i].Low + (x - Deck[i].Left) * Deck[i].Slope;
        }
    }
    private readonly record struct FieldBridgeSlope(float Left, float Right, float Low, float Slope);

    private static FieldBridgeSpan BuildFieldBridgeSpan(Rect2 span)
    {
        float width = span.Size.X / FieldBridgeSections;
        float left = span.Position.X;
        float low = FieldBridgeSurface(span, left);
        var deck = new FieldBridgeSlope[FieldBridgeSections];
        for (int index = 0; index < deck.Length; index++)
        {
            float right = span.Position.X + (index + 1) * width;
            float high = FieldBridgeSurface(span, right);
            deck[index] = new FieldBridgeSlope(left, right, low, (high - low) / width);
            left = right;
            low = high;
        }
        return new FieldBridgeSpan(span, width, deck);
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

    private const int FacingCacheSize = 16;
    private (Vector2 Heading, Vector2 Projection, bool Present)[]? _facingProjections;
    private Vector2? _projectedFacingOrigin;

    internal Vector2 FieldDirection(Vector2 direction)
    {
        // Walkers often share a heading. Keep the exact projected vector used by their sprite-facing thresholds.
        var projections = _facingProjections ??= new (Vector2 Heading, Vector2 Projection, bool Present)[FacingCacheSize];
        ref var sample = ref projections[direction.GetHashCode() & (FacingCacheSize - 1)];
        if (!sample.Present || sample.Heading != direction)
        {
            Vector2 origin = _projectedFacingOrigin ??= ProjectToView(_followFocus);
            sample = (direction, ProjectToView(_followFocus + Spatial(direction)) - origin, true);
        }
        return sample.Projection;
    }

    private void InvalidateFacingProjections()
    {
        if (_projectedFacingOrigin is null)
        {
            return;
        }
        Array.Clear(_facingProjections!);
        _projectedFacingOrigin = null;
    }

    internal Vector2 FieldWalkDirection(Vector2 world, Vector2 screen)
    {
        float height = FieldSurfaceLevel(world);
        Vector2 view = ProjectToView(Spatial(world, height));
        return ViewToGround(view + screen, height) - ViewToGround(view, height);
    }

    internal bool TryProjectFieldGround(Vector2 world, out Vector2 screen)
    {
        Vector3 ground = GroundSpatial(world);
        Transform3D pose = _visibleGroundPose ?? _camera.GlobalTransform;
        float depth = (pose.Origin - ground).Dot(pose.Basis.Z);
        if (depth <= CameraNear || depth >= CameraFar)
        {
            screen = default;
            return false;
        }

        screen = ProjectToView(ground);
        return true;
    }

    internal static float CliffValleySide(Vector2 bearing)
    {
        float heading = Mathf.Atan2(bearing.Y * DepthScale, bearing.X);
        return MathF.CopySign(1f, Mathf.Cos(heading + Mathf.DegToRad(Azimuth)));
    }

    internal Vector2 FieldPointer(Vector2 screen)
    {
        if (_fieldRelief is null && _fieldBridgeSpans.Count == 0)
        {
            return ViewToGround(screen);
        }

        Vector2 pixel = screen * _renderDensity;
        Vector3 origin = _camera.ProjectRayOrigin(pixel);
        Vector3 direction = _camera.ProjectRayNormal(pixel);
        if (direction.Y >= -0.001f)
        {
            return ViewToGround(screen);
        }
        float fallback = -origin.Y / direction.Y;
        float groundHit = _fieldRelief is { } relief ? TerrainHit(relief, fallback) : fallback;
        groundHit = RiverRoadHit(origin, direction, groundHit);
        float deckHit = FieldBridgeHit(origin, direction);
        return FieldLocal(origin + direction * Mathf.Min(groundHit, deckHit));

        float TerrainHit(FieldRelief relief, float fallbackDistance)
        {
            const int bandHeight = 20;
            int firstBand = Mathf.FloorToInt(Mathf.Min(220f, relief.PointerCeiling + 0.01f) / bandHeight) * bandHeight;
            float previous = (firstBand + bandHeight - origin.Y) / direction.Y;
            for (int band = firstBand; band >= -300; band -= bandHeight)
            {
                float next = (band - origin.Y) / direction.Y;
                Vector3 point = origin + direction * next;
                if (point.Y <= relief.Height(FieldLocal(point)))
                {
                    for (int refinement = 0; refinement < 8; refinement++)
                    {
                        float mid = (previous + next) * 0.5f;
                        point = origin + direction * mid;
                        if (point.Y > relief.Height(FieldLocal(point)))
                        {
                            previous = mid;
                        }
                        else
                        {
                            next = mid;
                        }
                    }
                    return next;
                }
                previous = next;
            }
            return fallbackDistance;
        }
    }

    private float FieldBridgeHit(Vector3 origin, Vector3 direction)
    {
        float nearest = float.PositiveInfinity;
        if (_fieldBridgeSpans.Count == 0)
        {
            return nearest;
        }

        Vector2 atCrown = FieldLocal(origin + direction * ((FieldBridgeDeckHeight + MaxFieldBridgeCrown - origin.Y) / direction.Y));
        Vector2 atBase = FieldLocal(origin + direction * ((FieldBridgeDeckHeight - origin.Y) / direction.Y));
        Rect2 corridor = new Rect2(atCrown, Vector2.Zero).Expand(atBase).Grow(0.001f);
        foreach (FieldBridgeSpan bridge in _fieldBridgeSpans)
        {
            Rect2 span = bridge.Bounds;
            if (!span.Intersects(corridor))
            {
                continue;
            }

            foreach (FieldBridgeSlope section in bridge.Deck)
            {
                float closing = section.Slope * direction.X - direction.Y;
                if (closing > 0.00001f)
                {
                    float distance = (origin.Y - section.Low - (origin.X - section.Left) * section.Slope) / closing;
                    if (distance >= 0f && distance < nearest)
                    {
                        Vector2 hit = FieldLocal(origin + direction * distance);
                        if (hit.X >= section.Left - 0.001f && hit.X <= section.Right + 0.001f
                            && hit.Y >= span.Position.Y && hit.Y < span.End.Y)
                        {
                            nearest = distance;
                        }
                    }
                }
            }
        }
        return nearest;
    }

    private static Vector2 FieldLocal(Vector3 point) => new(point.X, point.Z / DepthScale);

    internal void AddMountainPassScenery(FieldRelief relief, int width)
    {
        AddMountainTrailRail(relief, width);
        AddMountainValleyStream(relief, width);
        AddValleyMist(relief, width);
        AddMountainValleyGroves(relief, width);
        AddMountainRoadsideGroves(relief, width);
        AddMountainPassOutcrops(relief, width);
        AddMountainCairns(relief);

        float valley = relief.ValleySide;
        var darkSteps = new List<Transform3D>();
        var lightSteps = new List<Transform3D>();
        foreach (float x in new[] { 271f, width - 271f })
        {
            float y = relief.TrailY(x);
            Vector2 entrance = new(x, y - valley * 48f);
            Node3D cave = AddFieldCave(entrance, Vector2.Down * valley, "echo_cave",
                TownGround.Hash((int)entrance.X, (int)entrance.Y, 4727));
            cave.Visible = true;
            cave.Scale = new Vector3(1.61f, 1.25f, 1.38f);
            for (int step = 0; step < 7; step++)
            {
                Vector2 foot = new(x, y - valley * (22f + step * 3.7f));
                Vector3 size = new(25f, 1f + step * 0.63f, 6.3f);
                var transform = new Transform3D(Basis.FromScale(size), GroundSpatial(foot, 0.4f + step * 0.31f));
                (step % 2 == 0 ? darkSteps : lightSteps).Add(transform);
            }
        }

        BoxMesh dark = CaveTread("#807783");
        BoxMesh light = CaveTread("#908278");
        AddFieldInstances(dark, darkSteps)!.Name = "MountainDarkSteps";
        AddFieldInstances(light, lightSteps)!.Name = "MountainLightSteps";

        BoxMesh CaveTread(string color)
        {
            var material = (ShaderMaterial)CliffRock(color).SurfaceGetMaterial(0)!.Duplicate();
            material.SetShaderParameter("texture_weight", 0.46f);
            return new BoxMesh { Size = Vector3.One, Material = material };
        }
    }

    private void AddMountainTrailRail(FieldRelief relief, int width)
    {
        const float margin = 54f;
        float reach = width - margin * 2f;
        if (reach <= 0f)
        {
            return;
        }

        float spacing = GameOptions.LowGraphics ? 27f : 21f;
        int spans = Mathf.CeilToInt(reach / spacing);
        var posts = new List<Transform3D>(spans + 1);
        var handrail = new List<Transform3D>(spans);
        Vector3 previous = Vector3.Zero;
        for (int i = 0; i <= spans; i++)
        {
            float x = margin + reach * i / spans;
            float edge = 34f + Mathf.Sin(x * 0.033f) * 2.4f;
            var foot = new Vector2(x, relief.TrailY(x) + relief.ValleySide * edge);
            float top = 7.1f + Mathf.Sin(i * 2.4f) * 0.5f;
            posts.Add(FieldTransform(foot, top * 0.5f - 0.55f,
                new Vector3(2.8f, top + 1.1f, 2.9f), 0.23f + Mathf.Sin(i * 1.7f) * 0.15f));

            Vector3 joint = GroundSpatial(foot, top - 1.8f);
            if (i > 0)
            {
                Vector3 delta = joint - previous;
                Vector3 along = delta.Normalized();
                Vector3 side = along.Cross(Vector3.Up).Normalized();
                Vector3 up = side.Cross(along);
                var beams = new Basis(delta, up * 1.45f, side * 1.35f);
                handrail.Add(new Transform3D(beams, (joint + previous) * 0.5f));
            }
            previous = joint;
        }

        // The beam's first axis is the actual post-to-post vector, including the trail's grade.
        Material postsMaterial = FieldMaterial(new Color("#66564a"));
        Material railsMaterial = (GameOptions.LowGraphics ? null : WeatheredTimber()) ?? FieldMaterial(new Color("#806b56"));
        var postsNode = AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = postsMaterial }, posts);
        var railsNode = AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = railsMaterial }, handrail);
        postsNode!.Name = "MountainTrailPosts";
        railsNode!.Name = "MountainTrailRails";
    }

    private void PresentFieldRelief(Vector2 start, Vector2 end, Vector2 playableSize,
        Material material, FieldRelief relief)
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
        // The height and normal grid stays at full resolution for roads, actors and picking.
        // Channels, volcanic ridges and the bespoke mountain trail retain their own surface subdivisions.
        bool plainGrid = river is null && !relief.MountainPass && relief.TravelBank is null && relief.VolcanicRidge is null;
        List<int>? sampledColumns = plainGrid ? FieldSurfaceSamples(start.X, end.X, playableSize.X, columns) : null;
        List<int>? sampledRows = relief.MountainPass ? MountainSurfaceRows(start.Y, end.Y, rows)
            : plainGrid ? FieldSurfaceSamples(start.Y, end.Y, playableSize.Y, rows) : null;
        int meshColumns = sampledColumns?.Count ?? columns;
        int meshRows = sampledRows?.Count ?? rows;
        var positions = new Vector3[columns * rows];
        bool decimated = meshColumns != columns || meshRows != rows;
        Vector3[] meshPositions = decimated ? new Vector3[meshColumns * meshRows] : positions;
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
            int outputColumn = 0;
            for (int x = 0; x < columns; x++)
            {
                float along = river is null ? Mathf.Lerp(start.X, end.X, x / (columns - 1f)) : ChannelColumn(centre, span, x, across);
                var at = new Vector2(along, across + (relief.MountainPass ? relief.TrailY(along) - MountainTrailRow : 0f));
                int i = y * columns + x;
                Vector3 point = Spatial(at, relief.Height(at));
                positions[i] = point;
                if (!keep || (sampledColumns is not null && x != sampledColumns[outputColumn]))
                {
                    continue;
                }

                int vertex = outputRow * meshColumns + outputColumn++;
                if (decimated)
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
            for (int column = 0; column < meshColumns; column++)
            {
                int x = sampledColumns?[column] ?? column;
                int vertex = row * meshColumns + column;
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

        if (river != null && cover != null && !relief.MountainPass && relief.TravelBank == null)
        {
            PresentRiverGround(material, meshColumns, meshRows, meshPositions, normals, uvs, cover);
            return;
        }

        ArrayMesh mesh = ReliefSurface(material, meshColumns, meshRows, meshPositions, normals, uvs, cover);
        if (relief.MountainPass || relief.TravelBank is not null)
        {
            AddReliefApron(mesh, material, relief, start, end, meshColumns, meshRows, meshPositions, normals, uvs, cover);
        }
        _ground.Mesh = mesh;

        float ChannelColumn(float centre, float span, int column, float y)
        {
            if (column <= westSteps)
            {
                return Mathf.Lerp(start.X, centre - span, column / (float)westSteps);
            }
            int across = column - westSteps;
            if (across <= channelSteps)
            {
                // The bed is wider than the graded lip. Pin the same six
                // intervals per bank to the waterline and the crest instead
                // of straddling a narrow bank with a single steep triangle.
                int band = across - channelSteps / 2;
                if (band == 0) return centre;
                if (across == channelSteps) return centre + span;
                int side = Math.Sign(band);
                float edge = span - FieldRiverChannel.ProfileMargin;
                float run = FieldRiverChannel.BankRun(y, side);
                float radius = Math.Abs(band) switch
                {
                    1 => Mathf.Max(edge * .3f, edge - 6.2f),
                    2 => edge,
                    3 => edge + .25f * run,
                    4 => edge + .75f * run,
                    _ => edge + run,
                };
                return centre + side * radius;
            }
            return Mathf.Lerp(centre + span, end.X, (across - channelSteps) / (float)eastSteps);
        }
    }

    private static void AddReliefApron(ArrayMesh mesh, Material material, FieldRelief relief,
        Vector2 start, Vector2 end, int columns, int rows, Vector3[] inner, Vector3[] innerNormals,
        Vector2[] innerUv, Color[]? innerCover)
    {
        // Continue the same height field with coarse, widening bands. The first band shares the exact terrain edge.
        bool mountain = relief.MountainPass;
        ReadOnlySpan<float> bands = mountain
            ? [0f, 24f, 48f, 74f, 103f, 136f, 174f, 218f, 269f, 329f, 399f, 481f, 577f, 687f, 814f, 960f]
            : [0f, 58f, 145f, 270f, 435f, 680f];
        int rimWidth = 2 * (columns + rows - 2) + 1;
        var edge = new int[rimWidth];
        int cursor = 0;
        for (int x = columns - 1; x >= 0; x--)
        {
            edge[cursor++] = x;
        }
        for (int y = 1; y < rows; y++)
        {
            edge[cursor++] = y * columns;
        }
        for (int x = 1; x < columns; x++)
        {
            edge[cursor++] = (rows - 1) * columns + x;
        }
        for (int y = rows - 2; y >= 0; y--)
        {
            edge[cursor++] = y * columns + columns - 1;
        }

        var positions = new Vector3[bands.Length * rimWidth];
        var normals = new Vector3[positions.Length];
        var uvs = new Vector2[positions.Length];
        var cover = innerCover is null ? null : new Color[positions.Length];
        Vector2 centre = (start + end) * 0.5f;
        Vector2 half = (end - start) * 0.5f;
        for (int col = 0; col < rimWidth; col++)
        {
            int source = edge[col];
            Vector2 point = innerUv[source];
            float across = mountain ? point.Y - relief.TrailY(point.X) + MountainTrailRow : point.Y;
            Vector2 direction = (new Vector2(point.X, across) - centre) / half;
            if (mountain)
            {
                // Stretch the walls around the valley while retaining the sample positions in its floor.
                direction.Y *= Mathf.SmoothStep(254f, half.Y, Mathf.Abs(across - centre.Y));
            }
            positions[col] = inner[source];
            normals[col] = innerNormals[source];
            uvs[col] = point;
            if (cover is not null)
            {
                cover[col] = innerCover![source];
            }

            for (int row = 1; row < bands.Length; row++)
            {
                int index = row * rimWidth + col;
                Vector2 at = new Vector2(point.X, across) + direction * bands[row];
                if (mountain)
                {
                    at.Y += relief.TrailY(at.X) - MountainTrailRow;
                }
                positions[index] = Spatial(at, ApronHeight(at));
                uvs[index] = at;
                float slopeX = ApronHeight(at + Vector2.Right * 7f) - ApronHeight(at - Vector2.Right * 7f);
                float slopeZ = ApronHeight(at + Vector2.Down * 7f) - ApronHeight(at - Vector2.Down * 7f);
                normals[index] = new Vector3(-slopeX, 14f, -slopeZ / DepthScale).Normalized();
                if (cover is not null)
                {
                    cover[index] = new Color(0f, relief.SeasonExposure(at), 0f);
                }
            }
        }
        ReliefSurface(material, rimWidth, bands.Length, positions, normals, uvs, cover, mesh);

        float ApronHeight(Vector2 at)
        {
            float height = relief.Height(at);
            if (mountain)
            {
                return height;
            }

            // Distant alluvial ridges rise outside the rendered road and banks, with no step at the shared edge.
            float distance = at.DistanceTo(at.Clamp(start, end));
            float rise = Mathf.SmoothStep(0f, 345f, distance);
            float roll = 0.57f + 0.30f * Mathf.Sin(at.X * 0.009f + at.Y * 0.005f)
                + 0.13f * Mathf.Sin(at.X * 0.021f - at.Y * 0.013f);
            return height + rise * (29f + 68f * roll * roll);
        }
    }

    private static List<int> FieldSurfaceSamples(float start, float end, float playableEnd, int count)
    {
        // Keep intact the playable surface and the apron around exits and shoreline landings.
        const float apron = 112f;
        const int stride = 3;
        int firstFull = Mathf.Clamp((int)Mathf.Floor((-apron - start) / (end - start) * (count - 1)), 0, count - 1);
        int lastFull = Mathf.Clamp((int)Mathf.Ceil((playableEnd + apron - start) / (end - start) * (count - 1)), 0, count - 1);
        var samples = new List<int>(count);
        for (int i = 0; i < count; i++)
        {
            if (i >= firstFull && i <= lastFull || i % stride == 0 || i == count - 1)
            {
                samples.Add(i);
            }
        }
        return samples;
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

    // A river's dense grid extends far beyond the gate. Let the renderer
    // frustum-cull whole patches in the camera and shadow passes separately.
    // Neighbours share the original vertex rows, including normals and wet
    // banks. No camera-dependent rebuild or terrain simplification.
    private void PresentRiverGround(Material material, int columns, int rows,
        Vector3[] positions, Vector3[] normals, Vector2[] uvs, Color[] cover)
    {
        const int divisions = 4;
        int across = (columns - 1 + divisions - 1) / divisions;
        int along = (rows - 1 + divisions - 1) / divisions;
        Vector3[] points = [], slopes = [];
        Vector2[] coords = [];
        Color[] banks = [];
        for (int x = 0; x < columns - 1; x += across)
        for (int y = 0; y < rows - 1; y += along)
        {
            int width = Math.Min(across + 1, columns - x);
            int height = Math.Min(along + 1, rows - y);
            // ArrayMesh copies the channels on submission. Reuse the
            // scratch space until the shorter strip at the outer edge.
            int size = width * height;
            if (points.Length != size)
            {
                points = new Vector3[size];
                slopes = new Vector3[size];
                coords = new Vector2[size];
                banks = new Color[size];
            }
            for (int row = 0; row < height; row++)
            {
                int source = (y + row) * columns + x;
                int dest = row * width;
                Array.Copy(positions, source, points, dest, width);
                Array.Copy(normals, source, slopes, dest, width);
                Array.Copy(uvs, source, coords, dest, width);
                Array.Copy(cover, source, banks, dest, width);
            }

            var mesh = ReliefSurface(material, width, height, points, slopes, coords, banks);
            // Keep the usual ground shader group for the first view.
            // PresentField removes the remaining pieces with the scenery.
            if (x == 0 && y == 0) _ground.Mesh = mesh;
            else _fortifications.AddChild(new MeshInstance3D { Mesh = mesh });
        }
    }

    private static ArrayMesh ReliefSurface(Material material, int columns, int rows, Vector3[] positions,
        Vector3[] normals, Vector2[] uvs, Color[]? cover, ArrayMesh? target = null)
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

        using var channels = new Godot.Collections.Array();
        channels.Resize((int)Mesh.ArrayType.Max);
        channels[(int)Mesh.ArrayType.Vertex] = positions;
        channels[(int)Mesh.ArrayType.Normal] = normals;
        channels[(int)Mesh.ArrayType.TexUV] = uvs;
        if (cover is not null)
        {
            channels[(int)Mesh.ArrayType.Color] = cover;
        }
        channels[(int)Mesh.ArrayType.Index] = indices;
        ArrayMesh mesh = target ?? new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, channels);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        return mesh;
    }
}
