using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly List<Node3D> _marketLoads = [];
    private int _marketLoadsUsed;
    private BoxMesh? _marketPallet;

    internal void BeginMarketLoads() => _marketLoadsUsed = 0;

    internal void PlaceMarketLoad(Vector2 at, Vector2 outward)
    {
        if (_marketLoadsUsed == _marketLoads.Count)
        {
            _marketLoads.Add(BuildMarketLoad());
        }

        Node3D load = _marketLoads[_marketLoadsUsed++];
        load.Position = GroundSpatial(at, 0.08f);
        load.Rotation = Vector3.Up * TravelYaw(outward);
        load.Show();
    }

    internal void EndMarketLoads()
    {
        for (int i = _marketLoadsUsed; i < _marketLoads.Count; i++)
        {
            _marketLoads[i].Hide();
        }
    }

    private Node3D BuildMarketLoad()
    {
        var load = new Node3D();
        _viewport.AddChild(load);
        _grainSackMesh ??= LoadGrainSack();
        _marketPallet ??= new BoxMesh { Size = Vector3.One, Material = TravelTimber() };
        load.AddChild(new MeshInstance3D
        {
            Mesh = _marketPallet,
            Position = Vector3.Up * 0.31f,
            Scale = new Vector3(9.6f, 0.62f, 6.6f),
        });
        float seat = _grainSackMesh is CapsuleMesh ? 1.65f : 0.65f;
        load.AddChild(new MeshInstance3D
        {
            Mesh = _grainSackMesh,
            Position = new Vector3(-1.9f, seat, 0.55f),
            Rotation = Vector3.Up * 0.22f,
            Scale = new Vector3(4.55f, 4.45f, 4.40f),
        });
        load.AddChild(new MeshInstance3D
        {
            Mesh = _grainSackMesh,
            Position = new Vector3(2.28f, seat, -0.58f),
            Rotation = Vector3.Up * -0.51f,
            Scale = new Vector3(3.6f, 3.7f, 4.0f),
        });
        return load;
    }
}
