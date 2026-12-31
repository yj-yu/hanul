using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignHud
{
    private DoorCard? _deploymentCard;

    internal PhoneBook? PhoneDeployment => DeploymentOpen ? _deploymentCard?.PhonePage() : null;
    internal bool DeploymentOpen => _deploymentCard?.IsOpen == true;
    internal bool HandleDeployment(InputEventKey key) => _deploymentCard?.HandleKey(key) == true;

    internal void ShowDeployment(Func<(string Title, string Body, IReadOnlyList<DoorChoice> Choices)> provider, int selected)
    {
        if (_deploymentCard is null)
        {
            const float width = ViewWidth - 2 * (TimeBar.BarWidth + 8);
            var shade = new ColorRect
            {
                Color = new Color(UiPalette.Void, 0.55f), Size = new Vector2(ViewWidth, ViewHeight),
                MouseFilter = MouseFilterEnum.Stop, Visible = false,
            };
            AddChild(shade);
            _deploymentCard = new DoorCard
            {
                Name = "BattleDeployment", CardWidth = width,
                Position = new Vector2((ViewWidth - width) / 2f, 48f),
                BodyMaxHeight = 70f,
                SelectedHintHeight = 96f,
            };
            shade.AddChild(_deploymentCard);
            _deploymentCard.Closed += shade.Hide;
        }
        _deploymentCard.GetParent<Control>().Show();
        _deploymentCard.Open(provider, selected);
    }
}
