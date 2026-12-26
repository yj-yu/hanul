using Godot;

namespace Hanul.Client.Campaign;

/// <summary>Perspective set for a field vignette. A painted anchor is a place on
/// the floor, not an elevation. A single camera projects the mesh and the sprites.</summary>
internal sealed class StoryStage
{
    private const float Distance = 530;
    private const float Pitch = 0.49f;
    private readonly SubViewport _view;
    private readonly Camera3D _camera;
    private readonly MeshInstance3D _set = new();
    private int _angle = int.MinValue, _lift;

    public StoryStage(Node owner)
    {
        _view = new SubViewport
        {
            Size = new Vector2I(FieldView.Width, FieldView.Height),
            OwnWorld3D = true, TransparentBg = true, GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        owner.AddChild(_view);
        _camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Perspective,
            KeepAspect = Camera3D.KeepAspectEnum.Height,
            Fov = Mathf.RadToDeg(2 * Mathf.Atan(FieldView.Height / (2 * Distance))),
            Near = 80, Far = 1000, Current = true,
        };
        _view.AddChild(_camera);
        _view.AddChild(_set);
    }

    // Inverse of the neutral camera projection onto y=0. Keep the existing
    // windows, target rings and mouse coordinates in the painted world.
    public static Vector3 Floor(float x, float y)
    {
        float v = y - FieldView.Height / 2f;
        float scale = Distance * Mathf.Sin(Pitch) / (Distance * Mathf.Sin(Pitch) + v * Mathf.Cos(Pitch));
        return new Vector3((x - FieldView.Width / 2f) * scale, 0, v * scale / Mathf.Sin(Pitch));
    }

    public Texture2D Render(Mesh mesh, int angle, int lift = 0)
    {
        if (_angle != angle || _lift != lift || _set.Mesh != mesh)
        {
            _angle = angle;
            _lift = lift;
            _set.Mesh = mesh;
            var basis = Basis.FromEuler(new Vector3(-Pitch, angle * 0.001f, 0));
            _camera.Transform = new Transform3D(basis, basis.Z * Distance + Vector3.Up * lift);
            _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        }
        return _view.GetTexture();
    }

    public Vector2 At(Vector3 point) => _camera.UnprojectPosition(point).Round();
    public float Scale(Vector3 point) => Distance / -(_camera.Transform.AffineInverse() * point).Z;
}
