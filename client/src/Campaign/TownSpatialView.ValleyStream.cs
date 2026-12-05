using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddMountainValleyStream(FieldRelief relief, int width)
    {
        const int distantReach = 972;
        const int walkableStep = 6;
        const int distantStep = 12;
        const float waterLift = 1.9f;
        var river = FieldSurface();
        var banks = FieldSurface();
        ReadOnlySpan<float> riverEdges = [-1f, -0.46f, 0.46f, 1f];
        ReadOnlySpan<float> bankEdges = [-1.85f, -0.73f, 0.73f, 1.85f];
        int row = 0;
        for (int x = -distantReach; x <= width + distantReach; x += x < -264 || x >= width + 244 ? distantStep : walkableStep)
        {
            Vector2 centre = relief.ValleyStreamCentre(x);
            float halfWidth = FieldRelief.ValleyStreamHalfWidth(x);
            // A small extra clearance at the coarse outer rim keeps the thin stream above interpolated rock.
            float clearance = 3.8f * Mathf.SmoothStep(172f, 570f, Mathf.Max(-x, x - width));
            AddRibbonRow(river, riverEdges, waterLift + clearance, row, centre, halfWidth, bank: false);
            AddRibbonRow(banks, bankEdges, 0.57f + clearance, row, centre, halfWidth, bank: true);
            row++;
        }

        AddFieldSurface(banks, RoadMaterial("#6d7869", TerrainMaterial.RiverPebbles, 0.27f, feathered: true));
        AddFieldSurface(river, WaterMaterial(new Color("#396267"), hasShore: true, flow: 5.4f,
            direction: Vector2.Right, bed: TerrainMaterial.RiverPebbles));
        AddGorgeRiffles(relief, width, relief.ValleyStreamCentre, FieldRelief.ValleyStreamHalfWidth, waterLift);

        void AddRibbonRow(SurfaceTool mesh, ReadOnlySpan<float> edges, float lift, int section, Vector2 centre,
            float halfWidth, bool bank)
        {
            const int columns = 4;
            for (int col = 0; col < columns; col++)
            {
                float cover = col is 1 or 2 ? (bank ? 0.85f : 1f) : 0f;
                mesh.SetColor(new Color(cover, 0f, 0f));
                FieldVertex(mesh, centre + Vector2.Down * (halfWidth * edges[col]), lift, relief);
            }
            if (section == 0)
            {
                return;
            }

            int first = (section - 1) * columns;
            for (int col = 0; col < columns - 1; col++)
            {
                // The middle strip is open between the two silt banks.
                if (bank && col == 1)
                {
                    continue;
                }
                int i = first + col;
                mesh.AddIndex(i);
                mesh.AddIndex(i + columns);
                mesh.AddIndex(i + 1);
                mesh.AddIndex(i + 1);
                mesh.AddIndex(i + columns);
                mesh.AddIndex(i + columns + 1);
            }
        }
    }
}
