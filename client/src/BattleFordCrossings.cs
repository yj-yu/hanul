using System.Runtime.CompilerServices;
using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

internal readonly record struct BattleFordCrossing(Vector2I Entry, Vector2I Exit, Vector2I Axis)
{
    internal Vector2I CentreCell => (Entry + Exit) / 2;
    internal Vector2 Centre => ((Vector2)Entry + (Vector2)Exit + Vector2.One) * 0.5f;
}

internal static class BattleFordCrossings
{
    private static readonly Vector2I[] Axes = [Vector2I.Right, Vector2I.Down];
    private static readonly ConditionalWeakTable<Battlefield, BattleFordCrossing[]> Crossings = new();

    internal static IReadOnlyList<BattleFordCrossing> Of(Battlefield field) => Crossings.GetValue(field, Scan);

    private static BattleFordCrossing[] Scan(Battlefield field)
    {
        if (field.Terrain == Terrain.Coast || !field.Cells.Contains((byte)Ground.Ford))
        {
            return [];
        }

        var result = new List<BattleFordCrossing>();
        for (int y = 1; y < field.Size - 1; y++)
        {
            for (int x = 1; x < field.Size - 1; x++)
            {
                if (field.At(x, y) != Ground.Road)
                {
                    continue;
                }

                var entry = new Vector2I(x, y);
                foreach (Vector2I axis in Axes)
                {
                    Vector2I exit = entry + axis;
                    while ((uint)exit.X < (uint)field.Size && (uint)exit.Y < (uint)field.Size
                        && field.At(exit.X, exit.Y) == Ground.Ford)
                    {
                        exit += axis;
                    }
                    if ((exit - entry).LengthSquared() < 16 || (uint)exit.X >= (uint)field.Size
                        || (uint)exit.Y >= (uint)field.Size || field.At(exit.X, exit.Y) != Ground.Road)
                    {
                        continue;
                    }

                    var crossing = new BattleFordCrossing(entry, exit, axis);
                    if (!result.Exists(previous => previous.CentreCell.DistanceSquaredTo(crossing.CentreCell) < 64))
                    {
                        result.Add(crossing);
                    }
                }
            }
        }
        return result.ToArray();
    }
}
