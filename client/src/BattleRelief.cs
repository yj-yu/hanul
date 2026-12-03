using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>Renders the battlefield relief under the existing sprites and tactical controls.</summary>
public partial class BattleRelief : Node2D
{
    private const float LowPitch = 38f;
    private const float HighPitch = 55f;
    private static readonly float MeshStretch = 1f / Mathf.Sin(Mathf.DegToRad(LowPitch));
    private static readonly float MeshHeightOffset = Mathf.Cos(Mathf.DegToRad(LowPitch));
    private float _groundStretch;
    private float _heightOffset;
    internal bool HighAngle { get; private set; }
    private SubViewport _viewport = null!;
    private Camera3D _camera = null!;
    private MeshInstance3D _terrain = null!;
    private DirectionalLight3D _sun = null!;
    private Godot.Environment _environment = null!;
    private BattleLighting? _lighting;
    private Rect2 _visibleWorld;
    private float[] _groundHeights = Array.Empty<float>();
    private int _groundStride;
    private bool _hasFlowingWater;
    private bool _hasRainPuddles;
    private ulong _waterFrame;
    private ulong _rainFrame;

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

        // Compensate terrain heights in the mesh so every ground vertex keeps its tactical screen position.
        _camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            Current = true,
        };
        _viewport.AddChild(_camera);
        SetPitch(LowPitch);
        _terrain = new MeshInstance3D();
        _viewport.AddChild(_terrain);
        _sun = new DirectionalLight3D();
        _viewport.AddChild(_sun);
        _environment = new Godot.Environment
        {
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
        };
        _viewport.AddChild(new WorldEnvironment { Environment = _environment });
    }

    public void Present(Battlefield field, ShaderMaterial material)
    {
        _terrain.Mesh = BuildMesh(field);
        _terrain.MaterialOverride = material;
        SetTerrainProjection(material);
        _lighting = null;
        _hasFlowingWater = field.Cells.Contains((byte)Ground.Water) || field.Cells.Contains((byte)Ground.Ford);
        _hasRainPuddles = false;
        _waterFrame = ulong.MaxValue;
        _rainFrame = ulong.MaxValue;
        RefreshTerrain();
    }

    internal void ChangeAngle()
    {
        HighAngle = !HighAngle;
        SetPitch(HighAngle ? HighPitch : LowPitch);
        if (_terrain.MaterialOverride is ShaderMaterial material)
        {
            SetTerrainProjection(material);
        }
        _visibleWorld = default;
        RefreshTerrain();
    }

    private void SetTerrainProjection(ShaderMaterial material)
    {
        material.SetShaderParameter("ground_stretch", _groundStretch);
        material.SetShaderParameter("ground_offset", _heightOffset);
        material.SetShaderParameter("normal_depth_scale", MeshStretch / _groundStretch);
    }

    private void SetPitch(float degrees)
    {
        float angle = Mathf.DegToRad(degrees);
        _camera.RotationDegrees = new Vector3(-degrees, 0f, 0f);
        _groundStretch = 1f / Mathf.Sin(angle);
        _heightOffset = Mathf.Cos(angle);
    }

    internal void SetLighting(BattleLighting lighting)
    {
        if (_lighting == lighting || _terrain.MaterialOverride is not ShaderMaterial material)
        {
            return;
        }

        _lighting = lighting;
        _sun.LookAt(-lighting.Direction);
        _sun.LightColor = lighting.Sun;
        _sun.LightEnergy = lighting.Strength;
        _environment.AmbientLightColor = lighting.Sky;
        _environment.AmbientLightEnergy = 0.75f - 0.23f * lighting.Strength;
        material.SetShaderParameter("sun_direction", lighting.Direction);
        material.SetShaderParameter("sun_tint", new Vector3(lighting.Sun.R, lighting.Sun.G, lighting.Sun.B));
        material.SetShaderParameter("sun_strength", lighting.Strength);
        RefreshTerrain();
    }

    internal void WeatherChanged(float wet)
    {
        _hasRainPuddles = wet > 0f;
        RefreshTerrain();
    }

    private void RefreshTerrain()
    {
        // The terrain and scenery share a viewport. Draw it only when the surface or camera changes.
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private void AdvanceSurfaceAnimation()
    {
        if (!_hasFlowingWater && !_hasRainPuddles)
        {
            return;
        }

        // The ground shader advances rain every 200 ms and water every third of a second.
        ulong elapsed = Time.GetTicksMsec();
        var material = (ShaderMaterial)_terrain.MaterialOverride!;
        ulong waterFrame = elapsed * 3 / 1000;
        if (_hasFlowingWater && waterFrame != _waterFrame)
        {
            _waterFrame = waterFrame;
            material.SetShaderParameter("water_frame", (float)waterFrame);
            RefreshTerrain();
        }

        ulong rainFrame = elapsed / 200;
        if (_hasRainPuddles && rainFrame != _rainFrame)
        {
            _rainFrame = rainFrame;
            material.SetShaderParameter("rain_frame", (float)rainFrame);
            RefreshTerrain();
        }
    }

    public void Follow(Camera2D camera)
    {
        if (_terrain.Mesh is null)
        {
            return;
        }

        AdvanceSurfaceAnimation();
        camera.ForceUpdateScroll();
        Viewport view = GetViewport();
        Rect2 screen = view.GetVisibleRect();
        Transform2D inverse = GetGlobalTransformWithCanvas().AffineInverse();
        Vector2 origin = inverse * screen.Position;
        Vector2 size = inverse * screen.End - origin;
        var visibleWorld = new Rect2(origin, size);
        if (_visibleWorld == visibleWorld)
        {
            return;
        }

        _visibleWorld = visibleWorld;
        _viewport.Size = new Vector2I(Mathf.RoundToInt(screen.Size.X), Mathf.RoundToInt(screen.Size.Y));
        Vector2 centre = _visibleWorld.GetCenter();
        float distance = Mathf.Max(180f, size.Y * 1.35f);
        _camera.Far = distance + size.Y + 250f;
        _camera.Position = GroundPosition(centre, 0f) + _camera.Basis.Z * distance;
        _camera.Size = size.Y;
        RefreshTerrain();
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_visibleWorld.HasArea())
        {
            DrawTextureRect(_viewport.GetTexture(), _visibleWorld, false);
        }
    }

    private ArrayMesh BuildMesh(Battlefield field)
    {
        int stride = field.Size + 1;
        var heights = new float[stride * stride];
        float[]? cliffs = field.HasCliffs ? new float[heights.Length] : null;
        float slopeHeight = field.Terrain switch
        {
            Terrain.Mountain => 8.5f,
            Terrain.Hills => 5.8f,
            _ => 3.2f,
        };
        for (int y = 0; y < stride; y++)
        {
            for (int x = 0; x < stride; x++)
            {
                int hills = 0;
                for (int dy = -1; dy <= 0; dy++)
                {
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        int cellX = x + dx;
                        int cellY = y + dy;
                        if (cellX >= 0 && cellX < field.Size && cellY >= 0 && cellY < field.Size
                            && field.At(cellX, cellY) is Ground.Hill or Ground.Cliff)
                        {
                            hills++;
                            if (cliffs is not null && field.At(cellX, cellY) == Ground.Cliff)
                            {
                                cliffs[y * stride + x] += 16.5f;
                            }
                        }
                    }
                }
                heights[y * stride + x] = hills * slopeHeight;
            }
        }

        if (field.Size < BattleSetup.GrandFieldSize && field.Terrain is Terrain.Hills or Terrain.Mountain)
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
                // The shallow angle bounds both views. The vertex shader reprojects this mesh using its ground UVs.
                positions[sample] = new Vector3(at.X, height, (at.Y + MeshHeightOffset * height) * MeshStretch);
                normals[sample] = new Vector3(-dx, 2f * tile, -dz / MeshStretch).Normalized();
                uv[sample] = at;
            }
        }

        var indices = new int[field.Size * field.Size * 6];
        int vertex = 0;
        for (int y = 0; y < field.Size; y++)
        {
            for (int x = 0; x < field.Size; x++)
            {
                int top = y * stride + x;
                int bottom = top + stride;
                indices[vertex++] = top;
                indices[vertex++] = top + 1;
                indices[vertex++] = bottom;
                indices[vertex++] = top + 1;
                indices[vertex++] = bottom + 1;
                indices[vertex++] = bottom;
            }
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

    private Vector3 GroundPosition(Vector2 at, float height) =>
        new(at.X, height, (at.Y + _heightOffset * height) * _groundStretch);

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
