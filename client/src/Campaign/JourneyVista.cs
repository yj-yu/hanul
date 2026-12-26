using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>성문 앞 길. 타이틀은 강 건너에서, 출신지를 정할 때는 나루 가까이에서 본다.</summary>
internal sealed partial class JourneyVista : TextureRect
{
    private readonly SubViewport _view = new() { OwnWorld3D = true, TransparentBg = true, GuiDisableInput = true };
    private readonly Camera3D _eye = new() { Projection = Camera3D.ProjectionType.Orthogonal, Far = 1600 };
    private readonly MeshInstance3D _land = new(), _town = new(), _road = new();
    private readonly MultiMeshInstance3D _trees = new();
    private Region? _home;
    private bool _settingOut;
    private float _age, _elapsed, _bearing;

    internal static JourneyVista Attach(Node parent, bool setup)
    {
        // 편집기 뒤는 렌더하지 않는다. 보이는 부분의 픽셀 비율과 세로 화각은 그대로다.
        var frame = new Control { Size = new(setup ? 308 : 640, 360), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        parent.AddChild(frame);
        frame.AddChild(new Dawn { Size = frame.Size, Setup = setup, MouseFilter = MouseFilterEnum.Ignore });
        var vista = new JourneyVista { Size = frame.Size, _settingOut = setup };
        frame.AddChild(vista);
        if (setup)
            frame.AddChild(TitleScene.Shade(new(195, 0), new(113, 360), false, 1f, reverse: true));
        return vista;
    }

    // 먼 하늘만 화면에 고정한다. 해 앞을 지나는 능선은 아래의 입체 지형이다.
    private sealed partial class Dawn : Control
    {
        internal bool Setup;

        public override void _Draw()
        {
            int x = Setup ? 174 : 396, y = Setup ? 57 : 67;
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
            int r = Setup ? 12 : 19;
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
        _view.AddChild(_town);
        _view.AddChild(_trees);
        _view.AddChild(_road);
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
        _town.Mesh = JourneyVillage.Build(seed, port, cold, dry);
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
        var grove = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = Copse(cold || forest, dry || (!cold && seed % 3 == 1)),
            InstanceCount = dry ? 30 : forest ? 156 : 96,
        };
        for (int i = 0; i < grove.InstanceCount; i++)
        {
            bool near = i % 3 != 0;
            float z = near ? Pick(116, 213) : Pick(-115, -10);
            float x = (i % 2 == 0 ? 1 : -1) * Pick(near ? 46 : 104, 318);
            float size = Pick(1.5f, 4.7f) * (near ? 1.35f : 1);
            Basis axes = new Basis(Vector3.Up, Pick(-1, 1)).Scaled(new Vector3(size, size * 1.3f, size));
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
        tree.Face(new(-3,.13f,0), new(0,.13f,-1), new(3,.13f,.4f), new(-1,.13f,2), ink);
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
            tree.Face(low + east, low + east + Vector3.Up * .23f, right, right, warm);
        }
        return tree.Finish();
    }

    public override void _Process(double delta)
    {
        if (UiFx.Still || GameOptions.LowGraphics || !IsVisibleInTree()) return;
        _elapsed += (float)delta;
        if (_elapsed < 1f / 24) return;
        _age += _elapsed;
        _elapsed = 0;
        Frame();
    }

    private void Frame()
    {
        float drift = Mathf.Sin(_age * .23f);
        _eye.RotationDegrees = new(-20, _bearing + drift * 3, 0);
        _eye.Size = _settingOut ? 342 : 278 - drift * 7;
        // 화면 오른쪽의 편집기 폭만큼 광축을 옮긴다. 전경을 옆으로 늘이지 않는다.
        _eye.Position = _eye.Basis * new Vector3(_settingOut ? (Size.X * .5f - 123) * _eye.Size / Size.Y : 0, _settingOut ? -6 : 28, 660);
        // 다리 위의 한 무리는 성문 쪽으로 걸어간 뒤 멈춘다.
        float z = UiFx.Still || GameOptions.LowGraphics ? 55 : Math.Max(6, 103 - _age * 5.5f);
        float deck = Mathf.Clamp((z - 20) / 70, 0, 1);
        _road.Position = new(0, .18f + 2 * Mathf.Sin(Mathf.Pi * deck), z);
        _road.RotationDegrees = new(-5 * Mathf.Cos(Mathf.Pi * deck) * Mathf.Sin(Mathf.Pi * deck), 0, 0);
        _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }
}
