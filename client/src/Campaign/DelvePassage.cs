using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

// A crossing is local to the current room. Only the existing ExploreSite
// command at the far threshold can change the journey or roll a room.
internal sealed partial class DelvePassage : TextureRect
{
    internal readonly record struct Room(int Site, int Style, int Seed, int Depth, int Count,
        int Wounds, int Silver, int Items, int Risk);

    private const float Door = 82f;
    private readonly SubViewport _view = new()
    {
        OwnWorld3D = true, GuiDisableInput = true, Size = new(FieldView.Width, FieldView.Height),
        RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
    };
    private readonly Camera3D _eye = new() { Fov = 27f, Far = 640f };
    private readonly Sprite3D _actor = new()
    {
        RegionEnabled = true, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
    };
    private readonly MeshInstance3D _shadow = new()
    {
        Mesh = new CylinderMesh
        {
            TopRadius = 4.8f, BottomRadius = 4.8f, Height = .12f, RadialSegments = 12, Rings = 0,
            Material = new StandardMaterial3D
            {
                AlbedoColor = new Color("#100e21b9"), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        },
        Scale = new Vector3(1, 1, .64f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };
    private Node3D? _shell;
    private Room? _room;
    private float _x, _stride, _footfall;
    private float? _target;
    private bool _left, _moving, _waitForRelease;
    private int _hover;
    private bool _canAdvance;
    internal bool CanAdvance
    {
        get => _canAdvance;
        set
        {
            if (_canAdvance == value) return;
            _canAdvance = value;
            if (!value && _hover > 0) Highlight(0);
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        Size = new(FieldView.Width, FieldView.Height);
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(_view);
        _view.AddChild(_eye);
        _view.AddChild(_shadow);
        _view.AddChild(_actor);
        Texture = _view.GetTexture();
        MouseExited += () => Highlight(0);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut) CancelWalk();
    }

    internal void ShowRoom(Room room)
    {
        if (_room == room && Visible) return;
        bool entering = !Visible || _room?.Site != room.Site;
        bool nextRoom = !entering && _room?.Depth != room.Depth;
        bool drivenBack = !entering && !nextRoom && _room is { } old && room.Wounds > old.Wounds;
        Visible = true;
        if (_room != room)
        {
            if (_shell != null)
            {
                _view.RemoveChild(_shell);
                _shell.QueueFree();
            }
            _shell = new Node3D();
            BuildStone(_shell, room.Style, unchecked(room.Seed ^ (room.Site * 7919) ^ (room.Depth * 3779)) & int.MaxValue);
            BuildLanterns(_shell, room.Style, room.Depth, room.Count, room.Wounds, room.Silver, room.Items, room.Risk);
            _view.AddChild(_shell);
            _room = room;
        }
        if (entering || nextRoom || drivenBack)
        {
            CancelWalk();
            Highlight(0);
            // A failed keeper roll leaves the traveller in the same chamber.
            // Step away from that threshold before accepting another advance.
            _x = UiFx.Still ? 0 : drivenBack ? 62f : nextRoom ? -52f : 0f;
            if (_x != 0) _target = 0;
            _left = false;
            _stride = _footfall = 0;
        }
        _moving = true;
        PlaceVisitor();
    }

    internal void Suspend()
    {
        CancelWalk();
        _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        Hide();
    }

    internal bool CancelWalk()
    {
        bool pending = _target.HasValue;
        _target = null;
        _waitForRelease = true;
        if (pending) QueueRedraw();
        return pending;
    }

    private static Vector3 Foot(float x) => new(x, .32f, -x * .1f);
    private Vector2 Project(float x) => _eye.UnprojectPosition(Foot(x));

    private void PlaceVisitor()
    {
        Vector3 at = Foot(_x);
        _shadow.Position = at;
        _actor.Position = at;
        _actor.FlipH = _left;
        float follow = UiFx.Still ? 0 : _x * .14f;
        var focus = new Vector3(follow, -6, 0);
        _eye.Position = focus + new Vector3(follow * .55f, 126.05f, 227.4f);
        _eye.LookAt(focus);
        _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        QueueRedraw();
    }

    // Input is projected through the very camera that draws the bridge.
    private int DoorAt(Vector2 pointer)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            var foot = Project(Door * side);
            if (new Rect2(foot - new Vector2(32, 65), new Vector2(64, 84)).HasPoint(pointer))
                return side;
        }
        return 0;
    }

    private void Highlight(int side)
    {
        if (_hover == side) return;
        _hover = side;
        MouseDefaultCursorShape = side == 0 ? CursorShape.Arrow : CursorShape.PointingHand;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouse mouse || !Visible) return;
        int door = DoorAt(mouse.Position);
        if (door == 1 && !CanAdvance) door = 0;
        Highlight(door);
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) return;
        if (door != 0)
        {
            _target = door * Door;
        }
        else
        {
            Vector3 ray = _eye.ProjectRayNormal(mouse.Position);
            if (ray.Y > -.01f) return;
            var at = _eye.Position + ray * ((.32f - _eye.Position.Y) / ray.Y);
            if (Mathf.Abs(at.Z + at.X * .1f) > 16f || Mathf.Abs(at.X) >= Door) return;
            _target = at.X;
        }
        QueueRedraw();
        AcceptEvent();
    }

    internal int Walk(float delta, float axis, Func<float, bool, (ImageTexture? Sheet, Rect2 Source)> art)
    {
        if (axis == 0) _waitForRelease = false;
        if (_waitForRelease) axis = 0;
        if (axis != 0) _target = null;
        float old = _x;
        float goal = axis == 0 ? _target ?? _x : Mathf.Sign(axis) * Door;
        if (!CanAdvance) goal = Mathf.Min(goal, Door - 12);
        _x = Mathf.MoveToward(_x, goal, Mathf.Min(.18f, delta) * 80f);
        bool step = _x != old;
        if (step)
        {
            _left = _x < old;
            _stride += Mathf.Abs(_x - old);
            if (_stride - _footfall >= 14f)
            {
                _footfall = _stride;
                GameAudio.PlayOneOf("footstep0", 4, -26f, 160, .05f, first: 0);
            }
            PlaceVisitor();
        }
        if (step || _moving || _actor.Texture == null)
        {
            var (sheet, source) = art(_stride, step);
            if (sheet != null && source.Size.Y > 0)
            {
                _actor.Texture = sheet;
                _actor.RegionRect = source;
                _actor.PixelSize = 22f / source.Size.Y;
                _actor.Offset = new(0, source.Size.Y * .5f - 1f);
            }
            _moving = step;
            _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        }
        if (_x == goal)
        {
            bool pointed = _target == goal;
            _target = null;
            if ((pointed || step || axis != 0) && Mathf.Abs(_x) >= Door)
            {
                _waitForRelease = true;
                return Mathf.Sign(_x);
            }
        }
        return 0;
    }

    public override void _Draw()
    {
        if (_room == null) return;
        DrawRect(new Rect2(0, 0, Size.X, 33), new Color("#0b1321e5"));
        DrawRect(new Rect2(0, 157, Size.X, Size.Y - 157), new Color("#0b1321ed"));
        DrawLine(new(0, 157), new(Size.X, 157), new Color("#8f7244"));
        Mark(-1, "2", new Color("#ffcf7e"));
        if (CanAdvance) Mark(1, "1", new Color("#94efda"));
    }

    private void Mark(int side, string key, Color colour)
    {
        var at = (Project(side * Door) + Vector2.Down * 10).Round();
        bool active = _hover == side || _target == side * Door;
        var ink = new Color("#0c1322");
        DrawRect(new Rect2(at.X - 9, at.Y - 8, 18, 16), active ? colour : ink);
        DrawRect(new Rect2(at.X - 9, at.Y - 8, 18, 16), colour, false, 1);
        DrawString(PixelFont.Bold, at + new Vector2(-8, 4), key, HorizontalAlignment.Center, 16, 10, active ? ink : colour);
        var tip = at + Vector2.Right * (side * 16);
        DrawLine(tip, tip + new Vector2(-4 * side, -4), colour, 2);
        DrawLine(tip, tip + new Vector2(-4 * side, 4), colour, 2);
    }
}
