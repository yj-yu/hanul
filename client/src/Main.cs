using Godot;

namespace Hanul.Client;

/// <summary>
/// Entry scene: decides from the command line whether to open the campaign map (--campaign), go straight to a
/// battle (--skirmish, or the --autoplay / --connect switches the battle tooling already uses) or, with no switch,
/// show the title screen.
/// </summary>
public partial class Main : Node
{
    public const string CampaignScenePath = "res://scenes/Campaign.tscn";
    public const string BattleScenePath = "res://scenes/Battle.tscn";
    public const string TitleScenePath = "res://scenes/Title.tscn";

    public override void _Ready()
    {
        Ui.Widgets.InstallTheme(GetTree().Root);
        bool campaign = false;
        bool battle = false;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--campaign")
            {
                campaign = true;
            }
            else if (arg == "--skirmish" || arg == "--autoplay" || arg.StartsWith("--connect=", System.StringComparison.Ordinal))
            {
                battle = true;
            }
        }

        string scene = campaign ? CampaignScenePath : battle ? BattleScenePath : TitleScenePath;
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, scene);
    }
}
