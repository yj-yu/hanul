using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static float MarshPoolPhase(Vector2 centre) => centre.X * 0.042f + centre.Y * 0.030f;

    private static void BuildMarshPoolBank(SurfaceTool bank, Vector2 centre, Vector2 radii, float phase)
    {
        const int sides = 36;
        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.Tau / sides;
            float next = (i + 1) * Mathf.Tau / sides;
            Strip(angle, next, 0, 1);
            Strip(angle, next, 1, 2);
        }

        void Strip(float first, float last, int inside, int outside)
        {
            Vertex(first, inside);
            Vertex(last, inside);
            Vertex(first, outside);
            Vertex(first, outside);
            Vertex(last, inside);
            Vertex(last, outside);
        }

        void Vertex(float angle, int ring)
        {
            Vector2 outward = Vector2.FromAngle(angle);
            float alluvium = Mathf.SmoothStep(-0.65f, 0.74f,
                Mathf.Sin(2f * angle + phase) + Mathf.Sin(5f * angle - phase) * 0.34f);
            float seam = Mathf.Sin(angle * 11f + phase) * 0.6f;
            var (offset, height, cover) = ring switch
            {
                0 => (-3.3f - 1.1f * alluvium, 0.12f, 0.38f + alluvium * 0.32f),
                1 => (1.5f + seam, 0.34f + 1.5f * alluvium, 0.40f + alluvium * 0.49f),
                _ => (2.8f + 5.3f * alluvium + seam, 0.10f, 0f),
            };
            bank.SetColor(new Color(cover, 0f, 0f));
            FieldVertex(bank, centre + outward * (radii + Vector2.One * offset), height);
        }
    }
}
