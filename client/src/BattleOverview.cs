using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;

namespace Hanul.Client;

/// <summary>A north-up view of the battlefield for navigating in command mode.</summary>
internal sealed partial class BattleOverview : Control
{
    internal const float Width = 141f;
    private const float Margin = 6f;
    private static readonly Rect2 MapRect = new(new Vector2(Margin, Margin), Vector2.One * (Width - Margin * 2f));
    private static readonly Vector2[] MapBoundary =
    [
        MapRect.Position, new Vector2(MapRect.End.X, MapRect.Position.Y),
        MapRect.End, new Vector2(MapRect.Position.X, MapRect.End.Y),
    ];
    private static readonly Color[] TerrainColors =
    [
        new("#687656"), new("#344c3e"), new("#9c9166"), new("#c4a779"), new("#6a9ea0"),
        new("#294a66"), new("#55736a"), new("#b1af9b"), new("#e0a460"), new("#9f7961"),
        new("#baa785"), new("#73776d"), new("#3d4146"),
    ];

    private readonly StyleBox _plate = UiKit.Box("panel_glass", 3);
    private readonly List<(Vector2 At, bool Own, bool Selected)> _markers = [];
    private IReadOnlyList<BattleFordCrossing> _fords = [];
    private readonly Vector2[] _footprint = new Vector2[4];
    private (Vector2 Centre, Vector2 HalfView, float Yaw, float Size)? _footprintFrame;
    private Godot.Collections.Array<Vector2[]> _clippedFootprint = new();
    private Battlefield? _field;
    private ImageTexture? _terrain;
    private bool _gate;
    private bool _dragging;
    private float _worldSize;

    internal Action<Vector2>? FocusRequested { get; set; }

    internal BattleOverview()
    {
        Size = Vector2.One * Width;
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        TextureFilter = TextureFilterEnum.Nearest;
        TooltipText = Loc.T("지도에서 클릭하거나 끌어 시점을 옮긴다");
        VisibilityChanged += () => _dragging = false;
    }

    internal void Present(BattleWorld world, Vector2 centre, Vector2 halfView, float yaw,
        int side, IReadOnlySet<int> selected, Func<Squad, bool> hidden)
    {
        if (!ReferenceEquals(_field, world.Field) || _gate != world.GateStands)
        {
            _field = world.Field;
            _gate = world.GateStands;
            _worldSize = _field.Size * BattleScene.PixelsPerTile;
            _terrain = PaintField(_field, _gate);
            _fords = BattleFordCrossings.Of(_field);
        }

        Rect2 area = MapRect;
        var frame = (centre, halfView, yaw, _worldSize);
        if (_footprintFrame != frame)
        {
            _footprintFrame = frame;
            Vector2 across = new Vector2(halfView.X, 0f).Rotated(yaw);
            Vector2 down = new Vector2(0f, halfView.Y).Rotated(yaw);
            _footprint[0] = MapPoint(centre - across - down, area);
            _footprint[1] = MapPoint(centre + across - down, area);
            _footprint[2] = MapPoint(centre + across + down, area);
            _footprint[3] = MapPoint(centre - across + down, area);
            _clippedFootprint = Geometry2D.IntersectPolygons(_footprint, MapBoundary);
        }

        _markers.Clear();
        foreach (Squad squad in world.Squads)
        {
            if (squad.IsFighting && !hidden(squad))
            {
                Vector2 at = new((float)squad.Anchor.X.ToDouble() * BattleScene.PixelsPerTile,
                    (float)squad.Anchor.Y.ToDouble() * BattleScene.PixelsPerTile);
                _markers.Add((MapPoint(at, area), squad.Side == side, selected.Contains(squad.Id)));
            }
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawStyleBox(_plate, new Rect2(Vector2.Zero, Size));
        if (_terrain is null)
        {
            return;
        }

        Rect2 area = MapRect;
        DrawTextureRect(_terrain, area, tile: false);
        DrawRect(area.Grow(0.5f), UiPalette.CreamLo, filled: false, width: 1f);
        foreach (Vector2[] visible in _clippedFootprint)
        {
            if (visible.Length < 3)
            {
                continue;
            }
            DrawColoredPolygon(visible, new Color(UiPalette.GoldHi, 0.09f));
            for (int i = 0; i < visible.Length; i++)
            {
                Vector2 from = visible[i];
                Vector2 to = visible[(i + 1) % visible.Length];
                DrawLine(from, to, UiPalette.Ink, 2f);
                DrawLine(from, to, UiPalette.GoldHi, 1f);
            }
        }

        foreach (BattleFordCrossing crossing in _fords)
        {
            Vector2 at = MapPoint(crossing.Centre * BattleScene.PixelsPerTile, area);
            var direction = (Vector2)crossing.Axis;
            DrawCircle(at, 3.1f, UiPalette.Ink);
            DrawLine(at - direction * 2f, at + direction * 2f, UiPalette.Jade, 1.5f);
        }

        foreach ((Vector2 at, bool own, bool selected) in _markers)
        {
            if (own)
            {
                if (selected)
                {
                    DrawCircle(at, 4.7f, UiPalette.GoldHi, filled: false, width: 1f);
                }
                DrawCircle(at, 3.1f, UiPalette.Ink);
                DrawCircle(at, 2.0f, UiPalette.Sky);
            }
            else
            {
                DrawSetTransform(at, Mathf.Pi * 0.25f, Vector2.One);
                DrawRect(new Rect2(-2.3f, -2.3f, 4.6f, 4.6f), UiPalette.Ink);
                DrawRect(new Rect2(-1.45f, -1.45f, 2.9f, 2.9f), UiPalette.Vermilion);
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }
        }
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } click)
        {
            _dragging = click.Pressed && MapRect.HasPoint(click.Position);
            if (_dragging)
            {
                Focus(click.Position, snapToFord: true);
            }
            AcceptEvent();
        }
        else if (_dragging && input is InputEventMouseMotion motion)
        {
            if ((motion.ButtonMask & MouseButtonMask.Left) == 0)
            {
                _dragging = false;
                return;
            }
            Focus(motion.Position);
            AcceptEvent();
        }
    }

    private Vector2 MapPoint(Vector2 at, Rect2 area) => area.Position + at / _worldSize * area.Size;

    public override string _GetTooltip(Vector2 atPosition)
    {
        if (FordNear(atPosition) is not null)
        {
            return Loc.T("여울 쪽으로 시점 이동");
        }
        if (_field is not { } field || !MapRect.HasPoint(atPosition))
        {
            return TooltipText;
        }

        Vector2 at = (atPosition - MapRect.Position) / MapRect.Size * field.Size;
        Ground ground = field.At(Mathf.FloorToInt(at.X), Mathf.FloorToInt(at.Y));
        if (ground == Ground.Gate && !_gate)
        {
            ground = Ground.Road;
        }

        int range = BattleScene.Percent(Battlefield.RangeFactor(ground));
        string detail = ground switch
        {
            Ground.Gate => Loc.T("성문이 닫혀 통과할 수 없다"),
            Ground.Cliff => Loc.T("절벽은 통과할 수 없다"),
            _ when range != 100 => Loc.F("원거리 사거리 {0}%", range),
            _ => Loc.F("이동 배율, 보병 {0}%, 기병 {1}%",
                BattleScene.Percent(Battlefield.SpeedFactor(ground, mounted: false)),
                BattleScene.Percent(Battlefield.SpeedFactor(ground, mounted: true))),
        };
        return $"{Loc.F("지형, {0}", BattleScene.BattleGroundName(ground))}\n{detail}";
    }

    private Vector2? FordNear(Vector2 pointer)
    {
        Vector2? nearest = null;
        float distance = 22.5f;
        foreach (BattleFordCrossing crossing in _fords)
        {
            Vector2 worldPoint = crossing.Centre * BattleScene.PixelsPerTile;
            float fromPointer = MapPoint(worldPoint, MapRect).DistanceSquaredTo(pointer);
            if (fromPointer < distance)
            {
                nearest = worldPoint;
                distance = fromPointer;
            }
        }
        return nearest;
    }

    private void Focus(Vector2 pointer, bool snapToFord = false)
    {
        if (snapToFord && FordNear(pointer) is { } ford)
        {
            FocusRequested?.Invoke(ford);
            return;
        }
        Rect2 area = MapRect;
        Vector2 uv = ((pointer - area.Position) / area.Size).Clamp(Vector2.Zero, Vector2.One);
        FocusRequested?.Invoke(uv * _worldSize);
    }

    private static ImageTexture PaintField(Battlefield field, bool gate)
    {
        ReadOnlySpan<byte> cells = field.Cells;
        var pixels = new byte[cells.Length * 3];
        int size = field.Size;
        int rim = Math.Max(1, Mathf.RoundToInt(size / MapRect.Size.X));
        var hillEdge = new Color("#cbb27d");
        var cliffEdge = new Color("#82705d");
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                Ground ground = (Ground)cells[i];
                Color color = TerrainColors[(int)(ground == Ground.Gate && !gate ? Ground.Road : ground)];
                if (ground is Ground.Hill or Ground.Cliff
                    && (x < rim || x >= size - rim || y < rim || y >= size - rim
                        || cells[i - rim] != (byte)ground || cells[i + rim] != (byte)ground
                        || cells[i - rim * size] != (byte)ground || cells[i + rim * size] != (byte)ground))
                {
                    color = ground == Ground.Hill ? hillEdge : cliffEdge;
                }
                pixels[i * 3] = (byte)color.R8;
                pixels[i * 3 + 1] = (byte)color.G8;
                pixels[i * 3 + 2] = (byte)color.B8;
            }
        }
        using Image image = Image.CreateFromData(field.Size, field.Size, false, Image.Format.Rgb8, pixels);
        return ImageTexture.CreateFromImage(image);
    }
}
