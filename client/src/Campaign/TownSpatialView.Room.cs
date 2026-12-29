using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal bool RoomView { get; init; }
    private Rect2 _roomBounds;
    private float _roomWallHeight;
    private Vector3? _roomRotation;
    private Vector3 _roomFocus;
    internal readonly record struct RoomLens(Vector2 Feet, float Size, float Yaw, float Tilt);
    private RoomLens? _roomEntry;
    private Vector2 _entryHero;
    private Vector3 _entryTread;
    private float _entryProgress;
    private float _entryRate;
    private const float RoomYaw = 9f;
    private bool _roomReverse;
    private MeshInstance3D? _roomWallPaper;
    private float RoomRestYaw => _roomReverse ? 180f + RoomYaw : RoomYaw;
    private static bool ReverseRoomFrom(float relative) =>
        Mathf.Abs(Mathf.Wrap(relative, -180f, 180f)) >= 105f;

    private const float RoomTilt = 32f;
    private float _talkBlend;
    private float _tableBlend;
    private float _meetingBlend;
    private Vector2 _meetingAnchor;
    private float _talkYaw;
    private Vector2 _talkMidpoint;
    private Vector3 _talkSpan;
    private bool _acrossRoom;
    private Vector2 _roomKeeper;
    private float _callExtent;
    private float _restBlend;
    private float _exitBlend;
    private Vector2 _restCentre;
    private float RoomCallWeight => _callExtent * (1f - _meetingBlend);
    private float _roomLightHour = -1f;
    private Color _roomGrade;
    internal StreetLight BeyondDoor { get; private set; }
    private Godot.Environment? _roomEnvironment;
    private ShaderMaterial? _sanctuaryLight;
    private readonly List<OmniLight3D> _roomWindows = new();
    private readonly List<(OmniLight3D Light, float Strength)> _roomLamps = new();
    private int _staticRoomChildren;

    // Use the wide stationary composition while the street is on screen.
    // This includes the back wall, counter and steps, with their real lights.
    internal void BeginRoomPreview(float hour, Color grade, TownSpatialView? street)
    {
        if (!RoomView || Visible || !HasDisplay || !IsNodeReady() || _firstView != null ||
            _viewport.RenderTargetUpdateMode != SubViewport.UpdateMode.Disabled) return;
        Vector2 centre = _roomBounds.GetCenter();
        BeginRoomFrame(hour, grade, centre, 0f, true, null, false, null, null);
        PrepareFirstVisitor(street, centre);
        EndFrame();
        BeginFirstView();
    }

    internal void FinishRoomPreview(RoomLens? entry)
    {
        EndFirstView();
        // Keep the shell and its reusable slots. Clear the previous visit's
        // bedding and props before rebuilding from the live state.
        TrimStreetWalls(_staticRoomChildren);
        ClearSharedTableLight();
        if (!AttachedToField(_wayfinder)) _wayfinder = null;
        ResetRoomLens(entry);
    }

    private void ResetRoomLens(RoomLens? entry)
    {
        // FrameRoomEntry must see the actual first step, even if the hidden
        // camera had already been posed or the player arrived mid-slice.
        _roomRotation = null;
        _meetingBlend = _talkBlend = _restBlend = _exitBlend = _tableBlend = 0f;
        _roomReverse = entry is { } lens && ReverseRoomFrom(lens.Yaw);
        _baseCameraYaw = RoomRestYaw;
        _baseCameraTilt = RoomTilt;
        ResetCamera();
        _roomEntry = entry;
        _entryProgress = 0f;
        _entryRate = 0.9f;
    }

    internal void PresentRoom(Image floor, Image wall, Rect2 bounds, IReadOnlyList<RoomProp> fixtures,
        TownStyleDef? style, string? venue, Vector2 keeper, RoomLens? entry)
    {
        _roomBounds = bounds;
        _roomKeeper = keeper;
        _roomWallHeight = wall.GetHeight();
        _roomLightHour = -1f;
        _roomWindows.Clear();
        _roomLamps.Clear();
        _sanctuaryLight = null;
        ResetRoomLens(entry);
        _wayfinder = null;

        TrimStreetWalls(0);

        StandardMaterial3D wallMaterial = RoomMaterial(wall, new Color(0.84f, 0.81f, 0.78f));
        _ground.Mesh = new PlaneMesh { Size = new Vector2(bounds.Size.X, bounds.Size.Y * DepthScale) };
        _ground.Position = Spatial(bounds.GetCenter());
        _roomWallPaper = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(bounds.Size.X, _roomWallHeight), Material = wallMaterial },
            Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.Position.Y), _roomWallHeight / 2f),
        };
        _fortifications.AddChild(_roomWallPaper);

        // These closed supports stay in place when the cutaway walls move.
        // Share the room fittings' pigmented box pass, including its shadows.
        var supports = new RoomParts();
        var cedar = new Color("#63473f");
        void Support(Vector3 at, Vector3 size) =>
            supports.Add(new Transform3D(Basis.Identity.Scaled(size), at), cedar);
        float depth = bounds.Size.Y * DepthScale;
        Support(Spatial(bounds.GetCenter(), -2.55f), new(bounds.Size.X + 2f, 4.4f, depth + 1.8f));
        foreach (float x in new[] { bounds.Position.X, bounds.End.X })
            Support(Spatial(new Vector2(x, bounds.GetCenter().Y), 2f), new(3f, 8.2f, depth));
        Support(Spatial(new Vector2(bounds.GetCenter().X, bounds.End.Y), -1.6f), new(30f, 3f, 5f));
        AddRoomParts(supports, static () => new BoxMesh { Size = Vector3.One });
        AddRoomStage(bounds, style);
        AddRoomStreet(bounds, style);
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
        _staticRoomChildren = _fortifications.GetChildCount();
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
            // A new caller can interrupt the return before it reaches the floor.
            bool tracking = _talkBlend > 0f && !still;
            Vector2 middle = (hero + keeper) * .5f;
            _talkMidpoint = tracking ? _talkMidpoint.Lerp(middle, 1f - Mathf.Exp(-9f * delta)) : middle;
            _talkSpan = Spatial((hero - _talkMidpoint) * 2f);
            Vector3 line = Spatial(hero - keeper);
            float bearing = Mathf.Wrap(Mathf.RadToDeg(Mathf.Atan2(line.X, line.Z)) - RoomYaw - _orbitYaw, -90f, 90f);
            // Turn a long table or a distant workbench across the screen.
            // The two speakers then fit above the controls at a legible scale.
            float angle = 31f + (still ? 0f : 30f * _meetingBlend);
            float turn = still && !_acrossRoom ? 0f : Mathf.Clamp(angle - Mathf.Abs(bearing), 0f, 22f);
            // Don't pivot after a caller as they cross the aisle in front of us.
            turn *= 1f - RoomCallWeight;
            float yaw = bearing > 0f ? -turn : turn;
            _talkYaw = tracking ? Mathf.MoveToward(_talkYaw, yaw, delta * 55f) : yaw;
        }
        // A manual turn can reach the wall while the previous speaker fades.
        _talkYaw = Mathf.Clamp(_talkYaw, RoomTurnLimits.X - _orbitYaw, RoomTurnLimits.Y - _orbitYaw);
        float goal = speaker.HasValue ? 1f : 0f;
        float step = speaker.HasValue ? delta * 3f : Mathf.Min(delta, .075f) * 1.5f;
        _talkBlend = still ? goal : Mathf.MoveToward(_talkBlend, goal, step);
        float amount = Mathf.SmoothStep(0f, 1f, _talkBlend);
        _baseCameraYaw = RoomRestYaw + _talkYaw * amount;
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

    // The same door is +Z on the room floor and can face any of the four
    // streets. Carry the actual view through it, including a turn in flight.
    // On a rear approach cut away the other wall instead of spinning the
    // whole town round. The floor, people, fixtures and door stay put.
    private static Vector2 RoomTurnLimits => new(-48f, 35f);
    internal RoomLens ThroughDoor(Vector2 outward, Vector2 pixel, float size)
    {
        Vector3 pose = _appliedCameraOrbit?.Degrees ?? _camera.RotationDegrees;
        float facing = Mathf.RadToDeg(Mathf.Atan2(outward.X, outward.Y));
        float relative = Mathf.Wrap(pose.Y - facing, -180f, 180f);
        float rest = RoomYaw + (ReverseRoomFrom(relative) ? 180f : 0f);
        float turn = Mathf.Wrap(relative - rest, -180f, 180f);
        float yaw = rest + Mathf.Clamp(turn, RoomTurnLimits.X, RoomTurnLimits.Y);
        return new(DoorPixel(pixel), Mathf.Clamp(size, 104f, 282f), yaw, Mathf.Clamp(-pose.X, 26f, 60f));
    }

    private void AimThroughDoor(Vector2 hero, float delta, bool still, float conversation)
    {
        _baseCameraTilt = RoomTilt;
        if (still) _roomEntry = null;
        if (_roomEntry is not { } entry) return;
        if (!_roomRotation.HasValue)
            _entryTread = Spatial(hero, RoomStepHeight(hero));
        else
        {
            if (_orbitDragging || _orbitYaw != 0f || _orbitTilt != 0f || _fieldZoom != 1f)
                _entryRate = 5f;
            float advance = Mathf.Max(hero.DistanceTo(_entryHero) / 52f, delta * _entryRate);
            if (_entryRate < 1f)
            {
                float sweep = Mathf.Abs(entry.Yaw - RoomRestYaw) + .5f * Mathf.Abs(entry.Tilt - RoomTilt);
                advance *= Mathf.Lerp(1f, .67f, Mathf.SmoothStep(18f, 48f, sweep));
            }
            _entryProgress += Mathf.Min(.16f, advance);
            if (_entryProgress >= 1f)
            {
                _roomEntry = null;
                return;
            }
        }
        _entryHero = hero;
        float hold = (1f - Mathf.SmoothStep(0f, 1f, _entryProgress)) * (1f - conversation);
        float yaw = _baseCameraYaw + _orbitYaw + (entry.Yaw - RoomRestYaw) * hold;
        _baseCameraYaw = Mathf.Clamp(yaw, RoomRestYaw + OrbitYawLimits.X, RoomRestYaw + OrbitYawLimits.Y) - _orbitYaw;
        _baseCameraTilt = Mathf.Lerp(RoomTilt, entry.Tilt, hold);
    }

    private void FrameRoomEntry(Vector3 centre, Basis basis, ref Vector2 focus, ref float size)
    {
        if (_roomEntry is not { } entry) return;
        // Pin the first tread rather than the moving body. The climb should
        // already register on screen before the camera has finished turning.
        float opening = entry.Size / _fieldZoom;
        Vector3 feet = _entryTread - centre;
        Vector2 screen = new(TownView.Width * 0.5f - entry.Feet.X, entry.Feet.Y - TownView.Height * 0.5f);
        Vector2 anchor = new Vector2(basis.X.Dot(feet), basis.Y.Dot(feet)) + screen * (opening / TownView.Height);
        float blend = Mathf.SmoothStep(0f, 1f, _entryProgress);
        focus = anchor.Lerp(focus, blend);
        size = Mathf.Lerp(opening, size, blend);
    }

    internal Color ThresholdTint(Color inside, Vector2 feet, bool traveller = false)
    {
        float step = Mathf.SmoothStep(-2f, LastRoomStep, feet.Y - _roomBounds.End.Y);
        return inside.Lerp(traveller ? BeyondDoor.Traveller : BeyondDoor.People, step);
    }

    internal void BeginRoomFrame(float hour, Color grade, Vector2 hero, float delta, bool still, Vector2? speaker, bool frameLane,
        Vector2? worker, Vector2? meetingAnchor, bool asleep = false, bool leaving = false, bool dining = false)
    {
        BeginActorFrame();
        if (_roomLightHour != hour || _roomGrade != grade)
        {
            _roomLightHour = hour;
            _roomGrade = grade;
            BeyondDoor = LightOnStreet(hour, grade);
            float day = RoomDaylight(hour);
            float window = Mathf.Lerp(day, BeyondDoor.Day, .52f);
            SetLanternEmission(Daylight.IsNight(hour));
            GradeRoomWindowFloor(window);
            _floorLight?.SetShaderParameter("day", day);
            GradeRoomStage(BeyondDoor.Day, BeyondDoor.Paving);
            GradeRoomStreet(hour, BeyondDoor.Day, BeyondDoor.Paving);
            // The veranda shares the indoor ambient light. Let the first
            // sun catch the masonry while the back of the room is still lit
            // by lamps. Neither the flame mesh nor the text is tinted.
            float dawn = Mathf.Clamp(BeyondDoor.Day - day, 0f, 1f);
            _streetMaterial.AlbedoColor = Colors.White.Lerp(grade, .65f)
                * Colors.White.Lerp(new Color(1.35f, 1.04f, .76f), dawn);
            _sun.RotationDegrees = RoomSunAngles;
            _sun.LightColor = new Color("#9ba7c7").Lerp(new Color("#f5d7ad"), day)
                .Lerp(new Color("#ffc583"), dawn * .75f);
            _sun.LightEnergy = Mathf.Lerp(0.16f, 0.36f, day) + dawn * .10f;
            if (_roomEnvironment is { } environment)
            {
                // Background illumination changes less than the direct light to keep sprites legible away from lamps.
                environment.AmbientLightColor = new Color("#b6c9ef").Lerp(new Color("#e1e7f5"), day);
                environment.AmbientLightEnergy = Mathf.Lerp(0.55f, 0.58f, day);
            }

            foreach (OmniLight3D lamp in _roomWindows)
            {
                GradeRoomWindow(lamp, window);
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
        // The stationary floor already shows the whole room. An invitation
        // must not cut in and out as the caller passes close on the way to work.
        if (still && !meetingAnchor.HasValue) worker = null;
        // Preserve the widest framing this call has needed until it ends.
        // Neighbours seated at the same table never need the third position.
        if (speaker.HasValue || _talkBlend <= 0f) _callExtent = 0f;
        float table = 0f;
        if (!speaker.HasValue && !meetingAnchor.HasValue && worker is { } caller)
        {
            float span = Mathf.SmoothStep(TownGround.Tile * 2.5f, TownGround.Tile * 4f, hero.DistanceTo(caller));
            // Across a shop floor keep the keeper in view. On the way to
            // a table let the worn boards and the two seats fill that space.
            _callExtent = dining ? Mathf.MoveToward(_callExtent, span, 2.6f * delta) : Mathf.Max(_callExtent, span);
            if (dining) table = 1f - span;
        }
        // Ease from a greeting into a conversation while the pair is present.
        // On parting, hold the last composition so only _talkBlend pulls back.
        if (speaker.HasValue || worker.HasValue)
        {
            if (meetingAnchor.HasValue) _meetingAnchor = meetingAnchor.Value;
            float meeting = meetingAnchor.HasValue ? 1f : 0f;
            _meetingBlend = still ? meeting : Mathf.MoveToward(_meetingBlend, meeting, 3.8f * delta);
            _tableBlend = still ? 0f : Mathf.MoveToward(_tableBlend, table, 2.8f * delta);
            _acrossRoom = !speaker.HasValue;
        }
        float conversation = FrameConversation(hero, speaker ?? worker, delta, still);
        if (_talkBlend == 0f) _meetingBlend = _tableBlend = 0f;
        AimThroughDoor(hero, delta, still, conversation);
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
        // Damp the walker in room space. Turning back from the conversation
        // can then reproject each step without resetting the follow every frame.
        Vector3 target = (Spatial(hero, 10f) - centre) * (.34f * follow);
        if (!_roomRotation.HasValue || still || _roomFocus.DistanceSquaredTo(target) < 0.001f)
            _roomFocus = target;
        else
            _roomFocus = _roomFocus.Lerp(target, 1f - Mathf.Exp(-9f * delta));
        // Keep the last tread and the foot marker inside the fixed view.
        Vector2 focus = still ? new Vector2(0f, -5f) : new(basis.X.Dot(_roomFocus), basis.Y.Dot(_roomFocus));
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
            float spread = Mathf.Abs(basis.Y.X) * (LaneLimit * LaneStride) + Mathf.Abs(basis.Y.Z) * 7.5f;
            float lane = basis.Y.Dot(crossing - centre);
            float lower = _roomReverse ? -height * .5f : lane - spread;
            float upper = _roomReverse ? lane + spread + 23f : height * .5f - (still ? 0f : _roomWallHeight * .65f);
            const float top = 15f, bottom = TownView.Height - 23f;
            float fit = Mathf.Max(size, (upper - lower) * TownView.Height / (bottom - top));
            float frame = _roomReverse
                ? Mathf.Max(focus.Y, upper - (TownView.Height * .5f - top) * fit / TownView.Height)
                : Mathf.Min(focus.Y, lower + (bottom - TownView.Height * .5f) * fit / TownView.Height);
            size = Mathf.Lerp(size, fit, passage);
            focus.Y = Mathf.Lerp(focus.Y, frame, passage);
        }
        FrameRoomEntry(centre, basis, ref focus, ref size);
        if (still && speaker.HasValue)
            focus = SteadyCounterFocus(hero, centre, basis, focus, size);
        else if (conversation > 0f)
        {
            float closeSize = Mathf.Lerp(122f, 96f, Mathf.SmoothStep(0f, 1f, _tableBlend)) / _fieldZoom;
            Vector3 pair = Spatial(_talkMidpoint) - centre;
            Vector2 pairOffset = new(TownView.Width * .25f, TownView.Height * .09f);
            if (_acrossRoom)
            {
                pairOffset.X = 0f;
                // Fit both pairs of feet, leaving space above for the reply
                // and below for the action key even at a distant workstation.
                float dx = Mathf.Abs(basis.X.Dot(_talkSpan)), dy = Mathf.Abs(basis.Y.Dot(_talkSpan));
                closeSize = Mathf.Max(closeSize, Mathf.Max(dx * .85f, dy * 2.25f));
                if (RoomCallWeight > 0f) FrameRoomCall(_talkSpan, basis, RoomCallWeight, ref pairOffset, ref closeSize);
                if (_meetingBlend > 0f)
                {
                    // Keep the feet above the controls, including with the full action list at the right.
                    float fit = Mathf.Max(closeSize, Mathf.Max(dx * 2.1f, dy * 4.4f));
                    float blend = Mathf.SmoothStep(0f, 1f, _meetingBlend);
                    closeSize = Mathf.Lerp(closeSize, fit, blend);
                    pairOffset = pairOffset.Lerp(new(TownView.Width * .5f - _meetingAnchor.X,
                        _meetingAnchor.Y - TownView.Height * .5f), blend);
                }
            }
            Vector2 counter = new Vector2(basis.X.Dot(pair), basis.Y.Dot(pair))
                + pairOffset * (closeSize / TownView.Height);
            // Orthographic pixel scale is reciprocal to size. Use the same
            // screen-space easing for magnification and the point under it.
            float weight = conversation * size / Mathf.Lerp(closeSize, size, conversation);
            focus = focus.Lerp(counter, weight);
            size = Mathf.Lerp(size, closeSize, weight);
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
        // The last turns of the wheel open the street on the door side.
        // Retreat along the optical axis too, so the near plane cannot slice
        // a neighbouring ridge as it swings in front of a shallow camera.
        float survey = Mathf.SmoothStep(0f, FieldMinZoom - RoomSurveyZoom, FieldMinZoom - _fieldZoom);
        centre.Z += survey * (1f - conversation) * (1f - _restBlend) * (CourtTurn + FootOfStairs);
        // A wide view can reduce the traveller to half their street height.
        // Follow the last part of a chosen route down to the sill. This
        // temporary framing never overwrites the player's manual zoom.
        float approach = leaving ? Mathf.SmoothStep(-108f, -18f, run) : 0f;
        _exitBlend = still ? 0f : Mathf.MoveToward(_exitBlend, approach, Mathf.Min(delta, .09f) * 1.6f);
        if (_exitBlend > 0f && _fieldZoom < .86f)
        {
            float weight = Mathf.SmoothStep(0f, 1f, _exitBlend) * Mathf.SmoothStep(0f, .15f, .86f - _fieldZoom)
                * (1f - conversation) * (1f - _restBlend);
            Vector3 feet = Spatial(hero, RoomStepHeight(hero)) - centre;
            float atDoor = Mathf.Min(177f, size);
            Vector2 doorstep = new(basis.X.Dot(feet), basis.Y.Dot(feet) + atDoor * .10f);
            focus = focus.Lerp(doorstep, weight);
            size = Mathf.Lerp(size, atDoor, weight);
        }
        Vector3 position = centre + basis.X * focus.X + basis.Y * focus.Y + basis.Z * (400f + survey * 260f);
        if (_roomRotation == _camera.Rotation && _camera.Position == position && _camera.Size == size) return;
        _roomRotation = _camera.Rotation;
        if (_roomWallPaper != null) _roomWallPaper.Visible = !_roomReverse;
        UpdateRoomCutaway(basis.Z.X);
        _camera.Position = position;
        _camera.Size = size;
        InvalidateFacingProjections();
    }
}
