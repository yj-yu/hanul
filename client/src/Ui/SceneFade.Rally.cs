using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client.Ui;

public static partial class SceneFade
{
    // A watch leaves from a live street and usually returns to that exact
    // place one step later. Keep that one scene, never a cache of past towns.
    internal static void LeaveRoad(CampaignScene road, FieldView field)
    {
        var tree = road.GetTree();
        if (UiFx.Still || tree.CurrentScene != road || DisplayServer.GetName() == "headless"
            || Array.Exists(OS.GetCmdlineUserArgs(), arg => arg == "--auto-return")
            || !field.RallyFraming(out var landscape, out var tint, out var frame, out var focus, out bool followsCart)
            || landscape == null)
        {
            Go(tree, Main.BattleScenePath);
            return;
        }

        // Esc may pause the tree on the first frame of battle. The reveal
        // must finish over the pause menu too.
        var crossing = new Crossing { Layer = 128, ProcessMode = Node.ProcessModeEnum.Always };
        tree.Root.AddChild(crossing);
        crossing.Depart(road, field, landscape, tint, frame, focus, followsCart);
    }

    private sealed partial class Crossing : CanvasLayer
    {
        private readonly ColorRect _curtain = new()
        {
            Color = new Color(UiPalette.Void, 0f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        private readonly TextureRect _landscape = new()
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        private readonly List<CanvasLayer> _layers = new();
        private CampaignScene _road = null!;
        private FieldView _field = null!;
        private BattleScene _battle = null!;
        private Rect2 _street;
        private ProcessModeEnum _normal;

        internal void Depart(CampaignScene road, FieldView field, Texture2D world, Material? tint,
            Rect2 frame, Vector2 focus, bool followsCart)
        {
            _busy = true;
            _road = road;
            _field = field;
            _normal = road.ProcessMode;
            road.ProcessMode = ProcessModeEnum.Disabled;
            field.OutdoorView?.PauseOpeningFrame();

            _curtain.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            AddChild(_curtain);
            _curtain.AddChild(_landscape);
            _street = frame;
            _landscape.Position = frame.Position;
            _landscape.Size = frame.Size;
            _landscape.Texture = world;
            _landscape.Material = tint;

            var approach = CreateTween();
            approach.TweenProperty(_curtain, "color:a", 1f, UiTheme.Normal);
            if (!GameOptions.ReduceCameraMotion)
            {
                // The watch starts behind the line on the left. Keep the
                // axle there as the road opens, leaving the battle camera
                // and the first clickable frame alone.
                var screen = road.GetViewportRect();
                var aim = followsCart
                    ? screen.Position + screen.Size * new Vector2(.197f, .48f)
                    : screen.GetCenter();
                bool match = followsCart && field.OutdoorView?.CanFrameRally == true;
                Frame(approach.Parallel(), Cover(screen, focus, aim, match), UiTheme.Normal);
                if (followsCart) field.AlignRallyRoad(approach, UiTheme.Normal);
            }
            approach.TweenCallback(Callable.From(EnterBattle));
        }

        private Rect2 Cover(Rect2 screen, Vector2 focus, Vector2 aim, bool alignAxle = false)
        {
            var ratio = screen.Size / _street.Size;
            float zoom = Mathf.Max(ratio.X, ratio.Y);
            var before = focus - _street.Position;
            var after = _street.End - focus;
            if (alignAxle && before.X >= 1f && before.Y >= 1f && after.X >= 1f && after.Y >= 1f)
            {
                // Match the same point on the live road and field in either
                // direction. Leave room on all four sides. If the cart is
                // near an edge, get as close as the framing limit allows.
                Vector2 leftTop = (aim - screen.Position) / before;
                Vector2 rightBottom = (screen.End - aim) / after;
                float needed = Mathf.Max(Mathf.Max(leftTop.X, leftTop.Y), Mathf.Max(rightBottom.X, rightBottom.Y));
                zoom = Mathf.Clamp(needed, zoom, zoom * 1.9f);
            }
            var size = _street.Size * zoom;
            var corner = aim - before * zoom;
            return new Rect2(corner.Clamp(screen.End - size, screen.Position), size);
        }

        private Rect2 ReturnFrame(Rect2 screen)
        {
            if (TownSpatialView.SteadyCamera) return _street;
            if (_battle.RallyReturnAxle() is { } aim && _field.ReturningCartUv() is { } uv)
            {
                var focus = _street.Position + _street.Size * uv;
                if (screen.HasPoint(focus)) return Cover(screen, focus, aim, alignAxle: true);
            }
            return Cover(screen, _street.GetCenter(), screen.GetCenter());
        }

        private void Frame(Tween tween, Rect2 target, double duration)
        {
            tween.TweenProperty(_landscape, "position", target.Position, duration).SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
            tween.Parallel().TweenProperty(_landscape, "size", target.Size, duration).SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
        }

        private void EnterBattle()
        {
            var tree = GetTree();
            // Canvas layers render independently of the map's visibility.
            foreach (var node in _road.FindChildren("*", "CanvasLayer", true, false))
            {
                if (node is not CanvasLayer { Visible: true } layer) continue;
                _layers.Add(layer);
                layer.Hide();
            }
            _road.Hide();
            _battle = GD.Load<PackedScene>(Main.BattleScenePath).Instantiate<BattleScene>();
            _battle.ReturnToRoad = Return;
            _battle.TreeExiting += Abandon;
            tree.Root.AddChild(_battle);
            tree.CurrentScene = _battle;

            // When the picture fills the screen, fade only that picture.
            // A second fading background would darken both scenes halfway.
            if (!GameOptions.ReduceCameraMotion) _curtain.Color = new Color(UiPalette.Void, 0f);
            // As in Go, only start revealing once the incoming scene is ready.
            var reveal = CreateTween();
            // The shared scene already has its terrain in view. Leave the
            // field readable for a full draw before the first order.
            reveal.TweenProperty(_curtain, "modulate:a", 0f, 0.30);
            reveal.TweenCallback(Callable.From(() =>
            {
                Hide();
                _busy = false;
            }));
        }

        private void Return()
        {
            // Finish has committed the result. Restage the survivors offscreen
            // before the image comes back, even if a cart has been lost.
            if (!_road.ResumeRallyRoad())
            {
                Go(GetTree(), Main.CampaignScenePath);
                return;
            }

            _busy = true;
            // Keep the last displayed result still while the two pictures
            // overlap, even if Enter arrived during the automatic close-up.
            _battle.SetProcess(false);
            if (_field.OutdoorView is { } view)
            {
                view.HoldOpeningFrame();
                _landscape.Texture = view.LandscapeTexture;
                _landscape.Material = view.TransitionGrade(_landscape.Material as ShaderMaterial);
            }
            var gate = ReturnFrame(_road.GetViewportRect());
            _curtain.Color = new Color(UiPalette.Void, TownSpatialView.SteadyCamera ? 1f : 0f);
            _landscape.Position = gate.Position;
            _landscape.Size = gate.Size;
            Show();
            var approach = CreateTween();
            approach.TweenProperty(_curtain, "modulate:a", 1f, UiTheme.Normal);
            approach.TweenCallback(Callable.From(EnterRoad));
        }

        private void EnterRoad()
        {
            var tree = GetTree();
            _battle.TreeExiting -= Abandon;
            _battle.ReturnToRoad = null;
            tree.CurrentScene = _road;
            _battle.QueueFree();
            tree.Root.RemoveChild(_battle);
            _road.Show();
            foreach (var layer in _layers) layer.Show();
            _curtain.Color = new Color(UiPalette.Void, 1f);
            var reveal = CreateTween();
            reveal.TweenProperty(_curtain, "color:a", 0f, UiTheme.Slow);
            if (!TownSpatialView.SteadyCamera)
                Frame(reveal.Parallel(), _street, UiTheme.Slow);
            reveal.TweenCallback(Callable.From(() =>
            {
                _road.ProcessMode = _normal;
                _busy = false;
                QueueFree();
            }));
        }

        // Loading another save, quitting to the title or returning to a
        // different region takes the usual route. Drop the parked scene too.
        private void Abandon()
        {
            if (IsInstanceValid(_road) && _road.IsInsideTree()) _road.QueueFree();
            QueueFree();
        }
    }
}
