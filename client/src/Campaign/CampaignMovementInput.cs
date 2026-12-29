using Godot;

namespace Hanul.Client.Campaign;

internal static class CampaignMovementInput
{
    // A short press and release can arrive in one input flush. Keep a
    // single fallback for that process frame on the view that accepted it.
    // Held keys are still sampled normally and never earn an extra step.
    internal struct Tap
    {
        private Vector2 _direction;
        private ulong _frame;

        internal void Observe(InputEvent input)
        {
            // A later order (including a click taken by the GUI) wins.
            if (input is InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true })
                _direction = Vector2.Zero;
        }

        internal void Remember(InputEventKey key, bool arrows)
        {
            if (!key.Pressed || key.Echo || key.AltPressed || key.CtrlPressed || key.MetaPressed || key.ShiftPressed) return;
            Key physical = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;
            _direction = physical switch
            {
                Key.A => Vector2.Left, Key.D => Vector2.Right,
                Key.W => Vector2.Up, Key.S => Vector2.Down,
                Key.Left when arrows => Vector2.Left, Key.Right when arrows => Vector2.Right,
                Key.Up when arrows => Vector2.Up, Key.Down when arrows => Vector2.Down,
                _ => Vector2.Zero,
            };
            if (_direction != Vector2.Zero) _frame = Engine.GetProcessFrames();
        }

        // The road can halt automatic travel before MoveHero consumes the step.
        internal readonly bool Pending => _direction != Vector2.Zero
            && _frame == Engine.GetProcessFrames() && !Input.IsAnythingPressed();

        internal Vector2 Take(Vector2 held, ref float delta)
        {
            if (_direction == Vector2.Zero) return held;
            bool useTap = held == Vector2.Zero && Pending;
            Vector2 step = _direction;
            _direction = Vector2.Zero;
            if (!useTap) return held;
            // A stall before the press must not turn a nudge into a long stride.
            delta = Mathf.Min(delta, .05f);
            return step;
        }
    }

    internal static Vector2 ReadDirection(bool arrows = true)
    {
        Vector2 move = Vector2.Zero;
        if (Input.IsPhysicalKeyPressed(Key.A) || (arrows && Input.IsPhysicalKeyPressed(Key.Left)))
        {
            move.X -= 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.D) || (arrows && Input.IsPhysicalKeyPressed(Key.Right)))
        {
            move.X += 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.W) || (arrows && Input.IsPhysicalKeyPressed(Key.Up)))
        {
            move.Y -= 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.S) || (arrows && Input.IsPhysicalKeyPressed(Key.Down)))
        {
            move.Y += 1;
        }

        return move;
    }
}
