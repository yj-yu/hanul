using Godot;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleRelief
{
    private readonly List<Vector2> _fordLanterns = [];

    internal void LightFordWaymarks(BattleLights lights, float seconds)
    {
        foreach (Vector2 at in _fordLanterns)
        {
            Vector2 lamp = ProjectGroundFoot(at, HeightAt(at) + 16f);
            float pulse = 0.86f + 0.09f * MathF.Sin(4f * seconds + at.X) + 0.05f * MathF.Sin(9f * seconds + at.Y);
            lights.Add(lamp, new Color(1f, 0.53f, 0.16f), pulse, 1.35f * PerspectiveScaleAt(at));
        }
    }

    private void AddFordWaymarks(Node3D root, Battlefield field)
    {
        _fordLanterns.Clear();
        IReadOnlyList<BattleFordCrossing> crossings = BattleFordCrossings.Of(field);
        if (crossings.Count == 0)
        {
            return;
        }

        var stones = new List<GroundedTransform>();
        var posts = new List<GroundedTransform>();
        var cloth = new List<GroundedTransform>();
        var binding = new List<GroundedTransform>();
        var lamps = new List<GroundedTransform>();
        foreach (BattleFordCrossing crossing in crossings)
        {
            MarkBank(crossing.Entry, crossing.Axis);
            MarkBank(crossing.Exit, -crossing.Axis);
        }

        if (posts.Count == 0)
        {
            return;
        }

        AddGroundedBatch(root, SceneryMesh(Scenery.BankStone), stones);
        AddGroundedBatch(root, new BoxMesh { Material = Paint("#58452f") }, posts);
        AddGroundedBatch(root, new BoxMesh { Material = Paint("#397d81") }, cloth);
        AddGroundedBatch(root, new BoxMesh { Material = Paint("#d7ba7d") }, binding);
        if (lamps.Count > 0)
        {
            var paper = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color("#ffcd63"),
            };
            AddGroundedBatch(root, new BoxMesh { Material = paper }, lamps);
        }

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
                if (_lighting is { Moonlight: > 0f } && !GameOptions.LowGraphics)
                {
                    _fordLanterns.Add(point);
                    Add(lamps, Vector3.Up * 16f, new Vector3(5.5f, 6f, 5.5f));
                    Add(posts, Vector3.Up * 19.4f, new Vector3(7f, 1.1f, 7f));
                    Add(posts, Vector3.Up * 20.4f, new Vector3(4f, 1.1f, 4f));
                }

                void Add(List<GroundedTransform> batch, Vector3 offset, Vector3 scale) =>
                    batch.Add(new GroundedTransform(new Transform3D(direction.ScaledLocal(scale), at + direction * offset), height));
            }
        }
    }
}
