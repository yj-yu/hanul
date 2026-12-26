using Godot;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

internal sealed partial class DelvePassage : TextureRect
{
    // The retreat lamp stays gold. A forked finial above the far lamp also
    // warns of a dangerous crossing when the colour change is hard to see.
    private void BuildLanterns(Node3D shell, int style, int room, int rooms, int wounds, int silver, int items, int risk)
    {
        shell.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color("#0c1223"),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(style switch { 1 => "#c1c0ed", 2 => "#d9b9be", _ => "#b5cce6" }),
                AmbientLightEnergy = .52f,
            },
        });
        shell.AddChild(new DirectionalLight3D
        {
            LightColor = new Color("#bdddfa"),
            LightEnergy = .76f,
            RotationDegrees = new Vector3(-53, -33, 0),
            ShadowEnabled = false,
        });

        var fittings = new List<(Transform3D Pose, Color Tint)>(96);
        var lights = new List<(Transform3D Pose, Color Tint)>(24);
        Color bronze = new("#b27a45"), rim = new("#efb96c"), basalt = new("#414565"), dark = new("#1e1b31");
        Color gold = new("#ffb34b"), pearl = new("#fff2bb");
        bool danger = risk >= 30 || (risk > 0 && wounds + 1 >= Explorer.MaxWounds);
        Lamp(-59, gold, false);
        Lamp(59, danger ? new Color("#ff5731") : new Color("#4effce"), danger);

        // Only a defended heart has a nonzero injury chance at the last
        // threshold. Its stone mask comes down the steps on each repulse.
        if (room + 1 == rooms && risk > 0)
        {
            float z = -20f + 3f * wounds;
            Color shellColour = new("#70404d"), fang = new("#ffcf91");
            Box(Door, 17, z, 17, 13, 6, dark);
            Box(Door, 22, z, 12, 7, 7, shellColour);
            Box(Door, 14, z + 3, 9, 5, 5, bronze);
            Box(Door, 14, z + 6, 5, 2, 1, dark);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = Door + side * 5;
                Box(x + 2 * side, 24, z, 3, 8, 3, rim, angle: -side * .36f);
                Box(x, 20, z + 4, 8, 2.7f, 3, bronze, angle: side * .34f);
                Box(x, 18, z + 4, 5, 2.5f, 1, new("#ff5017"), true, side * .32f);
                Box(x, 18, z + 5, 1.5f, 2, 1, pearl, true);
                Box(x, 11, z + 3, 2, 6, 2, fang, angle: -side * .2f);
            }
        }
        // Blood-red ties on the return lamp count wounds independently of
        // the next room's odds and remain legible when motion is reduced.
        for (int i = 0; i < wounds; i++)
        {
            float x = -53 + i * 4;
            Box(x, 6, 1, 3, 10, 1.5f, new("#cc3039"), true);
            Box(x, 10, 1, 4, 1.2f, 2, rim, true);
            Box(x, 5, 2, 1.5f, 1.5f, .5f, pearl, true, .785f);
        }
        if (wounds > 0) Box(-57 + 2 * wounds, 10, .5f, 8 + 4 * wounds, 1.8f, 2, bronze);

        // A gap on the middle plinth keeps the hero's silhouette clear.
        float pitch = Mathf.Min(5.5f, 33f / Mathf.Max(1, rooms));
        for (int i = 0; i < rooms; i++)
        {
            float x = (i + .5f - rooms * .5f) * pitch;
            x += x < 0 ? -6 : 6;
            bool lit = i < room;
            float w = pitch * .73f;
            Box(x, 1, -14, w + .7f, 2, 4, dark);
            Box(x, 3, -14, w, 4, 2.7f, lit ? bronze : basalt);
            Box(x, 5, -14, w * .73f, 1, 2, lit ? rim : dark);
            Box(x, 3.3f, -12.5f, w * .49f, w * .49f, .6f, lit ? pearl : dark, lit, .785f);
            if (lit) Box(x, 6, -14, 1.2f, 1.8f, 1.2f, gold, true);
        }

        // Only carried treasure appears at the return end of the path.
        if (silver > 0)
        {
            Color cloth = new("#d59d6a");
            Box(-47, .2f, 12, 10, .4f, 7, dark);
            Box(-47, 2.6f, 12, 7.5f, 5, 6, cloth);
            Box(-47, 5.4f, 12, 5, 1.6f, 4, rim);
            Box(-47, 6.5f, 12, 4, 1.2f, 3, dark);
            Box(-47, 7.6f, 12, 5.5f, 1.2f, 4, cloth);
            Box(-46, 5.6f, 14.6f, 1, 3, 1, bronze, angle: .4f);
            for (int i = 0; i < Mathf.Min(4, 1 + silver / 40); i++)
            {
                Box(-42 + i % 2 * 2, .8f + i / 2, 14 - i % 2, 2, 1, 2, new Color("#d5ecfa"), true);
            }
        }
        if (items > 0)
        {
            Box(-37, 2.5f, 11, 8, 5, 5, new Color("#7b4739"));
            Box(-37, 5, 11, 8.5f, 1, 5.5f, rim);
            for (int side = -1; side <= 1; side += 2)
                Box(-37 + side * 2.5f, 3, 11, 1, 6, 5.8f, bronze);
            Box(-37, 4, 14, 1.4f, 1.4f, .7f, pearl, true, .785f);
        }
        Place("LampHousings", fittings, false);
        Place("LampGlass", lights, true);

        void Lamp(float x, Color tint, bool warning)
        {
            float z = -x * .1f - 6;
            Box(x, .35f, z, 9, .7f, 8, dark);
            Box(x, 1.4f, z, 6, 1.6f, 6, basalt);
            Box(x, 2.6f, z, 5, 1, 5, bronze);
            Box(x, 5.6f, z, 3, 5, 3, dark);
            Box(x, 5.6f, z + 1.6f, 1, 4, .7f, bronze);
            Box(x, 8.6f, z, 7, 1.6f, 7, rim);
            Box(x, 12, z, 5, 5.5f, 5, tint, true);
            Box(x, 12, z + 2.6f, 2, 4, .5f, tint.Lightened(.65f), true);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(x + side * 2.6f, 12, z + 2.5f, 1, 6, 1, dark);
                if (warning) Box(x + side * 2, 18, z, 1.3f, 5, 1.5f, tint, true, -side * .5f);
            }
            Box(x, 15, z, 8.5f, 1.5f, 8.5f, dark);
            Box(x, 16.3f, z, 6, 1.2f, 6, bronze);
            Box(x, 17.5f, z, 2, 1.5f, 2, rim);
            shell.AddChild(new OmniLight3D
            {
                Position = new Vector3(x, 12, z + 2),
                LightEnergy = 2.6f,
                LightColor = tint,
                OmniRange = 48,
                OmniAttenuation = 1.15f,
                ShadowEnabled = false,
            });
            shell.AddChild(new MeshInstance3D
            {
                Position = new Vector3(x, 13, z + 3),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = new QuadMesh
                {
                    Size = new Vector2(34, 34),
                    Material = new StandardMaterial3D
                    {
                        AlbedoTexture = WorldLight.Glow,
                        AlbedoColor = new Color(tint, .38f),
                        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                        BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                    },
                },
            });
        }

        void Box(float x, float y, float z, float width, float height, float depth, Color tint,
            bool luminous = false, float angle = 0)
        {
            var basis = new Basis(Vector3.Back, angle).ScaledLocal(new Vector3(width, height, depth));
            (luminous ? lights : fittings).Add((new Transform3D(basis, new Vector3(x, y, z)), tint));
        }

        void Place(string name, List<(Transform3D Pose, Color Tint)> pieces, bool unlit)
        {
            var material = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                VertexColorIsSrgb = true,
                DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            };
            if (unlit) material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            var batch = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = new BoxMesh { Size = Vector3.One, Material = material },
                InstanceCount = pieces.Count,
            };
            for (int i = 0; i < pieces.Count; i++)
            {
                batch.SetInstanceTransform(i, pieces[i].Pose);
                batch.SetInstanceColor(i, pieces[i].Tint);
            }
            shell.AddChild(new MultiMeshInstance3D
            {
                Name = name,
                Multimesh = batch,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }
}
