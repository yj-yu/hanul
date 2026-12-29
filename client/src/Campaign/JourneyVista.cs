using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>성문 앞 길. 타이틀은 강 건너에서, 출신지를 정할 때는 나루 가까이에서 본다.</summary>
internal sealed partial class JourneyVista : TextureRect
{
    // The quiet side of the valley stays cool. Shafts of dawn cross the
    // ground and the canopies in the same world coordinates, independent
    // of camera position. No screen copy, time uniform or extra light pass.
    private static readonly Lazy<Shader> ValleyLight = new(() => new Shader { Code = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;
        varying vec3 point;
        void vertex() {
            point = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }
        void fragment() {
            vec3 dye = COLOR.rgb;
            float z = point.z;
            float ray = point.x + .63 * z - 26.;
            float crest = sin(.047 * ray + sin(ray * .022) * .95) + .39 * sin(.12 * ray);
            float edge = smoothstep(-.3, .24, crest - .17 + point.y * .073);
            float light = edge * .7 + .3 * smoothstep(-1., .88, crest);
            float field = smoothstep(-149., -122., z);
            float near_bank = smoothstep(104., 400., z);
            float warmth = 1. - smoothstep(36., 250., abs(ray));
            vec3 shade = mix(vec3(.61,.72,.91), vec3(1.05,1.,.94), .12 + light * .88);
            vec3 amber = vec3(.20,.10,.028) * warmth;
            dye *= mix(vec3(1.), shade * (1.-.28*near_bank), field);
            dye += amber * (.14 + .6 * light) * field;
            // The far ranges and the top of the pagoda catch the same glow.
            float haze = smoothstep(5., 83., point.y - z*.19) * (1.-smoothstep(9.,162.,abs(point.x-52.)));
            dye = mix(dye, vec3(1.,.75,.55), haze*.32);
            ALBEDO = OUTPUT_IS_SRGB ? dye : pow(dye, vec3(2.2));
        }
        """ });
    private readonly SubViewport _view = new() { OwnWorld3D = true, TransparentBg = true, GuiDisableInput = true };
    private readonly Camera3D _eye = new() { Projection = Camera3D.ProjectionType.Orthogonal, Far = 1600 };
    private readonly MeshInstance3D _land = new(), _town = new(), _road = new();
    private JourneyRiver _river = null!;
    private readonly MultiMeshInstance3D _trees = new();
    private Region? _home;
    private bool _settingOut;
    private float _age, _bearing;
    private float _homeView = 342;
    private Dawn _sky = null!;
    private Control? _edge;

    private static JourneyVista? _arrival;

    internal static void Enter(SceneTree tree, string scene)
    {
        var layer = new CanvasLayer { Layer = -12 };
        tree.Root.AddChild(layer);
        JourneyVista vista = Attach(layer, setup: false);
        vista.Visit(null);
        vista.ChangeScene(tree, scene, layer);
    }

    // Hold on to the chosen home through the frame where the outgoing
    // scene has left the tree but the next UI hasn't entered it yet.
    internal void CarryTo(string scene)
    {
        SceneTree tree = GetTree();
        var layer = new CanvasLayer { Layer = -12 };
        tree.Root.AddChild(layer);
        layer.AddChild(new ColorRect { Size = new(640, 360), Color = UiPalette.Void,
            MouseFilter = MouseFilterEnum.Ignore });
        var frame = GetParent<Control>();
        frame.Reparent(layer, keepGlobalTransform: false);
        if (scene == Main.CampaignScenePath)
        {
            // The editor no longer covers the right side. Reveal the rest
            // of the very same valley without stretching the image.
            _settingOut = false;
            _edge?.Hide();
            _sky.Setup = false;
            _sky.Size = frame.Size = Size = new(640, 360);
            _sky.QueueRedraw();
            _view.Size = (Vector2I)Size;
            SelfModulate = Colors.White;
        }
        Frame(immediate: true);
        ChangeScene(tree, scene, layer);
    }

    private void ChangeScene(SceneTree tree, string scene, CanvasLayer layer)
    {
        if (scene == Main.TitleScenePath || (scene == Main.HeroSetupScenePath && _settingOut)
            || (scene == Main.CampaignScenePath && CampaignHandoff.HeroSetup != null))
            _arrival = this;
        tree.SceneChanged += Arrived;
        if (tree.ChangeSceneToFile(scene) != Error.Ok) Arrived();

        void Arrived()
        {
            tree.SceneChanged -= Arrived;
            _arrival = null;
            layer.QueueFree();
        }
    }

    // Ready runs before SceneChanged releases the travelling layer. Only the
    // matching hometown may claim its sky, camera, village and moving convoy.
    internal static Control? TakeHome(Control parent, int index, ContentId home)
    {
        if (_arrival is not { } vista || vista._settingOut || vista._home?.Id != home) return null;
        _arrival = null;
        var frame = vista.GetParent<Control>();
        frame.Reparent(parent, keepGlobalTransform: false);
        parent.MoveChild(frame, index);
        vista.Frame(immediate: true);
        return frame;
    }

    internal static JourneyVista Attach(Node parent, bool setup)
    {
        if (_arrival is { } vistaAtDawn && vistaAtDawn._settingOut == setup)
        {
            _arrival = null;
            vistaAtDawn.GetParent().Reparent(parent, keepGlobalTransform: false);
            // Still mode can be requested by the arriving title itself.
            if (UiFx.Still) vistaAtDawn._age = 0;
            vistaAtDawn.Frame(immediate: true);
            return vistaAtDawn;
        }
        // 편집기 뒤는 렌더하지 않는다. 보이는 부분의 픽셀 비율과 세로 화각은 그대로다.
        var frame = new Control { Size = new(setup ? 308 : 640, 360), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        parent.AddChild(frame);
        var sky = new Dawn { Size = frame.Size, Setup = setup, MouseFilter = MouseFilterEnum.Ignore };
        frame.AddChild(sky);
        var vista = new JourneyVista { Size = frame.Size, _settingOut = setup, _sky = sky };
        frame.AddChild(vista);
        if (setup)
        {
            vista._edge = TitleScene.Shade(new(195, 0), new(113, 360), false, 1f, reverse: true);
            frame.AddChild(vista._edge);
        }
        return vista;
    }

    // 먼 하늘만 화면에 고정한다. 해 앞을 지나는 능선은 아래의 입체 지형이다.
    private sealed partial class Dawn : Control
    {
        internal bool Setup;

        public override void _Draw()
        {
            int x = Setup ? 166 : 396, y = Setup ? 79 : 67;
            Color night = new("#172247"), violet = new("#83588a"), morning = new("#ffbb83");
            for (int row = 0; row < 180; row += 2)
            {
                float t = row / (float)y;
                Color sky = t < .67f ? night.Lerp(violet, t / .67f) : violet.Lerp(morning, Mathf.Min(1, (t - .67f) * 2.1f));
                DrawRect(new(0, row, 640, 2), sky);
            }
            var stars = new Random(76);
            for (int i = 0; i < 130; i++)
                DrawRect(new(stars.Next(640), stars.Next(y), i % 4 == 0 ? 2 : 1, 1), new Color(1, .94f, .72f, .55f));
            int r = Setup ? 10 : 19;
            for (int i = 26; i > 0; i--)
                DrawCircle(new(x, y), r + i * i * .12f, new Color(1, .61f, .34f, .023f));
            for (int j = -r; j <= r; j++)
            {
                int span = Mathf.RoundToInt(Mathf.Sqrt(r * r - j * j));
                DrawRect(new(x - span, y + j, span * 2 + 1, 1), new Color("#fff1b6"));
            }
            for (int i = 0; i < 42; i++)
            {
                int cx = stars.Next(640), cy = stars.Next(y / 2, y + 20);
                DrawRect(new(cx, cy, stars.Next(12, 98), 1 + i % 2), new Color(1, .77f, .68f, .36f));
                DrawRect(new(cx + 12, cy - 2, stars.Next(7, 36), 2), new Color(1, .63f, .6f, .25f));
            }
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
        ExpandMode = ExpandModeEnum.IgnoreSize;
        _view.Size = (Vector2I)Size;
        AddChild(_view);
        _view.AddChild(_eye);
        _view.AddChild(_land);
        _river = new JourneyRiver(_view);
        _view.AddChild(_town);
        _view.AddChild(_trees);
        _view.AddChild(_road);
        var light = new ShaderMaterial { Shader = ValleyLight.Value };
        _town.MaterialOverride = _land.MaterialOverride = _trees.MaterialOverride = light;
        _eye.Current = true;
        Texture = _view.GetTexture();
    }

    internal void Visit(Region? home)
    {
        if (_land.Mesh is not null && _home == home) return;
        _home = home;
        SelfModulate = _settingOut ? new Color("#d9e4ff") : Colors.White;
        int seed = 107;
        if (home != null)
            foreach (char c in home.Id.Value) seed = unchecked(seed * 31 + c) & 0x7fffffff;
        bool port = home?.Port ?? true;
        bool cold = home?.Terrain == Terrain.Mountain;
        bool dry = home?.Terrain is Terrain.Desert or Terrain.Steppe;
        _land.Mesh = JourneyLandscape.Build(seed, port, cold, dry);
        int walls = home?.City.Walls ?? 3;
        bool capital = home?.Capital ?? true;
        _homeView = capital || walls >= 3 ? 342 : walls == 2 ? 320 : 296;
        _town.Mesh = JourneyVillage.Build(seed, port, cold, dry, walls, capital);
        _river.Visit(_town.Mesh, port, cold);
        _road.Mesh = JourneyCaravan.Build(port, dry);
        Plant(seed, dry, cold, home?.Terrain is Terrain.Forest or Terrain.Jungle);
        _age = 0;
        _bearing = _settingOut ? (seed % 13 - 6) : -5;
        Frame();
    }

    private void Plant(int seed, bool dry, bool cold, bool forest)
    {
        var rng = new Random(seed);
        float Pick(float lo, float hi) => Mathf.Lerp(lo, hi, rng.NextSingle());
        float margin = _homeView < 310 ? 74 : _homeView < 332 ? 89 : 105;
        int fringe = dry ? 6 : forest ? 46 : 31;
        var grove = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = Copse(cold || forest, dry || (!cold && seed % 3 == 1)),
            InstanceCount = fringe + (dry ? 32 : forest ? 135 : 94),
        };
        for (int i = 0; i < grove.InstanceCount; i++)
        {
            // Keep the flooded fields and both bridge approaches clear.
            bool far = i < fringe;
            bool near = !far && i % 4 < 2;
            float z = far ? Pick(-128, -121) : near ? Pick(118, 225) : Pick(-111, -15);
            float x = far ? Pick(-147, 147) : (i % 2 == 0 ? 1 : -1) * Pick(near ? 119 : margin, 277);
            float size = Pick(2.1f, 4.9f) * (far ? .6f : near ? 1.34f : .95f);
            Basis axes = new Basis(Vector3.Up, Pick(-.34f, .34f)).Scaled(
                new Vector3(size, size * Pick(1.02f, 1.46f), size));
            grove.SetInstanceTransform(i, new(axes, new(x, 0, z)));
        }
        _trees.Multimesh = grove;
    }

    // 수관에 층을 내고 양지 쪽에만 여명색을 남긴다. 수풀 전부를 한 번에 그린다.
    private static Mesh Copse(bool pine, bool rust)
    {
        using var tree = new StoryGeometry();
        Color ink = new("#152233"), bark = new("#47343c");
        Color dark = new(rust ? "#6c3543" : "#183d44"), mid = new(rust ? "#aa4c37" : "#29635a");
        Color warm = new(rust ? "#ed8850" : pine ? "#6c9888" : "#84a956");
        tree.Cap(new(0, 3, 0), .55f, .54f, 3, bark, ink, bark);
        tree.Face(new(-4,.055f,3), new(-.9f,.055f,-.6f), new(1.6f,.055f,.4f), new(-2,.055f,4.4f), ink);
        tree.Face(new(-3,.068f,4), new(-3,.068f,1.8f), new(.9f,.068f,1), new(-1,.068f,4), ink);
        for (int i = 0; i < 6; i++)
        {
            float radius = pine ? 2.5f - i * .34f : i == 5 ? 1.3f : 1.7f;
            Vector3 low = new(pine ? 0 : Mathf.Sin(i * 4) * 1.4f, 1 + i * .68f, Mathf.Cos(i * 3) * .48f);
            Vector3 top = low + Vector3.Up * (pine ? 2 : 1.5f);
            Vector3 east = Vector3.Right * radius, south = Vector3.Back * radius * .83f;
            Vector3 left = top - east * (pine ? .03f : .62f), right = top + east * (pine ? .03f : .62f);
            tree.Face(low - east, low + south, top + south * .45f, left, dark);
            tree.Face(low + south, low + east, right, top + south * .45f, mid);
            tree.Face(low + east, low - south, top - south * .51f, right, warm);
            tree.Face(low - south, low - east, left, top - south * .51f, dark);
            tree.Face(left, top + south * .45f, right, top - south * .51f, warm);
            // Broken rims and sunlit shoulders remain wider than a pixel
            // even on the narrower origin screen.
            var shoulder = (low + east).Lerp(right, .36f);
            var glint = shoulder + east * .16f + Vector3.Up * .18f;
            tree.Face(shoulder + south * .22f, glint, right, right - east * .4f + south * .12f,
                i >= 4 ? warm.Lerp(new Color("#ffe092"), .38f) : warm);
            tree.Face(low + south, low + east, shoulder, low + south + Vector3.Up * .24f, dark);
        }
        return tree.Finish();
    }

    public override void _Process(double delta)
    {
        if (UiFx.Still || GameOptions.LowGraphics || GameOptions.ReduceCameraMotion || !IsVisibleInTree()) return;
        // Keep the camera on the same display frame as the passing convoy.
        _age += (float)delta;
        Frame();
    }

    private void Frame(bool immediate = false)
    {
        float drift = Mathf.Sin(_age * .23f);
        _eye.RotationDegrees = new(_settingOut ? -17 : -20, _bearing + drift * 3, 0);
        _eye.Size = _settingOut ? _homeView : 278 - drift * 7;
        // 화면 오른쪽의 편집기 폭만큼 광축을 옮긴다. 전경을 옆으로 늘이지 않는다.
        _eye.Position = _eye.Basis * new Vector3(_settingOut ? (Size.X * .5f - 123) * _eye.Size / Size.Y : 0, _settingOut ? 4 : 28, 660);
        // 다리 위의 한 무리는 성문 쪽으로 걸어간 뒤 멈춘다.
        float z = UiFx.Still || GameOptions.LowGraphics || GameOptions.ReduceCameraMotion ? 55 : Math.Max(6, 103 - _age * 5.5f);
        float deck = Mathf.Clamp((z - 20) / 70, 0, 1);
        _road.Position = new(0, .18f + 2 * Mathf.Sin(Mathf.Pi * deck), z);
        _road.RotationDegrees = new(-5 * Mathf.Cos(Mathf.Pi * deck) * Mathf.Sin(Mathf.Pi * deck), 0, 0);
        float sun = _settingOut ? 43f : 76f;
        _river.Frame(_age, (sun * _eye.Size / Size.Y - 55 * _eye.Basis.X.Z) / _eye.Basis.X.X);
        // On a deferred scene change the viewport may draw before the next
        // transform notification. Static views only get this single draw.
        if (_age == 0 || immediate)
        {
            _eye.ForceUpdateTransform();
            _road.ForceUpdateTransform();
        }
        _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }
}
