using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.KeyMap;
using Hanul.Client.Session;
using Hanul.Client.Ui;

namespace Hanul.Client;

public partial class BattleScene
{
    internal Action? ReturnToRoad { get; set; }

    // Intercept input before the HUD as well as the field. A press on the
    // departing scene is not an order on a battlefield we haven't seen.
    private sealed partial class EntryInput : Node
    {
        internal bool Shown;
        internal readonly HashSet<Key> Held = new();

        public override void _Input(InputEvent input)
        {
            if (input is InputEventKey key)
            {
                if (!key.Pressed) Held.Remove(key.Keycode);
                if (Shown && !Held.Contains(key.Keycode)) return;
                if (key.Keycode == Key.Escape || Hotkeys.Match(key, HotkeyScope.Battle) == "battle.pause") return;
            }
            else if (Shown || input is not InputEventMouseButton) return;
            GetViewport().SetInputAsHandled();
        }
    }

    private EntryInput? _entryInput;
    private bool _discardEntryDelta;

    private void BeginBattleEntry()
    {
        if (!CampaignHandoff.Active || _session is not LocalBattleSession { AcceptsInput: true }
            || _autoReturn || _screenshotPath != null || UiFx.Still || _shotPauseAt >= 0
            || DisplayServer.GetName() == "headless") return;
        _entryInput = new EntryInput();
        AddChild(_entryInput);
        RenderingServer.FramePostDraw += BattleFrameDrawn;
    }

    private void BattleFrameDrawn()
    {
        // A scene change or a manual draw can happen before the field and
        // its camera have been placed. Wait for an uncovered frame of both.
        if (!_camPlaced || SceneFade.Busy || _entryInput is not { } entry) return;
        RenderingServer.FramePostDraw -= BattleFrameDrawn;
        entry.Shown = true;
        // A held stick or direction is continuous travel. Only actions
        // and the keys that confirmed the encounter need a fresh press.
        foreach (var key in KeyBinds.All)
        {
            if (key is GeneralKey.Up or GeneralKey.Left or GeneralKey.Down or GeneralKey.Right) continue;
            if (KeyBinds.Held(key)) entry.Held.Add(KeyBinds.Of(key));
        }
        if (Input.IsKeyPressed(Key.B)) entry.Held.Add(Key.B);
        if (Input.IsKeyPressed(Key.E)) entry.Held.Add(Key.E);
        if (Input.IsKeyPressed(Key.Enter)) entry.Held.Add(Key.Enter);
        if (Input.IsKeyPressed(Key.KpEnter)) entry.Held.Add(Key.KpEnter);
        _swallowLeft |= Input.IsMouseButtonPressed(MouseButton.Left);
        _swallowRight |= Input.IsMouseButtonPressed(MouseButton.Right);
        _discardEntryDelta = true;
    }

    private bool CanAdvanceBattle()
    {
        if (_entryInput is not { } entry) return true;
        if (!entry.Shown) return false;
        // Focus loss can release a key without a matching input event.
        entry.Held.RemoveWhere(static key => !Input.IsKeyPressed(key));
        if (entry.Held.Count == 0)
        {
            entry.QueueFree();
            _entryInput = null;
        }
        // The first delta includes the cost of presenting the new terrain.
        // Do not carry that time into the simulation or change its pause flag.
        if (!_discardEntryDelta) return true;
        _discardEntryDelta = false;
        return false;
    }

    private bool GeneralHeld(GeneralKey key) =>
        KeyBinds.Held(key) && _entryInput?.Held.Contains(KeyBinds.Of(key)) != true;
}
