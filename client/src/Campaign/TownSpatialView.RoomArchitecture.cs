using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private Node3D? _roomWestWall;
    private Node3D? _roomEastWall;

    private void AddRoomArchitecture(Rect2 bounds, TownStyleDef? style)
    {
        Color trim = new Color("#665044").Lerp(MaterialColor(style?.Colors.Trim ?? "#795a48"), 0.55f);
        Color plaster = new Color("#ab9980").Lerp(MaterialColor(style?.Colors.Wall ?? "#ad967c"), 0.61f);
        var shader = new Shader { Code = WallShader };
        ShaderMaterial beam = WallMaterial(shader, trim, new Vector2(8f, 15f), stagger: false, 0.39f);
        ShaderMaterial infill = WallMaterial(shader, plaster, new Vector2(14f, 12f), stagger: false, 0.27f);
        PaintArchitecture(beam, TerrainMaterial.PaintedPine);
        PaintArchitecture(infill, TerrainMaterial.PaintedPlaster);
        Material joinery = FieldMaterial(trim.Lightened(0.18f));
        Material iron = FieldMaterial(new Color("#46433a"));
        var parts = new Dictionary<(Node3D Parent, Material Material), List<Transform3D>>();

        float span = bounds.Size.X;
        float tall = _roomWallHeight;
        float depth = bounds.Size.Y * DepthScale;
        var back = new Node3D { Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.Position.Y)) };
        _fortifications.AddChild(back);
        Timber(back, new Vector3(0f, 3.8f, 1.8f), new Vector3(span, 4.9f, 3.7f), beam);
        Timber(back, new Vector3(0f, tall - 2.5f, 1.9f), new Vector3(span + 3f, 4.8f, 5.1f), beam);
        Timber(back, new Vector3(0f, tall - 5.5f, 2.6f), new Vector3(span - 1f, 0.85f, 5.1f), joinery);
        foreach (float fraction in new[] { 0f, 0.30f, 0.60f, 0.90f, 1f })
        {
            float x = span * (fraction - 0.5f);
            Timber(back, new Vector3(x, tall * 0.51f, 1.85f), new Vector3(3.1f, tall, 4.9f), beam);
            Timber(back, new Vector3(x, 4.1f, 2.6f), new Vector3(5.1f, 4f, 5f), joinery);
        }

        _roomPanes ??= new StandardMaterial3D
        {
            AlbedoColor = new Color("#9da8b5"),
            Roughness = 1f,
            EmissionEnabled = true,
        };
        foreach (float fraction in RoomWindowFractions)
        {
            float middle = span * (fraction - 0.5f);
            float aperture = RoomWindowWidth(span);
            float centre = (RoomWindowSill + RoomWindowLintel) * .5f;
            // Recess the paper behind the lattice. The same cross rail splits
            // the real projected pool at the sill, even when the camera turns.
            Timber(back, new Vector3(middle, centre, .65f),
                new Vector3(aperture, RoomWindowLintel - RoomWindowSill, .54f), _roomPanes);
            Timber(back, new Vector3(middle, centre, 2.05f), new Vector3(aperture, .86f, 2.62f), beam);
            Timber(back, new Vector3(middle, RoomWindowSill - 1.14f, 3.35f),
                new Vector3(aperture + 4.2f, 1.08f, 5.8f), beam);
            Timber(back, new Vector3(middle, RoomWindowSill, 2.5f), new Vector3(aperture + 3.2f, 1.5f, 5f), joinery);
            Timber(back, new Vector3(middle, RoomWindowLintel, 2.05f), new Vector3(aperture + 1.7f, 1.4f, 3.8f), beam);
            foreach (float x in new[] { -0.5f, 0f, 0.5f })
            {
                Timber(back, new Vector3(middle + aperture * x, centre, 1.9f),
                    new Vector3(x == 0f ? 0.62f : 1.3f, RoomWindowLintel - RoomWindowSill, 2.6f), beam);
            }
        }

        var entry = new Node3D { Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.End.Y)) };
        _fortifications.AddChild(entry);
        Timber(entry, new Vector3(0f, -1.9f, 3.3f), new Vector3(29f, 1.8f, 8.4f), beam);
        Timber(entry, new Vector3(0f, -3.3f, 6.3f), new Vector3(31.5f, 1.3f, 6f), joinery);
        foreach (int side in new[] { -1, 1 })
        {
            Timber(entry, new Vector3(side * 16f, 2f, 0.4f), new Vector3(3.6f, 6.2f, 5.4f), beam);
            Timber(entry, new Vector3(side * 16f, 5.25f, 0.4f), new Vector3(4.2f, 0.85f, 5.95f), joinery);
        }

        _roomWestWall = Side(bounds.Position.X, -1f);
        _roomEastWall = Side(bounds.End.X, 1f);

        foreach (((Node3D parent, Material material), List<Transform3D> pieces) in parts)
        {
            AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = material }, pieces, parent);
        }

        void Timber(Node3D parent, Vector3 at, Vector3 size, Material material)
        {
            var key = (parent, material);
            if (!parts.TryGetValue(key, out List<Transform3D>? pieces))
            {
                pieces = new List<Transform3D>();
                parts.Add(key, pieces);
            }
            pieces.Add(new Transform3D(Basis.Identity.ScaledLocal(size), at));
        }

        Node3D Side(float x, float direction)
        {
            var wall = new Node3D { Position = Spatial(new Vector2(x, bounds.Position.Y)) };
            _fortifications.AddChild(wall);
            float height = tall * 0.80f;
            float run = depth * 0.91f;
            Timber(wall, new Vector3(0f, height * 0.49f, run * 0.5f), new Vector3(3.5f, height, run), infill);
            Timber(wall, new Vector3(0f, height - 1.1f, run * 0.5f), new Vector3(6.2f, 3.7f, run + 2f), beam);
            Timber(wall, new Vector3(-direction * 1.7f, height * 0.25f, run * 0.5f), new Vector3(2.6f, 2.25f, run), joinery);
            for (int i = 0; i <= 4; i++)
            {
                float z = run * i / 4f;
                Timber(wall, new Vector3(-direction * 1.3f, height * 0.48f, z), new Vector3(4.2f, height, 4.55f), beam);
                Timber(wall, new Vector3(-direction * 3.6f, height * 0.67f, z), new Vector3(0.7f, 2.0f, 2.1f), iron);
            }
            return wall;
        }
    }

    private void UpdateRoomCutaway(float facing)
    {
        ShowSide(_roomWestWall, facing);
        ShowSide(_roomEastWall, -facing);

        static void ShowSide(Node3D? wall, float away)
        {
            if (wall is null)
            {
                return;
            }
            float exposed = Mathf.SmoothStep(-0.025f, 0.27f, away);
            wall.Visible = exposed > 0.036f;
            if (wall.Visible)
            {
                wall.Scale = new Vector3(1f, Mathf.Max(0.13f, exposed), 1f);
            }
        }
    }
}
