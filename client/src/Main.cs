using Godot;

namespace Hanul.Client;

/// <summary>
/// Entry scene: decides from the command line whether to open the campaign map (--campaign), the hero setup (--hero-setup), go straight to a
/// battle (--skirmish, or the --autoplay / --connect switches the battle tooling already uses) or, with no switch,
/// show the title screen.
/// </summary>
public partial class Main : Node
{
    public const string CampaignScenePath = "res://scenes/Campaign.tscn";
    public const string BattleScenePath = "res://scenes/Battle.tscn";
    public const string TitleScenePath = "res://scenes/Title.tscn";
    public const string HeroSetupScenePath = "res://scenes/HeroSetup.tscn";

    public override void _Ready()
    {
        CrashGuard.Install(GetTree());
        GamepadBridge.Install(GetTree());
        TouchDeck.Install(GetTree());
        Ui.ClipTips.Install(GetTree());
        GameOptions.Load();
        Ui.Widgets.InstallTheme(GetTree().Root);
        bool campaign = false;
        bool battle = false;
        bool heroSetup = false;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg is "--campaign" or "--cloudtower-walk")
            {
                campaign = true;
            }
            else if (arg.StartsWith("--portrait-life=", System.StringComparison.Ordinal))
            {
                PortraitLifePreview.Open(GetTree(), arg["--portrait-life=".Length..]);
                return;
            }
            else if (arg == "--hero-setup")
            {
                heroSetup = true;
            }
            else if (arg == "--skirmish" || arg == "--autoplay" || arg.StartsWith("--connect=", System.StringComparison.Ordinal))
            {
                battle = true;
            }
        }

        // A build without its content folder cannot run at all: say so on screen instead of failing later in a scene.
        try
        {
            _ = ContentPaths.Loader();
        }
        catch (System.IO.DirectoryNotFoundException ex)
        {
            ShowFatal(Loc.T("게임 데이터(content 폴더)를 찾을 수 없습니다.\n압축을 푼 폴더 그대로, 실행 파일 옆에 content 폴더가 있어야 합니다."), ex.Message);
            return;
        }

        string scene = heroSetup ? HeroSetupScenePath : campaign ? CampaignScenePath : battle ? BattleScenePath : TitleScenePath;
        SceneTree tree = GetTree();
        if (scene != BattleScenePath && !TouchDeck.Portrait && Campaign.TownSpatialView.ExplorationEnabled)
        {
            // The first scene can take several seconds to construct. Let the
            // renderer start on the same landscape as the title instead of an
            // empty viewport. The title takes ownership of that very camera.
            if (scene != TitleScenePath) ContentPaths.PrepareSelection();
            Callable.From(() => Campaign.JourneyVista.Enter(tree, scene)).CallDeferred();
        }
        else tree.CallDeferred(SceneTree.MethodName.ChangeSceneToFile, scene);
    }

    /// <summary>A plain screen for a problem the game cannot get past: what went wrong, the log file, and Esc to quit.</summary>
    private void ShowFatal(string message, string detail)
    {
        GD.PushError($"{message} {detail}");
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(new ColorRect { Color = new Color("#0d0b14"), Size = new Vector2(640, 360) });
        var label = new Label
        {
            Text = $"{message}\n\n{detail}\n\n" + Loc.F("로그: {0}", CrashGuard.ErrorLogPath) + "\n\n" + Loc.T("Esc 또는 Enter: 종료"),
            Position = new Vector2(24, 24),
            Size = new Vector2(592, 312),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        PixelFont.Apply(label, small: true);
        layer.AddChild(label);
        _fatal = true;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_fatal && @event is InputEventKey { Pressed: true, Keycode: Key.Escape or Key.Enter or Key.KpEnter })
        {
            GetTree().Quit(1);
        }
    }

    private bool _fatal;
}
