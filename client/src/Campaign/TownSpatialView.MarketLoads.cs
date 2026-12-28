using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly List<(Node3D Base, MeshInstance3D Sack, Vector3 Home)> _marketLoads = [];
    private int _marketLoadsUsed;
    private BoxMesh? _marketPallet;

    internal void BeginMarketLoads()
    {
        BeginErrandBaskets();
        // The guard is staged after EndMarketLoads. Retire the previous
        // frame's parcel here, including on a cutaway or a street rebuild.
        if (_watchParcel != null && !AttachedToField(_watchParcel)) _watchParcel = null;
        if (_watchParcel is { Visible: true }) _watchParcel.Hide();
        _marketLoadsUsed = 0;
    }

    internal void PlaceMarketLoad(Vector2 at, Vector2 outward, float lift, bool grain)
    {
        if (_marketLoadsUsed == _marketLoads.Count)
        {
            _marketLoads.Add(BuildMarketLoad());
        }

        (Node3D load, MeshInstance3D sack, Vector3 rest) = _marketLoads[_marketLoadsUsed++];
        load.Position = GroundActorSpatial(at, 0.08f);
        load.Rotation = Vector3.Up * TravelYaw(outward);
        // Slots are reused across crews and on the other side of the door.
        // Replace only the lifting parcel. Keep both feet of the pallet down.
        Mesh canvas = grain ? GrainSack.Value.Mesh : _grainSackMesh!;
        float scale = grain && RoomView ? TownView.RoomPersonScale / UnitSprites.PersonDisplayScale : 1f;
        if (sack.Mesh != canvas)
        {
            sack.Mesh = canvas;
            load.Scale = Vector3.One * scale;
            sack.Scale = grain ? new(.58f, .67f, .59f) : new(4.55f, 4.45f, 4.40f);
        }
        if (grain)
        {
            rest = new(-1.9f, .65f, .55f);
            AddContact(at, scale: 1.08f * scale);
        }
        Vector3 shifted = rest + new Vector3(lift * 0.23f, lift, 0f);
        if (sack.Position != shifted)
        {
            sack.Position = shifted;
            sack.Rotation = new Vector3(lift * 0.19f, 0.22f, -lift * 0.16f);
        }
        load.Show();
    }

    internal void EndMarketLoads()
    {
        EndErrandBaskets();
        for (int i = _marketLoadsUsed; i < _marketLoads.Count; i++)
        {
            _marketLoads[i].Base.Hide();
        }
    }

    private (Node3D, MeshInstance3D, Vector3) BuildMarketLoad()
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
        Vector3 rest = new(-1.9f, seat, 0.55f);
        var workingSack = new MeshInstance3D
        {
            Mesh = _grainSackMesh,
            Position = rest,
            Rotation = Vector3.Up * 0.22f,
            Scale = new Vector3(4.55f, 4.45f, 4.40f),
        };
        load.AddChild(workingSack);
        load.AddChild(new MeshInstance3D
        {
            Mesh = _grainSackMesh,
            Position = new Vector3(2.28f, seat, -0.58f),
            Rotation = Vector3.Up * -0.51f,
            Scale = new Vector3(3.6f, 3.7f, 4.0f),
        });
        return (load, workingSack, rest);
    }
}
