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

    // The shared lane has already been checked for a dry, walkable shoulder 13 units
    // either side. Keep the paving within it, from the arch to the first bends.
    internal (Vector2 Gate, float Reach)? AddGatePaving(Vector2 gate, Vector2[]? approach, TownStyleDef? style,
        Func<Vector2, bool> clearVerge)
    {
        if (approach is not { Length: >= 2 }) return null;

        int last = Math.Min(2, approach.Length - 1);
        float reach = approach[last].Y - gate.Y;
        // A bridge or a carved bank has its own deck and surface for picking.
        for (int i = 0; i <= last; i++)
        for (int side = -1; side <= 1; side++)
            if (Mathf.Abs(FieldSurfaceLevel(approach[i] + Vector2.Right * (side * 13f))) > .05f) return null;

        using var stones = FieldSurface();
        AddFieldGateVerges(stones, gate, style?.Street is "flagstone" or "cobble", clearVerge);
        if (style is not { Street: "flagstone" or "cobble" }
            || TownGround.GateStoneColours(style.Culture.Name) is not { } colours)
        {
            AddFieldSurface(stones, _streetMaterial);
            return null;
        }
        bool cobble = style.Street == "cobble";
        int columns = cobble ? 5 : 3;
        // Walk the paving through the arch. Keep the same stone sizes,
        // phase and seed outside even if the inner square changes.
        const float start = -8f;
        int rows = Mathf.CeilToInt((reach - start) / (cobble ? 3.1f : 4.3f));
        float step = (reach - start) / rows;
        var earth = new Color(RegionalRoadPalette(_fieldBiome, highway: true).Surface);
        var survey = SurveyedGate;
        int inner = style.Roof == "curved_tile" && survey == null ? Mathf.FloorToInt(52f / step) : 0;
        for (int row = -inner; row < rows; row++)
        {
            float y = start + row * step;
            float wear = Mathf.Max(1f - Mathf.SmoothStep(start - inner * step, -inner * step, y),
                Mathf.SmoothStep(reach * .48f, reach, y + step));
            float shift = (row & 1) * .5f;
            for (int col = 0; col < columns + shift; col++)
            {
                uint hash = TownGround.Hash(col, row, 7981);
                float left = Mathf.Max(col - shift, 0f) * 2f / columns - 1f;
                float right = Mathf.Min(col + 1f - shift, columns) * 2f / columns - 1f;
                bool edge = left <= -1f || right >= 1f;
                if (wear > .42f && hash % 10 < wear * (edge ? 7f : 3f)) continue;

                float gap = .10f + wear * (.24f + hash % 5 * .08f);
                float near = y + gap, far = y + step - gap;
                Color colour = colours[hash % (uint)colours.Length].Lightened(.11f).Lerp(earth, .52f * wear);
                float height = .30f + hash % 4 * .018f;
                // Recessed joints and a worn lip stay below the actor's contact shadow (+0.42).
                Vector2 a = Point(left, near, gap), b = Point(right, near, -gap);
                Vector2 c = Point(left, far, gap), d = Point(right, far, -gap);
                Vector2 e = a.Lerp(c, .12f), f = b.Lerp(d, .12f);
                Vector2 g = c.Lerp(a, .16f), h = d.Lerp(b, .16f);
                Strip(a, b, e, f, .21f, height, colour.Darkened(.26f));
                Strip(e, f, g, h, height, height, colour);
                Strip(g, h, c, d, height, .21f, colour.Lightened(.16f));
            }
        }
        AddFieldSurface(stones, _streetMaterial);
        return (gate, reach);

        Vector2 Point(float across, float along, float inset)
        {
            float y = gate.Y + along;
            int i = 1;
            while (i < last && y > approach[i].Y) i++;
            Vector2 a = approach[i - 1], b = approach[i];
            float centre = Mathf.Lerp(a.X, b.X, Mathf.Clamp((y - a.Y) / (b.Y - a.Y), 0f, 1f));
            float half = 9.8f + 2.9f * Mathf.SmoothStep(0f, 22f, along)
                + 8f * Mathf.SmoothStep(17f, 53f, -along);
            return new Vector2(centre + half * across + inset, y);
        }

        void Strip(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float back, float front, Color colour)
        {
            if (survey != null) KeepGateStone(survey, a, b, c, d, back, front, colour);
            stones.SetColor(colour);
            FieldVertex(stones, a, back, _fieldRelief);
            FieldVertex(stones, b, back, _fieldRelief);
            FieldVertex(stones, c, front, _fieldRelief);
            FieldVertex(stones, c, front, _fieldRelief);
            FieldVertex(stones, b, back, _fieldRelief);
            FieldVertex(stones, d, front, _fieldRelief);
        }
    }

    // The gate belongs to the occupying realm, even when the governor and the
    // army on the road bear different house arms. A transfer leaves the town intact.
    internal void SetFieldGateOwner(CampaignWorld world, int owner)
    {
        if (_gatePaper != null || _fieldHousePaper != null)
        {
            // Use the same clock as the street. The field has no baked lamp
            // map, so switch the paper alone and leave the stone unlit.
            bool lit = Daylight.IsNight(world.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour);
            if (_lampMapLit != lit)
            {
                _gatePaper?.SetShaderParameter("street_lit", lit);
                _fieldHousePaper?.SetShaderParameter("street_lit", lit);
                _lampMapLit = lit;
            }
        }
        if (_fieldGateArms is not { } arms || owner == _fieldGateOwner) return;
        _fieldGateOwner = owner;
        arms.Visible = owner >= 0 && owner < world.Factions.Count;
        if (!arms.Visible) return;
        var shield = GateShield(world, owner);
        if (arms.Multimesh.Mesh is QuadMesh { Material: ShaderMaterial cloth })
            cloth.SetShaderParameter("paint", shield);
        else
            _fieldGateCloth.AlbedoTexture = shield;
    }

    private static Texture2D GateShield(CampaignWorld world, int owner)
    {
        ContentId culture = world.Factions[owner].Culture;
        Color field = new(world.Content.GetCulture(culture).Palette.Accent1);
        var heraldry = Heraldry.Shared;
        return heraldry.Shield(heraldry.ChargeOf(world, owner, culture), field, 14, 18);
    }

    private void AddFieldGatePiers(Vector2 gate, TownStyleDef? style, Material stone, Material timber, Material roof)
    {
        _fieldGateCentre = Spatial(gate);
        if (style?.Roof == "curved_tile")
        {
            // The masonry and roof already belong to the field gate's batches.
            // Keep its click boxes and arms on those same two supports.
            var survey = SurveyedGate;
            float span = survey?.Span ?? FieldGateSpan;
            Vector3 front = survey == null ? FieldGateFront(gate) : Spatial(survey.Front);
            if (survey != null) _fieldGateCentre = front;
            if (survey is { South: true }) return; // Low arch already supplies the click volumes.
            Vector3 pier = GatePierSize(TownGround.Tile);
            var signs = new List<Transform3D>(survey == null ? 2 : 4);
            Vector3 badge = new(0f, 10f, pier.Z * .5f + .2f);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 foot = front + Vector3.Right * (side * (span + pier.X) * .5f);
                signs.Add(new Transform3D(Basis.Identity, foot + badge));
                if (survey != null)
                    signs.Add(new Transform3D(new Basis(Vector3.Up, Mathf.Pi), foot + new Vector3(0f, badge.Y, -badge.Z)));
                Vector3 size = pier + new Vector3(0f, 2f, .4f);
                _gateRoofs.Add((new Aabb(foot - new Vector3(size.X, 0f, size.Z) * .5f, size), "gate"));
            }
            _fieldGateOwner = int.MinValue;
            Material cloth = survey == null ? _fieldGateCloth : StreetFitting(Colors.White);
            _fieldGateArms = AddFieldInstances(new QuadMesh { Size = GateShieldSize, Material = cloth },
                signs, castShadows: false);
            return;
        }
        bool open = style?.Wall is "palisade" or "hedge" or "thorn" or "wagon" or "reed" or "wreck";
        const float offset = 34f;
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
