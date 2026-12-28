using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// A short dip to dark between scenes (title, map, battlefield), so a change of screen reads as one motion instead of
/// a cut. The veil lives on the tree's root, outside both scenes, and swallows clicks while it is up.
/// </summary>
public static partial class SceneFade
{
    private static bool _busy;
    internal static bool Busy => _busy;

    /// <summary>Fades out, changes to <paramref name="scenePath"/>, and fades the new scene in.</summary>
    public static void Go(SceneTree tree, string scenePath)
    {
        ArgumentNullException.ThrowIfNull(tree);
        if (UiFx.Still || _busy)
        {
            // Screenshot runs want still pictures, and a second request while fading must not stack veils.
            if (!_busy)
            {
                tree.ChangeSceneToFile(scenePath);
            }

            return;
        }

        _busy = true;
        var layer = new CanvasLayer { Layer = 128 };
        var veil = new ColorRect { Color = new Color(UiPalette.Void, 0f), MouseFilter = Control.MouseFilterEnum.Stop };
        veil.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(veil);
        tree.Root.AddChild(layer);
        Tween tween = layer.CreateTween();
        tween.TweenProperty(veil, "color:a", 1f, UiTheme.Normal).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(() =>
        {
            // A slow frame may consume an entire tween including its interval.
            // Start a fresh one only once the incoming scene is actually ready.
            tree.SceneChanged += Reveal;
            if (tree.ChangeSceneToFile(scenePath) != Error.Ok)
                Reveal();
        }));

        void Reveal()
        {
            tree.SceneChanged -= Reveal;
            Tween reveal = layer.CreateTween();
            reveal.TweenProperty(veil, "color:a", 0f, UiTheme.Slow).SetEase(Tween.EaseType.Out);
            reveal.TweenCallback(Callable.From(() =>
            {
                _busy = false;
                layer.QueueFree();
            }));
        }
    }
}
