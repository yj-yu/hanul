using Godot;
using Hanul.Sim.Battle;

namespace Hanul.Client;

/// <summary>Renders the battlefield relief under the existing sprites and tactical controls.</summary>
public partial class BattleRelief : Node2D
{
    private SubViewport _viewport = null!;
    private Camera3D _camera = null!;
    private MeshInstance3D _terrain = null!;
    private Rect2 _visibleWorld;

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

        // Straight down: an orthographic ray retains the same ground coordinates at every height.
        _camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            RotationDegrees = new Vector3(-90f, 0f, 0f),
            Current = true,
        };
        _viewport.AddChild(_camera);
        _terrain = new MeshInstance3D();
        _viewport.AddChild(_terrain);
    }

    public void Present(Battlefield field, ShaderMaterial material)
    {
        _terrain.Mesh = BuildMesh(field);
        _terrain.MaterialOverride = material;
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
    }

    public void Follow(Camera2D camera)
    {
        if (_terrain.Mesh is null)
        {
            return;
        }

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
        _camera.Position = new Vector3(centre.X, 48f, centre.Y);
        _camera.Size = size.Y;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_visibleWorld.HasArea())
        {
            DrawTextureRect(_viewport.GetTexture(), _visibleWorld, false);
        }
    }

    private static ArrayMesh BuildMesh(Battlefield field)
    {
        int stride = field.Size + 1;
        var heights = new float[stride * stride];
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
                            && field.At(cellX, cellY) == Ground.Hill)
                        {
                            hills++;
                        }
                    }
                }
                heights[y * stride + x] = hills * 2f;
            }
        }

        var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        const float tile = BattleScene.PixelsPerTile;
        for (int y = 0; y < stride; y++)
        {
            for (int x = 0; x < stride; x++)
            {
                float dx = heights[y * stride + Math.Min(x + 1, field.Size)] - heights[y * stride + Math.Max(x - 1, 0)];
                float dz = heights[Math.Min(y + 1, field.Size) * stride + x] - heights[Math.Max(y - 1, 0) * stride + x];
                mesh.SetNormal(new Vector3(-dx, 2f * tile, -dz).Normalized());
                mesh.AddVertex(new Vector3(x * tile, heights[y * stride + x], y * tile));
            }
        }

        for (int y = 0; y < field.Size; y++)
        {
            for (int x = 0; x < field.Size; x++)
            {
                int top = y * stride + x;
                int bottom = top + stride;
                mesh.AddIndex(top);
                mesh.AddIndex(top + 1);
                mesh.AddIndex(bottom);
                mesh.AddIndex(top + 1);
                mesh.AddIndex(bottom + 1);
                mesh.AddIndex(bottom);
            }
        }

        return mesh.Commit();
    }
}
