using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private StructureShape _roomDoorShape = StructureShape.House;

    // Both batches use door-local axes. The street turns the whole batch
    // with the lot, while the cutaway already looks out along +Z.
    private delegate void DoorPart(float x, float y, float z, float width, float height, float depth,
        Color paint, bool? exit = null);

    private readonly record struct DoorWood(Color Beam, Color Leaf, Color Iron, Color Pin, Color Stone);

    private static DoorWood DoorMaterials(StructureShape shape, float moon = 0f)
    {
        // The street sill is unshaded. The veranda's existing lights
        // supply its own moon and the glow from the two lamp housings.
        Color leaf = new(shape switch
        {
            StructureShape.Tavern => "#b7492d",
            StructureShape.Shop or StructureShape.Market => "#395e81",
            StructureShape.Hall or StructureShape.Barracks or StructureShape.Palace => "#794037",
            _ => "#a17048",
        });
        Color Shade(Color c) => c.Lerp(c * new Color(.59f, .66f, .88f), moon);
        return new(Shade(new Color("#693a30")), Shade(leaf), Shade(new Color("#362e35")),
            new Color("#efbd73").Lerp(new Color("#e78c44"), moon),
            Shade(new Color("#858997")));
    }

    // Two leaves folded flat against their own wall. Nothing spans the
    // opening above the hero. The backs of the leaves remain solid to
    // oblique rays, so a click cannot fall through to a distant walker.
    private static void FoldDoorLeaves(DoorPart part, DoorWood wood, StructureShape shape, float hinge,
        float baseY, float wallZ, float across, float rise)
    {
        if (across < .19f || shape is StructureShape.Market or StructureShape.Stall or StructureShape.Pavilion)
            return;
        for (int side = -1; side <= 1; side += 2)
        {
            void Board(float x, float y, float z, float w, float h, float d, Color paint, bool solid = false) =>
                part(side * (hinge + x * across), baseY + y * rise, wallZ + z * across,
                    w * across, h * rise, d * across, paint, solid ? false : null);

            // Plinth, collar and the low section of the sawn jamb.
            Board(0, .36f, .38f, 5.7f, .82f, 5.5f, wood.Stone.Darkened(.4f), true);
            Board(0, 1.2f, .38f, 4.8f, 1.1f, 4.8f, wood.Stone, true);
            Board(0, 7.3f, .38f, 3.2f, 11.2f, 3.25f, wood.Beam, true);
            Board(0, 13.2f, .38f, 4f, 1.1f, 4f, wood.Beam.Lightened(.18f), true);
            // The fittings pass through the panel so the same closed
            // pieces show on both sides of a folded door.
            Board(8, 6.6f, 0, 13f, 11.6f, 1.75f, wood.Leaf, true);
            Board(8, 6.7f, 0, 10.6f, 8.8f, 2.34f, wood.Leaf.Darkened(.23f));
            Board(13.7f, 6.7f, 0, 1.5f, 11.4f, 2.88f, wood.Beam);
            Board(7.9f, 12f, 0, 13f, 1.05f, 3.1f, wood.Leaf.Lightened(.22f));
            if (shape == StructureShape.Tavern)
            {
                Board(8.5f, 8.6f, 0, 8f, 3.5f, 2.79f, wood.Pin);
                Board(8.5f, 8.6f, 0, .9f, 3.6f, 3.55f, wood.Beam);
            }
            else Board(8f, 6.7f, 0, .9f, 9.4f, 3.4f, wood.Leaf);
            for (int row = 0; row < 2; row++)
            {
                float y = row == 0 ? 3.3f : 10.7f;
                Board(4.5f, y, 0, 7.5f, 1.1f, 3.85f, wood.Iron);
                Board(1.7f, y, 0, 1.3f, 2.2f, 5.33f, wood.Pin);
            }
        }
    }

    // Preserve the solid tread and its projecting nose as the two pick
    // volumes. The inset joint lies below the sole and follows the flare.
    private static void DoorTread(DoorPart part, int i, float x, float z, float width, float depth,
        float baseY, float top, Color slate, Color lip)
    {
        float scale = depth / TreadDepth;
        float rise = top - baseY;
        part(x, (top + baseY) * .5f, z, width, rise, depth + .1f * scale, slate.Darkened(.27f), true);
        part(x, top - .35f * scale, z + 1.9f * scale, width + .6f * scale, .85f * scale,
            1.8f * scale, lip, true);
        float seam = width * (i % 2 == 0 ? -.18f : .17f);
        for (int side = -1; side <= 1; side += 2)
        {
            float span = width * .5f - side * seam;
            part(x + seam + side * span * .5f, top - .13f * scale, z - .62f * scale,
                span - .56f * scale, .34f * scale, 3.55f * scale, side == 1 ? slate : slate.Lightened(.09f));
        }
    }
}
