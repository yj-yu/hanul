using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static readonly Vector3 TravellerScale = new(1.45f, 1.35f, 1.5f);

    private ArrayMesh? _mooredRig, _mooredWaterline;

    // All landings share the lowered sail and the harbour's night lighting.
    // The pier supplies the bearing. Keep the hull still, without a travelling wake.
    internal void RigMooredBoat(Node3D vessel)
    {
        Vector3 at = vessel.Position;
        vessel.Position = new(at.X, .23f, at.Z);
        vessel.Scale = TravellerScale;
        vessel.AddChild(new MeshInstance3D
        {
            Mesh = _mooredRig ??= TravellerRig.MakeRig(RackMaterial(.22f), _lanternPaper, moored: true),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        vessel.AddChild(new MeshInstance3D
        {
            Position = Vector3.Down * .06f,
            Mesh = _mooredWaterline ??= TravellerRig.MakeWaterline(moored: true),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    // Only the travelling boat moves its lamp and reflection with the hull.
    private sealed class TravellerRig
    {
        private static readonly Vector3 Lamp = new(13.7f, 7.5f, 0f);
        private readonly StandardMaterial3D _linen = RackMaterial(.1f);
        private readonly StandardMaterial3D _paper = RackMaterial(.1f);
        private readonly StandardMaterial3D _glow = WatchGlow(0f, BaseMaterial3D.BillboardModeEnum.Enabled);
        private readonly StandardMaterial3D _glints = RippleMaterial(Colors.White);
        private readonly ArrayMesh _rig, _waterline, _reflection;
        private readonly QuadMesh _bloom;
        private MeshInstance3D _contact = null!, _halo = null!, _light = null!;
        private float _dusk = -1f;

        internal TravellerRig()
        {
            _rig = MakeRig(_linen, _paper);
            _waterline = MakeWaterline();
            _bloom = new QuadMesh { Size = Vector2.One * 11f, Material = _glow };
            _glints.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
            _reflection = MakeReflection(_glints);
        }

        internal void Fit(Node3D boat, Node3D water)
        {
            // Only the low hull casts onto the water. At dawn a tall spar would
            // trail a black line much longer than the wake.
            Put(boat, _rig);
            _halo = Put(boat, _bloom);
            _halo.Position = Lamp;
            _contact = Put(water, _waterline);
            _light = Put(water, _reflection);
            _dusk = -1f;

            static MeshInstance3D Put(Node3D parent, Mesh mesh)
            {
                var part = new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                parent.AddChild(part);
                return part;
            }
        }

        internal void Place(Transform3D hull, float heading, Camera3D camera, float night, float daylight)
        {
            _contact.Transform = new Transform3D(new Basis(Vector3.Up, heading), new(hull.Origin.X, .15f, hull.Origin.Z));
            float dusk = Mathf.Max(night, 1f - Mathf.SmoothStep(.02f, .47f, daylight));
            if (_dusk != dusk)
            {
                _dusk = dusk;
                _linen.EmissionEnergyMultiplier = .07f + .19f * dusk;
                _paper.EmissionEnergyMultiplier = .12f + 2.2f * dusk;
                _glow.AlbedoColor = new Color(1f, .48f, .09f, .58f * dusk);
                _glints.AlbedoColor = new Color(1f, .67f, .28f, dusk);
                _halo.Visible = _light.Visible = dusk > .01f;
            }
            if (dusk <= .01f) return;

            // Follow the lamp's pitch. The little broken highlights extend towards
            // the eye on the water plane even when the player orbits the boat.
            Vector3 lamp = hull * Lamp;
            Vector3 right = camera.Basis.X;
            _light.Transform = new Transform3D(new Basis(right, Vector3.Up, right.Cross(Vector3.Up)),
                new(lamp.X, .22f, lamp.Z));
        }

        internal static ArrayMesh MakeRig(Material linen, Material paper, bool moored = false)
        {
            using var mesh = FieldSurface();
            Color cedar = new("#79442a"), ink = new("#422e31"), gold = new("#f5b657");
            Color cinnabar = new("#d3482d"), indigo = new("#183e58"), jade = new("#29847d");
            RackBox(mesh, new(7.8f, 14f, 0f), new(.84f, 26f, .84f), cedar);
            RackBox(mesh, new(7.8f, 27.1f, 0f), new(1.1f, 1.1f, 1.1f), gold);
            RackBox(mesh, new(13.7f, 4.1f, 0f), new(.84f, 5.2f, .84f), cedar);
            RackBox(mesh, Lamp - Vector3.Up * 1.4f, new(2.7f, .55f, 2.7f), ink);
            RackBox(mesh, Lamp + Vector3.Up * 1.4f, new(3f, .6f, 3f), indigo);
            RackBox(mesh, Lamp + Vector3.Up * 1.9f, new(1.6f, .5f, 1.6f), gold);

            // A forked pennant streaming aft, cut on a different plane from the sail.
            Vector3 root = new(7.8f, 25.6f, 0f), bend = new(3.6f, 25f, -1.4f);
            Vector3 edge = Vector3.Up * 1.4f;
            ColoredQuad(mesh, root - edge, bend - edge, root + edge, bend + edge, cinnabar);
            Vector3 notch = bend + new Vector3(-2.7f, .4f, .7f);
            ColoredQuad(mesh, bend, notch, bend + edge, notch + new Vector3(-2f, 1.55f, .5f), gold);
            ColoredQuad(mesh, bend - edge, notch + new Vector3(-2f, -1.15f, .5f), bend, notch, cinnabar);

            // Dyed into both faces of the woven panels: a rising sun over two waves.
            // The hem and folds follow the same curved surface as the emblem.
            Color flax = new("#f1d6a2"), seam = new("#ad743d");
            if (moored)
            {
                // Lower the yard and lash the stacked battens above the cabin.
                RackBox(mesh, new(4.25f, 17.4f, 0f), new(10.9f, .44f, .46f), cedar, .063f);
                RackBox(mesh, new(2.85f, 7.6f, 0f), new(16.7f, .48f, .46f), cedar, .03f);
                RackBox(mesh, new(-2.6f, 7.97f, .56f), new(.62f, 1.94f, 1.7f), seam);
                RackBox(mesh, new(6.25f, 8.19f, .56f), new(.62f, 1.94f, 1.7f), seam);
            }
            string[] crest =
            {
                "....rrr....",
                "...rrrrr...",
                "..rrrrrrr..",
                "..rrrrrrr..",
                "...........",
                ".bbb....bbb",
                "bb.bbbbbbb.",
                "...gggg....",
                ".ggg..gggg.",
            };
            const int columns = 17, rows = 16;
            for (int row = 0; row < rows; row++)
            for (int col = 0; col < columns; col++)
            {
                char dye = row >= 3 && row < 3 + crest.Length && col >= 3 && col < 14
                    ? crest[row - 3][col - 3] : '.';
                Color cloth = dye switch
                {
                    'r' => cinnabar, 'b' => indigo, 'g' => jade,
                    _ when row == rows - 1 => indigo,
                    _ when row == 0 || col == 0 || col == columns - 1 => seam,
                    _ => flax,
                };
                float shade = (row % 4) switch { 0 => .14f, 1 => .02f, 2 => 0f, _ => .075f };
                ColoredQuad(mesh, Cloth(col, row), Cloth(col + 1, row), Cloth(col, row + 1),
                    Cloth(col + 1, row + 1), cloth.Darkened(shade));
            }
            mesh.GenerateNormals();
            ArrayMesh rig = FinishFieldSurface(mesh, linen);
            using var lantern = FieldSurface();
            RackBox(lantern, Lamp, new(2.28f, 2.55f, 2.28f), new("#ff9d32"));
            RackBox(lantern, Lamp, new(2.36f, 1.36f, 2.36f), new("#ffe597"));
            lantern.GenerateNormals();
            lantern.SetMaterial(paper);
            lantern.Commit(rig);
            return rig;

            Vector3 Cloth(int col, int row)
            {
                float u = col / (float)columns, v = row / (float)rows;
                float belly = Mathf.Sin(Mathf.Pi * u);
                float fold = Mathf.Sin(Mathf.Pi * (row % 4) / 4f);
                float reach = Mathf.Lerp(-1.1f - 4.4f * v, 9.6f + 1.65f * v, u);
                if (moored)
                {
                    // Keep the sun and upper wave open. The remaining six rows
                    // double back in three folds along the foot of the sail.
                    int tucked = Math.Max(0, row - 10);
                    float y = 17.4f - .86f * (row - tucked) - .23f * tucked;
                    float slack = tucked > 0 ? .46f + .96f * (tucked % 2) : .46f + .32f * fold;
                    return new(reach, y - .23f * belly + .5f * (u - .5f), slack * belly);
                }
                float height = 23.4f - 16f * v - .52f * belly + .68f * (u - .5f);
                float draft = belly * (.5f + 1.7f * Mathf.Sin(Mathf.Pi * v) + .42f * fold);
                return new(reach, height, draft);
            }
        }

        internal static ArrayMesh MakeWaterline(bool moored = false)
        {
            using var mesh = FieldSurface();
            // A moored wash is a child of the already scaled hull. At sea it
            // sits directly on the field so that it doesn't roll with the boat.
            Vector3 scale = moored ? Vector3.One : TravellerScale;
            float lip = moored ? .8f : 1.3f;
            for (int side = -1; side <= 1; side += 2)
            for (int i = 1; i < SampanOutline.Length; i++)
            {
                Vector2 a = SampanOutline[i - 1], b = SampanOutline[i];
                Vector3 start = new(a.X * scale.X, 0, 0), end = new(b.X * scale.X, 0, 0);
                Vector3 across = Vector3.Back * side;
                Vector3 left = start + across * (a.Y * SampanWaterlineScale * scale.Z + lip);
                Vector3 right = end + across * (b.Y * SampanWaterlineScale * scale.Z + lip);
                ColoredQuad(mesh, start, end, left, right, new Color(.04f, .13f, .2f, .52f));
                float width = moored ? .58f : i == SampanOutline.Length - 1 ? 1.72f : .92f;
                ColoredQuad(mesh, left, right, left + across * width, right + across * width,
                    new Color(BoatWakeFoam, moored ? .28f : i == 3 ? .24f : .52f));
            }
            return FinishFieldSurface(mesh, RippleMaterial(Colors.White));
        }

        private static ArrayMesh MakeReflection(Material light)
        {
            using var mesh = FieldSurface();
            for (int i = 0; i < 6; i++)
            {
                Vector3 at = new(i % 2 == 0 ? -.56f : .42f, 0f, i * 2.6f);
                Vector3 width = Vector3.Right * (2.45f - i * .29f);
                Vector3 end = at + Vector3.Back * (1.59f - i * .11f);
                ColoredQuad(mesh, at - width, at + width, end - width, end + width, new Color(Colors.White, .86f - i * .14f));
            }
            return FinishFieldSurface(mesh, light);
        }
    }
}
