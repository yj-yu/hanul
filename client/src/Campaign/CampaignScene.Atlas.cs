using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private bool _atlasActive;
    private Relief? _openedRelief;

    private sealed partial class MapLayer
    {
        private Atlas? _atlas;
        private double _rest;
        private bool _surveyed;

        internal bool OnBuilding(int region, Vector2 point) => _atlas?.OnBuilding(region, point) == true;

        public override void _Process(double delta)
        {
            _scene._run?.StepGateClashes((float)delta);
            // The live atlas sleeps while walking. A quiet gate can prepare
            // routes and individual rendering programs without entering it.
            if (!IsVisibleInTree())
            {
                _atlas?.Sleep();
                if (_scene._relief is { } relief && (!_surveyed || Atlas.Primer.Needed || _primer != null))
                    RestAtGate(relief, delta);
                return;
            }
            if (_primer != null) StopPrimer();
            if (_atlas == null && _scene._art is { Terrain: { } terrain } art &&
                TownSpatialView.ExplorationEnabled && terrain.GetShaderParameter("data").AsGodotObject() is ImageTexture data)
            {
                var relief = _scene._relief;
                // A quality switch between loading and the first map can
                // change the grid size. Only that case needs a read-back.
                if (relief == null || relief.Light != GameOptions.LowGraphics)
                {
                    using Image heights = data.GetImage();
                    using Image ids = art.Ids.GetImage();
                    relief = _scene.SampleRelief(art, heights, ids);
                }
                _atlas = new Atlas(_scene, art, relief);
                // Retain only the terrain samples. The atlas can modify
                // road clearance while fitting lanes to this campaign.
                _scene._openedRelief = relief with { Survey = null };
                Atlas.Primer.MapOpened();
            }
            // Release the first-paint guard even when the renderer can
            // only show the flat fallback. Queue once for a late reveal.
            if (_scene._relief != null)
            {
                _scene._relief = null;
                QueueRedraw();
            }
            _scene._atlasActive = _atlas != null;
            _atlas?.Frame((float)delta);
            _scene.ResolveMarchMarkers();
            _atlas?.RefreshGatePath();
        }
    }

    // The old painter still supplies the changing season, moving water,
    // borders and fog. Its visible crop becomes the albedo of one heightfield.
    // Labels, banners and orders keep their original logical pixel coordinates.
    private sealed partial class Atlas
    {
        private const int Margin = 20;
        private const float Tilt = 48f;
        private static readonly float Rise = Mathf.Sin(Mathf.DegToRad(Tilt));
        private readonly CampaignScene _scene;
        private readonly SubViewport _view = new() { OwnWorld3D = true, TransparentBg = true, GuiDisableInput = true };
        private readonly SubViewport _paint = new() { Disable3D = true, TransparentBg = true, GuiDisableInput = true };
        private readonly Camera3D _eye = new() { Projection = Camera3D.ProjectionType.Orthogonal, Far = 1800f };
        private readonly Node3D _land = new();
        private readonly Sprite2D _base, _border;
        private readonly ShaderMaterial _material;
        private readonly ShaderMaterial _lane;
        private readonly ShaderMaterial _shadow;
        private readonly Dictionary<(AtlasTown.Style Style, bool Seat, bool Night, bool Fortified, bool Compact), AtlasTown.Model> _models = new();
        private readonly (MeshInstance3D? Model, bool Seat, AtlasTown.Style? Style, AtlasTown.Model? Shape)[] _settlements;
        private readonly List<LaneBatch> _laneBatches;
        private bool? _night, _autumn, _winter;
        private readonly Sprite2D _surface;
        private int _density;
        private AtlasWoods.Detail _groveDetail;
        private readonly List<(MultiMesh Instances, bool Pine)> _woods = new();
        private Vector2 _centre;
        private float _zoom, _idle, _tilt;
        private bool _asleep = true;
        private long _tick = -1;
        private readonly bool[] _known;
        private int _territoryRevision;
        private float _sunHour = -1;
        private ulong _submittedAt;
        private int _lateFrames;
        private bool _slow, _low;

        // Screen pixels per model unit, shared with the garrison layout.
        // Keep a gap between neighbours at 8x, then reveal the upper eaves.
        internal static float TownScale(float unit) =>
            Mathf.Clamp(unit * 1.28f, .32f, 1.16f + 1.12f * Mathf.SmoothStep(.75f, 3.65f, unit));

        internal Atlas(CampaignScene scene, CampaignMapArt art, Relief relief)
        {
            _scene = scene;
            // Keep the chart in logical map units. Only the final geometry needs the finer
            // coverage of the high preset, including the outer edge of an individual roof.
            _density = GameOptions.SpatialRenderDensity;
            _view.Size = (Vector2I)MapFrame.Size * _density;
            _paint.Size = (Vector2I)MapFrame.Size + Vector2I.One * (2 * Margin);
            _view.AddChild(_paint);
            _base = new Sprite2D { Centered = false, Texture = art.Picture, Material = art.Terrain };
            _border = new Sprite2D { Centered = false, Texture = art.Ids, Material = art.Overlay,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            _paint.AddChild(_base);
            _paint.AddChild(_border);
            _view.AddChild(_eye);
            _view.AddChild(_land);
            scene._map!.AddChild(_view);
            _eye.Current = true;
            _eye.RotationDegrees = new Vector3(-Tilt, 0, 0);
            _material = new ShaderMaterial { Shader = LandProgram.Value };
            _material.SetShaderParameter("ink", _paint.GetTexture());
            _material.SetShaderParameter("open_sea", Sea);
            _material.SetShaderParameter("extent", (Vector2)_paint.Size);
            _lane = new ShaderMaterial { Shader = LaneProgram.Value };
            _shadow = new ShaderMaterial { Shader = ShadowProgram.Value };
            _surface = new Sprite2D
            {
                Centered = false, Texture = _view.GetTexture(), TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Scale = Vector2.One / _density,
            };
            var clip = scene._clip!;
            clip.AddChild(_surface);
            clip.MoveChild(_surface, scene._map.GetIndex());
            scene._picture!.Hide();
            scene._territory!.Hide();

            _laneBatches = LayOutLand(art, relief);
            _known = new bool[scene._regionPixels.Length];
            _settlements = new (MeshInstance3D?, bool, AtlasTown.Style?, AtlasTown.Model?)[_known.Length];
            for (int r = 0; r < scene._regionPixels.Length; r++)
            {
                var data = scene.World.RegionData(r);
                if (data.IsSea) continue;
                var town = new MeshInstance3D { Position = At(scene._regionPixels[r]) };
                town.RotationDegrees = new Vector3(0, TownYaw(r), 0);
                _land.AddChild(town);
                _settlements[r] = (town, data.Capital || scene._seats.Contains(r), null, null);
            }
        }

        internal bool OnBuilding(int region, Vector2 point)
        {
            ref var town = ref _settlements[region];
            if (_zoom <= 0 || town.Shape is not { } shape || town.Model is not { Visible: true } model
                || !_known[region]) return false;
            // Use the centre of the actual viewport pixel. After the camera
            // transform the orthographic view has +Y up and no perspective.
            Vector2 centre = ((point * _density).Floor() + Vector2.One * .5f) / _density;
            Vector2 sample = (centre - MapFrame.GetCenter()) / _zoom;
            return shape.Covers(_eye.GlobalTransform.AffineInverse() * model.GlobalTransform, new(sample.X, -sample.Y));
        }

        internal void Sleep()
        {
            if (_asleep) return;
            _asleep = true;
            _view.RenderTargetUpdateMode = _paint.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        }

        // Only a still chart can reuse the previous colour and depth. The
        // parent keeps moving the weather, armies, travellers and pointer.
        private bool NeedsSurface(float seconds, bool changed)
        {
            bool low = GameOptions.LowGraphics;
            if (_asleep || _low != low)
            {
                _low = low;
                _submittedAt = 0;
                _lateFrames = 0;
                _slow = false;
                changed = true;
            }

            // Measure real time from a submission to the next process call,
            // even with a fixed simulation step. Never count a reused frame
            // as a fast draw or the pacing would switch itself on and off.
            ulong now = Time.GetTicksUsec();
            bool consecutive = _submittedAt != 0;
            if (!low && consecutive)
            {
                ulong elapsed = now - _submittedAt;
                if (elapsed >= 60_000) _lateFrames = Math.Min(3, _lateFrames + 1);
                else if (elapsed <= 42_000) _lateFrames = Math.Max(0, _lateFrames - 1);
                if (_lateFrames == 3) _slow = true;
                else if (_lateFrames == 0) _slow = false;
            }
            _submittedAt = 0;
            _idle += seconds;
            if (!changed)
            {
                // Preserve the usual cadence at 60/120 Hz and in light mode.
                // After repeated overruns, leave one frame for input and the
                // moving foreground between ambient-only background draws.
                if (_idle < (low ? .16f : .045f)) return false;
                if (_slow && consecutive && !_returning &&
                    (_watch is not { } watch || _scene.VisibleSally(watch) == null)) return false;
            }
            _idle = 0;
            _submittedAt = now;
            return true;
        }

        internal void Frame(float seconds)
        {
            float zoom = _scene._zoom;
            float unit = _scene._fitScale * zoom;
            Vector2 centre = _scene._camera;
            bool densityChanged = _density != GameOptions.SpatialRenderDensity;
            if (densityChanged)
            {
                _density = GameOptions.SpatialRenderDensity;
                _view.Size = (Vector2I)MapFrame.Size * _density;
                _surface.Scale = Vector2.One / _density;
            }
            bool resized = zoom != _zoom || densityChanged;
            bool moved = _asleep || centre != _centre || resized;
            var tick = _scene.World.Tick;
            int revision = _scene._art!.TerritoryRevision;
            bool territoryChanged = revision != _territoryRevision;
            bool discovery = false;
            if (_asleep || tick != _tick || territoryChanged)
                for (int r = 0; r < _known.Length; r++)
                {
                    bool known = _scene.MapKnowsRegion(r);
                    discovery |= known != _known[r];
                    _known[r] = known;
                }
            if (_scene._life != null) _scene._life.KnownRegions = _known;
            if (_scene._marks != null) _scene._marks.KnownRegions = _known;
            if (discovery)
            {
                _scene.MeasureTownSpacing(_known);
                _scene._regionProjection = default;
                _scene._armyPlacementStamp = _scene._marchMarkerStamp = null;
                // The first visible frame and the next click must use the same
                // roofs, troop markers, pursuit signs and gate footprint.
                _scene._commandView = null;
                _scene.UpdateCommandAtlas();
            }
            bool watchChanged = PlaceGateWatch();
            float hour = _scene.MapHour;
            bool night = Daylight.IsNight(hour);
            bool autumn = _scene._seasonAutumn > .5f;
            bool winter = _scene._seasonWinter > .5f;
            if (!NeedsSurface(seconds, watchChanged || moved || territoryChanged || discovery ||
                tick != _tick || hour != _sunHour || _night != night || _autumn != autumn || _winter != winter)) return;
            _view.RenderTargetUpdateMode = _paint.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            if (moved)
            {
                var original = _scene._picture!;
                _base.Position = _border.Position = original.Position + Vector2.One * Margin;
                const float distance = 800f;
                float tilt = CameraTilt(zoom);
                // Translation alone must not invalidate the transform of the
                // entire terrain subtree. Recheck reduced motion on a pan.
                if (resized || _asleep || _tilt != tilt)
                {
                    _tilt = tilt;
                    _base.Scale = _border.Scale = original.Scale;
                    _base.TextureFilter = original.TextureFilter;
                    _eye.Size = MapFrame.Size.Y / zoom;
                    // Zoom in towards the façades. Compensate only the ground
                    // plane so the eaves and hills show real depth parallax.
                    float stretch = Rise / Mathf.Sin(Mathf.DegToRad(tilt));
                    _eye.RotationDegrees = new Vector3(-tilt, 0f, 0f);
                    // Keep even the highest peak inside the padded texture crop.
                    float reliefScale = Mathf.Min(1f, 4f / zoom);
                    _land.Scale = new Vector3(1f, reliefScale, stretch);
                    // Tighten orthographic depth with the view. At 39 degrees
                    // the half-frame occupies 145/zoom in depth, leaving over
                    // 100 projected pixels of lift for roofs, trees and summits.
                    float reach = 320f / zoom;
                    _eye.Near = distance - reach;
                    _eye.Far = distance + reach;
                    _lane.SetShaderParameter("depth_floor", reach / 32768f);
                    _material.SetShaderParameter("zoom", zoom);
                }
                _eye.Position = At(centre) * _land.Scale + _eye.Basis.Z * distance;
                _material.SetShaderParameter("centre", centre);
            }
            if (_sunHour != hour)
            {
                float moonlight = 1f - Mathf.SmoothStep(.5f, .99f, Daylight.Tint(hour).G);
                _material.SetShaderParameter("night", moonlight);
                _lane.SetShaderParameter("night", moonlight);
                _sunHour = hour;
            }
            if (resized)
            {
                // The mesh spans the whole levelled shoulder. Contract just
                // its transverse offsets, preserving every bend and junction.
                float width = Math.Min(4.2f, 1.75f + .59f * unit);
                float shoulderWidth = 2f * Shoulder * Math.Min(1f, _scene._fitScale) * zoom;
                _lane.SetShaderParameter("breadth", Math.Min(1f, width / shoulderWidth));
            }
            if (moved || _night != night || discovery || territoryChanged ||
                _tick / Hanul.Sim.Campaign.CampaignWorld.TicksPerDay != _scene.World.Day)
            {
                // Pan in from the coast without building every roof on the
                // continent. A settlement keeps its culture if it changes hands.
                float vertical = _land.Scale.Y;
                for (int r = 0; r < _settlements.Length; r++)
                {
                    ref var town = ref _settlements[r];
                    if (town.Model is not { } model) continue;
                    bool seat = town.Seat;
                    bool visible = _known[r] && (unit >= .29f || seat)
                        && RegionDrawBounds.HasPoint(_scene.Screen(_scene._regionPixels[r]));
                    bool wasVisible = model.Visible;
                    if (wasVisible != visible) model.Visible = visible;
                    if (!visible) continue;
                    bool fortified = !seat && _scene.World.WallsOf(r) >= Hanul.Sim.Campaign.CampaignBattles.TownSiegeWalls;
                    float scale = _scene.SettlementScale(r, seat);
                    bool compact = scale < (seat ? .86f : 1.03f);
                    var style = (town.Style ??= AtlasTown.ForRegion(_scene.World, r)).ForScale(compact);
                    var key = (style, seat, night, fortified, compact);
                    if (!_models.TryGetValue(key, out var shape))
                        _models.Add(key, shape = BuildTown(style, seat, night, fortified, compact));
                    if (!ReferenceEquals(town.Shape, shape))
                    {
                        town.Shape = shape;
                        model.Mesh = shape.Mesh;
                        _scene._lastRegionPick = null;
                    }
                    // Keep checking the walls even while paused. Only the
                    // lens and spacing can resize an already visible town.
                    if (!wasVisible || resized || discovery || _asleep)
                    {
                        float size = scale / zoom;
                        model.Scale = new Vector3(size, size / vertical, size);
                    }
                }
            }
            if (moved || discovery) ShowLanes(unit, discovery);
            SetGateTransform(zoom, watchChanged || moved || discovery);
            float grovePixels = _groveCell * zoom;
            var detail = grovePixels < 3.8f ? AtlasWoods.Detail.Distant
                : !GameOptions.LowGraphics && grovePixels >= 8f ? AtlasWoods.Detail.Undergrowth
                : AtlasWoods.Detail.Pair;
            if (_autumn != autumn || _winter != winter || _night != night || _groveDetail != detail)
                foreach (var (instances, pine) in _woods)
                    instances.Mesh = AtlasWoods.Build(pine, autumn, winter, night, detail);
            if (moved || discovery) ShowLandscape(zoom, _asleep || discovery || resized);
            _tick = tick;
            _territoryRevision = revision;
            _asleep = false;
            _centre = centre;
            _zoom = zoom;
            _night = night;
            _autumn = autumn;
            _winter = winter;
            _groveDetail = detail;
        }

        // With z expanded by 1/sin(tilt), the orthographic image of any
        // zero-height point is exactly Screen(fit), including during pan/zoom.
        private static Vector3 At(Vector2 fit, float height = 0f) => new(fit.X, height, fit.Y / Rise);

        // Each cached silhouette gets a single apron beneath its stone base.
        // It shares the town's depth, discovery mask and orientation and never
        // touches the rest of the map when the town is out of view.
        private AtlasTown.Model BuildTown(AtlasTown.Style style, bool seat, bool night, bool fortified, bool compact)
        {
            var town = AtlasTown.Build(style, seat, night, fortified, compact);
            if (GameOptions.LowGraphics) return town;
            var mesh = town.Mesh;
            float x = seat ? 20 : 16, z = seat ? 15 : 12;
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[]
            {
                new(-x, .04f, 1 - z), new(x, .04f, 1 - z), new(x, .04f, 1 + z), new(-x, .04f, 1 + z)
            };
            arrays[(int)Mesh.ArrayType.TexUV] = new Vector2[] { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) };
            arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 2, 3, 0 };
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, _shadow);
            return town;
        }

        private const string ShadowShader = """
            shader_type spatial;
            render_mode unshaded, cull_disabled;
            void fragment() {
                vec2 edge = abs(UV);
                float rim = length(max(edge - vec2(.46), vec2(0.0)));
                ALBEDO = vec3(.048, .058, .12);
                ALPHA = .58 * (1.0 - smoothstep(.14, .52, rim));
            }
            """;

        private const string LandShader = """
            shader_type spatial;
            render_mode unshaded, cull_disabled;
            uniform sampler2D ink : source_color, filter_nearest, repeat_disable;
            uniform vec4 open_sea : source_color;
            uniform vec2 centre;
            uniform vec2 extent;
            uniform float zoom;
            uniform float night;
            void vertex() {
                UV = vec2(.5) + (UV - centre) * zoom / extent;
            }
            void fragment() {
                // The paint viewport stores premultiplied colour. Fade
                // only the chart, never the sea surrounding its edges.
                vec4 chart = texture(ink, UV);
                vec3 paint = chart.rgb;
                // UV2 carries signed sun and sky exposure across the original
                // relief. A zoom compresses physical height, never the light.
                float slope = UV2.x * mix(.80, 1.0, smoothstep(2.0, 9.0, zoom));
                float light = clamp(1.025 + slope + UV2.y, .70, 1.25);
                vec3 air = vec3(1.0 + slope * .19, 1.0, 1.0 - slope * .27);
                float grey = dot(paint, vec3(.25, .59, .16));
                vec3 moon = mix(paint, vec3(grey), .28) * vec3(.72, .91, 1.12) + vec3(.018, .034, .061) * chart.a;
                ALBEDO = mix(paint * air * light, moon * mix(1.0, light, .72), night)
                    + open_sea.rgb * (1.0 - chart.a);
            }
            """;
    }
}
