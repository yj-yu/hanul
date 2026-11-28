using Godot;

namespace Hanul.Client;

/// <summary>
/// Entry scene: decides from the command line whether to open the campaign map (the default) or go straight to a
/// battle (--skirmish, or the --autoplay / --connect switches the battle tooling already uses).
/// </summary>
public partial class Main : Node
{
    public const string CampaignScenePath = "res://scenes/Campaign.tscn";
    public const string BattleScenePath = "res://scenes/Battle.tscn";

    public override void _Ready()
    {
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

        string scene = campaign || !battle ? CampaignScenePath : BattleScenePath;
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, scene);
    }
}
