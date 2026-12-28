using Godot;

namespace Hanul.Client.Campaign;

/// <summary>One opaque vertex-colour mesh per vignette, authored in logical pixels.</summary>
internal sealed class StoryGeometry : IDisposable
{
    private readonly SurfaceTool s = new();
    public StoryGeometry() => s.Begin(Mesh.PrimitiveType.Triangles);
    public void Dispose() => s.Dispose();

    public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color paint)
    {
        s.SetColor(paint);
        s.AddVertex(a); s.AddVertex(b); s.AddVertex(c);
        s.AddVertex(a); s.AddVertex(c); s.AddVertex(d);
    }

    // Closed on the top and sides. Undersides never face the camera.
    public void Beam(Vector3 a, Vector3 b, float width, float height, Color rim, Color front, Color side)
    {
        Vector3 across = (b - a).Cross(Vector3.Up).Normalized() * (width / 2);
        Vector3 down = Vector3.Down * height;
        Vector3 l = a - across, r = a + across, m = b - across, n = b + across;
        Face(l, m, n, r, rim);
        Face(r, n, n + down, r + down, front);
        Face(l, m, m + down, l + down, side);
        Face(l, r, r + down, l + down, side);
        Face(m, n, n + down, m + down, side);
    }

    public void Cap(Vector3 at, float w, float d, float h, Color top, Color front, Color side)
    {
        Vector3 half = Vector3.Right * (w / 2);
        Beam(at - half, at + half, d, h, top, front, side);
    }

    public ArrayMesh Finish()
    {
        s.SetMaterial(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        });
        return s.Commit();
    }
}
