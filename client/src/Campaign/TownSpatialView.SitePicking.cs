using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal static Aabb? SiteClickVolume(Node3D root)
    {
        Aabb? bounds = null;
        Visit(root);
        return bounds?.Grow(0.7f);

        void Visit(Node parent)
        {
            foreach (Node child in parent.GetChildren())
            {
                if (child is VisualInstance3D { Visible: true } visual && child is (MeshInstance3D or MultiMeshInstance3D))
                {
                    Aabb local = visual.GetAabb();
                    // Keep the volume on the solid model. Planar mist and halo sprites do not extend it.
                    if (local.HasVolume())
                    {
                        Transform3D transform = visual.GlobalTransform;
                        Aabb world = new(transform * local.Position, Vector3.Zero);
                        for (int i = 0; i < 8; i++)
                        {
                            world = world.Expand(transform * local.GetEndpoint(i));
                        }
                        bounds = bounds?.Merge(world) ?? world;
                    }
                }
                Visit(child);
            }
        }
    }

    internal bool HitsSiteVolume(Vector2 screen, Aabb bounds)
    {
        Vector2 pixel = screen * _renderDensity;
        Vector3 start = _camera.ProjectRayOrigin(pixel);
        Vector3 end = start + _camera.ProjectRayNormal(pixel) * _camera.Far;
        return bounds.IntersectsSegment(start, end);
    }
}
