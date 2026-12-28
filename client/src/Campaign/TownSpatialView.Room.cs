using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal bool RoomView { get; init; }
    private Rect2 _roomBounds;
    private float _roomWallHeight;
    private Vector3? _roomRotation;
    private Vector2 _roomFocus;
    internal readonly record struct RoomLens(Vector2 Feet, float Size);
    private RoomLens? _roomEntry;
    private Vector2 _entryHero;
    private float _entryProgress;
    private float _entryRate;
    private const float RoomYaw = 9f;
    private float _talkBlend;
    private float _meetingBlend;
    private Vector2 _meetingAnchor;
    private float _talkYaw;
    private Vector2 _talkMidpoint;
    private bool _acrossRoom;
    private Vector2 _roomKeeper;
    private float _callExtent;
    private float _restBlend;
    private Vector2 _restCentre;
    private float RoomCallWeight => _callExtent * (1f - _meetingBlend);
    private float _roomLightHour = -1f;
    private Godot.Environment? _roomEnvironment;
    private ShaderMaterial? _sanctuaryLight;
    private readonly List<OmniLight3D> _roomWindows = new();
    private readonly List<(OmniLight3D Light, float Strength)> _roomLamps = new();

    internal void PresentRoom(Image floor, Image wall, Rect2 bounds, IReadOnlyList<RoomProp> fixtures,
        TownStyleDef? style, string? venue, Vector2 keeper, RoomLens? entry)
    {
        _roomBounds = bounds;
        _roomKeeper = keeper;
        _roomRotation = null;
        _roomWallHeight = wall.GetHeight();
        _meetingBlend = _talkBlend = _restBlend = 0f;
        _baseCameraYaw = RoomYaw;
        _baseCameraTilt = 32f;
        _roomLightHour = -1f;
        _roomWindows.Clear();
        _roomLamps.Clear();
        _sanctuaryLight = null;
        ResetCamera();
        _roomEntry = entry;
        _entryProgress = 0f;
        _entryRate = 0.9f;
        _wayfinder = null;

        foreach (Node child in _fortifications.GetChildren())
        {
            _fortifications.RemoveChild(child);
            child.QueueFree();
        }

        StandardMaterial3D wallMaterial = RoomMaterial(wall, new Color(0.84f, 0.81f, 0.78f));
        _ground.Mesh = new PlaneMesh { Size = new Vector2(bounds.Size.X, bounds.Size.Y * DepthScale) };
        _ground.Position = Spatial(bounds.GetCenter());
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(bounds.Size.X, _roomWallHeight), Material = wallMaterial },
            Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.Position.Y), _roomWallHeight / 2f),
        });

        var edgeMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color("#63473f"),
            Roughness = 0.92f,
        };
        float depth = bounds.Size.Y * DepthScale;
        var slab = new BoxMesh { Size = new Vector3(bounds.Size.X + 2f, 4.4f, depth + 1.8f), Material = edgeMaterial };
        _fortifications.AddChild(new MeshInstance3D { Mesh = slab, Position = Spatial(bounds.GetCenter(), -2.55f) });
        AddRoomStage(bounds, style);
        var backing = new BoxMesh { Size = new Vector3(bounds.Size.X + 1.5f, _roomWallHeight, 2.7f), Material = edgeMaterial };
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = backing,
            Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.Position.Y - 1.22f), _roomWallHeight / 2f),
        });
        var side = new BoxMesh { Size = new Vector3(3f, 8.2f, depth), Material = edgeMaterial };
        foreach (float x in new[] { bounds.Position.X, bounds.End.X })
        {
            _fortifications.AddChild(new MeshInstance3D { Mesh = side, Position = Spatial(new Vector2(x, bounds.GetCenter().Y), 2f) });
        }
        var threshold = new BoxMesh { Size = new Vector3(30f, 3f, 5f), Material = edgeMaterial };
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = threshold,
            Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.End.Y), -1.6f),
        });
        AddRoomArchitecture(bounds, style);
        AddRoomFixtures(fixtures, style, venue);
        if (venue == "temple")
        {
            AddSanctuaryWindowLight(bounds);
        }
        foreach (float frac in RoomWindowFractions)
        {
            var light = new OmniLight3D
            {
                Position = Spatial(bounds.Position + new Vector2(bounds.Size.X * frac, 8f), _roomWallHeight * 0.56f),
                LightColor = new Color("#f4dfb3"),
                LightEnergy = 0f,
                OmniRange = 79f,
                OmniAttenuation = 1.25f,
                ShadowEnabled = false,
            };
            _fortifications.AddChild(light);
            _roomWindows.Add(light);
        }
        // Light spilling from the pair of lamps on the veranda also falls on the
        // indoor floor. One light for both lamps keeps the low-end path cheap.
        AddRoomFixtureLight(new Vector2(bounds.GetCenter().X, bounds.End.Y - 4f),
            19f, new Color("#ffbd78"), 90f, 0.76f);
        _ground.MaterialOverride = _floorLight = LitRoomFloor(floor, bounds, fixtures, keeper);
        AddRoomWindowFloor(bounds);
    }

    private void AddSanctuaryWindowLight(Rect2 bounds)
    {
        // Place the light in room space so it stays attached to the window as the camera moves.
        var window = bounds.Position + new Vector2(bounds.Size.X * 0.425f, 4.5f);
        var pool = window + new Vector2(23f, 61f);
        var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        Quad(Spatial(window + Vector2.Left * 5.2f, _roomWallHeight * 0.68f),
            Spatial(window + Vector2.Right * 5.2f, _roomWallHeight * 0.68f),
            Spatial(pool + Vector2.Left * 18f, 0.18f), Spatial(pool + Vector2.Right * 18f, 0.18f));
        Quad(Spatial(pool + new Vector2(-18f, -23f), 0.18f), Spatial(pool + new Vector2(18f, -23f), 0.18f),
            Spatial(pool + new Vector2(-16f, 15f), 0.18f), Spatial(pool + new Vector2(16f, 15f), 0.18f));
        var shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, cull_disabled, depth_draw_never, blend_add, shadows_disabled;
                uniform vec3 tint : source_color = vec3(0.71, 0.79, 0.96);
                uniform float strength = 0.0;
                void fragment() {
                    float sides = 1.0 - smoothstep(0.13, 0.5, abs(UV.x - 0.5));
                    float ends = smoothstep(0.0, 0.16, UV.y) * (1.0 - smoothstep(0.42, 1.0, UV.y));
                    ALBEDO = tint;
                    ALPHA = strength * sides * ends;
                }
                """,
        };
        _sanctuaryLight = new ShaderMaterial { Shader = shader };
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = mesh.Commit(),
            MaterialOverride = _sanctuaryLight,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        void Quad(Vector3 upperLeft, Vector3 upperRight, Vector3 lowerLeft, Vector3 lowerRight)
        {
            Corner(upperLeft, 0f, 0f);
            Corner(upperRight, 1f, 0f);
            Corner(lowerLeft, 0f, 1f);
            Corner(lowerLeft, 0f, 1f);
            Corner(upperRight, 1f, 0f);
            Corner(lowerRight, 1f, 1f);
        }

        void Corner(Vector3 point, float u, float v)
        {
            mesh.SetUV(new Vector2(u, v));
            mesh.AddVertex(point);
        }
    }

    private static StandardMaterial3D RoomMaterial(Image art, Color grade)
    {
        art.GenerateMipmaps();
        return new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(art),
            AlbedoColor = grade,
            Roughness = 0.97f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
        };
    }

    internal static float RoomDaylight(float hour) =>
        Mathf.SmoothStep(5f, 8f, hour) * (1f - Mathf.SmoothStep(17.4f, 20.5f, hour));

    internal static Color RoomCanvasTint(float hour) =>
        new Color(0.82f, 0.84f, 0.92f).Lerp(Colors.White, RoomDaylight(hour));

    // Leave the player's orbit alone. If the visitor would stand directly in
    // front of the keeper, look slightly across the counter to separate them.
    private float FrameConversation(Vector2 hero, Vector2? speaker, float delta, bool still)
    {
        if (speaker is { } keeper)
        {
            // A worker can cross the sight line or yield to a second caller.
            bool tracking = _acrossRoom && _talkBlend > 0f && !still;
            Vector2 middle = (hero + keeper) * .5f;
            _talkMidpoint = tracking ? _talkMidpoint.Lerp(middle, 1f - Mathf.Exp(-9f * delta)) : middle;
            Vector3 line = Spatial(hero - keeper);
            float bearing = Mathf.Wrap(Mathf.RadToDeg(Mathf.Atan2(line.X, line.Z)) - RoomYaw - _orbitYaw, -90f, 90f);
            // Turn a long table or a distant workbench across the screen.
            // The two speakers then fit above the controls at a legible scale.
            float angle = 31f + (still ? 0f : 30f * _meetingBlend);
            float turn = still && !_acrossRoom ? 0f : Mathf.Clamp(angle - Mathf.Abs(bearing), 0f, 22f);
            // Don't pivot after a caller as they cross the aisle in front of us.
            turn *= 1f - RoomCallWeight;
            float yaw = Mathf.Clamp(_orbitYaw + (bearing > 0f ? -turn : turn),
                OrbitYawLimits.X, OrbitYawLimits.Y) - _orbitYaw;
            _talkYaw = tracking ? Mathf.MoveToward(_talkYaw, yaw, delta * 55f) : yaw;
        }
        float goal = speaker.HasValue ? 1f : 0f;
        _talkBlend = still ? goal : Mathf.MoveToward(_talkBlend, goal, delta * 3f);
        float amount = Mathf.SmoothStep(0f, 1f, _talkBlend);
        _baseCameraYaw = RoomYaw + _talkYaw * amount;
        return amount;
    }

    // With reduced camera motion the counter must not snap to a close-up.
    // Retain the floor scale and only shift as far as the card or its reply
    // requires. Work in the same view axes as the actors and their hit tests.
    private Vector2 SteadyCounterFocus(Vector2 hero, Vector3 centre, Basis basis, Vector2 focus, float size)
    {
        Vector3 pair = Spatial(_talkMidpoint) - centre;
        Vector3 side = Spatial(hero - _talkMidpoint);
        float units = size / TownView.Height;
        float x = basis.X.Dot(pair), y = basis.Y.Dot(pair);
        float dx = Mathf.Abs(basis.X.Dot(side)), dy = Mathf.Abs(basis.Y.Dot(side));
        // The card starts at 254. Keep a full half-bubble (82) clear on its
        // left, headroom for the 26.4-unit billboard, and feet above the hint.
        focus.X = Mathf.Clamp(focus.X, x + dx + (TownView.Width * .5f - 168f) * units,
            x - dx + (TownView.Width * .5f - 16f) * units);
        focus.Y = Mathf.Clamp(focus.Y, y + dy + 27f + (48f - TownView.Height * .5f) * units,
            y - dy + (188f - TownView.Height * .5f) * units);
        return focus;
    }

    // A call from the far side of the room is still a choice. Keep the
    // counter in reach of the pointer until the visitor commits to a talk.
    // Prefer moving the frame a little over shrinking all three people.
    private void FrameRoomCall(Vector3 span, Basis basis, float weight, ref Vector2 offset, ref float size)
    {
        Vector3 counter = Spatial(_roomKeeper - _talkMidpoint);
        Vector2 third = new(basis.X.Dot(counter), basis.Y.Dot(counter));
        Vector2 half = new(Mathf.Abs(basis.X.Dot(span)) * .5f, Mathf.Abs(basis.Y.Dot(span)) * .5f);
        Vector2 low = (-half).Min(third), high = half.Max(third);
        // Leave 10 for the action anchor, 15 for its label and 15 for the footer.
        const float side = 22f, top = 24f, bottom = 40f, head = 27f;
        float fit = Mathf.Max(size, TownView.Height * Mathf.Max(
            (high.X - low.X) / (TownView.Width - side * 2f),
            (high.Y - low.Y + head) / (TownView.Height - top - bottom)));
        float scale = TownView.Height / fit;
        Vector2 min = new(high.X * scale - TownView.Width * .5f + side,
            (high.Y + head) * scale - TownView.Height * .5f + top);
        Vector2 max = new(low.X * scale + TownView.Width * .5f - side,
            low.Y * scale + TownView.Height * .5f - bottom);
        offset = offset.Lerp(offset.Clamp(min, max.Max(min)), weight);
        size = Mathf.Lerp(size, fit, weight);
    }

    private void FrameRoomEntry(Vector2 hero, Vector3 centre, Basis basis, float delta, ref Vector2 focus, ref float size)
    {
        if (_roomEntry is not { } entry) return;

        // Match the street on the first frame. Follow the climb and the first
        // steps down the aisle, letting the view settle even if the walk stops.
        if (_roomRotation.HasValue)
        {
            if (_orbitDragging || _orbitYaw != 0f || _orbitTilt != 0f || _fieldZoom != 1f)
                _entryRate = 5f;
            _entryProgress += Mathf.Max(hero.DistanceTo(_entryHero) / 40f, delta * _entryRate);
            if (_entryProgress >= 1f)
            {
                _roomEntry = null;
                return;
            }
        }
        _entryHero = hero;

        // Translate along the orthographic camera's axes. Use the height of
        // the actual tread and keep the player's orbit and zoom in effect.
        float opening = Mathf.Clamp(entry.Size, 146f, 208f) / _fieldZoom;
        // Track a continuous grade so each tread changes foot height
        // without jolting the entire room.
        float slope = Mathf.Clamp((hero.Y - _roomBounds.End.Y) / RoomStreetEdge, 0f, 1f);
        Vector3 feet = Spatial(hero, CourtLevel * slope) - centre;
        Vector2 screen = new(TownView.Width * 0.5f - entry.Feet.X, entry.Feet.Y - TownView.Height * 0.5f);
        Vector2 anchor = new Vector2(basis.X.Dot(feet), basis.Y.Dot(feet)) + screen * (opening / TownView.Height);
        float blend = Mathf.SmoothStep(0f, 1f, _entryProgress);
        focus = anchor.Lerp(focus, blend);
        size = Mathf.Lerp(opening, size, blend);
    }

    internal void BeginRoomFrame(float hour, Vector2 hero, float delta, bool still, Vector2? speaker, bool frameLane,
        Vector2? worker, Vector2? meetingAnchor, bool asleep = false)
    {
        BeginActorFrame();
        if (_roomLightHour != hour)
        {
            _roomLightHour = hour;
            float day = RoomDaylight(hour);
            SetLanternEmission(Daylight.IsNight(hour));
            GradeRoomWindowFloor(day);
            _floorLight?.SetShaderParameter("day", day);
            _roomStage?.SetShaderParameter("daylight", day);
            _sun.RotationDegrees = RoomSunAngles;
            _sun.LightColor = new Color("#9ba7c7").Lerp(new Color("#f5d7ad"), day);
            _sun.LightEnergy = Mathf.Lerp(0.16f, 0.36f, day);
            if (_roomEnvironment is { } environment)
            {
                // Background illumination changes less than the direct light to keep sprites legible away from lamps.
                environment.AmbientLightColor = new Color("#b6c9ef").Lerp(new Color("#e1e7f5"), day);
                environment.AmbientLightEnergy = Mathf.Lerp(0.55f, 0.58f, day);
            }

            foreach (OmniLight3D lamp in _roomWindows)
            {
                GradeRoomWindow(lamp, day);
            }
            foreach ((OmniLight3D lamp, float strength) in _roomLamps)
            {
                lamp.LightEnergy = Mathf.Lerp(strength * 1.6f, strength * 0.72f, day);
            }
            if (_sanctuaryLight is { } sanctuary)
            {
                sanctuary.SetShaderParameter("strength", Mathf.Lerp(0.035f, 0.19f, day));
            }
        }
        // An answer can lead straight into a conversation. Ease between
        // those frames even though the speaker never left the room.
        if (meetingAnchor.HasValue) _meetingAnchor = meetingAnchor.Value;
        float meeting = meetingAnchor.HasValue ? 1f : 0f;
        _meetingBlend = still ? meeting : Mathf.MoveToward(_meetingBlend, meeting, 3.8f * delta);
        // The stationary floor already shows the whole room. An invitation
        // must not cut in and out as the caller passes close on the way to work.
        if (still && !meetingAnchor.HasValue) worker = null;
        // Preserve the widest framing this call has needed until it ends.
        // Neighbours seated at the same table never need the third position.
        if (speaker.HasValue || _talkBlend <= 0f) _callExtent = 0f;
        if (!speaker.HasValue && !meetingAnchor.HasValue && worker is { } caller)
            _callExtent = Mathf.Max(_callExtent, Mathf.SmoothStep(
                TownGround.Tile * 2.5f, TownGround.Tile * 4f, hero.DistanceTo(caller)));
        if (speaker.HasValue || worker.HasValue) _acrossRoom = !speaker.HasValue;
        float conversation = FrameConversation(hero, speaker ?? worker, delta, still);
        ApplyCameraOrbit();
        // Frame the counter and the threshold along the actual view axes. When
        // orbiting, pulling back or reducing motion, fit the whole floor instead.
        Basis basis = _camera.Basis;
        Vector3 half = Spatial(_roomBounds.Size * 0.5f, _roomWallHeight * 0.5f);
        float height = 2f * basis.Y.Abs().Dot(half);
        float width = 2f * basis.X.Abs().Dot(half);
        float full = Mathf.Max(height / (TownView.Height - 30f), width / (TownView.Width - 22f)) * TownView.Height;
        float follow = still ? 0f : Mathf.SmoothStep(0.76f, 1f, _fieldZoom)
            * (1f - Mathf.SmoothStep(0f, 28f, Mathf.Abs(_orbitYaw)));
        float size = full * Mathf.Lerp(1f, 0.89f, follow) / _fieldZoom;
        Vector3 centre = Spatial(_roomBounds.GetCenter(), _roomWallHeight * 0.5f);
        Vector3 offset = Spatial(hero, 10f) - centre;
        Vector2 target = new Vector2(basis.X.Dot(offset) * 0.34f, basis.Y.Dot(offset) * 0.34f) * follow;
        if (_roomRotation != _camera.Rotation || still || _roomFocus.DistanceSquaredTo(target) < 0.001f)
            _roomFocus = target;
        else
            _roomFocus = _roomFocus.Lerp(target, 1f - Mathf.Exp(-9f * delta));
        // Keep the last tread and the foot marker inside the fixed view.
        Vector2 focus = still ? new Vector2(0f, -5f) : _roomFocus;
        // Leave time to choose either turn after the entry walk has stopped.
        // Fit the usable width of the junction above the footer. Reduced motion
        // keeps the back wall and both turns in one stationary composition.
        float run = hero.Y - _roomBounds.End.Y;
        float passage = still ? 1f : follow * Mathf.SmoothStep(-84f, -32f, run)
            * (1f - Mathf.SmoothStep(28f, 86f, Mathf.Abs(hero.X - _roomBounds.GetCenter().X)));
        // Keep nearby work in view when pulling back from a conversation.
        if (frameLane) passage = Mathf.Max(passage, follow);
        if (passage > 0f)
        {
            var crossing = Spatial(new Vector2(_roomBounds.GetCenter().X, _roomBounds.End.Y), CourtLevel)
                + Vector3.Back * ((StreetStart + StreetEnd) * .5f);
            // Fit both shoulders of the lane and the feet of the outside watch.
            float lower = basis.Y.Dot(crossing - centre) - Mathf.Abs(basis.Y.X) * (LaneLimit * LaneStride)
                - Mathf.Abs(basis.Y.Z) * 7.5f;
            float upper = height * .5f - (still ? 0f : _roomWallHeight * .65f);
            const float top = 15f, bottom = TownView.Height - 23f;
            float fit = Mathf.Max(size, (upper - lower) * TownView.Height / (bottom - top));
            float frame = lower + (bottom - TownView.Height * .5f) * fit / TownView.Height;
            size = Mathf.Lerp(size, fit, passage);
            focus.Y = Mathf.Lerp(focus.Y, Mathf.Min(focus.Y, frame), passage);
        }
        if (still) _roomEntry = null;
        FrameRoomEntry(hero, centre, basis, delta, ref focus, ref size);
        if (still && speaker.HasValue)
            focus = SteadyCounterFocus(hero, centre, basis, focus, size);
        else if (conversation > 0f)
        {
            float closeSize = 122f / _fieldZoom;
            Vector3 pair = Spatial(_talkMidpoint) - centre;
            Vector2 pairOffset = new(TownView.Width * .25f, TownView.Height * .09f);
            if (_acrossRoom)
            {
                pairOffset.X = 0f;
                // Fit both pairs of feet, leaving space above for the reply
                // and below for the action key even at a distant workstation.
                Vector3 span = Spatial((hero - _talkMidpoint) * 2f);
                closeSize = Mathf.Max(closeSize, Mathf.Max(Mathf.Abs(basis.X.Dot(span)) * .85f,
                    Mathf.Abs(basis.Y.Dot(span)) * 2.25f));
                if (RoomCallWeight > 0f) FrameRoomCall(span, basis, RoomCallWeight, ref pairOffset, ref closeSize);
            }
            if (_meetingBlend > 0f && _acrossRoom)
            {
                // Keep the feet above the controls, including with the full
                // action list at the right. Measure the span after orbiting.
                Vector3 span = Spatial((hero - _talkMidpoint) * 2f);
                float fit = Mathf.Max(closeSize, Mathf.Max(Mathf.Abs(basis.X.Dot(span)) * 2.1f,
                    Mathf.Abs(basis.Y.Dot(span)) * 4.4f));
                float blend = Mathf.SmoothStep(0f, 1f, _meetingBlend);
                closeSize = Mathf.Lerp(closeSize, fit, blend);
                pairOffset = pairOffset.Lerp(new(TownView.Width * .5f - _meetingAnchor.X,
                    _meetingAnchor.Y - TownView.Height * .5f), blend);
            }
            Vector2 counter = new Vector2(basis.X.Dot(pair), basis.Y.Dot(pair))
                + pairOffset * (closeSize / TownView.Height);
            focus = focus.Lerp(counter, conversation);
            size = Mathf.Lerp(size, closeSize, conversation);
        }
        // Look along the floor, framing the sleeper and the hearth together.
        // Use the last quilt position while standing up, never the moved feet.
        if (asleep) _restCentre = hero;
        _restBlend = still ? 0f : Mathf.MoveToward(_restBlend, asleep ? 1f : 0f, delta * 1.75f);
        if (_restBlend > 0f)
        {
            float weight = Mathf.SmoothStep(0f, 1f, _restBlend);
            Vector3 mat = Spatial(_restCentre, 4f) - centre;
            Vector2 frame = new(basis.X.Dot(mat), basis.Y.Dot(mat));
            focus = focus.Lerp(frame, weight);
            size = Mathf.Lerp(size, Mathf.Min(size, 101f / _fieldZoom), weight);
        }
        Vector3 position = centre + basis.X * focus.X + basis.Y * focus.Y + basis.Z * 400f;
        if (_roomRotation == _camera.Rotation && _camera.Position == position && _camera.Size == size) return;
        _roomRotation = _camera.Rotation;
        UpdateRoomCutaway(basis.Z.X);
        _camera.Position = position;
        _camera.Size = size;
        InvalidateFacingProjections();
    }
}
