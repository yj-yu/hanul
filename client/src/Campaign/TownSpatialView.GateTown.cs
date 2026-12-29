using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // LayTown leaves a 48-unit notch. In town the actual gate tiles set the
    // clear span, including their depth stretch when the door faces east/west.
    private const float FieldGateSpan = 48f;
    private static Vector3 FieldGateFront(Vector2 entrance) => Spatial(entrance + Vector2.Up * 5f);
    internal static Vector3 GatePierSize(int tile) => new(tile * DepthScale + 2f, 19f, tile + 2f);
    private static Vector3 GateCopingSize(int tile) => new(tile * DepthScale + 1f, 2f, tile + 1f);
    private static float GateGalleryWidth(float span) => Mathf.Min(41f, span * .625f + 11f);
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
            float gallery = GateGalleryWidth(span);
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
        var survey = SurveyedGate;
        if (survey != null) AddApproachCrops(survey, stone, timber, style.Culture.Name == "cheonwon");
        if (survey != null) AddApproachFurniture(survey, stone, timber, style.Culture.Name);
        if (survey is { South: true })
        {
            // Build the very same single-storey gate as AddTownPerimeter.
            // Its posts sit on the first wall cells and carry no shields.
            var (wall, wood, cap, _, _, _) = StreetPalette(StreetWalls.Value, style, _fieldBiome);
            Vector3 origin = Spatial(survey.ToTown(Vector2.Zero));
            Vector4 offset = new(origin.X, origin.Z, 0f, 0f);
            foreach (var surface in new[] { wall, wood, cap })
            {
                surface.SetShaderParameter("gate_frame", offset);
                _streetSurfaces.Add(surface);
            }
            // Keep the roof triangle in the same indexed prefix as the houses,
            // before appending the unscaled wall boxes.
            CollectGateFittings(() => AddGate(survey.Front, survey.Span, wall, wood, cap, clearMasonry: true));
            AddSurveyedGateFront(survey, masonry, caps);
            AddFieldInstances(new BoxMesh { Material = wall }, masonry);
            AddFieldInstances(new BoxMesh { Material = cap }, caps);
            return;
        }
        float span = survey?.Span ?? FieldGateSpan;
        var front = new Transform3D(Basis.Identity, survey == null ? FieldGateFront(entrance) : Spatial(survey.Front));
        gate.TiledArch(front, span);

        // The courtyard and rear wall stay low so that houses are visible from behind.
        Vector2 rear = town + Vector2.Up * 65f;
        if (survey != null) AddSurveyedGateFront(survey, masonry, caps);
        else
        {
            ApproachPiece(masonry, town + Vector2.Up * 46f, -1.25f, new(239f, 4f, 38f * DepthScale));
            ApproachPiece(masonry, rear, 4f, new(242f, 12f, 8f));
            ApproachPiece(caps, rear, 10.6f, new(244f, 2f, 11f));
        }
        for (int side = -1; side <= 1; side += 2)
        {
            float pier = side * (span + pierSize.X) * .5f;
            Gatehouse.Place(masonry, front, new(pier, pierSize.Y * .5f, 0), pierSize);
            Gatehouse.Place(caps, front, new(pier, pierSize.Y + 1f, 0), coping);
            float lamp = side * (span * .5f + 3.5f);
            gate.Lantern(front, lamp, pierSize.Z * .5f + 2.4f);
            if (survey != null)
            {
                gate.Lantern(front, lamp, -pierSize.Z * .5f - 2.4f);
                continue;
            }

            ApproachPiece(masonry, town + new Vector2(77f * side, -10f), -1.25f, new(46f, 4f, 31f * DepthScale));
            Vector2 wing = town + new Vector2(120f * side, -20f);
            ApproachPiece(masonry, wing, 4.8f, new(8f, 13f, 90f * DepthScale));
            ApproachPiece(caps, wing, 12f, new(10f, 2f, 91f * DepthScale));

            Vector2 wall = town + new Vector2(81f * side, 29f);
            ApproachPiece(masonry, wall, 6.5f, new(70f, 13f, 16f));
            ApproachPiece(caps, wall, 14f, new(70f, 2f, 17f));

            Vector2 corner = town + new Vector2(113f * side, 27f);
            ApproachPiece(masonry, corner, 8f, new(21f, 20f, 24f));
            gate.WatchPost(new Transform3D(Basis.Identity, Spatial(corner)), windows);
        }

        // Keep the street coordinates local to the fortifications. Other
        // buildings in the field still own their original materials.
        var wallStone = (ShaderMaterial)stone.Duplicate();
        wallStone.SetShaderParameter("base_color", new Color("#8a7180").Lerp(MaterialColor(style.Colors.Wall), .72f));
        var tiles = GateTiles(roof, style, turned: survey != null);
        Material paper = _lanternPaper;
        if (survey != null)
        {
            var beams = (ShaderMaterial)timber.Duplicate();
            beams.SetShaderParameter("pitch", new Vector2(9f, 28f));
            timber = beams;
            bool tideCourt = style.Culture.Name == "haein_tidecourt";
            if (tideCourt) wallStone.SetShaderParameter("base_color", MaterialColor("#788781"));
            Color copingTint = MaterialColor(tideCourt ? "#577d71" : style.Colors.Roof);
            if (!tideCourt && _fieldBiome is Terrain.Forest or Terrain.Jungle)
                copingTint = copingTint.Lerp(new Color("#455746"), .35f).Darkened(.10f);
            var copingTiles = RoofMaterial(StreetWalls.Value, copingTint, style.Roof);
            roof = copingTiles;
            AlignGatePaint(survey, wallStone, copingTiles, beams, tiles);

            // Field scenes never append the entire seasonal roof list to
            // street sight. Only these two roof materials belong to the gate.
            var lamps = GatePaper();
            paper = lamps;
            _streetSurfaces.Add(wallStone);
            _streetSurfaces.Add(copingTiles);
            _streetSurfaces.Add(beams);
            _streetSurfaces.Add(tiles);
            _sideGateSurfaces.Add(beams);
            _sideGateSurfaces.Add(tiles);
            _sideGateSurfaces.Add(lamps);
        }
        AddFieldInstances(new BoxMesh { Material = wallStone }, masonry);
        AddFieldInstances(new BoxMesh { Material = timber }, gate.Wood);
        AddFieldInstances(new BoxMesh { Material = roof }, caps);
        AddFieldInstances(new BoxMesh { Material = paper }, gate.Lamps, castShadows: false);
        if (windows.Count != 0)
            AddFieldInstances(new BoxMesh { Material = TownWindowPaper(true, street: false) }, windows, castShadows: false);
        AddFieldInstances(GateRoof(30f, tiles, ridgeCap: true), gate.Roofs);
    }

    private static void AlignGatePaint(GateSurvey survey, ShaderMaterial stone, ShaderMaterial coping,
        ShaderMaterial beams, ShaderMaterial tiles)
    {
        // ToTown in 3D is a translation plus a quarter turn. Only the wall
        // boxes exchanged their dimensions. The gallery kept its local axes.
        Vector3 origin = Spatial(survey.ToTown(Vector2.Zero));
        int side = survey.Inward.X;
        Vector4 frame = new(origin.X, origin.Z, side, 0f);
        beams.SetShaderParameter("gate_frame", frame);
        tiles.SetShaderParameter("gate_frame", frame);
        frame.W = 1f;
        stone.SetShaderParameter("gate_frame", frame);
        coping.SetShaderParameter("gate_frame", frame);
        Vector2 key = new(-.94f * side, 1.1f * side);
        tiles.SetShaderParameter("roof_key", key);
        coping.SetShaderParameter("roof_key", key);
    }
}
