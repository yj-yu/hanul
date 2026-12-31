using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client;

/// <summary>Phone controls live outside the scenes. All actions use the same input as a mouse and keyboard.</summary>
public partial class TouchDeck : Control
{
    private enum ActionKind { Key, Stick, Fold, Menu, Arrows }

    private readonly record struct Pad(Vector2 At, float Radius, string Text, Key Key = Key.None,
        ActionKind Action = ActionKind.Key, bool Accent = false);

    private readonly List<Pad> _pads = [];
    private readonly List<(string Label, Key Key)> _shortcuts = [];
    private readonly Dictionary<int, Key> _held = [];
    private readonly HashSet<Key> _moving = [];
    private readonly Dictionary<int, Vector2> _screen = [];
    private int _stick = -1;
    private Vector2 _center;
    private Vector2 _axis;
    private Vector2 _origin;
    private Vector2 _last;
    private MouseButton _button;
    private bool _gesture;
    private float _distance;
    private double _delay;
    private bool _folded;
    private bool _arrows;
    private bool _menu;
    private bool _guide;
    private bool _battle;
    private bool _orders;
    private Node? _scene;
    private static readonly Color Ink = new("111824cf");
    private static readonly Color Gold = new("f4c981");
    private static readonly Color TextColor = new("ffefd4");
    private static readonly Color Vermilion = new("903d30db");

    internal static bool Enabled { get; private set; }

    public static void Install(SceneTree tree)
    {
        if (!OS.HasFeature("mobile") && !OS.GetCmdlineUserArgs().Contains("--touch")) return;
        Enabled = true;
        PhoneStream = OS.GetCmdlineUserArgs().Contains("--phone-stream");
        Portrait = PhoneStream || OS.HasFeature("mobile") || tree.Root.Size.Y > tree.Root.Size.X;
        Input.EmulateMouseFromTouch = false;
        tree.QuitOnGoBack = false;
        tree.Root.ContentScaleStretch = Window.ContentScaleStretchEnum.Fractional;
        tree.Root.ContentScaleAspect = Portrait ? Window.ContentScaleAspectEnum.Ignore : Window.ContentScaleAspectEnum.Keep;
        var layer = new CanvasLayer { Name = "PhoneControls", Layer = 120, ProcessMode = ProcessModeEnum.Always };
        layer.AddChild(new TouchDeck { Name = "TouchDeck", MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(640, 360) });
        tree.Root.CallDeferred(Node.MethodName.AddChild, layer);
    }

    public override void _Ready()
    {
        GetViewport().SizeChanged += Layout;
        Loc.Changed += Layout;
        if (PhoneStream) ConnectStream();
        SceneChanged();
    }

    public override void _ExitTree()
    {
        Enabled = false;
        if (Portrait) ShutdownPortrait();
        Loc.Changed -= Layout;
        GetViewport().SizeChanged -= Layout;
        Portrait = PhoneStream = false;
        ResetInput();
    }

    public override void _Notification(int what)
    {
        if (!IsInsideTree()) return;
        if (what == NotificationApplicationFocusOut || what == NotificationApplicationPaused || what == NotificationWMWindowFocusOut)
        {
            ResetInput();
        }
        if (what == NotificationWMGoBackRequest)
        {
            if (Portrait) PhoneBack();
            else if (_guide) CloseGuide();
            else if (_menu) ToggleMenu();
            else Tap(Key.Escape);
        }
    }

    private void SceneChanged()
    {
        ResetInput();
        _scene = GetTree().CurrentScene;
        if (_scene != null) GD.Print($"Phone scene {_scene.SceneFilePath}");
        _battle = _scene is BattleScene;
        _orders = _scene is BattleScene { NeedsTouchOrders: true };
        _folded = _orders || (!_battle && _scene is not CampaignScene);
        _guide = _menu = _arrows = false;
        if (Portrait) EnterPortrait();
        Layout();
    }

    public override void _Process(double delta)
    {
        if (_scene != GetTree().CurrentScene) SceneChanged();
        if (Portrait)
        {
            UpdatePortrait(delta);
            if (_remoteEnded) return;
        }
        else if (_scene is BattleScene battle && _orders != battle.NeedsTouchOrders)
        {
            ResetInput();
            _folded = _orders = battle.NeedsTouchOrders;
            _menu = false;
            Layout();
        }
        if (!_gesture || _button != MouseButton.None || _screen.Count != 1) return;
        _delay -= delta;
        if (_delay <= 0)
        {
            Mouse(MouseButton.Right, true, _origin);
        }
    }

    private void Layout()
    {
        if (Portrait)
        {
            SizePortrait();
            return;
        }
        if (_scene is BattleScene battle && IsInstanceValid(battle)) battle.ShowTouchPanels(_folded);
        _pads.Clear();
        QueueRedraw();
        float left = 0;
        float right = 640;
        if (OS.HasFeature("mobile"))
        {
            Rect2I safe = DisplayServer.GetDisplaySafeArea();
            if (safe.HasArea())
            {
                var inverse = GetViewport().GetFinalTransform().AffineInverse();
                left = Mathf.Clamp((inverse * (Vector2)safe.Position).X, 0, 50);
                right = Mathf.Clamp((inverse * (Vector2)safe.End).X, 590, 640);
            }
        }

        if (_battle && !_folded)
            GD.Print($"Phone deck {Mathf.RoundToInt(left)} {Mathf.RoundToInt(right)}");
        _pads.Add(new(new(left + 23, 105), 17, _folded ? "•••" : "−", Action: ActionKind.Fold));
        if (_folded) return;
        _pads.Add(new(new(left + 23, 146), 17, "☰", Action: ActionKind.Menu));
        _pads.Add(new(new(left + 24, 187), 18, Loc.T("뒤로"), Key.Escape));
        _pads.Add(new(new(left + 84, 195), 17, _arrows ? "↑" : "W", Action: ActionKind.Arrows));
        _center = new(left + 67, 267);
        _pads.Add(new(_center, 48, "", Action: ActionKind.Stick));
        if (_battle)
        {
            _pads.Add(new(new(right - 28, 101), 20, Loc.T("지휘"), Key.Tab));
            _pads.Add(new(new(right - 28, 148), 19, "Ⅱ", Key.P));
        }
        _pads.Add(new(new(right - 48, 266), 28, _battle ? Loc.T("공격") : Loc.T("확인"),
            _battle ? KeyBinds.Of(GeneralKey.Attack) : Key.Enter, Accent: true));
        _pads.Add(new(new(right - 110, 281), 22, _battle ? Loc.T("돌진") : Loc.T("전환"),
            _battle ? KeyBinds.Of(GeneralKey.Dash) : Key.Tab));
        _pads.Add(new(new(right - 101, 229), 22, _battle ? Loc.T("기술 1") : Loc.T("행동"),
            _battle ? KeyBinds.Of(GeneralKey.Skill1) : Key.E));
        _pads.Add(new(new(right - 46, 206), 21, _battle ? Loc.T("기술 2") : Loc.T("정지"),
            _battle ? KeyBinds.Of(GeneralKey.Skill2) : Key.Space));
        _shortcuts.Clear();
        _shortcuts.AddRange([
            (Loc.T("확인"), Key.Enter), (Loc.T("뒤로"), Key.Escape), (Loc.T("전환"), Key.Tab), (Loc.T("도움말"), _battle ? Key.F10 : Key.F1),
            (Loc.T("저장"), Key.F5), (Loc.T("불러오기"), Key.F9), (Loc.T("일시정지"), _battle ? Key.P : Key.Space), (Loc.T("들판 걷기"), Key.V),
            (Loc.T("확대"), Key.Equal), (Loc.T("축소"), Key.Minus), (Loc.T("전장 시점"), Key.F8), (Loc.T("장수 보기"), Key.Home),
            (Loc.T("집결"), KeyBinds.Of(GeneralKey.Rally)), (Loc.T("일기토"), KeyBinds.Of(GeneralKey.Duel)),
            ("◀", Key.Bracketleft), ("▶", Key.Bracketright),
        ]);
        for (int i = 1; i < 10; i++) _shortcuts.Add((i.ToString(), (Key)((int)Key.Key0 + i)));
        _shortcuts.Add(("⇧", Key.Shift));
        _shortcuts.Add(("⌫", Key.Backspace));
        _shortcuts.Add(("0", Key.Key0));
    }

    private static Rect2 Cell(int i) => new(141 + i % 4 * 91, 51 + i / 4 * 36, 85, 31);

    private void LabelAt(Vector2 at, string text, int size, Color color)
    {
        float width = PixelFont.Bold.GetStringSize(text, fontSize: size).X;
        DrawString(PixelFont.Bold, at + new Vector2(-width / 2, size * 0.34f), text,
            HorizontalAlignment.Left, -1, size, color);
    }

    internal void OpenGuide()
    {
        if (Portrait) { GoTo(Page.Guide); return; }
        ResetInput();
        _menu = false;
        _guide = true;
        GD.Print("Phone control guide opened");
        QueueRedraw();
    }

    private void CloseGuide()
    {
        _guide = false;
        QueueRedraw();
    }

    private void DrawGuide()
    {
        DrawRect(new Rect2(0, 0, 640, 360), new Color("070d19b0"));
        var sheet = new Rect2(67, 33, 506, 294);
        DrawRect(sheet, new Color("111826f9"));
        DrawRect(sheet, Gold, false);
        DrawRect(sheet.Grow(-4), new Color(Gold, .3f), false);
        LabelAt(new Vector2(320, 61), Loc.T("터치 조작"), 17, Gold);
        Row(0, Loc.T("이동"), Loc.T("왼쪽 스틱을 움직이세요. W를 누르면 방향키로 바뀝니다."));
        Row(1, Loc.T("전투"), Loc.T("오른쪽에서 공격과 기술을 쓰고 지휘로 부대에 명령하세요."));
        Row(2, Loc.T("지도"), Loc.T("한 번 눌러 선택하고 길게 눌러 명령하세요."));
        Row(3, Loc.T("확대"), Loc.T("두 손가락을 벌리면 확대되고 오므리면 축소됩니다."));
        Row(4, Loc.T("조작판"), Loc.T("− 로 접고 ••• 로 펼치세요. ☰ 에서 단축키를 엽니다."));
        LabelAt(new Vector2(320, 299), Loc.T("화면을 눌러 닫기"), 11, Gold);

        void Row(int index, string label, string description)
        {
            int y = 101 + index * 39;
            DrawLine(new Vector2(90, y - 19), new Vector2(550, y - 19), new Color(Gold, .24f));
            LabelAt(new Vector2(130, y), label, 12, Gold);
            int size = 11;
            while (size > 8 && PixelFont.Bold.GetStringSize(description, fontSize: size).X > 368) size--;
            DrawString(PixelFont.Bold, new Vector2(179, y + size * .34f), description,
                HorizontalAlignment.Left, -1, size, TextColor);
        }
    }

    public override void _Draw()
    {
        if (Portrait)
        {
            DrawPortrait();
            return;
        }
        if (_guide)
        {
            DrawGuide();
            return;
        }
        if (_menu)
        {
            DrawRect(new Rect2(0, 0, 640, 360), new Color("070d19a8"));
            var area = new Rect2(128, 15, 384, 331);
            DrawRect(area, new Color("111826f7"));
            DrawRect(area, Gold, false);
            LabelAt(new Vector2(320, 33), Loc.T("터치 조작"), 13, Gold);
            for (int i = 0; i < _shortcuts.Count; i++)
            {
                var rect = Cell(i);
                DrawRect(rect, new Color("282d40"));
                DrawRect(rect, new Color("646076"), false);
                LabelAt(rect.GetCenter(), _shortcuts[i].Label, 10, TextColor);
            }
            LabelAt(new Vector2(320, 310), Loc.T("길게 눌러 명령하고 두 손가락으로 확대하거나 축소하세요."), 10, Gold);
            LabelAt(new Vector2(320, 330), Loc.T("바깥을 눌러 닫기"), 9, TextColor);
            return;
        }

        foreach (var pad in _pads)
        {
            bool down = pad.Key != Key.None && _held.ContainsValue(pad.Key);
            bool stick = pad.Action == ActionKind.Stick;
            DrawCircle(pad.At, pad.Radius, down ? Gold : pad.Accent ? Vermilion : Ink, true, -1, true);
            DrawCircle(pad.At, pad.Radius, new Color(Gold, pad.Accent ? 1 : 0.65f), false, 1.2f, true);
            if (stick)
            {
                foreach (var direction in new[] { Vector2.Left, Vector2.Up, Vector2.Right, Vector2.Down })
                {
                    DrawCircle(pad.At + direction * 37, 2, Gold);
                }
                DrawCircle(pad.At + _axis * 26, 19, new Color("5c647ce6"), true, -1, true);
                DrawCircle(pad.At + _axis * 26, 19, Gold, false, 1, true);
                continue;
            }
            int size = pad.Action == ActionKind.Key ? 11 : 15;
            if (Loc.IsEnglish && pad.Text.Length > 4) size = 9;
            while (size > 7 && PixelFont.Bold.GetStringSize(pad.Text, fontSize: size).X > pad.Radius * 1.76f) size--;
            LabelAt(pad.At, pad.Text, size, down ? Ink : TextColor);
        }
    }

    public override void _Input(InputEvent input)
    {
        if (Portrait)
        {
            PortraitInput(input);
            return;
        }
        if (_guide)
        {
            GetViewport().SetInputAsHandled();
            if (input is InputEventScreenTouch { Pressed: true } or InputEventMouseButton { Pressed: true }
                or InputEventKey { Pressed: true, Keycode: Key.Escape or Key.Enter }) CloseGuide();
            return;
        }
        if (input is InputEventScreenTouch touch)
        {
            GetViewport().SetInputAsHandled();
            if (touch.Pressed && !touch.Canceled) Press(touch.Index, touch.Position);
            else Release(touch.Index, touch.Canceled);
        }
        else if (input is InputEventScreenDrag drag)
        {
            GetViewport().SetInputAsHandled();
            if (_stick == drag.Index) Move(drag.Position);
            else if (_screen.ContainsKey(drag.Index)) Drag(drag.Index, drag.Position);
        }
        else if (_menu && input is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            ToggleMenu();
        }
    }

    private void Press(int id, Vector2 at)
    {
        if (_menu)
        {
            ToggleMenu();
            for (int i = 0; i < _shortcuts.Count; i++)
            {
                if (!Cell(i).HasPoint(at)) continue;
                Hold(id, _shortcuts[i].Key);
                break;
            }
            return;
        }

        foreach (var pad in _pads)
        {
            if (at.DistanceTo(pad.At) > pad.Radius + 3) continue;
            switch (pad.Action)
            {
                case ActionKind.Fold:
                    ResetInput();
                    _folded = !_folded;
                    Layout();
                    break;
                case ActionKind.Stick:
                    if (_stick == -1)
                    {
                        _stick = id;
                        Move(at);
                    }
                    break;
                case ActionKind.Arrows:
                    StopStick();
                    _arrows = !_arrows;
                    Layout();
                    break;
                case ActionKind.Menu:
                    ToggleMenu();
                    break;
                default:
                    Hold(id, pad.Key);
                    break;
            }
            return;
        }

        _screen[id] = at;
        if (_screen.Count > 1)
        {
            EndGesture();
            Pinch();
            return;
        }
        _gesture = true;
        _origin = _last = at;
        _delay = 0.45;
        Motion(at);
    }

    private void Release(int id, bool cancelled)
    {
        if (id == _stick) StopStick();
        if (_held.Remove(id, out Key key))
        {
            if (!_held.ContainsValue(key) && !_moving.Contains(key)) Send(key, false);
            QueueRedraw();
        }
        if (!_screen.Remove(id) || _screen.Count != 0) return;
        if (!cancelled && _gesture && _button == MouseButton.None) Mouse(MouseButton.Left, true, _origin);
        EndGesture();
    }

    private void ToggleMenu()
    {
        ResetInput();
        _menu = !_menu;
        if (_menu) GD.Print("Phone shortcuts opened");
        QueueRedraw();
    }

    private void Hold(int id, Key key)
    {
        bool down = _held.ContainsValue(key) || _moving.Contains(key);
        _held[id] = key;
        if (!down) Send(key, true);
        QueueRedraw();
    }

    private void ResetInput()
    {
        if (Portrait) ReleasePhoneButtons();
        EndGesture();
        _screen.Clear();
        StopStick();
        foreach (Key key in _held.Values.Distinct()) Send(key, false);
        _held.Clear();
        QueueRedraw();
    }

    private static void Send(Key key, bool down) =>
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });

    private static void Tap(Key key)
    {
        Send(key, true);
        Send(key, false);
    }

    private void StopStick()
    {
        foreach (Key key in _moving)
        {
            if (!_held.ContainsValue(key)) Send(key, false);
        }
        _moving.Clear();
        _axis = Vector2.Zero;
        _stick = -1;
        QueueRedraw();
    }

    private void Move(Vector2 at)
    {
        _axis = ((at - _center) / 36).LimitLength();
        Direction(GeneralKey.Left, Key.Left, -_axis.X);
        Direction(GeneralKey.Right, Key.Right, _axis.X);
        Direction(GeneralKey.Up, Key.Up, -_axis.Y);
        Direction(GeneralKey.Down, Key.Down, _axis.Y);
        QueueRedraw();
    }

    private void Direction(GeneralKey control, Key arrow, float component)
    {
        Key key = _arrows ? arrow : KeyBinds.Of(control);
        bool down = component > 0.35f;
        if (down == _moving.Contains(key)) return;
        if (down) _moving.Add(key);
        else _moving.Remove(key);
        if (!_held.ContainsValue(key)) Send(key, down);
    }

    private void Drag(int id, Vector2 at)
    {
        _screen[id] = at;
        if (_screen.Count > 1)
        {
            Pinch();
            return;
        }
        if (!_gesture) return;
        if (_button == MouseButton.None)
        {
            if (at.DistanceTo(_origin) < 7) return;
            bool moveMap = Portrait && _page == Page.Play && _scene is CampaignScene { PhoneMap: true };
            Mouse(moveMap ? MouseButton.Middle : MouseButton.Left, true, _origin);
        }
        Motion(at);
    }

    private void EndGesture()
    {
        if (_button != MouseButton.None) Mouse(_button, false, _last);
        _gesture = false;
        _distance = 0;
    }

    private void Pinch()
    {
        if (_screen.Count != 2) return;
        var a = _screen.Values.First();
        var b = _screen.Values.Last();
        float distance = a.DistanceTo(b);
        if (_distance == 0) _distance = distance;
        if (Mathf.Abs(distance - _distance) < 28) return;
        MouseButton wheel = distance > _distance ? MouseButton.WheelUp : MouseButton.WheelDown;
        _distance = distance;
        var at = (a + b) / 2;
        Motion(at);
        Mouse(wheel, true, at);
        Mouse(wheel, false, at);
    }

    private MouseButtonMask Mask => _button switch
    {
        MouseButton.Left => MouseButtonMask.Left,
        MouseButton.Right => MouseButtonMask.Right,
        MouseButton.Middle => MouseButtonMask.Middle,
        _ => 0,
    };

    // Screen touches arrive in logical coordinates. ParseInputEvent takes window pixels,
    // including the offset of a letterboxed viewport on a wide phone.
    private void Motion(Vector2 at)
    {
        Transform2D t = GetViewport().GetFinalTransform();
        Vector2 point = t * at;
        Vector2 relative = point - t * _last;
        _last = at;
        Input.ParseInputEvent(new InputEventMouseMotion
        {
            Position = point, GlobalPosition = point, Relative = relative, ButtonMask = Mask,
        });
    }

    private void Mouse(MouseButton button, bool down, Vector2 at)
    {
        _button = down ? button : MouseButton.None;
        Vector2 point = GetViewport().GetFinalTransform() * at;
        Input.ParseInputEvent(new InputEventMouseButton
        {
            Position = point, GlobalPosition = point, ButtonIndex = button,
            Pressed = down, ButtonMask = Mask, Factor = 1,
        });
    }
}
