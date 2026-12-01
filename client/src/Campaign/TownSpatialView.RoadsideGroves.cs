using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddMountainRoadsideGroves(FieldRelief relief, int width)
    {
        var pines = new List<Transform3D>();
        var larches = new List<Transform3D>();
        for (int cell = -238; cell < width + 245; cell += 92)
        {
            uint grove = TownGround.Hash(cell, width, 5209);
            if (grove % 7 == 0)
            {
                continue;
            }
            float x = cell + (grove >> 4) % 23 - 11f;
            if (!BeyondCaveApproach(x))
            {
                continue;
            }

            bool larch = grove % 5 == 1 || (grove >> 17) % 8 == 1;
            float height = 18f + (grove >> 20) % 13;
            float hillside = 43f + (grove >> 14) % 12;
            bool spreading = !larch && (grove >> 8) % 3 != 0;
            Plant(x, hillside, height, grove, larch, spreading);

            if ((grove >> 10) % 5 < 2)
            {
                float shoulder = x + 17f + (grove >> 15) % 10;
                if (BeyondCaveApproach(shoulder))
                {
                    uint side = TownGround.Hash(cell, (int)shoulder, grove);
                    Plant(shoulder, hillside - 3f + (side >> 9) % 8, 9f + (side >> 18) % 9,
                        side, !larch && side % 11 == 0, spreading: true);
                }
            }
        }

        AddFieldInstances(_valleyFir ??= BuildValleyConifer(larch: false), pines);
        AddFieldInstances(_valleyLarch ??= BuildValleyConifer(larch: true), larches);

        bool BeyondCaveApproach(float x) =>
            Mathf.Abs(x - 271f) >= 45f && Mathf.Abs(x - (width - 271f)) >= 45f;

        void Plant(float x, float across, float height, uint seed, bool larch, bool spreading)
        {
            Vector2 feet = new(x, relief.TrailY(x) - relief.ValleySide * across);
            float tilt = 0.095f + (seed >> 12) % 10 * 0.014f;
            float yaw = (seed >> 24) * (Mathf.Tau / 256f);
            // Keep the roots fixed while the whole crown leans away from the trail.
            var wind = new Basis(Vector3.Right,
                new Vector3((seed % 11 - 5f) * 0.035f, 1f, -relief.ValleySide * tilt), Vector3.Back);
            var shape = new Vector3(height * (spreading ? 1.31f : 0.98f), height * (spreading ? 0.78f : 1f),
                height * (spreading ? 0.83f : 0.90f));
            var frame = (wind * new Basis(Vector3.Up, yaw)).ScaledLocal(shape);
            (larch ? larches : pines).Add(new Transform3D(frame, GroundSpatial(feet)));
        }
    }
}
