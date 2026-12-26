using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private sealed record WatchStand(Vector2 Feet, MeshInstance3D Hearth, MeshInstance3D Fire)
    {
        internal MeshInstance3D? Torch;
    }

    // A relief carries the same ember from the hall to the basket. Parent
    // it to the stand so a change of town also removes an unfinished handoff.
    internal void PassWatchFire(int slot, Vector2? carrier, float handOff)
    {
        if (_streetStands[slot] is not { } stand) return;
        if (carrier is not { } feet)
        {
            stand.Torch?.Hide();
            return;
        }
        if (stand.Torch == null)
        {
            var torch = new MeshInstance3D
            {
                Mesh = _watchFlame, Scale = Vector3.One * .42f,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            torch.AddChild(new MeshInstance3D
            {
                Mesh = _watchHalo, Position = Vector3.Up * 19, Scale = Vector3.One * 1.7f,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
            stand.Hearth.AddChild(torch);
            stand.Torch = torch;
        }
        var basis = _camera.GlobalTransform.Basis;
        Vector3 hand = SpriteOrigin(feet) + basis.X * (slot == 0 ? -6 : 6) + basis.Z * 2f + Vector3.Up * 7;
        Vector3 foot = stand.Hearth.Position;
        stand.Torch.Position = ((hand - foot) / stand.Hearth.Scale).Lerp(Vector3.Up * 8, handOff);
        stand.Torch.Show();
    }

    private readonly WatchStand?[] _watchStands = new WatchStand?[2];
    private readonly WatchStand?[] _streetStands = new WatchStand?[2];
    private ArrayMesh? _watchWood, _watchBronze, _watchFlame;
    private QuadMesh? _watchHalo;
    private StandardMaterial3D? _watchSpill;

    // The field owns the stands. A muster can light a cold brazier without
    // rebuilding the ground, and the two ends of a road reuse the same slots.
    internal void SetWatchFire(int slot, Vector2? feet, bool lit, bool armed) =>
        SetBrazier(ref _watchStands[slot], feet, lit, armed, street: false);

    internal void SetStreetFire(int slot, Vector2? feet, bool lit, bool armed) =>
        SetBrazier(ref _streetStands[slot], RoomView ? null : feet, lit, armed, street: true);

    private void SetBrazier(ref WatchStand? stand, Vector2? feet, bool lit, bool armed, bool street)
    {
        // Present detaches scenery immediately, even when the next layout uses the same feet.
        if (stand != null && (!AttachedToField(stand.Hearth) || stand.Hearth.IsQueuedForDeletion()))
            stand = null;
        if (!street && feet == null)
        {
            if (stand?.Hearth.Visible == true) stand.Hearth.Hide();
            return;
        }

        if (stand != null && stand.Feet != feet)
        {
            _fortifications.RemoveChild(stand.Hearth);
            stand.Hearth.QueueFree();
            stand = null;
        }
        if (feet is not { } at) return;
        stand ??= PlantWatchFire(at, street);
        var basket = armed ? (_watchBronze ??= WatchBasket(true)) : (_watchWood ??= WatchBasket(false));
        if (stand.Hearth.Mesh != basket) stand.Hearth.Mesh = basket;
        if (stand.Fire.Visible != lit) stand.Fire.Visible = lit;
        if (!stand.Hearth.Visible) stand.Hearth.Show();
    }

    private WatchStand PlantWatchFire(Vector2 at, bool street)
    {
        float scale = street ? .75f : 1f;
        Vector3 foot = Surface(at, 0);
        var hearth = new MeshInstance3D
        {
            Name = street ? "StreetBrazier" : "WatchBrazier",
            Position = foot, Scale = Vector3.One * scale,
        };
        _fortifications.AddChild(hearth);
        hearth.AddChild(new MeshInstance3D
        {
            Mesh = _contactMesh, Position = Vector3.Up * .55f, Scale = new(1.65f, 1, 2.25f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        var fire = new MeshInstance3D
        {
            Mesh = _watchFlame ??= WatchFlame(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        hearth.AddChild(fire);
        _watchHalo ??= new QuadMesh
        {
            Size = Vector2.One * 42f,
            Material = WatchGlow(.49f, BaseMaterial3D.BillboardModeEnum.Enabled),
        };
        fire.AddChild(new MeshInstance3D
        {
            Mesh = _watchHalo, Position = Vector3.Up * 19, ExtraCullMargin = 22f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        // The additive pool follows the paving or bridge without a per-stand light.
        using var spill = FieldSurface();
        bool curved = street ? _townBridgeRuns.Count > 0 : _fieldRelief != null;
        int steps = curved ? 6 : 1;
        float lift = street ? .22f : _fieldRelief is { MountainPass: true } ? 1.85f : 1.05f;
        for (int y = 0; y < steps; y++)
        for (int x = 0; x < steps; x++)
        {
            Corner(x, y); Corner(x + 1, y); Corner(x, y + 1);
            Corner(x, y + 1); Corner(x + 1, y); Corner(x + 1, y + 1);
        }
        _watchSpill ??= WatchGlow(.52f, BaseMaterial3D.BillboardModeEnum.Disabled);
        AddFieldSurface(spill, _watchSpill, fire);
        return new(at, hearth, fire);

        Vector3 Surface(Vector2 p, float above) => street
            ? Spatial(p, (TryTownBridgeHeight(p, out float bridge) ? bridge : Deck) + above)
            : GroundSpatial(p, above);

        void Corner(int x, int y)
        {
            Vector2 uv = new Vector2(x, y) / steps;
            Vector2 p = at + (uv * 2 - Vector2.One) * new Vector2(34, 34 / DepthScale) * scale;
            spill.SetUV(uv);
            spill.AddVertex((Surface(p, lift) - foot) / scale);
        }
    }

    private static StandardMaterial3D WatchGlow(float alpha, BaseMaterial3D.BillboardModeEnum billboard) => new()
    {
        AlbedoTexture = WorldLight.Glow,
        AlbedoColor = new Color(1f, .49f, .09f, alpha),
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        BillboardMode = billboard,
        BillboardKeepScale = billboard != BaseMaterial3D.BillboardModeEnum.Disabled,
    };

    private static ArrayMesh WatchBasket(bool armed)
    {
        using var mesh = FieldSurface();
        Color ink = new("#2c2430"), wood = new("#90512d");
        Color rim = new(armed ? "#3eb8a3" : "#b37346");
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            RackBox(mesh, new(x * 4.7f, 4, z * 4f), new(2.8f, 12, 3), wood, x * .24f);
            RackBox(mesh, new(x * 6, .6f, z * 4), new(4, 3, 4), ink);
            RackBox(mesh, new(x * 6, 13, z * 6), new(2, armed ? 6 : 3, 2), rim);
        }
        RackBox(mesh, new(0, 5, 0), new(12, 2, 10), ink);
        RackBox(mesh, new(0, 9, 0), new(12, 3, 12), ink);
        RackBox(mesh, new(0, 11, 0), new(14, 2, 14), rim);
        RackBox(mesh, new(0, 13, 0), new(16, 2, 16), ink);
        RackBox(mesh, new(0, 14, 0), new(12, 1, 12), new("#635961"));
        RackBox(mesh, new(1, 14.5f, 1), new(7, 1, 4), new("#928277"));
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, RackMaterial(.23f));
    }

    private static ArrayMesh WatchFlame()
    {
        using var mesh = FieldSurface();
        Color ember = new("#f24c1f"), gold = new("#ffab25"), core = new("#fff3a2");
        RackBox(mesh, new(0, 15, 0), new(13, 2, 13), ember);
        RackBox(mesh, new(0, 17, 0), new(11, 3, 11), gold);
        RackBox(mesh, new(-1, 20, 0), new(7, 4, 7), core);
        RackBox(mesh, new(0, 23, 0), new(5, 3, 5), gold);
        RackBox(mesh, new(1, 26, -1), new(3, 4, 3), gold);
        RackBox(mesh, new(4, 19, 3), new(3, 5, 3), ember);
        RackBox(mesh, new(-4, 20, -4), new(3, 6, 3), gold);
        var material = FabricMaterial();
        material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        return FinishFieldSurface(mesh, material);
    }
}
