using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddMountainValleyStream(FieldRelief relief, int width)
    {
        const int start = -264;
        const int step = 6;
        const float waterLift = 1.9f;
        var river = FieldSurface();
        var banks = FieldSurface();
        for (int x = start; x < width + 244; x += step)
        {
            float next = x + step;
            Vector2 a = relief.ValleyStreamCentre(x);
            Vector2 b = relief.ValleyStreamCentre(next);
            Vector2 aw = new(0f, FieldRelief.ValleyStreamHalfWidth(x));
            Vector2 bw = new(0f, FieldRelief.ValleyStreamHalfWidth(next));
            FieldBand(river, a - aw, a - aw * 0.46f, b - bw, b - bw * 0.46f, 0f, 1f, waterLift, relief);
            FieldBand(river, a - aw * 0.46f, a + aw * 0.46f, b - bw * 0.46f, b + bw * 0.46f, 1f, 1f, waterLift, relief);
            FieldBand(river, a + aw * 0.46f, a + aw, b + bw * 0.46f, b + bw, 1f, 0f, waterLift, relief);

            // Bury the silt band under the water and fall away smoothly into the valley floor.
            FieldBand(banks, a - aw * 1.85f, a - aw * 0.73f, b - bw * 1.85f, b - bw * 0.73f, 0f, 0.85f, 0.57f, relief);
            FieldBand(banks, a + aw * 0.73f, a + aw * 1.85f, b + bw * 0.73f, b + bw * 1.85f, 0.85f, 0f, 0.57f, relief);
        }

        AddFieldSurface(banks, RoadMaterial("#6d7869", TerrainMaterial.RiverPebbles, 0.27f, feathered: true));
        AddFieldSurface(river, WaterMaterial(new Color("#396267"), hasShore: true, flow: 5.4f,
            direction: Vector2.Right, bed: TerrainMaterial.RiverPebbles));
        AddGorgeRiffles(relief, width, relief.ValleyStreamCentre, FieldRelief.ValleyStreamHalfWidth, waterLift);
    }
}
