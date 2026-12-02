using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

/// <summary>Keeps the chosen presentation as the player travels between fields and town.</summary>
internal static class ExplorationViewMode
{
    public const int ButtonWidth = 28;

    public static bool PreferSpatial { get; private set; } = true;

    public static Button CreateButton(float right)
    {
        var button = Widgets.Button("3D", new Vector2(right - ButtonWidth, 1), new Vector2(ButtonWidth, 18), small: true, padding: 2);
        button.FocusMode = Control.FocusModeEnum.None;
        button.Pressed += () => PreferSpatial = !PreferSpatial;
        return button;
    }

    public static void PlaceButton(Button button, Label title, float right)
    {
        button.Position = new Vector2(right - ButtonWidth, button.Position.Y);
        title.Size = new Vector2(button.Position.X - title.Position.X - 5f, title.Size.Y);
    }

    public static void UpdateButton(Button button, bool spatialEnabled, bool canSwitch, bool canShow, bool hasSpatialView)
    {
        button.Visible = canShow;
        button.Disabled = !canSwitch;
        button.Text = spatialEnabled ? "3D" : "2D";
        button.TooltipText = canSwitch
            ? spatialEnabled ? Loc.T("2D·3D 전환 · [ ] 회전 · Shift+[ ] 기울기 · 가운데 버튼 드래그 · Home 초기화") : Loc.T("2D/3D 전환")
            : GameOptions.LowGraphics ? Loc.T("저사양 그래픽 설정에서 2D를 사용합니다. 설정에서 바꿀 수 있습니다.")
            : !hasSpatialView ? Loc.T("이 실행에서는 2D 탐험만 사용할 수 있습니다.")
            : Loc.T("이 화면에서는 2D를 사용합니다.");
    }
}
