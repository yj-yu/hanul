using Godot;

namespace Hanul.Client.Campaign;

internal static partial class AtlasTown
{
    // Share the uploaded opaque faces across every instance of this model.
    // No physics bodies, per-frame hit map or GPU readback for a mouse pick.
    internal sealed record Model(ArrayMesh Mesh, Vector3[] Faces)
    {
        internal bool Covers(Transform3D toEye, Vector2 sample)
        {
            Vector2 Project(Vector3 vertex)
            {
                Vector3 v = toEye * vertex;
                return new Vector2(v.X, v.Y) - sample;
            }

            // Match the diagonal used by Face, even for a bent eave. Edge-on
            // triangles and repeated vertices must never catch the entire line.
            static bool Inside(Vector2 a, Vector2 b, Vector2 c)
            {
                float u = a.Cross(b), v = b.Cross(c), w = c.Cross(a);
                return (u >= 0 && v >= 0 && w >= 0 || u <= 0 && v <= 0 && w <= 0)
                    && (u != 0 || v != 0 || w != 0);
            }

            for (int i = 0; i < Faces.Length; i += 4)
            {
                Vector2 a = Project(Faces[i]), c = Project(Faces[i + 2]);
                if (Inside(a, Project(Faces[i + 1]), c) || Inside(a, c, Project(Faces[i + 3]))) return true;
            }
            return false;
        }
    }

    // The map's camera always looks north. Only the south and two side
    // faces of a block can show, even at the largest settlement yaw.
    private sealed partial class Builder
    {
        private static readonly Lazy<StandardMaterial3D> Material = new(() => new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        });

        private readonly List<Vector3> _vertices;
        private readonly List<Color> _paint;
        private readonly List<int> _indices;

        // Assemble faces in managed memory. Each silhouette needs one set
        // of packed arrays and shares its material with the entire atlas.
        private void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour)
        {
            int i = _vertices.Count;
            _vertices.Add(a); _vertices.Add(b); _vertices.Add(c); _vertices.Add(d);
            _paint.Add(colour); _paint.Add(colour); _paint.Add(colour); _paint.Add(colour);
            _indices.Add(i); _indices.Add(i + 1); _indices.Add(i + 2);
            _indices.Add(i); _indices.Add(i + 2); _indices.Add(i + 3);
        }

        private void Panel(Vector3 a, Vector3 b, float height, Color colour)
        {
            Vector3 drop = Vector3.Down * height;
            Face(a, b, b + drop, a + drop, colour);
        }

        private void Block(Vector3 centre, float width, float depth, float height, Color top, Color front, Color side)
        {
            Vector3 dx = Vector3.Right * (.5f * width);
            Vector3 dz = Vector3.Back * (.5f * depth);
            Vector3 near = centre + dz, far = centre - dz;
            Face(far - dx, far + dx, near + dx, near - dx, top);
            Panel(near - dx, near + dx, height, front);
            Panel(far - dx, near - dx, height, side);
            Panel(far + dx, near + dx, height, side);
        }

        private Model Finish()
        {
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            Vector3[] faces = _vertices.ToArray();
            arrays[(int)Mesh.ArrayType.Vertex] = faces;
            arrays[(int)Mesh.ArrayType.Color] = _paint.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(0, Material.Value);
            return new Model(mesh, faces);
        }
    }
}
