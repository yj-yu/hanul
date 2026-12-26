using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MultiMeshInstance3D? _fieldGateArms;
    private Vector3 _fieldGateCentre;
    private int _fieldGateOwner;
    private readonly StandardMaterial3D _fieldGateCloth = new()
    {
        TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
        Roughness = 1f,
        EmissionEnabled = true,
        EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply,
        Emission = Colors.White,
        EmissionEnergyMultiplier = 0.25f,
    };

    // The gate belongs to the occupying realm, even when the governor and the
    // army on the road bear different house arms. A transfer leaves the town intact.
    internal void SetFieldGateOwner(CampaignWorld world, int owner)
    {
        if (_fieldGateArms is not { } arms || owner == _fieldGateOwner) return;
        _fieldGateOwner = owner;
        arms.Visible = owner >= 0 && owner < world.Factions.Count;
        if (!arms.Visible) return;
        ContentId culture = world.Factions[owner].Culture;
        Color field = new(world.Content.GetCulture(culture).Palette.Accent1);
        var heraldry = Heraldry.Shared;
        _fieldGateCloth.AlbedoTexture = heraldry.Shield(heraldry.ChargeOf(world, owner, culture), field, 14, 18);
    }

    private void AddFieldGatePiers(Vector2 gate, TownStyleDef? style, Material stone, Material timber, Material roof)
    {
        _fieldGateCentre = Spatial(gate);
        // The front wall is already level. Keep both feet beyond the 48-unit
        // walkable opening and leave room for the wider two-storey tiled gate.
        bool tiled = style?.Roof == "curved_tile";
        bool open = style?.Wall is "palisade" or "hedge" or "thorn" or "wagon" or "reed" or "wreck";
        float offset = tiled ? 44f : 34f;
        float height = open ? 33f : 37f;
        var piers = new List<Transform3D>();
        var frame = new List<Transform3D>();
        var caps = new List<Transform3D>();
        var arms = new List<Transform3D>();
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 foot = Spatial(gate + new Vector2(side * offset, -5f));
            void Block(List<Transform3D> batch, float x, float y, float z, float w, float h, float d) =>
                batch.Add(new Transform3D(Basis.Identity.ScaledLocal(new(w, h, d)), foot + new Vector3(x, y, z)));

            if (open)
            {
                // Paired posts carry the same crosspiece at the lighter enclosures.
                for (int end = -1; end <= 1; end += 2)
                {
                    Block(frame, end * 6f, height / 2f, 4f, 3.5f, height + 1f, 4.5f);
                    Block(frame, end * 6f, 2f, 4f, 5f, 5f, 7f);
                }
                Block(frame, 0f, height - 20f, 6f, 17f, 2f, 3f);
            }
            else
            {
                Block(piers, 0f, 3f, 0f, 19f, 8f, 19f);
                Block(piers, 0f, height / 2f, 0f, 16f, height, 16f);
                Block(piers, 0f, 8f, 0f, 18f, 2.5f, 18f);
                Block(piers, 0f, height - 2f, 0f, 18f, 3f, 18f);
                Block(caps, 0f, height, 0f, 20f, 2f, 20f);
                for (int end = -1; end <= 1; end += 2)
                    Block(piers, end * 6f, height + 2.5f, 0f, 5f, 3f, 16f);
            }
            Block(frame, 0f, height - 3f, 9f, 19f, 2f, 6f);
            arms.Add(new Transform3D(Basis.Identity, foot + new Vector3(0f, height - 13.5f, 10f)));
            _gateRoofs.Add((new Aabb(foot - new Vector3(10f, 0f, 10f), new(20f, height + 4f, 22f)), "gate"));
        }
        AddFieldInstances(new BoxMesh { Material = stone }, piers);
        AddFieldInstances(new BoxMesh { Material = timber }, frame);
        AddFieldInstances(new BoxMesh { Material = roof }, caps);
        _fieldGateOwner = int.MinValue;
        _fieldGateArms = AddFieldInstances(new QuadMesh { Size = new(16f, 19.5f), Material = _fieldGateCloth },
            arms, castShadows: false);
    }
}
