using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>Renders the battlefield relief under the existing sprites and tactical controls.</summary>
public partial class BattleRelief : Node2D
{
    private SubViewport _viewport = null!;
    private Camera3D _camera = null!;
    private MeshInstance3D _terrain = null!;
    private DirectionalLight3D _sun = null!;
    private Godot.Environment _environment = null!;
    private BattleLighting? _lighting;
    private Terrain _terrainLook;
    private Rect2 _visibleWorld;
    private Vector2I _renderSize;
    private int _renderDensity = 1;
    private Viewport.Msaa _geometryAA;
    private float[] _groundHeights = Array.Empty<float>();
    private int _groundStride;
    private float _minGroundHeight;
    private float _maxGroundHeight;
    private float _terrainHorizontalReach;
    private const float TerrainApronReach = 3.65f;
    private const float ApronReliefLimit = 72f;
    internal float ReliefMargin => Mathf.Max(-_minGroundHeight, _maxGroundHeight);

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        _viewport = new SubViewport
        {
            OwnWorld3D = true,
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        AddChild(_viewport);

        // High tactical views use a constant scale. Low angles switch to a perspective lens.
        _camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            Current = true,
        };
        _viewport.AddChild(_camera);
        _terrain = new MeshInstance3D();
        _viewport.AddChild(_terrain);
        _sun = new DirectionalLight3D();
        _viewport.AddChild(_sun);
        _environment = new Godot.Environment
        {
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            FogMode = Godot.Environment.FogModeEnum.Depth,
            FogSkyAffect = 0f,
        };
        _viewport.AddChild(new WorldEnvironment { Environment = _environment });
        SetView(DefaultPitch, 0f);
    }

    private int _bearerCount;
    private readonly Vector4[] _litGround = new Vector4[BattleLights.MaxBearers];

    internal void LightGround(Vector4[] bearers, int count)
    {
        if ((count == 0 && _bearerCount == 0) || _terrain.MaterialOverride is not ShaderMaterial material) return;
        if (count != _bearerCount) material.SetShaderParameter("bearer_count", count);
        else if (bearers.AsSpan(0, count).SequenceEqual(_litGround.AsSpan(0, count))) return;
        if (count > 0)
        {
            Array.Copy(bearers, _litGround, count);
            material.SetShaderParameter("bearers", _litGround);
        }
        _bearerCount = count;
        RefreshTerrain();
    }

    public void Present(Battlefield field, ShaderMaterial material)
    {
        if (_bearerCount != 0) material.SetShaderParameter("bearer_count", 0);
        _bearerCount = 0;
        _terrainLook = field.Terrain;
        if (_grainCart is { } previous)
        {
            material.SetShaderParameter("cart_bed", Vector4.Zero);
            RemoveGroundedRoot(previous.Root.GetParent<Node3D>());
            _grainCart = null;
        }
        ResetTroopCover(field.Size);
        _terrain.Mesh = BuildMesh(field);
        _terrainHorizontalReach = field.Size * BattleScene.PixelsPerTile * TerrainApronReach;
        UpdateTerrainBounds();
        _terrain.MaterialOverride = material;
        material.SetShaderParameter("mesh_stretch", MeshStretch);
        SetTerrainProjection(material);
        _lighting = null;
        RefreshTerrain();
    }

    internal void SetLighting(BattleLighting lighting)
    {
        if (_lighting == lighting || _terrain.MaterialOverride is not ShaderMaterial material)
        {
            return;
        }

        _lighting = lighting;
        _troopLight = Colors.White.Lerp(lighting.Sky.Lerp(lighting.Sun, lighting.Strength), 0.42f);
        SetProjectedSun(material, lighting.Direction);
        _sun.LightColor = lighting.Sun;
        _sun.LightEnergy = lighting.Strength;
        SetHamletShadowStrength(lighting);
        _environment.AmbientLightColor = lighting.Sky;
        Color distanceAir = lighting.DistanceAir(_terrainLook);
        _environment.FogLightColor = distanceAir;
        material.SetShaderParameter("distance_air", distanceAir);
        SetDistanceFog();
        _environment.AmbientLightEnergy = 0.75f - 0.23f * lighting.Strength;
        material.SetShaderParameter("sun_tint", new Vector3(lighting.Sun.R, lighting.Sun.G, lighting.Sun.B));
        material.SetShaderParameter("sun_strength", lighting.Strength);
        material.SetShaderParameter("moonlight", lighting.Moonlight);
        material.SetShaderParameter("ground_night", lighting.Night);
        RefreshTerrain();
    }

    internal void RefreshTerrain()
    {
        // The terrain and scenery share a viewport. Draw it only when the surface or camera changes.
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    public void Follow(Camera2D camera, int soldierCount)
    {
        if (_terrain.Mesh is null)
        {
            return;
        }

        camera.ForceUpdateScroll();
        Viewport view = GetViewport();
        Rect2 screen = view.GetVisibleRect();
        Transform2D inverse = GetGlobalTransformWithCanvas().AffineInverse();
        Vector2 centre = inverse * screen.GetCenter();
        Vector2 size = screen.Size / camera.Zoom;
        var visibleWorld = new Rect2(centre - size * 0.5f, size);
        // Keep the grand-battle fill rate at its existing cost. The camera and command coordinates stay logical.
        bool standardField = _groundStride <= BattleSetup.GrandFieldSize && soldierCount <= 4000;
        int density = standardField ? GameOptions.SpatialRenderDensity : 1;
        Viewport.Msaa aa = standardField && GameOptions.Graphics == GameOptions.GraphicsMode.Balanced
            ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled;
        if (_visibleWorld == visibleWorld && _renderDensity == density && _geometryAA == aa)
        {
            return;
        }

        _visibleWorld = visibleWorld;
        _projectionCentre = centre;
        if (_renderDensity != density)
        {
            _renderDensity = density;
            TextureFilter = density > 1 ? TextureFilterEnum.Linear : TextureFilterEnum.Nearest;
        }
        if (_geometryAA != aa)
        {
            _geometryAA = aa;
            _viewport.Msaa3D = aa;
        }
        var pixels = new Vector2I(Mathf.RoundToInt(screen.Size.X * density), Mathf.RoundToInt(screen.Size.Y * density));
        if (_renderSize != pixels)
        {
            _renderSize = pixels;
            _viewport.Size = pixels;
        }
        PlaceTerrainCamera(centre, size.Y);
        RefreshTerrain();
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_visibleWorld.HasArea())
        {
            DrawSetTransform(_visibleWorld.GetCenter(), Mathf.DegToRad(_yaw), Vector2.One);
            DrawTextureRect(_viewport.GetTexture(), new Rect2(-_visibleWorld.Size * 0.5f, _visibleWorld.Size), false);
        }
    }

    private ArrayMesh BuildMesh(Battlefield field)
    {
        int stride = field.Size + 1;
        var heights = new float[stride * stride];
        // The simulation uses tile categories. The picture needs one surface through all of
        // them: a cliff and a hill must not both contribute their full rise at the same vertex.
        float hill = field.Terrain switch
        {
            Terrain.Mountain => 25f,
            Terrain.Hills => 19f,
            _ => 12f,
        };
        bool highland = field.Terrain is Terrain.Hills or Terrain.Mountain || field.HasCliffs;
        var stream = highland ? new bool[heights.Length] : null;
        for (int y = 0; y < stride; y++)
        {
            for (int x = 0; x < stride; x++)
            {
                float sum = 0f;
                bool channel = false;
                for (int dy = -1; dy <= 0; dy++)
                {
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        Ground ground = field.At(Math.Clamp(x + dx, 0, field.Size - 1),
                            Math.Clamp(y + dy, 0, field.Size - 1));
                        sum += ground switch
                        {
                            Ground.Hill => hill,
                            Ground.Cliff => hill + 9f,
                            _ => 0f,
                        };
                        channel |= ground is Ground.Water or Ground.Ford;
                    }
                }
                int i = y * stride + x;
                if (stream != null) stream[i] = channel;
                heights[i] = channel ? -2.5f : sum * 0.25f;
            }
        }
        if (stream != null)
        {
            // Erode both shoulders first, then cut a level channel and limit the uphill
            // grade. Feeding the river into the ridge filter used to lift the water itself.
            var scratch = new float[heights.Length];
            SoftenRidges(heights, scratch, stride);
            SoftenRidges(heights, scratch, stride);
            for (int i = 0; i < heights.Length; i++)
            {
                if (stream[i]) heights[i] = -2.5f;
            }
            LimitGrade(heights, stride);
        }

        _minGroundHeight = 0f;
        _maxGroundHeight = 0f;
        var positions = new Vector3[heights.Length];
        var normals = new Vector3[heights.Length];
        var uv = new Vector2[heights.Length];
        const float tile = BattleScene.PixelsPerTile;
        for (int y = 0; y < stride; y++)
        {
            int row = y * stride;
            int previous = Math.Max(y - 1, 0) * stride;
            int next = Math.Min(y + 1, field.Size) * stride;
            for (int x = 0; x < stride; x++)
            {
                int sample = row + x;
                float dx = heights[row + Math.Min(x + 1, field.Size)] - heights[row + Math.Max(x - 1, 0)];
                float dz = heights[next + x] - heights[previous + x];
                var at = new Vector2(x * tile, y * tile);
                float height = heights[sample];
                _minGroundHeight = Math.Min(_minGroundHeight, height);
                _maxGroundHeight = Math.Max(_maxGroundHeight, height);
                if (Mathf.Abs(dx) > 2f || Mathf.Abs(dz) > 2f)
                {
                    RegisterReliefCover(at);
                }
                // UV carries the original ground coordinates used by the vertex shader.
                positions[sample] = RestGroundPosition(at, height);
                normals[sample] = new Vector3(-dx, 2f * tile, -dz / MeshStretch).Normalized();
                uv[sample] = at;
            }
        }

        bool mergeFlatRows = field.Size >= BattleSetup.GrandFieldSize;
        int indexCount = mergeFlatRows
            ? WriteTerrainIndices(field.Size, positions, normals, mergeFlatRows, Span<int>.Empty)
            : field.Size * field.Size * 6;
        var indices = new int[indexCount];
        WriteTerrainIndices(field.Size, positions, normals, mergeFlatRows, indices);
        if (mergeFlatRows)
        {
            CompactTerrainVertices(indices, ref positions, ref normals, ref uv);
        }

        ExtendTerrainApron(field, heights, ref positions, ref normals, ref uv, ref indices);

        var channels = new Godot.Collections.Array();
        channels.Resize((int)Mesh.ArrayType.Max);
        channels[(int)Mesh.ArrayType.Vertex] = positions;
        channels[(int)Mesh.ArrayType.Normal] = normals;
        channels[(int)Mesh.ArrayType.TexUV] = uv;
        channels[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, channels);
        _groundHeights = heights;
        _groundStride = stride;
        return mesh;
    }

    private static void ExtendTerrainApron(Battlefield field, float[] heights, ref Vector3[] positions,
        ref Vector3[] normals, ref Vector2[] uv, ref int[] indices)
    {
        // The first two rings share the full shoreline and elevation profile. Farther rings use
        // one sample per four border tiles, with a stitched transition to keep the mesh watertight.
        ReadOnlySpan<float> bands = [0f, 0.06f, 0.16f, 0.35f, 0.64f, 1.05f, 1.55f];
        const int farStep = 4;
        const int fullBands = 2;
        int size = field.Size;
        int stride = size + 1;
        int nearCount = 4 * size;
        int farSide = (size + farStep - 1) / farStep;
        int farCount = 4 * farSide;
        float extent = size * BattleScene.PixelsPerTile;
        int first = positions.Length;
        int next = indices.Length;
        int firstFar = first + fullBands * nearCount;
        int farBands = bands.Length - fullBands;
        int vertices = firstFar + farCount * farBands;
        float relief = field.Terrain switch
        {
            Terrain.Mountain => ApronReliefLimit,
            Terrain.Hills => 54f,
            Terrain.Forest or Terrain.Jungle => 60f,
            Terrain.Coast => 47f,
            _ => 33f,
        };
        Array.Resize(ref positions, vertices);
        Array.Resize(ref normals, vertices);
        Array.Resize(ref uv, vertices);
        int triangles = 2 * nearCount + nearCount + farCount + 2 * farCount * (farBands - 1);
        Array.Resize(ref indices, next + triangles * 3);
        for (int band = 0; band < bands.Length; band++)
        {
            bool fine = band < fullBands;
            int sideCount = fine ? size : farSide;
            int ring = fine ? first + band * nearCount : firstFar + (band - fullBands) * farCount;
            float spread = bands[band];
            float heightBlend = Mathf.SmoothStep(0.0f, 0.20f, spread);
            float ridgeWeight = Mathf.SmoothStep(0.07f, 0.38f, spread) * (1f - Mathf.SmoothStep(0.85f, 1.38f, spread));
            float normalBlend = Mathf.SmoothStep(0f, 0.16f, spread);
            for (int i = 0; i < sideCount * 4; i++)
            {
                int along = i % sideCount * (fine ? 1 : farStep);
                (int x, int y) = (i / sideCount) switch
                {
                    0 => (size - along, 0),
                    1 => (0, along),
                    2 => (along, size),
                    _ => (size, size - along),
                };
                int index = ring + i;
                var point = new Vector2(x, y) * BattleScene.PixelsPerTile;
                Vector2 at = point + (point * 2f - Vector2.One * extent) * spread;
                float boundary = heights[y * stride + x];
                float height = Mathf.Lerp(boundary, Mathf.Min(0f, boundary), heightBlend);
                if (ridgeWeight > 0f)
                {
                    Vector2 p = at / extent;
                    float ridge = Mathf.Sin(p.X * 8.1f + p.Y * 4.5f) * Mathf.Cos(p.Y * 5.7f - p.X * 3.4f);
                    height += relief * Mathf.SmoothStep(-7f, 0f, boundary)
                        * (0.32f + 0.68f * Mathf.Max(0f, ridge)) * ridgeWeight;
                }

                Vector3 normal = Vector3.Up;
                if (normalBlend < 1f)
                {
                    float dx = heights[y * stride + Math.Min(x + 1, size)] - heights[y * stride + Math.Max(x - 1, 0)];
                    float dz = heights[Math.Min(y + 1, size) * stride + x] - heights[Math.Max(y - 1, 0) * stride + x];
                    var edgeNormal = new Vector3(-dx, 2f * BattleScene.PixelsPerTile, -dz / MeshStretch).Normalized();
                    normal = edgeNormal.Lerp(Vector3.Up, normalBlend).Normalized();
                }

                positions[index] = RestGroundPosition(at, height);
                normals[index] = normal;
                uv[index] = at;
            }
        }

        // Use the same winding on both regular strips and the fan where their sample counts differ.
        int[] trianglesOut = indices;
        JoinRings(first, first + nearCount, nearCount);
        for (int i = 0; i < farCount; i++)
        {
            int side = i / farSide;
            int along = i % farSide * farStep;
            int nearStart = side * size + along;
            int nearEnd = side * size + Math.Min(along + farStep, size);
            int inner = first + nearCount;
            int outer = firstFar + i;
            for (int j = nearStart; j < nearEnd; j++)
            {
                Triangle(inner + j, inner + (j + 1) % nearCount, outer);
            }
            Triangle(inner + nearEnd % nearCount, firstFar + (i + 1) % farCount, outer);
        }
        for (int band = 1; band < farBands; band++)
        {
            int outer = firstFar + band * farCount;
            JoinRings(outer - farCount, outer, farCount);
        }

        void JoinRings(int inner, int outer, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int neighbour = (i + 1) % count;
                Triangle(inner + i, inner + neighbour, outer + i);
                Triangle(inner + neighbour, outer + neighbour, outer + i);
            }
        }

        void Triangle(int a, int b, int c)
        {
            trianglesOut[next++] = a;
            trianglesOut[next++] = b;
            trianglesOut[next++] = c;
        }
    }

    private static int WriteTerrainIndices(int size, Vector3[] positions, Vector3[] normals, bool mergeFlatRows, Span<int> indices)
    {
        int stride = size + 1;
        int index = 0;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size;)
            {
                int top = y * stride + x;
                int bottom = top + stride;
                int width = 1;
                // A flat strip has the same interpolated world UV and light normal as the original tiles.
                if (mergeFlatRows)
                {
                    float height = positions[top].Y;
                    if (FlatVertex(top, height) && FlatVertex(bottom, height)
                        && FlatVertex(top + 1, height) && FlatVertex(bottom + 1, height))
                    {
                        while (x + width < size && FlatVertex(top + width + 1, height) && FlatVertex(bottom + width + 1, height))
                        {
                            width++;
                        }
                    }
                }

                if (!indices.IsEmpty)
                {
                    indices[index] = top;
                    indices[index + 1] = top + width;
                    indices[index + 2] = bottom;
                    indices[index + 3] = top + width;
                    indices[index + 4] = bottom + width;
                    indices[index + 5] = bottom;
                }
                index += 6;
                x += width;
            }
        }

        return index;

        bool FlatVertex(int at, float height) => positions[at].Y == height && normals[at] == Vector3.Up;
    }

    private static void CompactTerrainVertices(int[] indices, ref Vector3[] positions, ref Vector3[] normals, ref Vector2[] uv)
    {
        var remap = new int[positions.Length];
        foreach (int vertex in indices)
        {
            remap[vertex] = 1;
        }

        int count = 0;
        for (int source = 0; source < remap.Length; source++)
        {
            if (remap[source] == 0)
            {
                continue;
            }

            remap[source] = count;
            positions[count] = positions[source];
            normals[count] = normals[source];
            uv[count] = uv[source];
            count++;
        }

        for (int i = 0; i < indices.Length; i++)
        {
            indices[i] = remap[indices[i]];
        }

        Array.Resize(ref positions, count);
        Array.Resize(ref normals, count);
        Array.Resize(ref uv, count);
    }

    private static void LimitGrade(float[] heights, int stride)
    {
        // A separable distance transform. Each grid edge rises at most 3.6 per 16px,
        // even where a blocked tile neighbours a ford. The mesh, feet and mouse
        // picking all sample this same grid. No work is added to subsequent frames.
        const float rise = BattleScene.PixelsPerTile * 0.225f;
        for (int y = 0; y < stride; y++)
        {
            int start = y * stride, end = start + stride - 1;
            for (int i = start + 1; i <= end; i++) heights[i] = Math.Min(heights[i], heights[i - 1] + rise);
            for (int i = end - 1; i >= start; i--) heights[i] = Math.Min(heights[i], heights[i + 1] + rise);
        }
        for (int i = stride; i < heights.Length; i++) heights[i] = Math.Min(heights[i], heights[i - stride] + rise);
        for (int i = heights.Length - stride - 1; i >= 0; i--) heights[i] = Math.Min(heights[i], heights[i + stride] + rise);
    }

    private static void SoftenRidges(float[] heights, float[] horizontal, int stride)
    {
        const float weight = 1f / 9f;
        for (int y = 0; y < stride; y++)
        {
            int row = y * stride;
            for (int x = 0; x < stride; x++)
            {
                horizontal[row + x] = (heights[row + Math.Max(x - 2, 0)] + 2f * heights[row + Math.Max(x - 1, 0)]
                    + 3f * heights[row + x] + 2f * heights[row + Math.Min(x + 1, stride - 1)]
                    + heights[row + Math.Min(x + 2, stride - 1)]) * weight;
            }
        }

        for (int y = 0; y < stride; y++)
        {
            int north = Math.Max(y - 2, 0) * stride;
            int above = Math.Max(y - 1, 0) * stride;
            int row = y * stride;
            int below = Math.Min(y + 1, stride - 1) * stride;
            int south = Math.Min(y + 2, stride - 1) * stride;
            for (int x = 0; x < stride; x++)
            {
                float slope = (horizontal[north + x] + 2f * horizontal[above + x] + 3f * horizontal[row + x]
                    + 2f * horizontal[below + x] + horizontal[south + x]) * weight;
                heights[row + x] = slope;
            }
        }
    }

    private float HeightAt(Vector2 at) => HeightAt(at, out _);

    // Height change per tile along the map axes, on this exact triangle.
    // Small contact marks can follow it without four more ground samples.
    private float HeightAt(Vector2 at, out Vector2 tileRise)
    {
        if (_groundStride < 2)
        {
            tileRise = Vector2.Zero;
            return 0f;
        }
        Vector2 p = (at / BattleScene.PixelsPerTile).Clamp(Vector2.Zero, Vector2.One * (_groundStride - 1));
        int x = Math.Min(Mathf.FloorToInt(p.X), _groundStride - 2);
        int y = Math.Min(Mathf.FloorToInt(p.Y), _groundStride - 2);
        int row = y * _groundStride + x;
        float a = p.X - x;
        float b = p.Y - y;
        float topLeft = _groundHeights[row];
        float topRight = _groundHeights[row + 1];
        float bottomLeft = _groundHeights[row + _groundStride];
        float bottomRight = _groundHeights[row + _groundStride + 1];
        // Same diagonal as the indexed render mesh.
        if (a + b <= 1f)
        {
            tileRise = new(topRight - topLeft, bottomLeft - topLeft);
            return topLeft + tileRise.X * a + tileRise.Y * b;
        }
        tileRise = new(bottomRight - bottomLeft, bottomRight - topRight);
        return bottomRight - tileRise.X * (1f - a) - tileRise.Y * (1f - b);
    }
}
