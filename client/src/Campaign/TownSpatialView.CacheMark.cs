using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MeshInstance3D? _cacheMark;
    private StandardMaterial3D? _cacheDye;
    private float _cacheMoon = -1f;

    // Hit the exposed lid. Its height follows the same terrain sample as the mound.
    internal Vector2? CacheMarkPoint
    {
        get
        {
            if (!Visible || _cacheMark is not { Visible: true } mound) return null;
            var lid = mound.Position + mound.Basis * new Vector3(1.6f, 4f, 0f);
            return _camera.IsPositionBehind(lid) ? null : ProjectToView(lid);
        }
    }

    internal void ShowCacheMark(Vector2? feet)
    {
        if (feet is not { } at)
        {
            _cacheMark?.Hide();
            return;
        }
        if (_cacheMark == null)
        {
            _cacheDye = RackMaterial(.12f);
            _cacheMark = new MeshInstance3D
            {
                Name = "BuriedCoffer",
                Mesh = BuildCacheMark(_cacheDye),
                Rotation = Vector3.Up * -.24f,
            };
            _viewport.AddChild(_cacheMark);
        }
        if (_cacheMoon != _nightStrength)
        {
            _cacheMoon = _nightStrength;
            _cacheDye!.EmissionEnergyMultiplier = .12f + .57f * _nightStrength;
        }
        _cacheMark.Position = GroundActorSpatial(at);
        _cacheMark.Show();
        AddContact(at, field: true, scale: 1.26f);
    }

    private static ArrayMesh BuildCacheMark(Material dye)
    {
        using var mesh = FieldSurface();
        Color earth = new("#61412e"), clay = new("#99613c"), dust = new("#c88b52");
        Color seam = new("#37252a"), cedar = new("#97432c"), grain = new("#d08349");
        Color iron = new("#30404b"), gold = new("#ffb632"), glint = new("#fff4af");

        // Broken clods bury the low end of the lid on both sides. The lowest
        // course sinks into the verge so the rim stays grounded on a slope.
        RackBox(mesh, new(0, .25f, 0), new(13, 2, 8), earth);
        RackBox(mesh, new(-6, .38f, .8f), new(4, 2, 5), clay);
        RackBox(mesh, new(6.2f, .2f, -.5f), new(3.6f, 1.7f, 5), clay);
        RackBox(mesh, new(-3.8f, 1.48f, 0), new(5.6f, 3, 7), clay);
        RackBox(mesh, new(-3.2f, 3f, -.6f), new(4, 1, 4.6f), dust);
        for (int side = -1; side <= 1; side += 2)
        {
            RackBox(mesh, new(-1.3f, .82f, side * 3.6f), new(6.5f, 2.9f, 2.8f), clay);
            RackBox(mesh, new(3.9f, .85f, side * 3.15f), new(4.2f, 2.2f, 2.5f), earth);
            RackBox(mesh, new(.35f, 2.25f, side * 3.55f), new(2.3f, 1.2f, 1.9f), dust);
        }

        const float tilt = .29f;
        var slope = new Basis(Vector3.Back, tilt);
        void Piece(Vector3 centre, Vector3 size, Color colour, float turn = 0f) =>
            RackBox(mesh, new Vector3(.4f, 2.55f, 0) + slope * centre, size, colour, tilt + turn);

        // Dark lid seam, weathered boards and one iron corner under the cord.
        Piece(new(0, -.85f, 0), new(9, 2.4f, 5.4f), cedar);
        Piece(new(0, .4f, 0), new(9.4f, .65f, 5.8f), seam);
        Piece(new(0, .98f, 0), new(9.5f, .72f, 5.9f), grain);
        Piece(new(3.62f, .13f, 0), new(1.24f, 2.75f, 6.12f), iron);
        Piece(new(1.15f, .4f, 0), new(1.08f, 2.55f, 6.35f), gold);
        for (int side = -1; side <= 1; side += 2)
        {
            Piece(new(3.62f, .54f, side * 3.1f), new(.68f, .68f, .28f), grain);
            Piece(new(1.15f + side * 1.32f, 2.23f, 0), new(2.6f, 1.1f, 1.45f), gold, side * .44f);
        }
        Piece(new(1.15f, 2.13f, 0), new(1.56f, 1.56f, 1.8f), glint, .5f);
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, dye);
    }
}
