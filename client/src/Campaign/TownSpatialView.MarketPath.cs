using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly List<(Vector2 At, Vector2 Ahead)> _marketPavers = new();
    private MeshInstance3D? _marketPath;

    // Work back from the customer's place. Even a short last turn gets a
    // stone and a footprint. Measure stride in the same XZ plane as the kerb.
    internal void SetMarketPath(Vector2[] points)
    {
        if (_marketPath is { } old && AttachedToField(old))
        {
            old.Hide();
            old.QueueFree();
        }
        _marketPath = null;
        PlacePavers(points, _marketPavers);
    }

    internal static void PlacePavers(Vector2[] points, List<(Vector2 At, Vector2 Ahead)> paving)
    {
        paving.Clear();
        if (points.Length < 2) return;

        // Leave room for the approach from the stairs and the final footfall.
        float run = 0f;
        for (int i = 1; i < points.Length; i++)
            run += Spatial(points[i] - points[i - 1]).Length();
        float spacing = Mathf.Max(10.5f, run / (TownView.RoomPrintLimit - CourtPrints - 1));
        float offset = 0f;
        for (int i = points.Length - 1; i > 0; i--)
        {
            Vector2 delta = points[i] - points[i - 1];
            float length = Spatial(delta).Length();
            if (length < .01f) continue;
            Vector2 ahead = delta.Normalized();
            for (; offset < length; offset += spacing)
            {
                Vector2 at = points[i] - delta * (offset / length);
                if (Spatial(at - points[0]).LengthSquared() < 6f * 6f) continue;
                // The inside edges of a tight bend can share one stone.
                if (paving.Count > 0 && Spatial(at - paving[^1].At).LengthSquared() < 8f * 8f)
                    continue;
                paving.Add((at, ahead));
            }
            offset -= length;
        }
        paving.Reverse();
    }

    // PresentRoom clears the old set after the route is chosen. Add a
    // single lit surface to the new set, below the contact shadows (+0.12).
    internal void ShowMarketPath()
    {
        if (_marketPavers.Count == 0 || AttachedToField(_marketPath)) return;
        using var surface = FieldSurface();
        for (int i = 0; i < _marketPavers.Count; i++)
        {
            var (at, ahead) = _marketPavers[i];
            Vector3 tangent = Spatial(ahead).Normalized();
            Vector2 along = new(tangent.X, tangent.Z / DepthScale);
            Vector2 across = new(-tangent.Z, tangent.X / DepthScale);
            Vector2 edge = across * (5.1f + i % 3 * .33f);
            Vector2 inset = across * (3.6f + i % 2 * .42f);
            Vector2 back = at - along * 2.7f, front = at + along * 2.7f;
            Vector2 heel = at - along * 4.1f, toe = at + along * 4.1f;
            Color stone = new Color("#a49e8b").Darkened(i % 4 * .041f);
            surface.SetColor(stone.Darkened(.26f));
            FieldQuad(surface, heel - inset, heel + inset, back - edge, back + edge, CourtLevel + .06f);
            surface.SetColor(stone);
            FieldQuad(surface, back - edge, back + edge, front - edge, front + edge, CourtLevel + .06f);
            surface.SetColor(stone.Lightened(.18f));
            FieldQuad(surface, front - edge, front + edge, toe - inset, toe + inset, CourtLevel + .06f);
        }
        _marketPath = new MeshInstance3D
        {
            Mesh = FinishFieldSurface(surface, _streetMaterial),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _fortifications.AddChild(_marketPath);
    }
}
