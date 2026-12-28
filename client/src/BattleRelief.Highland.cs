using Godot;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleRelief
{
    // Keep the same authored scatter points, but draw the mountain icons as lit, depth-tested
    // shapes. In particular, a crystal on the far bank should disappear behind a nearer ridge.
    private void AddHighland(List<GroundArt.Decoration> decor, Battlefield field,
        Dictionary<(int X, int Y, Scenery Shape), List<GroundedTransform>> batches, int chunk)
    {
        const float tile = BattleScene.PixelsPerTile;
        bool compact = field.Size >= 320;
        int step = compact ? 7 : 4;
        uint salt = unchecked((uint)field.Checksum);
        decor.RemoveAll(piece =>
        {
            bool pine = piece.Name is "pine" or "fir_snow";
            bool shrub = piece.Name is "bush" or "berry_bush" or "thicket";
            if (!pine && !shrub && piece.Name is not ("ice_rock" or "crystal" or "cairn" or "boulder" or "scree" or "rock"))
                return false;

            int x = (int)(piece.Feet.X / tile);
            int y = (int)(piece.Feet.Y / tile);
            bool wooded = field.At(x, y) == Ground.Forest;
            uint grain = Grain((int)piece.Feet.X, (int)piece.Feet.Y);
            if (compact && grain % (wooded ? 3u : 5u) != 0) return true;
            float turn = (grain & 255) / 256f * Mathf.Tau;
            float size = 0.78f + ((grain >> 8) & 31) * 0.015f;

            if (pine)
            {
                Pine(piece.Feet, (wooded ? 25f : 15f) * size, turn);
                return true;
            }
            if (shrub)
            {
                Place(piece.Name == "berry_bush" ? Scenery.FieldFlowers : Scenery.FieldGrass,
                    piece.Feet, turn, new Vector3(14f, 5.3f, 10f) * size);
                Shadow(piece.Feet, 7f * size, turn);
                return true;
            }

            bool marker = piece.Name == "cairn";
            Scenery rock = piece.Name switch
            {
                "crystal" => Scenery.Quartz,
                "ice_rock" => Scenery.FrostSlate,
                _ => Scenery.BlueSlate,
            };
            float width = (piece.Name == "scree" ? 6f : piece.Name == "boulder" ? 14f : 10f) * size;
            float height = width * (marker ? 0.35f : piece.Name == "crystal" ? 0.99f : 0.51f);
            Place(rock, piece.Feet, turn, new Vector3(width, height, width * 0.76f));
            Shadow(piece.Feet, width, turn);
            if (marker)
            {
                // Stack thin tilted stones to mark a pilgrim's path to the high lake.
                Place(rock, piece.Feet, turn + 1.7f, new Vector3(width * 0.74f, height, width * 0.54f), height * 0.54f);
                Place(Scenery.FrostSlate, piece.Feet, turn + 0.5f, new Vector3(width * 0.52f, height, width * 0.40f), height * 1.07f);
            }
            else if (!compact && width > 7f)
            {
                Vector2 beside = piece.Feet + Vector2.FromAngle(-turn) * (width * 0.52f);
                Place(Scenery.BlueSlate, beside, turn + 0.51f, new Vector3(0.58f, 0.23f, 0.43f) * width);
                if ((grain & 0x8000) != 0)
                    Place(Scenery.FieldGrass, beside + Vector2.FromAngle(1.2f - turn) * (width * 0.25f),
                        turn, new Vector3(0.78f, 0.40f, 0.64f) * width);
            }
            return true;
        });

        // Sheltered pockets along the stream and the foot of each rise. Don't fill the
        // open saddle or disguise roads, fords and their approaches as tree cover.
        for (int row = 0; row < field.Size; row += step)
        {
            for (int col = 0; col < field.Size; col += step)
            {
                uint seed = Grain(col, row);
                int x = col + (int)((seed >> 8) % step);
                int y = row + (int)((seed >> 16) % step);
                if (x >= field.Size || y >= field.Size || !Verge(x, y)) continue;
                bool stream = Near(x, y, Ground.Water, 3);
                bool ridge = field.At(x, y) == Ground.Hill || Near(x, y, Ground.Hill, 2);
                uint chance = stream ? 82u : ridge ? 31u : 5u;
                if (seed % 100u >= chance) continue;

                int count = compact ? 1 : 2 + (int)(seed >> 30);
                for (int i = 0; i < count; i++)
                {
                    uint pick = Grain(x + i * 23, y + 59);
                    float angle = (pick & 255) / 256f * Mathf.Tau;
                    var feet = (new Vector2(x + 0.5f, y + 0.5f) + Vector2.FromAngle(angle) * (0.21f + i * 0.64f)) * tile;
                    int u = (int)Mathf.Floor(feet.X / tile);
                    int v = (int)Mathf.Floor(feet.Y / tile);
                    if ((uint)u >= field.Size || (uint)v >= field.Size || !Verge(u, v)) continue;
                    float size = 0.77f + ((pick >> 9) & 31) * 0.015f;
                    if (i <= 1)
                        Pine(feet, (i == 0 ? 17.5f : 10f) * size, angle);
                    else
                        Place(i == 2 ? Scenery.BlueSlate : Scenery.FieldGrass, feet, angle, new Vector3(10f, 4f, 8f) * size);
                }
            }
        }

        bool Verge(int x, int y) => field.At(x, y) is Ground.Hill or Ground.Open
            && !Near(x, y, Ground.Ford, 2) && !Near(x, y, Ground.Road, 1);

        bool Near(int x, int y, Ground type, int distance)
        {
            for (int r = 1; r <= distance; ++r)
                if (field.At(x - r, y) == type || field.At(x + r, y) == type ||
                    field.At(x, y - r) == type || field.At(x, y + r) == type) return true;
            return false;
        }

        uint Grain(int x, int y)
        {
            uint value = unchecked(salt ^ (uint)x * 0x9e3779b9u ^ (uint)y * 0x85ebca6bu);
            value = unchecked((value ^ (value >> 16)) * 0x7feb352du);
            return value ^ (value >> 15);
        }

        void Pine(Vector2 foot, float height, float turn)
        {
            RegisterTroopCover(foot, height);
            Place(Scenery.MountainPine, foot, turn, new Vector3(0.79f, 1f, 0.70f) * height);
            Shadow(foot, height * 0.62f, turn);
        }

        void Shadow(Vector2 foot, float width, float turn)
        {
            if (compact) return;
            Place(Scenery.Shadow, foot, turn, new Vector3(width * 1.56f, 1f, width * 1.18f), 0.16f);
        }

        void Place(Scenery shape, Vector2 foot, float yaw, Vector3 size, float lift = 0f)
        {
            float ground = HeightAt(foot);
            var basis = new Basis(Vector3.Up, yaw);
            if (shape == Scenery.Shadow)
            {
                // Match the local tangent plane so shadows don't stick out of the bank.
                float dx = (HeightAt(foot + Vector2.Right * 3f) - HeightAt(foot - Vector2.Right * 3f)) / 6f;
                float dz = (HeightAt(foot + Vector2.Down * 3f) - HeightAt(foot - Vector2.Down * 3f)) / (6f * MeshStretch);
                basis = new Basis(new Vector3(1f, dx, 0f), Vector3.Up, new Vector3(0f, dz, 1f)) * basis;
            }
            var pose = new Transform3D(basis.ScaledLocal(size), RestGroundPosition(foot, ground + lift));
            var key = ((int)(foot.X / chunk), (int)(foot.Y / chunk), shape);
            if (!batches.TryGetValue(key, out var group)) batches[key] = group = [];
            group.Add(new GroundedTransform(pose, ground));
        }
    }

    // A small number of faceted meshes shared by every patch in the field. Colour shifts
    // between the shaded feet and the sunlit tips, but all faces still take the battle light.
    private static Mesh HighlandShape(Scenery shape)
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        surface.SetSmoothGroup(uint.MaxValue);
        if (shape == Scenery.MountainPine)
        {
            Tier(-0.12f, 0.80f, 0.082f, 0.024f, 0.06f, 0.01f, "#413745", "#8b755e", 5);
            Tier(0.25f, 0.57f, 0.51f, 0.085f, 0.25f, 0.055f, "#386361", "#79a890", 14);
            Tier(0.43f, 0.77f, 0.42f, 0.070f, 1.64f, 0.046f, "#437b70", "#9fbe98", 12);
            Tier(0.65f, 1.01f, 0.31f, 0.013f, 2.83f, 0.045f, "#548675", "#c3ddbc", 10);
        }
        else
        {
            bool crystal = shape == Scenery.Quartz;
            bool frosted = shape == Scenery.FrostSlate;
            Tier(-0.42f, 0.45f, 0.53f, 0.44f, 0.42f, 0.02f, "#3d4c52", "#758985", 7);
            if (crystal)
            {
                Tier(0.24f, 0.97f, 0.19f, 0.064f, 0.4f, 0.05f, "#5b99a8", "#e0ffff", 5);
                Tier(0.21f, 0.73f, 0.33f, 0.116f, 1.2f, 0.06f, "#5792a5", "#b2dfef", 5);
            }
            else
                Tier(0.30f, 0.73f, 0.45f, 0.31f, 0.42f, 0.08f,
                    frosted ? "#748995" : "#647a79", frosted ? "#bbced0" : "#91a79d", 7);
        }
        return FinishGroundPlant(surface);

        void Tier(float low, float high, float radius, float crown, float angle, float jag, string baseHue, string tipHue, int sides)
        {
            Color dark = new(baseHue), light = new(tipHue);
            Vector3 peak = new(0.08f * high, high, 0f);
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = Foot(i);
                Vector3 b = Foot((i + 1) % sides);
                Vector3 c = Rim(i);
                Vector3 d = Rim((i + 1) % sides);
                Color tip = (i & 1) == 0 ? light : light.Darkened(0.11f);
                AddColouredTriangle(surface, a, b, c, dark, dark, tip);
                AddColouredTriangle(surface, c, b, d, tip, dark, tip);
                AddColouredTriangle(surface, peak, c, d, light, tip, tip);
            }

            Vector3 Spoke(int index)
            {
                float yaw = angle + Mathf.Tau * index / sides;
                return new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw)) * (0.90f + 0.13f * Mathf.Sin(index * 2.6f + angle));
            }
            Vector3 Foot(int index)
            {
                bool notch = shape == Scenery.MountainPine && radius > 0.2f && (index & 1) == 1;
                return Spoke(index) * (notch ? 0.58f : 1f) * radius
                    + Vector3.Up * (low + jag * Mathf.Sin(index * 1.7f) + (notch ? 0.084f : 0f));
            }
            Vector3 Rim(int index) => peak + Spoke(index) * crown - Vector3.Up * (0.02f + (index % 3) * 0.027f);
        }
    }
}
