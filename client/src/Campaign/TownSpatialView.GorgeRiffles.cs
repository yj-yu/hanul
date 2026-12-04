using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddGorgeRiffles(FieldRelief relief, int width, Func<float, Vector2> streamCentre,
        Func<float, float> streamHalfWidth, float waterLift)
    {
        var stones = new List<Transform3D>();
        var foam = FieldSurface();
        int foamVertex = 0;

        foreach (float fraction in new[] { 0.09f, 0.24f, 0.53f, 0.77f })
        {
            float anchor = width * fraction;
            uint seed = TownGround.Hash((int)anchor, Mathf.RoundToInt(relief.TrailY(anchor)), 27613);
            for (int i = -1; i <= 2; i++)
            {
                float x = anchor + i * 7.4f + 2.9f * Mathf.Sin(i * 2.8f + (seed & 31));
                float side = ((int)((seed >> (5 + (i + 1) * 5)) & 31) - 14) / 21f;
                Vector2 at = streamCentre(x) + Vector2.Down * (streamHalfWidth(x) * side);
                float span = 5.1f + 3.6f * Mathf.Abs(side);
                float height = 4.3f + (i & 1) * 1.2f;
                stones.Add(FieldTransform(at, waterLift - height * 0.3f,
                    new Vector3(span, height, span * 0.86f), i * 0.71f));
                AddWake(x, side, span, ((seed >> ((i + 1) * 5)) & 31) / 31f);
            }
        }

        AddFieldInstances(CliffRock("#646b65", damp: true), stones, castShadows: false);
        _riffleShader ??= new Shader { Code = RiffleShader };
        var material = new ShaderMaterial { Shader = _riffleShader };
        material.SetShaderParameter("gorge_breakup", true);
        TrackWaterMotion(material);
        AddFieldSurface(foam, material);

        void AddWake(float rockX, float side, float span, float phase)
        {
            const int segments = 5;
            int first = foamVertex;
            foamVertex += (segments + 1) * 2;
            for (int i = 0; i <= segments; i++)
            {
                float along = i / (float)segments;
                Vertex(along, 0f);
                Vertex(along, 1f);
                if (i == 0)
                {
                    continue;
                }
                int a = first + (i - 1) * 2;
                foam.AddIndex(a);
                foam.AddIndex(a + 1);
                foam.AddIndex(a + 2);
                foam.AddIndex(a + 2);
                foam.AddIndex(a + 1);
                foam.AddIndex(a + 3);
            }

            void Vertex(float along, float across)
            {
                float x = rockX - 2f + along * (19f + span);
                float riverHalfWidth = streamHalfWidth(x);
                float spread = span * Mathf.Lerp(0.44f, 0.75f, along);
                float offset = Mathf.Clamp(side * riverHalfWidth + (across * 2f - 1f) * spread,
                    -riverHalfWidth * 0.92f, riverHalfWidth * 0.92f);
                Vector2 at = streamCentre(x) + Vector2.Down * offset;
                foam.SetUV(new Vector2(across, along));
                foam.SetColor(new Color(phase, 0f, 0f));
                foam.SetNormal(Vector3.Up);
                foam.AddVertex(GroundSpatial(at, waterLift + 0.18f));
            }
        }
    }
}
