using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

public partial class BattleRelief
{
    private static readonly Vector2I[] CrossingAxes = [Vector2I.Right, Vector2I.Down];

    private void AddFordWaymarks(Node3D root, Battlefield field)
    {
        if (field.Terrain == Terrain.Coast || !field.Cells.Contains((byte)Ground.Ford))
        {
            return;
        }

        var markedCrossings = new List<Vector2I>();
        var stones = new List<GroundedTransform>();
        var posts = new List<GroundedTransform>();
        var cloth = new List<GroundedTransform>();
        var binding = new List<GroundedTransform>();
        for (int y = 1; y < field.Size - 1; y++)
        {
            for (int x = 1; x < field.Size - 1; x++)
            {
                if (field.At(x, y) != Ground.Road)
                {
                    continue;
                }

                var entry = new Vector2I(x, y);
                foreach (Vector2I axis in CrossingAxes)
                {
                    if (field.At(x + axis.X, y + axis.Y) != Ground.Ford)
                    {
                        continue;
                    }

                    Vector2I exit = entry + axis;
                    while (field.At(exit.X, exit.Y) == Ground.Ford)
                    {
                        exit += axis;
                    }
                    Vector2I centre = (entry + exit) / 2;
                    if ((exit - entry).LengthSquared() < 16 || field.At(exit.X, exit.Y) != Ground.Road
                        || markedCrossings.Exists(previous => previous.DistanceSquaredTo(centre) < 64))
                    {
                        continue;
                    }

                    markedCrossings.Add(centre);
                    MarkBank(entry, axis);
                    MarkBank(exit, -axis);
                }
            }
        }

        if (posts.Count == 0)
        {
            return;
        }

        AddGroundedBatch(root, SceneryMesh(Scenery.BankStone), stones);
        AddGroundedBatch(root, new BoxMesh { Material = Paint("#58452f") }, posts);
        AddGroundedBatch(root, new BoxMesh { Material = Paint("#397d81") }, cloth);
        AddGroundedBatch(root, new BoxMesh { Material = Paint("#d7ba7d") }, binding);

        void MarkBank(Vector2I entry, Vector2I towardWater)
        {
            var across = new Vector2I(-towardWater.Y, towardWater.X);
            Basis direction = new(Vector3.Up, Mathf.Atan2(-towardWater.Y, towardWater.X));
            foreach (int side in new[] { -1, 1 })
            {
                Vector2I shoulder = entry - towardWater + across * (side * 2);
                if ((uint)shoulder.X >= (uint)field.Size || (uint)shoulder.Y >= (uint)field.Size)
                {
                    continue;
                }

                Ground ground = field.At(shoulder.X, shoulder.Y);
                if (ground is not (Ground.Open or Ground.Hill or Ground.Road))
                {
                    continue;
                }

                const float tile = BattleScene.PixelsPerTile;
                Vector2 point = ((Vector2)shoulder + Vector2.One * 0.5f) * tile;
                float height = HeightAt(point);
                Vector3 at = RestGroundPosition(point, height);
                Add(stones, new Vector3(0f, 1.4f, 0f), new Vector3(6.3f, 3.2f, 5.8f));
                Add(posts, new Vector3(0f, 7.4f, 0f), new Vector3(2f, 13.4f, 1.9f));
                Add(posts, new Vector3(0f, 12.7f, 0f), new Vector3(7.6f, 0.71f, 6.9f));
                Add(cloth, new Vector3(-0.75f, 10.1f, side * 2.4f), new Vector3(5.8f, 4.7f, 0.62f));
                Add(cloth, new Vector3(2.0f, 10.3f, side * 0.91f), new Vector3(0.58f, 4.55f, 3.3f));
                Add(binding, new Vector3(-0.75f, 8.22f, side * 2.4f), new Vector3(5.85f, 0.43f, 0.65f));
                Add(binding, new Vector3(2.0f, 8.44f, side * 0.91f), new Vector3(0.64f, 0.41f, 3.35f));

                void Add(List<GroundedTransform> batch, Vector3 offset, Vector3 scale) =>
                    batch.Add(new GroundedTransform(new Transform3D(direction.ScaledLocal(scale), at + direction * offset), height));
            }
        }
    }
}
