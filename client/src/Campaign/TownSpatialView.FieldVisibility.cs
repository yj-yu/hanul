using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal bool IsFieldPointInView(Vector2 point, float margin)
    {
        Vector3 world = GroundSpatial(point);
        Transform3D pose = _visibleGroundPose ?? _camera.GlobalTransform;
        Vector3 relative = world - pose.Origin;
        float depth = -pose.Basis.Z.Dot(relative);
        if (depth <= CameraNear || depth >= CameraFar)
        {
            return false;
        }

        if (depth > 8f)
        {
            // Work in camera space so we can test the padded rectangle without projecting each prop or actor.
            float unitsPerPixel = depth * _cameraHalfSlope * (2f / FieldView.Height);
            float x = pose.Basis.X.Dot(relative);
            float y = pose.Basis.Y.Dot(relative);
            float horizontal = Mathf.Abs(x) - (FieldView.Width * 0.5f + margin) * unitsPerPixel;
            float top = y - (FieldView.Height * 0.5f + margin) * unitsPerPixel;
            float bottom = -y - (FieldView.Height * 0.5f + 2f * margin) * unitsPerPixel;
            float outside = Mathf.Max(horizontal, Mathf.Max(top, bottom));

            // Match Godot at the strict screen edges, including float error in the camera transform.
            float tolerance = 0.015f + (Mathf.Abs(relative.X) + Mathf.Abs(relative.Y) + Mathf.Abs(relative.Z)) * 0.000006f;
            if (Mathf.Abs(outside) > tolerance)
            {
                return outside < 0f;
            }
        }

        Vector2 screen = ProjectToView(world);
        return screen.X > -margin && screen.X < FieldView.Width + margin
            && screen.Y > -margin && screen.Y < FieldView.Height + margin * 2f;
    }
}
