using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private GpuParticles3D? _outdoorRain;

    private void UpdateOutdoorRain(float wetness)
    {
        if (wetness <= 0.5f || UiFx.Still || GameOptions.LowGraphics)
        {
            HideOutdoorRain();
            return;
        }

        _outdoorRain ??= CreateOutdoorRain();
        // Keep new drops near the following camera. Existing drops stay in world space.
        float altitude = Mathf.Round(_followFocus.Y / 16f) * 16f + 129f;
        Vector3 origin = new(Mathf.Round(_followFocus.X / 32f) * 32f, altitude,
            Mathf.Round(_followFocus.Z / 32f) * 32f);
        if (_outdoorRain.Position != origin)
        {
            _outdoorRain.Position = origin;
        }

        if (!_outdoorRain.Visible)
        {
            _outdoorRain.Show();
            _outdoorRain.Emitting = true;
        }
    }

    private void HideOutdoorRain()
    {
        if (_outdoorRain is { Visible: true } rain)
        {
            rain.Emitting = false;
            rain.Hide();
        }
    }

    private GpuParticles3D CreateOutdoorRain()
    {
        var streak = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            AlbedoColor = new Color(0.78f, 0.86f, 0.96f, 0.48f),
        };
        var fade = new GradientTexture1D
        {
            Gradient = new Gradient
            {
                Offsets = new[] { 0f, 0.20f, 0.78f, 1f },
                Colors = new[] { Colors.Transparent, Colors.White, Colors.White, Colors.Transparent },
            },
        };
        var drops = new GpuParticles3D
        {
            Name = "OutdoorSummerRain",
            Amount = 460,
            Lifetime = 0.88,
            Preprocess = 0.88,
            FixedFps = 30,
            LocalCoords = false,
            UseFixedSeed = true,
            Seed = 43129,
            VisibilityAabb = new Aabb(new Vector3(-242f, -167f, -304f), new Vector3(484f, 196f, 608f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            DrawPass1 = new BoxMesh { Size = new Vector3(0.28f, 8.1f, 0.28f), Material = streak },
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(205f, 12f, 248f),
                Direction = new Vector3(-0.13f, -1f, 0.08f).Normalized(),
                Spread = 3f,
                InitialVelocityMin = 151f,
                InitialVelocityMax = 178f,
                Gravity = Vector3.Zero,
                ScaleMin = 0.69f,
                ScaleMax = 1.19f,
                UseRotation3D = true,
                Rotation3DMin = new Vector3(-2f, 0f, -9f),
                Rotation3DMax = new Vector3(1f, 0f, -6f),
                ColorRamp = fade,
            },
            Emitting = false,
            Visible = false,
        };
        _viewport.AddChild(drops);
        return drops;
    }
}
