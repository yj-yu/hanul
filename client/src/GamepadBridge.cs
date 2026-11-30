using Godot;

namespace Hanul.Client;

/// <summary>
/// Lets a gamepad play the whole game by speaking the keyboard and mouse the screens already understand: the d-pad
/// gives arrow keys (with repeat), A is Enter, B and Start are Esc, the left stick walks the general on the bound
/// movement keys, the right stick moves the mouse cursor, the right trigger clicks and the left trigger right-clicks,
/// and the face and shoulder buttons fire the general's bound controls. No screen needs gamepad code of its own, and
/// rebinding the general's keys moves the pad with them.
/// </summary>
public partial class GamepadBridge : Node
{
    private const float StickDead = 0.35f;
    private const float TriggerDown = 0.5f;
    private const float CursorSpeed = 520f;
    private const double RepeatDelay = 0.38;
    private const double RepeatEvery = 0.09;

    private readonly Dictionary<Key, bool> _held = new();
    private Key _repeatKey = Key.None;
    private double _repeatIn;
    private bool _leftTrigger;
    private bool _rightTrigger;

    /// <summary>True once a pad has been used, so hints may name pad buttons.</summary>
    public static bool InUse { get; private set; }

    private static bool _installed;

    /// <summary>Adds the one bridge under the root, where it outlives every scene change.</summary>
    public static void Install(SceneTree tree)
    {
        if (_installed)
        {
            return;
        }

        _installed = true;
        tree.Root.CallDeferred(Node.MethodName.AddChild, new GamepadBridge());
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--pad-script=", System.StringComparison.Ordinal))
            {
                // Test tooling: press pad buttons by name (a,b,up,down,left,right,start,x,y), one every 12 frames.
                foreach (string name in arg["--pad-script=".Length..].Split(','))
                {
                    _script.Enqueue(name);
                }
            }
        }
    }

    private readonly Queue<string> _script = new();
    private int _scriptFrame;

    private void RunScript()
    {
        if (_script.Count == 0 || ++_scriptFrame % 12 != 0 || _scriptFrame < 30)
        {
            return;
        }

        JoyButton button = _script.Dequeue() switch
        {
            "a" => JoyButton.A,
            "b" => JoyButton.B,
            "x" => JoyButton.X,
            "y" => JoyButton.Y,
            "start" => JoyButton.Start,
            "up" => JoyButton.DpadUp,
            "down" => JoyButton.DpadDown,
            "left" => JoyButton.DpadLeft,
            _ => JoyButton.DpadRight,
        };
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventJoypadButton button)
        {
            InUse = true;
            Key key = KeyFor(button.ButtonIndex);
            if (key != Key.None)
            {
                Send(key, button.Pressed);
                if (button.ButtonIndex is JoyButton.DpadUp or JoyButton.DpadDown or JoyButton.DpadLeft or JoyButton.DpadRight)
                {
                    _repeatKey = button.Pressed ? key : _repeatKey == key ? Key.None : _repeatKey;
                    _repeatIn = RepeatDelay;
                }
            }

            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventJoypadMotion)
        {
            InUse = true;
        }
    }

    public override void _Process(double delta)
    {
        RunScript();
        if (Input.GetConnectedJoypads().Count == 0)
        {
            return;
        }

        if (_repeatKey != Key.None)
        {
            _repeatIn -= delta;
            if (_repeatIn <= 0)
            {
                _repeatIn = RepeatEvery;
                Input.ParseInputEvent(new InputEventKey { Keycode = _repeatKey, PhysicalKeycode = _repeatKey, Pressed = true, Echo = true });
            }
        }

        // Left stick: the general's movement keys, held while the stick leans.
        Vector2 left = new(Input.GetJoyAxis(0, JoyAxis.LeftX), Input.GetJoyAxis(0, JoyAxis.LeftY));
        Hold(KeyBinds.Of(GeneralKey.Left), left.X < -StickDead);
        Hold(KeyBinds.Of(GeneralKey.Right), left.X > StickDead);
        Hold(KeyBinds.Of(GeneralKey.Up), left.Y < -StickDead);
        Hold(KeyBinds.Of(GeneralKey.Down), left.Y > StickDead);

        // Right stick: the mouse cursor, faster the further it leans.
        Vector2 right = new(Input.GetJoyAxis(0, JoyAxis.RightX), Input.GetJoyAxis(0, JoyAxis.RightY));
        if (right.Length() > StickDead)
        {
            float push = (right.Length() - StickDead) / (1f - StickDead);
            Viewport viewport = GetViewport();
            Vector2 to = viewport.GetMousePosition() + right.Normalized() * push * push * CursorSpeed * (float)delta;
            to = to.Clamp(Vector2.Zero, viewport.GetVisibleRect().Size - Vector2.One);
            viewport.WarpMouse(to);
        }

        _rightTrigger = Click(MouseButton.Left, Input.GetJoyAxis(0, JoyAxis.TriggerRight) > TriggerDown, _rightTrigger);
        _leftTrigger = Click(MouseButton.Right, Input.GetJoyAxis(0, JoyAxis.TriggerLeft) > TriggerDown, _leftTrigger);
    }

    private static Key KeyFor(JoyButton button) => button switch
    {
        JoyButton.A => Key.Enter,
        JoyButton.B => Key.Escape,
        JoyButton.Start => Key.Escape,
        JoyButton.Back => Key.Tab,
        JoyButton.DpadUp => Key.Up,
        JoyButton.DpadDown => Key.Down,
        JoyButton.DpadLeft => Key.Left,
        JoyButton.DpadRight => Key.Right,
        JoyButton.X => KeyBinds.Of(GeneralKey.Rally),
        JoyButton.Y => KeyBinds.Of(GeneralKey.Dash),
        JoyButton.LeftShoulder => KeyBinds.Of(GeneralKey.Skill1),
        JoyButton.RightShoulder => KeyBinds.Of(GeneralKey.Skill2),
        JoyButton.RightStick => KeyBinds.Of(GeneralKey.Duel),
        _ => Key.None,
    };

    private void Hold(Key key, bool down)
    {
        bool was = _held.TryGetValue(key, out bool held) && held;
        if (down != was)
        {
            _held[key] = down;
            Send(key, down);
        }
    }

    private static void Send(Key key, bool pressed)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });
    }

    private bool Click(MouseButton button, bool down, bool was)
    {
        if (down != was)
        {
            Vector2 at = GetViewport().GetMousePosition();
            Input.ParseInputEvent(new InputEventMouseButton
            {
                ButtonIndex = button,
                Pressed = down,
                Position = at,
                GlobalPosition = at,
                ButtonMask = down ? (button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right) : 0,
            });
        }

        return down;
    }
}
