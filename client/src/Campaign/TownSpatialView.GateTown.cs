using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // LayTown leaves a 48-unit notch. In town the actual gate tiles set the
    // clear span, including their depth stretch when the door faces east/west.
    private const float FieldGateSpan = 48f;
    private static Vector3 FieldGateFront(Vector2 entrance) => Spatial(entrance + Vector2.Up * 5f);
    private static Vector3 GatePierSize(int tile) => new(tile * DepthScale + 2f, 19f, tile + 2f);
    private static Vector3 GateCopingSize(int tile) => new(tile * DepthScale + 1f, 2f, tile + 1f);
    private static readonly Vector2 GateShieldSize = new(13f, 16f);

    // A local frame runs X along the wall, Z towards the approaching walker.
    // Share the same joinery and roof profile across the two coordinate systems.
    private sealed class Gatehouse
    {
        public readonly List<Transform3D> Wood = new();
        public readonly List<Transform3D> Lamps = new();
        public readonly List<Transform3D> Roofs = new();

        public void Lantern(Transform3D frame, float across, float reach, List<Vector3>? lights = null)
        {
            Vector3 lamp = new(across, 16f, reach);
            lights?.Add(frame * lamp);
            Place(Lamps, frame, lamp, new(4f, 6f, 4f));
            Place(Wood, frame, new(across, 19.5f, reach), new(6f, 1.7f, 6f));
            Place(Wood, frame, new(across, 12.7f, reach), new(5f, 1.4f, 5f));
        }

        public void TiledArch(Transform3D frame, float span)
        {
            // Span both piers with the same two lintels. The upper hall has
            // five bays on a broad road and three over a narrow side street.
            Place(Wood, frame, new(0, 22f, 0), new(span + 16f, 5f, 32f));
            Roof(frame, 25f, span + 24f, 41f, 12f);
            float gallery = Mathf.Min(41f, span * .625f + 11f);
            // Return the cladding into the lower roof. Under the side walls
            // the curved slope falls to 27.6, well below the gallery floor.
            Hall(frame, 32f, 46f, gallery, 21f, span >= FieldGateSpan ? 5 : 3, Lamps, skirt: 5f);
            Roof(frame, 46f, gallery + 15f, 32f, 13f);
        }

        public void WatchPost(Transform3D frame, List<Transform3D> windows)
        {
            Hall(frame, 18f, 28f, 20f, 16f, 3, windows);
            Roof(frame, 28f, 31f, 28f, 11f);
        }

        private void Roof(Transform3D frame, float eave, float span, float depth, float rise)
        {
            // The moulded cap on the mesh adds two units above the plain ridge.
            float slope = rise / (GateRidge + 2f - 27f);
            Place(Roofs, frame, new(0, eave - 27f * slope, 0), new(span / 60f, slope, depth / 38f));
            // Keep the top of the fascia under the valley of the upswept tiles.
            Place(Wood, frame, new(0, eave - 1.5f, 0), new(span - 6f, 2.5f, depth - 5f));
        }

        private void Hall(Transform3D frame, float floor, float eave, float span, float depth,
            int bays, List<Transform3D> paper, float skirt = 0f)
        {
            float mid = (floor + eave) * .5f;
            float pitch = span / bays;
            Place(Wood, frame, new(0, mid - skirt * .5f, 0), new(span, eave - floor + skirt, depth));
            for (int i = 0; i < bays; i++)
            {
                float x = (i + .5f) * pitch - span * .5f;
                Place(paper, frame, new(x, mid, 0), new(pitch - 2.2f, 5.5f, depth + .8f));
                Place(Wood, frame, new(x, mid, 0), new(.82f, 5.8f, depth + 1.6f));
            }
            // The end light is the first one seen when looking along the ridge.
            Place(paper, frame, new(0, mid, 0), new(span + 1.1f, 5.5f, depth * .6f));
            Place(Wood, frame, new(0, mid, 0), new(span + 2f, 6f, 1.1f));
            Place(Wood, frame, new(0, mid, 0), new(span + 1.7f, .72f, depth + 1.9f));
            Place(Wood, frame, new(0, mid - 3.6f, 0), new(span + 2f, 1.7f, depth + 3f));
        }

        internal static void Place(List<Transform3D> batch, Transform3D frame, Vector3 local, Vector3 size) =>
            batch.Add(new Transform3D(frame.Basis.ScaledLocal(size), frame * local));
    }

    private ShaderMaterial GateTiles(Material source, TownStyleDef style, bool turned)
    {
        var tiles = (ShaderMaterial)source.Duplicate();
        Color pigment = RoofPigment(MaterialColor(style.Colors.Roof), RoofFamily.Tile);
        tiles.SetShaderParameter("base_color", pigment.Lightened(.18f));
        // The grid is world-aligned, so rotate its pitch along with the roof.
        tiles.SetShaderParameter("pitch", turned ? new Vector2(6.2f, 3.4f) : new Vector2(3.4f, 6.2f));
        tiles.SetShaderParameter("roof_joint_shade", .59f);
        _seasonRoofs.Add(tiles);
        return tiles;
    }

    private void AddTiledGateTown(Vector2 town, Vector2 entrance, TownStyleDef style, Material stone, Material timber, Material roof)
    {
        var masonry = new List<Transform3D>();
        var caps = new List<Transform3D>();
        var windows = new List<Transform3D>();
        var gate = new Gatehouse();
        var pierSize = GatePierSize(TownGround.Tile);
        var coping = GateCopingSize(TownGround.Tile);
        var front = new Transform3D(Basis.Identity, FieldGateFront(entrance));
        gate.TiledArch(front, FieldGateSpan);

        // The courtyard and rear wall stay low so that houses are visible from behind.
        Vector2 rear = town + Vector2.Up * 65f;
        // Stone plinths under the buildings, exposed ground on the lane.
        ApproachPiece(masonry, town + Vector2.Up * 46f, -1.25f, new(239f, 4f, 38f * DepthScale));
        ApproachPiece(masonry, rear, 4f, new(242f, 12f, 8f));
        ApproachPiece(caps, rear, 10.6f, new(244f, 2f, 11f));
        for (int side = -1; side <= 1; side += 2)
        {
            ApproachPiece(masonry, town + new Vector2(77f * side, -10f), -1.25f, new(46f, 4f, 31f * DepthScale));
            Vector2 wing = town + new Vector2(120f * side, -20f);
            ApproachPiece(masonry, wing, 4.8f, new(8f, 13f, 90f * DepthScale));
            ApproachPiece(caps, wing, 12f, new(10f, 2f, 91f * DepthScale));

            // One straight wall and one shield pier on each side of the passage.
            float pier = side * (FieldGateSpan + pierSize.X) * .5f;
            Gatehouse.Place(masonry, front, new(pier, pierSize.Y * .5f, 0), pierSize);
            Gatehouse.Place(caps, front, new(pier, pierSize.Y + 1f, 0), coping);
            gate.Lantern(front, side * (FieldGateSpan * .5f + 3.5f), pierSize.Z * .5f + 2.4f);
            Vector2 wall = town + new Vector2(81f * side, 29f);
            ApproachPiece(masonry, wall, 6.5f, new(70f, 13f, 16f));
            ApproachPiece(caps, wall, 14f, new(70f, 2f, 17f));

            Vector2 corner = town + new Vector2(113f * side, 27f);
            ApproachPiece(masonry, corner, 8f, new(21f, 20f, 24f));
            gate.WatchPost(new Transform3D(Basis.Identity, Spatial(corner)), windows);
        }

        // Match the street masonry without tinting the courtyard's houses.
        var wallStone = (ShaderMaterial)stone.Duplicate();
        wallStone.SetShaderParameter("base_color", new Color("#8a7180").Lerp(MaterialColor(style.Colors.Wall), .72f));
        var tiles = GateTiles(roof, style, turned: false);
        AddFieldInstances(new BoxMesh { Material = wallStone }, masonry);
        AddFieldInstances(new BoxMesh { Material = timber }, gate.Wood);
        AddFieldInstances(new BoxMesh { Material = roof }, caps);
        AddFieldInstances(new BoxMesh { Material = _lanternPaper }, gate.Lamps, castShadows: false);
        AddFieldInstances(new BoxMesh { Material = TownWindowPaper(true) }, windows, castShadows: false);
        AddFieldInstances(GateRoof(30f, tiles, ridgeCap: true), gate.Roofs);
    }
}
