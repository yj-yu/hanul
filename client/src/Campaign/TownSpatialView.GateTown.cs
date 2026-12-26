using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The same land as FieldView.LayTown, including the 48-unit walkable notch.
    // Build on the level town pad. Only the elevated lintel crosses the lane.
    private void AddTiledGateTown(Vector2 town, Vector2 entrance, Material stone, Material timber, Material roof)
    {
        var masonry = new List<Transform3D>();
        var lacquer = new List<Transform3D>();
        var tiles = new List<Transform3D>();
        var lamps = new List<Transform3D>();
        var windows = new List<Transform3D>();
        var ridges = new List<Transform3D>();

        // A low courtyard and enclosing wall behind the houses. The rear run
        // stays low enough to see into the town from the reverse camera.
        Vector2 rear = town + Vector2.Up * 65f;
        ApproachPiece(masonry, town + Vector2.Up * 24f, -1.25f, new(244f, 4f, 90f * DepthScale));
        ApproachPiece(masonry, rear, 4f, new(242f, 12f, 8f));
        ApproachPiece(tiles, rear, 10.6f, new(244f, 2f, 11f));
        foreach (int side in new[] { -1, 1 })
        {
            Vector2 wing = town + new Vector2(120f * side, -20f);
            ApproachPiece(masonry, wing, 4.8f, new(8f, 13f, 90f * DepthScale));
            ApproachPiece(tiles, wing, 12f, new(10f, 2f, 91f * DepthScale));

            Vector2 wall = town + new Vector2(70f * side, 29f);
            ApproachPiece(masonry, wall, 1f, new(92f, 6f, 17f));
            ApproachPiece(masonry, wall, 8.3f, new(91f, 10f, 13f));
            ApproachPiece(tiles, wall, 13.8f, new(92f, 2f, 15f));
            for (int i = 0; i < 5; i++)
            {
                var pier = wall + Vector2.Right * (i - 2) * 18f;
                ApproachPiece(masonry, pier, 7.5f, new(5f, 15f, 16f));
                ApproachPiece(tiles, pier, 15.5f, new(7f, 2f, 18f));
            }

            // The two small watch galleries turn the wall into the hillside.
            Vector2 corner = town + new Vector2(113f * side, 27f);
            ApproachPiece(masonry, corner, 8f, new(21f, 20f, 24f));
            LanternHall(corner, 18f, 20f, 16f, 10f);
            TiledRoof(corner, 28f, 31f, 28f, 11f);

            Vector2 foot = town + new Vector2(29f * side, 29f);
            ApproachPiece(masonry, foot, 7f, new(10f, 18f, 19f));
            ApproachPiece(lacquer, foot, 20f, new(6f, 10f, 16f));
            // A second pair of posts just inside the town backs the outer eaves.
            ApproachPiece(lacquer, town + new Vector2(18f * side, 19f), 12f, new(5f, 24f, 6f));
            Vector2 lamp = entrance + new Vector2(side * 14f, 2f);
            ApproachPiece(lacquer, lamp, 20f, new(6f, 2f, 5f));
            ApproachPiece(lamps, lamp, 16f, new(4f, 6f, 4f));
            ApproachPiece(lacquer, lamp, 12.5f, new(5f, 1.5f, 5f));
        }

        Vector2 arch = town + Vector2.Down * 25f;
        ApproachPiece(lacquer, arch, 22.5f, new(64f, 5f, 32f));
        TiledRoof(arch, 25f, 72f, 41f, 12f);
        LanternHall(arch, 32f, 41f, 21f, 14f);
        TiledRoof(arch, 46f, 56f, 32f, 13f);

        AddFieldInstances(new BoxMesh { Material = stone }, masonry);
        AddFieldInstances(new BoxMesh { Material = timber }, lacquer);
        AddFieldInstances(new BoxMesh { Material = roof }, tiles);
        AddFieldInstances(new BoxMesh { Material = _lanternPaper }, lamps, castShadows: false);
        AddFieldInstances(new BoxMesh { Material = TownWindowPaper(true) }, windows, castShadows: false);
        AddFieldInstances(GateRoof(30f, roof), ridges);

        void TiledRoof(Vector2 at, float eave, float width, float depth, float rise)
        {
            float pitch = rise / (GateRidge - 27f);
            ApproachPiece(ridges, at, eave - 27f * pitch, new(width / 60f, pitch, depth / 38f));
            ApproachPiece(tiles, at, eave + rise, new(width - 2f, 2.4f, 3.6f));
            ApproachPiece(lacquer, at, eave - 1f, new(width - 6f, 2.5f, depth - 5f));
        }

        void LanternHall(Vector2 at, float floor, float span, float depth, float height)
        {
            ApproachPiece(lacquer, at, floor + height * 0.5f, new(span, height, depth));
            foreach (int side in new[] { -1, 1 })
            {
                var front = at + Vector2.Down * (side * depth * 0.5f / DepthScale);
                int panes = span > 30f ? 5 : 3;
                float step = span / panes;
                for (int i = 0; i < panes; i++)
                {
                    var pane = front + Vector2.Right * (step * (i + 0.5f) - span * 0.5f);
                    // The gate watch keeps a lamp burning after the homes go dark.
                    bool watch = panes == 5 && i == 2;
                    ApproachPiece(watch ? lamps : windows, pane, floor + height * 0.49f, new(step - 2f, 5.6f, 1.3f));
                }
                ApproachPiece(lacquer, front, floor + 2f, new(span + 2f, 1.8f, 3.5f));
                var end = at + Vector2.Right * (side * span * 0.5f);
                ApproachPiece(windows, end, floor + height * 0.49f, new(1.3f, 5.6f, depth * 0.60f));
                ApproachPiece(lacquer, end, floor + height * 0.49f, new(2f, 6f, 2f));
            }
        }
    }
}
