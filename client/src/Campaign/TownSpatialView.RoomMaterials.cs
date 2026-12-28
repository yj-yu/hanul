using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // FirstView groups shader passes by resource identity. Keep the paint
    // parameters specific to the town while sharing the uncut wall program.
    private static readonly Lazy<Shader> RoomWallShader = new(() => new Shader { Code = "#define ROOM_FITTINGS\n" + WallShader });

    // Same program as the veranda, but the outdoor light must not alter the
    // colours of the fittings. Only closed primitives use this material.
    private StandardMaterial3D? _roomPigment;
    private StandardMaterial3D RoomPigment => _roomPigment ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
        Roughness = 1f,
    };

    private readonly record struct RoomFinish(Material? Surface, Color Pigment)
    {
        public static implicit operator RoomFinish(Material material) => new(material, Colors.White);
        public static implicit operator RoomFinish(Color pigment) => new(null, pigment);
    }

    // Keep a separate collection for each shape and each movable wall.
    // Only grain, masonry, window paper and fire require their own surfaces.
    private sealed class RoomParts
    {
        internal readonly Dictionary<Material, List<Transform3D>> Surfaces = new();
        internal readonly List<(Transform3D Placement, Color Tint)> Solids = new();

        internal void Add(Transform3D placement, RoomFinish finish)
        {
            if (finish.Surface is not { } material)
            {
                Solids.Add((placement, finish.Pigment));
                return;
            }
            if (!Surfaces.TryGetValue(material, out var group)) Surfaces.Add(material, group = new());
            group.Add(placement);
        }
    }

    private void AddRoomParts(RoomParts pieces, Func<PrimitiveMesh> shape, Node3D? parent = null)
    {
        foreach (var (material, group) in pieces.Surfaces)
        {
            var mesh = shape();
            mesh.Material = material;
            AddFieldInstances(mesh, group, parent);
        }
        int count = pieces.Solids.Count;
        if (count == 0) return;
        var solid = shape();
        solid.Material = RoomPigment;
        var batch = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = solid,
            InstanceCount = count,
        };
        for (int i = 0; i < count; ++i)
        {
            var (placement, tint) = pieces.Solids[i];
            batch.SetInstanceTransform(i, placement);
            batch.SetInstanceColor(i, tint);
        }
        (parent ?? _fortifications).AddChild(new MultiMeshInstance3D { Multimesh = batch });
    }
}
