using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MultiMeshInstance3D? _sill;
    // One instance and one pick volume per solid. The largest tavern uses
    // 28 leaf and jamb parts, 5 landing, 10 rail, 21 stair and 15 passage.
    private const int SillCapacity = 28 + 5 + 10 + 21 + 15;
    private readonly List<Aabb> _sillParts = new(SillCapacity);
    private Aabb _sillBounds;
    private (Building House, Vector2 Street, Vector2 Front, float Ground, int Night)? _litDoor;
    private (Vector2 Foot, Vector2 Along, Vector2 Across, float HalfWidth)? _sillBeam;

    // The paving uses town XY, the steps use world XZ. Project both the
    // shader and the shoulder probes onto the last tread's actual axes.
    private void SetSillBeam(Vector2 foot, Vector2 front, float width, float dusk)
    {
        if (dusk <= 0f)
        {
            if (_sillBeam == null) return;
            _sillBeam = null;
            _townGround?.SetShaderParameter("sill_light", Vector4.Zero);
            return;
        }

        var along = new Vector2(front.X, front.Y * DepthScale);
        var across = new Vector2(front.Y, -front.X * DepthScale);
        float halfWidth = width * .55f;
        _sillBeam = (foot, along, across, halfWidth);
        _townGround?.SetShaderParameter("sill_axes", new Vector4(along.X, along.Y, across.X, across.Y));
        _townGround?.SetShaderParameter("sill_light", new Vector4(foot.X, foot.Y, halfWidth, dusk));
    }

    // One depth-tested batch for the active entrance. No extra lights or shadow maps.
    internal void ShowSill(Building? target, Vector2 street = default, Vector2 front = default, float moon = 0f)
    {
        if (target is not { } building || building.Shape is StructureShape.Garden or StructureShape.Tree
            || front == Vector2.Zero)
        {
            if (!_litDoor.HasValue) return;
            _sill!.Hide();
            _litDoor = null;
            SetSillBeam(default, default, 0f, 0f);
            _idleRenderElapsed = OutdoorIdleRenderInterval;
            return;
        }
        // One cached pose for hover, the walk and arrival. Regrade at dawn
        // and dusk without rewriting instance data on each calendar tick.
        float ground = TryTownBridgeHeight(street, out float bridge) ? bridge : Deck;
        int night = Mathf.RoundToInt(Mathf.Clamp(moon, 0f, 1f) * 16f);
        var pose = (building, street, front, ground, night);
        if (_litDoor == pose) return;
        _litDoor = pose;
        _sill ??= CreateSill();
        _sill.Show();
        _idleRenderElapsed = OutdoorIdleRenderInterval;

        // Match the doorway and stone base in AddBuilding / AddFeltDwellings.
        Rect2 lot = building.Bounds;
        bool felt = building.RoofStyle == "felt" && building.Shape is
            (StructureShape.House or StructureShape.Shop or StructureShape.Tavern);
        float level = felt ? 2.4f : 3f;
        float width = felt ? 7.2f : building.Civic || building.Open ? 10f : 7f;
        var inset = felt ? new Vector2(.427f, .427f) : new Vector2(.375f, .354f);
        var edge = Spatial(lot.GetCenter() + front * lot.Size * .5f);
        var turn = new Basis(Vector3.Up, Mathf.Atan2(front.X, front.Y));
        var entry = Spatial(lot.GetCenter() + front * lot.Size * inset);
        float leaf = (felt ? 1.1f : .45f) * (front.X == 0 ? DepthScale : 1f) + .62f;
        float recess = (edge - entry).Dot(turn.Z) - leaf;
        var foot = Spatial(street, ground);
        float across = (foot - edge).Dot(turn.X);
        float run = Mathf.Max(0f, (foot - edge).Dot(turn.Z)) * .76f / TreadCount;
        var doorway = new Transform3D(turn, edge);
        _sill.Transform = doorway;
        _sillParts.Clear();
        var batch = _sill.Multimesh;
        int count = 0;
        void Piece(float x, float y, float z, float w, float h, float d, Color paint, bool? exit = null)
        {
            var size = new Vector3(w, h, d);
            var centre = new Vector3(x, y, z);
            // All four lot facings rotate by whole quarter turns. Keep the
            // actual boxes, including gaps between the leaves and rails.
            var bounds = doorway * new Aabb(centre - size * .5f, size);
            _sillBounds = count == 0 ? bounds : _sillBounds.Merge(bounds);
            _sillParts.Add(bounds);
            batch.SetInstanceTransform(count, new Transform3D(Basis.Identity.ScaledLocal(size), centre));
            batch.SetInstanceColor(count++, paint);
        }

        // The opening stays behind the hanging cloth and the lintel. An
        // open stall gets a pool on its plinth, never a door in midair.
        float dusk = night / 16f;
        // A lot can be half a tile off the door axis. Start the spill at
        // the street end of its steps, never below a raised bridge.
        float lastX = across * ((TreadCount - .5f) / TreadCount);
        Vector2 landing = FieldLocal(edge + turn.X * lastX + turn.Z * (run * TreadCount));
        SetSillBeam(landing, front, width, ground == Deck && run > 0f ? dusk : 0f);
        Color light = new Color("#fff1b2").Lerp(new Color("#ffdc89"), dusk);
        Color amber = new Color("#edab55").Lerp(new Color("#fba043"), dusk);
        var wood = DoorMaterials(building.Shape, dusk);
        float frontage = front.X == 0f ? lot.Size.X : lot.Size.Y * DepthScale;
        if (!building.Open)
        {
            float height = felt ? 9.2f : 10.3f;
            float mid = felt ? 7.5f : 8.3f;
            DoorPassage(Piece, wood, light, amber, width, height, mid, -recess, level);
            if (!felt)
            {
                float hinge = width * .5f + .85f;
                float scale = Mathf.Min(.6f, (frontage * .42f - hinge) / 15f);
                FoldDoorLeaves(Piece, wood, building.Shape, hinge, level, .12f - recess, scale, height / 13.8f);
            }
        }
        Piece(0, level + .18f, -recess, width, .44f, .92f, light);
        if (recess > .12f)
        {
            for (int i = 0; i < 2; i++)
            {
                float z = recess * (-.75f + .5f * i);
                float span = width + 1f + i * 2f;
                Piece(0, level + .07f, z, span, .14f, recess * .5f - .06f, wood.Beam.Lerp(wood.Leaf, .6f));
                Piece(0, level + .15f, z, span * .59f, .10f, recess * .5f, amber.Lerp(light, .67f - .39f * i));
            }
            // Return each rail to the building's own outer pillar. A
            // narrow lot or a tent has no spare bay beside the doorway.
            float post = width * .5f + 5f;
            float length = frontage * .42f - post;
            if (!felt && length > 3f && recess > 2.5f)
                for (int side = -1; side <= 1; side += 2)
                {
                    float mid = side * (post + length * .5f);
                    Piece(side * post, level + .4f, -1.15f, 2.55f, .87f, 2.45f, wood.Stone);
                    Piece(side * post, level + 2.1f, -1.15f, 1.6f, 3f, 1.6f, wood.Beam);
                    Piece(side * post, level + 3.72f, -1.15f, 2.1f, .6f, 2.1f, wood.Leaf.Lightened(.13f));
                    Piece(mid, level + 1.25f, -1.15f, length, .65f, .86f, wood.Beam);
                    Piece(mid, level + 2.85f, -1.15f, length, .75f, 1.08f, wood.Leaf);
                }
        }

        // Keep the four noses on the same side of the last street tile
        // as the house, even when the door is half a tile off the axis.
        for (int i = 0; i < TreadCount && run > 0f; i++)
        {
            float height = Mathf.Lerp(level, foot.Y, (i + 1f) / (TreadCount + 1f));
            float x = across * ((i + .5f) / TreadCount);
            float z = run * (i + .5f);
            float span = width + 5f + i;
            float glow = 1f - i / (float)TreadCount;
            DoorTread(Piece, i, x, z, span, run, Deck, height, wood.Stone.Lerp(amber, .42f * glow),
                wood.Stone.Lightened(.21f).Lerp(wood.Pin, .66f * glow));
            Piece(x, height + .08f, z, span * .52f, .09f, run * .88f,
                wood.Stone.Lerp(amber, .84f * glow));
            if (i == TreadCount - 1)
                Piece(x, foot.Y, z + run * .5f, span + 1.1f, .08f, run, wood.Iron.Darkened(.19f));
        }
        batch.VisibleInstanceCount = count;
    }

    // A foreground cutaway removes the roof and the old wall, but this
    // free-standing doorway still stops a ray before the next house.
    private Building? PickStreetSill(Transform3D camera, Vector3 ray, ref float depth)
    {
        if (_litDoor is not { } door) return null;
        var probe = new FieldPickRay(camera.Origin, ray, CameraFar);
        float limit = depth;
        if (!probe.Nearer(_sillBounds, ref limit)) return null;
        bool hit = false;
        foreach (var part in _sillParts) hit |= probe.Nearer(part, ref depth);
        return hit ? door.House : null;
    }

    // Seen from behind, a cut roof exposes the back of the doors first.
    // Carry the floor and jambs through that opening, so the same entrance
    // has a lit sill from both sides and a visible reveal from the lane.
    private static void DoorPassage(DoorPart part, DoorWood wood, Color light, Color amber,
        float width, float height, float mid, float wall, float level)
    {
        float top = mid + height * .5f;
        float span = width * .83f;
        var shade = wood.Beam.Darkened(.26f);
        var inner = wood.Leaf.Lerp(amber, .42f);
        // Shadow under the lintel, a pool of light below the transom.
        part(0, mid, wall, span, height, .2f, inner);
        part(0, mid - height * .1f, wall, span * .83f, height * .69f, .31f, amber);
        part(0, mid - height * .25f, wall, span * .65f, height * .40f, .41f, light);
        part(0, top - height * .14f, wall, span, height * .15f, .4f, wood.Pin);
        part(0, top - height * .23f, wall, span, .55f, .72f, shade);
        for (int side = -1; side <= 1; side += 2)
        {
            part(side * span * .18f, top - height * .14f, wall, .53f, height * .17f, .6f, shade);
            part(side * span * .50f, mid, wall - .58f, .8f, height, 2.2f, wood.Beam);
            part(side * span * .44f, mid - .38f, wall - .57f, .34f, height - 1f, 1.88f, inner);
        }
        part(0, top, wall - .56f, width + 2.5f, 1.1f, 2.92f, shade);
        part(0, top + .55f, wall - .56f, width + 3f, .38f, 3.22f, wood.Beam);
        // These planks only emerge where the walls have been cut away.
        part(0, level + .04f, wall - 1.65f, width + 2f, .25f, 3.4f, inner);
        part(0, level + .18f, wall - 1.25f, span * .87f, .1f, 2.56f, amber);
    }

    private MultiMeshInstance3D CreateSill()
    {
        var material = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        var sill = new MultiMeshInstance3D
        {
            Name = "StreetSill",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = new BoxMesh { Size = Vector3.One, Material = material },
                InstanceCount = SillCapacity,
            },
        };
        _viewport.AddChild(sill);
        return sill;
    }
}
