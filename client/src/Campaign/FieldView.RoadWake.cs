using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Button? _roadWakeButton;

    private void UpdateRoadWakeButton(bool resting)
    {
        bool available = resting && !InteractionOpen;
        if (_roadWakeButton is null)
        {
            if (!available)
            {
                return;
            }
            _roadWakeButton = Widgets.Button(string.Empty, new Vector2(Width - 104, Height - 23),
                new Vector2(97, 16), icon: "clock", small: true);
            _roadWakeButton.ZIndex = 4;
            _roadWakeButton.Pressed += ToggleRoadWakeWait;
            AddChild(_roadWakeButton);
        }

        _roadWakeButton.Visible = available;
        if (available)
        {
            string caption = _run!.WaitingForRoadWake ? Loc.T("대기 취소") : Loc.T("기상까지 대기");
            if (_roadWakeButton.Text != caption)
            {
                _roadWakeButton.Text = caption;
            }
        }
    }

    private void ToggleRoadWakeWait()
    {
        if (_run is not { } run)
        {
            return;
        }
        if (run.WaitingForRoadWake)
        {
            run.StopRoadWakeWait();
        }
        else
        {
            run.WaitForRoadWake();
        }
    }

    private void HideRoadWake()
    {
        _roadWakeButton?.Hide();
        _run?.StopRoadWakeWait();
    }
}
