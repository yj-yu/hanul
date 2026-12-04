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

    public void Present(Battlefield field, ShaderMaterial material)
    {
        _terrainLook = field.Terrain;
        ResetTroopCover(field.Size);
        _terrain.Mesh = BuildMesh(field);
        float extent = field.Size * BattleScene.PixelsPerTile * 3.5f;
        _terrain.CustomAabb = new Aabb(new Vector3(-extent, _minGroundHeight - 1f, -extent),
            new Vector3(extent * 2f, _maxGroundHeight - _minGroundHeight + 2f, extent * 2f));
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
        SetProjectedSun(material, lighting.Direction);
        _sun.LightColor = lighting.Sun;
        _sun.LightEnergy = lighting.Strength;
        SetHamletShadowStrength(lighting);
        _environment.AmbientLightColor = lighting.Sky;
        _environment.FogLightColor = lighting.Sky.Lerp(DistanceHaze(_terrainLook), 0.72f);
        _environment.AmbientLightEnergy = 0.75f - 0.23f * lighting.Strength;
        material.SetShaderParameter("sun_tint", new Vector3(lighting.Sun.R, lighting.Sun.G, lighting.Sun.B));
        material.SetShaderParameter("sun_strength", lighting.Strength);
        RefreshTerrain();
    }

    internal static Color DistanceHaze(Terrain terrain) => terrain switch
    {
        Terrain.Mountain => new Color(0.52f, 0.60f, 0.69f),
        Terrain.Forest => new Color(0.48f, 0.57f, 0.50f),
        Terrain.Coast => new Color(0.53f, 0.65f, 0.72f),
        _ => new Color(0.57f, 0.65f, 0.69f),
    };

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
        float[]? cliffs = field.HasCliffs ? new float[heights.Length] : null;
        float slopeHeight = field.Terrain switch
        {
            Terrain.Mountain => 20f,
            Terrain.Hills => 12f,
            _ => 6f,
        };
        for (int y = 0; y < stride; y++)
        {
            for (int x = 0; x < stride; x++)
            {
                int hills = 0;
                int water = 0;
                int ford = 0;
                for (int dy = -1; dy <= 0; dy++)
                {
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        int cellX = x + dx;
                        int cellY = y + dy;
                        if ((uint)cellX >= field.Size || (uint)cellY >= field.Size)
                        {
                            continue;
                        }
                        Ground ground = field.At(cellX, cellY);
                        switch (ground)
                        {
                            case Ground.Hill:
                                hills++;
                                break;
                            case Ground.Cliff:
                                hills++;
                                cliffs![y * stride + x] += 20f;
                                break;
                            case Ground.Water:
                                water++;
                                break;
                            case Ground.Ford:
                                ford++;
                                break;
                        }
                    }
                }
                // A level river channel has shaped banks and shallower ramps where units cross.
                heights[y * stride + x] = hills * slopeHeight - Math.Min(3, water) * 6f - ford * 1.7f;
            }
        }

        if (field.Terrain is Terrain.Hills or Terrain.Mountain)
        {
            SoftenRidges(heights, stride, field.Terrain == Terrain.Mountain);
        }

        if (cliffs is not null)
        {
            for (int i = 0; i < heights.Length; i++)
            {
                heights[i] += cliffs[i];
            }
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

        if (field.Terrain == Terrain.Coast)
        {
            ExtendCoastalWater(field, heights, ref positions, ref normals, ref uv, ref indices);
        }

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

    private static void ExtendCoastalWater(Battlefield field, float[] heights, ref Vector3[] positions,
        ref Vector3[] normals, ref Vector2[] uv, ref int[] indices)
    {
        int middle = field.Size / 2;
        int edge = field.At(middle, 0) == Ground.Water ? 0 : field.Size - 1;
        for (int x = 0; x < field.Size; x++)
        {
            if (field.At(x, edge) != Ground.Water)
            {
                return;
            }
        }

        // The simulation ends at the map edge. The rendered ocean continues on the same material.
        float extent = field.Size * BattleScene.PixelsPerTile;
        float boundary = edge == 0 ? 0f : extent;
        float outer = boundary + (edge == 0 ? -extent * 1.7f : extent * 1.7f);
        float height = heights[(edge == 0 ? 0 : field.Size) * (field.Size + 1) + middle];
        float north = Mathf.Min(boundary, outer), south = Mathf.Max(boundary, outer);
        int first = positions.Length;
        int next = indices.Length;
        Array.Resize(ref positions, first + 4);
        Array.Resize(ref normals, first + 4);
        Array.Resize(ref uv, first + 4);
        Array.Resize(ref indices, next + 6);
        uv[first] = new Vector2(-extent, north);
        uv[first + 1] = new Vector2(extent * 2f, north);
        uv[first + 2] = new Vector2(-extent, south);
        uv[first + 3] = new Vector2(extent * 2f, south);
        for (int i = first; i < first + 4; i++)
        {
            positions[i] = RestGroundPosition(uv[i], height);
            normals[i] = Vector3.Up;
        }
        indices[next] = first;
        indices[next + 1] = first + 1;
        indices[next + 2] = first + 2;
        indices[next + 3] = first + 1;
        indices[next + 4] = first + 3;
        indices[next + 5] = first + 2;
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

    private static void SoftenRidges(float[] heights, int stride, bool highland)
    {
        // A separable five-tap filter makes the slope climb across several tiles. Broad stone ribs break up flat crests.
        var horizontal = new float[heights.Length];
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
                float rib = Mathf.Sin(x * 0.23f + y * 0.15f) * (highland ? 0.16f : 0.09f);
                heights[row + x] = slope * (1f + rib);
            }
        }
    }

    private float HeightAt(Vector2 at)
    {
        if (_groundStride < 2)
        {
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
        return a + b <= 1f
            ? topLeft + (topRight - topLeft) * a + (bottomLeft - topLeft) * b
            : bottomRight + (bottomLeft - bottomRight) * (1f - a) + (topRight - bottomRight) * (1f - b);
    }
}
