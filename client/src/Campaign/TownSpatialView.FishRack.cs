using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MeshInstance3D? _fishRack;
    private MeshInstance3D? _hangingFish;
    private (int Raw, int Dry, int Total) _rackLoad;
    private OmniLight3D? _rackLamp;
    private ArrayMesh? _fishRackFrame;

    internal Vector2 RackPoint(Vector2 feet, float height) => ProjectToView(GroundSpatial(feet, height));

    internal void ResetFishRack()
    {
        _rackGate = null;
        _gateCatch = null;
        if (_fishRack is { } rack && GodotObject.IsInstanceValid(rack) && !rack.IsQueuedForDeletion())
        {
            rack.GetParent()?.RemoveChild(rack);
            rack.QueueFree();
        }
        if (_rackLamp != null) _fieldBridgeLights.Remove(_rackLamp);
        _rackLamp = null;
        _fishRack = null;
        _hangingFish = null;
        _rackLoad = default;
    }

    // Keep a peg for each state when the whole catch won't fit. The fixed frame survives sales.
    internal void ShowFishRack(Vector2 feet, int raw, int dry, int total, Transform3D? street = null)
    {
        const int pegs = CampaignWorld.FishRackCapacity;
        raw = Mathf.Clamp(raw, 0, dry > 0 ? pegs - 1 : pegs);
        dry = Mathf.Clamp(dry, 0, pegs - raw);
        total = Mathf.Clamp(total, raw + dry, pegs);
        if (_fishRack != null && !AttachedToField(_fishRack)) ResetFishRack();
        if (_fishRack == null)
        {
            _fishRack = new MeshInstance3D
            {
                Name = "FerryFishRack",
                Mesh = _fishRackFrame ??= BuildFishRackFrame(),
                Transform = street ?? new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(9f)), GroundSpatial(feet)),
            };
            _fortifications.AddChild(_fishRack);
            AddFieldInstances(_contactMesh, [
                new(Basis.Identity.Scaled(new Vector3(1.3f, 1f, 1.5f)), new Vector3(-10f, 0.42f, 1.3f)),
                new(Basis.Identity.Scaled(new Vector3(0.9f, 1f, 1.2f)), new Vector3(13.4f, 0.42f, 0f)),
            ], _fishRack, castShadows: false);
            _hangingFish = new MeshInstance3D { Name = "HangingCatch" };
            _fishRack.AddChild(_hangingFish);
        }
        // Share the field's night switch and light budget. No local light on the low graphics path.
        if (street == null && _rackLamp == null && _fieldBridgeLightsOn && _fieldBridgeLights.Count < FieldBridgeLightLimit)
        {
            _rackLamp = new OmniLight3D
            {
                Position = new Vector3(13.4f, 20f, 4f),
                LightColor = new Color("#ffb76d"),
                LightEnergy = 1.1f * _nightStrength,
                OmniRange = 36f,
                OmniAttenuation = 1.45f,
                ShadowEnabled = false,
            };
            _fishRack.AddChild(_rackLamp);
            _fieldBridgeLights.Add(_rackLamp);
        }
        if (_rackLoad == (raw, dry, total)) return;
        _rackLoad = (raw, dry, total);
        _gateCatch = null;
        _hangingFish!.Mesh = raw + dry == 0 ? null : BuildHangingFish(raw, dry, total);
    }

    private ArrayMesh BuildFishRackFrame()
    {
        using var frame = FieldSurface();
        var cane = new Color("#c7964a");
        var twine = new Color("#ffe1a0");
        var joint = new Color("#68452f");
        var gold = new Color("#ffc150");
        var silk = new Color("#ed4929");
        var ink = new Color("#272430");
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 13.4f;
            float height = side < 0 ? 28f : 21f;
            RackBox(frame, new(x, 0f, 0f), new(5.5f, 3.5f, 7f), new Color("#7e796a"));
            RackBox(frame, new(x, 2f, 0f), new(3.9f, 1.2f, 5f), new Color("#b4ab91"));
            RackBox(frame, new(x, height / 2f, 0f), new(2.2f, height, 2.2f), cane);
            for (int i = 0; i < 3; i++)
                RackBox(frame, new(x, 4f + 5.5f * i, 0f), new(2.5f, 0.9f, 2.5f), joint);
            RackBox(frame, new(x, 18.5f, 0.5f), new(3.2f, 3.2f, 4.4f), joint);
            RackBox(frame, new(x, 18.5f, 0.5f), new(1.6f, 3.8f, 4.7f), twine, 0.38f * side);
        }
        RackBox(frame, new(0f, 18.5f, 1.1f), new(33f, 2.1f, 2.2f), cane);
        RackBox(frame, new(0f, 19.5f, 1.6f), new(32.8f, 0.45f, 1.1f), twine);

        // Short carp streamer in the colours of the ford. Both faces read from a reverse orbit.
        RackBox(frame, new(-7.4f, 24.8f, 0f), new(9f, 5.4f, 2.1f), silk);
        RackBox(frame, new(-11.8f, 24.8f, 0f), new(1.4f, 6.1f, 2.7f), gold);
        RackBox(frame, new(-7.5f, 22.7f, 0f), new(7f, 1.5f, 2.4f), gold);
        RackBox(frame, new(-9.1f, 25.4f, 0f), new(2.9f, 2.9f, 2.5f), new Color("#fff1cd"));
        RackBox(frame, new(-9.3f, 25.4f, 0f), new(1.4f, 1.4f, 2.8f), ink);
        for (int side = -1; side <= 1; side += 2)
            RackBox(frame, new(-1.3f, 24.8f + side * 1.5f, 0f), new(5f, 2.2f, 1.6f), silk, side * 0.43f);

        // Open woven tray. The rim projects beyond the alternating bands of wicker.
        Vector3 centre = new(-8f, -0.8f, 3f);
        Vector3 Edge(int i, float y, float r) => centre +
            new Vector3(5f * r * Mathf.Cos(i * Mathf.Pi / 4f), y, 3.8f * r * Mathf.Sin(i * Mathf.Pi / 4f));
        for (int i = 0; i < 8; i++)
        {
            void Band(float y, float r, float top, float radius, Color tint) =>
                ColoredQuad(frame, Edge(i, y, r), Edge(i + 1, y, r), Edge(i, top, radius), Edge(i + 1, top, radius), tint);
            Band(1.1f, 0f, 1.1f, 0.8f, joint);
            Band(0f, 0.65f, 2f, 0.8f, cane);
            Band(2f, 0.8f, 2.8f, 0.88f, joint);
            Band(2.8f, 0.88f, 4f, 1f, (i & 1) == 0 ? gold : cane);
            Band(4f, 1f, 4f, 0.8f, twine);
            Band(4f, 0.8f, 1.1f, 0.6f, joint);
        }

        RackBox(frame, new(13.4f, 21.5f, 0f), new(4.9f, 1.2f, 4.9f), joint);
        RackBox(frame, new(13.4f, 27.2f, 0f), new(5.6f, 1.4f, 5.6f), ink);
        RackBox(frame, new(13.4f, 28.3f, 0f), new(2.2f, 1.2f, 2.2f), gold);
        frame.GenerateNormals();
        ArrayMesh mesh = FinishFieldSurface(frame, RackMaterial(0.2f));
        using var lamp = FieldSurface();
        RackBox(lamp, new(13.4f, 24.3f, 0f), new(4f, 4.6f, 4f), Colors.White);
        lamp.GenerateNormals();
        lamp.SetMaterial(_lanternPaper);
        lamp.Commit(mesh);
        return mesh;
    }

    private static ArrayMesh BuildHangingFish(int raw, int dry, int total)
    {
        using var catchMesh = FieldSurface();
        var cord = new Color("#f6d68a");
        var ink = new Color("#242937");
        // The salter walks right to left. Reserve the full span so earlier fish stay on their pegs.
        float spacing = Mathf.Min(6.2f, 24f / total);
        float scale = Mathf.Min(1f, spacing / 5.5f);
        for (int i = 0; i < raw + dry; i++)
        {
            bool fresh = i < raw;
            var back = fresh ? new Color("#2b788c") : new Color("#84371c");
            var belly = fresh ? new Color("#a6e6e1") : new Color("#e58531");
            var shine = fresh ? new Color("#f2ffff") : new Color("#ffce72");
            float x = ((total - 1) * 0.5f - i) * spacing;
            float head = 15.4f - (i & 1) * 0.9f;
            float width = fresh ? 4.2f : 3.3f;
            float depth = fresh ? 2.4f : 1.6f;
            float length = fresh ? 7.8f : 6.4f;
            void Piece(float dx, float dy, float w, float h, float d, Color tint, float angle = 0f) =>
                RackBox(catchMesh, new(x + dx * scale, head + dy, 1.9f), new(w * scale, h, d), tint, angle * scale);
            RackBox(catchMesh, new(x, 17.3f, 1.4f), new(0.9f, 5f, 2.8f), cord);
            Piece(0f, 0f, width * 0.8f, 2.6f, depth - 0.1f, belly);
            Piece(-0.5f, 0.2f, 1.3f, 1.3f, depth + 0.4f, ink);
            Piece(0f, -length / 2f, width, length - 2f, depth, belly);
            Piece(width * 0.4f, -length / 2f, 1.2f, length - 2.5f, depth + 0.3f, back);
            for (int j = 0; j < 2; j++)
                Piece(-0.7f, -2.4f - j * 2f, fresh ? 1.4f : 2.4f, 1f, depth + 0.2f, shine, fresh ? 0f : 0.4f);
            Piece(0f, 1f - length, 2.1f, 2.8f, depth * 0.8f, belly);
            for (int side = -1; side <= 1; side += 2)
                Piece(side * 1.1f, -length - 0.8f, 1.8f, 3.6f, 1.2f, back, side * 0.55f);
        }
        catchMesh.GenerateNormals();
        return FinishFieldSurface(catchMesh, RackMaterial(0.48f));
    }

    private static StandardMaterial3D RackMaterial(float moonlight)
    {
        var material = FabricMaterial();
        material.DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon;
        material.EmissionEnabled = true;
        material.EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply;
        material.Emission = Colors.White;
        material.EmissionEnergyMultiplier = moonlight;
        return material;
    }

    // Batch the coloured pieces so each load takes one draw call, including the reduced graphics path.
    private static void RackBox(SurfaceTool mesh, Vector3 centre, Vector3 size, Color tint, float angle = 0f)
    {
        var turn = new Basis(Vector3.Back, angle);
        Vector3 x = turn.X * (size.X / 2f);
        Vector3 y = turn.Y * (size.Y / 2f);
        Vector3 z = turn.Z * (size.Z / 2f);
        Faces(x, y, z);
        Faces(y, z, x);
        Faces(z, x, y);
        void Faces(Vector3 normal, Vector3 u, Vector3 v)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 p = centre + normal * side;
                Vector3 a = u * side;
                ColoredQuad(mesh, p - a - v, p - a + v, p + a - v, p + a + v, tint);
            }
        }
    }
}
