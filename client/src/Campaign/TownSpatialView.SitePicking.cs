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

    // Let both the hint and the click see the frontmost solid. Rotating
    // the camera can place a cave behind a roof or bring it in front.
    internal readonly record struct FieldPickRay(Vector3 Origin, Vector3 Direction, float Far)
    {
        public bool Nearer(Aabb box, ref float nearest)
        {
            float start = 0f, end = nearest;
            for (int i = 0; i < 3; i++)
            {
                float d = Direction[i];
                if (Mathf.Abs(d) < .000001f)
                {
                    if (Origin[i] < box.Position[i] || Origin[i] > box.End[i]) return false;
                    continue;
                }
                float a = (box.Position[i] - Origin[i]) / d;
                float b = (box.End[i] - Origin[i]) / d;
                start = Math.Max(start, Math.Min(a, b));
                end = Math.Min(end, Math.Max(a, b));
                if (start > end) return false;
            }
            if (start >= nearest) return false;
            nearest = start;
            return true;
        }
    }

    internal FieldPickRay FieldRayAt(Vector2 screen)
    {
        var (_, camera, ray) = StreetRay(screen);
        return new FieldPickRay(camera.Origin, ray, _camera.Far);
    }
}
