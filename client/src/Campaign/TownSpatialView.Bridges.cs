using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string BridgeWakeShader = """
        shader_type spatial;
        render_mode cull_disabled, blend_mix, depth_draw_never, specular_disabled;
        uniform float water_motion = 1.0;

        void fragment() {
            float cross = abs(UV.x * 2.0 - 1.0);
            float wake = 1.0 - smoothstep(0.19, 1.0, cross);
            float crest = sin(UV.y * 22.0 - TIME * water_motion * 4.8 + cross * 2.1);
            float foam = mix(0.24, 0.89, smoothstep(-0.16, 0.86, crest));
            float fade = smoothstep(0.0, 0.16, UV.y) * (1.0 - smoothstep(0.42, 1.0, UV.y));
            ALBEDO = vec3(0.63, 0.80, 0.76);
            ALPHA = wake * foam * fade * 0.53;
        }
        """;

    private Shader? _bridgeWakeShader;

    internal void AddFieldBridgeWakes(FieldRiverChannel channel, float waterLevel = FieldRiverChannel.WaterLevel)
    {
        if (_fieldBridgeSpans.Count == 0)
        {
            return;
        }

        using var foam = FieldSurface();
        const int segments = 6;
        foreach (FieldBridgeSpan span in _fieldBridgeSpans)
        {
            Rect2 bridge = span.Bounds;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < segments; i++)
                {
                    float from = i / (float)segments;
                    float to = (i + 1) / (float)segments;
                    Vertex(bridge, side, from, 0f);
                    Vertex(bridge, side, from, 1f);
                    Vertex(bridge, side, to, 0f);
                    Vertex(bridge, side, to, 0f);
                    Vertex(bridge, side, from, 1f);
                    Vertex(bridge, side, to, 1f);
                }
            }
        }

        _bridgeWakeShader ??= new Shader { Code = BridgeWakeShader };
        var material = new ShaderMaterial { Shader = _bridgeWakeShader };
        TrackWaterMotion(material);
        foam.Index();
        _fortifications.AddChild(new MeshInstance3D
        {
            Name = "BridgeWakes",
            Mesh = FinishFieldSurface(foam, material),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        void Vertex(Rect2 bridge, int side, float along, float across)
        {
            // Start just inside the bridge face and follow the curving channel downstream.
            float y = bridge.End.Y - 0.8f + along * 29f;
            float half = channel.HalfWidthAt(y);
            float fromBank = Mathf.Lerp(1.2f, half * 0.26f, along);
            float thickness = Mathf.Min(Mathf.Lerp(0.65f, 2.6f, along), fromBank - 0.3f);
            float x = channel.CentreAt(y) + side * (half - fromBank) + (across * 2f - 1f) * thickness;
            foam.SetUV(new Vector2(across, along));
            foam.SetNormal(Vector3.Up);
            foam.AddVertex(Spatial(new Vector2(x, y), waterLevel + 0.20f));
        }
    }


    private void AddFieldBridgeArch(FieldBridgeSpan span, Material stone, Material plinth)
    {
        Rect2 footprint = span.Bounds;
        Vector2 centre = footprint.GetCenter();
        float half = footprint.Size.X * 0.5f - 13f;
        float width = footprint.Size.Y * 0.5f * DepthScale - 0.45f;
        float front = centre.Y * DepthScale;
        float spring = FieldRiverChannel.WaterLevel - 0.4f;
        float crown = FieldBridgeSurface(footprint, centre.X) - 2.7f;
        const int divisions = 22;
        using var body = FieldSurface();
        using var trim = FieldSurface();
        body.SetSmoothGroup(uint.MaxValue);
        trim.SetSmoothGroup(uint.MaxValue);

        // Broad end stones and kerbs remain readable at a distance. Thin
        // transverse seams turn into flickering dots when the lens moves.
        float edge = footprint.Size.Y * .5f * DepthScale;
        for (int i = 0; i < span.Deck.Length; i++)
        {
            var piece = span.Deck[i];
            float start = piece.Left + (i == 0 ? 1.8f : 0f);
            float stop = piece.Right - (i == span.Deck.Length - 1 ? 1.8f : 0f);
            if (start > piece.Left) Pave(body, piece.Left, start, -edge, edge);
            Pave(body, start, stop, -edge, -edge + 2.6f);
            Pave(trim, start, stop, -edge + 2.6f, edge - 2.6f);
            Pave(body, start, stop, edge - 2.6f, edge);
            if (stop < piece.Right) Pave(body, stop, piece.Right, -edge, edge);

            void Pave(SurfaceTool batch, float a, float b, float near, float far)
            {
                float lo = piece.Low + (a - piece.Left) * piece.Slope;
                float hi = piece.Low + (b - piece.Left) * piece.Slope;
                Quad(batch, new(a, lo, front + near), new(b, hi, front + near),
                    new(a, lo, front + far), new(b, hi, front + far), reverse: false, horizontal: true);
            }
        }

        // The arch springs from the piers, thirteen units short of each
        // bank. Close the exposed sides and end down into the riverbed.
        for (int bank = -1; bank <= 1; bank += 2)
        {
            float pier = centre.X + half * bank;
            float end = centre.X + footprint.Size.X * .5f * bank;
            float a = Mathf.Min(pier, end), b = Mathf.Max(pier, end);
            float bottom = spring - 2f;
            float left = span.HeightAt(a);
            float right = span.HeightAt(b);
            for (int side = -1; side <= 1; side += 2)
            {
                float z = front + side * width;
                Quad(body, new(a, bottom, z), new(b, bottom, z), new(a, left, z), new(b, right, z), reverse: side > 0);
            }
            Quad(body, new(end, bottom, front - width), new(end, bottom, front + width),
                new(end, FieldBridgeDeckHeight, front - width), new(end, FieldBridgeDeckHeight, front + width), reverse: bank < 0);
        }

        for (int i = 0; i < divisions; i++)
        {
            float a = Mathf.Lerp(-half, half, i / (float)divisions);
            float b = Mathf.Lerp(-half, half, (i + 1f) / divisions);
            float ax = centre.X + a, bx = centre.X + b;
            float sillA = Opening(a), sillB = Opening(b);
            float topA = span.HeightAt(ax);
            float topB = span.HeightAt(bx);
            float gap = Math.Min((b - a) * 0.08f, 0.23f);
            float trimA = ax + gap, trimB = bx - gap;
            float cutA = Opening(a + gap), cutB = Opening(b - gap);
            for (int side = -1; side <= 1; side += 2)
            {
                float face = front + side * width;
                var lower = new Vector3(ax, sillA, face);
                var next = new Vector3(bx, sillB, face);
                Quad(body, lower, next, new Vector3(ax, topA, face), new Vector3(bx, topB, face), reverse: side > 0);

                // A shallow facing lip and small joints read as separate laid stones as the camera turns.
                face += side * 0.19f;
                Quad(trim, new Vector3(trimA, cutA - 0.19f, face), new Vector3(trimB, cutB - 0.19f, face),
                    new Vector3(trimA, cutA + 1.48f, face), new Vector3(trimB, cutB + 1.48f, face), reverse: side > 0);
            }

            Quad(body, new Vector3(ax, sillA, front - width), new Vector3(bx, sillB, front - width),
                new Vector3(ax, sillA, front + width), new Vector3(bx, sillB, front + width), reverse: true, horizontal: true);
        }

        body.GenerateNormals();
        trim.GenerateNormals();
        AddFieldSurface(body, plinth);
        AddFieldSurface(trim, stone);

        float Opening(float x)
        {
            float t = x / half;
            return Mathf.Lerp(spring, crown, Mathf.Sqrt(Math.Max(0f, 1f - t * t)));
        }

        static void Quad(SurfaceTool batch, Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool reverse, bool horizontal = false)
        {
            Write(a);
            Write(reverse ? c : b);
            Write(reverse ? b : c);
            Write(c);
            Write(reverse ? d : b);
            Write(reverse ? b : d);

            void Write(Vector3 vertex)
            {
                float u = a.X == b.X ? vertex.Z : vertex.X;
                batch.SetUV(new Vector2(u, horizontal ? vertex.Z / DepthScale : -vertex.Y));
                batch.AddVertex(vertex);
            }
        }
    }

    private const int FieldBridgeLightLimit = 4;
    private readonly List<OmniLight3D> _fieldBridgeLights = [];
    private bool _fieldBridgeLightsOn;

    private const float StoneLampHeight = 8.8f;
    private ArrayMesh? _stoneLantern;
    private StandardMaterial3D? _stoneSilk, _stoneHalo, _stoneSpill;
    private Node3D? _bridgeGlow;
    private float _bridgeDusk;

    private void AddFieldBridgeLanterns(FieldBridgeSpan span)
    {
        _stoneSilk ??= RackMaterial(.12f);
        _stoneLantern ??= MakeStoneLantern(_stoneSilk);
        _stoneHalo ??= WatchGlow(0f, BaseMaterial3D.BillboardModeEnum.Enabled);
        _stoneSpill ??= WatchGlow(0f, BaseMaterial3D.BillboardModeEnum.Disabled);
        if (_bridgeGlow == null)
        {
            _bridgeGlow = new Node3D { Name = "BridgeLamplight", Visible = false };
            _fortifications.AddChild(_bridgeGlow);
            _bridgeDusk = -1f;
        }

        var feet = new Transform3D[2];
        var papers = new Transform3D[2];
        using var pools = FieldSurface();
        Vector2 centre = span.Bounds.GetCenter();
        for (int i = 0; i < 2; i++)
        {
            int side = i * 2 - 1;
            // Seat the stone clear of the end post, on the matching kerb.
            Vector2 rail = centre + new Vector2(span.Bounds.Size.X * .5f - 4.3f, span.Bounds.Size.Y * .5f) * side;
            Vector3 baseAt = Spatial(rail, span.HeightAt(rail.X));
            Vector3 light = baseAt + Vector3.Up * StoneLampHeight;
            feet[i] = new Transform3D(Basis.Identity, baseAt);
            papers[i] = new Transform3D(Basis.Identity, light);
            _bankWater?.Offer(light, 43f, 0f);
            LightKerb(pools, span, baseAt, side);
            if (_fieldBridgeLights.Count < FieldBridgeLightLimit)
            {
                var lamp = new OmniLight3D
                {
                    Position = light + Vector3.Forward * (.8f * side),
                    LightColor = new Color("#ffb76d"),
                    LightEnergy = 0.68f,
                    OmniRange = 21f,
                    OmniAttenuation = 1.45f,
                    ShadowEnabled = false,
                    Visible = false,
                };
                _fortifications.AddChild(lamp);
                _fieldBridgeLights.Add(lamp);
            }
        }

        // A span is one culling unit. Only the two opaque surfaces cast shadows.
        AddFieldInstances(_stoneLantern, feet);
        var halo = new QuadMesh { Size = Vector2.One * 23f, Material = _stoneHalo };
        AddFieldInstances(halo, papers, _bridgeGlow, castShadows: false)!.ExtraCullMargin = 12f;
        AddFieldSurface(pools, _stoneSpill, _bridgeGlow);
    }

    private static ArrayMesh MakeStoneLantern(Material silk)
    {
        using var frame = FieldSurface();
        frame.SetSmoothGroup(uint.MaxValue);
        Color ink = new("#302b38"), granite = new("#837367");
        void Block(float y, float size, float height, Color tint) =>
            RackBox(frame, new(0f, y, 0f), new(size, height, size), tint);

        // Bed the plinth below both ends of the pitched paving stone.
        Block(.24f, 4.8f, 2.4f, granite);
        Block(1.68f, 5.1f, .82f, new("#b9a27d"));
        Block(3.55f, 3.1f, 3.5f, granite);
        Block(5.54f, 4.6f, .88f, new("#b88849"));
        Block(6.16f, 5.9f, .94f, ink);
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
            RackBox(frame, new(x * 2.42f, StoneLampHeight, z * 2.42f), new(.74f, 4.8f, .74f), ink);
        Block(11.42f, 6.9f, .98f, new("#224c50"));
        Block(12.31f, 5.1f, 1.04f, new("#407d76"));
        Block(13.24f, 2f, 1.16f, new("#edac51"));
        frame.GenerateNormals();
        ArrayMesh mesh = FinishFieldSurface(frame, RackMaterial(.19f));
        using var paper = FieldSurface();
        Vector3 mid = Vector3.Up * StoneLampHeight;
        RackBox(paper, mid, new(4.8f, 4.6f, 4.8f), new("#dfae91"));
        RackBox(paper, mid, new(5.1f, 2.3f, 5.1f), Colors.White);
        paper.GenerateNormals();
        paper.SetMaterial(silk);
        paper.Commit(mesh);
        return mesh;
    }

    // Keep the light on the ten real deck planes, including the threshold.
    // Stop exactly at the rail so the glow cannot float above the river.
    private static void LightKerb(SurfaceTool pools, FieldBridgeSpan span, Vector3 foot, int side)
    {
        const float radius = 27f;
        float inner = foot.Z - side * Mathf.Min(radius, span.Bounds.Size.Y * DepthScale);
        foreach (FieldBridgeSlope piece in span.Deck)
        {
            float a = Mathf.Max(piece.Left, foot.X - radius);
            float b = Mathf.Min(piece.Right, foot.X + radius);
            if (a >= b) continue;
            Vertex(a, inner); Vertex(b, inner); Vertex(a, foot.Z);
            Vertex(a, foot.Z); Vertex(b, inner); Vertex(b, foot.Z);

            void Vertex(float x, float z)
            {
                pools.SetUV(Vector2.One * .5f + new Vector2(x - foot.X, z - foot.Z) / (2f * radius));
                pools.AddVertex(new Vector3(x, piece.Low + (x - piece.Left) * piece.Slope + .14f, z));
            }
        }
    }

    private void SetFieldBridgeLights()
    {
        // The low-graphics path keeps the luminous paper and the depth-tested
        // pool even when dynamic lights are off. The dye settles after town setup.
        float dusk = _nightStrength;
        bool changed = _bridgeDusk != dusk;
        _bridgeDusk = dusk;
        if (_bridgeGlow != null && changed)
        {
            Color hue = _lanternPaper.Emission;
            var silk = _stoneSilk!;
            silk.AlbedoColor = _lanternPaper.AlbedoColor.Lerp(hue, dusk);
            silk.EmissionEnergyMultiplier = .12f + 1.42f * dusk;
            _stoneHalo!.AlbedoColor = new Color(hue, .39f * dusk);
            _stoneSpill!.AlbedoColor = new Color(hue, .48f * dusk);
            _bridgeGlow.Visible = dusk > .01f;
        }
        bool lit = dusk > .01f && !GameOptions.LowGraphics;
        if (_fieldBridgeLightsOn == lit && (!changed || !lit))
        {
            return;
        }
        _fieldBridgeLightsOn = lit;
        foreach (OmniLight3D light in _fieldBridgeLights)
        {
            if (lit) light.LightEnergy = (light == _rackLamp ? 1.1f : .68f) * dusk;
            light.Visible = lit;
        }
    }

    private const float BridgeBoardLift = 0.37f;
    private const float BridgeBoardThickness = 0.38f;
    private const float MaxTownBridgeRise = 2.45f;
    private const float TownBridgePlane = Deck + BridgeBoardLift + BridgeBoardThickness * 0.5f;
    private readonly Dictionary<Vector2I, TownBridgeRun> _townBridgeRuns = new();
    private int _townBridgeTile;

    private readonly record struct TownBridgeRun(float From, float To, bool EastWest)
    {
        internal float RiseAt(Vector2 world)
        {
            float along = EastWest ? world.X : world.Y;
            float fraction = Mathf.Clamp((along - From) / (To - From), 0f, 1f);
            return Mathf.Sin(fraction * Mathf.Pi) * Mathf.Min(MaxTownBridgeRise, (To - From) * 0.087f);
        }
    }

    private Vector2I TownBridgeCell(Vector2 at) =>
        new(Mathf.FloorToInt(at.X / _townBridgeTile), Mathf.FloorToInt(at.Y / _townBridgeTile));

    private bool TryTownBridgeHeight(Vector2 at, out float height)
    {
        if (_townBridgeRuns.Count > 0 && _townBridgeRuns.TryGetValue(TownBridgeCell(at), out TownBridgeRun run))
        {
            height = TownBridgePlane + run.RiseAt(at);
            return true;
        }
        height = 0f;
        return false;
    }

    internal Vector2 TownPointer(Vector2 screen)
    {
        Vector2 flat = ViewToGround(screen);
        if (_townBridgeRuns.Count == 0)
        {
            return flat;
        }

        // Cast down from the highest plank. The local span also handles rays near the end of a bridge.
        const float high = TownBridgePlane + MaxTownBridgeRise + 0.08f;
        Vector2 top = ViewToGround(screen, high);
        Vector2I cell = TownBridgeCell(flat);
        if (cell == TownBridgeCell(top) && !_townBridgeRuns.ContainsKey(cell))
        {
            return flat;
        }

        const int slices = 8;
        for (int slice = 1; slice <= slices; slice++)
        {
            float below = 1f - slice / (float)slices;
            if (!HitsDeck(below))
            {
                continue;
            }

            float above = below + 1f / slices;
            for (int i = 0; i < 7; i++)
            {
                float probe = (above + below) * 0.5f;
                if (HitsDeck(probe))
                {
                    below = probe;
                }
                else
                {
                    above = probe;
                }
            }
            return flat.Lerp(top, below);
        }
        return flat;

        bool HitsDeck(float fraction) => TryTownBridgeHeight(flat.Lerp(top, fraction), out float height)
            && fraction * high <= height;
    }

    private void AddTownBridges(TownPlan plan, int tile, Color timberHue, Color stoneHue)
    {
        _townBridgeRuns.Clear();
        _townBridgeTile = tile;
        var decking = new List<Transform3D>();
        var framing = new List<Transform3D>();
        var footings = new List<Transform3D>();
        var pegs = new List<Transform3D>();
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < plan.Width; x++)
            {
                if (plan[x, y] != TownTile.Bridge)
                {
                    continue;
                }
                Vector2 centre = new Vector2(x + 0.5f, y + 0.5f) * tile;
                bool left = Neighbor(x - 1, y, TownTile.Water);
                bool right = Neighbor(x + 1, y, TownTile.Water);
                bool north = Neighbor(x, y - 1, TownTile.Water);
                bool south = Neighbor(x, y + 1, TownTile.Water);
                int crossX = (north ? 1 : 0) + (south ? 1 : 0);
                int crossZ = (left ? 1 : 0) + (right ? 1 : 0);
                bool eastWest = crossX > crossZ || (crossX == crossZ &&
                    (Neighbor(x - 1, y, TownTile.Bridge) || Neighbor(x + 1, y, TownTile.Bridge)));
                Vector2 forward = eastWest ? Vector2.Right : Vector2.Down;
                Vector2 across = eastWest ? Vector2.Down : Vector2.Right;
                Vector2I step = eastWest ? Vector2I.Right : Vector2I.Down;
                Vector2I first = new(x, y);
                Vector2I last = first;
                while (Neighbor(first.X - step.X, first.Y - step.Y, TownTile.Bridge))
                {
                    first -= step;
                }
                while (Neighbor(last.X + step.X, last.Y + step.Y, TownTile.Bridge))
                {
                    last += step;
                }
                var bridge = new TownBridgeRun((eastWest ? first.X : first.Y) * tile,
                    ((eastWest ? last.X : last.Y) + 1) * tile, eastWest);
                _townBridgeRuns.Add(new Vector2I(x, y), bridge);

                float run = tile * (eastWest ? 1f : DepthScale);
                float reach = tile * (eastWest ? DepthScale : 1f);
                var axis = new Basis(Vector3.Up, eastWest ? 0f : -Mathf.Pi / 2f);

                Add(framing, centre, Deck - 0.11f + bridge.RiseAt(centre), new Vector3(run, 1.02f, reach - 0.15f),
                    SlopeAt(centre, forward, axis));
                const int boards = 5;
                for (int i = 0; i < boards; i++)
                {
                    float offset = tile * ((i + 0.5f) / boards - 0.5f);
                    Vector2 at = centre + forward * offset;
                    float lift = BridgeBoardLift + bridge.RiseAt(at);
                    Add(decking, at, Deck + lift, new Vector3(run / boards - 0.15f, BridgeBoardThickness, reach - 0.43f),
                        SlopeAt(at, forward, axis));
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector2 peg = at + across * (side * (tile * 0.41f));
                        Add(pegs, peg, Deck + lift + 0.225f, new Vector3(0.39f, 0.11f, 0.41f), axis);
                    }
                }

                AddRail(Vector2.Left, left);
                AddRail(Vector2.Right, right);
                AddRail(Vector2.Up, north);
                AddRail(Vector2.Down, south);

                Basis SlopeAt(Vector2 at, Vector2 along, Basis yaw)
                {
                    float rise = bridge.RiseAt(at + along) - bridge.RiseAt(at - along);
                    float length = along.X != 0f ? 2f : 2f * DepthScale;
                    return yaw * new Basis(Vector3.Back, Mathf.Atan2(rise, length));
                }

                void AddRail(Vector2 edge, bool facesWater)
                {
                    if (!facesWater)
                    {
                        return;
                    }
                    bool alongX = edge.X == 0f;
                    Vector2 span = alongX ? Vector2.Right : Vector2.Down;
                    float length = tile * (alongX ? 1f : DepthScale);
                    var yaw = new Basis(Vector3.Up, alongX ? 0f : -Mathf.Pi / 2f);
                    Vector2 rail = centre + edge * (tile * 0.5f - 0.86f);
                    float rise = bridge.RiseAt(rail);
                    Basis slope = SlopeAt(rail, span, yaw);
                    Add(decking, rail, Deck + 4f + rise, new Vector3(length, 0.52f, 0.84f), slope);
                    Add(framing, rail, Deck + 2.35f + rise, new Vector3(length, 0.35f, 0.58f), slope);
                    Add(framing, rail - edge * 0.10f, Deck - 0.91f + rise, new Vector3(length, 1.38f, 1.01f), slope);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector2 post = rail + span * (side * tile * 0.31f);
                        float postRise = bridge.RiseAt(post);
                        Add(framing, post, Deck + 1.73f + postRise, new Vector3(0.94f, 5.28f, 0.91f), yaw);
                        Add(decking, post, Deck + 4.48f + postRise, new Vector3(1.19f, 0.43f, 1.13f), yaw);
                        Add(framing, post - edge * 0.47f, Deck - 3.1f + postRise * 0.5f,
                            new Vector3(1.40f, 5.4f + postRise, 1.30f), yaw);
                    }
                    Vector2 pier = rail - edge * 1.85f;
                    float baseHeight = Mathf.Lerp(Canal, Deck, 0.32f);
                    Add(footings, pier, baseHeight, new Vector3(3f, 4.4f, 2.25f), yaw);
                }
            }
        }

        if (decking.Count == 0)
        {
            return;
        }
        Material boardsMaterial = WeatheredTimber() ?? FieldMaterial(timberHue.Lerp(new Color("#8d714e"), 0.69f));
        Material timber = FieldMaterial(timberHue.Lerp(new Color("#534235"), 0.67f));
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = boardsMaterial }, decking);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = timber }, framing);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(stoneHue.Darkened(0.18f)) }, footings);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#46433b")) }, pegs, castShadows: false);

        bool Neighbor(int x, int y, TownTile kind) => plan.InBounds(x, y) && plan[x, y] == kind;

        static void Add(List<Transform3D> pieces, Vector2 point, float height, Vector3 size, Basis basis) =>
            pieces.Add(new Transform3D(basis.ScaledLocal(size), Spatial(point, height)));
    }
}
