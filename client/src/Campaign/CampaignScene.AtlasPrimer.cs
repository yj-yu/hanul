using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private sealed partial class MapLayer
    {
        private Atlas.Primer? _primer;
        private Vector2? _restPointer;

        private void RestAtGate(Relief relief, double delta)
        {
            bool resting = _scene._fieldView is { RestingAtGate: true }
                && _scene._run is { Time.PlayerPaused: true, Autoplay: false, AwaitingBattle: null, FightingElsewhere: false }
                && !SceneFade.Busy && !CampaignHandoff.Active && !Input.IsAnythingPressed();
            _rest = resting ? _rest + Math.Min(.05, delta) : 0;

            // Keep the CPU survey independent of cursor movement. Neither
            // survey nor shader preparation holds up a request for the map.
            if (!_surveyed)
            {
                if (_rest < .25) return;
                var survey = relief.Survey ??= new Atlas.RoadSurvey(relief);
                _surveyed = survey.Advance(_scene, relief, finish: false);
                return;
            }
            if (!resting || !Atlas.Primer.Needed)
            {
                _restPointer = null;
                if (_primer != null) StopPrimer();
                return;
            }
            Vector2 pointer = GetViewport().GetMousePosition();
            if (_restPointer != pointer)
            {
                _restPointer = pointer;
                _rest = 0;
                return;
            }
            if (_rest < .25 || _scene._art is not { Terrain: not null } art) return;
            // WarmApproach has first claim on the next offscreen draw.
            if (_scene._approachingTown >= 0 && !_scene._approachReady && !_scene._approachFailed) return;
            try
            {
                if (_primer == null)
                {
                    _primer = new Atlas.Primer();
                    TreeExiting += StopPrimer;
                }
                _primer.DrawNext(this, art);
                // Give the live field at least one frame between passes.
                _rest = .15;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // An optional offscreen pass must not take down the live view
                // or retry every frame on a renderer that cannot perform it.
                Atlas.Primer.MapOpened();
                StopPrimer();
                GD.PushWarning($"Could not prepare map rendering: {error.Message}");
            }
        }

        private void StopPrimer()
        {
            TreeExiting -= StopPrimer;
            _primer?.Release();
            _primer = null;
        }
    }

    private sealed partial class Atlas
    {
        private static readonly Lazy<Shader> LandProgram = new(() => new Shader { Code = LandShader });
        private static readonly Lazy<Shader> LaneProgram = new(() => new Shader { Code = LaneShader });
        private static readonly Lazy<Shader> ShadowProgram = new(() => new Shader { Code = ShadowShader });

        // The compatibility renderer first links a program on submission.
        // Keep progress for the process, but never retain a scene or its
        // textures. Interrupting this sequence only leaves later passes cold.
        internal sealed class Primer
        {
            private enum Pass { Terrain, Border, Relief, Lane, Shadow, Colour, Done }
            private static Pass _next;
            internal static bool Needed => _next != Pass.Done;
            internal static void MapOpened() => _next = Pass.Done;

            private readonly SubViewport _view = Target();
            private readonly SubViewport _paint = Target();
            private readonly Sprite2D _paper = new() { TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            private MeshInstance3D? _sample;
            private Pass? _submitted;

            private static SubViewport Target() => new()
            {
                OwnWorld3D = true, TransparentBg = true, GuiDisableInput = true,
                Size = new Vector2I(32, 16),
                RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            };

            internal void DrawNext(Node parent, CampaignMapArt art)
            {
                if (_submitted.HasValue || !Needed) return;
                if (_next == Pass.Shadow && GameOptions.LowGraphics) _next = Pass.Colour;
                if (!_view.IsInsideTree())
                {
                    _paint.Disable3D = true;
                    _paint.AddChild(_paper);
                    _view.AddChild(_paint);
                    parent.AddChild(_view);
                }

                bool canvas = _next is Pass.Terrain or Pass.Border;
                if (canvas)
                {
                    // A full-size sprite centred on a tiny buffer submits
                    // the actual texture and shader, sampling just the crop.
                    _paper.Texture = _next == Pass.Terrain ? art.Picture : art.Ids;
                    _paper.Material = _next == Pass.Terrain ? art.Terrain : art.Overlay;
                }
                else
                {
                    DrawSpatial();
                }
                _submitted = _next;
                RenderingServer.FramePostDraw += OnDrawn;
                (canvas ? _paint : _view).RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            }

            private void DrawSpatial()
            {
                if (_sample == null)
                {
                    var camera = new Camera3D
                    {
                        Projection = Camera3D.ProjectionType.Orthogonal,
                        RotationDegrees = new Vector3(-Tilt, 0, 0),
                        Size = 2f, Current = true,
                    };
                    camera.Position = camera.Basis.Z * 10f;
                    _view.AddChild(camera);
                    // Land and lanes use the same position, UV and UV2
                    // format. This two-triangle strip has no real region.
                    var strip = new LaneBatch { Known = 1 };
                    strip.Links.Add((0, 0, true, [Vector2.Left, Vector2.Right], default));
                    _sample = new MeshInstance3D { Mesh = LaneMesh(strip, .55f) };
                    _view.AddChild(_sample);
                }

                switch (_next)
                {
                    case Pass.Relief:
                        var land = new ShaderMaterial { Shader = LandProgram.Value };
                        land.SetShaderParameter("ink", _paint.GetTexture());
                        land.SetShaderParameter("extent", (Vector2)_paint.Size);
                        land.SetShaderParameter("zoom", 1f);
                        land.SetShaderParameter("open_sea", Sea);
                        _sample.MaterialOverride = land;
                        break;
                    case Pass.Lane:
                        _sample.MaterialOverride = new ShaderMaterial { Shader = LaneProgram.Value };
                        break;
                    case Pass.Shadow:
                        _sample.Mesh = new PlaneMesh();
                        _sample.MaterialOverride = new ShaderMaterial { Shader = ShadowProgram.Value };
                        break;
                    case Pass.Colour:
                        // A compact town has the same unlit vertex colours
                        // as the groves. Exercise plain and instanced draws.
                        var town = AtlasTown.Build(default, false, false, compact: true).Mesh;
                        Basis scale = Basis.Identity.Scaled(Vector3.One * .06f);
                        _sample.MaterialOverride = null;
                        _sample.Mesh = town;
                        _sample.Transform = new Transform3D(scale, Vector3.Left);
                        var batch = new MultiMesh
                        {
                            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                            Mesh = town, InstanceCount = 1,
                        };
                        batch.SetInstanceTransform(0, new Transform3D(scale, Vector3.Right));
                        _view.AddChild(new MultiMeshInstance3D { Multimesh = batch });
                        break;
                }
            }

            private void OnDrawn()
            {
                RenderingServer.FramePostDraw -= OnDrawn;
                if (_submitted == _next && Needed) _next++;
                _submitted = null;
            }

            internal void Release()
            {
                if (_submitted.HasValue) RenderingServer.FramePostDraw -= OnDrawn;
                _submitted = null;
                if (!GodotObject.IsInstanceValid(_view) || !_view.IsInsideTree()) return; // The exiting tree owns its children.
                _paint.RenderTargetUpdateMode = _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
                _view.QueueFree();
            }
        }
    }
}
