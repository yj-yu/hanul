using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MeshInstance3D? _coastalMistBank;
    private ShaderMaterial? _coastalMistMaterial;
    private bool _coastalMistVisible;
    private float _coastalMistDensity = -1f;
    private float _coastalMistDay = -1f;

    private void AddCoastalMistBank(Vector2 centre, Vector2 radii, Vector2 inland)
    {
        _coastalMistMaterial ??= new ShaderMaterial
        {
            Shader = new Shader { Code = ValleyMistShader },
            RenderPriority = -4,
        };
        _coastalMistMaterial.SetShaderParameter("drift", UiFx.Still || GameOptions.LowGraphics ? 0f : 1f);
        var surface = FieldSurface();
        float heading = inland.Angle();
        const int divisions = 50;
        for (int layer = 0; layer < 2; layer++)
        {
            for (int i = 0; i < divisions; i++)
            {
                float a = i / (float)divisions;
                float b = (i + 1f) / divisions;
                Vertex(a, 0f, layer);
                Vertex(a, 1f, layer);
                Vertex(b, 0f, layer);
                Vertex(b, 0f, layer);
                Vertex(a, 1f, layer);
                Vertex(b, 1f, layer);
            }
        }

        _coastalMistBank = new MeshInstance3D
        {
            Name = "CoastalMistBank",
            Mesh = FinishFieldSurface(surface, _coastalMistMaterial),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        _fortifications.AddChild(_coastalMistBank);
        _coastalMistVisible = false;
        _lastLightHour = -1f;

        void Vertex(float along, float across, int layer)
        {
            Vector2 direction = Vector2.FromAngle(heading + Mathf.Lerp(-1.18f, 1.18f, along));
            Vector2 offshore = -(direction / radii).Normalized();
            float swell = Mathf.Sin(along * 17f + layer * 2.2f);
            float setback = 32f + layer * 24f + swell * 6f + across * (88f + layer * 10f);
            Vector2 feet = centre + direction * radii + offshore * setback;
            float height = 11f + layer * 17f + swell * 4f + across * 3f;
            surface.SetUV(new Vector2(along, across));
            surface.SetColor(new Color(1f, 1f, 1f, layer == 0 ? 1f : 0.68f));
            surface.AddVertex(Spatial(feet, height));
        }
    }

    private void SetCoastalMistLight(float day, float dawnMist)
    {
        if (_coastalMistBank is not { } bank || _coastalMistMaterial is not { } material)
        {
            return;
        }

        float density = _seaMist * 0.40f + dawnMist * 0.09f;
        bool visible = density > 0.008f;
        if (_coastalMistVisible != visible)
        {
            _coastalMistVisible = visible;
            bank.Visible = visible;
        }
        if (!visible)
        {
            return;
        }
        if (_coastalMistDay != day)
        {
            _coastalMistDay = day;
            Color tint = new Color("#5d7785").Lerp(new Color("#bacbca"), day);
            material.SetShaderParameter("mist_color", tint);
        }
        if (_coastalMistDensity != density)
        {
            _coastalMistDensity = density;
            material.SetShaderParameter("density", density);
        }
    }
}
